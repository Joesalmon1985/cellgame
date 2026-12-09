using System;

namespace Cell.Sim.Game
{
    /// <summary>K1 indicators for the pinch-point catalogue (docs/cellular/pinch_points.json) and the live detector. Each is a
    /// pure read of kernel state: no write to the world, no draw from any generator, integer arithmetic only. Concentrations are
    /// per 1000 volume units of the pool (as Vitals and `cell-run life`).</summary>
    public enum Indicator : byte
    {
        /// <summary>Arterial blood O2 concentration (fetal arterial blood before birth).</summary>
        ArtO2 = 0,
        ArtGlucose = 1,
        ArtAmino = 2,
        ArtFatty = 3,
        /// <summary>Venous blood urea concentration (kidney clearance, waste).</summary>
        VenUrea = 4,
        /// <summary>All water in pools and cells.</summary>
        BodyWater = 5,
        /// <summary>Stored fat held by fat cells.</summary>
        StoredFat = 6,
        /// <summary>Stored fat over fat cells x Budget.LifeFatCellCap, permille (Vitals.FatFullPermille).</summary>
        FatFullPermille = 7,
        /// <summary>Glycogen in cells and pools.</summary>
        Glycogen = 8,
        /// <summary>Pathogen load summed over every pool.</summary>
        Pathogen = 9,
        /// <summary>Live cells.</summary>
        Live = 10,
        RedCells = 11,
        HeartCells = 12,
        Neurons = 13,
        KidneyCells = 14,
        /// <summary>Mean damage above wear of non-blood cells, permille of Budget.DamageMax (Vitals.MeanDamagePermille).</summary>
        InjuryPermille = 15,
        /// <summary>Heart work of the previous tick (World.PumpWorkPrev; cardiac output follows it).</summary>
        PumpWork = 16,
        /// <summary>Mean ATP of the heart muscle cells (0 when none).</summary>
        HeartAtp = 17,
        /// <summary>Cumulative cell deaths by Oxygen, by Energy, by Nutrition, by Hydration, by Waste (Ledger.DeathsBy).</summary>
        DeathsOxygen = 18,
        DeathsEnergy = 19,
        DeathsNutrition = 20,
        DeathsHydration = 21,
        DeathsWaste = 22,
        /// <summary>Cumulative deaths of every cause except Removed, Injury and Age (cells lost to the stress itself).</summary>
        DeathsStress = 23,
        /// <summary>K4: live gut lining cells (they live half a day and are renewed by division; a gut that stops renewing
        /// empties within hours and food can no longer be absorbed).</summary>
        GutCells = 24,
        /// <summary>K4: fat lying in the gut lumen, waiting to be carried across (amount, not concentration).</summary>
        LumenFat = 25,
    }

    public static class PinchIndicators
    {
        public const int Count = 26;
        public static readonly string[] Names =
        {
            "ArtO2", "ArtGlucose", "ArtAmino", "ArtFatty", "VenUrea", "BodyWater", "StoredFat", "FatFullPermille", "Glycogen", "Pathogen",
            "Live", "RedCells", "HeartCells", "Neurons", "KidneyCells", "InjuryPermille", "PumpWork", "HeartAtp",
            "DeathsOxygen", "DeathsEnergy", "DeathsNutrition", "DeathsHydration", "DeathsWaste", "DeathsStress", "GutCells", "LumenFat",
        };

        public static Indicator Parse(string name)
        {
            for (int k = 0; k < Names.Length; k++) if (string.Equals(Names[k], name, StringComparison.OrdinalIgnoreCase)) return (Indicator)k;
            throw new ArgumentException("unknown indicator " + name);
        }

