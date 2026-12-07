using System;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>Observer attached to Simulation.OnTick: reads the world after every tick and writes into arrays allocated once
    /// at construction. It never writes to the world, so recording cannot change state or hashes (checked by
    /// `cell-run run --check`, whose second run has no recorder). Index 0 is the day-0 reference: the state after the fixture
    /// is built, before any event (ACCEPTANCE "Definitions").</summary>
    public sealed class Recorder
    {
        public readonly int MaxTicks, NTypes, NC, MaxDays;
        public int LastTick;
        // per tick (index = tick)
        public readonly long[] ArtGlu, ArtO2, VenUrea, BodyWater, VenLactate, Lactate, Glycogen, StoredFat, Pathogen, SurfaceWaterOut, UrineWaterOut, AirO2In, Insulin;
        public readonly int[] Breath, Pump, Live, AirPercent;
        public readonly long[] Cardiac;
        /// <summary>Skeletal muscle cells in the Muscle compartment (not the Lung's breathing muscle): sum and max of the per-cell
        /// damage counter, and the Muscle tissue pool O2 and lactate concentrations (S07).</summary>
        public readonly int[] MuscleDmgSum, MuscleDmgMax; public readonly long[] MuscleO2, MuscleLactate;
        public readonly int[] Damage;          // [tick * NC + local comp], tissue pool Damage signal
        public readonly int[] CountByType;     // [tick * NTypes + type]
        // per day end (index = day; 0 = start)
        public readonly int[] Births, Deaths;  // cumulative ledger copies: [day * NTypes + type], [day * NTypes * Cause + ...]
        // per local compartment deaths by cause (cumulative), from alive->dead transitions seen tick to tick
        public readonly int[] CompDeaths;
        /// <summary>Births (incl. burst daughters) per type copied at tick SnapTick (removal tick in the removal table).</summary>
        public int SnapTick = -1; public readonly int[] BirthsAtSnap;      // [local * CauseInfo.Count + cause]
        readonly byte[] prevAlive; readonly int[] prevPool;
        readonly int pa, pv, pm; readonly bool redCells;
        public readonly World W;

        public Recorder(World w, int maxTicks)
        {
            W = w; MaxTicks = maxTicks; NTypes = w.CountByType.Length; NC = w.NC; MaxDays = maxTicks / Budget.TicksPerDay + 2;
            int n = maxTicks + 1;
            ArtGlu = new long[n]; ArtO2 = new long[n]; VenUrea = new long[n]; BodyWater = new long[n]; VenLactate = new long[n]; Lactate = new long[n];
            Glycogen = new long[n]; StoredFat = new long[n]; Pathogen = new long[n]; SurfaceWaterOut = new long[n]; UrineWaterOut = new long[n]; AirO2In = new long[n]; Insulin = new long[n];
            MuscleDmgSum = new int[n]; MuscleDmgMax = new int[n]; MuscleO2 = new long[n]; MuscleLactate = new long[n];
            Breath = new int[n]; Pump = new int[n]; Cardiac = new long[n]; Live = new int[n]; AirPercent = new int[n];
            Damage = new int[n * NC]; CountByType = new int[n * NTypes];
            Births = new int[MaxDays * NTypes]; Deaths = new int[MaxDays * NTypes * CauseInfo.Count];
            CompDeaths = new int[NC * CauseInfo.Count]; BirthsAtSnap = new int[NTypes];
            prevAlive = new byte[w.Cap]; prevPool = new int[w.Cap];
            pa = w.LocalOfCompSafe(Budget.CArterial) >= 0 ? w.BloodPool(Budget.CArterial) : -1;
            pv = w.LocalOfCompSafe(Budget.CVenous) >= 0 ? w.BloodPool(Budget.CVenous) : -1;
            pm = w.LocalOfCompSafe(Budget.CMuscle) >= 0 ? w.TissuePool(Budget.CMuscle) : -1;
            redCells = Budget.TRedCell < w.Ledger.Count0.Length && w.Ledger.Count0[Budget.TRedCell] > 0;
            Sample();
            for (int i = 0; i < w.High; i++) { prevAlive[i] = w.CAlive[i]; prevPool[i] = w.CPool[i]; }
        }

        public void Attach(Simulation sim)
        {
            var prev = sim.OnTick;
            sim.OnTick = s => { prev?.Invoke(s); Sample(); };
        }

        /// <summary>True when the arterial-oxygen measure counts red cells (type 1); otherwise light-role carrier cells.</summary>
        public bool CountsRedCells => redCells;

        static long Conc(World w, int pool, int s) => pool < 0 || w.PoolVol[pool] <= 0 ? 0 : w.PoolAmt[pool * World.PS + s] * 1000 / w.PoolVol[pool];

        void Sample()
        {
            var w = W; int t = w.Tick;
            if (t > MaxTicks) return;
            LastTick = t;
            long water = 0, lac = 0, gly = 0, fat = 0, art = pa >= 0 ? w.PoolAmt[pa * World.PS + S.O2] : 0, path = 0, ins = 0;
            for (int p = 0; p < w.NP; p++)
            {
                int b = p * World.PS;
                water += w.PoolAmt[b + S.Water]; lac += w.PoolAmt[b + S.Lactate]; gly += w.PoolAmt[b + S.Glycogen]; fat += w.PoolAmt[b + S.StoredFat];
                path += w.Pathogen[p]; ins += w.PoolSig[p * World.NSig + Sig.Insulin];
            }
            var reg = w.Reg.TypeById;
            int mSum = 0, mMax = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (w.CAlive[i] == 0)
                {
                    if (prevAlive[i] != 0) { CompDeaths[(prevPool[i] / 3) * CauseInfo.Count + w.CLastCause[i]]++; prevAlive[i] = 0; }
                    continue;
                }
                // a slot that died and was reused within one tick is not seen as a death here (rare; ledgers are authoritative)
                prevAlive[i] = 1; prevPool[i] = w.CPool[i];
                int b = i * World.CS;
                water += w.Inv[b + S.Water]; lac += w.Inv[b + S.Lactate]; gly += w.Inv[b + S.Glycogen]; fat += w.Inv[b + S.StoredFat];
                if (w.CPool[i] == pm && w.CType[i] == Budget.TSkeletalMuscle) { mSum += w.CDamage[i]; if (w.CDamage[i] > mMax) mMax = w.CDamage[i]; }
                if (w.CPool[i] == pa && (redCells ? w.CType[i] == Budget.TRedCell : (reg[w.CType[i]].Roles & Role.Light) != 0)) art += w.Inv[b + S.O2];
            }
            ArtGlu[t] = Conc(w, pa, S.Glucose); ArtO2[t] = art; VenUrea[t] = Conc(w, pv, S.Urea); VenLactate[t] = Conc(w, pv, S.Lactate);
            MuscleDmgSum[t] = mSum; MuscleDmgMax[t] = mMax; MuscleO2[t] = Conc(w, pm, S.O2); MuscleLactate[t] = Conc(w, pm, S.Lactate);
            BodyWater[t] = water; Lactate[t] = lac; Glycogen[t] = gly; StoredFat[t] = fat; Pathogen[t] = path; Insulin[t] = ins;
            SurfaceWaterOut[t] = -w.Ledger.ExtOf(Iface.BodySurface, S.Water); UrineWaterOut[t] = -w.Ledger.ExtOf(Iface.Urine, S.Water); AirO2In[t] = w.Ledger.ExtOf(Iface.Air, S.O2);
            Breath[t] = w.BreathWorkPrev; Pump[t] = w.PumpWorkPrev; Cardiac[t] = w.CardiacOutput; Live[t] = w.Live; AirPercent[t] = w.AirO2Percent;
            for (int c = 0; c < NC; c++) Damage[t * NC + c] = w.PoolSig[(3 * c + 1) * World.NSig + Sig.Damage];
            Array.Copy(w.CountByType, 0, CountByType, t * NTypes, NTypes);
            if (t == SnapTick) for (int k = 0; k < NTypes; k++) BirthsAtSnap[k] = w.Ledger.Births[k] + w.Ledger.BurstBirths[k];
            if (t % Budget.TicksPerDay == 0)
            {
                int d = t / Budget.TicksPerDay;
                if (d < MaxDays)
                {
                    for (int k = 0; k < NTypes; k++) Births[d * NTypes + k] = w.Ledger.Births[k] + w.Ledger.BurstBirths[k];
                    Array.Copy(w.Ledger.Deaths, 0, Deaths, d * NTypes * CauseInfo.Count, NTypes * CauseInfo.Count);
                }
            }
        }

        public int Count(int tick, int type) => type < NTypes ? CountByType[tick * NTypes + type] : 0;
        public int Count0(int type) => type < NTypes ? W.Ledger.Count0[type] : 0;
        public int DaysRecorded => LastTick / Budget.TicksPerDay;
        public int DeathsOfCause(int day, int type, int cause) => Deaths[(day * NTypes + type) * CauseInfo.Count + cause];
    }
}
