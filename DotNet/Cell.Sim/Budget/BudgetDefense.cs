namespace Cell.Sim
{
    /// <summary>DEFENCE budget (owner: challenge agent D). Types: platelet, phagocyte, lymphocyte. Compartment: Lymph.
    /// Per-type Upkeep and the recipes are core numbers, frozen at G1.</summary>
    [BudgetFile(4)]
    public static partial class Budget
    {
        public static readonly CompBudget Lymph = new CompBudget { Id = CLymph, Name = "Lymph", BloodVol = 30, TissueVol = 300, VesselShare = 20, CapRate = 384, DesignVessels = 4, Capacity = 170, BloodStart = Plasma(30), TissueStart = Interstitial(300) };

        /// <summary>Platelet: light agent while in transit (D14), lifespan 1 day (compressed).</summary>
        public static readonly TypeBudget Platelet = new TypeBudget
        {
            Id = TPlatelet, Name = "Platelet", Family = "Blood", Place = new[] { CAllBlood, 317 },
            BodyAA = 100, BodyFA = 40, LifespanTicks = TicksPerDay,
            VolO2 = 2, VolCO2 = 2, ExRate = 512, Start = new[] { S.O2, 10, S.CO2, 20 },
        };
        public static readonly TypeBudget Phagocyte = new TypeBudget
        {
            Id = TPhagocyte, Name = "Phagocyte", Family = "Blood", Place = new[] { CAllBlood, 150 },
            Upkeep = 18, ActionAtp = 2, BodyAA = 400, BodyFA = 100, LifespanTicks = TicksPerDay,
            MixGlucose = 1000, TurnoverAAPerDay = 10,
            VolO2 = 10, VolCO2 = 10, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 5, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 200, S.Glucose, 20, S.O2, 40, S.Water, 250000 },
        };
        public static readonly TypeBudget Lymphocyte = new TypeBudget
        {
            Id = TLymphocyte, Name = "Lymphocyte", Family = "Blood", Place = new[] { CLymph, 133 },
            Upkeep = 14, ActionAtp = 1, BodyAA = 300, BodyFA = 100, LifespanTicks = 30 * TicksPerDay, DivisionsPerDayCap = 2,
            MixGlucose = 800, MixFat = 200, TurnoverAAPerDay = 5,
            VolO2 = 10, VolCO2 = 10, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 5, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 150, S.Glucose, 20, S.O2, 40, S.Water, 250000 },
        };
    }
}
