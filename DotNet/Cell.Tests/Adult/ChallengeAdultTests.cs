using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Agent F: ACCEPTANCE C3 (S03 dehydration) and C7 (S07 exertion, and the no-neuron control) on the clamp-free adult.
    /// The full runs are Explicit (category AdultGate) for seeds 1-3 and write out/cell/adult/c3-sSEED.txt, c7-sSEED.txt,
    /// c7nn-sSEED.txt. The in-suite tests only check that the scenarios are well formed. Measures follow ACCEPTANCE: rates are
    /// BreathWorkPrev / PumpWorkPrev, window mean against the 60 ticks before; lactate is the Venous pool concentration.</summary>
    public class ChallengeAdultTests
    {
        const int Day = Budget.TicksPerDay;

        // ------------------------------------------------------------ in-suite (fast)
        [Test]
        public void S03_WithholdsWaterForTwoFullDays_AndDrinksAgain()
        {
            var sc = AdultWorld.Scenario(3);
            int lastDry = -1, firstAgain = int.MaxValue;
            foreach (var e in sc.Events)
            {
                if (e.Kind != EvKind.Water) continue;
                for (int t = 0; t < sc.Days * Day; t++)
                    if (e.FiresAt(t, 0)) { if (t < S03Dehydration.DryStartDay * Day) lastDry = Math.Max(lastDry, t); else firstAgain = Math.Min(firstAgain, t); }
            }
            Assert.That(lastDry, Is.LessThan(S03Dehydration.DryStartDay * Day));
            Assert.That(firstAgain, Is.GreaterThanOrEqualTo(S03Dehydration.DrinkAgainDay * Day), "no water on days 2 and 3");
            Assert.That(sc.Days * Day, Is.GreaterThanOrEqualTo(firstAgain + 2 * Day), "2 days follow the first drink");
        }

        [Test]
        public void S07_SetsMuscleDemandForThirtyMinutes_ControlRemovesNeurons()
        {
            var w = AdultFixture.BuildAdult(1);
            var sc = new ScenarioBuilder(); S07Exertion.Define(sc, true);
            var sim = new Simulation(w, sc);
            int mt = w.TissuePool(Budget.CMuscle);
            while (w.Tick < S07Exertion.Start) sim.StepTick();
            Assert.That(w.Signal(mt, Sig.Demand), Is.EqualTo(0));
            sim.StepTick();
            Assert.That(w.Signal(mt, Sig.Demand), Is.GreaterThanOrEqualTo(1), "Demand on during exertion");
            Assert.That(w.CountByType[Budget.TNeuron], Is.EqualTo(0), "control: neurons removed");
            while (w.Tick < S07Exertion.Start + S07Exertion.Duration + 1) sim.StepTick();
            Assert.That(w.Signal(mt, Sig.Demand), Is.EqualTo(0), "Demand off after 30 ticks");
        }

        // ------------------------------------------------------------ Explicit gate runs
        static long Mean(long[] a, int from, int to) { long s = 0; for (int t = from; t < to; t++) s += a[t]; return s / Math.Max(1, to - from); }

        public static string MeasureC3(ulong seed, out AdultRun r, out bool falls, out bool survives, out bool back)
        {
            var sc = AdultWorld.Scenario(3);
            r = new AdultRun(seed, sc, sc.Days * Day);
            var w = r.W;
            int dry = S03Dehydration.DryStartDay, again = S03Dehydration.DrinkAgainDay;
            // urine water per day from the day-end ledger snapshots is not kept by AdultRun; re-run with a per-day reading instead
            var u = UrinePerDay(seed, sc);
            falls = u[dry] < u[dry - 1] && u[dry + 1] < u[dry - 1];
            survives = !w.OrganismDead;
            int rw = again * Day + Budget.DrinkTicks[0], end = rw + 2 * Day, lastOut = -1; long min = long.MaxValue; int minT = 0;
            for (int t = 1; t <= r.Ticks; t++) { if (r.Water[t] < min) { min = r.Water[t]; minT = t; } }
            for (int t = rw; t <= end; t++) { long pct = r.Water[t] * 100 / r.Water0; if (pct < 90 || pct > 110) lastOut = t; }
            back = lastOut < end;
            string s = $"C3 adult seed {seed}: urine water per day {string.Join(", ", u)} (dry days {dry}-{again - 1}); organism {(survives ? "alive" : "dead at " + w.DeathTick + " (" + w.DeathCause + ")")}; " +
                       $"body water min {min * 1000 / r.Water0} permille at tick {minT}, at drink-again {r.Water[rw] * 1000 / r.Water0}, at +2 days {r.Water[end] * 1000 / r.Water0}, last out-of-band tick in the window {lastOut}; " +
                       $"need deaths per day {string.Join(", ", r.NeedDeathsPerDay)}";
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"c3-s{seed}.txt"), s + "\n");
            TestContext.WriteLine(s);
            return s;
        }

        static long[] UrinePerDay(ulong seed, ScenarioBuilder sc)
        {
            var w = AdultFixture.BuildAdult(seed); var sim = new Simulation(w, sc);
            var u = new long[sc.Days]; long prev = 0;
            for (int d = 0; d < sc.Days; d++)
            {
                while (w.Tick < (d + 1) * Day) sim.StepTick();
                long cum = -w.Ledger.ExtOf(Iface.Urine, S.Water); u[d] = cum - prev; prev = cum;
            }
            return u;
        }

        [Test, Explicit, Category("AdultGate")]
        [TestCase(1UL)] [TestCase(2UL)] [TestCase(3UL)]
        public void C3_S03_Dehydration_Seeds(ulong seed)
        {
            MeasureC3(seed, out var r, out bool falls, out bool survives, out bool back);
            Assert.Multiple(() =>
            {
                Assert.That(falls, "urine water per day falls on both dry days");
                Assert.That(survives, "the organism survives");
                Assert.That(back, "body water back in band within 2 days of drinking");
            });
        }

        public sealed class C7Result { public long B0, B1, H0, H1, LacPre, LacWin, LacPeak; public int LacBack = -1, DmgPeak, MuscleLost; public World W; }

        public static C7Result MeasureC7(ulong seed, bool noNeurons, Registry reg = null, string tag = null, bool lungDemand = false)
        {
            var sc = new ScenarioBuilder(); S07Exertion.Define(sc, noNeurons);
            if (lungDemand) sc.Exertion(S07Exertion.Start, 0, Budget.CLung, S07Exertion.Level, S07Exertion.Duration);   // what-if only
            var w = AdultFixture.BuildAdult(seed, reg); var sim = new Simulation(w, sc);
            int s = S07Exertion.Start, e = s + S07Exertion.Duration, n = e + 121;
            var br = new long[n]; var hr = new long[n]; var lac = new long[n]; var dmg = new int[n];
            int ven = w.BloodPool(Budget.CVenous), mt = w.TissuePool(Budget.CMuscle), m0 = 0;
            for (int t = 1; t < n; t++)
            {
                sim.StepTick();
                br[t] = w.BreathWorkPrev; hr[t] = w.PumpWorkPrev; lac[t] = AdultWorld.Conc(w, ven, S.Lactate);
                int ds = 0, m = 0; for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == mt && w.CType[i] == Budget.TSkeletalMuscle) { ds += w.CDamage[i]; m++; }
                dmg[t] = ds; if (t == s - 1) m0 = m; if (t == n - 1) m0 -= m;
            }
            var c = new C7Result { W = w, B0 = Mean(br, s - 60, s), B1 = Mean(br, s, e), H0 = Mean(hr, s - 60, s), H1 = Mean(hr, s, e), LacPre = Mean(lac, s - 60, s), LacWin = Mean(lac, s, e), MuscleLost = m0 };
            for (int t = s; t < e; t++) c.LacPeak = Math.Max(c.LacPeak, lac[t]);
            for (int t = e; t < n; t++) if (c.LacBack < 0 && lac[t] * 10 <= c.LacPre * 11) c.LacBack = t;
            for (int t = s; t < n; t++) c.DmgPeak = Math.Max(c.DmgPeak, dmg[t]);
            string str = $"C7 adult seed {seed}{(noNeurons ? " NO NEURONS" : "")}: breathing {c.B0} -> {c.B1}, heart {c.H0} -> {c.H1}; venous lactate mean {c.LacPre} -> {c.LacWin} (peak {c.LacPeak}), back within 110 % at tick {c.LacBack}; " +
                         $"Muscle-compartment muscle damage peak sum {c.DmgPeak}, muscle cells lost {c.MuscleLost}; organism {(w.OrganismDead ? "dead at " + w.DeathTick + " (" + w.DeathCause + ")" : "alive")}";
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"c7{(noNeurons ? "nn" : "")}-s{seed}.txt"), str + "\n");
            TestContext.WriteLine(str);
            return c;
        }

        [Test, Explicit, Category("AdultGate")]
        [TestCase(1UL)] [TestCase(2UL)] [TestCase(3UL)]
        public void C7_S07_Exertion_Seeds(ulong seed)
        {
            var c = MeasureC7(seed, false);
            var nn = MeasureC7(seed, true);
            Assert.Multiple(() =>
            {
                Assert.That(c.B1, Is.GreaterThan(c.B0), "breathing rate rises");
                Assert.That(c.H1, Is.GreaterThan(c.H0), "heart rate rises");
                Assert.That(c.LacWin, Is.GreaterThan(c.LacPre), "lactate rises (window mean against the 60 ticks before)");
                Assert.That(c.LacBack, Is.GreaterThanOrEqualTo(0), "lactate returns within 2 hours");
                Assert.That(nn.DmgPeak > 0 || nn.MuscleLost > 0, "without neurons muscle cells take damage");
            });
        }

        // ------------------------------------------------------------ diagnostics (Explicit, not a test of a line)
        /// <summary>Per tick around the exertion: Muscle work, muscle-cell ATP/O2/lactate means, Muscle tissue O2/CO2/lactate,
        /// lung and brain capillary CO2/O2, drive in the Lung pool, breath and pump. CH_PROBE_SEED (1), CH_PROBE_NN (0), CH_PROBE_FROM/TO/EVERY (ticks), CH_PROBE_S01=1 (S01 instead of S07).
        /// Writes out/cell/adult/c7-probe-sSEED.txt.</summary>
        static int Env(string n, int d) => int.TryParse(Environment.GetEnvironmentVariable(n), out var v) ? v : d;

        [Test, Explicit]
        public void ExertionProbe()
        {
            int seed = int.TryParse(Environment.GetEnvironmentVariable("CH_PROBE_SEED"), out var sd) ? sd : 1;
            bool nn = Environment.GetEnvironmentVariable("CH_PROBE_NN") == "1";
            int from = Env("CH_PROBE_FROM", S07Exertion.Start - 20), to = Env("CH_PROBE_TO", S07Exertion.Start + S07Exertion.Duration + 150), every = Env("CH_PROBE_EVERY", 1);
            var sc = Environment.GetEnvironmentVariable("CH_PROBE_S01") == "1" ? AdultWorld.Scenario(1) : new ScenarioBuilder();
            if (sc.Events.Count == 0) S07Exertion.Define(sc, nn);
            var w = AdultFixture.BuildAdult((ulong)seed); var sim = new Simulation(w, sc);
            int mt = w.TissuePool(Budget.CMuscle), mb = w.BloodPool(Budget.CMuscle), lb = w.BloodPool(Budget.CLung), bb = w.BloodPool(Budget.CBrain), lt = lb + 1, ven = w.BloodPool(Budget.CVenous), art = w.BloodPool(Budget.CArterial);
            int ml = w.LocalOfCompSafe(Budget.CMuscle);
            var sb = new StringBuilder("tick | MuscleWork | muscle cells n ATP O2 lac glu gly | MuscleTis O2 CO2 lac | MuscleBlood O2 CO2 | LungCap O2 CO2 | BrainCap O2 CO2 | Art CO2 | Ven lac | LungDrive | breath pump\n");
            for (int t = 1; t <= to; t++)
            {
                sim.StepTick();
                if (t < from || (t - from) % every != 0) continue;
                long n = 0, atp = 0, o2 = 0, la = 0, gl = 0, gy = 0;
                for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == mt && w.CType[i] == Budget.TSkeletalMuscle)
                    { int b = i * World.CS; n++; atp += w.Inv[b + S.ATP]; o2 += w.Inv[b + S.O2]; la += w.Inv[b + S.Lactate]; gl += w.Inv[b + S.Glucose]; gy += w.Inv[b + S.Glycogen]; }
                n = Math.Max(1, n);
                sb.AppendLine($"{t} | {w.WorkPrev[ml]} | {n} {atp / n} {o2 / n} {la / n} {gl / n} {gy / n} | {AdultWorld.Conc(w, mt, S.O2)} {AdultWorld.Conc(w, mt, S.CO2)} {AdultWorld.Conc(w, mt, S.Lactate)} | {AdultWorld.Conc(w, mb, S.O2)} {AdultWorld.Conc(w, mb, S.CO2)} | " +
                              $"{AdultWorld.Conc(w, lb, S.O2)} {AdultWorld.Conc(w, lb, S.CO2)} | {AdultWorld.Conc(w, bb, S.O2)} {AdultWorld.Conc(w, bb, S.CO2)} | {AdultWorld.Conc(w, art, S.CO2)} | {AdultWorld.Conc(w, ven, S.Lactate)} | {w.Signal(lt, Sig.NeuralDrive)} | {w.BreathWorkPrev} {w.PumpWorkPrev}");
            }
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"c7-probe-s{seed}{(nn ? "-nn" : "")}{(Environment.GetEnvironmentVariable("CH_PROBE_S01") == "1" ? "-s01" : "")}.txt"), sb.ToString());
        }
        /// <summary>What-if measurement (Explicit, not a test of a line, nothing committed to Cell.Sim): a fresh Registry whose rules
        /// are changed in memory before the adult is built, to measure the change C7 needs in files agent F does not own.
        /// CH_WHATIF_CO2 = new NeuronSenseHighCO2 threshold (rule 143 cond; Budget.SenseCO2High is 20000);
        /// CH_WHATIF_DEMANDGLY = 1 adds, first in the skeletal muscle's order, glycolysis and glycogen release gated by Demand >= 1
        /// (quanta CH_WHATIF_GLYQ, default 100); CH_WHATIF_LUNGDEMAND = 1 also sets Demand in the Lung tissue pool (breathing muscles). Runs S07 seeds 1-3 and a 2-day S01 and S04 60 % check on seed 1.
        /// Writes out/cell/adult/whatif-TAG.txt.</summary>
        [Test, Explicit]
        public void WhatIf()
        {
            int co2 = Env("CH_WHATIF_CO2", 0), gly = Env("CH_WHATIF_DEMANDGLY", 0), glyQ = Env("CH_WHATIF_GLYQ", 100), lung = Env("CH_WHATIF_LUNGDEMAND", 0);
            string tag = $"co2{co2}-gly{gly}q{glyQ}-lung{lung}";
            Registry Make()
            {
                var reg = new Registry();
                if (co2 > 0) foreach (var r in reg.Rules.All) if (r.Name == "NeuronSenseHighCO2") r.Conds[0].Value = co2;
                if (gly > 0)
                {
                    reg.Rules.Add(new Rule { Id = 690, Name = "WhatIfDemandGlycolysis", Fn = Fn.Metabolise, Recipe = Budget.RGlycolysis, Quantum = glyQ,
                        Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Demand, 1), Cond.Lt(Op.CellSlot, S.ATP, 4000) } });
                    reg.Rules.Add(new Rule { Id = 691, Name = "WhatIfDemandGlycogen", Fn = Fn.Store, Recipe = Budget.RGlycogenRelease, Quantum = glyQ,
                        Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Demand, 1), Cond.Lt(Op.CellSlot, S.Glucose, glyQ) } });
                    var t = reg.TypeById[Budget.TSkeletalMuscle];
                    t.Rules.Insert(0, new RuleRef(691, 0)); t.Rules.Insert(0, new RuleRef(690, 0));
                }
                return reg;
            }
            var sb = new StringBuilder($"what-if {tag}").AppendLine();
            for (ulong sd = 1; sd <= 3; sd++)
            {
                var c = MeasureC7(sd, false, Make(), "-" + tag, lung > 0);
                sb.AppendLine($"seed {sd}: breathing {c.B0} -> {c.B1}, heart {c.H0} -> {c.H1}, venous lactate mean {c.LacPre} -> {c.LacWin} (peak {c.LacPeak}), back at {c.LacBack}");
            }
            {
                var w = AdultFixture.BuildAdult(1, Make()); var sim = new Simulation(w, AdultWorld.Scenario(1));
                long b = 0; int n = 0; while (w.Tick < 2 * Day) { sim.StepTick(); if (w.Tick > 300) { b += w.BreathWorkPrev; n++; } }
                sb.AppendLine($"S01 2 days seed 1: organism {(w.OrganismDead ? "dead " + w.DeathCause : "alive")}, neuron deaths {w.Ledger.DeathsOf(Budget.TNeuron)}, heart deaths {w.Ledger.DeathsOf(Budget.THeartMuscle)}, need deaths {AdultWorld.NeedDeathsAll(w)}, mean breathing {b / Math.Max(1, n)}");
            }
            {
                var sc = new ScenarioBuilder(); S04LowOxygen.Define(sc, 60);
                var w = AdultFixture.BuildAdult(1, Make()); var sim = new Simulation(w, sc);
                int s0 = Budget.S04Start, e0 = s0 + Budget.S04Duration; long b0 = 0, b1 = 0, h0 = 0, h1 = 0;
                while (w.Tick < e0) { sim.StepTick(); int t = w.Tick; if (t > s0 - 60 && t <= s0) { b0 += w.BreathWorkPrev; h0 += w.PumpWorkPrev; } else if (t > s0) { b1 += w.BreathWorkPrev; h1 += w.PumpWorkPrev; } }
                sb.AppendLine($"S04 60 % seed 1: breathing {b0 / 60} -> {b1 / (e0 - s0)}, heart {h0 / 60} -> {h1 / (e0 - s0)}, neuron deaths {w.Ledger.DeathsOf(Budget.TNeuron)}");
            }
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"whatif-{tag}.txt"), sb.ToString());
            TestContext.WriteLine(sb.ToString());
        }
    }
}
