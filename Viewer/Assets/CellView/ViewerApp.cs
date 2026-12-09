using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.Rendering;

namespace CellView
{
    /// <summary>The whole viewer as a plain object that editor code and tests drive without Play mode:
    /// SimHost (kernel stepping) -> CreaturePopulation (visual state) -> CreatureRenderer + Landscape (drawing via one
    /// CommandBuffer on the camera). Simulation stepping and drawing are separate calls.</summary>
    public sealed class ViewerApp : IDisposable
    {
        public SimHost Host { get; private set; }
        public WorldLayout Layout { get; private set; }
        public Landscape Land { get; private set; }
        public CreaturePopulation Pop { get; private set; }
        /// <summary>Shared route network (V6 M3, M6): built once from the layout and the kernel connection graph.</summary>
        public RouteGraph Routes { get; private set; }
        public CreatureRenderer Renderer { get; private set; }
        public ObserverCamera View { get; private set; }
        public Terms Terms { get; } = new Terms();
        public Selection Selection { get; } = new Selection();
        /// <summary>U3: a creature's first-person view (FirstPerson.cs); while it drives the camera the ObserverCamera is left as it was.</summary>
        public FirstPersonView FirstPerson { get; } = new FirstPersonView();
        public LivingLandscape Living { get; private set; }
        /// <summary>Embryo growth: the body drawn as a speck that grows with its cells during gestation (Growth.cs).</summary>
        public EmbryoGrowth Growth { get; private set; }
        public CreatureOverlay Overlay { get; private set; }
        public Charts Charts { get; private set; }
        public Chronicle Chron => Host.Chron;
        /// <summary>Selected organ region (local compartment), -1 = none. A creature selection clears it and vice versa.</summary>
        public int SelectedRegion = -1;
        public readonly List<PanelLine> RegionLines = new List<PanelLine>();
        public readonly List<PanelLine> OrganismLines = new List<PanelLine>();
        public readonly TissueFacts RegionFacts = new TissueFacts();
        readonly float[] weightBuf;

        /// <summary>Wall time of the last visual update (Animate + Fill), milliseconds.</summary>
        public double LastVisualMs { get; private set; }
        /// <summary>Parts of the last visual update: embryo growth (U2: stages, labour, territory) and creature animation.</summary>
        public double LastGrowthMs { get; private set; }
        public double LastAnimateMs { get; private set; }
        public const uint LayoutSeed = 1;

        readonly CommandBuffer cb = new CommandBuffer { name = "CellView" };
        static readonly int BgId = Shader.PropertyToID("_CV_Bg");
        Camera attached;
        readonly Stopwatch sw = new Stopwatch();

        ViewerApp(int regions) { weightBuf = new float[regions]; }

        public static ViewerApp Create(string preset = "M0-reference", ulong seed = 1) => Create(new SimHost(preset, seed));

        /// <summary>A viewer on a game session (GAME_UI.md): the host steps it through GameSession.Step().</summary>
        public static ViewerApp CreateGame(Cell.Sim.Game.GameSession game) => Create(new SimHost(game));

        static ViewerApp Create(SimHost host)
        {
            var w = host.W;
            var app = new ViewerApp(w.Comps.Length);
            app.Host = host;
            app.Layout = new WorldLayout(w.Comps, w.Reg, LayoutSeed);
            app.Land = new Landscape(app.Layout);
            app.Living = new LivingLandscape(app.Layout);
            app.Growth = new EmbryoGrowth(app.Layout);
            app.Charts = new Charts();
            app.Routes = new RouteGraph(app.Layout);
            app.Renderer = new CreatureRenderer(w);
            app.Pop = app.NewPopulation(w);
            app.Overlay = new CreatureOverlay(w, host.Obs);
            app.Renderer.Overlay = app.Overlay;
            app.View = new ObserverCamera(app.Layout.Bounds);
            app.Pop.Sync();
            app.Living.Snap(app.Chron);
            app.Grow(0f);
            app.Growth.AfterAnimate(app.Pop, 0f);
            app.View.Area = app.Growth.Frame();
            if (app.View.Area != null) app.View.Overview();   // U2: a body growing in the womb: frame the part that exists
            app.Renderer.Fill(app.Pop, app.View.Eye);
            app.Living.Update(app.Chron, 0f, false);
            return app;
        }

