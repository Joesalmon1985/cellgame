using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Gas
{
    /// <summary>Gas and circulation loop (agent A), proved in the gas partial fixture (fixture evidence: fuel, water and
    /// defence loops replaced by labelled clamps, see GasFixture.cs). Every run checks the three ledgers at every day end;
    /// determinism compares two runs (no hash constant).</summary>
    public class GasLoopTests
    {
        /// <summary>One gas-fixture run with per-tick records of the acceptance measures.</summary>
        public sealed class Run
        {
            public World W; public Simulation Sim; public GasWorld.Clamps Clamps;
            public long ArtO2Day0;
            public long[] ArtO2, Pump, Breath, Q, AirO2In;
            public int Ticks;

            public Run(ulong seed, ScenarioBuilder sc, int ticks)
            {
                W = GasWorld.Build(seed, out Clamps);
                Sim = new Simulation(W, sc);
                ArtO2Day0 = GasWorld.ArterialO2(W);
                ArtO2 = new long[ticks + 1]; Pump = new long[ticks + 1]; Breath = new long[ticks + 1]; Q = new long[ticks + 1]; AirO2In = new long[ticks + 1];
                long air = 0;
                while (W.Tick < ticks && !(W.OrganismDead && W.Tick % Budget.TicksPerDay == 0))
                {
                    Sim.StepTick();
                    int t = W.Tick;
                    ArtO2[t] = GasWorld.ArterialO2(W); Pump[t] = W.PumpWorkPrev; Breath[t] = W.BreathWorkPrev; Q[t] = W.CardiacOutput;
                    long a = W.Ledger.ExtOf(Iface.Air, S.O2); AirO2In[t] = a - air; air = a;
                }
                Ticks = W.Tick;
                if (W.Tick % Budget.TicksPerDay != 0) Sim.RecordDay();
            }

            public double Mean(long[] a, int from, int to) { long s = 0; int n = 0; for (int t = from; t < to && t <= Ticks; t++) { s += a[t]; n++; } return n == 0 ? 0 : (double)s / n; }
            public int FirstTickBelow(long[] a, long level, int from) { for (int t = from; t <= Ticks; t++) if (a[t] < level) return t; return -1; }

            public void AssertLedgers()
            {
                Assert.That(Sim.Days.Count, Is.GreaterThan(0));
                foreach (var d in Sim.Days) Assert.That(d.Check.Balanced, "day " + d.Day + ": " + d.Check);
                Assert.That(W.CheckLedgers().Balanced, W.CheckLedgers().ToString());
            }
        }

        static ScenarioBuilder Plain(int days = 1) => new ScenarioBuilder { Days = days };
        static ScenarioBuilder S04(int percent) { var b = new ScenarioBuilder(); S04LowOxygen.Define(b, percent, food: false); return b; }
        const int RemovalTick = 60;

        static void Write(string name, string text) => File.WriteAllText(Path.Combine(GasProbe.OutDir, name), text);

        // ---------------- flows: oxygen reaches tissue and carbon dioxide leaves, at the designed rates ----------------

        [Test]
        public void OxygenReachesTissueAndCarbonDioxideLeavesAtDesignedFlows()
        {
            var r = new Run(1, Plain(), Budget.TicksPerDay);
            r.AssertLedgers();
            var w = r.W; var model = new BudgetModel(w.Reg);
            Assert.That(w.OrganismDead, Is.False);
            // designed use of the loop's own cells per compartment (O2, CO2) vs measured recipe use over the day
            var sb = new StringBuilder("GAS COMPARE (partial fixture, 1 day, seed 1): designed vs measured, per day\n");
            long desO2All = model.BodyUse[S.O2], airIn = w.Ledger.ExtOf(Iface.Air, S.O2), airCO2 = -w.Ledger.ExtOf(Iface.Air, S.CO2);
            foreach (int comp in new[] { Budget.CBrain, Budget.CHeart, Budget.CLung })
            {
                long des = DesignedLoopUse(w.Reg, comp, S.O2), desC = -DesignedLoopUse(w.Reg, comp, S.CO2);
                int c = w.LocalOfComp[comp];
                long meas = -w.Ledger.RecipeNetComp[c * S.Count + S.O2], measC = w.Ledger.RecipeNetComp[c * S.Count + S.CO2];
                long deliv = w.Ledger.CapToTissue[c * S.Count + S.O2];
                sb.AppendLine($"  {w.Comps[c].Name,-6} O2 designed {des,9} used {meas,9} delivered cap->tissue {deliv,9} | CO2 designed {desC,9} made {measC,9}");
                Assert.That(meas, Is.InRange(des * 80 / 100, des * 120 / 100), w.Comps[c].Name + " O2 use within 20 % of design");
                Assert.That(deliv, Is.GreaterThanOrEqualTo(meas * 90 / 100), w.Comps[c].Name + ": O2 is delivered from blood, not drawn from stores");
            }
            long clampDes = r.Clamps.Demand.TotalO2PerDay;
            sb.AppendLine($"  other organs (clamped stand-in for loops B, C, D): O2 designed {clampDes} taken {r.Clamps.Demand.O2Taken} short {r.Clamps.Demand.O2Short} ({r.Clamps.Demand.O2Taken * 100 / Math.Max(1, clampDes)} % delivered)");
            for (int c = 0; c < w.NC; c++)
                if (r.Clamps.Demand.O2PerDay[c] > 0) sb.AppendLine($"    {w.Comps[c].Name,-9} designed {r.Clamps.Demand.O2PerDay[c],9} cap->tissue delivered {w.Ledger.CapToTissue[c * S.Count + S.O2],9}");
            sb.AppendLine($"  whole body: O2 designed {desO2All}, Air O2 in {airIn}; CO2 designed {-model.BodyUse[S.CO2]}, Air CO2 out {airCO2}");
            sb.AppendLine($"  cardiac output mean {r.Mean(r.Q, 60, r.Ticks + 1):F0} (designed {Budget.RestingCardiacOutput}); breathing work mean {r.Mean(r.Breath, 60, r.Ticks + 1):F1}");
            Write("gas-compare.txt", sb.ToString());
            // the loop's own cells' O2 all came in through Air, and their CO2 left through Air (stocks settle within the day)
            long loopO2 = 0, loopCO2 = 0;
            for (int c = 0; c < w.NC; c++) { loopO2 -= w.Ledger.RecipeNetComp[c * S.Count + S.O2]; loopCO2 += w.Ledger.RecipeNetComp[c * S.Count + S.CO2]; }
            Assert.That(airIn, Is.InRange((loopO2 + r.Clamps.Demand.O2Taken) * 90 / 100, (loopO2 + r.Clamps.Demand.O2Taken) * 110 / 100), "Air O2 in = O2 used");
            Assert.That(airCO2, Is.InRange((loopCO2 + r.Clamps.Demand.CO2Given) * 85 / 100, (loopCO2 + r.Clamps.Demand.CO2Given) * 115 / 100), "Air CO2 out = CO2 made");
            Assert.That(r.Mean(r.Q, 60, r.Ticks + 1), Is.InRange(Budget.RestingCardiacOutput * 80 / 100, Budget.RestingCardiacOutput * 130 / 100), "resting cardiac output");
            Assert.That(GasWorld.DeathsByNeed(w), Is.EqualTo(0), "no cell of the loop dies of an unmet need at rest");
        }

        /// <summary>Designed per-day use of a substance by the gas loop's own cells (and the breathing muscle) in a compartment.</summary>
        public static long DesignedLoopUse(Registry reg, int comp, int s)
        {
            long use = 0;
            foreach (var kv in reg.TypeBudgets)
            {
                var tb = kv.Value;
                bool mine = Array.IndexOf(GasWorld.LoopTypes, tb.Id) >= 0 || (tb.Id == Budget.TSkeletalMuscle && comp == Budget.CLung);
                if (!mine) continue;
                for (int k = 0; k + 1 < tb.Place.Length; k += 2)
                {
                    if (tb.Place[k] != comp) continue;
                    long atpDay = (long)(tb.Upkeep + tb.ActionAtp) * tb.Place[k + 1] * Budget.TicksPerDay;
                    long glu = atpDay * tb.MixGlucose / 1000 / Budget.AtpPerGlucose, fa = atpDay * tb.MixFat / 1000 / Budget.AtpPerFattyAcid;
                    if (s == S.O2) use += 6 * glu + 23 * fa; else if (s == S.CO2) use -= 6 * glu + 16 * fa;
                }
            }
            return use;
        }

        [Test]
        public void GasLoopIsDeterministic()
        {
            var a = new Run(5, S04(60), Budget.TicksPerDay);
            var b = new Run(5, S04(60), Budget.TicksPerDay);
            a.AssertLedgers(); b.AssertLedgers();
            Assert.That(a.Sim.Days.Count, Is.EqualTo(b.Sim.Days.Count));
            for (int k = 0; k < a.Sim.Days.Count; k++) Assert.That(a.Sim.Days[k].Hash, Is.EqualTo(b.Sim.Days[k].Hash), "day-end hash " + k);
            Assert.That(a.W.Hash(), Is.EqualTo(b.W.Hash()));
            CollectionAssert.AreEqual(a.Pump, b.Pump); CollectionAssert.AreEqual(a.Breath, b.Breath);
        }

        // ---------------- S04 and the reflex ----------------

        [TestCase(1UL)]
        [TestCase(2UL)]
        [TestCase(3UL)]
        public void S04At60PercentBreathingAndHeartRateRiseAndNoNeuronDies(ulong seed)
        {
            int start = Budget.S04Start, end = Budget.S04Start + Budget.S04Duration;
            var r = new Run(seed, S04(Budget.S04LowPercent), end + 60);
            r.AssertLedgers();
            double b0 = r.Mean(r.Breath, start - 60, start), b1 = r.Mean(r.Breath, start, end);
            double h0 = r.Mean(r.Pump, start - 60, start), h1 = r.Mean(r.Pump, start, end);
            Write($"gas-s04-60-seed{seed}.txt", $"breathing {b0:F1} -> {b1:F1}  heart {h0:F1} -> {h1:F1}  neurons {r.W.CountByType[Budget.TNeuron]}/{r.W.Ledger.Count0[Budget.TNeuron]}  need deaths {GasWorld.DeathsByNeed(r.W)}\n");
            Assert.That(b1, Is.GreaterThanOrEqualTo(b0 * 1.2), "breathing rate rises by at least 20 %");
            Assert.That(h1, Is.GreaterThanOrEqualTo(h0 * 1.2), "heart rate rises by at least 20 %");
            Assert.That(r.W.Ledger.DeathsOf(Budget.TNeuron), Is.EqualTo(0), "no neuron dies");
            Assert.That(r.W.OrganismDead, Is.False);
        }

        [TestCase(1UL)]
        [TestCase(2UL)]
        [TestCase(3UL)]
        public void S04At0PercentAllNeuronsDieWithin30TicksAndDeathIsRecorded(ulong seed)
        {
            var r = new Run(seed, S04(0), Budget.TicksPerDay);
            r.AssertLedgers();
            Write($"gas-s04-0-seed{seed}.txt", $"organism death tick {r.W.DeathTick} ({r.W.DeathTick - Budget.S04Start} ticks after the change) cause {r.W.DeathCause}\n");
            Assert.That(r.W.CountByType[Budget.TNeuron], Is.EqualTo(0));
            Assert.That(r.W.OrganismDead);
            Assert.That(r.W.DeathCause, Is.EqualTo("all neurons dead"));
            Assert.That(r.W.DeathTick - Budget.S04Start, Is.LessThanOrEqualTo(30), "all neurons dead within 30 ticks of the change (K27)");
            Assert.That(r.W.Ledger.Deaths[Budget.TNeuron * CauseInfo.Count + (int)Cause.Oxygen], Is.GreaterThan(0), "neurons die of the oxygen need");
        }

        [Test]
        public void WithoutNeuronsBreathingAndHeartStayAtRestingRate()
        {
            // the reflex is the neurons' work: remove them before the low-oxygen challenge, rates do not rise by 20 %
            int start = Budget.S04Start, end = Budget.S04Start + Budget.S04Duration;
            var sc = S04(Budget.S04LowPercent); sc.Removal(RemovalTick, Budget.TNeuron);
            var r = new Run(1, sc, start + 120);
            r.AssertLedgers();
            Assert.That(r.W.OrganismDead, "removing every neuron is organism death");
            Assert.That(r.W.DeathCause, Is.EqualTo("all neurons dead"));
            Assert.That(r.W.DeathTick, Is.EqualTo(RemovalTick + 1));
            double b0 = r.Mean(r.Breath, start - 60, start), b1 = r.Mean(r.Breath, start, Math.Min(end, r.Ticks + 1));
            double h0 = r.Mean(r.Pump, start - 60, start), h1 = r.Mean(r.Pump, start, Math.Min(end, r.Ticks + 1));
            Write("gas-removal-neuron.txt", $"breathing {b0:F1} -> {b1:F1}  heart {h0:F1} -> {h1:F1} (no neurons; organism death at {r.W.DeathTick})\n");
            Assert.That(b1, Is.LessThan(b0 * 1.2), "no neurons: breathing does not rise by 20 %");
            Assert.That(h1, Is.LessThan(h0 * 1.2), "no neurons: heart rate does not rise by 20 %");
            Assert.That(r.Mean(r.Breath, start - 60, start), Is.LessThanOrEqualTo(Budget.BreathWorkRest * GasWorld.BreathingCells), "resting breathing work");
        }
    }
}
