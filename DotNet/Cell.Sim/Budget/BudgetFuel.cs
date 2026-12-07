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

        // ---- Fuel-loop thresholds read by FuelRules (B1-B6 in DECISIONS). Concentrations are PoolConc units
        // (amount * 1000 / volume): standard plasma glucose 10/vol = 10000, fatty acid 2/vol = 2000, amino acid 6/vol = 6000.
        /// <summary>Beta cells secrete Insulin in two tiers read from their own tissue glucose: fed (at or above FuelGlucoseHigh,
        /// FuelInsulinPerAction) and basal (at or above FuelGlucoseBasal, FuelInsulinBasalPerAction). Below basal glucose they
        /// stop, Insulin decays, and the liver releases glucose (a one-hormone stand-in for glucagon).</summary>
        public const int FuelGlucoseHigh = 13000, FuelGlucoseBasal = 9000, FuelBetaBasal = 8500;   // G1: fed tier 11000 -> 13000; beta basal tier 9000 -> FuelBetaBasal (FuelGlucoseBasal stays the muscle fed-uptake level)
        public const int FuelInsulinPerAction = 1500, FuelInsulinBasalPerAction = 500;   // G1: fed tier 4000 -> 1500, basal 400 -> 500 (graded: shorter insulin tail after meals)
        /// <summary>G1: graded secretion: two more tiers (mid between basal and fed, and a trickle below basal), so Insulin
        /// rises and falls with glucose instead of switching between 0 and the fed level.</summary>
        public const int FuelGlucoseMid = 10500, FuelInsulinMidPerAction = 1000, FuelGlucoseTrickle = 7000, FuelInsulinTricklePerAction = 200;
        /// <summary>G2: liver release graded by Insulin (the beta cells are the body's arterial glucose sensor; the liver's own
        /// tissue and sinusoid glucose carry its own output). Below FuelInsulinRelease1 the liver exports glucose and releases
        /// glycogen in quantum Q1; below FuelInsulinRelease2, Q2; below FuelInsulinRelease3, Q3.</summary>
        /// <summary>G2: counter-regulation: the liver also releases (Q2) and exports while its own tissue glucose is below this.</summary>
        public const int FuelLiverCounterGlu = 8000;
        /// <summary>G8: each release tier stops while the liver's own tissue glucose is at or above its ceiling.</summary>
        public const int FuelLiverCeiling1 = 25000, FuelLiverCeiling2 = 32000, FuelLiverCeiling3 = 40000;
        public const int FuelInsulinRelease1 = 300, FuelInsulinRelease2 = 150, FuelInsulinRelease3 = FuelInsulinBasal;
        public const int FuelLiverReleaseQ1 = 250, FuelLiverReleaseQ2 = 500, FuelLiverReleaseQ3 = 900, FuelLiverExportQ = 1000;
        /// <summary>Insulin in a tissue pool at or above FuelInsulinFed: fed (store glycogen and fat, burn glucose first, no lipolysis).
        /// Below FuelInsulinBasal: glucose is low (liver releases glycogen, exports glucose, makes glucose from amino acids).
        /// Since R11 (decay rounds up) Insulin reaches 0 when beta cells stop secreting.</summary>
        public const int FuelInsulinFed = 500, FuelInsulinBasal = 60;
        /// <summary>Liver takes up glucose above this tissue glucose (fed).</summary>
        public const int FuelGlucoseTake = 10500;
        /// <summary>Muscle, fat and gut lining take glucose from their pool only at or above this (glucose sparing in fasting).</summary>
        public const int FuelGlucoseUptakeFloor = 7000;
        /// <summary>G4: gut lining glucose take (lumen) and export (capillary) quantum, kept at 600 (250-300 left glucose and fat
        /// in the lumen: the gut action budget is too small). Absorption is paced by GutGlucoseBloodMax instead.</summary>
        public const int GutGlucoseQuantum = 600;
        /// <summary>G4: gut lining takes lumen glucose only while its capillary glucose is below this, so absorption is paced by gut
        /// blood flow (about 2,000-3,000 per tick at resting cardiac output) instead of emptying a meal in under an hour.</summary>
        public const int GutGlucoseBloodMax = 100000;
        /// <summary>Gut lining short of ATP feeds on pool glucose down to this (it eats fatty acid first when there is some).</summary>
        public const int GutGlucoseFloor = 3000;
        /// <summary>J1: gut lining at or above this age (three quarters of its design lifespan) grows to a dividing body even when the gut is
        /// crowded (rules GutPrimeAA/FA). Without it a full gut (30 lining + 10 other cells = crowding 500, the roomy limit) never
        /// grows, so a cohort of same-age lining cells dies together with nobody ready to divide (seed 3, FIX_J_GUT.md).</summary>
        public const int GutPrimeAge = TicksPerDay * 3 / 8;
        /// <summary>Fat cells release fatty acid (when Insulin is low) while their pool's fatty acid is below this.</summary>
        public const int FuelFattyRelease = 30000, FuelFattyReleaseFast = 120000;   // G17: fast (Insulin low) release level
        /// <summary>Glycogen per cell above which liver and muscle stop storing.</summary>
        public const int LiverGlycogenCap = 100000, MuscleGlycogenCap = 24000;
        /// <summary>Neural drive level in a muscle's pool at or above which it contracts harder (breathing reflex, exertion).</summary>
        public const int MuscleDriveLevel = 20;
        /// <summary>Ketone stand-in (B13-B15): once its glycogen is below FuelKetoGlycogen (fasting), the liver takes fatty acid
        /// (when Insulin is low) and runs KetoStandIn (fatty acid -> 5 lactate) while its tissue pool lactate is below
        /// FuelKetoTarget, in actions of FuelKetoQuantum, and exports the lactate to its pool.</summary>
        public const int FuelKetoTarget = 30000, FuelKetoQuantum = 150, FuelKetoGlycogen = 1000;   // G9: quantum 400 -> 150 (one action burned 3,200 O2 and killed liver cells of Oxygen)
        /// <summary>G7: the liver exports ketone stand-in lactate only from this cell level up (one KetoStandIn action makes 2,000);
        /// at 400 it pumped out, every other tick, the lactate it had taken up passively from its pool (about 300-600).</summary>
        public const int FuelKetoExportMin = 1500;
        /// <summary>G11: fasting Cori action size (glucose per action; takes twice as much lactate).</summary>
        public const int FuelCoriFastQuantum = 750;   // G15: 375 -> 750
        /// <summary>G13: muscle glycogen to lactate in a fast (Cori), per action; 10 before G13.</summary>
        public const int MuscleFastQuantum = 40;
        /// <summary>G26: glucose turned to lactate (glycolysis by-product, R32) with each Demand contraction of skeletal muscle.</summary>
        public const int MuscleWorkLactateQuantum = 50;
        /// <summary>G17: fat cell lipolysis and fatty-acid export quantum when unfed; 120 before G17.</summary>
        public const int FatReleaseQuantum = 240;
        /// <summary>The liver takes lactate for gluconeogenesis (Cori) only at or above this tissue lactate, above the ketone
        /// target, so the ketone stand-in is never turned back into glucose (no fat-to-glucose path, B14).</summary>
        public const int FuelCoriLactate = FuelKetoTarget + 12000;   // G10: 2 x 12,000 before G10 (target 12,000 -> 30,000)

        public static readonly CompBudget Gut = new CompBudget { Id = CGut, Name = "Gut", BloodVol = 135, TissueVol = 400, ExteriorVol = 2000, VesselShare = 90, CapRate = 512, DesignVessels = 5, Capacity = 80, BloodStart = Plasma(135), TissueStart = Interstitial(400),
            ExteriorStart = new long[] { S.Glucose, 300000, S.AminoAcid, 100000, S.FattyAcid, 50000, S.Water, 3000000, S.Mineral, 5000 } }; // lumen holds the last meal at tick 0
        public static readonly CompBudget Liver = new CompBudget { Id = CLiver, Name = "Liver", BloodVol = 300, TissueVol = 600, VesselShare = 200, CapRate = 1024, DesignVessels = 5, Capacity = 20, BloodStart = Plasma(300), TissueStart = Interstitial(600) };
        public static readonly CompBudget Muscle = new CompBudget { Id = CMuscle, Name = "Muscle", BloodVol = 195, TissueVol = 1500, VesselShare = 130, CapRate = 768, DesignVessels = 6, Capacity = 40, BloodStart = Plasma(195), TissueStart = Interstitial(1500) };
        public static readonly CompBudget Fat = new CompBudget { Id = CFat, Name = "Fat", BloodVol = 120, TissueVol = 800, VesselShare = 60, CapRate = 768, DesignVessels = 4, Capacity = 40, BloodStart = Plasma(120), TissueStart = Interstitial(800) };
        public static readonly CompBudget Pancreas = new CompBudget { Id = CPancreas, Name = "Pancreas", BloodVol = 15, TissueVol = 40, VesselShare = 30, CapRate = 1024, DesignVessels = 3, Capacity = 8, BloodStart = Plasma(15), TissueStart = Interstitial(40) };

        public static readonly TypeBudget FatCell = new TypeBudget
        {
            Id = TFatCell, Name = "FatCell", Family = "Structure", Place = new[] { CFat, 25 },
            Upkeep = 35, ActionAtp = 5, BodyAA = 600, BodyFA = 800, LifespanTicks = 0,
            MixGlucose = 300, MixFat = 700, TurnoverAAPerDay = 10,
            VolO2 = 30, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 120, S.Water, 250000, S.StoredFat, 800000 },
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
            Start = new[] { S.ATP, 4000, S.Glucose, 200, S.FattyAcid, 30, S.O2, 1000, S.Water, 250000, S.Glycogen, 20000 },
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