        /// <summary>The value of one indicator now.</summary>
        public static long Read(World w, Indicator i)
        {
            switch (i)
            {
                case Indicator.ArtO2: return ArtConc(w, S.O2);
                case Indicator.ArtGlucose: return ArtConc(w, S.Glucose);
                case Indicator.ArtAmino: return ArtConc(w, S.AminoAcid);
                case Indicator.ArtFatty: return ArtConc(w, S.FattyAcid);
                case Indicator.VenUrea: return Conc(w, Budget.CVenous, S.Urea);
                case Indicator.BodyWater: return BodyWater(w);
                case Indicator.StoredFat: return StoredFat(w);
                case Indicator.FatFullPermille: return FatFullPermille(w);
                case Indicator.Glycogen: return Glycogen(w);
                case Indicator.Pathogen: return PathogenLoad(w);
                case Indicator.Live: return w.Live;
                case Indicator.RedCells: return w.CountByType[Budget.TRedCell];
                case Indicator.HeartCells: return w.CountByType[Budget.THeartMuscle];
                case Indicator.Neurons: return w.CountByType[Budget.TNeuron];
                case Indicator.KidneyCells: return w.CountByType[Budget.TKidneyTubule];
                case Indicator.InjuryPermille: return InjuryPermille(w);
                case Indicator.PumpWork: return w.PumpWorkPrev;
                case Indicator.HeartAtp: return MeanSlot(w, Budget.THeartMuscle, S.ATP);
                case Indicator.DeathsOxygen: return w.Ledger.DeathsBy(Cause.Oxygen);
                case Indicator.DeathsEnergy: return w.Ledger.DeathsBy(Cause.Energy);
                case Indicator.DeathsNutrition: return w.Ledger.DeathsBy(Cause.Nutrition);
                case Indicator.DeathsHydration: return w.Ledger.DeathsBy(Cause.Hydration);
                case Indicator.DeathsWaste: return w.Ledger.DeathsBy(Cause.Waste);
                case Indicator.DeathsStress: return StressDeaths(w);
                case Indicator.GutCells: return w.CountByType[Budget.TGutLining];
                case Indicator.LumenFat: { int p = w.FindExteriorPool(Iface.GutLumen); return p >= 0 ? w.PoolAmt[p * World.PS + S.FattyAcid] : 0; }
                default: return 0;
            }
        }

        /// <summary>Every indicator now, indexed by Indicator.</summary>
        public static long[] ReadAll(World w)
        {
            var a = new long[Count];
            for (int k = 0; k < Count; k++) a[k] = Read(w, (Indicator)k);
            return a;
        }

        /// <summary>Concentration of a substance in a compartment's blood pool, per 1000 volume (0 if absent or empty).</summary>
        public static long Conc(World w, int comp, int s)
        {
            if (w.LocalOfCompSafe(comp) < 0) return 0;
            int p = w.BloodPool(comp);
            long vol = w.PoolVol[p];
            return vol > 0 ? w.PoolAmt[p * World.PS + s] * 1000 / vol : 0;
        }

        public static long ArtConc(World w, int s) => Conc(w, Budget.CArterial, s);

        public static long BodyWater(World w)
        {
            long x = 0;
            for (int p = 0; p < w.NP; p++) x += w.PoolAmt[p * World.PS + S.Water];
            for (int i = 0; i < w.HighWater; i++) if (w.IsAlive(i)) x += w.SlotOf(i, S.Water);
            return x;
        }

        public static long StoredFat(World w)
        {
            long x = 0;
            for (int i = 0; i < w.HighWater; i++) if (w.IsAlive(i) && w.TypeIdOf(i) == Budget.TFatCell) x += w.SlotOf(i, S.StoredFat);
            return x;
        }

        public static int FatFullPermille(World w)
        {
            int n = w.CountByType[Budget.TFatCell];
            return n > 0 ? (int)Math.Min(1000, StoredFat(w) * 1000 / ((long)n * Budget.LifeFatCellCap)) : 0;
        }

        public static long Glycogen(World w)
        {
            long x = 0;
            for (int p = 0; p < w.NP; p++) x += w.PoolAmt[p * World.PS + S.Glycogen];
            for (int i = 0; i < w.HighWater; i++) if (w.IsAlive(i)) x += w.SlotOf(i, S.Glycogen);
            return x;
        }

        public static long PathogenLoad(World w)
        {
            long x = 0;
            for (int p = 0; p < w.NP; p++) x += w.Pathogen[p];
            return x;
        }

        public static int InjuryPermille(World w)
        {
            long dmg = 0; int n = 0;
            for (int i = 0; i < w.HighWater; i++)
            {
                if (!w.IsAlive(i)) continue;
                int t = w.TypeIdOf(i);
                if (t == Budget.TRedCell || t == Budget.TPlatelet) continue;
                n++; dmg += w.DamageOf(i) - w.WearOf(i);
            }
            return n > 0 ? (int)(dmg * 1000 / n / Budget.DamageMax) : 0;
        }

        public static long MeanSlot(World w, int type, int slot)
        {
            long x = 0; int n = 0;
            for (int i = 0; i < w.HighWater; i++) if (w.IsAlive(i) && w.TypeIdOf(i) == type) { n++; x += w.SlotOf(i, slot); }
            return n > 0 ? x / n : 0;
        }

        public static long StressDeaths(World w)
        {
            long n = 0;
            for (int c = 1; c < CauseInfo.Count; c++)
                if (c != (int)Cause.Removed && c != (int)Cause.Injury && c != (int)Cause.Age) n += w.Ledger.DeathsBy((Cause)c);
            return n;
        }
    }
}
