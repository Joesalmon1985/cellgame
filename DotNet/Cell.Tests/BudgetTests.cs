using System;
using System.Linq;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests
{
    /// <summary>The designed adult budget balances on paper across the three ledgers.</summary>
    public class BudgetTests
    {
        static Registry Reg => Registry.Default;

        [Test]
        public void AdultCountsMatchThePlan()
        {
            var types = BudgetModel.AdultTypes(Reg).ToArray();
            Assert.That(types.Length, Is.EqualTo(19));
            Assert.That(types.Sum(t => t.Count), Is.EqualTo(3000));
            int Fam(string f) => types.Where(t => t.Family == f).Sum(t => t.Count);
            Assert.That(Fam("Blood"), Is.EqualTo(2700));
            Assert.That(Fam("Nerve"), Is.EqualTo(19));
            Assert.That(Fam("Structure"), Is.EqualTo(228));
            Assert.That(Fam("Processing"), Is.EqualTo(13));
            Assert.That(Fam("Maintenance"), Is.EqualTo(40));
            foreach (var t in types)
                for (int k = 0; k + 1 < t.Place.Length; k += 2)
                    if (t.Place[k] != Budget.CAllBlood) Assert.That(Reg.Comp(t.Place[k]).Graph, Is.EqualTo(Graph.Adult), t.Name);
        }

        [Test]
        public void MatterBalancesPerSubstancePerDay()
        {
            var m = new BudgetModel(Reg);
            for (int s = 0; s < S.ATP; s++)
            {
                long flow = Math.Max(Math.Abs(m.Interface[s]), Math.Abs(m.BodyUse[s]));
                long tol = Math.Max(10, flow / 200); // 0.5 % rounding tolerance
                Assert.That(Math.Abs(m.Residual(s)), Is.LessThanOrEqualTo(tol), S.Names[s] + ": interface " + m.Interface[s] + " vs use " + m.BodyUse[s]);
            }
            Assert.That(Budget.DailyUrineWater, Is.GreaterThan(0));
            // whole-body daily intake equals what cells use: glucose, amino acids, fatty acids
            Assert.That(m.BodyUse[S.Glucose], Is.GreaterThan(0)); Assert.That(m.BodyUse[S.AminoAcid], Is.GreaterThan(0)); Assert.That(m.BodyUse[S.FattyAcid], Is.GreaterThan(0));
            // per compartment: each resident organ's use is delivered by blood; sum over compartments equals the body total
            for (int s = 0; s < S.ATP; s++) Assert.That(m.UseByComp.Values.Sum(u => u[s]), Is.EqualTo(m.BodyUse[s]));
        }

        [Test]
        public void EnergyMadeEqualsSpentPerTypeAndOrganSharesAreHumanLike()
        {
            var m = new BudgetModel(Reg);
            foreach (var t in BudgetModel.AdultTypes(Reg))
            {
                int mix = t.MixGlucose + t.MixFat + t.MixLactate + t.MixAmino + t.MixAnaerobic;
                bool light = Reg.TypeById[t.Id] == null ? t.Upkeep == 0 : t.Upkeep == 0;
                Assert.That(mix == 1000 || (mix == 0 && t.Upkeep + t.ActionAtp == 0), t.Name + " fuel mix sums to " + mix);
                long spent = m.AtpByType[t.Id], made = m.AtpMadeByType[t.Id];
                Assert.That(Math.Abs(spent - made), Is.LessThanOrEqualTo(Math.Max(100, spent / 1000)), t.Name + ": ATP made " + made + " vs spent " + spent);
            }
            long Share(int comp) => m.AtpByComp[comp] * 1000 / m.TotalAtp;
            Assert.That(Share(Budget.CBrain), Is.InRange(150, 250), "brain");
            Assert.That(Share(Budget.CLiver), Is.InRange(150, 250), "liver");
            Assert.That(Share(Budget.CMuscle) + m.AtpByComp[Budget.CLung] * 0 , Is.InRange(130, 250), "skeletal muscle compartment");
            Assert.That(Share(Budget.CHeart), Is.InRange(50, 120), "heart");
            Assert.That(Share(Budget.CKidney), Is.InRange(50, 120), "kidney");
        }

        [Test]
        public void CellNumbersBirthsCoveredByCapacity()
        {
            var m = new BudgetModel(Reg);
            TypeBudget T(int id) => Reg.TypeBudgets[id];
            long BirthsMilli(int id) => m.BirthsPerDay[id];
            // marrow line: blood cell births per day covered by progenitor bursts
            long bloodBirths = BirthsMilli(Budget.TRedCell) + BirthsMilli(Budget.TPlatelet) + BirthsMilli(Budget.TPhagocyte) + BirthsMilli(Budget.TLymphocyte) * 0;
            var prog = T(Budget.TProgenitor);
            long marrowCap = (long)prog.Count * prog.DivisionsPerDayCap * prog.Burst * 1000;
            Assert.That(marrowCap, Is.GreaterThanOrEqualTo(bloodBirths), "progenitor bursts cover red cells, platelets and phagocytes");
            Assert.That(BirthsMilli(Budget.TRedCell), Is.EqualTo(175000), "2,100 red cells at 12 days = 175 a day");
            // progenitors are replaced by stem cell divisions
            var stem = T(Budget.TBloodStem);
            Assert.That((long)stem.Count * stem.DivisionsPerDayCap * 1000, Is.GreaterThanOrEqualTo(BirthsMilli(Budget.TProgenitor)));
            // self-renewing tissues and lymphocytes
            foreach (int id in new[] { Budget.TGutLining, Budget.TSkin, Budget.TLymphocyte })
                Assert.That((long)T(id).Count * T(id).DivisionsPerDayCap * 1000, Is.GreaterThanOrEqualTo(BirthsMilli(id)), T(id).Name);
            // nerve and heart muscle never die of age; liver, fat, vessel, connective, stem outlive the run
            foreach (int id in new[] { Budget.TNeuron, Budget.THeartMuscle, Budget.TLiverCell, Budget.TFatCell, Budget.TVesselLining, Budget.TFibroblast, Budget.TBloodStem })
                Assert.That(T(id).LifespanTicks, Is.EqualTo(0), T(id).Name);
        }

        [Test]
        public void EveryBudgetedTypeHasABody()
        {
            foreach (var t in BudgetModel.AdultTypes(Reg)) { Assert.That(t.BodyAA, Is.GreaterThan(0), t.Name); Assert.That(t.BodyFA, Is.GreaterThan(0), t.Name); }
        }
    }
}
