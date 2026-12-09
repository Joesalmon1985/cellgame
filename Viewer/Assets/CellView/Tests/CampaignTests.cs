using System.Collections.Generic;
using System.Linq;
using Cell.Sim;
using Cell.Sim.Game;
using NUnit.Framework;

namespace CellView.Tests
{
    /// <summary>U1 (GAMEPLAY.md 3-F to 3-H, O8): the campaign controls against the kernel's decision API. A healthy campaign is
    /// grown to gestation day 3 once; decision tests branch a checkpoint campaign from it with a severe womb stress (the K2
    /// recipe of DecisionTests) so that a decision comes within hours.</summary>
    public class CampaignTests
    {
        const int Day = Budget.TicksPerDay;
        static byte[] ck;
        static int ckTick;

        [OneTimeSetUp]
        public void Grow()
        {
            var g = GameSession.New(new GameConfig { Seed = 4, Challenges = false });
            g.RunUntil(3 * Day, false);
            Assert.That(g.W.OrganismDead, Is.False);
            ck = Checkpoint.Save(g.W); ckTick = g.W.Tick;
        }

        static List<Challenge> WombPlan() => new List<Challenge>
        {
            new Challenge { Kind = ChallengeKind.MaternalHypoxia, Level = 300, Start = ckTick + 300, End = ckTick + 300 + 8 * 60, Warn = ckTick + 300 - Day },
            new Challenge { Kind = ChallengeKind.MaternalShortage, Level = 30, Start = ckTick + 300, End = ckTick + 300 + 2 * Day, Warn = ckTick + 300 - Day },
        };

        static GameSession Branch()
        {
            var c = GameConfig.Campaign(4); c.Detect.WombFrom = 0;
            return GameSession.Branch(c, Checkpoint.Load(Registry.Default, ck), WombPlan());
        }

        /// <summary>A host on a stressed campaign, stepped through its own Update at the given ladder step until a decision waits.</summary>
        static SimHost ToDecision(int step)
        {
            var h = new SimHost(Branch()) { OnAlert = SimHost.AlertPolicy.Off, TurboStepMs = 200f };
            CampaignSpeed.Apply(h, step);
            for (int f = 0; f < 4000 && !h.WaitingForDecision && !h.Over && h.Tick < ckTick + Day; f++) h.Update(1f);
            Assert.That(h.WaitingForDecision, Is.True, "a severe womb stress raises a decision within a day");
            return h;
        }

        [Test]
        public void PendingDecision_CannotBeSkipped_AtMaxSpeed()
        {
            var h = ToDecision(CampaignSpeed.Max);
            Assert.That(h.IsMaxSpeed && !h.Paused, "still at max speed: only the kernel holds the clock");
            int t = h.Tick; long stepped = h.TotalTicksStepped; ulong hash = h.W.Hash();
            for (int f = 0; f < 50; f++) Assert.That(h.Update(0.1f), Is.EqualTo(0), "no tick while the decision waits");
            Assert.That(h.Advance(500), Is.EqualTo(0), "AdvanceTicks cannot skip it either");
            h.StartForward(SimHost.Forward.NextYear);
            for (int f = 0; f < 20; f++) h.Update(0.1f);
            h.RequestStep(); h.StepSingle();
            Assert.That(h.Tick, Is.EqualTo(t)); Assert.That(h.TotalTicksStepped, Is.EqualTo(stepped)); Assert.That(h.W.Hash(), Is.EqualTo(hash));
            Assert.That(h.WaitingForDecision, Is.True);
            Assert.That(h.SinceTick, Is.GreaterThan(1f), "the animation clock keeps running while the kernel waits");
        }

