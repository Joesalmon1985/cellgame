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

        // ---- Kidney control (rules in Rules/WaterRules.cs). Concentrations are amount*1000/volume (plasma water 5000/volume). ----
        /// <summary>Tubules shed water to Urine only while capillary water is at or above this (conserve below it).</summary>
        public const int WaterSetPointConc = 5000000;
        /// <summary>Tubules take mineral from the capillary while it is at or above this.</summary>
        public const int MineralSetPointConc = 5000;
        /// <summary>A tubule keeps at least this much water when shedding (its hydration need is 175,000).</summary>
        public const int KidneyWaterFloor = 300000;
        /// <summary>Urea held by a tubule before it sends a batch to Urine.</summary>
        public const int KidneyUreaBatch = 300;
        /// <summary>Tubules take urea from the capillary only while it is at or above this concentration (plasma normal 1000).</summary>
        public const int KidneyUreaFloorConc = 1000;
        /// <summary>Tubule fuel: burn while ATP below this, only while holding at least KidneyO2Reserve O2 (largest burn: 50 fatty acids = 1,150 O2,
        /// so a burn never takes the cell below its O2 need threshold of 120).</summary>
        public const int KidneyAtpLow = 5000, KidneyO2Reserve = 1400;   // I6: fat threshold 6000 -> 5000 (glucose first)
        /// <summary>Tubule fuel order sets its mix: fat below KidneyAtpLow, glucose below KidneyAtpGlucose, amino acids below KidneyAtpAmino.</summary>
        public const int KidneyAtpGlucose = 6000, KidneyAtpAmino = 4000;   // I6: 5000 -> 6000
        /// <summary>Small cells (skin, fibroblast, stem, progenitor) burn fuel only while holding at least this much O2, so a
        /// burn never takes the cell below its O2 need threshold (largest burn: 40 glucose = 240 O2).</summary>
        public const int SmallCellO2Reserve = 300;
        // ---- Epo sensor (H1, R22). The kidney's red cells unload O2 to its tissue at KidneyRedCellO2Rate1024 of the capillary rate, so
        // kidney tissue O2 is delivery-limited: tissue O2 = red-cell O2 - kidney O2 use / (red cells in the capillary * exchange), and
        // it falls when red-cell mass falls (25 % fewer red cells: about 30 % lower). Design: arterial red-cell O2 50/vol, kidney O2 use
        // about 1,300/tick (LOOP_C_WATER: 1.88 M/day), about 120 red cells in the kidney capillary at 6 vol each:
        // conductance 120 * 6 * 64/1024 = 45 plus plasma 120 vol * 64/1024 = 7.5, so the drop is 1,300 / 52 = 25/vol.
        /// <summary>Share of the kidney capillary rate (per 1024) at which red cells unload O2 to kidney tissue (CompBudget.RedCellO2Rate1024).</summary>
        public const int KidneyRedCellO2Rate1024 = 96;
        /// <summary>Designed (normal) kidney tissue O2 concentration: 50/vol arterial minus the designed 25/vol drop (above).</summary>
        public const int KidneyTissueO2Normal = 25000;
        /// <summary>Graded Epo: tubules emit EpoQ* per action while kidney tissue O2 is below these shares of normal (permille); the deepest
        /// band that holds wins (rules ordered high first).</summary>
        public const int EpoMildPermille = 850, EpoMidPermille = 700, EpoHighPermille = 500;
        public const int KidneyEpoMildConc = KidneyTissueO2Normal * EpoMildPermille / 1000, KidneyEpoMidConc = KidneyTissueO2Normal * EpoMidPermille / 1000,
            KidneyEpoHighConc = KidneyTissueO2Normal * EpoHighPermille / 1000;
        public const int EpoQMild = 150, EpoQMid = 400, EpoQHigh = 800;

        // ---- Skin surface loss (Physiology/WaterSkin.cs): the loss with no skin cells is this many times the designed loss ----
        public const int SkinOpenLossFactor = 3;
        /// <summary>Plasma water per volume unit (Budget.Plasma); the surface loss scales with skin tissue water against it.</summary>
        public const long PlasmaWaterPerVolume = 5000;
        /// <summary>A skin cell grows a second body while younger than this and divides once when it reaches it; every cell then has
        /// exactly one daughter, so births per day equal deaths per day (count / lifespan) whatever this age is.</summary>
        public const int SkinRenewAge = 3800;

        // ---- Marrow line ----
        public const int ProgenitorBurst = 8;
        /// <summary>Marrow Epo level at which progenitors make red cells (and gather faster). Well above 64: the kernel's integer decay
        /// (v * 16 / 1024) leaves any level below 64 in place for ever, so small residues must stay below this level.</summary>
        public const int EpoBurstLevel = 200;
        /// <summary>H2: progenitor line by a lineage cycle of its age (ticks): ProgCycles cycles of ProgCycleTicks over its 2-day life; in each
        /// cycle phagocytes below ProgPhagocyteUntil, red cells below ProgRedUntil, platelets to the end of the cycle. The cycle is one day,
        /// the lifespan of platelets and phagocytes, so their count (births in the last day) holds one whole cycle of every progenitor
        /// whatever its age: a cohort of progenitors born together no longer swings the counts. Shares as C4's (phagocytes 1350, red 750,
        /// platelets 780 of 2880 gave 156, 157 and 322 a day), moved toward the budget (150, 175, 317): 46 : 28 : 26 %. Red cells sit
        /// slightly under budget without Epo; the kidney's Epo makes up the rest (H1).</summary>
        public const int ProgCycles = 2, ProgCycleTicks = 1440, ProgPhagocyteUntil = 662, ProgRedUntil = 1065;
        /// <summary>Progenitor body gathering caps (permille of its own body): enough for the largest burst (8 phagocytes).</summary>
        public const int ProgAaCapPermille = 4300, ProgFaCapPermille = 3800;

        public static readonly CompBudget Kidney = new CompBudget { Id = CKidney, Name = "Kidney", BloodVol = 300, TissueVol = 200, VesselShare = 350, CapRate = 1024, RedCellO2Rate1024 = KidneyRedCellO2Rate1024, DesignVessels = 5, Capacity = 8, BloodStart = Plasma(300), TissueStart = Interstitial(200) };
        public static readonly CompBudget Skin = new CompBudget { Id = CSkin, Name = "Skin", BloodVol = 90, TissueVol = 500, VesselShare = 60, CapRate = 256, DesignVessels = 5, Capacity = 90, BloodStart = Plasma(90), TissueStart = Interstitial(500) };
        public static readonly CompBudget Marrow = new CompBudget { Id = CMarrow, Name = "Marrow", BloodVol = 45, TissueVol = 300, VesselShare = 60, CapRate = 1024, DesignVessels = 4, Capacity = 44, BloodStart = Plasma(45), TissueStart = Interstitial(300) };

        public static readonly TypeBudget Skin_ = new TypeBudget
        {
            Id = TSkin, Name = "Skin", Family = "Structure", Place = new[] { CSkin, 43 },
            Upkeep = 27, ActionAtp = 3, BodyAA = 800, BodyFA = 300, LifespanTicks = 3 * TicksPerDay, DivisionsPerDayCap = 1,
            MixGlucose = 600, MixFat = 400, TurnoverAAPerDay = 10,
            VolO2 = 400, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 1600, S.Water, 250000 },
        };
        public static readonly TypeBudget Fibroblast = new TypeBudget
        {
            Id = TFibroblast, Name = "Fibroblast", Family = "Structure", Place = new[] { CSkin, 20, CMuscle, 10, CGut, 5, CHeart, 5 },
            Upkeep = 27, ActionAtp = 3, BodyAA = 1000, BodyFA = 300, LifespanTicks = 0, DivisionsPerDayCap = 2,
            MixGlucose = 600, MixFat = 400, TurnoverAAPerDay = 10,
            VolO2 = 400, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 1600, S.Water, 250000 },
        };
        public static readonly TypeBudget KidneyTubule = new TypeBudget
        {
            Id = TKidneyTubule, Name = "KidneyTubule", Family = "Processing", Place = new[] { CKidney, 3 },
            Upkeep = 2000, ActionAtp = 500, BodyAA = 5000, BodyFA = 1500, LifespanTicks = 0,
            MixGlucose = 300, MixFat = 500, MixLactate = 0, MixAmino = 200, TurnoverAAPerDay = 50,
            VolO2 = 2000, VolCO2 = 300, VolWater = 100, VolUrea = 0, VolLactate = 50, ExRate = 768,
            O2Crit = 120, WaterCrit = 175000, CO2Crit = 10000, LactateCrit = 6000, UreaCrit = 20000, NutCritPermille = 800,
            Start = new[] { S.ATP, 8000, S.Glucose, 300, S.FattyAcid, 40, S.O2, 8000, S.Water, 500000 },
        };
        public static readonly TypeBudget BloodStem = new TypeBudget
        {
            Id = TBloodStem, Name = "BloodStem", Family = "Maintenance", Place = new[] { CMarrow, 27 },
            Upkeep = 45, ActionAtp = 5, BodyAA = 1000, BodyFA = 300, LifespanTicks = 0, DivisionsPerDayCap = 1,
            MixGlucose = 800, MixFat = 200, TurnoverAAPerDay = 20,
            VolO2 = 400, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 1600, S.Water, 250000, S.AminoAcid, 100 },
        };
        /// <summary>Progenitor: each differentiation event makes Burst daughters of one blood type (abstraction of the
        /// several amplifying divisions a real progenitor goes through). Lifespan 2 days, replaced by stem cells.</summary>
        public static readonly TypeBudget Progenitor = new TypeBudget
        {
            Id = TProgenitor, Name = "Progenitor", Family = "Maintenance", Place = new[] { CMarrow, 13 },
            Upkeep = 80, ActionAtp = 20, BodyAA = 1000, BodyFA = 300, LifespanTicks = 2 * TicksPerDay, DivisionsPerDayCap = 8, Burst = 8,
            MixGlucose = 700, MixFat = 300, TurnoverAAPerDay = 20,
            VolO2 = 400, VolCO2 = 20, VolWater = 5, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 17500, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 400, S.Glucose, 40, S.O2, 1600, S.Water, 25000, S.AminoAcid, 2000, S.FattyAcid, 500 },
        };
    }
}
