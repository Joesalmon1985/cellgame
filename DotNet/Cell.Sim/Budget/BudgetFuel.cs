namespace Cell.Sim
{
    /// <summary>FUEL budget (owner: loop agent B). Types: fat cell, gut lining, skeletal muscle, liver cell, beta cell.
    /// Compartments: Gut, Liver, Muscle, Fat, Pancreas. Diet and meal schedule (used by S01).
    /// Per-type Upkeep and the recipes are core numbers, frozen at G1.</summary>
    [BudgetFile(2)]
    public static partial class Budget
    {
        // ---- Diet per day (into GutLumen). Must equal the paper requirement (BudgetModel; test BudgetLedgerTests). ----
        public const long DailyGlucose = 2314364;
        public const long DailyAminoAcid = 936000;
        public const long DailyFattyAcid = 516473;
        public const long DailyMineral = 30000;
        /// <summary>Water drunk + water in food per day.</summary>
        public const long DailyWater = 30000000;
        /// <summary>Meal ticks within the day and their share of the daily food, permille.</summary>
        public static readonly int[] MealTicks = { 420, 750, 1140 };
        public static readonly int[] MealSharePermille = { 300, 350, 350 };
        /// <summary>Drinks: ticks within the day, equal shares of DailyWater.</summary>
        public static readonly int[] DrinkTicks = { 420, 600, 750, 900, 1140, 1300 };

        public static readonly CompBudget Gut = new CompBudget { Id = CGut, Name = "Gut", BloodVol = 300, TissueVol = 400, ExteriorVol = 2000, VesselShare = 200, CapRate = 512, DesignVessels = 5, Capacity = 60, BloodStart = Plasma(300), TissueStart = Interstitial(400),
            ExteriorStart = new long[] { S.Glucose, 300000, S.AminoAcid, 100000, S.FattyAcid, 50000, S.Water, 3000000, S.Mineral, 5000 } }; // lumen holds the last meal at tick 0
        public static readonly CompBudget Liver = new CompBudget { Id = CLiver, Name = "Liver", BloodVol = 105, TissueVol = 600, VesselShare = 70, CapRate = 512, DesignVessels = 5, Capacity = 20, BloodStart = Plasma(105), TissueStart = Interstitial(600) };
        public static readonly CompBudget Muscle = new CompBudget { Id = CMuscle, Name = "Muscle", BloodVol = 270, TissueVol = 1500, VesselShare = 180, CapRate = 384, DesignVessels = 6, Capacity = 40, BloodStart = Plasma(270), TissueStart = Interstitial(1500) };
        public static readonly CompBudget Fat = new CompBudget { Id = CFat, Name = "Fat", BloodVol = 75, TissueVol = 800, VesselShare = 50, CapRate = 256, DesignVessels = 4, Capacity = 40, BloodStart = Plasma(75), TissueStart = Interstitial(800) };
        public static readonly CompBudget Pancreas = new CompBudget { Id = CPancreas, Name = "Pancreas", BloodVol = 15, TissueVol = 100, VesselShare = 10, CapRate = 512, DesignVessels = 3, Capacity = 8, BloodStart = Plasma(15), TissueStart = Interstitial(100) };

        public static readonly TypeBudget FatCell = new TypeBudget
        {
            Id = TFatCell, Name = "FatCell", Family = "Structure", Place = new[] { CFat, 25 },
            Upkeep = 35, ActionAtp = 5, BodyAA = 600, BodyFA = 800, LifespanTicks = 0,
            MixGlucose = 300, MixFat = 700, TurnoverAAPerDay = 10,
            VolO2 = 30, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 120, S.Water, 250000, S.StoredFat, 40000 },
        };
        public static readonly TypeBudget GutLining = new TypeBudget
        {
            Id = TGutLining, Name = "GutLining", Family = "Structure", Place = new[] { CGut, 30 },
            Upkeep = 130, ActionAtp = 20, BodyAA = 800, BodyFA = 200, LifespanTicks = TicksPerDay / 2,
            MixGlucose = 300, MixFat = 200, MixAmino = 500, TurnoverAAPerDay = 20, DivisionsPerDayCap = 4,
            VolO2 = 40, VolCO2 = 30, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 20, WaterCrit = 175000, CO2Crit = 3000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 600, S.Glucose, 40, S.O2, 160, S.Water, 250000, S.AminoAcid, 40 },
        };
        public static readonly TypeBudget SkeletalMuscle = new TypeBudget
        {
            Id = TSkeletalMuscle, Name = "SkeletalMuscle", Family = "Structure", Place = new[] { CMuscle, 10, CLung, 3 },
            Upkeep = 1350, ActionAtp = 150, BodyAA = 6000, BodyFA = 1500, LifespanTicks = 0,
            MixGlucose = 300, MixFat = 700, TurnoverAAPerDay = 60,
            VolO2 = 200, VolCO2 = 150, VolWater = 50, VolUrea = 20, VolLactate = 50,
            O2Crit = 100, WaterCrit = 175000, CO2Crit = 8000, LactateCrit = 8000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 4000, S.Glucose, 200, S.FattyAcid, 30, S.O2, 1000, S.Water, 250000, S.Glycogen, 5000 },
        };
        public static readonly TypeBudget LiverCell = new TypeBudget
        {
            Id = TLiverCell, Name = "LiverCell", Family = "Processing", Place = new[] { CLiver, 8 },
            Upkeep = 2300, ActionAtp = 200, BodyAA = 6000, BodyFA = 2000, LifespanTicks = 0,
            MixGlucose = 200, MixFat = 500, MixAmino = 300, TurnoverAAPerDay = 60,
            VolO2 = 250, VolCO2 = 200, VolWater = 50, VolUrea = 50, VolLactate = 50,
            O2Crit = 120, WaterCrit = 175000, CO2Crit = 10000, LactateCrit = 6000, UreaCrit = 6000, NutCritPermille = 800,
            Start = new[] { S.ATP, 6000, S.Glucose, 300, S.FattyAcid, 40, S.AminoAcid, 200, S.O2, 1200, S.Water, 250000, S.Glycogen, 60000 },
        };
        public static readonly TypeBudget BetaCell = new TypeBudget
        {
            Id = TBetaCell, Name = "BetaCell", Family = "Processing", Place = new[] { CPancreas, 2 },
            Upkeep = 180, ActionAtp = 20, BodyAA = 1000, BodyFA = 300, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 20,
            VolO2 = 40, VolCO2 = 30, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 20, WaterCrit = 175000, CO2Crit = 3000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 800, S.Glucose, 40, S.O2, 160, S.Water, 250000 },
        };
    }
}
