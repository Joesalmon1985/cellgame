using System.Collections.Generic;
using System.Linq;
using Cell.Sim;
using Cell.Sim.Game;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Game
{
    /// <summary>K1 (GAMEPLAY.md): pinch-point indicators, laboratory branches and the gameplay schedule. One healthy campaign
    /// (challenges off) is grown to gestation day 3 once; each test branches copies of its checkpoint.</summary>
    public class PinchTests
    {
        const int Day = Budget.TicksPerDay;
        static byte[] ck;
        static int ckTick;

        [OneTimeSetUp]
        public void Grow()
        {
            var g = GameSession.New(new GameConfig { Seed = 2, Challenges = false });
            g.RunUntil(3 * Day, false);
            Assert.That(g.W.OrganismDead, Is.False);
            ck = Checkpoint.Save(g.W); ckTick = g.W.Tick;
        }

        static World Load() => Checkpoint.Load(Registry.Default, ck);

        [Test]
        public void IndicatorReadsAreDeterministicAndChangeNothing()
        {
            var w = Load();
            ulong h0 = w.Hash();
            var a = PinchIndicators.ReadAll(w);
            var b = PinchIndicators.ReadAll(w);
            Assert.That(b, Is.EqualTo(a), "two reads of the same state agree");
            Assert.That(w.Hash(), Is.EqualTo(h0), "reading changes no world state");
            Assert.That(PinchIndicators.ReadAll(Load()), Is.EqualTo(a), "a second copy of the checkpoint reads the same");
            Assert.That(a[(int)Indicator.Live], Is.EqualTo(w.Live));
            Assert.That(a[(int)Indicator.BodyWater], Is.GreaterThan(0));
            Assert.That(PinchIndicators.Parse("ArtO2"), Is.EqualTo(Indicator.ArtO2));
            Assert.That(PinchIndicators.Names.Length, Is.EqualTo(PinchIndicators.Count));

            // a run that reads every indicator every tick ends where an unread run ends (no RNG draw, no write)
            var s1 = new Simulation(Load(), ChallengeDirector.Build(new List<Challenge>(), "t"));
            var s2 = new Simulation(Load(), ChallengeDirector.Build(new List<Challenge>(), "t"));
            for (int k = 0; k < 120; k++) { s1.StepTick(); PinchIndicators.ReadAll(s1.W); s2.StepTick(); }
            Assert.That(s1.W.Hash(), Is.EqualTo(s2.W.Hash()));
        }

        [Test]
        public void LabBranchLeavesTheSourceCheckpointAlone()
        {
            var copy = (byte[])ck.Clone();
            var p = PinchPoints.Find("maternal_o2");
            var g = p.Branch(ck, 300);
            g.RunUntil(g.W.Tick + 200, false);
            Assert.That(g.W.Tick, Is.EqualTo(ckTick + 200));
            Assert.That(ck, Is.EqualTo(copy), "the checkpoint bytes are unchanged");
            Assert.That(Load().Hash(), Is.EqualTo(Checkpoint.Load(Registry.Default, copy).Hash()));
        }

        [Test]
        public void BranchWithNoStressContinuesTheHealthyCampaignExactly()
        {
            var g = GameSession.New(new GameConfig { Seed = 2, Challenges = false });
            g.RunUntil(ckTick + 300, false);
            var b = GameSession.Branch(new GameConfig { Challenges = false }, Load(), new List<Challenge>());
            b.RunUntil(ckTick + 300, false);
            Assert.That(b.W.Hash(), Is.EqualTo(g.W.Hash()));
        }

        [Test]
        public void MaternalStressAtFullLevelEqualsNoStress()
        {
            // the segmented gestation (maternal challenges) holds the same blood as S08 outside the challenge and at 1000 permille
            var none = new Simulation(Load(), ChallengeDirector.Build(new List<Challenge>(), "a"));
            var same = new Simulation(Load(), ChallengeDirector.Build(new List<Challenge> { new Challenge { Kind = ChallengeKind.MaternalHypoxia, Level = 1000, Start = ckTick + 60, End = ckTick + 400 } }, "b"));
            var low = new Simulation(Load(), ChallengeDirector.Build(new List<Challenge> { new Challenge { Kind = ChallengeKind.MaternalHypoxia, Level = 300, Start = ckTick + 60, End = ckTick + 400 } }, "c"));
            for (int k = 0; k < 500; k++) { none.StepTick(); same.StepTick(); low.StepTick(); }
            Assert.That(same.W.Hash(), Is.EqualTo(none.W.Hash()));
            Assert.That(low.W.Hash(), Is.Not.EqualTo(none.W.Hash()), "a real cut changes the run");
            int mat = none.W.FindExteriorPool(Iface.Maternal);
            Assert.That(low.Scenario.Events.Count(e => e.Kind == EvKind.MaternalLevel), Is.EqualTo(3), "before, during and after the cut");
            Assert.That(mat, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void ClassicIsTheDefaultAndUnchanged()
        {
            var cfg = new GameConfig { Seed = 5 };
            Assert.That(cfg.Schedule, Is.EqualTo(ChallengeSchedule.Classic));
            var a = ChallengeDirector.Plan(cfg); var b = ChallengeDirector.ClassicPlan(cfg);
            Assert.That(a.Select(c => (c.Kind, c.Start, c.End, c.Severity)), Is.EqualTo(b.Select(c => (c.Kind, c.Start, c.End, c.Severity))));
            Assert.That(a.All(c => c.Level == 0 && (int)c.Kind <= (int)ChallengeKind.Exertion));
            // a classic game's scenario starts with exactly LifePlan's gestation and birth
            var sb = ChallengeDirector.Build(a, "x"); var g = new ScenarioBuilder(); LifePlan.GestationAndBirth(g);
            Assert.That(sb.Events[0].Kind, Is.EqualTo(g.Events[0].Kind)); Assert.That(sb.Events[0].Amounts, Is.EqualTo(g.Events[0].Amounts));
            Assert.That(sb.Events[1].Kind, Is.EqualTo(EvKind.Birth));
        }

        [Test]
        public void GameplayScheduleShape()
        {
            for (ulong s = 1; s <= 6; s++)
            {
                var cfg = new GameConfig { Seed = s, Schedule = ChallengeSchedule.Gameplay };
                var plan = ChallengeDirector.Plan(cfg);
                var again = ChallengeDirector.Plan(cfg);
                Assert.That(plan.Select(c => (c.Kind, c.Start, c.End, c.Level)), Is.EqualTo(again.Select(c => (c.Kind, c.Start, c.End, c.Level))), "a pure function of the seed");
                int young = LifePlan.BirthTick + 25 * GameTime.TicksPerYear;
                int early = plan.Count(c => c.Start < young);
                Assert.That(early, Is.InRange(8, 13), "about ten problems from conception to young adulthood");
                Assert.That(plan.Count(c => c.Start < LifePlan.BirthTick), Is.GreaterThanOrEqualTo(2), "problems in the womb");
                Assert.That(plan.Count(c => c.Start >= young), Is.GreaterThan(10), "challenges continue to old age");
                Assert.That(plan.All(c => c.End > c.Start && c.Start - c.Warn >= Budget.TicksPerDay), "announced a day ahead");
                Assert.That(ChallengeDirector.Plan(new GameConfig { Seed = s, Schedule = ChallengeSchedule.Gameplay, Mode = GameMode.Observer }), Is.Empty);
            }
        }

        [Test]
        public void SaveKeepsTheSchedule()
        {
            var g = GameSession.New(new GameConfig { Seed = 3, Schedule = ChallengeSchedule.Gameplay });
            var l = GameSession.Load(g.Save());
            Assert.That(l.Cfg.Schedule, Is.EqualTo(ChallengeSchedule.Gameplay));
            Assert.That(l.Plan.Select(c => (c.Kind, c.Start, c.Level)), Is.EqualTo(g.Plan.Select(c => (c.Kind, c.Start, c.Level))));
        }
    }
}
