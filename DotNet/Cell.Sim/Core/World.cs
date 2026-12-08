using System;
using System.Collections.Generic;

namespace Cell.Sim
{
    /// <summary>All simulation state as flat arrays (struct of arrays). One body (or dish, or embryo) per World.
    /// Pools: three per compartment (local index c): blood/capillary = 3c, tissue = 3c+1, exterior = 3c+2.
    /// Cells: slot i; inventory Inv[i * S.CellSlots + slot]. Dead slots are reused through a LIFO free stack.</summary>
    public sealed partial class World
    {
        public const int PS = S.PoolCount;      // substances per pool row
        public const int CS = S.CellSlots;      // slots per cell row
        public const int NSig = Sig.Count;

        public readonly Registry Reg;
        public readonly Graph Graph;
        public int Tick;
        public Rng Rng;
        /// <summary>LC21 ageing (Life world only): irreversible wear per cell (a floor under CDamage) and its own generator.</summary>
        public int[] CWear; public Rng AgeRng;
        /// <summary>LC21: mean ticks between random wear steps (the ageing rate; set by the timescale, Budget.LifeWearOddsTicks by default).</summary>
        public int WearOddsTicks = Budget.LifeWearOddsTicks;

        // ---- compartments ----
        public readonly CompartmentDef[] Comps;   // local index -> def (sorted by id)
        public readonly int[] LocalOfComp;        // comp id -> local index or -1
        public readonly int NC, NP;
        public readonly int PulmonaryLocal = -1, ArterialLocal = -1, VenousLocal = -1;

        // ---- pools ----
        public readonly long[] PoolAmt;   // [pool * PS + s]
        public readonly long[] PoolVol;   // [pool]
        public readonly int[] PoolSig;    // [pool * NSig + k]
        public readonly long[] Pathogen;  // [pool]

        // ---- cells ----
        public readonly int Cap;
        public int High;                  // slots [0, High) have ever been used
        public int Live;
        public readonly short[] CType;
        public readonly int[] CPool;
        public readonly int[] Inv;
        public readonly int[] CDamage, CAge, CDeathAge, CProgress, CBornTick;
        /// <summary>LC10 (Life world): 0 while a juvenile bud has not yet grown to its type's designed body, 1 after (and for every
        /// other cell). A juvenile is held to its own small birth size for starvation; a mature cell to the full design.</summary>
        public readonly byte[] CMature;
        public readonly byte[] CAlive, CLastCause;
        readonly int[] freeStack; int freeTop;

        // ---- counts (recomputed during the cell pass; read next tick) ----
        public readonly int[] CountByType;
        public readonly int[] VesselCount, GasSurfaceCount;  // per local comp
        public readonly int[] CellsInPool;                   // per pool
        public int PumpWork, BreathWork, PumpWorkPrev, BreathWorkPrev;   // Prev = mean over the last Budget.WorkWindow ticks
        public readonly int[] PumpRing = new int[Budget.WorkWindow], BreathRing = new int[Budget.WorkWindow];
        public readonly int[] Work, WorkPrev;                // per local comp, other Move work (exertion)
        public int AirO2Percent = Budget.NormalAirO2Percent;

        public readonly Ledger Ledger;
        /// <summary>Test-only boundary conditions (clamps, dish feeds). Never populated by Cell.Sim fixtures.</summary>
        public readonly List<ITestBoundary> TestBoundaries = new List<ITestBoundary>();
        public bool Sealed;               // set by FixtureBuilder.Build: no more fixture spawns
        public bool OrganismDead; public int DeathTick = -1; public string DeathCause;

        // ---- per-type caches (dense by type id) ----
        readonly int nTypes;
        readonly int[] tUpkeep, tBodyAA, tBodyFA, tLife, tTurnPeriod, tRole, tExRate;
        readonly int[] tVol;    // [type * 5 + k] for exchange substances ExSub[k]
        readonly int[] tActivate; // [type * 3]: signal channel + 1, level, target type (light cells)
        readonly int[] tCrit;   // [type * 8 + ...] AtpCrit, O2, Water, CO2, Lactate, Urea, NutPermille, Integrity
        readonly CRule[][] tRules;
        static readonly int[] ExSub = { S.O2, S.CO2, S.Water, S.Urea, S.Lactate };

