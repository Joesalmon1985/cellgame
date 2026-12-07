namespace Cell.Sim
{
    /// <summary>DEFENCE budget (owner: challenge agent D). Types: platelet, phagocyte, lymphocyte. Compartment: Lymph.
    /// Clotting and pathogen numbers (Physiology/DefenseClot.cs, Physiology/DefensePathogen.cs, Rules/DefenseRules.cs).
    /// Per-type Upkeep and the recipes are core numbers, frozen at G1.</summary>
    [BudgetFile(4)]
    public static partial class Budget
    {
        /// <summary>Lymph: 133 lymphocytes and 4 vessel cells (crowding 805 at design). VesselShare 60 and CapRate 1024 (D3; was 20 / 384).
        /// The lymphocytes need about 400 O2 per tick. In the defence fixture (no lung; red cells load from clamped arterial plasma) red
        /// cells unloaded 295 per tick here at share 60 and 366 at share 120, so the fixture clamps Lymph tissue O2 instead (D5);
        /// the integrated adult must check Lymph O2 delivery.</summary>
        public static readonly CompBudget Lymph = new CompBudget { Id = CLymph, Name = "Lymph", BloodVol = 30, TissueVol = 300, VesselShare = 60, CapRate = 1024, DesignVessels = 4, Capacity = 170, BloodStart = GasBlood(30, 40, 15), TissueStart = GasTissue(300, 25, 15) };

        /// <summary>Platelet: light agent while in transit (D14), lifespan 1 day (compressed). At an open breach it is used up in the
        /// plug (Physiology/DefenseClot.cs).</summary>
        public static readonly TypeBudget Platelet = new TypeBudget
        {
            Id = TPlatelet, Name = "Platelet", Family = "Blood", Place = new[] { CAllBlood, 317 },
            BodyAA = 100, BodyFA = 40, LifespanTicks = TicksPerDay,
            VolO2 = 2, VolCO2 = 2, ExRate = 512, Start = new[] { S.O2, 10, S.CO2, 20 },
        };
        /// <summary>Phagocyte: circulating rule cell. Water exchange volume 1 (holds about 5,000 water, not 250,000: a count change must not
        /// swing body water; LOOP_C_WATER.md C6).</summary>
        public static readonly TypeBudget Phagocyte = new TypeBudget
        {
            Id = TPhagocyte, Name = "Phagocyte", Family = "Blood", Place = new[] { CAllBlood, 150 },
            Upkeep = 18, ActionAtp = 2, BodyAA = 400, BodyFA = 100, LifespanTicks = TicksPerDay,
            MixGlucose = 1000, TurnoverAAPerDay = 10,
            VolO2 = 40, VolCO2 = 10, VolWater = 1, VolUrea = 20, VolLactate = 20,
            O2Crit = 5, WaterCrit = 3500, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 200, S.Glucose, 20, S.O2, 40, S.Water, 5000 },
        };
        public static readonly TypeBudget Lymphocyte = new TypeBudget
        {
            Id = TLymphocyte, Name = "Lymphocyte", Family = "Blood", Place = new[] { CLymph, 133 },
            Upkeep = 14, ActionAtp = 1, BodyAA = 300, BodyFA = 100, LifespanTicks = 30 * TicksPerDay, DivisionsPerDayCap = 2,
            MixGlucose = 800, MixFat = 200, TurnoverAAPerDay = 5,
            VolO2 = 40, VolCO2 = 10, VolWater = 1, VolUrea = 20, VolLactate = 20,
            O2Crit = 5, WaterCrit = 3500, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 150, S.Glucose, 20, S.O2, 400, S.Water, 5000, S.AminoAcid, 20, S.FattyAcid, 5 },
        };

        // ---- Bleeding and clotting (Physiology/DefenseClot.cs) ----
        /// <summary>The Skin capillary is breached while its Damage signal is at or above this level (an injury adds its damage there).
        /// While breached the level does not decay by itself; only platelets lower it. Inflammation never raises Damage this high.</summary>
        public const int BreachDamageLevel = 2000;
        /// <summary>Share of the Skin capillary pool (every substance, and each blood cell in it with this chance) lost per tick through
        /// BodySurface while the breach is open, permille.</summary>
        public const int BleedPermillePerTick = 30;
        /// <summary>Damage removed from the breach by each platelet that reaches it (the platelet is used up in the plug).</summary>
        public const int PlugPerPlatelet = 100;

        // ---- Pathogen (Physiology/DefensePathogen.cs). Pathogen load is NOT matter (D1): a per-pool count outside the matter ledger. ----
        /// <summary>Growth per tick, per 1024 of the load (about 0.6 %; doubling about 2 hours).</summary>
        public const int PathogenGrowth1024 = 6;
        /// <summary>Carrying capacity per pool: no growth above it.</summary>
        public const long PathogenCapPerPool = 4000000;
        /// <summary>Share of every tissue pool's load drained to the Lymph tissue pool per tick, per 1024 (lymph flow carries antigen to the nodes).</summary>
        public const int PathogenDrain1024 = 4;
        /// <summary>Entry from the environment into the Skin tissue pool per tick with no skin barrier at all; it scales down linearly to 0 at
        /// barrier PathogenBarrierClosed (C's WaterSkin.BarrierPermille).</summary>
        public const int PathogenEnvPerTick = 2, PathogenBarrierClosed = 800;
        /// <summary>Harm: each rule cell in a tissue pool with at least PathogenHarmMin load takes load / PathogenHarmDiv damage per tick
        /// (at most PathogenHarmMax); damage 1,000 = death with cause Pathogen.</summary>
        public const long PathogenHarmMin = 5000, PathogenHarmDiv = 5000; public const int PathogenHarmMax = 50;
        /// <summary>Inflammation: an infected tissue pool and its capillary hold a Damage signal of at least load / PathogenInflameDiv
        /// (at most PathogenInflameCap, below BreachDamageLevel so an infection never bleeds).</summary>
        public const long PathogenInflameDiv = 10; public const int PathogenInflameCap = 1500;
        /// <summary>Organism death by overwhelming infection when the total load of all pools reaches this (criterion 40).</summary>
        public const long SepsisLoad = 1000000;

        // ---- Immune cell rules (Rules/DefenseRules.cs) ----
        /// <summary>Phagocytes and lymphocytes burn fuel only while holding at least this much O2 (largest burn: 3 glucose = 18 O2, or one
        /// fatty acid = 23 O2), so a burn never takes the cell below its O2 need threshold (5).</summary>
        public const int ImmuneO2Reserve = 30;
        /// <summary>A phagocyte in a capillary leaves the blood into the tissue when the capillary's Damage signal is at least this;
        /// it goes back to blood once the tissue Damage is below it and the tissue is not crowded.</summary>
        public const int PhagocyteRecruitDamage = 50;
        /// <summary>Lymph Damage (inflammation from drained pathogen, Physiology/DefensePathogen.cs) at which lymphocytes that find no pathogen
        /// left to kill grow and divide (clonal expansion).</summary>
        public const int LymphActivateDamage = 10;
        /// <summary>Drained pathogen per unit of Lymph Damage signal added (antigen signal at the lymph nodes).</summary>
        public const long LymphAntigenDiv = 2;
        /// <summary>Lymph crowding below which lymphocytes renew at rest (design: 137 cells / 170 = 805), and the ceiling of clonal expansion.</summary>
        public const int LymphHomeoCrowding = 800, LymphActiveCrowding = 2000;
        /// <summary>H11: help signal (Morphogen channel, decay 32/1024) each activated lymphocyte adds to the Skin tissue per tick, the
        /// level from which phagocytes there kill KillHelpedQuantum per action instead of 50. 133 lymphocytes hold about 133 * 32 = 4,256.</summary>
        public const int LymphHelpQuantum = 1, PhagocyteHelpLevel = 500, KillHelpedQuantum = 100;
        /// <summary>H11: Lymph Damage from which lymphocytes help (acute antigen) instead of expanding; they expand as it decays from here
        /// to LymphActivateDamage after the load is gone.</summary>
        public const int LymphHelpDamage = 1000;
        /// <summary>H9: age from which a resting lymphocyte grows and may divide (renewal). Lifespan 30 days with 10 % jitter (death from day 27),
        /// so only cells in their last days are eligible: a crowding dip then gets a handful of divisions, not one per lymphocyte.</summary>
        public const int LymphRenewAge = 26 * TicksPerDay;
    }
}
