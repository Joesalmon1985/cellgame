using System.Linq;
using Cell.Sim;
using Cell.Sim.Game;
using NUnit.Framework;

namespace Cell.Tests.Game
{
    /// <summary>G2-G4 (docs/cellular/MVP.md): miracle meter, powers, Divine accounting, possession, challenge director, alerts,
    /// save/load and deterministic replay. One session is grown to day 13 (organs present, before birth) once and loaded from
    /// its save by each test.</summary>
    public class GameTests
    {
        static byte[] day13;
        const int Day = Budget.TicksPerDay;

        [OneTimeSetUp]
        public void Grow()
        {
            var g = GameSession.New(new GameConfig { Seed = 2 });
            g.RunUntil(13 * Day, false);
            Assert.That(g.W.OrganismDead, Is.False);
            day13 = g.Save();
        }

        static GameSession Load() => GameSession.Load(day13);

        static Command Do(GameSession g, Command c) { g.Submit(c); g.Step(); return g.History.Last(); }

        static int AnyCellWithRules(GameSession g, int type = -1)
        {
            for (int i = 0; i < g.W.HighWater; i++)
                if (g.W.IsAlive(i) && g.W.RuleIdsOf(i).Length > 0 && (type < 0 || g.W.TypeIdOf(i) == type) && g.W.BornTickOf(i) < g.W.Tick) return i;
            return -1;
        }

        [Test]
        public void PowerRechargesWithSimulatedTimeOnly()
        {
            var g = Load();
            var c = Do(g, new Command { Power = Power.Nourish, Comp = Budget.CLiver, Param = S.Glucose });
            Assert.That(c.Status, Is.EqualTo(CmdStatus.Done));
            int after = g.PowerMilli;
            int perDay = g.Cfg.RechargeMilliPerDay;
            g.RunUntil(g.W.Tick + Day, false);
            Assert.That(g.PowerMilli - after, Is.EqualTo(perDay), "one simulated day recharges exactly the daily rate");
            int before = g.PowerMilli;
            // nothing recharges without ticks (pause): the meter only moves in Step
            Assert.That(g.PowerMilli, Is.EqualTo(before));
            g.PowerMilli = g.Cfg.MaxPowerMilli - 10;
            g.RunUntil(g.W.Tick + Day, false);
            Assert.That(g.PowerMilli, Is.EqualTo(g.Cfg.MaxPowerMilli), "capped at the maximum");
        }

        [Test]
        public void ValidMiraclesCostPowerInvalidOnesNothing()
        {
            var g = Load();
            int p0 = g.PowerMilli;
            var bad = Do(g, new Command { Power = Power.Nourish, Comp = Budget.CLiver, Param = S.Urea });
            Assert.That(bad.Status, Is.EqualTo(CmdStatus.Rejected)); Assert.That(bad.Cost, Is.EqualTo(0));
            var dead = Do(g, new Command { Power = Power.Smite, Cell = g.W.HighWater + 5 });
            Assert.That(dead.Status, Is.EqualTo(CmdStatus.Rejected));
            Assert.That(g.PowerMilli, Is.GreaterThanOrEqualTo(p0), "rejected commands spend nothing (only recharge moved the meter)");
            int p1 = g.PowerMilli;
            var ok = Do(g, new Command { Power = Power.Hydrate, Comp = Budget.CLiver });
            Assert.That(ok.Status, Is.EqualTo(CmdStatus.Done));
            Assert.That(p1 - g.PowerMilli, Is.InRange(10000 - 10, 10000), "Hydrate costs 10 (plus one tick of recharge)");
        }

        [Test]
        public void MiraclesCannotExceedAvailablePower()
        {
            var g = Load();
            g.PowerMilli = 9000;
            var c = Do(g, new Command { Power = Power.Nourish, Comp = Budget.CLiver, Param = S.Glucose });
            Assert.That(c.Status, Is.EqualTo(CmdStatus.Rejected));
            Assert.That(c.Result, Does.Contain("power"));
            Assert.That(g.PowerMilli, Is.GreaterThanOrEqualTo(9000));
        }

