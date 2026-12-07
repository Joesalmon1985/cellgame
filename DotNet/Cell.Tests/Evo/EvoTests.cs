using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Tests.Adult;
using NUnit.Framework;

namespace Cell.Tests.Evo
{
    /// <summary>V1: heritable strategies. M0 is the reference; M1/M2 are deterministic and conserve matter; lineages
    /// change only by division and death; mutation happens only in M2 and only at division.</summary>
    public class EvoTests
    {
        const int Ticks = 1440;

        static Simulation Make(ulong seed, EvoMode mode, int specB, int crowdB, int mut)
        {
            var w = AdultFixture.BuildAdult(seed);
            var sim = new Simulation(w, AdultWorld.Scenario(1));
            if (mode == EvoMode.M0 && specB < 0) return sim;   // evolution never configured
            var cfg = new EvoConfig { Mode = mode, MutPermille = mut, MutStep = 200, Seed = seed, SpecialistRules = new SortedSet<int> { 230, 231, 232, 233 } };
            cfg.MutableTypes.Add(Budget.TGutLining); cfg.MutableGenes.Add(Gene.Specialist); cfg.MutableGenes.Add(Gene.CrowdSense);
            w.EnableEvo(cfg);
            if (mode == EvoMode.M0) return sim;
            int k = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (!w.IsAlive(i) || w.CType[i] != Budget.TGutLining) continue;
                bool b = (k++ & 1) == 1;
                w.SetCellStrategy(i, b ? 2 : 1, b ? new[] { specB, crowdB } : new[] { 1000, 1000 });
            }
            return sim;
        }

        static List<ulong> Run(Simulation s)
        {
            var h = new List<ulong>();
            for (int t = 1; t <= Ticks; t++) { s.StepTick(); if (t % 240 == 0) { h.Add(s.W.Hash()); Assert.That(s.W.CheckLedgers().Balanced, "ledgers at tick " + t); } }
            return h;
        }

        [Test]
        public void M0_ConfiguredIsIdenticalToNeverConfigured()
        {
            Assert.That(Run(Make(1, EvoMode.M0, 1000, 1000, 0)), Is.EqualTo(Run(Make(1, EvoMode.M0, -1, 1000, 0))));
        }

        [Test]
        public void M1_NeutralMarkerDoesNotChangeTheBody()
        {
            // reference genes in both lineages draw no evolution randomness: the physical state equals M0's.
            var a = Make(1, EvoMode.M1, 1000, 1000, 0); var b = Make(1, EvoMode.M0, -1, 1000, 0);
            for (int t = 0; t < Ticks; t++) { a.StepTick(); b.StepTick(); }
            Assert.That(a.W.Live, Is.EqualTo(b.W.Live));
            Assert.That(a.W.CountByType, Is.EqualTo(b.W.CountByType));
            for (int p = 0; p < a.W.NP; p++) Assert.That(a.W.Amount(p, S.Glucose), Is.EqualTo(b.W.Amount(p, S.Glucose)));
        }

        [Test]
        public void M1_And_M2_AreDeterministicAndConserve()
        {
            Assert.That(Run(Make(2, EvoMode.M1, 300, 600, 0)), Is.EqualTo(Run(Make(2, EvoMode.M1, 300, 600, 0))));
            Assert.That(Run(Make(2, EvoMode.M2, 1000, 1000, 200)), Is.EqualTo(Run(Make(2, EvoMode.M2, 1000, 1000, 200))));
        }

        [Test]
        public void LineagesAreInheritedAndOnlyM2Mutates()
        {
            var m1 = Make(3, EvoMode.M1, 500, 1000, 0); for (int t = 0; t < Ticks; t++) m1.StepTick();
            var w = m1.W;
            Assert.That(w.Clones.Count, Is.EqualTo(3), "M1: the reference clone plus two founders, no new clones");
            Assert.That(w.LinBirths[1] + w.LinBirths[2], Is.GreaterThan(0), "gut lining divided");
            for (int i = 0; i < w.High; i++)
            {
                if (!w.IsAlive(i)) continue;
                if (w.CType[i] != Budget.TGutLining) { Assert.That(w.CLineage[i], Is.EqualTo(0)); continue; }
                Assert.That(w.CLineage[i], Is.EqualTo(1).Or.EqualTo(2));
                Assert.That(w.CGene[i * Gene.Count + Gene.Specialist], Is.EqualTo(w.CLineage[i] == 2 ? 500 : 1000), "M1 genes are inherited unchanged");
            }
            var m2 = Make(3, EvoMode.M2, 1000, 1000, 300); for (int t = 0; t < Ticks; t++) m2.StepTick();
            Assert.That(m2.W.Clones.Count, Is.GreaterThan(3), "M2 makes new clones at divisions");
            foreach (var c in m2.W.Clones) if (c.Parent >= 0) Assert.That(c.FounderType, Is.EqualTo(Budget.TGutLining), "only the mutable type mutates");
        }
    }
}