        public World(Registry reg, Graph graph, ulong seed, int capacity)
        {
            Reg = reg; Graph = graph; Rng = Rng.Create(seed); Cap = capacity;
            if (graph == Graph.Life) { CWear = new int[capacity]; AgeRng = Rng.Create(seed + Budget.LifeAgeSeedOffset); }   // LC21
            var comps = new List<CompartmentDef>(reg.CompsOf(graph));
            Comps = comps.ToArray(); NC = Comps.Length; NP = NC * 3;
            LocalOfComp = new int[reg.CompById.Length];
            for (int i = 0; i < LocalOfComp.Length; i++) LocalOfComp[i] = -1;
            for (int c = 0; c < NC; c++)
            {
                LocalOfComp[Comps[c].Id] = c;
                if (Comps[c].Kind == CompKind.Pulmonary) PulmonaryLocal = c;
                if (Comps[c].Kind == CompKind.ArterialTrunk) ArterialLocal = c;
                if (Comps[c].Kind == CompKind.VenousTrunk) VenousLocal = c;
            }
            PoolAmt = new long[NP * PS]; PoolVol = new long[NP]; PoolSig = new int[NP * NSig]; Pathogen = new long[NP];
            for (int c = 0; c < NC; c++)
            {
                var b = Comps[c].B;
                PoolVol[3 * c] = b.BloodVol; PoolVol[3 * c + 1] = b.TissueVol; PoolVol[3 * c + 2] = Comps[c].HasExteriorPool ? b.ExteriorVol : 0;
            }

            CType = new short[Cap]; CPool = new int[Cap]; Inv = new int[Cap * CS];
            CDamage = new int[Cap]; CAge = new int[Cap]; CDeathAge = new int[Cap]; CProgress = new int[Cap]; CBornTick = new int[Cap]; CMature = new byte[Cap];
            CAlive = new byte[Cap]; CLastCause = new byte[Cap]; freeStack = new int[Cap];

            nTypes = reg.TypeById.Length;
            CountByType = new int[nTypes];
            VesselCount = new int[NC]; GasSurfaceCount = new int[NC]; CellsInPool = new int[NP]; Work = new int[NC]; WorkPrev = new int[NC];
            Ledger = new Ledger(nTypes, NC);

            tUpkeep = new int[nTypes]; tBodyAA = new int[nTypes]; tBodyFA = new int[nTypes]; tLife = new int[nTypes];
            tTurnPeriod = new int[nTypes]; tRole = new int[nTypes]; tExRate = new int[nTypes];
            tVol = new int[nTypes * 5]; tCrit = new int[nTypes * 8]; tRules = new CRule[nTypes][]; tActivate = new int[nTypes * 3];
            for (int t = 0; t < nTypes; t++)
            {
                var d = reg.TypeById[t];
                if (d == null) { tRules[t] = Array.Empty<CRule>(); continue; }
                var b = d.B;
                tUpkeep[t] = b.Upkeep; tBodyAA[t] = Math.Max(1, b.BodyAA); tBodyFA[t] = Math.Max(1, b.BodyFA); tLife[t] = b.LifespanTicks;
                if (graph == Graph.Life && (t == Budget.TEctoderm || t == Budget.TMesoderm || t == Budget.TEndoderm)) tLife[t] = Budget.LifeGermLifespan;   // LC17
                tTurnPeriod[t] = b.TurnoverAAPerDay > 0 ? Math.Max(1, Budget.TicksPerDay / b.TurnoverAAPerDay) : 0;
                tRole[t] = (int)d.Roles; tExRate[t] = b.ExRate;
                tActivate[t * 3] = b.ActivateOnSignal; tActivate[t * 3 + 1] = b.ActivateLevel; tActivate[t * 3 + 2] = b.ActivateType;
                if (b.ActivateOnSignal > 0 && (b.ActivateType <= 0 || b.ActivateType >= nTypes || reg.TypeById[b.ActivateType] == null)) throw new InvalidOperationException("type " + t + ": ActivateType missing");
                tVol[t * 5] = b.VolO2; tVol[t * 5 + 1] = b.VolCO2; tVol[t * 5 + 2] = b.VolWater; tVol[t * 5 + 3] = b.VolUrea; tVol[t * 5 + 4] = b.VolLactate;
                tCrit[t * 8] = b.AtpCrit; tCrit[t * 8 + 1] = b.O2Crit; tCrit[t * 8 + 2] = b.WaterCrit; tCrit[t * 8 + 3] = b.CO2Crit;
                tCrit[t * 8 + 4] = b.LactateCrit; tCrit[t * 8 + 5] = b.UreaCrit; tCrit[t * 8 + 6] = b.NutCritPermille; tCrit[t * 8 + 7] = b.IntegrityCrit;
                var src = graph == Graph.Life && d.LifeRules.Count > 0 ? d.LifeRules : d.Rules;   // LC5
                var list = new CRule[src.Count];
                for (int k = 0; k < list.Length; k++) list[k] = CRule.Compile(reg.Rules.Get(src[k].RuleId), src[k].Quantum, this);
                tRules[t] = list;
            }
            if (graph == Graph.Life) { CapBlocked = new long[nTypes]; SpaceBlocked = new long[nTypes]; }   // LC8: cap and space blocks always counted in the Life world
            InitFlow();
        }