        [Test]
        public void Decide_ResumesTheSpeedInForceBeforeTheDecision()
        {
            int before = 8;   // x60
            var h = ToDecision(before);
            Assert.That(CampaignSpeed.StepOf(h), Is.EqualTo(before));
            CampaignSpeed.Apply(h, 0);   // the player paused while thinking
            var d = h.Game.PendingDecision;
            Assert.That(CampaignControl.Answer(h, 3, before, out var chosen), Is.True, "Do Nothing is the fourth button");
            Assert.That(chosen.DoNothing, Is.True);
            Assert.That(h.Game.PendingDecision, Is.Null);
            Assert.That(h.Game.Decisions.Last().Number, Is.EqualTo(d.Number));
            Assert.That(h.Paused, Is.False); Assert.That(CampaignSpeed.StepOf(h), Is.EqualTo(before));
            int t = h.Tick;
            h.MaxStepMs = 1000f;
            h.Update(0.05f);
            Assert.That(h.Tick, Is.EqualTo(t + 3), "x60 for 0.05 s: 3 ticks");
        }

        [Test]
        public void UnaffordableOption_CannotBeChosen_AndCostsNothing()
        {
            var h = ToDecision(CampaignSpeed.Start);
            var g = h.Game; var d = g.PendingDecision;
            Assert.That(d.NothingIndex, Is.GreaterThan(0), "a miracle is offered");
            g.PowerMilli = 1000;
            int hist = g.History.Count;
            for (int b = 0; b < 3; b++)
            {
                int opt = DecisionButtons.OptionOf(d, b);
                if (opt < 0) continue;
                Assert.That(g.CanAfford(opt), Is.False);
                Assert.That(CampaignControl.Answer(h, b, CampaignSpeed.Start, out var none), Is.False, "button " + (b + 1));
                Assert.That(none, Is.Null);
            }
            Assert.That(g.PendingDecision, Is.SameAs(d)); Assert.That(g.PowerMilli, Is.EqualTo(1000)); Assert.That(g.History.Count, Is.EqualTo(hist));
            Assert.That(h.Update(1f), Is.EqualTo(0), "still waiting");
            // a miracle that can be paid goes through the command path at the next tick
            g.PowerMilli = g.Cfg.MaxPowerMilli;
            Assert.That(CampaignControl.Answer(h, 0, CampaignSpeed.Start, out var m), Is.True);
            Assert.That(m.DoNothing, Is.False);
            h.Advance(1);
            var c = g.History.Last();
            Assert.That(c.FromDecision, Is.True); Assert.That(c.Status, Is.EqualTo(CmdStatus.Done)); Assert.That(c.Cost, Is.EqualTo(m.Cost));
            Assert.That(g.PowerMilli, Is.LessThan(g.Cfg.MaxPowerMilli));
        }

        [Test]
        public void ButtonsMapToOptions_DoNothingIsAlwaysTheFourth()
        {
            var d = new Decision { Options = new[] { new DecisionOption { Name = "a" }, new DecisionOption { Name = "Do Nothing" } } };
            Assert.That(DecisionButtons.OptionOf(d, 0), Is.EqualTo(0));
            Assert.That(DecisionButtons.OptionOf(d, 1), Is.EqualTo(-1)); Assert.That(DecisionButtons.OptionOf(d, 2), Is.EqualTo(-1));
            Assert.That(DecisionButtons.OptionOf(d, 3), Is.EqualTo(1));
            Assert.That(DecisionButtons.OptionOf(null, 3), Is.EqualTo(-1));
        }

