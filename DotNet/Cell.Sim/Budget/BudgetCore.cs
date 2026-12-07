using System;

namespace Cell.Sim
{
    /// <summary>CORE budget (owner: kernel agent K; FROZEN at G1). Matter units, the metabolic recipes, time, damage,
    /// signal decay, and the kernel placeholder types used only by the bench and the health run.
    /// Loop budgets live in BudgetGas.cs (A), BudgetFuel.cs (B), BudgetWater.cs (C), BudgetDefense.cs (D).</summary>
    [BudgetFile(0)]
    public static partial class Budget
    {
        // ---- Time (D7) ----
        public const int TicksPerDay = 1440;
        /// <summary>Cardiac output and ventilation use the mean Move work of pump / breathing cells over this many ticks.</summary>
        public const int WorkWindow = 4;

        // ---- Matter units per substance unit: molar masses (g/mol), so recipes balance as real chemistry.
        // Glycogen = one glucosyl unit (162); StoredFat = one stored fatty acid (256, abstraction: no glycerol);
        // AminoAcid = alanine (89); FattyAcid = palmitate (256); Mineral = NaCl (58); ATP carries no matter.
        public static readonly int[] MatterUnit = { 32, 44, 18, 180, 89, 256, 162, 256, 60, 90, 58, 0 };

        // ---- Recipe ids ----
        public const int RAerobicGlucose = 1, RGlycolysis = 2, RLactateOx = 3, RFatOx = 4, RAminoOx = 5,
            RGlycogenStore = 6, RGlycogenRelease = 7, RFatStore = 8, RFatRelease = 9,
            RGluconeoLactate = 10, RGluconeoAmino = 11, RBuildBodyAA = 12, RBuildBodyFA = 13, RBreakBodyAA = 14,
            /// <summary>Ketone stand-in (R15, agent B, B13): palmitate + 8 O2 -> 5 lactate + CO2 + water (C, H, O and mass balance:
            /// 256 + 256 = 450 + 44 + 18). Lactate is the circulating "ketone" (there is no ketone substance). ATP 26 = beta-oxidation
            /// of palmitate to acetyl units; the 5 lactate carry 75 more (5 x 15), 101 of fat oxidation's 106.</summary>
            RKetoStandIn = 15;

        /// <summary>ATP made per unit of fuel by each oxidative/anaerobic recipe (used by the paper budget).</summary>
        public const int AtpPerGlucose = 30, AtpPerGlucoseAnaerobic = 2, AtpPerLactate = 15, AtpPerFattyAcid = 106, AtpPerAminoPair = 30;

        public static readonly Recipe[] Recipes =
        {
            //          id                 name                atpIn atpOut  inputs (slot, amt)                                   outputs
            new Recipe(RAerobicGlucose,  "AerobicGlucose",    0, 30,  new[]{ S.Glucose,1, S.O2,6 },                       new[]{ S.CO2,6, S.Water,6 }),
            new Recipe(RGlycolysis,      "Glycolysis",        0, 2,   new[]{ S.Glucose,1 },                               new[]{ S.Lactate,2 }),
            new Recipe(RLactateOx,       "LactateOx",         0, 15,  new[]{ S.Lactate,1, S.O2,3 },                       new[]{ S.CO2,3, S.Water,3 }),
            new Recipe(RFatOx,           "FatOx",             0, 106, new[]{ S.FattyAcid,1, S.O2,23 },                    new[]{ S.CO2,16, S.Water,16 }),
            new Recipe(RAminoOx,         "AminoOx",           0, 30,  new[]{ S.AminoAcid,2, S.O2,6 },                     new[]{ S.CO2,5, S.Water,5, S.Urea,1 }),
            new Recipe(RGlycogenStore,   "GlycogenStore",     2, 0,   new[]{ S.Glucose,1 },                               new[]{ S.Glycogen,1, S.Water,1 }),
            new Recipe(RGlycogenRelease, "GlycogenRelease",   0, 0,   new[]{ S.Glycogen,1, S.Water,1 },                   new[]{ S.Glucose,1 }),
            new Recipe(RFatStore,        "FatStore",          1, 0,   new[]{ S.FattyAcid,1 },                             new[]{ S.StoredFat,1 }),
            new Recipe(RFatRelease,      "FatRelease",        0, 0,   new[]{ S.StoredFat,1 },                             new[]{ S.FattyAcid,1 }),
            new Recipe(RGluconeoLactate, "GluconeoLactate",   6, 0,   new[]{ S.Lactate,2 },                               new[]{ S.Glucose,1 }),
            new Recipe(RGluconeoAmino,   "GluconeoAmino",     8, 0,   new[]{ S.AminoAcid,2, S.CO2,1, S.Water,1 },         new[]{ S.Glucose,1, S.Urea,1 }),
            new Recipe(RBuildBodyAA,     "BuildBodyAA",       4, 0,   new[]{ S.AminoAcid,1 },                             new[]{ S.BodyAA,1 }),
            new Recipe(RBuildBodyFA,     "BuildBodyFA",       2, 0,   new[]{ S.FattyAcid,1 },                             new[]{ S.BodyFA,1 }),
            new Recipe(RBreakBodyAA,     "BreakBodyAA",       0, 0,   new[]{ S.BodyAA,1 },                                new[]{ S.AminoAcid,1 }),
            new Recipe(RKetoStandIn,     "KetoStandIn",       0, 26,  new[]{ S.FattyAcid,1, S.O2,8 },                     new[]{ S.Lactate,5, S.CO2,1, S.Water,1 }),
        };

