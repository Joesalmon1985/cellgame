using System;
using System.IO;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Fix N (gas, brain): C4a and C4b on the clamp-free adult for seeds 1-3, with the same measures and assertions as
    /// AdultTests.C4_S04_LowOxygen (which runs seed 1). Explicit (category AdultGate); writes out/cell/adult/c4-adult-PCT-sSEED.txt.</summary>
    public class GasAdultTests
    {
        public static string Measure(ulong seed, int percent, out AdultRun r, out long b0, out long b1, out long h0, out long h1)
        {
            int start = Budget.S04Start, end = Budget.S04Start + Budget.S04Duration;
            var sc = new ScenarioBuilder(); S04LowOxygen.Define(sc, percent);
            r = new AdultRun(seed, sc, percent > 0 ? end + 60 : Budget.TicksPerDay);
            var w = r.W;
            b0 = r.Mean(r.Breath, start - 60, start); b1 = r.Mean(r.Breath, start, end); h0 = r.Mean(r.Pump, start - 60, start); h1 = r.Mean(r.Pump, start, end);
            string s = $"C4 adult {percent} % seed {seed}: breathing {b0} -> {b1} ({(b1 - b0) * 100 / Math.Max(1, b0)} %), heart {h0} -> {h1} ({(h1 - h0) * 100 / Math.Max(1, h0)} %); " +
                       $"neurons {w.CountByType[Budget.TNeuron]}/{r.Count0[Budget.TNeuron]}, neuron deaths {w.Ledger.DeathsOf(Budget.TNeuron)}; organism dead {w.OrganismDead} tick {w.DeathTick} ({w.DeathTick - start} after the change) cause {w.DeathCause}";
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"c4-adult-{percent}-s{seed}.txt"), s + "\n");
            TestContext.WriteLine(s);
            return s;
        }

        [Test, Explicit, Category("AdultGate")]
        [TestCase(1UL, 60)] [TestCase(2UL, 60)] [TestCase(3UL, 60)]
        [TestCase(1UL, 0)] [TestCase(2UL, 0)] [TestCase(3UL, 0)]
        public void C4_S04_LowOxygen_Seeds(ulong seed, int percent)
        {
            Measure(seed, percent, out var r, out long b0, out long b1, out long h0, out long h1);
            var w = r.W; int start = Budget.S04Start;
            if (percent > 0)
                Assert.Multiple(() =>
                {
                    Assert.That(b1 * 10, Is.GreaterThanOrEqualTo(b0 * 12), "breathing rate rises by at least 20 %");
                    Assert.That(h1 * 10, Is.GreaterThanOrEqualTo(h0 * 12), "heart rate rises by at least 20 %");
                    Assert.That(w.Ledger.DeathsOf(Budget.TNeuron), Is.EqualTo(0), "no neuron dies");
                });
            else
                Assert.Multiple(() =>
                {
                    Assert.That(w.CountByType[Budget.TNeuron], Is.EqualTo(0));
                    Assert.That(w.OrganismDead);
                    Assert.That(w.DeathCause, Is.EqualTo("all neurons dead"));
                    Assert.That(w.DeathTick - start, Is.LessThanOrEqualTo(30), "all neurons dead within 30 ticks of the change");
                });
        }
    }
}
