using System;
using Cell.Sim;
using Cell.Sim.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Fix agent H (blood-cell line, Epo, populations) checks on the clamp-free adult. See docs/cellular/FIX_H_BLOOD.md.</summary>
    public class BloodAdultTests
    {
        static long KidneyO2Mean(World w, Simulation sim, int ticks)
        {
            int kt = w.TissuePool(Budget.CKidney);
            long sum = 0;
            for (int t = 0; t < ticks; t++) { sim.StepTick(); sum += AdultWorld.Conc(w, kt, S.O2); }
            return sum / ticks;
        }

        /// <summary>H1: kidney tissue O2 is limited by red-cell delivery, so it falls when red-cell mass falls (the Epo sensor's input).
        /// Two identical adults (no scenario events) run 1 day; in one, every fourth red cell is removed (test action, Cause.Injury: matter
        /// returns to its pool, nothing created); kidney tissue O2 over the next 6 hours is compared.</summary>
        [Test]
        public void KidneyTissueO2FallsWhenRedCellMassFalls()
        {
            long[] mean = new long[2];
            for (int run = 0; run < 2; run++)
            {
                var w = AdultFixture.BuildAdult(1);
                var sim = new Simulation(w, new ScenarioBuilder());
                for (int t = 0; t < Budget.TicksPerDay; t++) sim.StepTick();
                if (run == 1)
                {
                    int k = 0;
                    for (int i = 0; i < w.High; i++)
                        if (w.CAlive[i] != 0 && w.CType[i] == Budget.TRedCell && (k++ % 4) == 0) w.Kill(i, Cause.Injury);
                }
                mean[run] = KidneyO2Mean(w, sim, 360);
                var check = w.CheckLedgers();
                Assert.That(check.Balanced, Is.True, check.ToString());
            }
            TestContext.WriteLine($"kidney tissue O2 mean over 6 h: control {mean[0]}, 25 % fewer red cells {mean[1]} ({mean[1] * 1000 / Math.Max(1, mean[0])} permille); designed normal {Budget.KidneyTissueO2Normal}");
            // Measured 918 permille (H1). Before H1 (red cells unloading at the full capillary rate) kidney tissue sat at the red-cell O2 level
            // and barely moved. The sensitivity is modest: see FIX_H_BLOOD.md for why the Epo bands sit low.
            Assert.That(mean[1] * 100, Is.LessThan(mean[0] * 95), "kidney tissue O2 falls by more than 5 % with 25 % fewer red cells");
            Assert.That(mean[0] * 100, Is.InRange((long)Budget.KidneyTissueO2Normal * 80, (long)Budget.KidneyTissueO2Normal * 120), "control kidney tissue O2 near its designed normal");
        }
    }
}