        // ---- Damage and death ----
        public const int DamageMax = 1000;
        /// <summary>Damage added per tick while a need is critical, indexed by Cause (Energy..Integrity).</summary>
        public static readonly int[] DamagePerTick = { 0, 50, 120, 2, 10, 10, 20, 0, 0, 0, 0 };
        /// <summary>Damage healed per tick when no need is critical (passive recovery).</summary>
        public const int RecoveryPerTick = 2;
        public const int LifespanJitterPermille = 100;

        // ---- Signals: decay per tick, per 1024 (Crowding is recomputed every tick) ----
        public static readonly int[] SignalDecay1024 = { 64, 16, 32, 1024, 256, 32, 0 };

        // ---- Organism death (criteria in Criteria/) ----
        /// <summary>Organism dies when living rule-evaluating cells fall below this share of tick 0.</summary>
        public const int MinLivingPermille = 500;

        // ---- Standard concentrations (amount per volume unit) used to fill starting pools ----
        public static long[] Plasma(long vol) => new long[] { S.O2, 5 * vol, S.CO2, 10 * vol, S.Water, 5000 * vol, S.Glucose, 10 * vol, S.AminoAcid, 6 * vol, S.FattyAcid, 2 * vol, S.Urea, 1 * vol, S.Lactate, 1 * vol, S.Mineral, 5 * vol };
        public static long[] Interstitial(long vol) => new long[] { S.O2, 4 * vol, S.CO2, 12 * vol, S.Water, 5000 * vol, S.Glucose, 10 * vol, S.AminoAcid, 6 * vol, S.FattyAcid, 2 * vol, S.Urea, 1 * vol, S.Lactate, 1 * vol, S.Mineral, 5 * vol };

        // ================= Kernel placeholder types (bench and health run only; Role.Placeholder) =================
        // Generic: the single-cell-life cell (dish) and the stand-in for every rule-evaluating adult type in the bench.
        public const int TGeneric = 90, TPlaceholderPump = 91, TPlaceholderBreather = 92, TPlaceholderGut = 93,
            TPlaceholderLight = 94, TPlaceholderVessel = 95, TPlaceholderAlveolar = 96;

        static TypeBudget GenericLike(int id, string name) => new TypeBudget
        {
            Id = id, Name = name, Family = "Placeholder",
            Upkeep = 10, ActionAtp = 1, BodyAA = 1000, BodyFA = 200, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 20,
            VolO2 = 30, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20, ExRate = 512,
            O2Crit = 20, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 600, S.Glucose, 20, S.O2, 120, S.CO2, 240, S.Water, 250000, S.AminoAcid, 20, S.FattyAcid, 5, S.Mineral, 10 },
            DivisionsPerDayCap = 4,
        };

        public static readonly TypeBudget Generic = GenericLike(TGeneric, "Generic");
        public static readonly TypeBudget PlaceholderPump = GenericLike(TPlaceholderPump, "PlaceholderPump");
        public static readonly TypeBudget PlaceholderBreather = GenericLike(TPlaceholderBreather, "PlaceholderBreather");
        public static readonly TypeBudget PlaceholderGut = GenericLike(TPlaceholderGut, "PlaceholderGut");
        public static readonly TypeBudget PlaceholderVessel = GenericLike(TPlaceholderVessel, "PlaceholderVessel");
        public static readonly TypeBudget PlaceholderAlveolar = GenericLike(TPlaceholderAlveolar, "PlaceholderAlveolar");
        public static readonly TypeBudget PlaceholderLight = new TypeBudget
        {
            Id = TPlaceholderLight, Name = "PlaceholderLight", Family = "Placeholder",
            BodyAA = 200, BodyFA = 50, LifespanTicks = 0,
            VolO2 = 30, VolCO2 = 10, ExRate = 768,
            Start = new[] { S.O2, 150, S.CO2, 100 },
        };
    }
}
