using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests
{
    /// <summary>Static guards: recipes balance; matter has no source or sink outside the named interfaces; cells appear only
    /// by Divide, Differentiate or the labelled fixture builder at tick 0; no Cell.Sim fixture contains a clamp.</summary>
    public class StaticTests
    {
        static readonly string[] NamedInterfaces = { "Air", "GutLumen", "Urine", "BodySurface", "Maternal", "Divine" };

        [Test]
        public void EveryRecipeBalancesMatterUnits()
        {
            Assert.That(Budget.Recipes.Length, Is.GreaterThan(0));
            foreach (var r in Budget.Recipes)
            {
                Assert.That(r.InSlot.Length + r.OutSlot.Length, Is.GreaterThan(0), r.Name);
                Assert.That(r.MatterOut(), Is.EqualTo(r.MatterIn()), "recipe " + r.Name + " does not balance matter units");
                foreach (var s in r.InSlot.Concat(r.OutSlot)) Assert.That(s, Is.Not.EqualTo(S.ATP), r.Name + ": ATP is not a recipe slot");
            }
            Assert.That(Budget.MatterUnit[S.ATP], Is.EqualTo(0), "ATP carries no matter");
            for (int s = 0; s < S.ATP; s++) Assert.That(Budget.MatterUnit[s], Is.GreaterThan(0), S.Names[s]);
        }

        [Test]
        public void InterfaceEnumIsTheNamedSetPlusLabelledTestInterfaces()
        {
            var names = System.Enum.GetNames(typeof(Iface)).OrderBy(n => n).ToArray();
            CollectionAssert.AreEquivalent(new[] { "None", "Air", "GutLumen", "Urine", "BodySurface", "Maternal", "TestDish", "Clamp", "Divine" }, names);
        }

        [Test]
        public void NoMatterSourceOrSinkOutsideNamedInterfaces()
        {
            var call = new Regex(@"External(In|Out|OutFromCell)\(\s*([^,]+),");
            foreach (var f in Src.SimFiles)
            {
                string rel = Src.Rel(f), text = File.ReadAllText(f);
                if (rel != "Core/Ids.cs")
                {
                    Assert.That(text, Does.Not.Contain("Iface.TestDish"), rel + " uses the test dish interface");
                    Assert.That(text, Does.Not.Contain("Iface.Clamp"), rel + " uses the clamp interface");
                }
                if (rel != "Core/World.cs" && Regex.IsMatch(text, @"\.Ext\s*\[[^\]]*\]\s*[+\-]?=")) Assert.Fail(rel + " writes Ledger.Ext directly");
                foreach (Match m in call.Matches(text))
                {
                    string arg = m.Groups[2].Value.Trim();
                    if (arg.StartsWith("Iface ")) continue; // the method declarations themselves
                    bool named = NamedInterfaces.Any(n => arg == "Iface." + n);
                    bool kernelPassThrough = (rel == "Core/World.cs" || rel == "Core/Engine.cs") && (arg == "iface" || arg == "comp.Exterior");
                    Assert.That(named || kernelPassThrough, rel + ": external flow through '" + arg + "' is not a named interface");
                }
            }
        }

        [Test]
        public void ClampsDoNotExistInCellSim()
        {
            foreach (var f in Src.SimFiles)
            {
                string rel = Src.Rel(f);
                if (rel == "Core/Ids.cs" || rel == "Core/Defs.cs") continue; // enum value Iface.Clamp; ITestBoundary doc comment
                Assert.That(File.ReadAllText(f), Does.Not.Contain("Clamp"), rel + " mentions a clamp");
            }
        }

        [Test]
        public void CellsAppearOnlyByDivideDifferentiateOrFixtureBuilder()
        {
            foreach (var f in Src.SimFiles)
            {
                string rel = Src.Rel(f), text = File.ReadAllText(f);
                int alloc = Regex.Matches(text, @"AllocCell\(").Count;
                int spawn = Regex.Matches(text, @"SpawnAtFixture\(").Count;
                switch (rel)
                {
                    case "Core/World.cs":
                        Assert.That(alloc, Is.EqualTo(2), "World.cs: AllocCell definition + SpawnAtFixture only");
                        Assert.That(spawn, Is.EqualTo(1), "World.cs: SpawnAtFixture definition only");
                        break;
                    case "Core/Engine.cs":
                        Assert.That(spawn, Is.EqualTo(0));
                        Assert.That(alloc, Is.EqualTo(2), "Engine.cs: AllocCell only in Divide and Differentiate");
                        foreach (Match m in Regex.Matches(text, @"AllocCell\("))
                        {
                            string before = text.Substring(0, m.Index);
                            int divide = before.LastIndexOf("bool Divide("), diff = before.LastIndexOf("bool Differentiate("), other = before.LastIndexOf("\n        bool ");
                            int other2 = before.LastIndexOf("\n        void ");
                            int owner = System.Math.Max(divide, diff);
                            Assert.That(owner, Is.GreaterThan(System.Math.Max(other - 1, other2)), "AllocCell outside Divide/Differentiate");
                        }
                        break;
                    case "Fixtures/FixtureBuilder.cs":
                        Assert.That(alloc, Is.EqualTo(0)); Assert.That(spawn, Is.EqualTo(1));
                        break;
                    default:
                        Assert.That(alloc, Is.EqualTo(0), rel + " allocates cells");
                        Assert.That(spawn, Is.EqualTo(0), rel + " spawns cells outside the fixture builder");
                        break;
                }
            }
        }

        [Test]
        public void FixtureSpawnIsRefusedAfterBuild()
        {
            var fb = new Cell.Sim.Fixtures.FixtureBuilder(Registry.Default, Graph.Adult, 1, 16);
            fb.Spawn(Budget.TGeneric, Budget.CMuscle);
            fb.Build();
            Assert.Throws<System.InvalidOperationException>(() => fb.Spawn(Budget.TGeneric, Budget.CMuscle));
        }

        [Test]
        public void NoCellSimFixtureCarriesAClampOrTestBoundary()
        {
            var reg = Registry.Default;
            Assert.That(reg.Fixtures.Count, Is.GreaterThan(0));
            foreach (var kv in reg.Fixtures)
            {
                var f = (IFixture)System.Activator.CreateInstance(kv.Value);
                var w = f.Build(1, reg);
                Assert.That(w.TestBoundaries.Count, Is.EqualTo(0), "fixture " + f.Name + " has test boundaries");
                Assert.That(kv.Value.Assembly, Is.EqualTo(typeof(World).Assembly));
            }
        }

        [Test]
        public void RegistryDiscoversByIdWithoutSharedLists()
        {
            var reg = Registry.Default;
            for (int id = 0; id <= 13; id++) Assert.That(reg.Comp(id).Graph, Is.EqualTo(Graph.Adult), "compartment " + id);
            for (int id = 1; id <= 19; id++) Assert.That(reg.TypeBudgets.ContainsKey(id), "type budget " + id);
            Assert.That(reg.Type(Budget.TGeneric).Name, Is.EqualTo("Generic"));
            Assert.That(reg.Scenarios.ContainsKey(1));
            Assert.That(reg.Criteria.Select(c => c.Key), Is.Ordered);
            // the test assembly adds its own compartments without touching Cell.Sim
            var treg = Fixtures.DishWorld.Reg;
            Assert.That(treg.Comp(Fixtures.DishBudget.Dish).Graph, Is.EqualTo(Graph.Dish));
        }
    }
}