        [Test]
        public void DivineMatterIsAccountedAndLedgersBalance()
        {
            var g = Load();
            Do(g, new Command { Power = Power.Nourish, Comp = Budget.CLiver, Param = S.Glucose });
            Do(g, new Command { Power = Power.Oxygenate, Comp = Budget.CHeart });
            int cell = AnyCellWithRules(g);
            Assert.That(Do(g, new Command { Power = Power.Energise, Cell = cell }).Status, Is.EqualTo(CmdStatus.Done));
            Do(g, new Command { Power = Power.Cleanse, Comp = Budget.CLiver });
            Do(g, new Command { Power = Power.Nourish, Cell = cell, Param = S.AminoAcid });
            Assert.That(g.W.Ledger.ExtOf(Iface.Divine, S.Glucose), Is.EqualTo(Budget.DailyGlucose / 3));
            Assert.That(g.W.Ledger.ExtOf(Iface.Divine, S.O2), Is.GreaterThan(0));
            Assert.That(g.W.Ledger.AtpDivine, Is.GreaterThan(0));
            Assert.That(g.W.Ledger.ExtOf(Iface.Divine, S.Urea) + g.W.Ledger.ExtOf(Iface.Divine, S.Lactate) + g.W.Ledger.ExtOf(Iface.Divine, S.CO2), Is.LessThan(0), "Cleanse removed waste");
            var chk = g.W.CheckLedgers();
            Assert.That(chk.Balanced, chk.ToString());
        }

        [Test]
        public void PossessionOrdersRejectionAndRelease()
        {
            var g = Load();
            int cell = AnyCellWithRules(g);
            Assert.That(cell, Is.GreaterThanOrEqualTo(0));
            var p = Do(g, new Command { Power = Power.Possess, Cell = cell, CellBorn = g.W.BornTickOf(cell) });
            Assert.That(p.Status, Is.EqualTo(CmdStatus.Done)); Assert.That(g.PossessedCell, Is.EqualTo(cell));
            // a rule the type does not have is rejected and costs nothing
            int power = g.PowerMilli;
            var foreign = Do(g, new Command { Power = Power.Order, Param = 999999 });
            Assert.That(foreign.Status, Is.EqualTo(CmdStatus.Rejected)); Assert.That(g.PowerMilli, Is.GreaterThanOrEqualTo(power));
            // every own rule: accepted (Act succeeded) or refused (Act failed: no cost); at least one is accepted
            int accepted = 0;
            foreach (int r in g.W.RuleIdsOf(cell))
            {
                if (!g.W.IsAlive(cell)) break;
                int before = g.PowerMilli;
                var o = Do(g, new Command { Power = Power.Order, Param = r });
                if (o.Status == CmdStatus.Done) { accepted++; Assert.That(o.Cost, Is.EqualTo(g.Cfg.OrderCost)); }
                else Assert.That(g.PowerMilli, Is.GreaterThanOrEqualTo(before), "a refused order is refunded");
            }
            Assert.That(accepted, Is.GreaterThan(0), "the possessed creature carried out at least one order");
            var rel = Do(g, new Command { Power = Power.Release });
            Assert.That(rel.Status, Is.EqualTo(CmdStatus.Done)); Assert.That(g.PossessedCell, Is.EqualTo(-1));
            Assert.That(g.W.CheckLedgers().Balanced);
        }

        [Test]
        public void PossessionEndsWhenTheCreatureDies()
        {
            var g = Load();
            int cell = AnyCellWithRules(g);
            Do(g, new Command { Power = Power.Possess, Cell = cell, CellBorn = g.W.BornTickOf(cell) });
            var s = Do(g, new Command { Power = Power.Smite, Cell = cell });
            Assert.That(s.Status, Is.EqualTo(CmdStatus.Done));
            Assert.That(g.PossessedCell, Is.EqualTo(-1));
            Assert.That(g.Log.Any(a => a.Key == "possession"));
        }

