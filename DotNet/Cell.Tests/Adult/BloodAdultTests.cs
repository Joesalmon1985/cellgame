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
        /// Two identical adults on S01 (meals and water; H8: with no food at all the whole adult now runs out of glucose by about tick 600 and
        /// collapses near tick 1100, so an unfed run no longer measures the kidney) run 1 day; in one, every fourth red cell is removed (test action, Cause.Injury: matter
        /// returns to its pool, nothing created); kidney tissue O2 over the next 6 hours is compared.</summary>
        [Test]
        public void KidneyTissueO2FallsWhenRedCellMassFalls()
        {
            long[] mean = new long[2];
            for (int run = 0; run < 2; run++)
            {
                var w = AdultFixture.BuildAdult(1);
                var sim = new Simulation(w, AdultWorld.Scenario(1));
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

        /// <summary>ACCEPTANCE C5 on the clamp-free adult (S05): the breach closes within 1 day, red cells are back within 10 % of day 0
        /// within 10 days of the injury, the organism survives, ledgers balance. Explicit (11 days per seed).</summary>
        [Test, Explicit]
        [TestCase(1UL)] [TestCase(2UL)] [TestCase(3UL)]
        public void C5_S05_Adult_Seeds(ulong seed)
        {
            var w = AdultFixture.BuildAdult(seed);
            var sim = new Simulation(w, AdultWorld.Scenario(5));
            int injury = Cell.Sim.Scenarios.S05Bleeding.InjuryTick, skinB = w.BloodPool(Budget.CSkin);
            int red0 = w.CountByType[Budget.TRedCell], redMin = red0, redAt10 = -1, closed = -1;
            bool balanced = true;
            for (int t = 1; t <= 11 * Budget.TicksPerDay; t++)
            {
                sim.StepTick();
                if (t > injury && closed < 0 && w.Signal(skinB, Sig.Damage) < Budget.BreachDamageLevel) closed = t;
                if (t > injury) redMin = Math.Min(redMin, w.CountByType[Budget.TRedCell]);
                if (t == injury + 10 * Budget.TicksPerDay) redAt10 = w.CountByType[Budget.TRedCell];
                if (t % Budget.TicksPerDay == 0) balanced &= w.CheckLedgers().Balanced;
            }
            TestContext.WriteLine($"adult S05 seed {seed}: breach closed at tick {closed} ({closed - injury} after injury); red cells {red0} -> min {redMin} -> {redAt10} at injury+10 days ({redAt10 * 1000 / red0} permille); organism {(w.OrganismDead ? "dead " + w.DeathTick + " " + w.DeathCause : "alive")}; balanced {balanced}");
            Assert.That(balanced, Is.True);
            Assert.That(closed, Is.GreaterThan(0).And.LessThanOrEqualTo(injury + Budget.TicksPerDay), "bleed stops within 1 day");
            Assert.That(Math.Abs(redAt10 - red0) * 10, Is.LessThanOrEqualTo(red0), "red cells back within 10 % inside 10 days");
            Assert.That(w.OrganismDead, Is.False);
        }

        /// <summary>ACCEPTANCE C6 on the adult (S06): the load is cleared and the organism survives; with phagocytes removed every tick from
        /// tick 60 (as loop D's removal test) it is not cleared (dies, or load rising at day 3). Explicit.</summary>
        [Test, Explicit]
        [TestCase(1UL)] [TestCase(2UL)] [TestCase(3UL)]
        public void C6_S06_Adult_Seeds(ulong seed)
        {
            long[] Run(bool noPhagocytes, out World w)
            {
                w = AdultFixture.BuildAdult(seed);
                var sc = AdultWorld.Scenario(6);
                if (noPhagocytes) { var e = sc.Removal(60, Budget.TPhagocyte); e.Period = 1; }
                var sim = new Simulation(w, sc);
                int days = sc.Days > 0 ? sc.Days : 4;
                var load = new long[days * Budget.TicksPerDay];
                for (int t = 0; t < load.Length; t++) { sim.StepTick(); load[t] = Cell.Sim.Physiology.DefensePathogen.TotalLoad(w); }
                return load;
            }
            var a = Run(false, out var wa);
            int cleared = -1; for (int t = a.Length - 1; t >= 0 && a[t] == 0; t--) cleared = t + 1;
            long peak = 0; foreach (var v in a) peak = Math.Max(peak, v);
            var b = Run(true, out var wb);
            long at3 = b.Length >= 3 * Budget.TicksPerDay ? b[3 * Budget.TicksPerDay - 1] : b[b.Length - 1], before = b.Length >= 3 * Budget.TicksPerDay ? b[3 * Budget.TicksPerDay - 121] : 0;
            TestContext.WriteLine($"adult S06 seed {seed}: peak load {peak}, cleared for good at tick {cleared}; organism {(wa.OrganismDead ? "dead " + wa.DeathTick + " " + wa.DeathCause : "alive")}; " +
                $"no phagocytes: {(wb.OrganismDead ? "dead " + wb.DeathTick + " " + wb.DeathCause : "alive")}, load at day 3 {at3} (2 h before {before})");
            Assert.That(cleared, Is.GreaterThan(0), "load cleared");
            Assert.That(wa.OrganismDead, Is.False, "the organism survives");
            Assert.That(wb.OrganismDead || (at3 > 0 && at3 > before), Is.True, "without phagocytes the infection is not cleared");
        }
    }
}
