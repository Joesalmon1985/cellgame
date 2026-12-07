using Cell.Sim;
using Cell.Sim.Fixtures;

namespace Cell.Tests.Fixtures
{
    /// <summary>TEST FIXTURE: a dish compartment (Graph.Dish) whose pool is fed only through the labelled TestDish interface.</summary>
    [Compartment(40)]
    public sealed class DishCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Dish"; c.Graph = Graph.Dish; c.Kind = CompKind.Standalone; c.Exterior = Iface.TestDish; }
    }

    /// <summary>TEST FIXTURE: a dish with structural capacity 1 (always crowded: no growth, maintenance only).</summary>
    [Compartment(41)]
    public sealed class CrowdedDishCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "CrowdedDish"; c.Graph = Graph.Dish; c.Kind = CompKind.Standalone; c.Exterior = Iface.TestDish; }
    }

    [BudgetFile(100)]
    public static class DishBudget
    {
        public const int Dish = 40, CrowdedDish = 41;
        public const long Vol = 1000;
        static long[] Medium() => new long[] { S.O2, 4 * Vol, S.Water, 5000 * Vol, S.AminoAcid, 20000, S.FattyAcid, 5000, S.Mineral, 5 * Vol };
        public static readonly CompBudget DishB = new CompBudget { Id = Dish, Name = "Dish", TissueVol = Vol, Capacity = 8, TissueStart = Medium() };
        public static readonly CompBudget CrowdedB = new CompBudget { Id = CrowdedDish, Name = "CrowdedDish", TissueVol = Vol, Capacity = 1, TissueStart = Medium() };
    }

    /// <summary>TEST FIXTURE feed: tops the dish pool up to target amounts through the labelled TestDish interface every tick,
    /// and removes CO2 through it (the dish's "incubator"). Not a clamp of the body: it is the dish's only interface.</summary>
    public sealed class DishFeed : ITestBoundary
    {
        readonly int pool; readonly long o2, glucose;
        public DishFeed(int pool, long o2Target, long glucoseTarget) { this.pool = pool; o2 = o2Target; glucose = glucoseTarget; }
        public void Apply(World w)
        {
            long a = w.Amount(pool, S.O2); if (a < o2) w.ExternalIn(Iface.TestDish, pool, S.O2, o2 - a);
            long g = w.Amount(pool, S.Glucose); if (g < glucose) w.ExternalIn(Iface.TestDish, pool, S.Glucose, glucose - g);
            long c = w.Amount(pool, S.CO2); if (c > 0) w.ExternalOut(Iface.TestDish, pool, S.CO2, c);
        }
    }

    public static class DishWorld
    {
        static Registry reg;
        public static Registry Reg => reg ??= new Registry(typeof(DishWorld).Assembly);

        /// <summary>Build a dish with n generic cells in the given dish compartment; glucose0 in the pool at tick 0;
        /// feedGlucose = level the TestDish feed holds glucose at (0 = no glucose feed). O2 is always fed.</summary>
        public static World Build(int n, int dishComp = DishBudget.Dish, long glucose0 = 20000, long feedGlucose = 20000, ulong seed = 7)
        {
            var fb = new FixtureBuilder(Reg, Graph.Dish, seed, 64);
            int pool = fb.W.TissuePool(dishComp);
            fb.SetPool(pool, S.Glucose, glucose0);
            fb.SpawnMany(Budget.TGeneric, dishComp, n);
            var w = fb.Build();
            w.TestBoundaries.Add(new DishFeed(pool, 4 * DishBudget.Vol, feedGlucose));
            return w;
        }
    }
}
