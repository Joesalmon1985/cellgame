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
        /// <summary>H7: small cells and immune cells take lactate (the ketone stand-in) only while their pool's glucose is below this
        /// (plasma normal 10/vol), so the fallback costs no actions in the fed body.</summary>
        public const int FastingGlucoseConc = 4000;
        // ---- Epo sensor (H1, master decision R22). Kidney red cells unload O2 to kidney tissue at KidneyRedCellO2Rate1024 of the capillary
        // rate (CompBudget.RedCellO2Rate1024; CO2, fuel and water keep the full CapRate), so kidney tissue O2 is limited by red-cell
        // delivery and falls when red-cell mass falls. Kidney TissueVol 1000 (was 200) buffers the tissue pool so the value a tubule reads
        // does not depend on whether red cells unloaded before or after it in the tick.
        // Design (KidneyTissueO2Normal): red cells leave the lung KidneyArterialGap/vol below the air target AirO2Conc (BudgetGas) and, at
        // 1/8 of the capillary rate, kidney tissue sits KidneyO2Drop/vol below them (about 3,000 O2/tick of kidney use over a conductance
        // of 120 red cells * 6 vol * 128/1024 plus plasma 230 vol * 64/1024 = 104 vol). After N3 (AirO2Conc 75): 75 - 10 - 13 = 52/vol.
        // Measured (BloodAdultProbe.KidneyO2ByFixture, no scenario, merged tree): adult red cells 65/vol in the kidney, tissue 53/vol.
        /// <summary>Share of the kidney capillary rate (per 1024) at which red cells unload O2 to kidney tissue.</summary>
        public const int KidneyRedCellO2Rate1024 = 64;
        public const int KidneyArterialGap = 10, KidneyO2Drop = 23;
        /// <summary>Designed (normal) kidney tissue O2 concentration (amount*1000/volume).</summary>
        public const int KidneyTissueO2Normal = (AirO2Conc - KidneyArterialGap - KidneyO2Drop) * 1000;
        /// <summary>Graded Epo: tubules emit EpoQ* per action while kidney tissue O2 is below these shares of normal (permille); the deepest
        /// band that holds wins (rules ordered deepest first).</summary>
        public const int EpoMildPermille = 920, EpoMidPermille = 850, EpoHighPermille = 700;
        public const int KidneyEpoMildConc = KidneyTissueO2Normal / 1000 * EpoMildPermille, KidneyEpoMidConc = KidneyTissueO2Normal / 1000 * EpoMidPermille,
            KidneyEpoHighConc = KidneyTissueO2Normal / 1000 * EpoHighPermille;
        public const int EpoQMild = 150, EpoQMid = 400, EpoQHigh = 1000;
        /// <summary>H6: the mild and mid bands need the tubule to be at least this old (ticks). Tubules never die, so this only silences
        /// the body's start-up dip (kidney tissue O2 about 37/vol for the first 8 hours of every fixture) that otherwise reads as anaemia;
        /// the high band (deep hypoxia) has no such guard.</summary>
        public const int EpoSettleAge = 720;
        /// <summary>Marrow Epo level from which progenitors gather body faster (ProgGrowAAEpo): the first, graded step of the response;
        /// EpoBurstLevel (red cells in the phagocyte windows) is the second. Above 64 (C7).</summary>
        public const int EpoGrowLevel = 100;

        // ---- Skin surface loss (Physiology/WaterSkin.cs): the loss with no skin cells is this many times the designed loss ----
        public const int SkinOpenLossFactor = 3;
        /// <summary>Plasma water per volume unit (Budget.Plasma); the surface loss scales with skin tissue water against it.</summary>
        public const long PlasmaWaterPerVolume = 5000;
        /// <summary>A skin cell grows a second body while younger than this and divides once when it reaches it; every cell then has
        /// exactly one daughter, so births per day equal deaths per day (count / lifespan) whatever this age is.</summary>
        public const int SkinRenewAge = 3800;
        /// <summary>H3: Skin tissue Crowding below which any skin cell without a second body grows one (and then divides by SkinRenew once
        /// past SkinRenewAge): a gap filler. Design crowding = (43 skin + 20 fibroblasts + 5 vessel cells) * 1000 / capacity 90 = 755; one
        /// skin cell missing reads 744. Without it the skin cells that start older than SkinRenewAge die undivided and the count falls
        /// about 12 % in the first 3 days, then stays there (R0 = 1).</summary>
        public const int SkinGapCrowding = 750;
        /// <summary>H3: a mature skin cell renews (divides at SkinRenewAge) only while Skin Crowding is below this (design 755; 4 extra
        /// cells read 800), so an overshoot from the gap filler dies back. Replaces the body-size condition, which Divide checks anyway.</summary>
        public const int SkinCrowdedLevel = 800;

        // ---- Marrow line ----
        public const int ProgenitorBurst = 8;
        /// <summary>Marrow Epo level at which progenitors make red cells (and gather faster). Well above 64: the kernel's integer decay
        /// (v * 16 / 1024) leaves any level below 64 in place for ever, so small residues must stay below this level.</summary>
        public const int EpoBurstLevel = 200;
        /// <summary>H2: progenitor line by a lineage cycle of its age (ticks): ProgCycles cycles of ProgCycleTicks over its 2-day life; in each
        /// cycle phagocytes below ProgPhagocyteUntil, red cells below ProgRedUntil, platelets to the end of the cycle. The cycle is one day,
        /// the lifespan of platelets and phagocytes, so their count (births in the last day) holds one whole cycle of every progenitor
        /// whatever its age: a cohort of progenitors born together no longer swings the counts. Shares as C4's (phagocytes 1350, red 750,
        /// platelets 780 of 2880 gave 156, 157 and 322 a day), moved toward the budget (150, 175, 317): 45 : 28 : 26 % (red not raised further
        /// because the kidney's Epo does not act in the adult at rest; see FIX_H_BLOOD.md).</summary>
        public const int ProgCycles = 2, ProgCycleTicks = 1440, ProgPhagocyteUntil = 655, ProgRedUntil = 1060;
        /// <summary>Progenitor body gathering caps (permille of its own body): enough for the largest burst (8 phagocytes).</summary>
        public const int ProgAaCapPermille = 4300, ProgFaCapPermille = 3800;

        public static readonly CompBudget Kidney = new CompBudget { Id = CKidney, Name = "Kidney", BloodVol = 300, TissueVol = 1000, VesselShare = 350, CapRate = 1024, RedCellO2Rate1024 = KidneyRedCellO2Rate1024, DesignVessels = 5, Capacity = 8, BloodStart = Plasma(300), TissueStart = GasTissue(1000, KidneyTissueO2Normal / 1000, 12) };   // H1: tissue O2 starts at its normal (no start-up Epo burst)
        public static readonly CompBudget Skin = new CompBudget { Id = CSkin, Name = "Skin", BloodVol = 90, TissueVol = 500, VesselShare = 60, CapRate = 512, DesignVessels = 5, Capacity = 90, BloodStart = Plasma(90), TissueStart = Interstitial(500) };   // H10: CapRate 256 -> 512: with no skin cells the open-barrier loss (3x) was limited by capillary water resupply to +45 %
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
            Start = new[] { S.ATP, 8000, S.Glucose, 300, S.FattyAcid, 40, S.O2, KidneyTissueO2Normal / 1000 * 2000, S.Water, 500000 },   // H1: O2 at the tissue normal (was 8000 = 4/vol)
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
