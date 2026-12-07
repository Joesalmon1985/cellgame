using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Life
{
    /// <summary>LC1-LC3: the continuous organism (fixture "life"). One founding cell; deterministic; matter, energy and cell
    /// ledgers balance; budded specialists settle in their home organ; organ primordia stay dormant until a cell arrives.</summary>
    public class LifeTests
    {
        static Simulation Make(ulong seed) => EvoSetup.Make(Registry.Default, "life", "0", seed, out _, out _);

        static List<ulong> Run(Simulation s, int ticks)
        {
            var h = new List<ulong>();
            for (int t = 1; t <= ticks; t++) { s.StepTick(); if (t % 360 == 0) { h.Add(s.W.Hash()); Assert.That(s.W.CheckLedgers().Balanced, "ledgers at tick " + t); } }
            return h;
        }

        [Test]
        public void StartsFromOneFoundingCell()
        {
            var w = Make(1).W;
            Assert.That(w.Live, Is.EqualTo(1));
            Assert.That(w.CountByType[Budget.TBlastomere], Is.EqualTo(1));
            Assert.That(w.LocalOfCompSafe(Budget.CHeart), Is.GreaterThanOrEqualTo(0), "adult compartments are part of the life world");
            Assert.That(w.LocalOfCompSafe(Budget.CEmbryoOuter), Is.GreaterThanOrEqualTo(0), "embryo compartments are part of the life world");
            int heart = w.TissuePool(Budget.CHeart);
            Assert.That(w.Amount(heart, S.Glucose), Is.EqualTo(0), "organ primordia start without fuel");
            Assert.That(w.Amount(heart, S.O2), Is.EqualTo(0), "organ primordia start without O2");
        }

        [Test]
        public void DeterministicAndBalanced()
        {
            var a = Run(Make(3), 3 * 1440);
            var b = Run(Make(3), 3 * 1440);
            Assert.That(a, Is.EqualTo(b));
        }

        [Test]
        public void BuddedSpecialistsSettleInTheirHomeOrgan()
        {
            var s = Make(1);
            Run(s, 2 * 1440);
            var w = s.W;
            int marrowBlood = w.BloodPool(Budget.CMarrow), gut = w.TissuePool(Budget.CGut), mesoderm = w.TissuePool(Budget.CEmbryoMesoderm), endoderm = w.TissuePool(Budget.CEmbryoEndoderm);
            int bloodStem = 0, gutLining = 0, strays = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (!w.IsAlive(i)) continue;
                int t = w.CType[i], p = w.CPool[i];
                if (t == Budget.TBloodStem) { bloodStem++; if (p != w.TissuePool(Budget.CMarrow)) strays++; }
                if (t == Budget.TGutLining) { gutLining++; if (p != gut) strays++; }
                if ((t == Budget.TRedCell || t == Budget.THeartMuscle || t == Budget.TAlveolar) && (p == mesoderm || p == endoderm)) strays++;
            }
            Assert.That(bloodStem + gutLining, Is.GreaterThan(0), "specialists were budded");
            Assert.That(strays, Is.EqualTo(0), "no budded specialist stays in a germ-layer compartment");
            Assert.That(marrowBlood, Is.GreaterThanOrEqualTo(0));
        }
    }
}
