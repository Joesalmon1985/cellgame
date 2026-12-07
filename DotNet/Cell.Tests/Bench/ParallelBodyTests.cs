using System;
using System.Collections.Generic;
using System.Threading;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests.Bench
{
    /// <summary>ACCEPTANCE A5 and P4 (agent F): a body run alone and the same body run among others in parallel give equal day-end
    /// hashes; the steady-state tick loop does not allocate, alone or in parallel. Runs on the bench fixture: "adult" when it is
    /// registered, else the kernel placeholder. Compares runs with each other; no hash constant. The full 32-body check runs
    /// from the runner (`cell-run bench --bodies 32 --verify`), not in the suite.</summary>
    public class ParallelBodyTests
    {
        static string BenchFixture()
        {
            var reg = Registry.Default;
            foreach (var kv in reg.Fixtures)
                if (string.Equals(((IFixture)Activator.CreateInstance(kv.Value)).Name, "adult", StringComparison.OrdinalIgnoreCase)) return "adult";
            return "placeholder";
        }

        static Simulation Body(ulong seed, int scenario)
        {
            var reg = Registry.Default;
            var sc = new ScenarioBuilder();
            reg.Scenario(reg.Scenarios.ContainsKey(scenario) ? scenario : 1).Define(sc);
            return new Simulation(reg.Fixture(BenchFixture()).Build(seed, reg), sc);
        }

        /// <summary>Runs every simulation on its own thread at the same time (shared Registry.Default, nothing else shared).</summary>
        static void RunTogether(IList<Simulation> sims, Action<int, Simulation> body)
        {
            var errors = new List<Exception>();
            var start = new ManualResetEventSlim(false);
            var threads = new Thread[sims.Count];
            for (int k = 0; k < sims.Count; k++)
            {
                int kk = k;
                threads[k] = new Thread(() => { try { start.Wait(); body(kk, sims[kk]); } catch (Exception e) { lock (errors) errors.Add(e); } }) { IsBackground = true };
                threads[k].Start();
            }
            start.Set();
            foreach (var t in threads) t.Join();
            if (errors.Count > 0) throw new AggregateException(errors);
        }

        [Test]
        public void BodyAloneEqualsSameBodyAmongEightInParallel()
        {
            const int n = 8, days = 2;
            var together = new List<Simulation>();
            for (int k = 0; k < n; k++) together.Add(Body((ulong)(k + 1), k % 2 == 0 ? 1 : 4));   // mixed scenarios: bodies differ
            RunTogether(together, (k, s) => s.RunDays(days));
            for (int k = 0; k < n; k++)
            {
                var alone = Body((ulong)(k + 1), k % 2 == 0 ? 1 : 4);
                alone.RunDays(days);
                var t = together[k];
                Assert.That(t.Days.Count, Is.EqualTo(alone.Days.Count), "body " + k + " day count");
                for (int d = 0; d < alone.Days.Count; d++)
                {
                    Assert.That(t.Days[d].Hash, Is.EqualTo(alone.Days[d].Hash), $"body {k} (seed {k + 1}) day {alone.Days[d].Day}: parallel differs from alone");
                    Assert.That(t.Days[d].Check.Balanced, t.Days[d].Check.ToString());
                }
            }
            Assert.That(together[0].Days[0].Hash, Is.Not.EqualTo(together[2].Days[0].Hash), "different seeds should give different bodies");
        }

        [Test]
        public void TickLoopDoesNotAllocateAtSteadyStateOnTheBenchFixture()
        {
            var sim = Body(9, 1);
            sim.RecordDays = false;
            sim.RunUntil(600);
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int k = 0; k < 600; k++) sim.StepTick();
            long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.That(allocated, Is.LessThanOrEqualTo(1024), $"bytes allocated in 600 ticks on fixture '{BenchFixture()}'");
        }

        [Test]
        public void TickLoopDoesNotAllocateWhenFourBodiesRunInParallel()
        {
            var sims = new List<Simulation>();
            for (int k = 0; k < 4; k++) { var s = Body((ulong)(20 + k), 1); s.RecordDays = false; sims.Add(s); }
            var alloc = new long[sims.Count];
            RunTogether(sims, (k, s) =>
            {
                s.RunUntil(600);
                long before = GC.GetAllocatedBytesForCurrentThread();
                for (int i = 0; i < 600; i++) s.StepTick();
                alloc[k] = GC.GetAllocatedBytesForCurrentThread() - before;
            });
            for (int k = 0; k < alloc.Length; k++) Assert.That(alloc[k], Is.LessThanOrEqualTo(1024), "body " + k + ": bytes allocated in 600 ticks");
        }
    }
}
