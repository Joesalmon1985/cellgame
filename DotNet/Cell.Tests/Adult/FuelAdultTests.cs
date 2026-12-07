using System;
using Cell.Sim;
using Cell.Sim.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Fix agent G: B4 on the adult. Arterial glucose stays within 50-300 % of day 0 on at least 95 % of ticks after
    /// day 2 of S01 (30 days, seeds 1-3; Explicit, category AdultGate), with no neuron or heart death. A 2-day smoke on seed 1
    /// runs in the normal suite (band from day 1).</summary>
    public class FuelAdultTests
    {
        static (int permille, long min, long max) Band(ulong seed, int days, int from)
        {
            var w = AdultFixture.BuildAdult(seed);
            var sim = new Simulation(w, AdultWorld.Scenario(1));
            int art = w.BloodPool(Budget.CArterial);
            long g0 = AdultWorld.Conc(w, art, S.Glucose);
            int ok = 0, n = 0; long mn = long.MaxValue, mx = 0;
            for (int t = 1; t <= days * Budget.TicksPerDay; t++)
            {
                sim.StepTick();
                Assert.That(w.OrganismDead, Is.False, $"seed {seed}: organism died at tick {t}: {w.DeathCause}");
                if (t < from) continue;
                long p = AdultWorld.Conc(w, art, S.Glucose) * 100 / g0;
                n++; if (p >= 50 && p <= 300) ok++; mn = Math.Min(mn, p); mx = Math.Max(mx, p);
            }
            Assert.That(Deaths(w, Budget.TNeuron), Is.EqualTo(0), $"seed {seed}: neuron deaths");
            Assert.That(Deaths(w, Budget.THeartMuscle), Is.EqualTo(0), $"seed {seed}: heart deaths");
            return (ok * 1000 / n, mn, mx);
        }

        static long Deaths(World w, int ty) { long d = 0; for (int c = 1; c < CauseInfo.Count; c++) d += w.Ledger.Deaths[ty * CauseInfo.Count + c]; return d; }

        [Test]
        public void S01_TwoDays_GlucoseInBand()
        {
            var r = Band(1, 2, Budget.TicksPerDay + 1);
            TestContext.Out.WriteLine($"B4 2-day seed 1: band {r.permille} permille, min {r.min}%, max {r.max}%");
            Assert.That(r.permille, Is.GreaterThanOrEqualTo(950), $"glucose band {r.permille} permille (min {r.min}%, max {r.max}%)");
        }

        [Test, Explicit, Category("AdultGate")]
        [TestCase(1UL)]
        [TestCase(2UL)]
        [TestCase(3UL)]
        public void B4_S01_30Days_GlucoseInBand(ulong seed)
        {
            var r = Band(seed, 30, 2 * Budget.TicksPerDay + 1);
            TestContext.Out.WriteLine($"B4 30-day seed {seed}: band {r.permille} permille, min {r.min}%, max {r.max}%");
            Assert.That(r.permille, Is.GreaterThanOrEqualTo(950), $"glucose band {r.permille} permille (min {r.min}%, max {r.max}%)");
        }
    }
}
