using System;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Tests.Fixtures;
using R = Cell.Sim.Rules.GasRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Tests.Gas
{
    /// <summary>TEST BUDGET for the gas partial fixture: the breathing-muscle stand-in (id 213). Its numbers are the skeletal
    /// muscle budget of agent B (Budget.SkeletalMuscle), referenced, not copied. Agent B owns the real type (id 13); in the
    /// integrated body B's skeletal muscle in the Lung switches on GasRules.BreatheDriven and GasRules.BreatheRest.</summary>
    [BudgetFile(101)]
    public static class GasTestBudget
    {
        public const int TBreatherStandIn = 213;
        static TypeBudget Sk => Budget.SkeletalMuscle;
        public static readonly TypeBudget BreatherStandIn = new TypeBudget
        {
            Id = TBreatherStandIn, Name = "BreatherStandIn", Family = "Test", Upkeep = Sk.Upkeep, ActionAtp = Sk.ActionAtp,
            BodyAA = Sk.BodyAA, BodyFA = Sk.BodyFA, MixGlucose = Sk.MixGlucose, MixFat = Sk.MixFat, TurnoverAAPerDay = Sk.TurnoverAAPerDay,
            VolO2 = Sk.VolO2, VolCO2 = Sk.VolCO2, VolWater = Sk.VolWater, VolUrea = Sk.VolUrea, VolLactate = Sk.VolLactate, ExRate = Sk.ExRate,
            O2Crit = Sk.O2Crit, WaterCrit = Sk.WaterCrit, CO2Crit = Sk.CO2Crit, LactateCrit = Sk.LactateCrit, UreaCrit = Sk.UreaCrit, NutCritPermille = Sk.NutCritPermille,
            Start = Sk.Start,
        };
    }

    /// <summary>TEST TYPE: breathing muscle stand-in in the Lung (skeletal muscle numbers, gas loop's muscle fuel rules, then
    /// the breathing contraction rules). Exists only in the test registry.</summary>
    [CellType(GasTestBudget.TBreatherStandIn)]
    public sealed class BreatherStandIn : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "BreatherStandIn"; t.Roles = Role.None;
            t.Rule(R.MuscleMetabGlucose).Rule(R.MuscleMetabFat).Rule(R.MuscleAbsorbFatty).Rule(R.MuscleAbsorbGlucose).Rule(R.MuscleAbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.BreatheDriven).Rule(R.BreatheRest);
        }
    }

    /// <summary>TEST-ONLY CLAMP (fuel loop replaced): holds glucose, amino acids and fatty acids in every tissue pool at the
    /// standard interstitial level, through the labelled Clamp interface.</summary>
    public sealed class TissueFuelClamp : ITestBoundary
    {
        public void Apply(World w)
        {
            for (int c = 0; c < w.NC; c++)
            {
                int p = 3 * c + 1; long v = w.PoolVol[p];
                if (v <= 0) continue;
                Hold(w, p, S.Glucose, 10 * v); Hold(w, p, S.AminoAcid, 6 * v); Hold(w, p, S.FattyAcid, 2 * v);
            }
        }
        internal static void Hold(World w, int p, int s, long amount)
        {
            long a = w.Amount(p, s);
            if (a < amount) w.ExternalIn(Iface.Clamp, p, s, amount - a); else if (a > amount) w.ExternalOut(Iface.Clamp, p, s, a - amount);
        }
    }

    /// <summary>TEST-ONLY CLAMP (other loops' cells replaced): every tick takes (above a floor) the designed O2 use of the absent cell types
    /// (fuel, water, defence loops) from each organ's tissue pool and returns their designed CO2, through the labelled Clamp
    /// interface. Blood-borne types (phagocytes) act on the Venous pool. Shortfall (O2 not there to take) is counted.</summary>
    public sealed class OrganDemandClamp : ITestBoundary
    {
        public readonly long[] O2PerDay, CO2PerDay; // by local compartment
        public long O2Taken, O2Short, CO2Given;
        public readonly int[] Pool;
        /// <summary>The absent cells take O2 only above this concentration (amount per volume unit): like real cells, they
        /// cannot strip their pool to zero, so the loop's own cells there are not starved by the clamp.</summary>
        public const long FloorConc = 10;

        public OrganDemandClamp(World w, Func<int, int, bool> absent)
        {
            O2PerDay = new long[w.NC]; CO2PerDay = new long[w.NC]; Pool = new int[w.NC];
            for (int c = 0; c < w.NC; c++) Pool[c] = 3 * c + 1;
            foreach (var kv in w.Reg.TypeBudgets)
            {
                var tb = kv.Value;
                if (tb.Id < 1 || tb.Id > 19) continue;
                for (int k = 0; k + 1 < tb.Place.Length; k += 2)
                {
                    int comp = tb.Place[k];
                    if (!absent(tb.Id, comp)) continue;
                    int local = comp == Budget.CAllBlood ? w.LocalOfComp[Budget.CVenous] : w.LocalOfComp[comp];
                    if (comp == Budget.CAllBlood) Pool[local] = 3 * local;
                    long atpDay = (long)(tb.Upkeep + tb.ActionAtp) * tb.Place[k + 1] * Budget.TicksPerDay;
                    long glu = atpDay * tb.MixGlucose / 1000 / Budget.AtpPerGlucose, fa = atpDay * tb.MixFat / 1000 / Budget.AtpPerFattyAcid;
                    long lac = atpDay * tb.MixLactate / 1000 / Budget.AtpPerLactate, aa2 = atpDay * tb.MixAmino / 1000 / Budget.AtpPerAminoPair;
                    O2PerDay[local] += 6 * glu + 23 * fa + 3 * lac + 6 * aa2;
                    CO2PerDay[local] += 6 * glu + 16 * fa + 3 * lac + 5 * aa2;
                }
            }
        }

        public long TotalO2PerDay { get { long n = 0; foreach (var v in O2PerDay) n += v; return n; } }

        public void Apply(World w)
        {
            int k = w.Tick % Budget.TicksPerDay;
            for (int c = 0; c < w.NC; c++)
            {
                if (O2PerDay[c] == 0) continue;
                int p = Pool[c];
                long o2 = O2PerDay[c] * (k + 1) / Budget.TicksPerDay - O2PerDay[c] * k / Budget.TicksPerDay;
                long co2 = CO2PerDay[c] * (k + 1) / Budget.TicksPerDay - CO2PerDay[c] * k / Budget.TicksPerDay;
                long avail = Math.Max(0, w.Amount(p, S.O2) - FloorConc * w.PoolVol[p]);
                long got = w.ExternalOut(Iface.Clamp, p, S.O2, Math.Min(o2, avail));
                O2Taken += got; O2Short += o2 - got;
                if (o2 > 0) co2 = co2 * got / o2; // CO2 made in proportion to the O2 actually used
                w.ExternalIn(Iface.Clamp, p, S.CO2, co2); CO2Given += co2;
            }
        }
    }

    /// <summary>The gas-loop partial fixture: the adult graph with only loop A's cells (red cells, neurons, glia, vessel
    /// lining, alveolar, heart muscle) plus the breathing-muscle stand-in; the fuel, water and defence loops replaced by the
    /// clamps above and by PoolClamps on Venous water and lactate (kidney, skin and liver work).</summary>
    public static class GasWorld
    {
        static Registry reg;
        public static Registry Reg => reg ??= new Registry(typeof(GasWorld).Assembly);
        public static readonly int[] LoopTypes = { Budget.TRedCell, Budget.TNeuron, Budget.TGlia, Budget.TVesselLining, Budget.TAlveolar, Budget.THeartMuscle };

        static bool Mine(int type) => Array.IndexOf(LoopTypes, type) >= 0;

        public sealed class Clamps { public OrganDemandClamp Demand; }

        public static World Build(ulong seed, out Clamps clamps)
        {
            var fb = new FixtureBuilder(Reg, Graph.Adult, seed, 4000);
            foreach (int t in LoopTypes) fb.PlaceFromBudget(Reg.TypeBudgets[t], t);
            fb.SpawnMany(GasTestBudget.TBreatherStandIn, Budget.CLung, BreathingCells);
            var w = fb.Build();
            SpreadBloodCells(w);
            clamps = new Clamps { Demand = new OrganDemandClamp(w, (t, comp) => !Mine(t) && !(t == Budget.TSkeletalMuscle && comp == Budget.CLung)) };
            w.TestBoundaries.Add(new TissueFuelClamp());
            w.TestBoundaries.Add(clamps.Demand);
            int ven = w.BloodPool(Budget.CVenous);
            w.TestBoundaries.Add(new PoolClamp(ven, S.Water, 5000 * w.PoolVol[ven]));
            w.TestBoundaries.Add(new PoolClamp(ven, S.Lactate, 1 * w.PoolVol[ven]));
            return w;
        }

        public static World Build(ulong seed) => Build(seed, out _);

        /// <summary>TEST FIXTURE initial state: blood cells start spread along their pool (flow progress drawn from the world's
        /// seeded generator) as if already circulating. FixtureBuilder starts every blood cell at progress 0, so the whole pool
        /// leaves on the same tick and the first circuit is synchronised (reported to the master as a FixtureBuilder change).
        /// Moves no matter.</summary>
        public static void SpreadBloodCells(World w)
        {
            for (int i = 0; i < w.High; i++)
                if (w.CAlive[i] != 0 && w.CPool[i] % 3 == 0 && w.PoolVol[w.CPool[i]] > 0)
                    w.CProgress[i] = (int)w.Rng.NextLong(w.PoolVol[w.CPool[i]]);
        }

        /// <summary>Breathing muscle cells in the Lung (skeletal muscle placement of the budget).</summary>
        public static int BreathingCells
        {
            get
            {
                var p = Budget.SkeletalMuscle.Place;
                for (int k = 0; k + 1 < p.Length; k += 2) if (p[k] == Budget.CLung) return p[k + 1];
                return 0;
            }
        }

        // ---- measurements ----
        /// <summary>Arterial oxygen (ACCEPTANCE): Arterial pool O2 + O2 carried by red cells in the Arterial pool.</summary>
        public static long ArterialO2(World w)
        {
            int pa = w.BloodPool(Budget.CArterial);
            long o2 = w.Amount(pa, S.O2);
            for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == pa && w.CType[i] == Budget.TRedCell) o2 += w.Inv[i * World.CS + S.O2];
            return o2;
        }

        public static int Alive(World w, int type) => w.CountByType[type];
        public static int AliveIn(World w, int type, int comp)
        {
            int n = 0, pt = w.TissuePool(comp);
            for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CType[i] == type && w.CPool[i] == pt) n++;
            return n;
        }
        public static int DeathsBy(World w, int type, Cause c) => w.Ledger.Deaths[type * CauseInfo.Count + (int)c];
        public static int DeathsByNeed(World w)
        {
            int n = 0;
            for (int c = (int)Cause.Energy; c <= (int)Cause.Integrity; c++) n += w.Ledger.DeathsBy((Cause)c);
            return n;
        }
    }
}
