using System;
using System.IO;
using System.Linq;
using Cell.Sim;
using Cell.Tests.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Embryo
{
    /// <summary>Embryo acceptance E1-E5 (ACCEPTANCE.md "Embryo (S00)") on the registered fixture "embryo" (one founding cell,
    /// no test boundaries) and scenario S00. Every run checks the three ledgers at every day end; determinism compares two runs.
    /// The only test boundary used is the Morphogen SignalClamp in the E3 control (fixture evidence, labelled).</summary>
    public class EmbryoTests
    {
        static Simulation s00, cut;
        static readonly object gate = new object();
        static int[] liveRuleAtDay;              // rule-evaluating (non-light) cells at each day end of the S00 run
        static int cutLive, cutPeakAfter, cutLiveDayAfter;

        static int LiveRule(World w) => w.Live - w.CountRole(Role.Light);

        /// <summary>The full S00 run and the supply-cut control (cut at the end of day 1), each run once and shared.</summary>
        static void EnsureRuns()
        {
            lock (gate)
            {
                if (s00 != null) return;
                var a = EmbryoWorld.Make(1);
                a.RunDays(Budget.S00Days);
                var types = a.W.Reg.TypeById;
                liveRuleAtDay = a.Days.Select(d => d.Live - d.CountByType.Select((n, t) => t < types.Length && types[t] != null && types[t].Light ? n : 0).Sum()).ToArray();

                int cutTick = Budget.TicksPerDay;
                var c = EmbryoWorld.Make(1, cutTick);
                c.RunUntil(cutTick);
                cutLive = LiveRule(c.W);
                int peak = 0;
                while (c.W.Tick < Budget.S00Days * Budget.TicksPerDay && !(c.W.OrganismDead && c.W.Tick % Budget.TicksPerDay == 0))
                {
                    c.StepTick();
                    peak = Math.Max(peak, LiveRule(c.W));
                    if (c.W.Tick == cutTick + Budget.TicksPerDay) cutLiveDayAfter = LiveRule(c.W);
                }
                cutPeakAfter = peak;
                File.WriteAllText(Path.Combine(EmbryoWorld.OutDir, "embryo-tests-summary.txt"),
                    "S00 seed 1, end tick " + a.W.Tick + ": live " + a.W.Live + " (rule cells " + LiveRule(a.W) + ")\n  " + EmbryoWorld.Counts(a.W) +
                    "\n  adult types arisen: " + string.Join(",", EmbryoWorld.AdultTypesArisen(a.W).Select(t => a.W.Reg.TypeById[t].Name)) +
                    "\n  rule cells at day ends: " + string.Join(",", liveRuleAtDay) +
                    "\n  deaths: " + EmbryoWorld.Deaths(a.W) +
                    "\nCut at tick " + cutTick + ": rule cells at cut " + cutLive + ", peak after " + cutPeakAfter + ", one day after " + cutLiveDayAfter +
                    "; organism dead " + c.W.OrganismDead + " at " + c.W.DeathTick + " (" + c.W.DeathCause + ")\n  deaths: " + EmbryoWorld.Deaths(c.W) + "\n");
                s00 = a; cut = c;
            }
        }

        static void AssertBalancedEveryDay(Simulation sim)
        {
            Assert.That(sim.Days.Count, Is.GreaterThan(0));
            foreach (var d in sim.Days) Assert.That(d.Check.Balanced, "day " + d.Day + ": " + d.Check);
            Assert.That(sim.W.CheckLedgers().Balanced, sim.W.CheckLedgers().ToString());
        }

        [Test]
        public void FixtureHasExactlyOneFoundingCellAndNoTestBoundaries()
        {
            var reg = Registry.Default;
            var w = reg.Fixture("embryo").Build(1, reg);
            Assert.That(w.Graph, Is.EqualTo(Graph.Embryo));
            Assert.That(w.Live, Is.EqualTo(1));
            Assert.That(w.CountByType[Budget.TBlastomere], Is.EqualTo(1));
            Assert.That(w.Ledger.Count0.Sum(), Is.EqualTo(1));
            Assert.That(w.TestBoundaries.Count, Is.EqualTo(0));
            Assert.That(reg.Fixture("2").Name, Is.EqualTo("embryo"));
            foreach (var f in new[] { "Fixtures/EmbryoFixture.cs", "Scenarios/S00Embryo.cs", "Budget/BudgetEmbryo.cs", "Rules/EmbryoRules.cs", "Physiology/EmbryoPlacenta.cs", "Compartments/EmbryoCompartments.cs" })
                Assert.That(File.ReadAllText(Path.Combine(Src.SimDir, f)), Does.Not.Contain("Clamp"), f);
        }

        [Test]
        public void E1_FirstFourDivisionsConserveMatterWithNoOutsideSupply()
        {
            var sim = EmbryoWorld.Make(1);
            var w = sim.W;
            while (w.Live < 16 && w.Tick < Budget.ImplantTick) sim.StepTick();
            Assert.That(w.Live, Is.EqualTo(16), "four rounds of cleavage give 16 cells before implantation (tick " + w.Tick + ")");
            Assert.That(w.Ledger.Births[Budget.TBlastomere], Is.EqualTo(15));
            Assert.That(w.Tick, Is.LessThan(Budget.ImplantTick));
            for (int k = 0; k < w.Ledger.Ext.Length; k++) Assert.That(w.Ledger.Ext[k], Is.EqualTo(0), "no matter crossed any interface");
            var chk = w.CheckLedgers();
            Assert.That(chk.Balanced, chk.ToString());
            // cleavage: the zygote's 16 bodies are divided, not grown
            long bodyAA = 0;
            for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0) { bodyAA += w.CellSlot(i, S.BodyAA); Assert.That(w.BodyPermille(i), Is.InRange(900, 1100), "cell " + i); }
            Assert.That(bodyAA, Is.LessThanOrEqualTo((long)Budget.ZygoteBodies * Budget.EmbryoBodyAA + Budget.ZygoteWearMargin), "no growth during cleavage");
        }

        [Test]
        public void E2_OuterCellsBecomeTrophoblastAndAbsorbMaternalSupply()
        {
            EnsureRuns();
            var w = s00.W;
            int outer = w.TissuePool(Budget.CEmbryoOuter);
            int tropho = 0, inner = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (w.CAlive[i] == 0) continue;
                if (w.CType[i] == Budget.TTrophoblast) { tropho++; Assert.That(w.CPool[i], Is.EqualTo(outer), "every trophoblast is in the outer compartment"); }
                else if (w.CPool[i] != outer) inner++;
            }
            Assert.That(tropho, Is.GreaterThanOrEqualTo(8));
            Assert.That(inner, Is.GreaterThan(0));
            Assert.That(w.Ledger.DiffIn[Budget.TTrophoblast], Is.GreaterThanOrEqualTo(8), "trophoblasts arise by Differentiate from blastomeres");
            // Glucose reaches the embryo from the Maternal pool only by trophoblast Absorb (no passive glucose path), so burning more
            // glucose than the embryo started with shows the trophoblasts absorbed maternal supply.
            long burned = -w.Ledger.RecipeNet[S.Glucose];
            Assert.That(w.Ledger.ExtOf(Iface.Maternal, S.Glucose), Is.Not.EqualTo(0));
            Assert.That(burned, Is.GreaterThan(2 * w.Ledger.Stock0[S.Glucose]), "glucose burned " + burned + " vs starting stock " + w.Ledger.Stock0[S.Glucose]);
        }

        [Test]
        public void E3_ThreeGermLayersFormFromMorphogen()
        {
            EnsureRuns();
            var w = s00.W;
            foreach (int t in new[] { Budget.TEctoderm, Budget.TMesoderm, Budget.TEndoderm })
                Assert.That(w.Ledger.DiffIn[t], Is.GreaterThan(0), w.Reg.TypeById[t].Name + " arises by Differentiate");

            // Control (fixture evidence): Morphogen held at 0 in every embryo pool by a test SignalClamp -> no mesoderm, no endoderm.
            var c = EmbryoWorld.Make(1);
            foreach (var comp in new[] { Budget.CEmbryoOuter, Budget.CEmbryoInner, Budget.CEmbryoEctoderm, Budget.CEmbryoMesoderm, Budget.CEmbryoEndoderm })
                c.W.TestBoundaries.Add(new SignalClamp(c.W.TissuePool(comp), Sig.Morphogen, 0));
            c.RunDays(2);
            AssertBalancedEveryDay(c);
            Assert.That(c.W.Ledger.DiffIn[Budget.TEctoderm], Is.GreaterThan(0), "without Morphogen the inner cells still commit (ectoderm, the default)");
            Assert.That(c.W.Ledger.DiffIn[Budget.TMesoderm], Is.EqualTo(0));
            Assert.That(c.W.Ledger.DiffIn[Budget.TEndoderm], Is.EqualTo(0));
        }

        [Test]
        public void E4_AtLeastEightAdultTypesAriseByDifferentiate()
        {
            EnsureRuns();
            var w = s00.W;
            var arisen = EmbryoWorld.AdultTypesArisen(w);
            Assert.That(arisen.Length, Is.GreaterThanOrEqualTo(8), "adult types: " + string.Join(",", arisen));
            for (int t = 1; t <= 19 && t < w.Ledger.Count0.Length; t++) Assert.That(w.Ledger.Count0[t], Is.EqualTo(0), "no adult cell placed by the fixture");
            Assert.That(w.CheckLedgers().CellResidual, Is.EqualTo(0));
        }

        [Test]
        public void E5_GrowsToTwoHundredCellsOnMaternalSupply_AndDiesWhenItIsCut()
        {
            EnsureRuns();
            var w = s00.W;
            Assert.That(w.OrganismDead, Is.False);
            Assert.That(w.Live, Is.GreaterThanOrEqualTo(200));
            Assert.That(LiveRule(w), Is.GreaterThanOrEqualTo(200), "rule-evaluating cells (red cells excluded)");
            AssertBalancedEveryDay(s00);

            // Control: supply cut at the end of day 1 -> growth stops and the embryo dies, with causes recorded.
            AssertBalancedEveryDay(cut);
            Assert.That(liveRuleAtDay[1], Is.GreaterThan(liveRuleAtDay[0]), "the uncut embryo keeps growing on day 2");
            Assert.That(cutPeakAfter * 10, Is.LessThanOrEqualTo(cutLive * 11), "after the cut the count rises at most 10 % (" + cutLive + " -> peak " + cutPeakAfter + ")");
            Assert.That(cutLiveDayAfter, Is.LessThan(cutLive));
            Assert.That(cut.W.OrganismDead, Is.True);
            Assert.That(cut.W.DeathCause, Is.Not.Null.And.Not.Empty);
            Assert.That(LiveRule(cut.W), Is.EqualTo(0));
            Assert.That(cut.W.Ledger.DeathsBy(Cause.Oxygen) + cut.W.Ledger.DeathsBy(Cause.Energy) + cut.W.Ledger.DeathsBy(Cause.Nutrition), Is.GreaterThan(0), "cells die of unmet needs");
            Assert.That(cut.W.Ledger.ExtOf(Iface.Maternal, S.Glucose), Is.LessThan(s00.W.Ledger.ExtOf(Iface.Maternal, S.Glucose)));
        }

        [Test]
        public void S00IsDeterministic()
        {
            EnsureRuns();
            var b = EmbryoWorld.Make(1);
            b.RunDays(Budget.S00Days);
            Assert.That(b.Days.Count, Is.EqualTo(s00.Days.Count));
            for (int k = 0; k < b.Days.Count; k++) Assert.That(b.Days[k].Hash, Is.EqualTo(s00.Days[k].Hash), "day " + b.Days[k].Day);
            Assert.That(b.W.Hash(), Is.EqualTo(s00.W.Hash()));
        }
    }
}
