using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Life
{
    /// <summary>LC1-LC13: the continuous organism (fixture "life", scenario S08 gestation). One founding cell; deterministic; matter,
    /// energy and cell ledgers balance; budded specialists settle in their home organ within its niches; the cord opens only
    /// with vessel lining; the heart pumps cord blood; juveniles mature.</summary>
    public class LifeTests
    {
        static Simulation Make(ulong seed) => EvoSetup.Make(Registry.Default, "life", "8", seed, out _, out _);

        static List<ulong> Run(Simulation s, int ticks)
        {
            var h = new List<ulong>();
            for (int t = 1; t <= ticks; t++) { s.StepTick(); if (t % 360 == 0) { h.Add(s.W.Hash()); Assert.That(s.W.CheckLedgers().Balanced, "ledgers at tick " + t); } }
            return h;
        }

        [Test]
        public void StartsFromOneFoundingCell()
        {
            var w = Make(1).W;
            Assert.That(w.Live, Is.EqualTo(1));
            Assert.That(w.CountByType[Budget.TBlastomere], Is.EqualTo(1));
            Assert.That(w.LocalOfCompSafe(Budget.CHeart), Is.GreaterThanOrEqualTo(0), "adult compartments are part of the life world");
            Assert.That(w.LocalOfCompSafe(Budget.CEmbryoOuter), Is.GreaterThanOrEqualTo(0), "embryo compartments are part of the life world");
            int heart = w.TissuePool(Budget.CHeart);
            Assert.That(w.Amount(heart, S.Glucose), Is.EqualTo(0), "organ primordia start without fuel");
            Assert.That(w.Amount(heart, S.O2), Is.EqualTo(0), "organ primordia start without O2");
        }

        [Test]
        public void DeterministicAndBalanced()
        {
            var a = Run(Make(3), 3 * 1440);
            var b = Run(Make(3), 3 * 1440);
            Assert.That(a, Is.EqualTo(b));
        }

        [Test]
        public void BuddedSpecialistsSettleInTheirHomeOrgan()
        {
            var s = Make(1);
            Run(s, 2 * 1440);
            var w = s.W;
            int marrowBlood = w.BloodPool(Budget.CMarrow), gut = w.TissuePool(Budget.CGut), mesoderm = w.TissuePool(Budget.CEmbryoMesoderm), endoderm = w.TissuePool(Budget.CEmbryoEndoderm);
            int bloodStem = 0, gutLining = 0, strays = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (!w.IsAlive(i)) continue;
                int t = w.CType[i], p = w.CPool[i];
                if (t == Budget.TBloodStem) { bloodStem++; if (p != w.TissuePool(Budget.CMarrow)) strays++; }
                if (t == Budget.TGutLining) { gutLining++; if (p != gut) strays++; }
                if ((t == Budget.TRedCell || t == Budget.THeartMuscle || t == Budget.TAlveolar) && (p == mesoderm || p == endoderm)) strays++;
            }
            Assert.That(bloodStem + gutLining, Is.GreaterThan(0), "specialists were budded");
            Assert.That(strays, Is.EqualTo(0), "no budded specialist stays in a germ-layer compartment");
            Assert.That(marrowBlood, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void NoCordBeforeVesselLining()
        {
            var s = Make(2);
            for (int t = 0; t < 1440 * 3 && s.W.CountByType[Budget.TVesselLining] == 0; t++)
            {
                s.StepTick();
                if (s.W.CountByType[Budget.TVesselLining] == 0) Assert.That(s.W.UmbilicalRateNow, Is.EqualTo(0), "cord closed at tick " + s.W.Tick);
            }
            Assert.That(s.W.CountByType[Budget.TVesselLining], Is.GreaterThan(0), "vessel lining forms within 3 days");
        }

        [Test]
        public void SixDaysCirculationHeartAndNiches()
        {
            var s = Make(1);
            long pumped = 0;
            for (int t = 1; t <= 6 * 1440; t++) { s.StepTick(); if (t > 4 * 1440) pumped += s.W.CardiacOutput; }
            var w = s.W;
            Assert.That(w.CheckLedgers().Balanced);
            Assert.That(w.CountByType[Budget.THeartMuscle], Is.GreaterThan(0), "heart muscle alive at day 6");
            Assert.That(pumped, Is.GreaterThan(0), "the heart pumps on days 4-6");
            Assert.That(w.Amount(w.TissuePool(Budget.CHeart), S.O2), Is.GreaterThan(0), "heart tissue is supplied");
            // niches: no tissue holds more of a type than its placement weight there (LC8)
            var reg = Registry.Default;
            for (int tt = 0; tt < reg.TypeById.Length; tt++)
            {
                var d = reg.TypeById[tt]; if (d == null || d.B.Family == "Embryo") continue;
                var place = d.B.Place;
                for (int k = 0; k + 1 < place.Length; k += 2)
                {
                    if (place[k] == Budget.CAllBlood || w.LocalOfCompSafe(place[k]) < 0) continue;
                    int pool = w.TissuePool(place[k]), n = 0;
                    for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == tt && w.CPool[i] == pool) n++;
                    if (d.Rules.Count > 0 && !HasOwnDivide(d)) Assert.That(n, Is.LessThanOrEqualTo(place[k + 1]), d.Name + " in comp " + place[k]);
                }
            }
        }

        static bool HasOwnDivide(TypeDef d) { foreach (var r in d.Rules) if (Registry.Default.Rules.Get(r.RuleId).Fn == Fn.Divide) return true; return false; }

        [Test]
        public void FoetalOrgansFormAndLungsStayFluidFilled()
        {
            // L2/LC16: kidney, skeletal muscle, fat and beta cells bud from the germ layers into their organs by day 12; the lung
            // exchanges no gas with air while the cord is open; the blood-cell types stay within their fetal niche bound.
            var s = Make(1);
            Run(s, 12 * 1440);
            var w = s.W;
            Assert.That(w.CheckLedgers().Balanced);
            foreach (var tt in new[] { Budget.TKidneyTubule, Budget.TSkeletalMuscle, Budget.TFatCell, Budget.TBetaCell, Budget.TLiverCell })
                Assert.That(w.CountByType[tt], Is.GreaterThan(0), Registry.Default.TypeById[tt].Name + " present at day 12");
            Assert.That(w.Ledger.Ext[(int)Iface.Air * S.Count + S.O2], Is.EqualTo(0), "no O2 from air before birth");
            Assert.That(w.Ledger.Ext[(int)Iface.Air * S.Count + S.CO2], Is.EqualTo(0), "no CO2 to air before birth");
            Assert.That((long)w.CountByType[Budget.TRedCell] * 1000, Is.LessThanOrEqualTo((long)Registry.Default.TypeById[Budget.TRedCell].B.Count * Budget.FetalBloodNichePermille + 1000 * Budget.ProgenitorBurst), "red cells within the fetal bound (one burst of slack)");
        }

        [Test]
        public void LifeCheckpointContinuationEqualsUninterruptedRun()
        {
            // LC17: the Life world's own state (maturity, cord, block counters) is saved, so a continued run matches the uninterrupted one
            var full = Make(2); full.RunDays(3);
            var first = Make(2); first.RunDays(2);
            var loaded = Checkpoint.Load(Registry.Default, Checkpoint.Save(first.W));
            Assert.That(loaded.Hash(), Is.EqualTo(first.W.Hash()));
            var sc = new ScenarioBuilder(); Registry.Default.Scenario(8).Define(sc);
            var cont = new Simulation(loaded, sc);
            cont.RunDays(1);
            Assert.That(cont.Days[0].Hash, Is.EqualTo(full.Days[2].Hash));
            Assert.That(cont.Days[0].Check.Balanced, cont.Days[0].Check.ToString());
        }

        [Test]
        public void BirthCutsTheCordAndTheNewbornBreathes()
        {
            // L3/LC17 (S09): at birth the cord is cut and the placenta delivered; one day later the newborn breathes air, its heart
            // pumps, it is alive and its ledgers balance. Nothing is added at birth.
            var s = EvoSetup.Make(Registry.Default, "life", "9", 1, out _, out _);
            int birth = Budget.LifeBirthDay * Budget.TicksPerDay;
            Run(s, birth);
            var w = s.W;
            Assert.That(w.CordOpen, "cord open before birth");
            Assert.That(w.Ledger.Ext[(int)Iface.Air * S.Count + S.O2], Is.EqualTo(0), "no air before birth");
            Run(s, Budget.TicksPerDay);
            Assert.That(w.CordOpen, Is.False, "cord cut");
            Assert.That(w.CountByType[Budget.TTrophoblast], Is.EqualTo(0), "placenta delivered");
            Assert.That(w.Ledger.Ext[(int)Iface.Air * S.Count + S.O2], Is.GreaterThan(0), "the newborn takes O2 from air");
            Assert.That(w.CountByType[Budget.THeartMuscle], Is.GreaterThan(0), "heart alive");
            Assert.That(w.OrganismDead, Is.False, w.DeathCause);
            Assert.That(w.CheckLedgers().Balanced);
            // LC18 maturation: neurons, glia and beta cells (born small, no fatty-acid uptake of their own) have grown their bodies;
            // the fat organ formed and stores fat.
            int small = 0, n = 0;
            for (int i = 0; i < w.High; i++)
                if (w.IsAlive(i) && (w.CType[i] == Budget.TNeuron || w.CType[i] == Budget.TGlia || w.CType[i] == Budget.TBetaCell)) { n++; if (w.CMature[i] == 0) small++; }
            Assert.That(n, Is.GreaterThan(0));
            Assert.That(small, Is.EqualTo(0), "every neuron, glia and beta cell at its designed body");
            Assert.That(w.CountByType[Budget.TFatCell], Is.GreaterThan(0), "fat organ formed");
            // LC19: the newborn eats to appetite, set by how full its fat cells are
            int app = w.AppetitePermille();
            Assert.That(app, Is.InRange(Budget.LifeAppetiteFullPermille, Budget.LifeAppetiteEmptyPermille));
            Assert.That(app, Is.LessThan(Budget.LifeAppetiteEmptyPermille), "the newborn has stored fat");
            // LC18 death criterion: with the germ layers ended, losing every neuron is irreversible: the organism dies
            Assert.That(w.CountByType[Budget.TEctoderm] + w.CountByType[Budget.TMesoderm] + w.CountByType[Budget.TEndoderm], Is.EqualTo(0));
            w.RemoveCells(Budget.TNeuron, -1, -1, Cause.Removed);
            s.StepTick();
            Assert.That(w.OrganismDead, w.DeathCause);
            Assert.That(w.DeathCause, Is.EqualTo("all neurons dead"));
        }

        [Test]
        public void JuvenilesMature()
        {
            var s = Make(1);
            for (int t = 1; t <= 6 * 1440; t++) s.StepTick();
            var w = s.W;
            int mature = 0, heart = 0;
            for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == Budget.THeartMuscle) { heart++; if (w.CMature[i] == 1) mature++; }
            Assert.That(heart, Is.GreaterThan(0));
            Assert.That(mature, Is.EqualTo(heart), "budded heart muscle has grown to its designed body by day 6");
        }
    }
}
