using System;
using Cell.Sim;
using Cell.Sim.Fixtures;
using NUnit.Framework;

namespace Cell.Tests
{
    /// <summary>Conservation, determinism, checkpoint continuation, allocation, scenario loading, on the kernel placeholder body.</summary>
    public class KernelTests
    {
        static Simulation Placeholder(ulong seed)
        {
            var reg = Registry.Default;
            var sc = new ScenarioBuilder();
            reg.Scenario(1).Define(sc);
            return new Simulation(PlaceholderBody.Build(seed, reg), sc);
        }

        [Test]
        public void MatterEnergyAndCellLedgersBalanceAtEveryDayEnd()
        {
            var sim = Placeholder(3);
            sim.RunDays(2);
            Assert.That(sim.Days.Count, Is.EqualTo(2));
            foreach (var d in sim.Days) Assert.That(d.Check.Balanced, "day " + d.Day + ": " + d.Check);
            // flows really happened through the named interfaces
            Assert.That(sim.W.Ledger.ExtOf(Iface.Air, S.O2), Is.GreaterThan(0));
            Assert.That(sim.W.Ledger.ExtOf(Iface.Air, S.CO2), Is.LessThan(0));
            Assert.That(sim.W.Ledger.ExtOf(Iface.GutLumen, S.Glucose), Is.GreaterThan(0));
            Assert.That(sim.W.Ledger.AtpMade, Is.GreaterThan(0));
        }

        [Test]
        public void SameSeedAndScenarioGiveEqualDayEndHashes()
        {
            var a = Placeholder(11); a.RunDays(2);
            var b = Placeholder(11); b.RunDays(2);
            Assert.That(a.Days.Count, Is.EqualTo(b.Days.Count));
            for (int k = 0; k < a.Days.Count; k++) Assert.That(b.Days[k].Hash, Is.EqualTo(a.Days[k].Hash), "day " + a.Days[k].Day);
            var c = Placeholder(12); c.RunDays(1);
            Assert.That(c.Days[0].Hash, Is.Not.EqualTo(a.Days[0].Hash), "a different seed should give a different state");
        }

        [Test]
        public void CheckpointContinuationEqualsUninterruptedRun()
        {
            var full = Placeholder(5); full.RunDays(2);
            var first = Placeholder(5); first.RunDays(1);
            byte[] cp = Checkpoint.Save(first.W);
            var loaded = Checkpoint.Load(Registry.Default, cp);
            Assert.That(loaded.Hash(), Is.EqualTo(first.W.Hash()));
            var sc = new ScenarioBuilder(); Registry.Default.Scenario(1).Define(sc);
            var cont = new Simulation(loaded, sc);
            cont.RunDays(1);
            Assert.That(cont.Days[0].Day, Is.EqualTo(2));
            Assert.That(cont.Days[0].Hash, Is.EqualTo(full.Days[1].Hash));
            Assert.That(cont.Days[0].Check.Balanced, cont.Days[0].Check.ToString());
        }

        [Test]
        public void TickLoopDoesNotAllocateAtSteadyState()
        {
            var sim = Placeholder(9);
            sim.RecordDays = false;
            sim.RunUntil(600);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 600; k++) sim.StepTick();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.LessThanOrEqualTo(1024), "bytes allocated in 600 ticks"); // tolerance for runtime-internal one-offs (tiered JIT)
        }

        [Test]
        public void ScenarioTextParsesAndFiresOnSchedule()
        {
            var sc = ScenarioText.Parse("name test\ndays 2\nmeal at=10 every=100 glucose=500 water=7\nairo2 at=5 percent=60\nremoval at=20 type=90 count=1\n");
            Assert.That(sc.Name, Is.EqualTo("test")); Assert.That(sc.Days, Is.EqualTo(2));
            Assert.That(sc.Events.Count, Is.EqualTo(3));
            var w = PlaceholderBody.Build(1);
            var sim = new Simulation(w, sc);
            sim.RunUntil(121);
            Assert.That(w.AirO2Percent, Is.EqualTo(60));
            Assert.That(w.Ledger.ExtOf(Iface.GutLumen, S.Glucose), Is.EqualTo(500 * 2));
            Assert.That(w.Ledger.ExtOf(Iface.GutLumen, S.Water), Is.EqualTo(7 * 2));
            Assert.That(w.Ledger.Deaths[Budget.TGeneric * CauseInfo.Count + (int)Cause.Removed], Is.EqualTo(1));
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void InjuryLosesBloodThroughBodySurfaceAndStaysBalanced()
        {
            var sc = new ScenarioBuilder();
            sc.Injury(30, Budget.CSkin, 5, 200, 500);
            var w = PlaceholderBody.Build(2);
            int light0 = w.CountByType[Budget.TPlaceholderLight];
            new Simulation(w, sc).RunUntil(60);
            Assert.That(w.Ledger.ExtOf(Iface.BodySurface, S.Water), Is.LessThan(0));
            Assert.That(w.CountByType[Budget.TPlaceholderLight], Is.LessThan(light0 * 9 / 10));
            Assert.That(w.Ledger.DeathsBy(Cause.Injury), Is.GreaterThan(0));
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void ClampHoldsPoolAndLedgerStillBalances()
        {
            var w = PlaceholderBody.Build(4);
            int pool = w.BloodPool(Budget.CArterial);
            w.TestBoundaries.Add(new Fixtures.PoolClamp(pool, S.Glucose, 12345));
            var sim = new Simulation(w, null);
            sim.RunUntil(200);
            Assert.That(w.Ledger.ExtOf(Iface.Clamp, S.Glucose), Is.Not.EqualTo(0));
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void OrganismDeathIsRecordedWithCauseAndRunStopsAtDayEnd()
        {
            var sc = new ScenarioBuilder();
            sc.Removal(100, Budget.TPlaceholderPump);
            var sim = new Simulation(PlaceholderBody.Build(6), sc);
            sim.RunDays(3);
            Assert.That(sim.W.OrganismDead);
            Assert.That(sim.W.DeathCause, Is.EqualTo("all heart muscle dead"));
            Assert.That(sim.W.DeathTick, Is.EqualTo(101));
            Assert.That(sim.W.Tick, Is.EqualTo(Budget.TicksPerDay), "run continues to the end of that day and stops");
        }

        [Test]
        public void HeartWorkDrivesCardiacOutputAndBreathingDrivesAir()
        {
            var w = PlaceholderBody.Build(8);
            var sim = new Simulation(w, null);
            sim.RunUntil(30);
            Assert.That(w.CardiacOutput, Is.GreaterThanOrEqualTo(0));
            long air30 = w.Ledger.ExtOf(Iface.Air, S.O2);
            Assert.That(air30, Is.GreaterThan(0));
            w.RemoveCells(Budget.TPlaceholderPump, -1, -1, Cause.Removed);
            w.RemoveCells(Budget.TPlaceholderBreather, -1, -1, Cause.Removed);
            sim.RunUntil(40);
            Assert.That(w.CardiacOutput, Is.EqualTo(0), "no pump cells, no flow");
            long air40 = w.Ledger.ExtOf(Iface.Air, S.O2);
            sim.RunUntil(50);
            Assert.That(w.Ledger.ExtOf(Iface.Air, S.O2), Is.EqualTo(air40), "no breathing cells, no air exchange");
        }
    }
}
