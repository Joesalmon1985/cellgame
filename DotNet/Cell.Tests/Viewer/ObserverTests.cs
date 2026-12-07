using System.Collections.Generic;
using System.Linq;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Viewer
{
    /// <summary>Viewer A4: the observer (World.Obs) is a pure tap: attaching it changes no hash, and what it reports agrees
    /// with the kernel's own ledger. Presets are built through the shared EvoSetup.</summary>
    public class ObserverTests
    {
        const int Days = 2;

        static List<ulong> DayHashes(string preset, int attachAtTick)
        {
            var sim = EvoSetup.Build(preset, 1);
            int end = Days * Budget.TicksPerDay;
            while (sim.W.Tick < end)
            {
                if (sim.W.Tick == attachAtTick) Observer.Attach(sim.W);
                sim.StepTick();
                if (sim.W.Obs != null) sim.W.Obs.ClearEvents();
            }
            return sim.Days.Select(d => d.Hash).ToList();
        }

        [TestCase("M0-reference")]
        [TestCase("E06-high")]
        public void DayEndHashesAreEqualWithAndWithoutObserver(string preset)
        {
            var plain = DayHashes(preset, -1);
            Assert.That(plain.Count, Is.EqualTo(Days));
            Assert.That(DayHashes(preset, 0), Is.EqualTo(plain), "attached at tick 0");
            Assert.That(DayHashes(preset, 700), Is.EqualTo(plain), "attached mid-run");
        }

        [TestCase("M0-reference")]
        [TestCase("E06-high")]
        public void ObservedEventsMatchTheLedgerAndParentsExist(string preset)
        {
            var sim = EvoSetup.Build(preset, 1);
            var w = sim.W;
            var obs = Observer.Attach(w);
            var known = new HashSet<long>();
            var parentOf = new Dictionary<long, long>();
            var children = new Dictionary<long, int>();
            for (int i = 0; i < w.High; i++) if (w.IsAlive(i)) { known.Add(obs.Uid[i]); Assert.That(obs.ParentUid[i], Is.EqualTo(-1L)); }
            int births = 0, bursts = 0, deaths = 0, diffs = 0, muts = 0;
            int end = Days * Budget.TicksPerDay;
            while (w.Tick < end && !w.OrganismDead)
            {
                sim.StepTick();
                foreach (var e in obs.Events)
                {
                    Assert.That(e.Tick, Is.EqualTo(w.Tick - 1), "events carry the tick in which they happened");
                    switch (e.Kind)
                    {
                        case ObsKind.Birth:
                        case ObsKind.BurstBirth:
                            if (e.Kind == ObsKind.Birth) births++; else bursts++;
                            Assert.That(known.Contains(e.OtherUid), "mother uid existed");
                            Assert.That(known.Add(e.Uid), "daughter uid is new");
                            parentOf[e.Uid] = e.OtherUid;
                            children[e.OtherUid] = children.TryGetValue(e.OtherUid, out int n) ? n + 1 : 1;
                            break;
                        case ObsKind.Death: deaths++; Assert.That(known.Contains(e.Uid)); break;
                        case ObsKind.Differentiation: diffs++; Assert.That(e.A, Is.Not.EqualTo(e.B)); break;
                        case ObsKind.Mutation: muts++; Assert.That(e.B, Is.LessThan(e.A)); break;
                    }
                }
                obs.ClearEvents();
            }
            var L = w.Ledger;
            Assert.That(births, Is.EqualTo(L.Births.Sum()), "division births");
            Assert.That(bursts, Is.EqualTo(L.BurstBirths.Sum()), "burst births");
            Assert.That(deaths, Is.EqualTo(L.Deaths.Sum()), "deaths");
            Assert.That(diffs, Is.EqualTo(L.DiffOut.Sum()), "differentiations");
            Assert.That(births + deaths, Is.GreaterThan(0), "the run had turnover");
            if (w.EvoOn) Assert.That(muts, Is.EqualTo(w.Clones.Count(c => c.Parent >= 0)), "mutations = mutant clones");
            else Assert.That(muts, Is.EqualTo(0));
            for (int i = 0; i < w.High; i++)
            {
                if (!w.IsAlive(i)) continue;
                long u = obs.Uid[i];
                Assert.That(known.Contains(u), "live cell has a known uid");
                if (obs.ParentUid[i] >= 0)
                {
                    Assert.That(known.Contains(obs.ParentUid[i]), "parent uid existed");
                    Assert.That(parentOf[u], Is.EqualTo(obs.ParentUid[i]));
                    Assert.That(obs.ParentUid[i], Is.LessThan(u));
                }
                else Assert.That(parentOf.ContainsKey(u), Is.False, "only fixture cells have no parent");
                Assert.That(obs.Children[i], Is.EqualTo(children.TryGetValue(u, out int c) ? c : 0), "children count");
                if (obs.LastTick[i] >= 0) Assert.That(obs.LastRule[i], Is.GreaterThanOrEqualTo(0));
            }
        }

        [Test]
        public void PresetsBuildAndApplyTheirSpec()
        {
            var names = EvoSetup.Presets.Select(p => p.Name).ToList();
            Assert.That(names, Is.Unique);
            foreach (var n in new[] { "M0-reference", "E01-neutral", "E02-spec0", "E03-spec0-single", "E05-crowd500-single", "E06-high" }) Assert.That(names, Does.Contain(n));
            foreach (var p in EvoSetup.Presets) { Assert.That(p.Description, Is.Not.Empty); Assert.That(p.Days, Is.GreaterThan(0)); }
            var single = EvoSetup.Build("E03-spec0-single", 3);
            int gut = EvoSetup.TypeByName(single.W.Reg, "GutLining"), b = 0, a = 0;
            for (int i = 0; i < single.W.High; i++)
                if (single.W.IsAlive(i) && single.W.CType[i] == gut) { if (single.W.CLineage[i] == 2) { b++; Assert.That(single.W.CGene[i * Gene.Count + Gene.Specialist], Is.EqualTo(0)); } else a++; }
            Assert.That(b, Is.EqualTo(1)); Assert.That(a, Is.GreaterThan(0));
            Assert.That(EvoSetup.Build("M0-reference", 1).W.EvoOn, Is.False);
        }
    }
}