        // ---------------- helpers ----------------
        public int BloodPool(int compId) => 3 * LocalOfComp[compId];
        public int TissuePool(int compId) => 3 * LocalOfComp[compId] + 1;
        public int ExteriorPool(int compId) => 3 * LocalOfComp[compId] + 2;
        public static int Paired(int pool) { int r = pool % 3; return r == 0 ? pool + 1 : r == 1 ? pool - 1 : pool; }
        public CompartmentDef CompOfPool(int pool) => Comps[pool / 3];
        public long Amount(int pool, int s) => PoolAmt[pool * PS + s];
        public int Signal(int pool, int k) => PoolSig[pool * NSig + k];
        public void SetSignal(int pool, int k, int v) { PoolSig[pool * NSig + k] = v; }
        public void AddSignal(int pool, int k, int v) { PoolSig[pool * NSig + k] += v; }
        public int CellSlot(int cell, int slot) => Inv[cell * CS + slot];
        public bool IsAlive(int cell) => CAlive[cell] != 0;
        public TypeDef TypeOf(int cell) => Reg.TypeById[CType[cell]];
        public int BodyPermille(int i)
        {
            int t = CType[i];
            long a = (long)Inv[i * CS + S.BodyAA] * 1000 / tBodyAA[t], f = (long)Inv[i * CS + S.BodyFA] * 1000 / tBodyFA[t];
            return (int)Math.Min(a, f);
        }
        public bool HasRole(int t, Role r) => (tRole[t] & (int)r) != 0;
        public int CountRole(Role r)
        {
            int n = 0;
            for (int t = 0; t < nTypes; t++) if ((tRole[t] & (int)r) != 0) n += CountByType[t];
            return n;
        }
        public int Count0Role(Role r)
        {
            int n = 0;
            for (int t = 0; t < nTypes; t++) if ((tRole[t] & (int)r) != 0) n += Ledger.Count0[t];
            return n;
        }

        // ---------------- named interfaces: the ONLY sources and sinks of matter ----------------
        /// <summary>Matter enters the accounted world through a named interface into a pool.</summary>
        public void ExternalIn(Iface iface, int pool, int s, long amount)
        {
            if (amount < 0 || s >= PS || iface == Iface.None) throw new ArgumentException("bad external inflow");
            PoolAmt[pool * PS + s] += amount; Ledger.Ext[(int)iface * S.Count + s] += amount;
        }
        /// <summary>Matter leaves the accounted world from a pool through a named interface. Returns the amount moved (capped by stock).</summary>
        public long ExternalOut(Iface iface, int pool, int s, long amount)
        {
            if (amount < 0 || s >= PS || iface == Iface.None) throw new ArgumentException("bad external outflow");
            long have = PoolAmt[pool * PS + s]; if (amount > have) amount = have;
            PoolAmt[pool * PS + s] -= amount; Ledger.Ext[(int)iface * S.Count + s] -= amount;
            return amount;
        }
        /// <summary>Matter leaves directly from a cell slot through a named interface (Transport to Urine / BodySurface; blood loss).</summary>
        public long ExternalOutFromCell(Iface iface, int cell, int slot, long amount)
        {
            if (amount < 0 || slot == S.ATP || iface == Iface.None) throw new ArgumentException("bad external outflow");
            long have = Inv[cell * CS + slot]; if (amount > have) amount = have;
            Inv[cell * CS + slot] -= (int)amount; Ledger.Ext[(int)iface * S.Count + S.SubstanceOfSlot(slot)] -= amount;
            return amount;
        }

        /// <summary>G2: matter enters a cell slot directly through a named interface (a miracle delivered to one cell).</summary>
        public void ExternalInToCell(Iface iface, int cell, int slot, int amount)
        {
            if (amount < 0 || slot == S.ATP || slot >= S.Count || iface == Iface.None || CAlive[cell] == 0) throw new ArgumentException("bad external inflow to a cell");
            Inv[cell * CS + slot] += amount; Ledger.Ext[(int)iface * S.Count + slot] += amount;
        }

