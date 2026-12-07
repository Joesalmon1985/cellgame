using System;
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
        public CreatureRenderer Renderer { get; private set; }
        public ObserverCamera View { get; private set; }
        public Terms Terms { get; } = new Terms();
        public Selection Selection { get; } = new Selection();

        /// <summary>Wall time of the last visual update (Animate + Fill), milliseconds.</summary>
        public double LastVisualMs { get; private set; }
        public const uint LayoutSeed = 1;

        readonly CommandBuffer cb = new CommandBuffer { name = "CellView" };
        Camera attached;
        readonly Stopwatch sw = new Stopwatch();

        public static ViewerApp Create(string preset = "M0-reference", ulong seed = 1)
        {
            var app = new ViewerApp();
            app.Host = new SimHost(preset, seed);
            var w = app.Host.W;
            app.Layout = new WorldLayout(w.Comps, w.Reg, LayoutSeed);
            app.Land = new Landscape(app.Layout);
            app.Pop = new CreaturePopulation(app.Layout, w, app.Host.Obs);
            app.Renderer = new CreatureRenderer(w);
            app.View = new ObserverCamera(app.Layout.Bounds);
            app.Pop.Sync();
            app.Renderer.Fill(app.Pop, app.View.Eye);
            return app;
        }

        /// <summary>Steps n ticks flat out (no time box) and brings the visual state in line. No animation.</summary>
        public void AdvanceTicks(int n)
        {
            Host.Advance(n);
            SyncFromHost();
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
            int n = Host.Update(dt);
            SyncFromHost();
            float tps = Host.Paused || Host.Dead ? 0f : (Host.IsMaxSpeed ? n / Mathf.Max(dt, 1e-3f) : Host.SpeedTps);
            UpdateVisuals(dt, tps);
        }

        /// <summary>Visual update only (cosmetic motion and instance buffers) for a given frame time and playback speed.</summary>
        public void UpdateVisuals(float dt, float ticksPerSecond)
        {
            sw.Restart();
            Pop.Animate(dt, ticksPerSecond);
            if (Selection.Has && !Selection.Dead && Selection.Follow && Pop.Active[Selection.Slot] != 0)
                View.Focus = Vector3.Lerp(View.Focus, Pop.Pos[Selection.Slot], Mathf.Clamp01(dt * 4f));   // camera follows the selected creature
            Renderer.SelectedSlot = Selection.Has && !Selection.Dead ? Selection.Slot : -1;
            Renderer.Fill(Pop, View.Eye);
            sw.Stop();
            LastVisualMs = sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>Selects the creature under a camera ray (or clears the selection when nothing is near). Returns the slot or -1.</summary>
        public int SelectAt(Ray ray)
        {
            int s = Renderer.Pick(ray, Pop);
            if (s >= 0) Selection.Select(s, Pop.SlotUid[s]); else Selection.Clear();
            RefreshPanel();
            return s;
        }

        /// <summary>Rebuilds the selection panel lines from the kernel (or keeps the corpse's last values).</summary>
        public void RefreshPanel() { Selection.Refresh(Host.W, Host.Obs, Terms); }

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
            cb.Clear();
            Land.Draw(cb);
            Renderer.Draw(cb);
        }

        public void Dispose()
        {
            DetachCamera();
            cb.Release();
            Land?.Dispose();
            Renderer?.Dispose();
        }
    }
}
