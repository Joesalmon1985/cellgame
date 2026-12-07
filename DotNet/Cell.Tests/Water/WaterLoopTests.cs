using System;
using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Physiology;
using Cell.Tests.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Water
{
    /// <summary>One run of the water fixture with per-tick records. FIXTURE evidence (clamps stand in for loops A and B).</summary>
    public sealed class WaterRun
    {
        public readonly Simulation Sim;
        public World W => Sim.W;
        public readonly long Water0, Urea0, PoolWater0;
        public readonly List<long> Urea = new List<long>(), Water = new List<long>(), PoolWater = new List<long>(), SurfaceWater = new List<long>(),
            UrineWater = new List<long>(), UrineUreaCum = new List<long>(), RedBirthsCum = new List<long>(), LineBirthsCum = new List<long>(), PlateletCount = new List<long>(), SkinDamage = new List<long>(), MarrowEpo = new List<long>(), KidneyEpo = new List<long>();

        public WaterRun(ulong seed, Action<ScenarioBuilder> scenario = null, Action<World> setup = null, int days = 3)
        {
            var w = WaterFixture.Build(seed);
            setup?.Invoke(w);
            var sc = new ScenarioBuilder();
            scenario?.Invoke(sc);
            Water0 = WaterMeasure.BodyWater(w); Urea0 = WaterMeasure.VenousUrea(w); PoolWater0 = PoolWaterOf(w);
            Sim = new Simulation(w, sc);
            int skinT = w.TissuePool(Budget.CSkin), marT = w.TissuePool(Budget.CMarrow), kidB = w.BloodPool(Budget.CKidney);
            long surf = 0, urine = 0;
            Sim.OnTick = s =>
            {
                var x = s.W;
                Urea.Add(WaterMeasure.VenousUrea(x)); Water.Add(WaterMeasure.BodyWater(x)); PoolWater.Add(PoolWaterOf(x));
                long so = WaterMeasure.SurfaceOut(x, S.Water), uo = WaterMeasure.UrineOut(x, S.Water);
                SurfaceWater.Add(so - surf); UrineWater.Add(uo - urine); surf = so; urine = uo;
                UrineUreaCum.Add(WaterMeasure.UrineOut(x, S.Urea)); RedBirthsCum.Add(WaterMeasure.Births(x, Budget.TRedCell));
                LineBirthsCum.Add(WaterMeasure.Births(x, Budget.TRedCell) + WaterMeasure.Births(x, Budget.TPlatelet) + WaterMeasure.Births(x, Budget.TPhagocyte));
                PlateletCount.Add(x.CountByType[Budget.TPlatelet]);
                SkinDamage.Add(x.Signal(skinT, Sig.Damage)); MarrowEpo.Add(x.Signal(marT, Sig.Epo)); KidneyEpo.Add(x.Signal(kidB, Sig.Epo));
            };
            Sim.RunDays(days);
        }

        /// <summary>Water in all pools (blood, tissue, lumen): what the kidney regulates.</summary>
        public static long PoolWaterOf(World w) { long n = 0; for (int p = 0; p < w.NP; p++) n += w.Amount(p, S.Water); return n; }

        /// <summary>Sum of a per-tick series over ticks [from, to).</summary>
        public static long Sum(List<long> v, int from, int to) { long n = 0; for (int k = from; k < to && k < v.Count; k++) n += v[k]; return n; }

        /// <summary>Share (permille) of ticks in [from, end) whose value lies in [lo, hi].</summary>
        public static int PermilleIn(List<long> v, int from, long lo, long hi)
        {
            int n = 0, ok = 0;
            for (int k = from; k < v.Count; k++) { n++; if (v[k] >= lo && v[k] <= hi) ok++; }
            return n == 0 ? 0 : ok * 1000 / n;
        }
    }

    /// <summary>Loop C (water, waste and blood-cell line) proved in its partial fixture. Every run is fixture evidence.</summary>
    public class WaterLoopTests
    {
        const int Day = Budget.TicksPerDay, RemoveAt = 60;
        static readonly Dictionary<string, WaterRun> cache = new Dictionary<string, WaterRun>();

        static WaterRun Run(string key, Func<WaterRun> make)
        {
            lock (cache) { if (!cache.TryGetValue(key, out var r)) { r = make(); cache[key] = r; } return r; }
        }

        static WaterRun Control => Run("control", () => new WaterRun(1));
        static WaterRun Removed(int type) => Run("remove" + type, () => new WaterRun(1, sc => sc.Removal(RemoveAt, type)));

        static void AssertBalanced(WaterRun r)
        {
            Assert.That(r.Sim.Days.Count, Is.GreaterThan(0));
            foreach (var d in r.Sim.Days) Assert.That(d.Check.Balanced, "day " + d.Day + ": " + d.Check);
        }

        // ------------------------------------------------------------------ always: conservation and determinism

        [Test]
        public void WaterFixtureConservesAndIsDeterministic()
        {
            var a = new WaterRun(5, days: 2);
            var b = new WaterRun(5, days: 2);
            AssertBalanced(a); AssertBalanced(b);
            Assert.That(b.Sim.Days.Count, Is.EqualTo(a.Sim.Days.Count));
            for (int k = 0; k < a.Sim.Days.Count; k++) Assert.That(b.Sim.Days[k].Hash, Is.EqualTo(a.Sim.Days[k].Hash), "day " + a.Sim.Days[k].Day);
            var c = new WaterRun(6, days: 1);
            Assert.That(c.Sim.Days[0].Hash, Is.Not.EqualTo(a.Sim.Days[0].Hash), "another seed gives another state");
            // matter left only through named interfaces (and the labelled clamps of this fixture)
            Assert.That(WaterMeasure.UrineOut(a.W, S.Urea), Is.GreaterThan(0));
            Assert.That(WaterMeasure.SurfaceOut(a.W, S.Water), Is.GreaterThan(0));
        }

        [Test]
        public void EveryRunOfThisFileBalancesItsLedgers()
        {
            foreach (var r in new[] { Control, Removed(Budget.TKidneyTubule), Removed(Budget.TSkin), Removed(Budget.TBloodStem), Removed(Budget.TProgenitor) })
                AssertBalanced(r);
        }

        // ------------------------------------------------------------------ the loop works (control)

        [Test]
        public void KidneyHoldsUreaAndWaterInTheirBands()
        {
            var r = Control;
            Assert.That(r.W.OrganismDead, Is.False);
            Assert.That(r.W.CountByType[Budget.TKidneyTubule], Is.EqualTo(3), "no tubule dies");
            // acceptance bands (ratios to day 0), on every tick after day 1 of this 3-day run
            int urea = WaterRun.PermilleIn(r.Urea, Day, 0, 5 * r.Urea0);
            int water = WaterRun.PermilleIn(r.Water, Day, r.Water0 * 9 / 10, r.Water0 * 11 / 10);
            TestContext.WriteLine($"urea in band {urea} permille of ticks (max {Max(r.Urea, Day) * 100 / r.Urea0} % of day 0); body water in band {water} permille");
            Assert.That(urea, Is.GreaterThanOrEqualTo(950), "blood urea at most 500 % of day 0");
            Assert.That(water, Is.GreaterThanOrEqualTo(950), "body water 90-110 % of day 0");
            // urine carries the urea the body makes (designed 468,000 a day) and the mineral eaten
            var m = new BudgetModel(Registry.Default);
            long ureaMade = -m.BodyUse[S.Urea];
            long urineUreaDay3 = r.UrineUreaCum[3 * Day - 1] - r.UrineUreaCum[2 * Day - 1];
            TestContext.WriteLine($"urine urea on day 3 {urineUreaDay3} (designed {ureaMade}); urine water/day {WaterRun.Sum(r.UrineWater, 2 * Day, 3 * Day)} (designed {Budget.DailyUrineWater}); mineral out {WaterMeasure.UrineOut(r.W, S.Mineral)}");
            Assert.That(urineUreaDay3, Is.InRange(ureaMade * 8 / 10, ureaMade * 12 / 10), "urine urea per day near the designed production");
            Assert.That(WaterMeasure.UrineOut(r.W, S.Mineral), Is.InRange(Budget.DailyMineral * 3 * 9 / 10, Budget.DailyMineral * 3 * 11 / 10), "mineral eaten leaves in urine");
        }

        static long Max(List<long> v, int from) { long m = long.MinValue; for (int k = from; k < v.Count; k++) m = Math.Max(m, v[k]); return m; }

        [Test]
        public void KidneyConservesWaterWhenIntakeStopsAndShedsItAgainAfter()
        {
            var dry = Run("dry", () => new WaterRun(1, setup: w => { var c = WaterFixture.Boundary<WaterIntakeClamp>(w); c.StopFrom = Day; c.StopUntil = 2 * Day; }));
            var r = Control;
            long ctl = WaterRun.Sum(r.UrineWater, Day, 2 * Day), d = WaterRun.Sum(dry.UrineWater, Day, 2 * Day);
            long after = WaterRun.Sum(dry.UrineWater, 2 * Day + 360, 3 * Day);
            TestContext.WriteLine($"urine water on the dry day {d} vs control {ctl}; after drinking again {after}; body water at end of dry day {dry.Water[2 * Day - 1] * 100 / dry.Water0} %");
            Assert.That(d * 4, Is.LessThan(ctl), "urine water falls to under a quarter on the dry day");
            Assert.That(after, Is.GreaterThan(0), "urine resumes after drinking again");
            Assert.That(dry.W.OrganismDead, Is.False);
            Assert.That(dry.W.CountByType[Budget.TKidneyTubule], Is.EqualTo(3));
            AssertBalanced(dry);
        }

        [Test]
        public void SkinLosesTheDesignedSurfaceWater()
        {
            var r = Control;
            long day3 = WaterRun.Sum(r.SurfaceWater, 2 * Day, 3 * Day);
            TestContext.WriteLine($"surface water loss on day 3 {day3} (designed {Budget.DailySurfaceWater} at plasma hydration)");
            Assert.That(day3, Is.InRange(Budget.DailySurfaceWater * 8 / 10, Budget.DailySurfaceWater * 11 / 10));
            Assert.That(WaterSkin.BarrierPermille(r.W), Is.GreaterThanOrEqualTo(800));
        }

        [Test]
        public void BloodLinesAreReplacedAsTheyAgeAtTheBudgetedRate()
        {
            var r = Control;
            var w = r.W; var L = w.Ledger;
            int days = w.Tick / Day;
            foreach (var (t, perDay) in new[] { (Budget.TRedCell, 175), (Budget.TPlatelet, 317), (Budget.TPhagocyte, 150) })
            {
                int births = WaterMeasure.Births(w, t);
                TestContext.WriteLine($"{w.Reg.TypeById[t].Name}: {L.Count0[t]} -> {w.CountByType[t]}, births {births} in {days} days ({births / days}/day, budget {perDay}), deaths by age {L.Deaths[t * CauseInfo.Count + (int)Cause.Age]}");
                Assert.That(births / days, Is.InRange(perDay * 75 / 100, perDay * 125 / 100), w.Reg.TypeById[t].Name + " births per day");
            }
            Assert.That(w.CountByType[Budget.TRedCell], Is.InRange(L.Count0[Budget.TRedCell] * 85 / 100, L.Count0[Budget.TRedCell] * 115 / 100), "red cells within 15 % of day 0");
            foreach (int t in new[] { Budget.TPlatelet, Budget.TPhagocyte })
                Assert.That(w.CountByType[t], Is.InRange(L.Count0[t] * 70 / 100, L.Count0[t] * 130 / 100), w.Reg.TypeById[t].Name + " within 30 % of day 0 (1-day lifespan: the count follows the last day's bursts)");
            // stem cells self-renew (asymmetric division keeps every stem cell) and keep the progenitor pool
            Assert.That(w.CountByType[Budget.TBloodStem], Is.EqualTo(L.Count0[Budget.TBloodStem]));
            Assert.That(WaterMeasure.Births(w, Budget.TProgenitor), Is.GreaterThan(0));
            Assert.That(w.CountByType[Budget.TProgenitor], Is.InRange(10, 20));
            // skin renews itself: births by division, count kept
            Assert.That(L.Births[Budget.TSkin], Is.GreaterThan(0));
            Assert.That(w.CountByType[Budget.TSkin], Is.InRange(L.Count0[Budget.TSkin] * 80 / 100, L.Count0[Budget.TSkin] * 120 / 100));
            // no unmet-need deaths in loop C's cells
            foreach (int t in new[] { Budget.TSkin, Budget.TFibroblast, Budget.TKidneyTubule, Budget.TBloodStem, Budget.TProgenitor })
                for (int c = (int)Cause.Energy; c <= (int)Cause.Integrity; c++)
                    Assert.That(L.Deaths[t * CauseInfo.Count + c], Is.EqualTo(0), w.Reg.TypeById[t].Name + " died of " + CauseInfo.Names[c]);
        }

        [Test]
        public void LowKidneyOxygenRaisesEpoAndRedCellProduction()
        {
            var low = Run("lowKidneyO2", () => new WaterRun(1, setup: w =>
                // A11 (R14): red cells unload O2 to tissue directly, so a blood-pool clamp no longer sets kidney O2; the clamp holds
                // the kidney tissue pool (what the tubules sense) at 2.5/vol, below the Epo threshold Budget.KidneyEpoO2Conc (3/vol)
                w.TestBoundaries.Add(new PoolClamp(w.TissuePool(Budget.CKidney), S.O2, 5 * w.PoolVol[w.TissuePool(Budget.CKidney)] / 2)), days: 1));
            var r = Control;
            long epoLow = Max(low.MarrowEpo, 120), epoCtl = Max(r.MarrowEpo, 120);
            int redLow = WaterMeasure.Births(low.W, Budget.TRedCell);
            long redCtl = r.RedBirthsCum[Day - 1];
            TestContext.WriteLine($"marrow Epo max (after tick 120): low kidney O2 {epoLow}, control {epoCtl}; red cell births in day 1: {redLow} vs control {redCtl}");
            Assert.That(epoCtl, Is.LessThan(Budget.EpoBurstLevel), "control stays below the Epo response level");
            Assert.That(epoLow, Is.GreaterThanOrEqualTo(Budget.EpoBurstLevel), "low kidney O2 raises Epo to the response level");
            Assert.That(redLow * 10, Is.GreaterThanOrEqualTo(redCtl * 13), "Epo raises red cell production by at least 30 %");
            AssertBalanced(low);
        }

        [Test]
        public void FibroblastsCloseAWound()
        {
            var r = Run("injury", () => new WaterRun(1, sc => sc.Injury(RemoveAt, Budget.CSkin, 0, 0, 5000), days: 1));
            long peak = Max(r.SkinDamage, 0);
            int below = FirstBelow(r.SkinDamage, RemoveAt, peak / 10);
            TestContext.WriteLine($"skin Damage peak {peak}; below 10 % of peak at tick {below}");
            Assert.That(peak, Is.GreaterThan(0));
            Assert.That(below, Is.GreaterThan(0).And.LessThan(RemoveAt + 2 * Day), "the wound's Damage falls below 10 % of its peak within 2 days");
        }

        static int FirstBelow(List<long> v, int from, long level) { for (int k = from; k < v.Count; k++) if (v[k] < level) return k + 1; return -1; }

        // ------------------------------------------------------------------ removal tests (ACCEPTANCE "Removal tests"), remove at tick 60

        [Test]
        public void RemoveKidneyTubules_BloodUreaRisesAboveItsBandWithin3Days()
        {
            var r = Removed(Budget.TKidneyTubule); var c = Control;
            int crossed = FirstAbove(r.Urea, RemoveAt, 5 * r.Urea0);
            TestContext.WriteLine($"no kidney: urea above 500 % of day 0 at tick {crossed}; control max {Max(c.Urea, 0) * 100 / c.Urea0} %; urine water after removal {WaterRun.Sum(r.UrineWater, RemoveAt + 1, 3 * Day)}");
            Assert.That(crossed, Is.GreaterThan(0).And.LessThanOrEqualTo(RemoveAt + 3 * Day));
            Assert.That(FirstAbove(c.Urea, 0, 5 * c.Urea0), Is.EqualTo(-1), "the control stays in band");
            Assert.That(r.W.CountByType[Budget.TKidneyTubule], Is.EqualTo(0));
        }

        static int FirstAbove(List<long> v, int from, long level) { for (int k = from; k < v.Count; k++) if (v[k] > level) return k + 1; return -1; }

        [Test]
        public void RemoveSkin_SurfaceWaterLossRisesAtLeastHalfAndTheBarrierFalls()
        {
            var r = Removed(Budget.TSkin); var c = Control;
            long lossR = WaterRun.Sum(r.SurfaceWater, RemoveAt + 1, RemoveAt + 1 + Day), lossC = WaterRun.Sum(c.SurfaceWater, RemoveAt + 1, RemoveAt + 1 + Day);
            TestContext.WriteLine($"surface water loss in the day after removal {lossR} vs control {lossC}; barrier {WaterSkin.BarrierPermille(r.W)} vs {WaterSkin.BarrierPermille(c.W)} permille");
            Assert.That(lossR * 2, Is.GreaterThanOrEqualTo(lossC * 3), "BodySurface water loss rises at least 50 %");
            // pathogen entry hook for agent D: entry scales with (1000 - barrier); the barrier is gone without skin
            Assert.That(WaterSkin.BarrierPermille(r.W), Is.EqualTo(0));
            Assert.That(WaterSkin.BarrierPermille(c.W), Is.GreaterThanOrEqualTo(800));
        }

        [Test]
        public void RemoveFibroblasts_TheWoundStaysOpenFor2Days()
        {
            var r = Run("injuryNoFibro", () => new WaterRun(1, sc => { sc.Removal(RemoveAt - 10, Budget.TFibroblast); sc.Injury(RemoveAt, Budget.CSkin, 0, 0, 5000); }, days: 2));
            long peak = Max(r.SkinDamage, 0);
            TestContext.WriteLine($"no fibroblasts: skin Damage peak {peak}, at end {r.SkinDamage[r.SkinDamage.Count - 1]}");
            Assert.That(peak, Is.GreaterThan(0));
            Assert.That(FirstBelow(r.SkinDamage, RemoveAt + 1, peak / 10), Is.EqualTo(-1), "Damage does not fall below 10 % of its peak within 2 days");
            AssertBalanced(r);
        }

        [Test]
        public void RemoveBloodStemCells_ProgenitorsRunOutAndRedCellsFallWithoutReplacement()
        {
            var r = Removed(Budget.TBloodStem); var c = Control;
            var L = r.W.Ledger;
            TestContext.WriteLine($"no stem cells: progenitors at day 3 {r.W.CountByType[Budget.TProgenitor]} (control {c.W.CountByType[Budget.TProgenitor]}), red {r.W.CountByType[Budget.TRedCell]} vs {c.W.CountByType[Budget.TRedCell]}");
            Assert.That(r.Sim.Days[2].CountByType[Budget.TProgenitor], Is.EqualTo(0), "progenitors run out within 3 days");
            Assert.That(L.Births[Budget.TProgenitor] + L.BurstBirths[Budget.TProgenitor], Is.EqualTo(0));
            int redLast = r.Sim.Days[2].CountByType[Budget.TRedCell] - r.Sim.Days[1].CountByType[Budget.TRedCell];
            Assert.That(redLast, Is.LessThan(0), "red cells fall on day 3");
            Assert.That(r.W.CountByType[Budget.TRedCell], Is.LessThan(c.W.CountByType[Budget.TRedCell] * 95 / 100), "red cells below the control");
            Assert.That(c.W.CountByType[Budget.TProgenitor], Is.GreaterThan(0));
        }

        [Test]
        public void RemoveProgenitors_BloodLinesFallAtTheirDeathRatesWithNoBirths()
        {
            // The stated failure holds until the stem cells have rebuilt the progenitor pool and those progenitors have gathered
            // a burst (the stem cells' own function, see the stem removal test for the lasting failure).
            var r = Removed(Budget.TProgenitor); var c = Control;
            int resume = -1;
            for (int k = RemoveAt; k < r.LineBirthsCum.Count; k++) if (r.LineBirthsCum[k] > r.LineBirthsCum[RemoveAt - 1]) { resume = k + 1; break; }
            int end = resume > 0 ? resume - 1 : r.LineBirthsCum.Count;
            long pltR = r.PlateletCount[end - 1], pltC = c.PlateletCount[end - 1];
            TestContext.WriteLine($"no progenitors: no red cell, platelet or phagocyte birth from tick {RemoveAt} to tick {end} ({(end - RemoveAt) / 60} hours); platelets then {pltR} vs control {pltC}; progenitors rebuilt by stem cells: {r.W.Ledger.BurstBirths[Budget.TProgenitor]}");
            Assert.That(end - RemoveAt, Is.GreaterThanOrEqualTo(360), "no blood-line births for at least 6 hours after the removal");
            // over that window every line falls by its deaths alone, and the 1-day platelets fall clearly below the control
            Assert.That(pltR * 100, Is.LessThanOrEqualTo(pltC * 85), "platelets at least 15 % below the control by the end of the gap");
            Assert.That(r.W.Ledger.BurstBirths[Budget.TProgenitor], Is.GreaterThan(0), "stem cells rebuild the progenitor pool");
        }

        // ------------------------------------------------------------------ designed vs measured flows (budget --compare equivalent)

        [Test]
        public void DesignedAndMeasuredFlowsMatchPerCompartment()
        {
            var r = Control; var w = r.W;
            var m = new BudgetModel(Registry.Default);
            int days = w.Tick / Day;
            foreach (int comp in new[] { Budget.CKidney, Budget.CSkin, Budget.CMarrow })
            {
                int lc = w.LocalOfComp[comp];
                long desO2 = m.UseByComp[comp][S.O2], measO2 = -w.Ledger.RecipeNetComp[lc * S.Count + S.O2] / days;
                long desAtp = m.AtpByComp[comp], measCo2 = w.Ledger.RecipeNetComp[lc * S.Count + S.CO2] / days, desCo2 = -m.UseByComp[comp][S.CO2];
                TestContext.WriteLine($"{w.Comps[lc].Name}: O2 use designed {desO2} measured {measO2}; CO2 made designed {desCo2} measured {measCo2}; designed ATP {desAtp}/day");
                Assert.That(measO2, Is.InRange(desO2 * 70 / 100, desO2 * 130 / 100), w.Comps[lc].Name + " O2 use within 30 % of design");
            }
            long urineW = WaterRun.Sum(r.UrineWater, Day, 3 * Day) / 2, skinW = WaterRun.Sum(r.SurfaceWater, Day, 3 * Day) / 2;
            TestContext.WriteLine($"interfaces per day (days 2-3): urine water {urineW} (designed {Budget.DailyUrineWater}), surface water {skinW} (designed {Budget.DailySurfaceWater})");
        }
    }
}