        // ---------------- cell slots: allocation only via fixture spawn, Divide and Differentiate ----------------
        int AllocCell(int type, int pool)
        {
            int i;
            if (freeTop > 0) i = freeStack[--freeTop];
            else if (High < Cap) i = High++;
            else return -1;
            CType[i] = (short)type; CPool[i] = pool; CAlive[i] = 1; CLastCause[i] = 0;
            CDamage[i] = 0; CAge[i] = 0; CProgress[i] = 0; CBornTick[i] = Tick; CMature[i] = 1;
            if (CWear != null) CWear[i] = 0;
            int life = tLife[type];
            CDeathAge[i] = life > 0 ? life - life * Budget.LifespanJitterPermille / 1000 + Rng.NextInt(2 * life * Budget.LifespanJitterPermille / 1000 + 1) : 0;
            Array.Clear(Inv, i * CS, CS);
            Live++; CountByType[type]++;
            if (Obs != null) Obs.Alloc(i);
            return i;
        }

        public int FreeSlots => freeTop + (Cap - High);

        /// <summary>The labelled fixture spawn: only before the first tick, only by a fixture builder. Takes the cell's
        /// body and starting inventory from the given pool (so the fixture is matter-consistent) when fromPool is true;
        /// otherwise the matter is created as part of the tick-0 starting stock.</summary>
        internal int SpawnAtFixture(int type, int pool, int ageTicks)
        {
            if (Tick != 0 || Sealed) throw new InvalidOperationException("cells may be spawned only by the fixture builder at tick 0");
            int i = AllocCell(type, pool);
            if (i < 0) throw new InvalidOperationException("capacity exceeded");
            var b = Reg.TypeById[type].B;
            Inv[i * CS + S.BodyAA] = b.BodyAA; Inv[i * CS + S.BodyFA] = b.BodyFA;
            for (int k = 0; k + 1 < b.Start.Length; k += 2) Inv[i * CS + b.Start[k]] += b.Start[k + 1];
            if (CDeathAge[i] > 0) CAge[i] = ageTicks % CDeathAge[i];
            CBornTick[i] = -1; // fixture cells act from the first tick
            Ledger.Count0[type]++;
            return i;
        }

        /// <summary>Death: the body and inventory return to the cell's pool; ATP becomes heat.</summary>
        public void Kill(int i, Cause cause)
        {
            if (CAlive[i] == 0) return;
            int b = i * CS, p = CPool[i] * PS;
            for (int s = 0; s < PS; s++) { PoolAmt[p + s] += Inv[b + s]; }
            PoolAmt[p + S.AminoAcid] += Inv[b + S.BodyAA];
            PoolAmt[p + S.FattyAcid] += Inv[b + S.BodyFA];
            Ledger.AtpDeathHeat += Inv[b + S.ATP];
            Array.Clear(Inv, b, CS);
            Retire(i, cause);
        }

        /// <summary>Death with loss of the whole cell through an interface (bleeding): matter leaves via the interface.</summary>
        public void KillOutside(int i, Cause cause, Iface iface)
        {
            if (CAlive[i] == 0) return;
            int b = i * CS;
            for (int slot = 0; slot < CS; slot++) if (slot != S.ATP && Inv[b + slot] > 0) ExternalOutFromCell(iface, i, slot, Inv[b + slot]);
            Ledger.AtpDeathHeat += Inv[b + S.ATP];
            Array.Clear(Inv, b, CS);
            Retire(i, cause);
        }

        void Retire(int i, Cause cause)
        {
            int t = CType[i];
            CAlive[i] = 0; CLastCause[i] = (byte)cause; Live--; CountByType[t]--;
            Ledger.Deaths[t * CauseInfo.Count + (int)cause]++;
            if (EvoOn) LinDeaths[CLineage[i] * CauseInfo.Count + (int)cause]++;
            if (Obs != null) Obs.Died(i, cause);
            freeStack[freeTop++] = i;
        }

        // ---------------- ledgers ----------------
        public void ComputeStocks(long[] stock)
        {
            Array.Clear(stock, 0, stock.Length);
            for (int p = 0; p < NP; p++) for (int s = 0; s < PS; s++) stock[s] += PoolAmt[p * PS + s];
            for (int i = 0; i < High; i++)
            {
                if (CAlive[i] == 0) continue;
                int b = i * CS;
                for (int s = 0; s < S.Count; s++) stock[s] += Inv[b + s];
                stock[S.AminoAcid] += Inv[b + S.BodyAA]; stock[S.FattyAcid] += Inv[b + S.BodyFA];
            }
        }

        /// <summary>Called once by the fixture builder after spawning: fixes the starting stocks.</summary>
        internal void SealFixture()
        {
            ComputeStocks(Ledger.Stock0);
            Sealed = true;
        }