        [Test]
        public void SpeedLadder_HasZero_TheSlowSteps_AndMax()
        {
            var L = CampaignSpeed.Ladder;
            Assert.That(L[0], Is.EqualTo(0f), "zero (paused) is a step");
            Assert.That(CampaignSpeed.SecondsPerTick(1), Is.EqualTo(20f).Within(0.01f));
            Assert.That(CampaignSpeed.SecondsPerTick(2), Is.EqualTo(10f).Within(0.01f));
            Assert.That(CampaignSpeed.SecondsPerTick(3), Is.EqualTo(5f).Within(0.01f));
            Assert.That(L[L.Length - 1], Is.LessThan(0f), "max last");
            for (int i = 1; i < L.Length - 1; i++) Assert.That(L[i], Is.GreaterThan(L[i - 1]), "increasing");
            var h = new SimHost(GameSession.New(GameConfig.Campaign(2)));
            for (int s = 0; s <= CampaignSpeed.Max; s++)
            {
                CampaignSpeed.Apply(h, s);
                Assert.That(CampaignSpeed.StepOf(h), Is.EqualTo(s), "step " + s + " reads back");
                Assert.That(h.Paused, Is.EqualTo(s == 0));
                if (s > 0 && s < CampaignSpeed.Max) Assert.That(h.SpeedTps, Is.EqualTo(L[s]).Within(1e-5f));
            }
            Assert.That(h.IsMaxSpeed);
            // one tick every 5 real seconds; nothing at zero
            CampaignSpeed.Apply(h, 3);
            int t = h.Tick;
            for (int f = 0; f < 49; f++) h.Update(0.1f);
            Assert.That(h.Tick, Is.EqualTo(t), "4.9 s: not yet");
            for (int f = 0; f < 3; f++) h.Update(0.1f);
            Assert.That(h.Tick, Is.EqualTo(t + 1), "5 s: one tick");
            CampaignSpeed.Apply(h, 0);
            for (int f = 0; f < 100; f++) h.Update(1f);
            Assert.That(h.Tick, Is.EqualTo(t + 1), "zero: no ticks");
            Assert.That(CampaignSpeed.Label(0), Is.EqualTo("paused"));
            StringAssert.Contains("20 s", CampaignSpeed.Label(1));
        }

