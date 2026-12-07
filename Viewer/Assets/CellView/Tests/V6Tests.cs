using System;
using System.Collections.Generic;
using Cell.Sim;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>V6 phase 1: playback clock, animation-event queue, grounded movement and the relocation hierarchy.</summary>
    public class V6Tests
    {
        static ViewerApp app;

        [OneTimeSetUp] public void Up() { app = ViewerApp.Create("M0-reference", 1); app.AdvanceTicks(1440); }
        [OneTimeTearDown] public void Down() { app?.Dispose(); app = null; }

        static void Frames(int n, float dt) { for (int i = 0; i < n; i++) app.Frame(dt); }

        static void SetSpeed(float tps)
        {
            int i = Array.IndexOf(SimHost.Speeds, tps);
            Assert.GreaterOrEqual(i, 0, "speed x" + tps + " in the table");
            app.Host.SpeedIndex = i; app.Host.Paused = false;
        }

        [Test]
        public void SpeedTable_GivesStatedIntervals()
        {
            float[] want = { 0.05f, 0.1f, 0.25f, 0.5f, 1f };
            foreach (var s in want) Assert.GreaterOrEqual(Array.IndexOf(Playback.Speeds, s), 0, "x" + s);
            Assert.AreEqual(0.25f, Playback.Speeds[Playback.DefaultIndex], "start speed x0.25");
            Assert.Less(Playback.Speeds[Playback.DefaultIndex + 2], 2f, "x1 is within two keys of the start");
            Assert.AreEqual(20f, Playback.Interval(0.05f), 1e-3f);
            Assert.AreEqual(4f, Playback.Interval(0.25f), 1e-4f);
            // the host steps exactly one tick per interval at every slow speed
            foreach (var s in want)
            {
                var h = new SimHost("M0-reference", 1) { SpeedIndex = Array.IndexOf(SimHost.Speeds, s) };
                float interval = 1f / s;
                int steps = Mathf.RoundToInt(interval / 0.05f), ticks = 0, firstAt = -1;
                for (int k = 1; k <= steps * 2; k++) { int n = h.Update(0.05f); if (n > 0 && firstAt < 0) firstAt = k; ticks += n; }
                Assert.AreEqual(2, ticks, "two intervals at x" + s);
                Assert.AreEqual(steps, firstAt, 1, "first tick after one interval at x" + s);
            }
        }

        [Test]
        public void AnimationClock_IsIndependentOfSimulationSpeed()
        {
            var p = app.Pop;
            SetSpeed(0.05f);
            float t0 = p.Time; Frames(30, 1f / 30f); float slow = p.Time - t0;
            SetSpeed(60f);
            t0 = p.Time; Frames(30, 1f / 30f); float fast = p.Time - t0;
            Assert.AreEqual(1f, slow, 1e-4f, "one real second at x0.05");
            Assert.AreEqual(slow, fast, 1e-4f, "idle phase advances equally at x0.05 and x60");
            // a gesture at slow speed lasts across the interval but is capped; a stationary creature's gait does not advance
            Assert.LessOrEqual(Playback.ActionSeconds(1.1f, 0.05f), Playback.MaxActionSeconds);
            Assert.Greater(Playback.ActionSeconds(1.1f, 0.25f), Playback.ActionSeconds(1.1f, 4f));
            app.Host.Paused = true;
            Frames(60, 1f / 30f);
            int still = -1;
            for (int s = 0; s < p.Cap && still < 0; s++) if (p.Active[s] != 0 && !p.Travelling(s) && p.At[s].Kind == PlaceKind.Point && p.SlotPool[s] % 3 == 1) still = s;
            Assert.GreaterOrEqual(still, 0);
            float g0 = p.GaitPhase[still]; Frames(30, 1f / 30f);
            Assert.AreEqual(g0, p.GaitPhase[still], 1e-5f, "no stepping in place");
        }

        [Test]
        public void SingleStep_WaitsForTheStepsTransitions()
        {
            var h = app.Host; var q = app.Pop.Queue;
            h.Paused = true; SetSpeed(0.25f); h.Paused = true;
            Frames(200, 1f / 30f);                       // drain anything still playing
            Assert.IsFalse(q.TransitionsBusy(app.Pop.Time));
            int t0 = h.Tick;
            h.RequestStep(); app.Frame(1f / 30f);
            Assert.AreEqual(t0 + 1, h.Tick, "first step at once");
            Assert.IsTrue(q.TransitionsBusy(app.Pop.Time), "a tick of an adult body relocates hundreds of riders");
            h.RequestStep(); app.Frame(1f / 30f);
            Assert.AreEqual(t0 + 1, h.Tick, "the second step waits while the first one's transitions play");
            int frames = 0;
            while (h.Tick == t0 + 1 && frames < 400) { app.Frame(1f / 30f); frames++; }
            Assert.AreEqual(t0 + 2, h.Tick, "the waiting step runs once they finished");
            Assert.Less(frames / 30f, Playback.MaxMoveSeconds + 2.5f, "waited no longer than the longest transition");
            Assert.IsTrue(h.Paused);
        }

        [Test]
        public void Queue_StaysBounded_AndShownSetEqualsKernel_AfterMaxSpeedBurst()
        {
            var h = app.Host; var p = app.Pop;
            h.SpeedIndex = SimHost.Speeds.Length - 1; h.Paused = false;
            long u0 = p.SnapCounts[(int)SnapCause.Unexplained];
            Frames(90, 1f / 60f);
            h.Paused = true;
            app.Frame(1f / 60f);
            var w = h.W;
            Assert.AreEqual(w.Live, p.ActiveCount);
            for (int s = 0; s < p.Cap; s++)
            {
                bool alive = s < w.High && w.CAlive[s] != 0;
                Assert.AreEqual(alive ? 1 : 0, p.Active[s], "slot " + s);
                if (alive) { Assert.AreEqual(h.Obs.Uid[s], p.SlotUid[s]); Assert.AreEqual(w.CPool[s], p.SlotPool[s]); }
            }
            Assert.Less(p.Queue.HighWater, 3 * Mathf.Max(w.Live, 1), "queue high-water mark (bounded by one entry per kind per creature)");
            Assert.LessOrEqual(p.Queue.Pending, AnimQueue.KindCount * p.Cap);
            Assert.AreEqual(u0, p.SnapCounts[(int)SnapCause.Unexplained], "no unexplained jump at max speed (largest " + p.MaxUnexplained + ")");
            // reconcile at any moment leaves nothing behind
            p.Reconcile();
            Assert.AreEqual(0, p.Queue.Pending);
            for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0) { Assert.IsFalse(p.Travelling(s)); Assert.AreEqual(p.SlotPool[s], p.DispPool[s]); }
        }

        [Test]
        public void Routes_ExistForEveryKernelConnection_AndStayInChannelsOrTheirOwnOrgans()
        {
            var g = app.Routes; var L = app.Layout; var w = app.Host.W;
            int art = g.ArterialLocal, ven = g.VenousLocal, lung = g.LungLocal;
            Assert.GreaterOrEqual(art, 0); Assert.GreaterOrEqual(ven, 0); Assert.GreaterOrEqual(lung, 0);
            // the kernel's moves (Engine.NextBloodPool, up to 4 hops a tick; WaterMarrow): every pair seen in the investigation
            var pairs = new List<(int, int)> { (3 * ven, 3 * lung), (3 * lung, 3 * art) };
            int marrow = -1;
            for (int c = 0; c < w.Comps.Length; c++)
            {
                if (w.Comps[c].Name == "Marrow") marrow = c;
                if (w.Comps[c].Kind != CompKind.Systemic) continue;
                pairs.Add((3 * art, 3 * c)); pairs.Add((3 * c, 3 * ven)); pairs.Add((3 * c, 3 * lung));
            }
            if (marrow >= 0) pairs.Add((3 * marrow + 1, 3 * marrow));
            var weights = new float[L.Regions.Length];
            var bad = new List<string>();
            int heart = -1; foreach (var r in L.Regions) if (r.Name == "Heart") heart = r.Local;
            foreach (var (a, b) in pairs)
            {
                var cr = g.Cached(a, b);
                if (cr == null) { bad.Add("no cached route " + Name(a) + " > " + Name(b)); continue; }
                Assert.Greater(cr.Length, 0.5f);
                var allowed = new HashSet<int> { a / 3, b / 3, heart };
                foreach (int pool in cr.PoolPath) allowed.Add(pool / 3);
                foreach (var leg in cr.Legs)
                    for (float d = 0f; d <= leg.Len; d += 0.5f)
                    {
                        var pt = leg.At(d, out _);
                        if (L.FluidKindAt(pt.x, pt.y) != 0) continue;
                        float sum = L.RegionWeights(pt, weights);
                        int best = -1; float bw = 0.25f;
                        for (int l = 0; l < weights.Length; l++) if (weights[l] > bw) { bw = weights[l]; best = l; }
                        if (best >= 0 && !allowed.Contains(best)) { bad.Add(Name(a) + " > " + Name(b) + " crosses " + L.Regions[best].Name + " at " + pt); break; }
                    }
            }
            Assert.IsEmpty(bad, string.Join("\n", bad));

            string Name(int pool) => L.Regions[pool / 3].Name + "." + "BTE"[pool % 3];
        }

        [Test]
        public void Movement_FeetOnGround_SwimmersInFluid_FixedCellsStay_NoUnexplainedJumps()
        {
            var p = app.Pop; var L = app.Layout;
            app.AdvanceTicks(1);
            // fixed tissue cells: remember anchors
            var anchor = new Dictionary<long, (Vector3 pos, int pool, short type)>();
            for (int s = 0; s < p.Cap; s++)
                if (p.Active[s] != 0 && p.SlotPool[s] % 3 == 1 && !L.Regions[p.SlotPool[s] / 3].IsTrunk) anchor[p.SlotUid[s]] = (p.Pos[s], p.SlotPool[s], p.SlotType[s]);
            long u0 = p.SnapCounts[(int)SnapCause.Unexplained];
            int walkSamples = 0, swimSamples = 0; float worstFoot = 0f, worstSwim = float.NegativeInfinity;
            foreach (var (tps, frames) in new[] { (0.25f, 300), (1f, 300), (15f, 120), (60f, 120) })
            {
                SetSpeed(tps);
                for (int f = 0; f < frames; f++)
                {
                    app.Frame(1f / 30f);
                    for (int s = 0; s < p.Cap; s++)
                    {
                        if (p.Active[s] == 0 || p.DisStart[s] >= 0f) continue;
                        var q = p.Pos[s];
                        float ground = L.HeightAt(q.x, q.z);
                        if (p.Swimming[s] == 0)
                        {
                            if (!p.Travelling(s)) continue;
                            float want = ground - p.FootOffset[p.SlotType[s]] * Mathf.Max(p.Grow[s], 0.3f);
                            worstFoot = Mathf.Max(worstFoot, Mathf.Abs(q.y - want)); walkSamples++;
                        }
                        else
                        {
                            float surf = L.FluidAt(q.x, q.z);
                            float above = q.y - surf;           // origin (feet) below the surface: partly submerged
                            worstSwim = Mathf.Max(worstSwim, above); swimSamples++;
                            Assert.GreaterOrEqual(q.y, ground, "swimmer below the channel floor");
                        }
                    }
                }
            }
            Assert.Greater(walkSamples, 0, "some creature walked on the ground");
            Assert.Less(worstFoot, 0.02f, "feet on the terrain");
            Assert.Greater(swimSamples, 1000);
            Assert.Less(worstSwim, 0f, "swimmers ride in the fluid, not on top of it");
            Assert.AreEqual(u0, p.SnapCounts[(int)SnapCause.Unexplained], "unexplained jumps (largest " + p.MaxUnexplained + " at slot " + p.LastUnexplainedSlot + ")");
            Assert.Greater(p.RelocCounts[(int)RelocKind.Channel], 0);
            Assert.Greater(p.RelocCounts[(int)RelocKind.Migrate], 0);
            // fixed tissue cells did not move without a pool change or a new type
            app.Host.Paused = true;
            Frames(150, 1f / 30f);
            int checkedCells = 0;
            for (int s = 0; s < p.Cap; s++)
            {
                if (p.Active[s] == 0 || !anchor.TryGetValue(p.SlotUid[s], out var a)) continue;
                if (a.pool != p.SlotPool[s] || a.type != p.SlotType[s] || p.Travelling(s)) continue;
                var d = p.Pos[s] - a.pos; d.y = 0f;
                Assert.Less(d.magnitude, 1e-3f, "tissue cell " + p.SlotUid[s] + " left its anchor");
                checkedCells++;
            }
            Assert.Greater(checkedCells, 300, "enough organ tissue cells checked");
        }
    }
}
