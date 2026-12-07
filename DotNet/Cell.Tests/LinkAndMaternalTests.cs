using Cell.Sim;
using Cell.Tests.Fixtures;
using NUnit.Framework;

namespace Cell.Tests
{
    /// <summary>TEST FIXTURE compartments shaped like the embryo graph variant: two Standalone pools joined by a Link,
    /// the outer one with a Maternal exterior pool.</summary>
    [Compartment(42)]
    public sealed class LinkedOuterCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "LinkedOuter"; c.Graph = Graph.Dish; c.Kind = CompKind.Standalone; c.Exterior = Iface.Maternal; c.Links.Add(43); }
    }

    [Compartment(43)]
    public sealed class LinkedInnerCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "LinkedInner"; c.Graph = Graph.Dish; c.Kind = CompKind.Standalone; c.Exterior = Iface.None; }
    }

    [BudgetFile(102)]
    public static class LinkedBudget
    {
        public static readonly CompBudget Outer = new CompBudget { Id = 42, Name = "LinkedOuter", TissueVol = 100, ExteriorVol = 100, Capacity = 10, LinkRate = 256 };
        public static readonly CompBudget Inner = new CompBudget { Id = 43, Name = "LinkedInner", TissueVol = 100, Capacity = 10 };
    }

    [RuleSet(8)]
    public sealed class MaternalTestRules : IRuleSet
    {
        public const int TakeMaternalGlucose = 950;
        public void Define(RuleTable t) => t.Add(new Rule { Id = TakeMaternalGlucose, Name = "TakeMaternalGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.Exterior, Quantum = 10 });
    }

    [CellType(207)] public sealed class MaternalTakerType : ICellType { public void Define(TypeDef t) { t.Name = "TestMaternalTaker"; t.Rule(MaternalTestRules.TakeMaternalGlucose); } }

    [BudgetFile(103)]
    public static class MaternalTakerBudget { public static readonly TypeBudget Taker = new TypeBudget { Id = 207, Name = "TestMaternalTaker", Family = "Test", BodyAA = 100, BodyFA = 10 }; }

    public class LinkAndMaternalTests
    {
        [Test]
        public void LinkedTissuePoolsExchangeAndMaternalSupplyIsAbsorbedThroughItsInterface()
        {
            var fb = new Cell.Sim.Fixtures.FixtureBuilder(DishWorld.Reg, Graph.Dish, 1, 16);
            int outer = fb.W.TissuePool(42), inner = fb.W.TissuePool(43), maternal = fb.W.ExteriorPool(42);
            fb.SetPool(outer, S.Glucose, 1000);
            fb.Spawn(207, 42);
            var w = fb.Build();
            var sc = new ScenarioBuilder();
            sc.Maternal(5, 10, 42, new long[] { 0, 0, 0, 50 });   // 50 glucose every 10 ticks
            var sim = new Simulation(w, sc);
            sim.RunUntil(100);
            Assert.That(w.Amount(inner, S.Glucose), Is.GreaterThan(400), "glucose crossed the link");
            Assert.That(w.Ledger.ExtOf(Iface.Maternal, S.Glucose), Is.EqualTo(500));
            Assert.That(w.CellSlot(0, S.Glucose), Is.EqualTo(500), "the cell absorbed the maternal supply from the exterior pool");
            Assert.That(w.Amount(maternal, S.Glucose), Is.EqualTo(0));
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }
    }
}
