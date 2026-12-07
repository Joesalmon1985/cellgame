using System;
using Cell.Sim;
using Cell.Sim.Scenarios;
using Cell.Tests.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Fuel
{
    /// <summary>One run of the fuel fixture with a per-tick record of the fuel measurements (fixture evidence: clamps in use).</summary>
    public sealed class FuelRun
    {
        public readonly World W;
        public readonly Simulation Sim;
        public readonly FuelFixture.Clamps Clamps;
        public readonly long[] Glucose, Glycogen, Fat;      // index = tick (0 = end of tick 0, the day-0 reference)
        public readonly int[] LiverInsulin, MaxInsulin;
        public readonly int Ticks;

        public FuelRun(int scenario, int days, int removeType = -1, int removeComp = -1, ulong seed = 1, Action<World> atTick600 = null, bool brainLike = false)
        {
            W = FuelFixture.Build(seed, out Clamps, brainLike: brainLike);
            var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(scenario).Define(sb);
            if (removeType >= 0) sb.Removal(60, removeType, removeComp);
            Sim = new Simulation(W, sb);
            Ticks = days * Budget.TicksPerDay;
            Glucose = new long[Ticks + 1]; Glycogen = new long[Ticks + 1]; Fat = new long[Ticks + 1];
            LiverInsulin = new int[Ticks + 1]; MaxInsulin = new int[Ticks + 1];
            int lt = W.TissuePool(Budget.CLiver);
            Record(0, lt);
            for (int t = 1; t <= Ticks; t++)
            {
                if (t == 600) atTick600?.Invoke(W);
                Sim.StepTick();
                Record(t, lt);
            }
        }

        void Record(int t, int lt)
        {
            Glucose[t] = FuelFixture.ArterialGlucoseConc(W); Glycogen[t] = FuelFixture.Glycogen(W); Fat[t] = FuelFixture.StoredFat(W);
            LiverInsulin[t] = W.Signal(lt, Sig.Insulin); MaxInsulin[t] = FuelFixture.InsulinMax(W);
        }

        /// <summary>First tick in [from, to] with Arterial glucose below 25 % of day 0 (the S02 critical band), or -1.</summary>
        public int FirstCritical(int from, int to)
        {
            for (int t = from; t <= Math.Min(to, Ticks); t++) if (Glucose[t] * 4 < Glucose[0]) return t;
            return -1;
        }

        public long Max(long[] a, int from, int to) { long m = long.MinValue; for (int t = from; t <= to; t++) m = Math.Max(m, a[t]); return m; }
        public int Max(int[] a, int from, int to) { int m = int.MinValue; for (int t = from; t <= to; t++) m = Math.Max(m, a[t]); return m; }
        public long Min(long[] a, int from, int to) { long m = long.MaxValue; for (int t = from; t <= to; t++) m = Math.Min(m, a[t]); return m; }

        /// <summary>A1-A4 for this run: every day end balanced, and an identical second run gives the same day-end hashes.</summary>
        public static void AssertConservedAndDeterministic(FuelRun a, FuelRun b)
        {
            Assert.That(a.Sim.Days.Count, Is.GreaterThan(0));
            Assert.That(b.Sim.Days.Count, Is.EqualTo(a.Sim.Days.Count));
            for (int d = 0; d < a.Sim.Days.Count; d++)
            {
                Assert.That(a.Sim.Days[d].Check.Balanced, Is.True, "day " + a.Sim.Days[d].Day + ": " + a.Sim.Days[d].Check);
                Assert.That(b.Sim.Days[d].Hash, Is.EqualTo(a.Sim.Days[d].Hash), "day " + a.Sim.Days[d].Day + " hash differs between two identical runs");
            }
        }
    }

    /// <summary>Loop B (fuel) on the partial fuel fixture. Every result here is fixture evidence: the heart, lungs, red cells,
    /// kidney and the other organs' fuel use are replaced by labelled clamps (see FuelFixture).</summary>
    public class FuelLoopTests
    {
        const int Day = Budget.TicksPerDay;

        // ---------------- S01: meals absorbed, stored under insulin, released between meals ----------------

        [Test]
        public void S01_MealsAreAbsorbedStoredUnderInsulinAndReleasedBetweenMeals()
        {
            var r = new FuelRun(1, 2);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(1, 2));
            var w = r.W;

            // absorbed: of the glucose, amino acid and fatty acid eaten, at most 5 % is left in the lumen at the end of day 2
            int lumen = w.ExteriorPool(Budget.CGut);
            foreach (int s in new[] { S.Glucose, S.AminoAcid, S.FattyAcid })
            {
                long eaten = w.Ledger.ExtOf(Iface.GutLumen, s);
                Assert.That(eaten, Is.GreaterThan(0), S.Names[s] + " eaten");
                Assert.That(w.Amount(lumen, s) * 20, Is.LessThanOrEqualTo(eaten), S.Names[s] + " left in lumen " + w.Amount(lumen, s) + " of " + eaten);
            }

            // insulin: liver tissue reaches the Fed level after the first meal, and falls below the basal level between meals
            int firstMeal = Budget.MealTicks[0];
            Assert.That(r.Max(r.LiverInsulin, firstMeal, firstMeal + 120), Is.GreaterThanOrEqualTo(Budget.FuelInsulinFed));
            int lowTicks = 0; for (int t = Day; t <= 2 * Day; t++) if (r.LiverInsulin[t] < Budget.FuelInsulinBasal) lowTicks++;
            Assert.That(lowTicks, Is.GreaterThan(0), "liver never saw the low-insulin (release) state on day 1");

            // storage: glycogen rises at least 10 % above its pre-meal value after the first meal; fat cells store fat after the first meal
            Assert.That(r.Max(r.Glycogen, firstMeal, Day) * 10, Is.GreaterThanOrEqualTo(r.Glycogen[firstMeal] * 11));
            Assert.That(r.Max(r.Fat, firstMeal, firstMeal + 240), Is.GreaterThan(r.Fat[firstMeal]), "fat cells store fat after the first meal");

            // urea: the liver makes urea from amino-acid use every day
            long urea = w.Ledger.RecipeNetComp[w.LocalOfComp[Budget.CLiver] * S.Count + S.Urea];
            Assert.That(urea, Is.GreaterThan(0), "urea made in the Liver compartment");

            // deaths: no fuel cell other than gut lining dies of an unmet need; the gut lining keeps at least half its design count
            foreach (int t in FuelFixture.FuelTypes)
            {
                if (t == Budget.TGutLining) continue;
                int n = 0; foreach (var c in new[] { Cause.Energy, Cause.Oxygen, Cause.Nutrition, Cause.Hydration, Cause.Waste, Cause.Integrity }) n += w.Ledger.Deaths[t * CauseInfo.Count + (int)c];
                Assert.That(n, Is.EqualTo(0), "need deaths of type " + t);
                Assert.That(w.CountByType[t], Is.EqualTo(w.Ledger.Count0[t]), "count of type " + t);
            }
            Assert.That(w.CountByType[Budget.TGutLining] * 2, Is.GreaterThanOrEqualTo(w.Ledger.Count0[Budget.TGutLining]));
        }

        /// <summary>Designed (BudgetModel) and measured O2 use per fuel compartment agree within 20 % (declared in LOOP_B_FUEL.md
        /// before measuring). Pancreas is reported, not asserted: see LOOP_B_FUEL.md.</summary>
        [Test]
        public void S01_DesignedAndMeasuredO2UseAgreePerFuelCompartment()
        {
            var r = new FuelRun(1, 2);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(1, 2));
            var m = new BudgetModel(Registry.Default);
            foreach (int c in new[] { Budget.CGut, Budget.CLiver, Budget.CMuscle, Budget.CFat })
            {
                long design = m.UseByComp[c][S.O2];
                long measured = -r.W.Ledger.RecipeNetComp[r.W.LocalOfComp[c] * S.Count + S.O2] / 2;
                Assert.That(measured * 10, Is.InRange(design * 8, design * 12), "comp " + c + " O2/day design " + design + " measured " + measured);
            }
        }

        // ---------------- S02 / ACCEPTANCE C2 ----------------

        [Test]
        public void S02_C2_FastingDrawsGlycogenThenFatAndRefeedingRestoresGlycogen()
        {
            int fast = S02Fasting.FastStartDay * Day, refeed = S02Fasting.RefeedDay * Day, end = refeed + 2 * Day;
            var r = new FuelRun(2, end / Day);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(2, end / Day));

            long g0 = r.Glycogen[0], f0 = r.Fat[0];
            int glycHalf = -1, fatTenth = -1;
            for (int t = 0; t <= refeed; t++)
            {
                if (glycHalf < 0 && r.Glycogen[t] * 2 <= g0) glycHalf = t;
                if (fatTenth < 0 && r.Fat[t] * 10 <= f0 * 9) fatTenth = t;
            }
            Assert.That(glycHalf, Is.GreaterThan(0), "glycogen never fell 50 % before refeeding");
            Assert.That(fatTenth < 0 || glycHalf < fatTenth, Is.True, $"glycogen -50 % at {glycHalf}, fat -10 % at {fatTenth}");
            Assert.That(r.Fat[refeed], Is.LessThan(r.Fat[fast]), "stored fat falls over the fast");
            Assert.That(r.FirstCritical(1, end), Is.EqualTo(-1), "Arterial glucose in its critical band (min " + r.Min(r.Glucose, 1, end) + " of day 0 " + r.Glucose[0] + ")");
            Assert.That(r.Max(r.Glycogen, refeed, end) * 10, Is.GreaterThanOrEqualTo(g0 * 8), "glycogen back to 80 % of day 0 within 2 days of refeeding");
        }

        /// <summary>C2 with the brain-like clamp (B13-B15): the brain's designed glucose use is met by glucose and, when the liver
        /// makes the ketone stand-in (lactate from fatty acid, KetoStandIn), by Venous lactate; the brain never takes fatty acid.
        /// The other non-fuel organs still switch to fatty acid below 50 % Venous glucose (stated in the clamp).</summary>
        [Test]
        public void S02_C2_HoldsWithBrainLikeDemandFedByLiverKetoneStandIn()
        {
            int fast = S02Fasting.FastStartDay * Day, refeed = S02Fasting.RefeedDay * Day, end = refeed + 2 * Day;
            var r = new FuelRun(2, end / Day, brainLike: true);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(2, end / Day, brainLike: true));
            var w = r.W; var brain = r.Clamps.Brain;
            Assert.That(brain, Is.Not.Null);

            long g0 = r.Glycogen[0], f0 = r.Fat[0];
            int glycHalf = -1, fatTenth = -1;
            for (int t = 0; t <= refeed; t++)
            {
                if (glycHalf < 0 && r.Glycogen[t] * 2 <= g0) glycHalf = t;
                if (fatTenth < 0 && r.Fat[t] * 10 <= f0 * 9) fatTenth = t;
            }
            Assert.That(glycHalf, Is.GreaterThan(0), "glycogen never fell 50 % before refeeding");
            Assert.That(fatTenth < 0 || glycHalf < fatTenth, Is.True, $"glycogen -50 % at {glycHalf}, fat -10 % at {fatTenth}");
            Assert.That(r.Fat[refeed], Is.LessThan(r.Fat[fast]), "stored fat falls over the fast");
            Assert.That(r.FirstCritical(1, end), Is.EqualTo(-1), "Arterial glucose in its critical band (min " + r.Min(r.Glucose, 1, end) + " of day 0 " + r.Glucose[0] + ")");
            Assert.That(r.Max(r.Glycogen, refeed, end) * 10, Is.GreaterThanOrEqualTo(g0 * 8), "glycogen back to 80 % of day 0 within 2 days of refeeding");

            // the liver made the ketone stand-in and the brain-like demand used it: at least a third of the brain's designed
            // glucose over the 3 fasting days came as lactate (2 lactate per glucose)
            long lactateMade = w.Ledger.RecipeNetComp[w.LocalOfComp[Budget.CLiver] * S.Count + S.Lactate];
            Assert.That(lactateMade, Is.GreaterThan(0), "liver net lactate made");
            Assert.That(brain.DrawnLactate / 2 * 3, Is.GreaterThanOrEqualTo(brain.BrainGlucosePerDay * 3), $"brain lactate {brain.DrawnLactate}, design glucose/day {brain.BrainGlucosePerDay}");
            Assert.That(FuelFixture.NeedDeaths(w), Is.EqualTo(0), "deaths from an unmet need");
        }

        // ---------------- removals (at tick 60, against the unmodified control of the same seed) ----------------

        [Test]
        public void Removal_BetaCell_InsulinStaysZeroAndGlycogenDoesNotRise()
        {
            var ctl = new FuelRun(1, 2);
            var r = new FuelRun(1, 2, Budget.TBetaCell);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(1, 2, Budget.TBetaCell));
            int end = 2 * Day;
            Assert.That(r.Max(r.MaxInsulin, 120, end), Is.EqualTo(0), "Insulin after removal");
            Assert.That(r.Max(r.Glycogen, 61, end), Is.LessThanOrEqualTo(r.Glycogen[60]), "glycogen rose without beta cells");
            Assert.That(ctl.Max(ctl.MaxInsulin, 120, end), Is.GreaterThanOrEqualTo(Budget.FuelInsulinFed));
            Assert.That(ctl.Max(ctl.Glycogen, 61, end), Is.GreaterThan(ctl.Glycogen[60]));
        }

        [Test]
        public void Removal_LiverCell_InS02GlucoseCriticalWithinOneDayOfFasting()
        {
            int fast = S02Fasting.FastStartDay * Day;
            var ctl = new FuelRun(2, 4);
            var r = new FuelRun(2, 4, Budget.TLiverCell);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(2, 4, Budget.TLiverCell));
            int crit = r.FirstCritical(fast, fast + Day);
            Assert.That(crit, Is.GreaterThan(0), "glucose not critical within 1 day of fasting without liver (min " + r.Min(r.Glucose, fast, fast + Day) + ")");
            Assert.That(ctl.FirstCritical(1, 4 * Day), Is.EqualTo(-1), "control reached the critical band");
        }

        [Test]
        public void Removal_FatCell_InS02GlucoseCriticalEarlierThanControl()
        {
            var ctl = new FuelRun(2, 4);
            var r = new FuelRun(2, 4, Budget.TFatCell);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(2, 4, Budget.TFatCell));
            int crit = r.FirstCritical(1, 4 * Day), ctlCrit = ctl.FirstCritical(1, 4 * Day);
            Assert.That(crit, Is.GreaterThan(0), "glucose never critical without fat cells");
            Assert.That(ctlCrit < 0 || crit < ctlCrit, Is.True, $"removal {crit}, control {ctlCrit}");
        }

        /// <summary>Gut lining removal: what the fixture can show is that meals stay in the lumen and stores run down. The
        /// ACCEPTANCE signature (glucose critical within 2 days, body water below band within 3) is not reproducible in this
        /// fixture (other organs switch to fatty acid; Arterial water is clamped); see LOOP_B_FUEL.md.</summary>
        [Test]
        public void Removal_GutLining_MealsStayInLumenAndGlycogenRunsDown()
        {
            var ctl = new FuelRun(1, 3);
            var r = new FuelRun(1, 3, Budget.TGutLining);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(1, 3, Budget.TGutLining));
            int lumen = r.W.ExteriorPool(Budget.CGut), end = 3 * Day;
            long eaten = r.W.Ledger.ExtOf(Iface.GutLumen, S.Glucose);
            Assert.That(r.W.Amount(lumen, S.Glucose) * 10, Is.GreaterThanOrEqualTo(eaten * 9), "glucose left in lumen");
            Assert.That(r.Glycogen[end] * 4, Is.LessThan(r.Glycogen[60]), "glycogen at day 3 below a quarter of tick 60");
            Assert.That(ctl.Glycogen[end], Is.GreaterThan(ctl.Glycogen[60]));
        }

        // ---------------- skeletal muscle: work on Demand and on NeuralDrive; removal from Lung stops breathing work ----------------

        [Test]
        public void SkeletalMuscle_WorksMoreOnDemandAndOnNeuralDrive_AndLungRemovalStopsBreathingWork()
        {
            int ml = -1;
            long[] Work(int demand, int drive, ulong seed)
            {
                var w = FuelFixture.Build(seed, out _);
                var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(1).Define(sb);
                var sim = new Simulation(w, sb);
                sim.RunUntil(600);
                ml = w.LocalOfComp[Budget.CMuscle];
                if (demand > 0) w.TestBoundaries.Add(new SignalClamp(w.TissuePool(Budget.CMuscle), Sig.Demand, demand));
                if (drive > 0) w.TestBoundaries.Add(new SignalClamp(w.TissuePool(Budget.CLung), Sig.NeuralDrive, drive));
                long mw = 0, bw = 0;
                for (int t = 0; t < 60; t++) { sim.StepTick(); mw += w.WorkPrev[ml]; bw += w.BreathWorkPrev; }
                return new[] { mw, bw, (long)w.Hash() };
            }
            var rest = Work(0, 0, 1);
            var hard = Work(5, 100, 1);  // R27: drive input above Budget.DriveToMuscle (60) after decay; 50 reached the muscle as 37, below the driven threshold
            Assert.That(Work(5, 100, 1)[2], Is.EqualTo(hard[2]), "two identical runs differ");
            Assert.That(hard[0], Is.GreaterThanOrEqualTo(2 * rest[0]), $"muscle work rest {rest[0]}, on Demand {hard[0]}");
            Assert.That(hard[1], Is.GreaterThanOrEqualTo(rest[1] * 3 / 2), $"breathing work rest {rest[1]}, on NeuralDrive {hard[1]}");

            var r = new FuelRun(1, 1, Budget.TSkeletalMuscle, Budget.CLung);
            FuelRun.AssertConservedAndDeterministic(r, new FuelRun(1, 1, Budget.TSkeletalMuscle, Budget.CLung));
            Assert.That(r.W.BreathWorkPrev, Is.EqualTo(0), "breathing work after removing the Lung skeletal muscle");
            Assert.That(r.W.CountByType[Budget.TSkeletalMuscle], Is.GreaterThan(0), "Muscle-compartment muscle is not removed");
        }
    }
}
