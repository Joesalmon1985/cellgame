namespace Cell.Sim.Scenarios
{
    /// <summary>S08 gestation (LC7, LC12), for fixture "life" (id 4): no outside supply during cleavage; from Budget.ImplantTick the
    /// mother's blood bathes the placenta: every tick the Maternal pool of the outer compartment is held at the adult design blood
    /// composition (Budget.GasBlood: O2 45, CO2 9 (LC16), glucose 10, amino acids 6, fatty acids 2 per volume unit, ...). The mother's
    /// circulation is a reservoir next to a small embryo, so what reaches the embryo is set by the placenta (trophoblast count,
    /// their import rules and the placental conductance), not by a ration. No birth, no other events.</summary>
    [Scenario(8)]
    public sealed class S08Gestation : IScenario
    {
        public string Name => "S08 Gestation";
        public void Define(ScenarioBuilder b)
        {
            b.Name = Name; b.Days = 30;
            var mix = Budget.GasBlood(1000, Budget.MaternalO2PerVol, Budget.MaternalCO2PerVol);
            var level = new long[S.PoolCount];
            for (int k = 0; k + 1 < mix.Length; k += 2) level[mix[k]] = mix[k + 1];
            level[S.CO2] = 1000L * Budget.MaternalCO2PerVol;   // LC16: GasBlood sets CO2 only where the plasma mix lists it (it does not), so it was 0
            b.MaternalLevel(Budget.ImplantTick, 1, Budget.CEmbryoOuter, level);
        }
    }
}