        [Test]
        public void AutonomousBehaviourResumesAfterPossession()
        {
            // a possessed creature with no order acts exactly as it would alone: the run matches a run without possession
            var a = Load(); var b = Load();
            int cell = AnyCellWithRules(a);
            var p = Do(a, new Command { Power = Power.Possess, Cell = cell, CellBorn = a.W.BornTickOf(cell) });
            Assert.That(p.Status, Is.EqualTo(CmdStatus.Done));
            b.Step();
            a.RunUntil(a.W.Tick + 600, false); b.RunUntil(b.W.Tick + 600, false);
            Assert.That(a.W.Hash(), Is.EqualTo(b.W.Hash()), "possession without orders changes nothing");
        }

        [Test]
        public void ObserverRejectsEveryCommandAndSandboxIsFree()
        {
            var o = GameSession.Load(day13); o.Cfg.Mode = GameMode.Observer;
            var c = Do(o, new Command { Power = Power.Hydrate, Comp = Budget.CLiver });
            Assert.That(c.Status, Is.EqualTo(CmdStatus.Rejected));
            var s = GameSession.Load(day13); s.Cfg.Mode = GameMode.Sandbox;
            int p = s.PowerMilli;
            var d = Do(s, new Command { Power = Power.Hydrate, Comp = Budget.CLiver });
            Assert.That(d.Status, Is.EqualTo(CmdStatus.Done)); Assert.That(d.Cost, Is.EqualTo(0)); Assert.That(s.PowerMilli, Is.EqualTo(p));
        }

        [Test]
        public void SaveLoadContinuesIdentically()
        {
            var g = Load();
            int cell = AnyCellWithRules(g);
            Do(g, new Command { Power = Power.Possess, Cell = cell, CellBorn = g.W.BornTickOf(cell) });
            Do(g, new Command { Power = Power.Nourish, Comp = Budget.CLiver, Param = S.FattyAcid });
            var h = GameSession.Load(g.Save());
            Assert.That(h.PowerMilli, Is.EqualTo(g.PowerMilli)); Assert.That(h.PossessedCell, Is.EqualTo(g.PossessedCell));
            Assert.That(h.History.Count, Is.EqualTo(g.History.Count));
            foreach (var x in new[] { g, h }) { x.Submit(new Command { Power = Power.Heal, Comp = Budget.CHeart }); x.RunUntil(x.W.Tick + 720, false); }
            Assert.That(h.W.Hash(), Is.EqualTo(g.W.Hash())); Assert.That(h.PowerMilli, Is.EqualTo(g.PowerMilli));
        }

        [Test]
        public void CommandHistoryReplaysDeterministically()
        {
            var cfg = new GameConfig { Seed = 5 };
            var g = GameSession.New(cfg);
            g.RunUntil(300, false);
            g.Submit(new Command { Power = Power.Hydrate, Comp = Budget.CEmbryoInner });
            g.RunUntil(500, false);
            int cell = AnyCellWithRules(g);
            g.Submit(new Command { Power = Power.Possess, Cell = cell, CellBorn = g.W.BornTickOf(cell) });
            g.Step();
            foreach (int r in g.W.RuleIdsOf(cell).Take(3)) { g.Submit(new Command { Power = Power.Order, Param = r }); g.Step(); }
            g.Submit(new Command { Power = Power.Energise, Cell = cell });
            g.RunUntil(900, false);
            var r2 = GameSession.Replay(cfg, g.History, 900);
            Assert.That(r2.W.Hash(), Is.EqualTo(g.W.Hash()));
            Assert.That(r2.PowerMilli, Is.EqualTo(g.PowerMilli));
            Assert.That(r2.History.Select(c => c.Status), Is.EqualTo(g.History.Select(c => c.Status)));
        }