        public LedgerCheck CheckLedgers()
        {
            var stock = new long[S.Count];
            ComputeStocks(stock);
            var c = new LedgerCheck { MatterResidual = new long[PS] };
            for (int s = 0; s < PS; s++) c.MatterResidual[s] = stock[s] - (Ledger.Stock0[s] + Ledger.ExtNet(s) + Ledger.RecipeNet[s]);
            long mass = 0; for (int s = 0; s < S.Count; s++) mass += Ledger.RecipeNet[s] * Budget.MatterUnit[s];
            c.MassResidual = mass;
            c.AtpResidual = stock[S.ATP] - (Ledger.Stock0[S.ATP] + Ledger.AtpMade + Ledger.AtpDivine - Ledger.AtpUpkeep - Ledger.AtpAction - Ledger.AtpDeathHeat);
            int cells = 0;
            for (int t = 0; t < nTypes; t++)
            {
                int expect = Ledger.Count0[t] + Ledger.Births[t] + Ledger.BurstBirths[t] + Ledger.DiffIn[t] - Ledger.DiffOut[t] - Ledger.DeathsOf(t);
                cells += Math.Abs(CountByType[t] - expect);
            }
            c.CellResidual = cells;
            return c;
        }

        // ---------------- hashing ----------------
        public ulong Hash()
        {
            ulong h = 14695981039346656037UL;
            void Mix(ulong v) { h ^= v; h *= 1099511628211UL; }
            Mix((ulong)Tick); Mix(Rng.S0); Mix(Rng.S1); Mix(Rng.S2); Mix(Rng.S3);
            if (CWear != null) { Mix(AgeRng.S0); Mix(AgeRng.S1); Mix(AgeRng.S2); Mix(AgeRng.S3); }
            for (int k = 0; k < PoolAmt.Length; k++) Mix((ulong)PoolAmt[k]);
            for (int k = 0; k < PoolSig.Length; k++) Mix((ulong)(uint)PoolSig[k]);
            for (int k = 0; k < Pathogen.Length; k++) Mix((ulong)Pathogen[k]);
            for (int i = 0; i < High; i++)
            {
                if (CAlive[i] == 0) continue;
                Mix((ulong)i); Mix((ulong)CType[i]); Mix((ulong)CPool[i]); Mix((ulong)CDamage[i]); Mix((ulong)CAge[i]); Mix((ulong)CDeathAge[i]); Mix((ulong)CProgress[i]); Mix(CLastCause[i]); Mix((ulong)CBornTick[i]);
                if (Graph == Graph.Life) { Mix(CMature[i]); Mix((ulong)CWear[i]); }   // LC10, LC21: other worlds hash as before
                int b = i * CS; for (int s = 0; s < CS; s++) Mix((ulong)(uint)Inv[b + s]);
            }
            Mix((ulong)PumpWorkPrev); Mix((ulong)BreathWorkPrev); foreach (var v in PumpRing) Mix((ulong)v); foreach (var v in BreathRing) Mix((ulong)v); Mix((ulong)AirO2Percent); if (Graph == Graph.Life) Mix(CordOpen ? 1UL : 0UL);
            int divRow = (int)Iface.Divine * S.Count;   // G2: the Divine row is hashed only once a miracle has used it (controls unchanged)
            bool divine = false; for (int k = divRow; k < divRow + S.Count; k++) divine |= Ledger.Ext[k] != 0;
            for (int k = 0; k < (divine ? Ledger.Ext.Length : divRow); k++) Mix((ulong)Ledger.Ext[k]);
            Mix((ulong)Ledger.AtpMade); Mix((ulong)Ledger.AtpUpkeep); Mix((ulong)Ledger.AtpAction); Mix((ulong)Ledger.AtpDeathHeat); if (Ledger.AtpDivine != 0) Mix((ulong)Ledger.AtpDivine);
            for (int k = 0; k < Ledger.RecipeNet.Length; k++) Mix((ulong)Ledger.RecipeNet[k]);
            for (int k = 0; k < Ledger.Births.Length; k++) { Mix((ulong)Ledger.Births[k]); Mix((ulong)Ledger.BurstBirths[k]); Mix((ulong)Ledger.DiffIn[k]); Mix((ulong)Ledger.DiffOut[k]); }
            for (int k = 0; k < Ledger.Deaths.Length; k++) Mix((ulong)Ledger.Deaths[k]);
            if (EvoOn) MixEvo(Mix);   // V1: M0 hashes unchanged
            return h;
        }
    }
}
