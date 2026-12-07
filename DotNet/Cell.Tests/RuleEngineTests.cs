using Cell.Sim;
using Cell.Tests.Fixtures;
using NUnit.Framework;

namespace Cell.Tests
{
    // ---- Test-only genome pieces (rule ids 900+, type ids 200+), registered from the test assembly ----

    [RuleSet(9)]
    public sealed class TestRules : IRuleSet
    {
        public const int NeverInsulin = 900, EpoAlways = 901, DamageAlways = 902, TooDearMorphogen = 903, BurstToLight = 904,
            UreaOut = 905, BecomePicker = 906, MigrateBlood = 907;
        public void Define(RuleTable t)
        {
            t.Add(new Rule { Id = NeverInsulin, Name = "NeverInsulin", Fn = Fn.Signal, Channel = Sig.Insulin, Quantum = 5, Conds = new[] { Cond.Ge(Op.CellSlot, S.Glucose, 1000) } });
            t.Add(new Rule { Id = EpoAlways, Name = "EpoAlways", Fn = Fn.Signal, Channel = Sig.Epo, Quantum = 7 });
            t.Add(new Rule { Id = DamageAlways, Name = "DamageAlways", Fn = Fn.Signal, Channel = Sig.Damage, Quantum = 9 });
            t.Add(new Rule { Id = TooDearMorphogen, Name = "TooDearMorphogen", Fn = Fn.Signal, Channel = Sig.Morphogen, Quantum = 1, AtpCost = 1000000 });
            t.Add(new Rule { Id = BurstToLight, Name = "BurstToLight", Fn = Fn.Differentiate, TargetType = TestTypes.Light, Burst = 3, AtpCost = 10 });
            t.Add(new Rule { Id = UreaOut, Name = "UreaOut", Fn = Fn.Transport, Slot = S.Urea, Target = Target.Exterior, Quantum = 25 });
            t.Add(new Rule { Id = BecomePicker, Name = "BecomePicker", Fn = Fn.Differentiate, TargetType = TestTypes.Picker, Burst = 0 });
            t.Add(new Rule { Id = MigrateBlood, Name = "MigrateBlood", Fn = Fn.Move, Target = Target.PairedPool });
        }
    }

    public static class TestTypes { public const int Picker = 200, Burster = 201, Light = 202, Excreter = 203, Changer = 204, Circulator = 205, Activatable = 206; }

    [CellType(TestTypes.Picker)] public sealed class PickerType : ICellType { public void Define(TypeDef t) { t.Name = "TestPicker"; t.Rule(TestRules.NeverInsulin).Rule(TestRules.TooDearMorphogen).Rule(TestRules.EpoAlways).Rule(TestRules.DamageAlways); } }
    [CellType(TestTypes.Burster)] public sealed class BursterType : ICellType { public void Define(TypeDef t) { t.Name = "TestBurster"; t.Rule(TestRules.BurstToLight); } }
    [CellType(TestTypes.Light)] public sealed class LightType : ICellType { public void Define(TypeDef t) { t.Name = "TestLight"; t.Roles = Role.Light; } }
    [CellType(TestTypes.Excreter)] public sealed class ExcreterType : ICellType { public void Define(TypeDef t) { t.Name = "TestExcreter"; t.Rule(TestRules.UreaOut); } }
    [CellType(TestTypes.Changer)] public sealed class ChangerType : ICellType { public void Define(TypeDef t) { t.Name = "TestChanger"; t.Rule(TestRules.BecomePicker); } }
    [CellType(TestTypes.Circulator)] public sealed class CirculatorType : ICellType { public void Define(TypeDef t) { t.Name = "TestCirculator"; t.Roles = Role.Circulating; } }
    [CellType(TestTypes.Activatable)] public sealed class ActivatableType : ICellType { public void Define(TypeDef t) { t.Name = "TestActivatable"; t.Roles = Role.Light; } }

    [BudgetFile(101)]
    public static class TestTypeBudgets
    {
        public static readonly TypeBudget Picker = new TypeBudget { Id = TestTypes.Picker, Name = "TestPicker", Family = "Test", BodyAA = 100, BodyFA = 10, Start = new[] { S.ATP, 1000 } };
        public static readonly TypeBudget Burster = new TypeBudget { Id = TestTypes.Burster, Name = "TestBurster", Family = "Test", BodyAA = 100, BodyFA = 10, Start = new[] { S.ATP, 1000, S.BodyAA, 1000, S.BodyFA, 100, S.Glucose, 40 } };
        public static readonly TypeBudget Light = new TypeBudget { Id = TestTypes.Light, Name = "TestLight", Family = "Test", BodyAA = 200, BodyFA = 20 };
        public static readonly TypeBudget Excreter = new TypeBudget { Id = TestTypes.Excreter, Name = "TestExcreter", Family = "Test", BodyAA = 100, BodyFA = 10, Start = new[] { S.ATP, 100, S.Urea, 60 } };
        public static readonly TypeBudget Changer = new TypeBudget { Id = TestTypes.Changer, Name = "TestChanger", Family = "Test", BodyAA = 100, BodyFA = 10, Start = new[] { S.ATP, 100 } };
        public static readonly TypeBudget Circulator = new TypeBudget { Id = TestTypes.Circulator, Name = "TestCirculator", Family = "Test", BodyAA = 100, BodyFA = 10 };
        public static readonly TypeBudget Activatable = new TypeBudget { Id = TestTypes.Activatable, Name = "TestActivatable", Family = "Test", BodyAA = 100, BodyFA = 10, ActivateOnSignal = Sig.Damage + 1, ActivateLevel = 100, ActivateType = TestTypes.Picker };
    }

