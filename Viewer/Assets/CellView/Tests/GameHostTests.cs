using System;
using System.IO;
using System.Linq;
using Cell.Sim;
using Cell.Sim.Game;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>Game shell (docs/cellular/GAME_UI.md): the host steps a GameSession, drains alerts, stops fast-forward at a
    /// pausing alert, submits the commands the toolbar and possession panel build, and save/load round-trips.</summary>
    public class GameHostTests
    {
        static byte[] day1;
        const int Day = Budget.TicksPerDay;

        [OneTimeSetUp]
        public void Grow()
        {
            var g = GameSession.New(new GameConfig { Mode = GameMode.Guardian, Seed = 3 });
            g.RunUntil(Day, false);
            Assert.That(g.Ended, Is.False);
            day1 = g.Save();
        }

        static GameSession Load() => GameSession.Load(day1);

        static int LocalOf(World w, int compId) => w.LocalOfCompSafe(compId);

        static int CellWithRules(World w)
        {
            for (int i = 0; i < w.HighWater; i++) if (w.IsAlive(i) && w.RuleIdsOf(i).Length > 0 && w.BornTickOf(i) < w.Tick) return i;
            return -1;
        }

        [Test]
        public void Host_StepsTheSession_AndDrainsEveryAlert()
        {
            var g = GameSession.New(new GameConfig { Mode = GameMode.Guardian, Seed = 3 });
            var h = new SimHost(g);
            Assert.That(h.IsGame); Assert.That(h.PresetInfo, Is.Null);
            h.Advance(900);
            Assert.That(h.Tick, Is.EqualTo(900));
            Assert.That(g.NewAlerts, Is.Empty, "the host drains the session's alerts every tick");
            Assert.That(h.Alerts.Count, Is.EqualTo(g.Log.Count), "every alert raised reached the host feed");
            Assert.That(h.Alerts.Any(a => a.Key.StartsWith("formed")), "development milestones by tick 900");
            Assert.That(h.Obs.Events.Count, Is.EqualTo(0), "observer events drained");
        }

        /// <summary>A synthetic omen (a plan entry added after the scenario was built: it raises the alert, changes no world
        /// state) stops a max-speed fast-forward exactly at its tick; nothing before it is skipped.</summary>
        [Test]
        public void FastForward_StopsAtAPausingAlert_AndNeverDropsAlerts()
        {
            foreach (var policy in new[] { SimHost.AlertPolicy.Pause, SimHost.AlertPolicy.Slow, SimHost.AlertPolicy.Off })
            {
                var g = Load();
                int warn = g.W.Tick + 40;
                g.Plan.Insert(0, new Challenge { Kind = ChallengeKind.Exertion, Severity = 1, Warn = warn, Start = warn + 500000, End = warn + 500060 });
                var h = new SimHost(g) { OnAlert = policy, TurboStepMs = 50f };
                h.SpeedIndex = SimHost.Speeds.Length - 1; h.Paused = false;
                h.StartForward(SimHost.Forward.NextYear);
                for (int f = 0; f < 400 && h.Tick < warn + 200; f++) h.Update(0.016f);
                var omen = h.Alerts.FirstOrDefault(a => a.Key == "warn" + (warn + 500000));
                Assert.That(omen, Is.Not.Null, policy + ": the omen reached the feed");
                Assert.That(omen.Pause, Is.True);
                if (policy == SimHost.AlertPolicy.Pause)
                {
                    Assert.That(h.Paused, Is.True, "paused at the omen");
                    Assert.That(h.Tick, Is.EqualTo(warn), "stopped on the omen's tick");
                    Assert.That(h.AlertStop, Is.SameAs(omen));
                    Assert.That(h.FastForward, Is.EqualTo(SimHost.Forward.None));
                }
                else if (policy == SimHost.AlertPolicy.Slow)
                {
                    Assert.That(h.FastForward, Is.EqualTo(SimHost.Forward.None), "fast-forward ended at the omen");
                    Assert.That(SimHost.Speeds[h.SpeedIndex], Is.EqualTo(1f), "slowed to x1");
                }
                else Assert.That(h.Tick, Is.GreaterThan(warn), "alerts off: kept going");
                Assert.That(h.Alerts.Count, Is.EqualTo(g.Log.Count(a => a.Tick > Day)), "every alert after the save reached the feed");
            }
        }

        [Test]
        public void FastForwardToNextAlert_StopsAtWarningsToo()
        {
            var g = Load();
            int warn = g.W.Tick + 25;
            g.Plan.Insert(0, new Challenge { Kind = ChallengeKind.Hunger, Severity = 1, Warn = warn, Start = warn + 500000, End = warn + 510000 });
            var h = new SimHost(g) { OnAlert = SimHost.AlertPolicy.Off };
            h.StartForward(SimHost.Forward.NextAlert);
            for (int f = 0; f < 400 && !h.Paused; f++) h.Update(0.016f);
            Assert.That(h.Paused, "next-alert fast-forward pauses even with alerts set to keep going");
            Assert.That(h.Tick, Is.EqualTo(warn));
        }

        [Test]
        public void RepeatedPausingAlerts_PauseOncePerWindow_ButAllReachTheFeed()
        {
            var g = Load();
            int t0 = g.W.Tick;
            // two omens with the same alert key are impossible; use two plan entries whose keys differ by start, then one
            // repeated key: the host's repeat window is keyed by Alert.Key
            var h = new SimHost(g) { RepeatPauseTicks = 1000 };
            g.Plan.Insert(0, new Challenge { Kind = ChallengeKind.Hunger, Severity = 1, Warn = t0 + 10, Start = t0 + 800000, End = t0 + 800100 });
            g.Plan.Insert(0, new Challenge { Kind = ChallengeKind.Hunger, Severity = 1, Warn = t0 + 20, Start = t0 + 800000, End = t0 + 800100 });
            h.Paused = false; h.SpeedIndex = SimHost.Speeds.Length - 1;
            for (int f = 0; f < 200 && !h.Paused; f++) h.Update(0.016f);
            Assert.That(h.Tick, Is.EqualTo(t0 + 10), "first omen pauses");
            h.Paused = false;
            for (int f = 0; f < 50 && h.Tick < t0 + 40; f++) h.Update(0.016f);
            Assert.That(h.Tick, Is.GreaterThanOrEqualTo(t0 + 40), "the same key within the window does not pause again");
            Assert.That(h.SuppressedPauses, Is.EqualTo(1));
            Assert.That(h.Alerts.Count(a => a.Key == "warn" + (t0 + 800000)), Is.EqualTo(2), "both reached the feed");
        }

        [Test]
        public void ToolbarCommands_AreSubmittedThroughTheHost_AndResolveAfterTheTick()
        {
            var g = Load();
            var h = new SimHost(g);
            var w = h.W;
            int liver = LocalOf(w, Budget.CLiver);
            Assert.That(liver, Is.GreaterThanOrEqualTo(0));
            int p0 = g.PowerMilli;
            var organ = MiracleTarget.OfRegion(w, liver);
            Assert.That(organ.Comp, Is.EqualTo(Budget.CLiver));
            var c = Miracles.Build(Power.Nourish, organ, 0, 0);
            Assert.That(c.Param, Is.EqualTo(S.Glucose)); Assert.That(c.Comp, Is.EqualTo(Budget.CLiver)); Assert.That(c.Cell, Is.EqualTo(-1));
            var pv = h.PreviewOf(c);
            Assert.That(pv.Valid, pv.Reason); Assert.That(pv.Cost, Is.EqualTo(10));
            h.Submit(c);
            Assert.That(h.PendingCommands, Is.EqualTo(1));
            Assert.That(c.Status, Is.EqualTo(CmdStatus.Pending), "nothing happens before the next tick");
            Assert.That(h.Results, Is.Empty);
            int tick = h.Tick;
            h.Advance(1);
            Assert.That(h.Results, Has.Count.EqualTo(1));
            Assert.That(h.Results[0], Is.SameAs(c));
            Assert.That(c.Status, Is.EqualTo(CmdStatus.Done)); Assert.That(c.Tick, Is.EqualTo(tick), "applied at the start of the next tick");
            Assert.That(g.PowerMilli, Is.LessThan(p0));
            Assert.That(g.History.Last(), Is.SameAs(c));
            StringAssert.Contains("Nourish", Miracles.ResultText(c));
            // an organ-only power aimed at a creature goes to its organ; a creature-only power aimed at an organ has no target
            int cell = CellWithRules(w);
            var onCell = MiracleTarget.OfCell(w, cell);
            Assert.That(onCell.CellBorn, Is.EqualTo(w.BornTickOf(cell)));
            var cl = Miracles.Build(Power.Cleanse, onCell, 0, 0);
            Assert.That(cl.Cell, Is.EqualTo(-1)); Assert.That(cl.Comp, Is.EqualTo(w.Comps[w.PoolOf(cell) / 3].Id));
            var ins = Miracles.Build(Power.Inspire, organ, 1, 0);
            Assert.That(ins.Param, Is.EqualTo(Sig.Epo));
            var bad = Miracles.Build(Power.Possess, organ, 0, 0);
            Assert.That(bad.Cell, Is.EqualTo(-1));
            Assert.That(h.PreviewOf(bad).Valid, Is.False, "possess needs a creature");
            var en = Miracles.Build(Power.Energise, onCell, 0, 0);
            Assert.That(en.Cell, Is.EqualTo(cell));
            h.Submit(en); h.Advance(1);
            Assert.That(en.Status, Is.EqualTo(CmdStatus.Done), en.Result);
            Assert.That(w.CheckLedgers().Balanced, "ledgers balance after divine matter and ATP");
            // observer mode: the preview refuses
            var obs = new SimHost(GameSession.New(new GameConfig { Mode = GameMode.Observer, Seed = 3 }));
            Assert.That(obs.PreviewOf(Miracles.Build(Power.Hydrate, MiracleTarget.OfRegion(obs.W, 0), 0, 0)).Valid, Is.False);
        }

        [Test]
        public void PossessionPanel_ListsLegalActions_OrdersAndReleases()
        {
            var g = Load();
            var h = new SimHost(g);
            var w = h.W;
            int cell = CellWithRules(w);
            Assert.That(cell, Is.GreaterThanOrEqualTo(0));
            h.Submit(Miracles.Build(Power.Possess, MiracleTarget.OfCell(w, cell), 0, 0));
            h.Advance(1);
            Assert.That(w.PossessedCell, Is.EqualTo(cell));
            var acts = new System.Collections.Generic.List<PossessAction>();
            Possession.Actions(w, cell, acts);
            CollectionAssert.AreEqual(w.RuleIdsOf(cell), acts.Select(a => a.RuleId).ToArray(), "the panel lists the type's rules in order");
            foreach (var a in acts) { Assert.That(a.Label, Is.Not.Empty); Assert.That(a.Label, Does.Not.Contain(".")); }
            int resolved = 0;
            foreach (var a in acts)
            {
                if (w.PossessedCell != cell) break;
                var o = Possession.Order(a.RuleId);
                h.Submit(o); h.Advance(1);
                Assert.That(o.Status, Is.Not.EqualTo(CmdStatus.Pending), "an order is accepted or refused after its tick");
                Assert.That(h.Results, Does.Contain(o));
                resolved++;
            }
            Assert.That(resolved, Is.GreaterThan(0));
            if (w.PossessedCell == cell)
            {
                h.Submit(Possession.Release()); h.Advance(1);
                Assert.That(w.PossessedCell, Is.EqualTo(-1));
            }
            Possession.Actions(w, -1, acts);
            Assert.That(acts, Is.Empty);
        }

        [Test]
        public void SaveLoad_RoundTrip_ThroughTheSaveFolderCode()
        {
            var g = Load();
            var h = new SimHost(g);
            h.Submit(Miracles.Build(Power.Hydrate, MiracleTarget.OfRegion(h.W, LocalOf(h.W, Budget.CLiver)), 0, 0));
            h.Advance(30);
            string dir = Path.Combine(Path.GetTempPath(), "cellgame-ui-test-" + Guid.NewGuid().ToString("N"));
            try
            {
                string path = GameSaves.Save(g, dir);
                Assert.That(File.Exists(path)); StringAssert.EndsWith(GameSaves.Ext, path);
                Assert.That(GameSaves.List(dir).Select(e => e.Path), Does.Contain(path));
                var g2 = GameSaves.Load(path);
                Assert.That(g2.W.Tick, Is.EqualTo(g.W.Tick)); Assert.That(g2.PowerMilli, Is.EqualTo(g.PowerMilli));
                Assert.That(g2.History.Count, Is.EqualTo(g.History.Count)); Assert.That(g2.Cfg.Seed, Is.EqualTo(g.Cfg.Seed));
                var h2 = new SimHost(g2);
                h.Advance(200); h2.Advance(200);
                Assert.That(h2.W.Live, Is.EqualTo(h.W.Live), "the loaded game continues identically");
                CollectionAssert.AreEqual(h.W.CountByType, h2.W.CountByType);
                Assert.That(g2.PowerMilli, Is.EqualTo(g.PowerMilli));
            }
            finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
        }

        [Test]
        public void ViewerApp_HostsAGame_InstancesFollowTheKernel()
        {
            var app = ViewerApp.CreateGame(Load());
            try
            {
                Assert.That(app.Host.IsGame);
                app.AdvanceTicks(240);
                app.UpdateVisuals(1f / 30f, 60f);
                Assert.That(app.Renderer.InstancesDrawn, Is.EqualTo(app.Host.W.Live));
                // restart on another game and back on a preset: layout kept, instances follow
                app.RestartGame(GameSession.New(new GameConfig { Mode = GameMode.Sandbox, Seed = 4 }));
                app.AdvanceTicks(60); app.UpdateVisuals(1f / 30f, 60f);
                Assert.That(app.Renderer.InstancesDrawn, Is.EqualTo(app.Host.W.Live));
                Assert.That(app.SameLayout(GameSession.New(new GameConfig()).W), "two Life worlds share the layout");
                app.Restart("M0-reference", 1);
                Assert.That(app.Host.IsGame, Is.False);
                Assert.That(app.SameLayout(GameSession.New(new GameConfig()).W), Is.False, "an adult fixture layout cannot host a Life world (menu backdrop -> new game needs a new viewer)");
                app.AdvanceTicks(10); app.UpdateVisuals(1f / 30f, 60f);
                Assert.That(app.Renderer.InstancesDrawn, Is.EqualTo(app.Host.W.Live));
            }
            finally { app.Dispose(); }
            // the menu path: an adult backdrop is replaced by a new viewer on the game world
            var backdrop = ViewerApp.Create("M0-reference", 1);
            var g = Load();
            Assert.That(backdrop.SameLayout(g.W), Is.False);
            backdrop.Dispose();
            var fresh = ViewerApp.CreateGame(g);
            try { fresh.AdvanceTicks(30); fresh.UpdateVisuals(1f / 30f, 60f); Assert.That(fresh.Renderer.InstancesDrawn, Is.EqualTo(fresh.Host.W.Live)); }
            finally { fresh.Dispose(); }
        }

        [Test]
        public void GameFeed_BurstResolvesWithItsCommand()
        {
            var f = new GameFeed();
            var c = new Command { Power = Power.Heal };
            f.Bursts.Add(new GameFeed.Burst { Waiting = true, Cmd = c });
            f.Update(5f);
            Assert.That(f.Bursts.Count, Is.EqualTo(1), "waits while the command is pending");
            c.Status = CmdStatus.Done;
            f.Update(0.1f);
            Assert.That(f.Bursts[0].Waiting, Is.False);
            f.Update(5f);
            Assert.That(f.Bursts, Is.Empty);
            for (int i = 0; i < 20; i++) f.Add("x" + i, AlertLevel.Info, i);
            Assert.That(f.Toasts.Count, Is.EqualTo(GameFeed.MaxToasts));
            Assert.That(f.History.Count, Is.EqualTo(20));
        }
    }
}
