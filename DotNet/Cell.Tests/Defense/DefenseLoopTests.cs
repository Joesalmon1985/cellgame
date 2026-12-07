using System;
using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Physiology;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Defense
{
    /// <summary>Loop D (bleeding and clotting, infection) proved in its partial fixture (DefenseFixture). Every run is fixture evidence.</summary>
    public class DefenseLoopTests
    {
        const int Day = Budget.TicksPerDay, RemoveAt = 60;
        const int Injury = S05Bleeding.InjuryTick, Infect = S06Infection.InfectTick;
        static readonly Dictionary<string, DefenseRun> cache = new Dictionary<string, DefenseRun>();

        static DefenseRun Run(string key, Func<DefenseRun> make)
        {
            lock (cache) { if (!cache.TryGetValue(key, out var r)) { r = make(); cache[key] = r; } return r; }
        }

        static ScenarioBuilder Bleed() => DefenseFixture.Scenario(new S05Bleeding());
        static ScenarioBuilder Infection() => DefenseFixture.Scenario(new S06Infection());

        static DefenseRun BleedControl => Run("bleed", () => new DefenseRun(1, Bleed(), 11));
        static DefenseRun BleedNoPlatelets => Run("bleedNoPlatelets", () => { var b = Bleed(); DefenseFixture.RemoveFrom(b, RemoveAt, Budget.TPlatelet); return new DefenseRun(1, b, 2); });
        static DefenseRun InfectionControl => Run("infection", () => new DefenseRun(1, Infection(), 4));
        static DefenseRun InfectionNoPhagocytes => Run("infectionNoPhagocytes", () => { var b = Infection(); DefenseFixture.RemoveFrom(b, RemoveAt, Budget.TPhagocyte); return new DefenseRun(1, b, 4); });
        static DefenseRun InfectionNoLymphocytes => Run("infectionNoLymphocytes", () => { var b = Infection(); DefenseFixture.RemoveOnce(b, RemoveAt, Budget.TLymphocyte); return new DefenseRun(1, b, 4); });
        static DefenseRun Healthy => Run("healthy", () => new DefenseRun(1, DefenseFixture.Scenario(new S01Healthy()), 2));

        static void AssertBalanced(DefenseRun r)
        {
            Assert.That(r.Sim.Days.Count, Is.GreaterThan(0));
            foreach (var d in r.Sim.Days) Assert.That(d.Check.Balanced, "day " + d.Day + ": " + d.Check);
        }

        // ------------------------------------------------------------------ always: conservation and determinism

        [Test]
        public void BleedingRunConservesAndIsDeterministic()
        {
            var a = new DefenseRun(7, Bleed(), 1); var b = new DefenseRun(7, Bleed(), 1);
            AssertBalanced(a); AssertBalanced(b);
            Assert.That(b.Sim.Days[0].Hash, Is.EqualTo(a.Sim.Days[0].Hash));
            Assert.That(WaterMeasureSurfaceGlucose(a), Is.GreaterThan(0), "blood left through BodySurface");
        }

        [Test]
        public void InfectionRunConservesAndIsDeterministic()
        {
            var a = new DefenseRun(8, Infection(), 1); var b = new DefenseRun(8, Infection(), 1);
            AssertBalanced(a); AssertBalanced(b);
            Assert.That(b.Sim.Days[0].Hash, Is.EqualTo(a.Sim.Days[0].Hash));
            var c = new DefenseRun(9, Infection(), 1);
            Assert.That(c.Sim.Days[0].Hash, Is.Not.EqualTo(a.Sim.Days[0].Hash), "another seed gives another state");
        }

        static long WaterMeasureSurfaceGlucose(DefenseRun r) => -r.W.Ledger.ExtOf(Iface.BodySurface, S.Glucose);

        [Test]
        public void EveryRunOfThisFileBalancesItsLedgers()
        {
            foreach (var r in new[] { BleedControl, BleedNoPlatelets, InfectionControl, InfectionNoPhagocytes, InfectionNoLymphocytes, Healthy })
                AssertBalanced(r);
        }

        // ------------------------------------------------------------------ healthy body: no bleeding, no infection, immune cells kept

        [Test]
        public void HealthyBodyHasNoBleedNoPathogenAndKeepsItsImmuneCells()
        {
            var r = Healthy;
            TestContext.WriteLine($"healthy 2 days: platelets {r.Platelet0}->{r.W.CountByType[Budget.TPlatelet]}, phagocytes {r.Phagocyte0}->{r.W.CountByType[Budget.TPhagocyte]}, lymphocytes {r.Lymphocyte0}->{r.W.CountByType[Budget.TLymphocyte]}; " +
                $"lymphocyte deaths by need {NeedDeaths(r.W, Budget.TLymphocyte)}, phagocyte deaths by need {NeedDeaths(r.W, Budget.TPhagocyte)}; max load {DefenseRun.Max(r.Load, 0)}; body water {r.BodyWater[r.BodyWater.Count - 1] * 1000 / r.Water0} permille");
            Assert.That(DefenseRun.Max(r.Load, 0), Is.EqualTo(0), "no pathogen enters through intact skin");
            Assert.That(DefenseRun.Sum(r.SurfaceGlucose, 0, r.SurfaceGlucose.Count), Is.EqualTo(0), "no blood leaves through BodySurface");
            Assert.That(r.W.OrganismDead, Is.False);
            int lymph = r.W.CountByType[Budget.TLymphocyte];
            Assert.That(lymph * 100, Is.InRange(r.Lymphocyte0 * 85, r.Lymphocyte0 * 115), "lymphocytes within 15 %");
            Assert.That(NeedDeaths(r.W, Budget.TLymphocyte) + NeedDeaths(r.W, Budget.TPhagocyte), Is.LessThanOrEqualTo(4), "immune cells do not die of unmet needs");
        }

        static int NeedDeaths(World w, int t) { int n = 0; for (int c = (int)Cause.Energy; c <= (int)Cause.Integrity; c++) n += w.Ledger.Deaths[t * CauseInfo.Count + c]; return n; }

        // ------------------------------------------------------------------ C5: S05 bleeding

        [Test]
        public void S05_BleedStopsWithin1Day_RedCellsBackWithin10PercentInside10Days()
        {
            var r = BleedControl;
            int stop = DefenseRun.ZeroFromThenOn(r.SurfaceGlucose, Injury);
            int redAt10 = (int)r.Red[Injury + 10 * Day - 1];
            long redMin = DefenseRun.Min(r.Red, Injury);
            long plMin = DefenseRun.Min(r.Platelets, Injury);
            TestContext.WriteLine($"S05: bleed (BodySurface glucose) stops at tick {stop} ({stop - Injury} ticks after the injury); blood glucose lost after the injury tick {DefenseRun.Sum(r.SurfaceGlucose, Injury + 1, r.SurfaceGlucose.Count)}; " +
                $"breach Damage at injury+1 {r.BreachDamage[Injury]}; red cells day0 {r.Red0}, min {redMin}, at injury+10 days {redAt10} ({redAt10 * 1000 / r.Red0} permille); platelets day0 {r.Platelet0} min {plMin}; " +
                $"surface water day 9 {DefenseRun.Sum(r.SurfaceWater, 9 * Day, 10 * Day)}; organism dead {r.W.OrganismDead}");
            Assert.That(stop, Is.GreaterThan(0).And.LessThanOrEqualTo(Injury + Day), "BodySurface blood outflow stops within 1 day");
            Assert.That(redMin, Is.LessThan(r.Red0 * 9 / 10), "the injury lost red cells");
            Assert.That(Math.Abs(redAt10 - r.Red0) * 10, Is.LessThanOrEqualTo(r.Red0), "red cell count back within 10 % of day 0 inside 10 days");
            Assert.That(r.W.OrganismDead, Is.False);
        }

        [Test]
        public void RemovePlatelets_TheBleedDoesNotStopWithin1Day()
        {
            var r = BleedNoPlatelets; var c = BleedControl;
            long lostR = DefenseRun.Sum(r.SurfaceGlucose, Injury + 1, Injury + Day), lostC = DefenseRun.Sum(c.SurfaceGlucose, Injury + 1, Injury + Day);
            TestContext.WriteLine($"no platelets: last bleeding tick {DefenseRun.LastPositive(r.SurfaceGlucose, Injury)}; glucose lost in the day after the injury {lostR} vs control {lostC}; breach Damage at injury+1 day {r.BreachDamage[Injury + Day - 1]}");
            Assert.That(DefenseRun.LastPositive(r.SurfaceGlucose, Injury), Is.GreaterThanOrEqualTo(Injury + Day), "blood still leaves through BodySurface a day after the injury");
            Assert.That(DefenseRun.ZeroFromThenOn(c.SurfaceGlucose, Injury), Is.LessThanOrEqualTo(Injury + Day), "the control stops");
        }

        // ------------------------------------------------------------------ C6: S06 infection

        static int Cleared(DefenseRun r) => DefenseRun.ZeroFromThenOn(r.Load, Infect);

        [Test]
        public void S06_InfectionIsClearedAndTheOrganismSurvives()
        {
            var r = InfectionControl;
            int cleared = Cleared(r);
            TestContext.WriteLine($"S06: peak load {DefenseRun.Max(r.Load, 0)}, cleared (total load 0 for good) at tick {cleared} ({cleared - Infect} ticks after infection); peak lymph load {DefenseRun.Max(r.LymphLoad, 0)}; " +
                $"peak phagocytes in skin {DefenseRun.Max(r.PhagocytesInSkin, 0)}; lymphocytes {r.Lymphocyte0} -> peak {DefenseRun.Max(r.Lymphocytes, 0)}; skin deaths by pathogen {r.W.Ledger.Deaths[Budget.TSkin * CauseInfo.Count + (int)Cause.Pathogen]}; organism dead {r.W.OrganismDead} {r.W.DeathCause}");
            Assert.That(cleared, Is.GreaterThan(0), "load cleared to 0");
            Assert.That(r.Load[r.Load.Count - 1], Is.EqualTo(0));
            Assert.That(r.W.OrganismDead, Is.False, "the organism survives");
        }

        [Test]
        public void S06_LymphocytesMultiplyOnPathogen()
        {
            var r = InfectionControl; var h = Healthy;
            long peak = DefenseRun.Max(r.Lymphocytes, 0), healthyPeak = DefenseRun.Max(h.Lymphocytes, 0);
            TestContext.WriteLine($"lymphocytes: infection peak {peak} vs healthy peak {healthyPeak} (day 0 {r.Lymphocyte0}); births {r.W.Ledger.Births[Budget.TLymphocyte]} vs {h.W.Ledger.Births[Budget.TLymphocyte]}");
            Assert.That(peak, Is.GreaterThan(healthyPeak), "lymphocytes multiply when pathogen reaches the Lymph");
        }

        [Test]
        public void RemovePhagocytes_TheInfectionIsNotClearedAndKills()
        {
            var r = InfectionNoPhagocytes;
            long at3 = r.Load.Count >= 3 * Day ? r.Load[3 * Day - 1] : -1, before = r.Load.Count >= 3 * Day ? r.Load[3 * Day - 1 - 120] : -1;
            TestContext.WriteLine($"no phagocytes: organism dead {r.W.OrganismDead} at tick {r.W.DeathTick} ({r.W.DeathCause}); load at end {r.Load[r.Load.Count - 1]}, at day 3 {at3} (2 h before {before}); cleared {Cleared(r)}");
            bool dies = r.W.OrganismDead, rising = at3 > 0 && at3 > before;
            Assert.That(dies || rising, "the organism dies or the load is still rising at day 3");
            Assert.That(Cleared(r), Is.EqualTo(-1), "the load is not cleared");
            Assert.That(InfectionControl.W.OrganismDead, Is.False, "the control survives");
        }

        [Test]
        public void RemoveLymphocytes_ClearanceTakesLongerThanTheControl()
        {
            var r = InfectionNoLymphocytes; var c = InfectionControl;
            int cr = Cleared(r), cc = Cleared(c);
            TestContext.WriteLine($"no lymphocytes: cleared at tick {cr} vs control {cc}; peak lymph load {DefenseRun.Max(r.LymphLoad, 0)} vs {DefenseRun.Max(c.LymphLoad, 0)}; organism dead {r.W.OrganismDead}");
            Assert.That(cc, Is.GreaterThan(0));
            Assert.That(cr == -1 || cr > cc, "clearance takes longer without lymphocytes");
        }

        [TestCase(2UL)]
        [TestCase(3UL)]
        public void S05AndS06HoldOnOtherSeeds(ulong seed)
        {
            var b = Run("bleed" + seed, () => new DefenseRun(seed, Bleed(), 11));
            var i = Run("infection" + seed, () => new DefenseRun(seed, Infection(), 4));
            int stop = DefenseRun.ZeroFromThenOn(b.SurfaceGlucose, Injury), redAt10 = (int)b.Red[Injury + 10 * Day - 1], cleared = Cleared(i);
            TestContext.WriteLine($"seed {seed}: bleed stops at tick {stop}; red cells {b.Red0} -> min {DefenseRun.Min(b.Red, Injury)} -> {redAt10} at injury+10 days ({redAt10 * 1000 / b.Red0} permille); infection cleared at tick {cleared}; dead {b.W.OrganismDead}/{i.W.OrganismDead}");
            AssertBalanced(b); AssertBalanced(i);
            Assert.That(stop, Is.GreaterThan(0).And.LessThanOrEqualTo(Injury + Day));
            Assert.That(Math.Abs(redAt10 - b.Red0) * 10, Is.LessThanOrEqualTo(b.Red0));
            Assert.That(cleared, Is.GreaterThan(0));
            Assert.That(b.W.OrganismDead || i.W.OrganismDead, Is.False);
        }

        // ------------------------------------------------------------------ mechanism details

        [Test]
        public void PathogenEntersOnlyThroughAnOpenSkinBarrier()
        {
            Assert.That(DefensePathogen.EntryThisTick(1000), Is.EqualTo(0));
            Assert.That(DefensePathogen.EntryThisTick(Budget.PathogenBarrierClosed), Is.EqualTo(0));
            Assert.That(DefensePathogen.EntryThisTick(0), Is.EqualTo(Budget.PathogenEnvPerTick));
            var b = new ScenarioBuilder(); b.Removal(RemoveAt, Budget.TSkin);
            var r = Run("noSkin", () => new DefenseRun(1, b, 1));
            TestContext.WriteLine($"no skin: barrier {WaterSkin.BarrierPermille(r.W)}; total load at end of day 1 {r.Load[r.Load.Count - 1]}, peak {DefenseRun.Max(r.Load, 0)}; healthy {DefenseRun.Max(Healthy.Load, 0)}");
            Assert.That(DefenseRun.Max(r.Load, 0), Is.GreaterThan(0), "pathogen enters when the skin is gone");
            AssertBalanced(r);
        }

        [Test]
        public void ClotHoldTopUpKeepsTheBreachLevelAgainstDecay()
        {
            int decay = Budget.SignalDecay1024[Sig.Damage];
            foreach (int v in new[] { 1, 2000, 2001, 4999, 5000, 123456 })
            {
                long x = DefenseClot.HoldTopUp(v, decay), after = (v + x) - ((v + x) * decay + 1023) / 1024;
                Assert.That(after, Is.GreaterThanOrEqualTo(v), "v " + v);
                if (x > 0) { long y = x - 1, a2 = (v + y) - ((v + y) * decay + 1023) / 1024; Assert.That(a2, Is.LessThan(v), "smallest, v " + v); }
            }
        }
    }
}
