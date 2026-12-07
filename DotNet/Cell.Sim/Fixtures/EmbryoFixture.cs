namespace Cell.Sim.Fixtures
{
    /// <summary>Embryo fixture (owner E, id 2, "embryo"): the embryo graph with its starting fluid and exactly ONE cell, the
    /// founding Blastomere (zygote) in the outer compartment, placed by the labelled fixture builder at tick 0. Every other
    /// cell appears by Divide or Differentiate. No clamps, no test boundaries.</summary>
    [Fixture(2)]
    public sealed class EmbryoFixture : IFixture
    {
        public string Name => "embryo";
        public const int Capacity = 4096;
        public World Build(ulong seed, Registry reg)
        {
            var fb = new FixtureBuilder(reg, Graph.Embryo, seed, Capacity);
            fb.Spawn(Budget.TBlastomere, Budget.CEmbryoOuter);
            return fb.Build();
        }
    }
}