    public class RuleEngineTests
    {
        static World Dish(int type, int n = 1)
        {
            var fb = new Cell.Sim.Fixtures.FixtureBuilder(DishWorld.Reg, Graph.Dish, 3, 64);
            fb.SpawnMany(type, DishBudget.CrowdedDish, n);
            return fb.Build();
        }

        [Test]
        public void FirstRuleWhoseConditionHoldsAndCostIsPaidActsOncePerTick()
        {
            var w = Dish(TestTypes.Picker);
            int pool = w.TissuePool(DishBudget.CrowdedDish);
            w.Step();
            Assert.That(w.Signal(pool, Sig.Insulin), Is.EqualTo(0), "condition false: skipped");
            Assert.That(w.Signal(pool, Sig.Morphogen), Is.EqualTo(0), "cost not payable: skipped");
            Assert.That(w.Signal(pool, Sig.Epo), Is.EqualTo(7), "first holding, payable rule acted");
            Assert.That(w.Signal(pool, Sig.Damage), Is.EqualTo(0), "only one action per tick");
        }

        [Test]
        public void DifferentiateBurstMakesDaughtersFromTheMothersBody()
        {
            var w = Dish(TestTypes.Burster);
            var before = w.CheckLedgers(); Assert.That(before.Balanced);
            w.Step();
            Assert.That(w.CountByType[TestTypes.Light], Is.EqualTo(3));
            Assert.That(w.CountByType[TestTypes.Burster], Is.EqualTo(1), "the mother keeps its type");
            Assert.That(w.Ledger.BurstBirths[TestTypes.Light], Is.EqualTo(3));
            int mother = 0;
            Assert.That(w.CellSlot(mother, S.BodyAA), Is.EqualTo(1100 - 3 * 200), "daughter bodies come out of the mother's body");
            var c = w.CheckLedgers(); Assert.That(c.Balanced, c.ToString());
        }

        [Test]
        public void DifferentiateWithoutBurstChangesTypeAndIsCounted()
        {
            var w = Dish(TestTypes.Changer);
            w.Step();
            Assert.That(w.CountByType[TestTypes.Changer], Is.EqualTo(0));
            Assert.That(w.CountByType[TestTypes.Picker], Is.EqualTo(1));
            Assert.That(w.Ledger.DiffOut[TestTypes.Changer], Is.EqualTo(1)); Assert.That(w.Ledger.DiffIn[TestTypes.Picker], Is.EqualTo(1));
            Assert.That(w.CheckLedgers().Balanced);
        }

        [Test]
        public void TransportToAnExteriorSinkGoesThroughTheInterfaceLedger()
        {
            var w = Dish(TestTypes.Excreter);
            w.Step(); w.Step(); w.Step();
            Assert.That(w.Ledger.ExtOf(Iface.TestDish, S.Urea), Is.EqualTo(-60), "25 + 25 + 10");
            Assert.That(w.CellSlot(0, S.Urea), Is.EqualTo(0));
            Assert.That(w.CheckLedgers().Balanced);
        }

        [Test]
        public void LightCellActivatesIntoARuleCellOnItsPoolSignal()
        {
            var w = Dish(TestTypes.Activatable);
            int pool = w.TissuePool(DishBudget.CrowdedDish);
            w.Step();
            Assert.That(w.CountByType[TestTypes.Activatable], Is.EqualTo(1), "no signal, stays light");
            w.TestBoundaries.Add(new SignalClamp(pool, Sig.Damage, 150));
            w.Step();
            Assert.That(w.CountByType[TestTypes.Picker], Is.EqualTo(1));
            Assert.That(w.Ledger.DiffIn[TestTypes.Picker], Is.EqualTo(1));
            Assert.That(w.CheckLedgers().Balanced);
        }

        [Test]
        public void CirculatingRuleCellsRideBloodFlow()
        {
            var fb = new Cell.Sim.Fixtures.FixtureBuilder(DishWorld.Reg, Graph.Adult, 4, 64);
            fb.SpawnMany(Budget.TPlaceholderPump, Budget.CHeart, 2);
            fb.SpawnMany(Budget.TPlaceholderVessel, Budget.CMuscle, 6).SpawnMany(Budget.TPlaceholderVessel, Budget.CBrain, 5); // organ flow shares scale with vessel lining
            int c = fb.Spawn(TestTypes.Circulator, Budget.CVenous, inBlood: true);
            var w = fb.Build();
            var seen = new System.Collections.Generic.SortedSet<int>();
            for (int t = 0; t < 300; t++) { w.Step(); seen.Add(w.CPool[c]); }
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(4), "moved through several blood pools");
            foreach (var p in seen) Assert.That(p % 3, Is.EqualTo(0), "stays in blood pools");
        }

        [Test]
        public void LightCellsCirculateThroughLungAndOrgans()
        {
            var w = Cell.Sim.Fixtures.PlaceholderBody.Build(21);
            int i = -1; for (int k = 0; k < w.High; k++) if (w.CType[k] == Budget.TPlaceholderLight) { i = k; break; }
            var seen = new System.Collections.Generic.SortedSet<int>();
            for (int t = 0; t < 600; t++) { w.Step(); seen.Add(w.CPool[i] / 3); }
            Assert.That(seen, Does.Contain(w.PulmonaryLocal));
            Assert.That(seen, Does.Contain(w.ArterialLocal));
            Assert.That(seen, Does.Contain(w.VenousLocal));
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(5), "visited several systemic organs");
        }
    }
}