        /// <summary>Restart with a preset and seed: a fresh kernel world; layout, landscape and creature meshes are kept (they
        /// depend only on the adult compartments and the type registry, the same for every preset).</summary>
        public void Restart(string preset, ulong seed) { Host.Build(preset, seed); Rebuild(); }

        /// <summary>True when a world has the same compartments as this viewer's layout (adult fixtures vs the Life world, which
        /// adds the embryo compartments): only then can <see cref="Restart"/> / <see cref="RestartGame"/> keep the layout.
        /// Otherwise the caller disposes this viewer and creates a new one.</summary>
        public bool SameLayout(Cell.Sim.World w)
        {
            var a = Host.W.Comps; var b = w.Comps;
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i].Id != b[i].Id) return false;
            return true;
        }

        /// <summary>Restart on a game session (new game, loaded save); same kept layout as <see cref="Restart"/>.</summary>
        public void RestartGame(Cell.Sim.Game.GameSession game) { Host.BuildGame(game); Rebuild(); }

        void Rebuild()
        {
            var mode = Overlay.Mode;
            var w = Host.W;
            Renderer.Rebind(w);
            Pop = NewPopulation(w);
            Overlay = new CreatureOverlay(w, Host.Obs) { Mode = mode };
            Renderer.Overlay = Overlay;
            Selection.Clear(); SelectedRegion = -1; RegionLines.Clear();
            FirstPerson.Stop(this);
            Pop.Sync();
            Living.Snap(Chron);
            Growth.Reset();
            Grow(0f);
            Growth.AfterAnimate(Pop, 0f);
            View.Area = Growth.Frame();
            if (View.Area != null) View.Overview();   // U2: a body growing in the womb: frame the part that exists
            Renderer.Fill(Pop, View.Eye, View.Forward, View.FieldOfView);   // F: culls what is off screen
            Living.Update(Chron, 0f, false);
            RefreshPanel();
        }

        CreaturePopulation NewPopulation(Cell.Sim.World w)
        {
            var p = new CreaturePopulation(Layout, w, Host.Obs, Routes);
            var pre = Host.PresetInfo;
            if (pre != null && pre.Evo != null) p.SpecRules = pre.Evo.SpecialistRules;     // EvoPreset.Evo.SpecialistRules
            Renderer.BodyMetrics(out p.BodyHeight, out p.FootOffset);
            return p;
        }

        /// <summary>Steps n ticks flat out (no time box) and snaps the visual state to the kernel (queue emptied, every creature
        /// at its home place in its kernel pool). No animation.</summary>
        public void AdvanceTicks(int n)
        {
            Host.Advance(n);
            SyncFromHost();
            Pop.Reconcile();
            Growth.Resync();   // U2: the ground and organ stages catch up with the kernel (no journeys were shown)
        }

        void SyncFromHost()
        {
            Pop.ApplyEvents(Host.FrameEvents);
            Selection.ApplyEvents(Host.FrameEvents);
            Host.FrameEvents.Clear();
            Pop.Sync();
        }

        /// <summary>One rendered frame: step the kernel at the current speed (time-boxed), sync, animate, fill instance buffers.</summary>
        public void Frame(float dt)
        {
            // single step (V6 P3): waits until the previous step's transitions have been shown, then steps one tick
            if (Host.StepPending && !Pop.Queue.TransitionsBusy(Pop.Time)) Host.StepSingle();
            bool forwarding = Host.FastForward != SimHost.Forward.None;
            int n = Host.Update(dt);
            SyncFromHost();
            if (forwarding && Host.FastForward == SimHost.Forward.None) { Pop.Reconcile(); Growth.Resync(); }   // fast-forward ended: snap to the kernel
            float tps = Host.Paused || Host.Dead || Host.WaitingForDecision ? 0f : (Host.IsMaxSpeed || Host.FastForward != SimHost.Forward.None ? n / Mathf.Max(dt, 1e-3f) : Host.SpeedTps);
            UpdateVisuals(dt, tps);
        }

        /// <summary>U2 embryo growth for this frame: organ stages and labour (cosmetic, Growth.cs).</summary>
        void Grow(float dt) => Growth.Update(Host.W, Chron, Living.Organs, Pop, dt);

        Vector3 setFocus; float setDist = -1f;
        /// <summary>U2: while the body grows and the player has not moved the camera since the overview, the overview follows
        /// the ground grown so far (eased, so the view widens with the body).</summary>
        void FrameGrowth(float dt, Rect? area)
        {
            View.Area = area;
            if (area == null || !View.Framing) { setDist = -1f; return; }
            if (setDist >= 0f && ((View.Focus - setFocus).sqrMagnitude > 1e-4f || Mathf.Abs(View.Distance - setDist) > 1e-3f)) { View.Framing = false; setDist = -1f; return; }   // moved by someone else (follow, glide)
            View.OverviewOf(area.Value, out var f, out var d);
            float k = dt <= 0f ? 1f : 1f - Mathf.Exp(-dt * 1.5f);
            View.Focus = Vector3.Lerp(View.Focus, f, k);
            View.Distance = Mathf.Exp(Mathf.Lerp(Mathf.Log(View.Distance), Mathf.Log(d), k));
            setFocus = View.Focus; setDist = View.Distance;
        }

        float afterDt; int afterFrame;
        /// <summary>Above this many ticks per second (x240 and the fastest step) some cosmetic upkeep runs every other frame.</summary>
        public const float ThinAboveTps = 100f;
        /// <summary>Wall time of the territory stamping (Growth.AfterAnimate) in the last visual update, milliseconds.</summary>
        public double LastAfterMs { get; private set; }

        /// <summary>Visual update only (cosmetic motion and instance buffers) for a given frame time and playback speed.</summary>
        public void UpdateVisuals(float dt, float ticksPerSecond)
        {
            sw.Restart();
            Grow(dt);
            double g0 = sw.Elapsed.TotalMilliseconds;
            Pop.Animate(dt, ticksPerSecond);
            double a0 = sw.Elapsed.TotalMilliseconds;
            // U3: at the fastest steps (presentation aggregated) the ground is stamped every other frame; the kernel gets the time
            afterDt += dt;
            if (ticksPerSecond <= ThinAboveTps || (++afterFrame & 1) == 0) { Growth.AfterAnimate(Pop, afterDt); afterDt = 0f; }
            LastAfterMs = sw.Elapsed.TotalMilliseconds - a0;
            FirstPerson.Update(this, dt);
            bool fp = FirstPerson.DrivesCamera;   // U3: the observer camera stays exactly as it was while a creature's eyes are used
            if (!fp) FrameGrowth(dt, Growth.Frame()); else View.Area = Growth.Frame();
            LastGrowthMs = g0 + sw.Elapsed.TotalMilliseconds - a0; LastAnimateMs = a0 - g0;
            if (!fp && Selection.Has && !Selection.Dead && Selection.Follow && Pop.Active[Selection.Slot] != 0)
                View.Focus = Vector3.Lerp(View.Focus, Pop.Pos[Selection.Slot], Mathf.Clamp01(dt * 4f));   // camera follows the selected creature
            Renderer.SelectedSlot = Selection.Has && !Selection.Dead && !FirstPerson.Active ? Selection.Slot : -1;
            if (FirstPerson.Active) Renderer.Fill(Pop, FirstPerson.CameraPos, FirstPerson.Forward, FirstPerson.FieldOfView);
            else Renderer.Fill(Pop, View.Eye, View.Forward, View.FieldOfView);   // F: culls what is off screen
            Living.Update(Chron, dt, ticksPerSecond > 0f);
            sw.Stop();
            LastVisualMs = sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>Selects the creature under a camera ray (or clears the selection when nothing is near). Returns the slot or -1.</summary>
        public int SelectAt(Ray ray)
        {
            int s = Renderer.Pick(ray, Pop);
            if (s >= 0) { Selection.Select(s, Pop.SlotUid[s]); SelectedRegion = -1; }
            else
            {
                Selection.Clear();
                SelectedRegion = RegionAt(ray);
            }
            RefreshPanel();
            return s;
        }

        /// <summary>The organ region under a camera ray: the ground point (marching the ray against the terrain height) or an
        /// organ face it passes near; the strongest region weight there. -1 for trunks, the void or nothing.</summary>
        public int RegionAt(Ray ray)
        {
            // faces first: they stand above the ground
            int bestFace = -2; float bestD = float.MaxValue;
            for (int f = 0; f < Living.FaceCount; f++)
            {
                int r = Living.FaceRegion[f];
                var c = Living.FacePosition(r, out float size);
                var oc = c - ray.origin; float along = Vector3.Dot(oc, ray.direction);
                if (along <= 0f) continue;
                float d = (oc - ray.direction * along).magnitude;
                if (d < size * 0.4f && along < bestD) { bestD = along; bestFace = r; }
            }
            if (bestFace >= 0) return bestFace;
            if (bestFace == -1) return -1;
            float t = 0f, step = 0.5f;
            Vector3 p = ray.origin;
            for (int i = 0; i < 4000; i++)
            {
                p = ray.origin + ray.direction * t;
                if (p.y <= Layout.HeightAt(p.x, p.z)) break;
                t += step; step = Mathf.Min(step * 1.02f, 3f);
            }
            var q = new Vector2(p.x, p.z);
            float sum = Layout.RegionWeights(q, weightBuf);
            if (sum <= 0.05f) return -1;
            int best = -1; float bw = 0f;
            for (int l = 0; l < weightBuf.Length; l++) if (weightBuf[l] > bw) { bw = weightBuf[l]; best = l; }
            return best >= 0 && !Layout.Regions[best].IsTrunk && Chron.DesignTotal[best] > 0 ? best : -1;
        }

        public void SelectRegion(int comp) { Selection.Clear(); SelectedRegion = comp; RefreshPanel(); }

        /// <summary>Rebuilds the selection, tissue and organism panel lines from the kernel (the creature panel keeps a corpse's last values).</summary>
        public void RefreshPanel()
        {
            Selection.Refresh(Host.W, Host.Obs, Terms, Pop);
            if (SelectedRegion >= 0) TissuePanel.Build(Host.W, Chron, Terms, SelectedRegion, RegionLines, RegionFacts);
            TissuePanel.Organism(Host.W, Chron, Terms, OrganismLines);
            Charts.Update(Chron);
        }

        /// <summary>Points the camera at a region (timeline jumps, region selection).</summary>
        public void LookAtRegion(int comp)
        {
            if (comp < 0 || comp >= Layout.Regions.Length) { View.Overview(); return; }
            var r = Layout.Regions[comp];
            var c = r.IsRim ? Layout.OutlinePoint(-Mathf.PI * 0.5f, 0.97f) : r.Center;
            View.LookAt(new Vector3(c.x, 0f, c.y - 4f), Mathf.Clamp(r.Radius * 2.4f, 26f, 100f), 0f, 55f);
        }

        /// <summary>Adds this viewer's draw command buffer to a camera (once).</summary>
        public void AttachTo(Camera cam)
        {
            if (attached == cam) return;
            DetachCamera();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Looks.Background;
            cam.AddCommandBuffer(CameraEvent.AfterForwardOpaque, cb);
            attached = cam;
        }

        public void DetachCamera()
        {
            if (attached != null) attached.RemoveCommandBuffer(CameraEvent.AfterForwardOpaque, cb);
            attached = null;
        }

        /// <summary>Places the camera from the observer state and records the draws for its next render.</summary>
        public void Render(Camera cam)
        {
            AttachTo(cam);
            View.Apply(cam, Layout);
            FirstPerson.Apply(cam, Layout);   // U3: a creature's eyes (blends from and back to the observer camera)
            var bg = cam.backgroundColor;
            Shader.SetGlobalVector(BgId, new Vector4(bg.r, bg.g, bg.b, 1f));   // the ground outside the body melts into the background
            Growth.Terr.Apply();                                                // and so does the body not grown yet (U2 territory)
            cb.Clear();
            Land.Draw(cb);
            Living.Draw(cb);
            Renderer.Draw(cb);
        }

        public void Dispose()
        {
            DetachCamera();
            cb.Release();
            Land?.Dispose();
            Living?.Dispose();
            Charts?.Dispose();
            Renderer?.Dispose();
            LivingLandscape.Neutral();
        }
    }
}
