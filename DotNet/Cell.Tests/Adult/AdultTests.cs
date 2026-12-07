using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>One run of the clamp-free adult (AdultFixture, Registry.Default) with per-tick measures for the G2 lines.</summary>
    public sealed class AdultRun
    {
        public readonly Simulation Sim;
        public World W => Sim.W;
        public readonly int Ticks;
        public readonly int[] Count0 = new int[20];
        public readonly long Live0, Glu0, O20, Urea0, Water0;
        public readonly long[] Glu, O2, Urea, Water, Breath, Pump, Glycogen, Fat;
        public readonly List<long> NeedDeathsPerDay = new List<long>();

        public AdultRun(ulong seed, ScenarioBuilder sc, int ticks)
        {
            var w = AdultFixture.BuildAdult(seed);
            for (int t = 1; t <= 19; t++) Count0[t] = w.CountByType[t];
            Live0 = Live(w);
            int art = w.BloodPool(Budget.CArterial), ven = w.BloodPool(Budget.CVenous);
            Glu0 = AdultWorld.Conc(w, art, S.Glucose); O20 = AdultWorld.ArterialO2(w); Urea0 = Math.Max(1, AdultWorld.Conc(w, ven, S.Urea)); Water0 = AdultWorld.BodyWater(w);
            Ticks = ticks;
            Glu = new long[ticks + 1]; O2 = new long[ticks + 1]; Urea = new long[ticks + 1]; Water = new long[ticks + 1];
            Breath = new long[ticks + 1]; Pump = new long[ticks + 1]; Glycogen = new long[ticks + 1]; Fat = new long[ticks + 1];
            Sim = new Simulation(w, sc);
            long need = 0;
            for (int t = 1; t <= ticks && !w.OrganismDead; t++)
            {
                Sim.StepTick();
                Glu[t] = AdultWorld.Conc(w, art, S.Glucose); O2[t] = AdultWorld.ArterialO2(w); Urea[t] = AdultWorld.Conc(w, ven, S.Urea); Water[t] = AdultWorld.BodyWater(w);
                Breath[t] = w.BreathWorkPrev; Pump[t] = w.PumpWorkPrev;
                Glycogen[t] = Fuel.FuelFixture.Glycogen(w); Fat[t] = Fuel.FuelFixture.StoredFat(w);
                if (t % Budget.TicksPerDay == 0) { long n = AdultWorld.NeedDeathsAll(w); NeedDeathsPerDay.Add(n - need); need = n; }
            }
            Glycogen[0] = Glycogen[1]; Fat[0] = Fat[1];
        }

        public static long Live(World w) { long n = 0; for (int t = 1; t <= 19; t++) n += w.CountByType[t]; return n; }

        /// <summary>Permille of ticks in [from, to] on which lo &lt;= v * 100 / v0 &lt;= hi (percent of the day-0 value).</summary>
        public static int InBandPermille(long[] v, long v0, int lo, int hi, int from, int to)
        {
            int n = 0, ok = 0;
            for (int t = from; t <= to; t++) { n++; long pct = v[t] * 100 / v0; if (pct >= lo && pct <= hi) ok++; }
            return n == 0 ? 0 : ok * 1000 / n;
        }

        public void AssertBalancedAndSameAs(AdultRun b)
        {
            Assert.That(Sim.Days.Count, Is.GreaterThan(0));
            Assert.That(b.Sim.Days.Count, Is.EqualTo(Sim.Days.Count));
            for (int d = 0; d < Sim.Days.Count; d++)
            {
                Assert.That(Sim.Days[d].Check.Balanced, Is.True, "day " + Sim.Days[d].Day + ": " + Sim.Days[d].Check);
                Assert.That(b.Sim.Days[d].Hash, Is.EqualTo(Sim.Days[d].Hash), "day " + Sim.Days[d].Day + " hash differs between two identical runs");
            }
        }

        public long Mean(long[] a, int from, int to) { long s = 0; for (int t = from; t < to; t++) s += a[t]; return s / Math.Max(1, to - from); }
    }

    /// <summary>Integrated adult (gate G2 and the C2/C4 checks on the clamp-free body). The 2-day health test runs in the normal
    /// suite; the 30-day three-seed gate is Explicit (category AdultGate) and writes out/cell/adult/g2-*.txt.</summary>
    public class AdultTests
    {
        const int Day = Budget.TicksPerDay;

        static void Write(string name, string text) => File.WriteAllText(Path.Combine(AdultProbe.OutDir, name), text);

        [Test]
        public void S01_TwoDays_AliveBalancedDeterministic_NoNeuronOrHeartDeath_NeedDeathsAndBandsHold()
        {
            var a = new AdultRun(1, AdultWorld.Scenario(1), 2 * Day);
            var b = new AdultRun(1, AdultWorld.Scenario(1), 2 * Day);
            a.AssertBalancedAndSameAs(b);
            var w = a.W;
            int o2 = AdultRun.InBandPermille(a.O2, a.O20, 50, int.MaxValue, Day + 1, 2 * Day);
            int urea = AdultRun.InBandPermille(a.Urea, a.Urea0, 0, 500, Day + 1, 2 * Day);
            int water = AdultRun.InBandPermille(a.Water, a.Water0, 90, 110, Day + 1, 2 * Day);
            int glu = AdultRun.InBandPermille(a.Glu, a.Glu0, 50, 300, Day + 1, 2 * Day);
            TestContext.WriteLine($"adult 2 days seed 1: live {AdultRun.Live(w)}/{a.Live0}; need deaths per day {string.Join(",", a.NeedDeathsPerDay)}; day-2 band permille O2 {o2} urea {urea} water {water} glucose {glu} (glucose not asserted: gap)");
            Assert.That(w.OrganismDead, Is.False, "B1 alive");
            Assert.That(w.Ledger.DeathsOf(Budget.TNeuron), Is.EqualTo(0), "B3 no neuron dies");
            Assert.That(w.Ledger.DeathsOf(Budget.THeartMuscle), Is.EqualTo(0), "B3 no heart muscle cell dies");
            foreach (var n in a.NeedDeathsPerDay) Assert.That(n * 100, Is.LessThanOrEqualTo(a.Live0), "B5 need deaths at most 1 % per day");
            Assert.That(o2, Is.GreaterThanOrEqualTo(950), "arterial O2 >= 50 % of day 0");
            Assert.That(urea, Is.GreaterThanOrEqualTo(950), "venous urea <= 500 % of day 0");
            Assert.That(water, Is.GreaterThanOrEqualTo(950), "body water 90-110 % of day 0");
        }

        [Test, Explicit, Category("AdultGate")]
        [TestCase(1UL)]
        [TestCase(2UL)]
        [TestCase(3UL)]
        public void G2_S01_30Days(ulong seed)
        {
            var r = new AdultRun(seed, AdultWorld.Scenario(1), 30 * Day);
            var w = r.W;
            var sb = new StringBuilder();
            bool balanced = true; foreach (var d in r.Sim.Days) balanced &= d.Check.Balanced;
            sb.AppendLine($"seed {seed}: organism {(w.OrganismDead ? "DEAD at tick " + w.DeathTick + " (" + w.DeathCause + ")" : "alive")}; day ends {r.Sim.Days.Count}, balanced {balanced}");
            int worst = 0; string worstType = "";
            sb.AppendLine("type day0 -> day30 (permille)");
            for (int t = 1; t <= 19; t++)
            {
                if (r.Count0[t] == 0) continue;
                int pm = w.CountByType[t] * 1000 / r.Count0[t];
                if (Math.Abs(pm - 1000) > worst) { worst = Math.Abs(pm - 1000); worstType = Registry.Default.TypeById[t].Name; }
                sb.AppendLine($"  {Registry.Default.TypeById[t].Name,-14} {r.Count0[t],5} -> {w.CountByType[t],5} ({pm})");
            }
            int glu = AdultRun.InBandPermille(r.Glu, r.Glu0, 50, 300, 2 * Day + 1, r.Ticks);
            int o2 = AdultRun.InBandPermille(r.O2, r.O20, 50, int.MaxValue, 2 * Day + 1, r.Ticks);
            int urea = AdultRun.InBandPermille(r.Urea, r.Urea0, 0, 500, 2 * Day + 1, r.Ticks);
            int water = AdultRun.InBandPermille(r.Water, r.Water0, 90, 110, 2 * Day + 1, r.Ticks);
            long worstNeed = 0; foreach (var n in r.NeedDeathsPerDay) worstNeed = Math.Max(worstNeed, n);
            sb.AppendLine($"B2 largest change {worst} permille ({worstType})");
            sb.AppendLine($"B3 neuron deaths {w.Ledger.DeathsOf(Budget.TNeuron)}, heart muscle deaths {w.Ledger.DeathsOf(Budget.THeartMuscle)}");
            sb.AppendLine($"B4 band permille after day 2: glucose {glu}, arterial O2 {o2}, urea {urea}, body water {water}");
            sb.AppendLine($"B5 need deaths per day {string.Join(",", r.NeedDeathsPerDay)} (worst {worstNeed}, limit {r.Live0 / 100})");
            Write($"g2-seed{seed}.txt", sb.ToString());
            TestContext.WriteLine(sb.ToString());
            Assert.Multiple(() =>
            {
                Assert.That(balanced, Is.True, "A1-A3 day ends balanced");
                Assert.That(w.OrganismDead, Is.False, "B1 alive at day 30");
                Assert.That(worst, Is.LessThanOrEqualTo(150), "B2 every type within 15 % of day 0");
                Assert.That(w.Ledger.DeathsOf(Budget.TNeuron) + w.Ledger.DeathsOf(Budget.THeartMuscle), Is.EqualTo(0), "B3");
                Assert.That(Math.Min(Math.Min(glu, o2), Math.Min(urea, water)), Is.GreaterThanOrEqualTo(950), "B4 each band on >= 95 % of ticks after day 2");
                Assert.That(worstNeed * 100, Is.LessThanOrEqualTo(r.Live0), "B5");
            });
        }

        /// <summary>C2 on the adult: S02 fasting 3 days then refeeding.</summary>
        [Test, Explicit, Category("AdultGate")]
        public void C2_S02_FastingAndRefeeding()
        {
            int fast = S02Fasting.FastStartDay * Day, refeed = S02Fasting.RefeedDay * Day, end = refeed + 2 * Day;
            var r = new AdultRun(1, AdultWorld.Scenario(2), end);
            long g0 = r.Glycogen[fast], f0 = r.Fat[fast];
            int glyHalf = -1, fat10 = -1, crit = -1;
            for (int t = fast; t <= refeed; t++)
            {
                if (glyHalf < 0 && r.Glycogen[t] * 2 <= g0) glyHalf = t;
                if (fat10 < 0 && r.Fat[t] * 10 <= f0 * 9) fat10 = t;
            }
            for (int t = 1; t <= r.Ticks; t++) if (crit < 0 && r.Glu[t] * 4 < r.Glu0) crit = t;
            long gMax = 0; for (int t = refeed; t <= end; t++) gMax = Math.Max(gMax, r.Glycogen[t]);
            string s = $"C2 adult seed 1: glycogen at fast start {g0}, half at tick {glyHalf}; fat {f0} -> {r.Fat[refeed]} at refeed, -10 % at tick {fat10}; first critical glucose tick {crit}; " +
                       $"glycogen max in 2 days of refeeding {gMax} ({gMax * 100 / Math.Max(1, r.Glycogen[1])} % of day 0 {r.Glycogen[1]}); organism dead {r.W.OrganismDead}";
            Write("c2-adult.txt", s + "\n"); TestContext.WriteLine(s);
            Assert.Multiple(() =>
            {
                Assert.That(r.W.OrganismDead, Is.False);
                Assert.That(glyHalf, Is.GreaterThan(0), "glycogen falls by at least 50 %");
                Assert.That(fat10 < 0 || glyHalf < fat10, "glycogen halves before stored fat falls 10 %");
                Assert.That(r.Fat[refeed], Is.LessThan(f0), "stored fat falls over the fast");
                Assert.That(crit, Is.EqualTo(-1), "Arterial glucose never in its critical band");
                Assert.That(gMax * 10, Is.GreaterThanOrEqualTo(r.Glycogen[1] * 8), "glycogen back to 80 % of day 0 within 2 days of refeeding");
            });
        }

        /// <summary>C4a / C4b on the adult: S04 air O2 at 60 % (12 hours) and at 0 %.</summary>
        [Test, Explicit, Category("AdultGate")]
        [TestCase(60)]
        [TestCase(0)]
        public void C4_S04_LowOxygen(int percent)
        {
            int start = Budget.S04Start, end = Budget.S04Start + Budget.S04Duration;
            var sc = new ScenarioBuilder(); S04LowOxygen.Define(sc, percent);
            var r = new AdultRun(1, sc, percent > 0 ? end + 60 : Day);
            var w = r.W;
            long b0 = r.Mean(r.Breath, start - 60, start), b1 = r.Mean(r.Breath, start, end), h0 = r.Mean(r.Pump, start - 60, start), h1 = r.Mean(r.Pump, start, end);
            string s = $"C4 adult {percent} %: breathing {b0} -> {b1}, heart {h0} -> {h1}; neurons {w.CountByType[Budget.TNeuron]}/{r.Count0[Budget.TNeuron]}; organism dead {w.OrganismDead} tick {w.DeathTick} ({w.DeathTick - start} after the change) cause {w.DeathCause}";
            Write($"c4-adult-{percent}.txt", s + "\n"); TestContext.WriteLine(s);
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