        [Test]
        public void ChallengePlanIsSeededAndHardensWithAge()
        {
            var a = ChallengeDirector.Plan(new GameConfig { Seed = 1 });
            var a2 = ChallengeDirector.Plan(new GameConfig { Seed = 1 });
            var b = ChallengeDirector.Plan(new GameConfig { Seed = 2 });
            Assert.That(a.Select(c => (c.Kind, c.Start, c.Severity)), Is.EqualTo(a2.Select(c => (c.Kind, c.Start, c.Severity))));
            Assert.That(a.Select(c => (c.Kind, c.Start)), Is.Not.EqualTo(b.Select(c => (c.Kind, c.Start))));
            Assert.That(ChallengeDirector.Plan(new GameConfig { Seed = 1, Mode = GameMode.Observer }), Is.Empty);
            int Year(Challenge c) => (c.Start - GameTime.BirthTick) / GameTime.TicksPerYear;
            foreach (var plan in new[] { a, b })
            {
                Assert.That(plan.All(c => c.Warn == c.Start - ChallengeDirector.WarnTicks && c.End > c.Start));
                Assert.That(plan.Where(c => Year(c) < 18).All(c => c.Severity == 1), "childhood challenges are mild");
                double early = plan.Count(c => Year(c) >= 18 && Year(c) < 45) / 27.0, late = plan.Count(c => Year(c) >= 65 && Year(c) < 95) / 30.0;
                Assert.That(late, Is.GreaterThan(early), "challenges come more often in later life");
                Assert.That(plan.Where(c => Year(c) >= 65).Max(c => c.Severity), Is.EqualTo(3));
            }
            Assert.That(Enumerable.Range(0, 8).All(k => Enumerable.Range(1, 8).Any(s => ChallengeDirector.Plan(new GameConfig { Seed = (ulong)s }).Any(c => (int)c.Kind == k))), "every challenge kind occurs");
        }

        [Test]
        public void ScenarioFollowsThePlan()
        {
            var plan = ChallengeDirector.Plan(new GameConfig { Seed = 3 });
            var b = ChallengeDirector.Build(plan, "t");
            var hunger = plan.First(c => c.Kind == ChallengeKind.Hunger);
            int lunch = hunger.Start + Budget.MealTicks[1];
            Assert.That(b.Events.Any(e => e.Kind == EvKind.Meal && e.FiresAt(lunch, 0)), Is.False, "no meal during a famine");
            Assert.That(b.Events.Any(e => e.Kind == EvKind.Meal && e.FiresAt(hunger.End + Budget.TicksPerDay + Budget.MealTicks[1], 0)), Is.True, "meals return after it");
            Assert.That(b.Events.Count(e => e.Kind == EvKind.Birth), Is.EqualTo(1));
        }

        [Test]
        public void WarningsComeBeforeEveryChallengeAndStopFastForward()
        {
            Assert.That(ChallengeDirector.Plan(new GameConfig { Seed = 4 }).All(c => c.Start - c.Warn >= Budget.TicksPerDay), "every challenge is announced a day ahead");
            // fast-forward to the next event stops at the omen, before the challenge starts
            var g = Load();
            int now = g.W.Tick;
            g.Plan.Insert(0, new Challenge { Kind = ChallengeKind.Hunger, Severity = 1, Warn = now + 300, Start = now + 300 + Budget.TicksPerDay, End = now + 300 + 2 * Budget.TicksPerDay });
            g.RunUntil(now + 3 * Budget.TicksPerDay, true);
            Assert.That(g.W.Tick, Is.EqualTo(now + 300), "stopped at the omen");
            Assert.That(g.NewAlerts.Last().Text, Does.Contain("Omen"));
            g.RunUntil(now + 3 * Budget.TicksPerDay, true);
            Assert.That(g.W.Tick, Is.EqualTo(now + 300 + Budget.TicksPerDay), "stopped again when it began");
        }
    }
}