        [Test]
        public void ChangeView_ListsOnlyDevelopedRegions_AndGrowsOverTime()
        {
            var app = ViewerApp.CreateGame(GameSession.New(GameConfig.Campaign(1)));
            try
            {
                var list = new List<int>();
                app.UpdateVisuals(0.02f, 1f);
                CampaignViews.Developed(app, list);
                int atConception = list.Count;
                void Check()
                {
                    foreach (int r in list)
                    {
                        Assert.That(app.Layout.Regions[r].IsTrunk, Is.False);
                        Assert.That(app.Layout.Stage[r], Is.GreaterThanOrEqualTo(CampaignViews.FormedAt), app.Layout.Regions[r].Name + " recognisable");
                        Assert.That(app.Living.Organs.Last[r].Cells, Is.GreaterThan(0), app.Layout.Regions[r].Name + " inhabited");
                    }
                }
                Check();
                app.AdvanceTicks(3 * Day);
                for (int i = 0; i < 30; i++) app.UpdateVisuals(1f, 1f);   // let the cosmetic formation catch up
                CampaignViews.Developed(app, list);
                Check();
                Assert.That(list.Count, Is.GreaterThan(atConception), "regions join the cycle as they form (" + atConception + " -> " + list.Count + ")");
                // a cycle: overview, each listed region once in order, then overview again
                var v = ViewEntry.Overview; var seen = new List<int>();
                for (int i = 0; i <= list.Count; i++) { v = CampaignViews.Next(v, list); if (v.Kind == ViewKind.Region) seen.Add(v.Region); }
                CollectionAssert.AreEqual(list, seen);
                Assert.That(v.Kind, Is.EqualTo(ViewKind.Overview));
                // the view stack hook: a first-person view sits on top and "back" returns to the view below
                var vs = new ViewStack();
                vs.Replace(ViewEntry.OfRegion(list[0]));
                vs.Push(ViewEntry.OfCreature(5, 99));
                Assert.That(vs.Current.Kind, Is.EqualTo(ViewKind.FirstPerson));
                Assert.That(vs.Back().Region, Is.EqualTo(list[0]));
                Assert.That(vs.Back().Region, Is.EqualTo(list[0]), "the bottom view stays");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void SelectedCreature_NameEqualsCreatureNamesOf()
        {
            var g = GameSession.New(GameConfig.Campaign(7));
            var h = new SimHost(g);
            h.Advance(600);
            var w = h.W; int n = 0;
            for (int s = 0; s < w.HighWater && n < 20; s++)
            {
                if (!w.IsAlive(s)) continue;
                n++;
                string name = CreatureFacts.Name(g.Cfg.Seed, h.Obs, s);
                Assert.That(name, Is.EqualTo(CreatureNames.Of(7, h.Obs.Uid[s])));
                Assert.That(name, Is.Not.Empty);
                string line = CreatureFacts.Line(w, h.Obs, new Terms(), s);
                StringAssert.Contains(CreatureFacts.Type(w, new Terms(), s), line);
            }
            Assert.That(n, Is.GreaterThan(1));
            // names survive save and load (the observer's uids travel in the campaign save)
            var g2 = GameSession.Load(g.Save()); var h2 = new SimHost(g2);
            for (int s = 0; s < w.HighWater; s++) if (w.IsAlive(s)) Assert.That(CreatureFacts.Name(7, h2.Obs, s), Is.EqualTo(CreatureFacts.Name(7, h.Obs, s)));
        }

        [Test]
        public void ReturnToLastDecision_RestoresThePendingDecision()
        {
            var h = ToDecision(CampaignSpeed.Start);
            var g = h.Game; var d = g.PendingDecision;
            Assert.That(g.LastDecisionSave, Is.Not.Null);
            Assert.That(CampaignControl.Answer(h, 3, CampaignSpeed.Start, out _), Is.True);
            h.Advance(120);
            if (g.WaitingForDecision)
            {
                // the stress raised another decision: that one is now the last; answer it too and move on
                d = g.PendingDecision;
                Assert.That(CampaignControl.Answer(h, 3, CampaignSpeed.Start, out _), Is.True);
                h.Advance(30);
            }
            Assert.That(h.Tick, Is.GreaterThan(d.Tick));
            var back = g.ReturnToLastDecision();
            Assert.That(back, Is.Not.Null);
            var hb = new SimHost(back);
            CampaignSpeed.Apply(hb, CampaignSpeed.Max);
            Assert.That(hb.WaitingForDecision, Is.True);
            Assert.That(hb.Tick, Is.EqualTo(d.Tick));
            var p = back.PendingDecision;
            Assert.That(p.Number, Is.EqualTo(d.Number)); Assert.That(p.Message, Is.EqualTo(d.Message));
            CollectionAssert.AreEqual(d.Options.Select(o => o.Name + "|" + o.Cost), p.Options.Select(o => o.Name + "|" + o.Cost));
            Assert.That(hb.Update(0.1f), Is.EqualTo(0), "the restored decision holds the clock too");
            Assert.That(back.LastDecisionSave, Is.Not.Null, "and can be retried again");
        }

        [Test]
        public void ReturnToLastDecision_RestoresTheSessionsOwnPowerAndState()
        {
            var h = ToDecision(CampaignSpeed.Start);
            var g = h.Game; var d = g.PendingDecision;
            int power = g.PowerMilli, answered = g.Decisions.Count, hist = g.History.Count; var stage = g.Stage;
            int pick = -1;
            for (int b = 0; b < 3 && pick < 0; b++) { int o = DecisionButtons.OptionOf(d, b); if (o >= 0 && g.CanAfford(o)) pick = b; }
            Assert.That(pick, Is.GreaterThanOrEqualTo(0), "an affordable miracle is offered");
            Assert.That(CampaignControl.Answer(h, pick, CampaignSpeed.Start, out var m), Is.True);
            h.Advance(60);
            Assert.That(g.PowerMilli, Is.LessThan(power), "the miracle was paid for");
            if (g.WaitingForDecision)
            {
                // the stress raised another decision (with the paid miracle on the meter): that one is now the last
                d = g.PendingDecision; power = g.PowerMilli; answered = g.Decisions.Count; hist = g.History.Count;
                Assert.That(CampaignControl.Answer(h, 3, CampaignSpeed.Start, out _), Is.True);
                h.Advance(30);
            }
            var back = g.ReturnToLastDecision();
            // the restored session is the one at the decision, with its own power (not the spent meter, not a fresh one)
            Assert.That(back.PowerMilli, Is.EqualTo(power));
            Assert.That(back.Decisions.Count, Is.EqualTo(answered)); Assert.That(back.History.Count, Is.EqualTo(hist));
            Assert.That(back.Stage, Is.EqualTo(stage)); Assert.That(back.W.Tick, Is.EqualTo(d.Tick));
            var app = ViewerApp.CreateGame(back);
            try { Assert.That(app.Host.Game.PowerMilli, Is.EqualTo(power), "the viewer hosts exactly that session"); }
            finally { app.Dispose(); }
        }
    }
}
