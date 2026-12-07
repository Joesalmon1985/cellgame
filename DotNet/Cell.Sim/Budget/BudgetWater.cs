namespace Cell.Sim
{
    /// <summary>WATER, WASTE AND BLOOD-CELL LINE budget (owner: loop agent C). Types: skin, fibroblast, kidney tubule,
    /// blood stem cell, progenitor. Compartments: Kidney, Skin, Marrow. Excretion and marrow capacity.
    /// Per-type Upkeep and the recipes are core numbers, frozen at G1.</summary>
    [BudgetFile(3)]
    public static partial class Budget
    {
        // ---- Excretion per day (paper). Urea and mineral leave entirely in urine. ----
        /// <summary>Insensible water loss through BodySurface (skin) per day.</summary>
        public const long DailySurfaceWater = 15000000;
        /// <summary>Urine water per day = DailyWater + metabolic water - DailySurfaceWater (checked by the budget test).</summary>
        public const long DailyUrineWater = 39489752;

        public static readonly CompBudget Kidney = new CompBudget { Id = CKidney, Name = "Kidney", BloodVol = 300, TissueVol = 200, VesselShare = 200, CapRate = 640, DesignVessels = 5, Capacity = 8, BloodStart = Plasma(300), TissueStart = Interstitial(200) };
        public static readonly CompBudget Skin = new CompBudget { Id = CSkin, Name = "Skin", BloodVol = 90, TissueVol = 500, VesselShare = 60, CapRate = 256, DesignVessels = 5, Capacity = 90, BloodStart = Plasma(90), TissueStart = Interstitial(500) };
        public static readonly CompBudget Marrow = new CompBudget { Id = CMarrow, Name = "Marrow", BloodVol = 45, TissueVol = 300, VesselShare = 30, CapRate = 512, DesignVessels = 4, Capacity = 60, BloodStart = Plasma(45), TissueStart = Interstitial(300) };

        public static readonly TypeBudget Skin_ = new TypeBudget
        {
            Id = TSkin, Name = "Skin", Family = "Structure", Place = new[] { CSkin, 43 },
            Upkeep = 27, ActionAtp = 3, BodyAA = 800, BodyFA = 300, LifespanTicks = 3 * TicksPerDay, DivisionsPerDayCap = 1,
            MixGlucose = 600, MixFat = 400, TurnoverAAPerDay = 10,
            VolO2 = 20, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 80, S.Water, 250000 },
        };
        public static readonly TypeBudget Fibroblast = new TypeBudget
        {
            Id = TFibroblast, Name = "Fibroblast", Family = "Structure", Place = new[] { CSkin, 20, CMuscle, 10, CGut, 5, CHeart, 5 },
            Upkeep = 27, ActionAtp = 3, BodyAA = 1000, BodyFA = 300, LifespanTicks = 0, DivisionsPerDayCap = 2,
            MixGlucose = 600, MixFat = 400, TurnoverAAPerDay = 10,
            VolO2 = 20, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 80, S.Water, 250000 },
        };
        public static readonly TypeBudget KidneyTubule = new TypeBudget
        {
            Id = TKidneyTubule, Name = "KidneyTubule", Family = "Processing", Place = new[] { CKidney, 3 },
            Upkeep = 2000, ActionAtp = 500, BodyAA = 5000, BodyFA = 1500, LifespanTicks = 0,
            MixGlucose = 300, MixFat = 500, MixLactate = 0, MixAmino = 200, TurnoverAAPerDay = 50,
            VolO2 = 250, VolCO2 = 200, VolWater = 50, VolUrea = 50, VolLactate = 50,
            O2Crit = 120, WaterCrit = 175000, CO2Crit = 10000, LactateCrit = 6000, UreaCrit = 20000, NutCritPermille = 800,
            Start = new[] { S.ATP, 6000, S.Glucose, 300, S.FattyAcid, 40, S.O2, 1200, S.Water, 250000 },
        };
        public static readonly TypeBudget BloodStem = new TypeBudget
        {
            Id = TBloodStem, Name = "BloodStem", Family = "Maintenance", Place = new[] { CMarrow, 27 },
            Upkeep = 45, ActionAtp = 5, BodyAA = 1000, BodyFA = 300, LifespanTicks = 0, DivisionsPerDayCap = 1,
            MixGlucose = 800, MixFat = 200, TurnoverAAPerDay = 20,
            VolO2 = 20, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 80, S.Water, 250000, S.AminoAcid, 100 },
        };
        /// <summary>Progenitor: each differentiation event makes Burst daughters of one blood type (abstraction of the
        /// several amplifying divisions a real progenitor goes through). Lifespan 2 days, replaced by stem cells.</summary>
        public static readonly TypeBudget Progenitor = new TypeBudget
        {
            Id = TProgenitor, Name = "Progenitor", Family = "Maintenance", Place = new[] { CMarrow, 13 },
            Upkeep = 80, ActionAtp = 20, BodyAA = 1000, BodyFA = 300, LifespanTicks = 2 * TicksPerDay, DivisionsPerDayCap = 8, Burst = 8,
            MixGlucose = 700, MixFat = 300, TurnoverAAPerDay = 20,
            VolO2 = 20, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 400, S.Glucose, 40, S.O2, 80, S.Water, 250000, S.AminoAcid, 2000, S.FattyAcid, 500 },
        };
    }
}
