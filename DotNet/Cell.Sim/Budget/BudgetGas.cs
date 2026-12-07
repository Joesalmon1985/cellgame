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
        public const int AirConductance = 5000;           // N3 (was 1900): the adult breathes about 10-15 work at rest; 10 x 20 alveolar x 5 = 1000/1024, so Air exchange is near full at rest, full when driven or at 0 % air
        /// <summary>O2 amount per volume unit in the Lung capillary pool at equilibrium with Air at 100% of normal O2. N3: was 60. The lung
        /// plasma sits a fixed amount (the body's O2 use / lung volume) below this target, so a higher target keeps more of the
        /// arterial O2 at 60 % air (linear carriage stands in for the flat top of the haemoglobin curve).</summary>
        public const int AirO2Conc = 75;
        public const int NormalAirO2Percent = 100;
        /// <summary>A11: plasma-to-tissue O2 exchange runs at this share (per 1024) of the capillary rate (little dissolved O2);
        /// red cells unload the rest directly to tissue. Other substances use the full rate.</summary>
        public const int PlasmaO2CapShare1024 = 64;

        // ---- Gas rule thresholds and quanta (GasRules.cs reads these; owner A) ----
        /// <summary>Small structural cells (vessel lining, alveolar) burn fuel when ATP falls below this.</summary>
        public const int SmallAtpLow = 400;
        /// <summary>Working muscle (heart, breathing): glucose below MuscleAtpLow, fat below MuscleAtpRefill; contraction needs MuscleAtpReserve.</summary>
        public const int MuscleAtpLow = 6000, MuscleAtpRefill = 10000, MuscleAtpReserve = 4000;
        /// <summary>Heart contraction work per action at rest and under Neural drive; ATP per resting action (driven costs scale with work).</summary>
        public const int HeartWorkRest = 15, HeartWorkDriven = 24, HeartContractAtp = 750;
        /// <summary>Breathing contraction work per action at rest and under Neural drive; ATP per resting action.</summary>
        public const int BreathWorkRest = 10, BreathWorkDriven = 24, BreathContractAtp = 200;
        public const int NeuronAtpLow = 5000, GliaAtpLow = 1500;
        /// <summary>N1: lactate burnt per neuron action (was 300). A large burn took 900 O2 out of the cell at once and, with every
        /// brain neuron burning on the same tick, emptied the shared brain tissue pool, so the last neurons fell below O2Crit at 60 % air.
        /// 150 was tried: it left too few actions for lactate uptake and one neuron starved on the first S01 morning (seed 3).</summary>
        public const int NeuronBurnLactate = 200, NeuronTakeLactate = 600;
        /// <summary>N4: neuron O2 store and need (were VolO2 150, O2Crit 1900). The smaller store shortens the brain's O2 reserve so all
        /// neurons die within 30 ticks at 0 % air (K27); the need (19.5 per volume of tissue) stays below the lowest neuron O2 at 60 % air
        /// (2115-2209 just after a burn, seeds 1-3).</summary>
        public const int NeuronO2Crit = 1950, NeuronVolO2 = 100;
        /// <summary>N6: glia O2 need (was 300, 1.5 per volume of tissue); 5 per volume, still far below their 60 % air level.
        /// N8: glia CO2 tolerance 12000 -> 80000 (400 per volume; astrocytes buffer the brain's acid). With brain flow stopped, dying
        /// neurons release their O2 and CO2 into the tissue, so the last glia rose back above their O2 need and died of Waste instead.</summary>
        public const int GliaO2Crit = 1000, GliaCO2Crit = 80000;
        /// <summary>I3: working muscle burns fat only with at least this much fatty acid in hand (a one-unit burn would block uptake).</summary>
        public const int MuscleFatBurnMin = 30;
        /// <summary>I3: working muscle takes fatty acid only while its pool holds at least this (x1000 per volume); trickle uptake blocked glucose uptake and contraction.</summary>
        public const int MuscleFatPoolMin = 1000;
        /// <summary>I5: heart takes lactate only while its pool holds at least this (x1000 per volume).</summary>
        public const int HeartLactatePoolMin = 2000;
        /// <summary>N11: heart lactate per burn and its lactate exchange volume. With VolLactate 50 a heart cell held about 270 lactate at the
        /// tissue's 5400 per volume, and an absorbed load leaked back out by the next tick's exchange; one burn of 270 (4,000 ATP) did not cover
        /// the 3,500 upkeep plus contraction, so with fat cells removed in S02 both heart cells died of Energy beside 5,400 tissue lactate.</summary>
        public const int HeartLactateBurn = 800, HeartVolLactate = 300;
        /// <summary>N11: heart muscle takes glucose only while its pool holds at least this (x1000 per volume). Without it, a heart with a
        /// glucose-poor tissue spent every action absorbing a few units and stopped contracting (S02, fat cells removed, tick 1968).</summary>
        public const int HeartGlucosePoolMin = 1000;
        /// <summary>Glia ferment glucose to lactate while the brain tissue lactate concentration (permille units) is below this.</summary>
        public const int GliaLactateTarget = 3000;   // I4: was 6000; at or below the fasting blood lactate (ketone stand-in) so glia spare glucose
        /// <summary>Reflex: sensing thresholds on the blood across the neuron's wall (concentration x1000), drive added per action,
        /// relay level and drive, and the Neural drive level at which a muscle switches to its driven rate.</summary>
        /// <summary>S04: low-oxygen challenge start tick, duration (12 hours) and air O2 percent.</summary>
        public const int S04Start = 240, S04Duration = 720, S04LowPercent = 60;
        /// <summary>I2: resting drive per idle neuron action into the Lung pool, and the drive level at which breathing muscle keeps its resting rhythm ahead of fuel storage.</summary>
        public const int NeuronToneDrive = 1, BreathToneLevel = 10;
        /// <summary>N3/N5: SenseO2Low scaled with AirO2Conc (34000 x 75/60, between the rest and the 60 % brain blood O2); RelayDrive 64 -> 128
        /// (the Heart motor neuron is gone, so the relay cannot re-excite itself; the Lung relay alone now keeps the Heart drive above DriveToMuscle).</summary>
        /// <summary>N9: exertion feed-forward. A vessel-lining cell whose pool carries Demand sends ExertionDrive per action to the Brain pool
        /// (6 in Muscle: about 6 x 8 x 4 = 190, kept below RelayLevel); a brain neuron whose pool drive is at least ExertionRelayLevel (and below
        /// RelayLevel) sends ExertionRelayDrive to the Lung, which lifts the Lung drive above DriveToMuscle and RelayLevel (breathing and heart).</summary>
        public const int ExertionDrive = 8, ExertionRelayLevel = 60, ExertionRelayDrive = 24;
        public const int SenseO2Low = 42000, SenseCO2High = 20000, SenseDrive = 40, RelayLevel = 260, RelayDrive = 128, DriveToMuscle = 60;

        // ---- Gas concentration scale (amount per volume unit) of the designed steady state ----
        // Arterial O2 about 45, venous about 40, organ tissue 15-35; CO2 about 15 in the lung, 20-35 in tissue.
        /// <summary>Starting blood pool mix for gas-loop compartments: standard plasma with O2 and CO2 at the designed levels.</summary>
        public static long[] GasBlood(long vol, long o2, long co2) => WithGas(Plasma(vol), vol, o2, co2);
        public static long[] GasTissue(long vol, long o2, long co2) => WithGas(Interstitial(vol), vol, o2, co2);
        static long[] Lactated(long[] mix, long vol, long lac) { for (int k = 0; k + 1 < mix.Length; k += 2) if (mix[k] == S.Lactate) mix[k + 1] = lac * vol; return mix; }
        static long[] WithGas(long[] mix, long vol, long o2, long co2)
        {
            for (int k = 0; k + 1 < mix.Length; k += 2) { if (mix[k] == S.O2) mix[k + 1] = o2 * vol; if (mix[k] == S.CO2) mix[k + 1] = co2 * vol; }
            return mix;
        }

        // Blood 5,300: Arterial 700, Venous 270, Lung capillary 2,000 (CO2 leaves at the lung in proportion to its volume),
        // organ capillaries 2,330 (Brain 600 and Heart 500 enlarged: their cells' gas need sets the capillary-tissue exchange).
        // N3: Arterial O2 start 45 -> 55 and red-cell O2 start 6 x 50 -> 6 x 60, the steady state with AirO2Conc 75.
        public static readonly CompBudget Arterial = new CompBudget { Id = CArterial, Name = "Arterial", BloodVol = 700, BloodStart = GasBlood(700, 55, 15) };
        public static readonly CompBudget Venous = new CompBudget { Id = CVenous, Name = "Venous", BloodVol = 270, BloodStart = GasBlood(270, 40, 20) };
        public static readonly CompBudget Lung = new CompBudget { Id = CLung, Name = "Lung", BloodVol = 2000, TissueVol = 300, CapRate = 512, DesignVessels = 5, Capacity = 40, BloodStart = GasBlood(2000, 45, 15), TissueStart = Lactated(GasTissue(300, 40, 15), 300, 5) };
        public static readonly CompBudget Brain = new CompBudget { Id = CBrain, Name = "Brain", BloodVol = 600, TissueVol = 600, VesselShare = 300, CapRate = 1024, DesignVessels = 5, Capacity = 30, BloodStart = GasBlood(600, 40, 20), TissueStart = Lactated(GasTissue(600, 25, 30), 600, 5) };
        public static readonly CompBudget Heart = new CompBudget { Id = CHeart, Name = "Heart", BloodVol = 500, TissueVol = 400, VesselShare = 150, CapRate = 1024, DesignVessels = 4, Capacity = 15, BloodStart = GasBlood(500, 40, 20), TissueStart = Lactated(GasTissue(400, 25, 30), 400, 5) };

        public static readonly TypeBudget RedCell = new TypeBudget
        {
            Id = TRedCell, Name = "RedCell", Family = "Blood", Place = new[] { CAllBlood, 2100 },
            BodyAA = 200, BodyFA = 50, LifespanTicks = 12 * TicksPerDay,
            VolO2 = 6, VolCO2 = 30, ExRate = 768, Start = new[] { S.O2, 6 * 60, S.CO2, 30 * 17 },
        };
        public static readonly TypeBudget Neuron = new TypeBudget
        {
            Id = TNeuron, Name = "Neuron", Family = "Nerve", Place = new[] { CBrain, 10, CLung, 2 },
            Upkeep = 1300, ActionAtp = 100, BodyAA = 3000, BodyFA = 1500, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 30,
            VolO2 = NeuronVolO2, VolCO2 = 300, VolWater = 50, VolUrea = 20, VolLactate = 0, ExRate = 1024,
            O2Crit = NeuronO2Crit, WaterCrit = 175000, CO2Crit = 18000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 6000, S.Lactate, 1200, S.O2, NeuronVolO2 * 30, S.CO2, 300 * 35, S.Water, 250000, S.AminoAcid, 30 },
        };
        public static readonly TypeBudget Glia = new TypeBudget
        {
            Id = TGlia, Name = "Glia", Family = "Nerve", Place = new[] { CBrain, 5, CLung, 2 },
            Upkeep = 600, ActionAtp = 30, BodyAA = 1500, BodyFA = 600, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 20,
            VolO2 = 200, VolCO2 = 200, VolWater = 50, VolUrea = 20, VolLactate = 20, ExRate = 1024,
            O2Crit = GliaO2Crit, WaterCrit = 175000, CO2Crit = GliaCO2Crit, LactateCrit = 6000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 3000, S.Glucose, 600, S.O2, 200 * 15, S.CO2, 200 * 35, S.Water, 250000 },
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
            Start = new[] { S.ATP, 400, S.Glucose, 20, S.O2, 600, S.Water, 250000 },
        };
        public static readonly TypeBudget HeartMuscle = new TypeBudget
        {
            Id = THeartMuscle, Name = "HeartMuscle", Family = "Structure", Place = new[] { CHeart, 2 },
            Upkeep = 3500, ActionAtp = 500, BodyAA = 5000, BodyFA = 1500, LifespanTicks = 0,
            MixGlucose = 300, MixFat = 700, TurnoverAAPerDay = 50,
            VolO2 = 600, VolCO2 = 400, VolWater = 50, VolUrea = 20, VolLactate = HeartVolLactate, ExRate = 1024,
            O2Crit = 600, WaterCrit = 175000, CO2Crit = 24000, LactateCrit = 6000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 20000, S.Glucose, 300, S.FattyAcid, 300, S.O2, 600 * 15, S.CO2, 400 * 35, S.Water, 250000 },
        };
    }
}
