namespace Cell.Sim.Scenarios
{
    /// <summary>S00 embryo (owner E), on fixture "embryo" (id 2): no outside supply during cleavage; from Budget.ImplantTick the
    /// mother supplies Budget.MaternalPerTick into the Maternal exterior pool of the outer compartment every tick.
    /// The supply-cut control is the same file with an end tick (<see cref="Define(ScenarioBuilder, int)"/>).</summary>
    [Scenario(0)]
    public sealed class S00Embryo : IScenario
    {
        public string Name => "S00 Embryo";
        public void Define(ScenarioBuilder b) => Define(b, 0);

        /// <summary>cutTick &gt; 0: the maternal supply stops at that tick (control).</summary>
        public static void Define(ScenarioBuilder b, int cutTick)
        {
            b.Name = cutTick > 0 ? "S00 Embryo, maternal supply cut at tick " + cutTick : "S00 Embryo"; b.Days = Budget.S00Days;
            b.Maternal(Budget.ImplantTick, 1, Budget.CEmbryoOuter, Budget.MaternalPerTick, cutTick);
        }
    }
}
