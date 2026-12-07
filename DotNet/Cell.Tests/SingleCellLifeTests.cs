using Cell.Sim;
using Cell.Tests.Fixtures;
using NUnit.Framework;

namespace Cell.Tests
{
    /// <summary>Single-cell life in a dish (test fixture, fed only through the labelled TestDish interface).</summary>
    public class SingleCellLifeTests
    {
        static int FirstAlive(World w) { for (int i = 0; i < w.High; i++) if (w.IsAlive(i)) return i; return -1; }

        static void Run(World w, int ticks) { for (int k = 0; k < ticks; k++) w.Step(); }

        [Test]
        public void CellAbsorbsGlucoseFromItsPool()
        {
            var w = DishWorld.Build(1, DishBudget.CrowdedDish, glucose0: 5000, feedGlucose: 0);
            int pool = w.TissuePool(DishBudget.CrowdedDish);
            Run(w, 200);
            Assert.That(w.Amount(pool, S.Glucose), Is.LessThan(5000), "the cell took glucose from its pool");
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void CellMetabolisesGlucoseWithOxygenIntoAtpCo2AndWater()
        {
            var w = DishWorld.Build(1, DishBudget.CrowdedDish);
            Run(w, 200);
            Assert.That(w.Ledger.AtpMade, Is.GreaterThan(0));
            Assert.That(w.Ledger.RecipeNet[S.Glucose], Is.LessThan(0));
            Assert.That(w.Ledger.RecipeNet[S.O2], Is.EqualTo(6 * w.Ledger.RecipeNet[S.Glucose]), "6 O2 per glucose");
            Assert.That(w.Ledger.RecipeNet[S.CO2], Is.EqualTo(-6 * w.Ledger.RecipeNet[S.Glucose]), "6 CO2 per glucose");
            Assert.That(w.Ledger.RecipeNet[S.Water], Is.GreaterThan(0));
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void CellMaintainsItselfForADayWhenCrowded()
        {
            var w = DishWorld.Build(1, DishBudget.CrowdedDish);
            int i = FirstAlive(w);
            Run(w, Budget.TicksPerDay);
            Assert.That(w.IsAlive(i));
            Assert.That(w.Live, Is.EqualTo(1), "crowded: no growth, no division");
            Assert.That(w.BodyPermille(i), Is.InRange(950, 1100), "body worn by turnover is rebuilt");
            Assert.That(w.Ledger.Births[Budget.TGeneric], Is.EqualTo(0));
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void CellGrowsAndDividesWhenThereIsRoom()
        {
            var w = DishWorld.Build(1, DishBudget.Dish);
            int i = FirstAlive(w);
            int maxBody = 0;
            for (int k = 0; k < Budget.TicksPerDay && w.Ledger.Births[Budget.TGeneric] == 0; k++) { w.Step(); if (w.IsAlive(i)) maxBody = System.Math.Max(maxBody, w.BodyPermille(i)); }
            Assert.That(maxBody, Is.GreaterThanOrEqualTo(2000), "grew a second body's worth before dividing");
            Assert.That(w.Ledger.Births[Budget.TGeneric], Is.EqualTo(1));
            Assert.That(w.Live, Is.EqualTo(2));
            Run(w, 2 * Budget.TicksPerDay);
            Assert.That(w.Live, Is.GreaterThanOrEqualTo(3), "the lineage keeps dividing while the dish is roomy");
            Assert.That(w.Live * 1000 / DishBudget.DishB.Capacity, Is.LessThanOrEqualTo(1000), "growth stops at the crowding limit");
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void StarvedCellDiesWithCauseRecordedAndBodyReturnsToPool()
        {
            var w = DishWorld.Build(1, DishBudget.CrowdedDish, glucose0: 0, feedGlucose: 0);
            int pool = w.TissuePool(DishBudget.CrowdedDish);
            long aa0 = w.Amount(pool, S.AminoAcid);
            int i = FirstAlive(w);
            Run(w, 600);
            Assert.That(w.IsAlive(i), Is.False);
            Assert.That(w.Ledger.Deaths[Budget.TGeneric * CauseInfo.Count + (int)Cause.Energy], Is.EqualTo(1), "death by energy need recorded");
            Assert.That(w.CLastCause[i], Is.EqualTo((byte)Cause.Energy));
            Assert.That(w.Amount(pool, S.AminoAcid), Is.GreaterThan(aa0 + 900), "the body's amino acids returned to the pool");
            Assert.That(w.CheckLedgers().Balanced, w.CheckLedgers().ToString());
        }

        [Test]
        public void TwoCellsSharingAPoolCompeteAndStarveSooner()
        {
            int Survival(int n)
            {
                var w = DishWorld.Build(n, DishBudget.CrowdedDish, glucose0: 300, feedGlucose: 0);
                for (int t = 1; t <= 5000; t++) { w.Step(); if (w.Live < n) { Assert.That(w.CheckLedgers().Balanced); return t; } }
                return 5000;
            }
            int alone = Survival(1), pair = Survival(2);
            Assert.That(alone, Is.LessThan(5000), "a lone cell starves on a finite supply");
            Assert.That(pair, Is.LessThan(alone * 3 / 4), $"sharing the pool, the first of two cells dies sooner (alone {alone}, pair {pair})");
        }
    }
}
