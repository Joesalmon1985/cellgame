using Cell.Sim;
using Cell.Sim.Game;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>U3 (GAMEPLAY.md 3-H): a creature's first-person view. Drives FirstPersonFlow and FirstPersonView exactly as the
    /// campaign screen does (ViewerBehaviour.Campaign.cs calls the same methods).</summary>
    public class FirstPersonTests
    {
        static ViewerApp Grown(GameSession g, int ticks)
        {
            var app = ViewerApp.CreateGame(g);
            app.AdvanceTicks(ticks);
            for (int i = 0; i < 5; i++) app.UpdateVisuals(0.05f, 1f);
            return app;
        }

        /// <summary>A shown, living, non-blood creature (a walker on the ground), or any shown one.</summary>
        static int Walker(ViewerApp app)
        {
            var p = app.Pop; var w = app.Host.W;
            for (int s = 0; s < p.Cap; s++)
                if (p.Active[s] != 0 && w.IsAlive(s) && p.Swimming[s] == 0 && !w.Reg.TypeById[w.TypeIdOf(s)].Light) return s;
            for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0) return s;
            return -1;
        }

        static void Frames(ViewerApp app, ViewStack views, int n, float dt = 1f / 30f)
        {
            for (int i = 0; i < n; i++) { app.Frame(dt); FirstPersonFlow.Frame(app, views, dt); }
        }

        [Test]
        public void SecondClick_EntersFirstPerson_AtTheCreaturesEye()
        {
            var app = Grown(GameSession.New(GameConfig.Campaign(3)), 900);
            try
            {
                var views = new ViewStack();
                int s = Walker(app); Assert.That(s, Is.GreaterThanOrEqualTo(0));
                long uid = app.Pop.SlotUid[s];
                app.Selection.Select(s, uid);
                Assert.That(FirstPersonFlow.Click(app, views, -1), Is.False, "a first click only selects");
                Assert.That(views.Current.Kind, Is.EqualTo(ViewKind.Overview));
                Assert.That(FirstPersonFlow.Click(app, views, uid), Is.True, "a second click on the selected creature enters");
                Assert.That(views.Current.Kind, Is.EqualTo(ViewKind.FirstPerson));
                Assert.That(views.Current.Uid, Is.EqualTo(uid)); Assert.That(views.Depth, Is.EqualTo(2));
                Assert.That(app.FirstPerson.Active, Is.True);
                Assert.That(app.Renderer.HiddenSlot, Is.EqualTo(s), "its own body is not drawn");
                CampaignSpeed.Apply(app.Host, CampaignSpeed.Start);
                Frames(app, views, 45);
                Assert.That(app.FirstPerson.State, Is.EqualTo(FirstPersonView.Phase.Following));
                int now = FirstPersonView.Resolve(app.Pop, s, uid);
                if (now >= 0)
                {
                    var eye = app.FirstPerson.CameraPos; var feet = app.Pop.Pos[now];
                    float h = FirstPersonView.EyeHeightOf(app, now);
                    Assert.That(new Vector2(eye.x - feet.x, eye.z - feet.z).magnitude, Is.LessThan(h * 3f + 1f), "the eye is with the creature");
                    Assert.That(eye.y, Is.GreaterThan(app.Layout.HeightAt(eye.x, eye.z)), "above the ground");
                    Assert.That(Mathf.Abs(Mathf.DeltaAngle(app.FirstPerson.Heading, app.Pop.Yaw[now])), Is.LessThan(60f), "looking where it faces");
                    StringAssert.IsMatch(".+", FirstPersonView.DoingLine(app, now));
                }
            }
            finally { app.Dispose(); }
        }

        static void AssertSameCamera(ObserverCamera c, Vector3 f, float d, float y, float p, bool framing)
        {
            Assert.That(c.Focus.x, Is.EqualTo(f.x)); Assert.That(c.Focus.z, Is.EqualTo(f.z));
            Assert.That(c.Distance, Is.EqualTo(d)); Assert.That(c.Yaw, Is.EqualTo(y)); Assert.That(c.Pitch, Is.EqualTo(p));
            Assert.That(c.Framing, Is.EqualTo(framing));
        }

        [Test]
        public void ChangeView_RestoresTheExactPreviousView_RegionAndOverview()
        {
            var app = Grown(GameSession.New(GameConfig.Campaign(3)), 3 * Budget.TicksPerDay);
            try
            {
                var developed = new System.Collections.Generic.List<int>();
                for (int i = 0; i < 30; i++) app.UpdateVisuals(1f, 1f);
                CampaignViews.Developed(app, developed);
                CampaignSpeed.Apply(app.Host, 7);
                for (int pass = 0; pass < 2; pass++)
                {
                    var views = new ViewStack();
                    if (pass == 0 && developed.Count > 0) { views.Replace(ViewEntry.OfRegion(developed[0])); app.LookAtRegion(developed[0]); app.View.Pan(0.07f, -0.03f); }
                    else { views.Replace(ViewEntry.Overview); app.View.Overview(); }
                    var before = views.Current; var c = app.View;
                    var f = c.Focus; float d = c.Distance, y = c.Yaw, p = c.Pitch; bool fr = c.Framing;
                    int s = Walker(app);
                    Assert.That(FirstPersonFlow.Enter(app, views, s, app.Pop.SlotUid[s]), Is.True);
                    Frames(app, views, 90);
                    var back = FirstPersonFlow.Leave(app, views);
                    Assert.That(back.Kind, Is.EqualTo(before.Kind)); Assert.That(back.Region, Is.EqualTo(before.Region));
                    Assert.That(views.Depth, Is.EqualTo(1));
                    AssertSameCamera(c, f, d, y, p, fr);
                    // the blend back ends on the observer camera; nothing of the creature's view is left behind
                    for (int i = 0; i < 60; i++) app.UpdateVisuals(1f / 30f, 0f);
                    Assert.That(app.FirstPerson.State, Is.EqualTo(FirstPersonView.Phase.Off));
                    Assert.That(app.Renderer.HiddenSlot, Is.EqualTo(-1));
                    if (!fr) AssertSameCamera(c, f, d, y, p, fr);
                }
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void Death_IsShown_ThenReturnsToThePreviousView_AndTheSlotIsNotFollowedWhenReused()
        {
            // Sandbox: a Smite is the one way to kill a chosen creature (the kernel's own command path)
            var app = Grown(GameSession.New(new GameConfig { Mode = GameMode.Sandbox, Seed = 7, Challenges = false }), 2 * Budget.TicksPerDay);
            try
            {
                var views = new ViewStack();
                views.Replace(ViewEntry.Overview); app.View.Overview();
                int s = Walker(app); long uid = app.Pop.SlotUid[s];
                Assert.That(FirstPersonFlow.Enter(app, views, s, uid), Is.True);
                for (int i = 0; i < 40; i++) { app.UpdateVisuals(1f / 30f, 1f); FirstPersonFlow.Frame(app, views, 1f / 30f); }
                var w = app.Host.W;
                app.Host.Submit(new Command { Power = Power.Smite, Cell = s, CellBorn = w.BornTickOf(s) });
                app.AdvanceTicks(1);
                Assert.That(w.IsAlive(s) && app.Host.Obs.Uid[s] == uid, Is.False, "smitten");
                app.UpdateVisuals(0.01f, 1f); FirstPersonFlow.Frame(app, views, 0.01f);
                Assert.That(app.FirstPerson.State, Is.EqualTo(FirstPersonView.Phase.Dying), "the death is shown from inside");
                Assert.That(views.Current.Kind, Is.EqualTo(ViewKind.FirstPerson), "not yet returned");
                // the slot is taken by a newborn while the view is still dying: it is not followed
                bool reused = false;
                for (int k = 0; k < 400 && !reused; k++)
                {
                    app.AdvanceTicks(5);
                    app.UpdateVisuals(0.001f, 1f); FirstPersonFlow.Frame(app, views, 0.001f);
                    reused = app.Pop.Active[s] != 0 && app.Pop.SlotUid[s] != uid;
                }
                if (reused)
                {
                    Assert.That(app.FirstPerson.Uid, Is.EqualTo(uid), "still the dead creature's uid");
                    Assert.That(app.FirstPerson.State, Is.EqualTo(FirstPersonView.Phase.Dying));
                    Assert.That(app.Renderer.HiddenSlot, Is.Not.EqualTo(s), "the newcomer in the slot is drawn");
                }
                else Debug.Log("FirstPersonTests: slot " + s + " not reused within 2000 ticks (Resolve is checked below)");
                bool returned = false;
                for (int i = 0; i < 200 && !returned; i++) { app.UpdateVisuals(1f / 30f, 1f); returned = FirstPersonFlow.Frame(app, views, 1f / 30f); }
                Assert.That(returned, Is.True, "after the death the view returns");
                Assert.That(app.FirstPerson.Died, Is.True);
                Assert.That(views.Current.Kind, Is.EqualTo(ViewKind.Overview)); Assert.That(views.Depth, Is.EqualTo(1));
                for (int i = 0; i < 60; i++) app.UpdateVisuals(1f / 30f, 1f);
                Assert.That(app.FirstPerson.State, Is.EqualTo(FirstPersonView.Phase.Off));
                Assert.That(app.FirstPerson.Fade, Is.EqualTo(0f));
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void Resolve_FollowsTheUid_NotTheSlot()
        {
            var app = Grown(GameSession.New(GameConfig.Campaign(3)), 600);
            try
            {
                var p = app.Pop;
                int a = -1, b = -1;
                for (int s = 0; s < p.Cap && b < 0; s++) if (p.Active[s] != 0) { if (a < 0) a = s; else b = s; }
                long ua = p.SlotUid[a], ub = p.SlotUid[b];
                Assert.That(FirstPersonView.Resolve(p, a, ua), Is.EqualTo(a));
                Assert.That(FirstPersonView.Resolve(p, a, ub), Is.EqualTo(b), "a uid found in another slot is followed there");
                p.SlotUid[a] = 987654321;   // slot a now shows someone else
                Assert.That(FirstPersonView.Resolve(p, a, ua), Is.EqualTo(-1), "the uid is gone: not the slot's new occupant");
                p.SlotUid[a] = ua;
            }
            finally { app.Dispose(); }
        }

        /// <summary>A blood rider: the eye rides above the fluid behind its head, over the channel banks, and turns slowly.</summary>
        [Test]
        public void Rider_IsSeenFromItsShoulders_AboveTheBanks()
        {
            var app = Grown(GameSession.New(GameConfig.Campaign(5)), 4 * Budget.TicksPerDay);
            try
            {
                var p = app.Pop; int s = -1;
                for (int i = 0; i < p.Cap && s < 0; i++) if (p.Active[i] != 0 && p.Swimming[i] != 0) s = i;
                Assert.That(s, Is.GreaterThanOrEqualTo(0), "a blood rider by day 4");
                Assert.That(app.FirstPerson.Enter(app, s, p.SlotUid[s]), Is.True);
                app.Host.Paused = false; app.Host.TpsOverride = 15f;
                float maxTurn = 0f, prev = float.NaN;
                for (int f = 0; f < 120 && app.FirstPerson.Active; f++)
                {
                    app.Frame(1f / 30f);
                    float hd = app.FirstPerson.Heading;
                    if (f > 30 && !float.IsNaN(prev)) maxTurn = Mathf.Max(maxTurn, Mathf.Abs(Mathf.DeltaAngle(prev, hd)));
                    prev = hd;
                }
                if (!app.FirstPerson.Active || app.FirstPerson.Slot < 0) Assert.Inconclusive("the rider died");
                Assert.That(app.FirstPerson.Riding, Is.True);
                int now = app.FirstPerson.Slot; var feet = p.Pos[now];
                float h = FirstPersonView.EyeHeightOf(app, now);
                var eye = app.FirstPerson.CameraPos;
                Assert.That(eye.y - feet.y, Is.GreaterThan(h * 0.8f), "about its head or above (the target is 1.8 heights; the eye lags a little on fast climbs)");                Assert.That(maxTurn, Is.LessThan(12f), "no whip at bends: at most 12 degrees a frame");
            }
            finally { app.Dispose(); }
        }

        /// <summary>U2 leftover: a newborn whose mother is not shown rises out of inhabited ground. Staged: the birth event is
        /// handed to the population without its mother (OtherSlot -1), as when she is not shown.</summary>
        [Test]
        public void Emergence_NewbornWithNoShownMother_RisesOutOfGrownGround()
        {
            var app = Grown(GameSession.New(new GameConfig { Seed = 5, Challenges = false }), 2 * Budget.TicksPerDay);
            try
            {
                var h = app.Host; var p = app.Pop;
                h.Paused = true;
                int slot = -1; long uid = -1;
                for (int k = 0; k < 600 && slot < 0; k++)
                {
                    h.Advance(1);
                    var ev = h.FrameEvents;
                    for (int i = 0; i < ev.Count; i++)
                        if (ev[i].Kind == ObsKind.Birth && ev[i].OtherSlot >= 0) { var e = ev[i]; e.OtherSlot = -1; e.OtherUid = -1; ev[i] = e; if (slot < 0) { slot = e.Slot; uid = e.Uid; } }
                }
                Assert.That(slot, Is.GreaterThanOrEqualTo(0), "a birth within 600 ticks");
                long n0 = p.Emerged;
                app.Frame(0.02f);   // applies the events: no mother to bud from
                Assert.That(p.SlotUid[slot], Is.EqualTo(uid));
                Assert.That(p.FirstFrom[slot], Is.EqualTo(CreaturePopulation.FromGround));
                Assert.That(p.Emerged, Is.GreaterThan(n0));
                var pos = p.Pos[slot];
                Assert.That(pos.y, Is.LessThan(app.Layout.HeightAt(pos.x, pos.z)), "starts below the surface");
                Assert.That(app.Growth.RevealedAt(pos.x, pos.z), Is.True, "on ground already grown");
                for (int i = 0; i < 80; i++) app.Frame(0.05f);
                Assert.That(p.EmergeStart[slot], Is.LessThan(0f), "risen");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void FirstPerson_SendsNothingToTheKernel()
        {
            const ulong seed = 11;
            var g = GameSession.New(GameConfig.Campaign(seed));
            var app = Grown(g, 600);
            try
            {
                var views = new ViewStack();
                int s = Walker(app);
                app.Selection.Select(s, app.Pop.SlotUid[s]);
                Assert.That(FirstPersonFlow.Click(app, views, app.Pop.SlotUid[s]), Is.True);
                CampaignSpeed.Apply(app.Host, 8);
                app.Host.MaxStepMs = 1000f;
                for (int i = 0; i < 240; i++)
                {
                    app.Frame(0.05f); FirstPersonFlow.Frame(app, views, 0.05f);
                    app.FirstPerson.Look(3f, -1f);
                    if (i == 120 && views.Current.Kind == ViewKind.FirstPerson) FirstPersonFlow.Leave(app, views);
                }
                Assert.That(g.History.Count, Is.EqualTo(0), "no command");
                Assert.That(g.Decisions.Count, Is.EqualTo(0), "no decision answered");
                // the same life without the view: the same world, tick for tick
                var control = new SimHost(GameSession.New(GameConfig.Campaign(seed)));
                control.Advance(app.Host.Tick);
                Assert.That(control.Tick, Is.EqualTo(app.Host.Tick));
                Assert.That(control.W.Hash(), Is.EqualTo(app.Host.W.Hash()));
                Assert.That(control.Game.PowerMilli, Is.EqualTo(g.PowerMilli));
            }
            finally { app.Dispose(); }
        }
    }
}
