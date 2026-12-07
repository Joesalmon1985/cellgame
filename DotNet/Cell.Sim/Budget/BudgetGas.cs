namespace Cell.Sim
{
    /// <summary>GAS AND CIRCULATION budget (owner: loop agent A). Types: red cell, neuron, glia, vessel lining, alveolar,
    /// heart muscle. Compartments: Arterial, Venous, Lung, Brain, Heart. Circulation and breathing constants.
    /// Per-type Upkeep and the recipes are core numbers, frozen at G1 (change only via the master).</summary>
    [BudgetFile(1)]
    public static partial class Budget
    {
        // ---- Compartment ids (adult graph) ----
        public const int CArterial = 0, CVenous = 1, CLung = 2, CBrain = 3, CHeart = 4, CGut = 5, CLiver = 6, CKidney = 7,
            CMuscle = 8, CFat = 9, CSkin = 10, CMarrow = 11, CPancreas = 12, CLymph = 13;
        /// <summary>Place pseudo-compartment: distribute over all blood pools in proportion to blood volume.</summary>
        public const int CAllBlood = -1;

        // ---- Type ids (adult) ----
        public const int TRedCell = 1, TPlatelet = 2, TPhagocyte = 3, TLymphocyte = 4, TNeuron = 5, TGlia = 6, TVesselLining = 7,
            TSkin = 8, TFibroblast = 9, TFatCell = 10, TGutLining = 11, TAlveolar = 12, TSkeletalMuscle = 13, THeartMuscle = 14,
            TLiverCell = 15, TKidneyTubule = 16, TBetaCell = 17, TBloodStem = 18, TProgenitor = 19;

        // ---- Circulation (cell-driven): cardiac output per tick = heart work (previous tick) * FlowPerHeartWork ----
        public const int FlowPerHeartWork = 25;           // resting: 2 heart cells * quantum 10 = 20 work -> 500 volume/tick
        public const int RestingCardiacOutput = 500;      // paper value (blood volume 5000 -> circuit about 10 ticks)
        /// <summary>Breathing: Air exchange fraction per 1024 = min(1024, lungWork * gasSurfaceCells * AirConductance / 1000).</summary>
        public const int AirConductance = 853;            // resting: 3 breathing cells * 10 work * 20 alveolar -> about 512/1024
        /// <summary>O2 amount per volume unit in the Lung capillary pool at equilibrium with Air at 100% of normal O2.</summary>
        public const int AirO2Conc = 60;
        public const int NormalAirO2Percent = 100;

        public static readonly CompBudget Arterial = new CompBudget { Id = CArterial, Name = "Arterial", BloodVol = 1000, BloodStart = Plasma(1000) };
        public static readonly CompBudget Venous = new CompBudget { Id = CVenous, Name = "Venous", BloodVol = 2000, BloodStart = Plasma(2000) };
        public static readonly CompBudget Lung = new CompBudget { Id = CLung, Name = "Lung", BloodVol = 500, TissueVol = 300, CapRate = 512, DesignVessels = 5, Capacity = 40, BloodStart = Plasma(500), TissueStart = Interstitial(300) };
        public static readonly CompBudget Brain = new CompBudget { Id = CBrain, Name = "Brain", BloodVol = 210, TissueVol = 600, VesselShare = 140, CapRate = 512, DesignVessels = 5, Capacity = 30, BloodStart = Plasma(210), TissueStart = Interstitial(600) };
        public static readonly CompBudget Heart = new CompBudget { Id = CHeart, Name = "Heart", BloodVol = 60, TissueVol = 200, VesselShare = 40, CapRate = 512, DesignVessels = 4, Capacity = 15, BloodStart = Plasma(60), TissueStart = Interstitial(200) };

        public static readonly TypeBudget RedCell = new TypeBudget
        {
            Id = TRedCell, Name = "RedCell", Family = "Blood", Place = new[] { CAllBlood, 2100 },
            BodyAA = 200, BodyFA = 50, LifespanTicks = 12 * TicksPerDay,
            VolO2 = 30, VolCO2 = 10, ExRate = 768, Start = new[] { S.O2, 600, S.CO2, 100 },
        };
        public static readonly TypeBudget Neuron = new TypeBudget
        {
            Id = TNeuron, Name = "Neuron", Family = "Nerve", Place = new[] { CBrain, 10, CHeart, 1, CLung, 1 },
            Upkeep = 1300, ActionAtp = 100, BodyAA = 3000, BodyFA = 1500, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 30,
            VolO2 = 150, VolCO2 = 100, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 100, WaterCrit = 175000, CO2Crit = 6000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 4000, S.Glucose, 200, S.O2, 800, S.Water, 250000, S.AminoAcid, 30 },
        };
        public static readonly TypeBudget Glia = new TypeBudget
        {
            Id = TGlia, Name = "Glia", Family = "Nerve", Place = new[] { CBrain, 7 },
            Upkeep = 600, ActionAtp = 30, BodyAA = 1500, BodyFA = 600, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 20,
            VolO2 = 80, VolCO2 = 60, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 60, WaterCrit = 175000, CO2Crit = 4000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 2000, S.Glucose, 200, S.O2, 400, S.Water, 250000, S.Glycogen, 2000 },
        };
        public static readonly TypeBudget VesselLining = new TypeBudget
        {
            Id = TVesselLining, Name = "VesselLining", Family = "Structure",
            Place = new[] { CLung, 5, CBrain, 5, CHeart, 4, CGut, 5, CLiver, 5, CKidney, 5, CMuscle, 6, CFat, 4, CSkin, 5, CMarrow, 4, CPancreas, 3, CLymph, 4 },
            Upkeep = 40, ActionAtp = 4, BodyAA = 1000, BodyFA = 300, LifespanTicks = 0,
            MixGlucose = 600, MixFat = 400, TurnoverAAPerDay = 20,
            VolO2 = 30, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 20, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 120, S.Water, 250000 },
        };
        public static readonly TypeBudget Alveolar = new TypeBudget
        {
            Id = TAlveolar, Name = "Alveolar", Family = "Structure", Place = new[] { CLung, 20 },
            Upkeep = 60, ActionAtp = 6, BodyAA = 800, BodyFA = 300, LifespanTicks = 0,
            MixGlucose = 700, MixFat = 300, TurnoverAAPerDay = 20,
            VolO2 = 30, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 20, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 400, S.Glucose, 20, S.O2, 120, S.Water, 250000 },
        };
        public static readonly TypeBudget HeartMuscle = new TypeBudget
        {
            Id = THeartMuscle, Name = "HeartMuscle", Family = "Structure", Place = new[] { CHeart, 2 },
            Upkeep = 3500, ActionAtp = 500, BodyAA = 5000, BodyFA = 1500, LifespanTicks = 0,
            MixGlucose = 300, MixFat = 700, TurnoverAAPerDay = 50,
            VolO2 = 300, VolCO2 = 200, VolWater = 50, VolUrea = 20, VolLactate = 50,
            O2Crit = 200, WaterCrit = 175000, CO2Crit = 10000, LactateCrit = 6000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 8000, S.Glucose, 200, S.FattyAcid, 50, S.O2, 2000, S.Water, 250000 },
        };
    }
}
