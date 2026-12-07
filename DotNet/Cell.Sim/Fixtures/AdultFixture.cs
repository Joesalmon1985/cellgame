namespace Cell.Sim.Fixtures
{
    /// <summary>The integrated adult body (agent I, gate G2): the 19 working types placed at their budgeted counts on the
    /// adult graph, pools filled from the compartment budgets. No clamps, no test boundaries, no sources except the named
    /// interfaces (Air, GutLumen, Urine, BodySurface) driven by the scenario.</summary>
    [Fixture(1)]
    public sealed class AdultFixture : IFixture
    {
        public string Name => "adult";

        public World Build(ulong seed, Registry reg) => BuildAdult(seed, reg);

        public static World BuildAdult(ulong seed, Registry reg = null, int capacity = 6000)
        {
            reg = reg ?? Registry.Default;
            var fb = new FixtureBuilder(reg, Graph.Adult, seed, capacity);
            foreach (var kv in reg.TypeBudgets)
                if (kv.Key >= 1 && kv.Key <= 19) fb.PlaceFromBudget(kv.Value, kv.Key);
            return fb.Build();
        }
    }
}
