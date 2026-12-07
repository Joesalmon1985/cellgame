using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CellView.EditorTools
{
    /// <summary>V6 phase 3 captures (out/viewer/v6/final/): organ gallery and overview with the kernel values driving each organ,
    /// heart and lung sequences against PumpWorkPrev / BreathWorkPrev, the fat mound full and empty and the heart before and at
    /// failure in the lethal free-rider run, frame folders for a one-minute tour and a free-rider video, and frame-time figures
    /// with and without the phase-3 detail levels. -executeMethod CellView.EditorTools.V6FinalCapture.RunBatch.</summary>
    public static class V6FinalCapture
    {
        const int FW = 640, FH = 400;
        static ViewerApp app; static Camera cam; static RenderTexture rt; static Texture2D tex;
        static string dir; static StringBuilder fig, fails;

        public static void RunBatch()
        {
            int code = 1;
            try { code = Run(Path.Combine(ViewerCapture.OutDir, "v6", "final")) ? 0 : 1; }
            catch (Exception e) { Debug.LogError("CellView V6 final capture failed: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("CellView/V6 final capture to out-viewer-v6-final")]
        public static void RunMenu() { Run(Path.Combine(ViewerCapture.OutDir, "v6", "final")); }

        static string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);

        public static bool Run(string outDir)
        {
            dir = outDir; Directory.CreateDirectory(dir);
            fig = new StringBuilder(); fails = new StringBuilder();
            rt = new RenderTexture(FW, FH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "CellView V6 final" };
            var go = new GameObject("CellView V6 final camera") { hideFlags = HideFlags.HideAndDontSave };
            cam = go.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt;
            tex = new Texture2D(FW, FH, TextureFormat.RGB24, false);
            try { Healthy(); Tour(); FreeRider(); }
            finally
            {
                app?.Dispose(); app = null;
                cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            }
            bool ok = fails.Length == 0;
            fig.AppendLine(ok ? "V6 FINAL CAPTURE PASS" : "V6 FINAL CAPTURE FAIL:\n" + fails);
            File.WriteAllText(Path.Combine(dir, "final_figures.txt"), fig.ToString());
            Debug.Log("CellView V6 final figures:\n" + fig);
            return ok;
        }

        static void Open(string preset, int ticks) { app?.Dispose(); app = ViewerApp.Create(preset, 1); if (ticks > 0) app.AdvanceTicks(ticks); }
        static void Speed(float tps) { app.Host.SpeedIndex = Array.IndexOf(SimHost.Speeds, tps); app.Host.Paused = false; }
        static Region Reg(string name) => Array.Find(app.Layout.Regions, r => r.Name == name);
        static int RegIdx(string name) => Array.FindIndex(app.Layout.Regions, r => r.Name == name);
        static Vector3 Centre(string name) { var r = Reg(name); return new Vector3(r.Center.x, app.Layout.HeightAt(r.Center.x, r.Center.y), r.Center.y); }
        static float Dist(string name) => Mathf.Clamp(Reg(name).Radius * 2.4f, 26f, 75f);

        /// <summary>The kernel values driving one organ's activity now (OrganLife inputs and shown values).</summary>
        static string OrganFacts(int r)
        {
            var o = app.Living.Organs; var i = o.Last[r]; var s = o.Shown[r]; var w = app.Host.W;
            string what;
            switch (o.Kind[r])
            {
                case OrganKind.Heart: what = "World.PumpWorkPrev " + i.Amount + " (reference " + i.AmountRef + "), heart muscle below half design ATP " + i.FiredA + "/" + i.Cells; break;
                case OrganKind.Lung: what = "World.BreathWorkPrev " + i.Amount + " (reference " + i.AmountRef + ")"; break;
                case OrganKind.Gut: what = "lumen glucose+AA+FA (PoolAmt, Gut.E) " + i.Amount + " (reference " + i.AmountRef + "), gut cells exporting this tick " + i.FiredA + "/" + i.Cells; break;
                case OrganKind.Brain: what = "neurons firing Connect/Signal this tick " + i.FiredA + "/" + i.Cells; break;
                case OrganKind.Liver: what = "liver cells this tick: storing glycogen " + i.FiredA + ", releasing " + i.FiredB + ", making urea " + i.FiredC + " of " + i.Cells; break;
                case OrganKind.Kidney: what = "tubule cells transporting this tick " + i.FiredA + "/" + i.Cells; break;
                case OrganKind.Fat: what = "total StoredFat " + i.Amount + " against design " + i.AmountRef; break;
                case OrganKind.Marrow: what = "births this tick " + i.Born + " (residents " + i.Cells + ")"; break;
                case OrganKind.Skin: what = "Sig.Damage in Skin.T " + i.Amount + " (breach level " + i.AmountRef + ")"; break;
                case OrganKind.Pancreas: what = "Sig.Insulin in Pancreas.B " + i.Amount + " (reference " + i.AmountRef + ")"; break;
                case OrganKind.Muscle: what = "World.WorkPrev (Move work) " + i.Amount + " (reference " + i.AmountRef + ")"; break;
                case OrganKind.Lymph: what = "residents " + i.Amount + " against design " + i.AmountRef; break;
                default: what = "-"; break;
            }
            return app.Layout.Regions[r].Name + " (" + o.Kind[r] + ", tick " + w.Tick + "): " + what + "; shown activity " + F(s.x) + " / " + F(s.y) + " / " + F(s.z);
        }

        static void Render(string path, Vector3 at, float dist, float yaw, float pitch, Texture2D sheet = null, int cx = 0, int cy = 0, bool overview = false)
        {
            if (overview) app.View.Overview(); else app.View.LookAt(at, dist, yaw, pitch);
            app.Renderer.Fill(app.Pop, app.View.Eye, app.View.Forward, app.View.FieldOfView);
            app.Render(cam);
            cam.targetTexture = rt; cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            if (sheet != null) sheet.ReadPixels(new Rect(0, 0, FW, FH), cx * FW, cy * FH);
            tex.ReadPixels(new Rect(0, 0, FW, FH), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            if (path != null) File.WriteAllBytes(path, tex.EncodeToPNG());
        }

        static void Still(string name, Vector3 at, float dist, float yaw, float pitch, bool overview = false)
        {
            app.UpdateVisuals(1f / 30f, 0f);
            Render(Path.Combine(dir, name), at, dist, yaw, pitch, null, 0, 0, overview);
        }

        /// <summary>A contact sheet (a thumbnail every `every` s) with a facts line per thumbnail.</summary>
        static void Seq(string name, float seconds, float every, Func<Vector3> focus, float dist, float yaw, float pitch, Func<string> note, string head)
        {
            int frames = Mathf.RoundToInt(seconds * 30f), step = Mathf.Max(1, Mathf.RoundToInt(every * 30f)), cols = 4;
            int thumbs = (frames + step - 1) / step, rows = (thumbs + cols - 1) / cols;
            var sheet = new Texture2D(FW * cols, FH * rows, TextureFormat.RGB24, false);
            var log = new StringBuilder(head + "\nframe, tick, facts\n");
            for (int i = 0; i < frames; i++)
            {
                app.Frame(1f / 30f);
                if (i % step != 0) continue;
                Render(null, focus(), dist, yaw, pitch, sheet, (i / step) % cols, rows - 1 - (i / step) / cols);
                log.AppendLine(i + ", " + app.Host.Tick + ", " + note());
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(dir, name + "_sheet.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            File.WriteAllText(Path.Combine(dir, name + ".txt"), log.ToString());
            fig.AppendLine(name + ": " + head + " (sheet " + name + "_sheet.png)");
        }

        // ------------------------------------------------------------ video frames (15 a second)
        static string vid; static int vframe;
        static void VideoStart(string name) { vid = Path.Combine(dir, "video_" + name); Directory.CreateDirectory(vid); foreach (var f in Directory.GetFiles(vid, "*.png")) File.Delete(f); vframe = 0; }
        static void VideoPlay(float seconds, Func<Vector3> focus, float dist, float yaw, float pitch, bool overview = false)
        {
            int frames = Mathf.RoundToInt(seconds * 30f);
            for (int i = 0; i < frames; i++)
            {
                app.Frame(1f / 30f);
                if ((i & 1) == 0) Render(Path.Combine(vid, "f" + (vframe++).ToString("0000") + ".png"), focus(), dist, yaw, pitch, null, 0, 0, overview);
            }
        }

        // ------------------------------------------------------------ healthy body: performance, gallery, heart and lungs

        static void Healthy()
        {
            Open("M0-reference", 1440);
            var w = app.Host.W;
            // performance at adult population with effects on: CPU time per frame for the visual update (Animate + Fill +
            // landscape + faces, ViewerApp.UpdateVisuals) and the render submission (Camera.Render), at x1, close and overview,
            // without (before) and with (after) the phase-3 detail levels (view culling, particles only within near detail)
            Speed(1f);
            foreach (bool after in new[] { false, true })
            {
                app.Renderer.CullOffscreen = after; app.Pop.FxRange = after ? 55f : 70f;
                foreach (bool close in new[] { true, false })
                {
                    double vis = 0, ren = 0; int n = 60; var sw = new Stopwatch();
                    for (int i = 0; i < n; i++)
                    {
                        if (close) app.View.LookAt(Centre("Gut"), 26f, 0f, 40f); else app.View.Overview();
                        sw.Restart(); app.UpdateVisuals(1f / 30f, 1f); sw.Stop(); vis += sw.Elapsed.TotalMilliseconds;
                        sw.Restart(); app.Render(cam); cam.targetTexture = rt; cam.Render(); sw.Stop(); ren += sw.Elapsed.TotalMilliseconds;
                    }
                    fig.AppendLine("performance " + (after ? "after" : "before") + " (" + (close ? "close, gut at 26" : "overview") + "), " + w.Live + " creatures, x1: visual update " + F(vis / n) + " ms + render submit " + F(ren / n) + " ms = " + F((vis + ren) / n) + " ms per frame; culled " + app.Renderer.Culled + ", far detail " + app.Renderer.FaceSkipped + ", particles drawn " + app.Renderer.EffectsDrawn);
                }
            }
            app.Renderer.CullOffscreen = true; app.Pop.FxRange = 55f;
            for (int i = 0; i < 90; i++) app.Frame(1f / 30f);       // organ activity eased in

            // gallery: one frame per organ at a readable distance, the overview, and the values driving each organ
            var vals = new StringBuilder("Organ values at the gallery frames (kernel inputs to OrganLife, then the shown activity x / y / z)\n");
            for (int r = 0; r < app.Layout.Regions.Length; r++)
            {
                var reg = app.Layout.Regions[r];
                if (reg.IsTrunk || app.Living.Organs.Kind[r] == OrganKind.None) continue;
                var at = reg.IsRim ? new Vector3(app.Layout.OutlinePoint(-Mathf.PI * 0.5f, 1f).x, 0f, app.Layout.OutlinePoint(-Mathf.PI * 0.5f, 1f).y) : Centre(reg.Name);
                at.y = app.Layout.HeightAt(at.x, at.z);
                Still("organ_" + reg.Name + ".png", at, reg.IsRim ? 40f : Dist(reg.Name), 0f, 48f);
                vals.AppendLine(OrganFacts(r));
            }
            Still("overview.png", Vector3.zero, 0f, 0f, 0f, true);
            vals.AppendLine("overview.png at tick " + w.Tick);
            File.WriteAllText(Path.Combine(dir, "organ_values.txt"), vals.ToString());
            fig.AppendLine("gallery: organ_<Name>.png for " + (vals.ToString().Split('\n').Length - 3) + " organs, overview.png, organ_values.txt");

            int hi = RegIdx("Heart"), li = RegIdx("Lung");
            Speed(1f);
            Seq("heart_beat", 8f, 0.5f, () => Centre("Heart"), Dist("Heart"), 0f, 45f, () => OrganFacts(hi), "heart mound beat (amplitude from World.PumpWorkPrev against the highest seen, falter from heart-muscle ATP)");
            Seq("lung_breath", 10f, 0.5f, () => Centre("Lung"), Dist("Lung"), 0f, 45f, () => OrganFacts(li), "lung twins breathing (amplitude from World.BreathWorkPrev against the highest seen)");
        }

        // ------------------------------------------------------------ one-minute tour at x0.25

        static void Tour()
        {
            Open("M0-reference", 1440);
            var p = app.Pop; var o = app.Host.Obs;
            VideoStart("tour");
            Speed(0.25f);
            VideoPlay(6f, () => Vector3.zero, 0f, 0f, 0f, true);                                     // the whole body alive
            // a division: wait (unrendered) for a birth with a visible mother, then follow the daughter as she buds and walks home
            int d = -1;
            for (int i = 0; i < 30 * 240 && d < 0; i++)
            {
                app.Frame(1f / 30f);
                for (int s = 0; s < p.Cap && d < 0; s++) if (p.Active[s] != 0 && p.BudStart[s] >= 0f && p.BurstBorn[s] == 0 && o.ParentUid[s] >= 0) d = s;
            }
            if (d < 0) fails.AppendLine("tour: no division with a visible mother within 240 s");
            else
            {
                long du = p.SlotUid[d]; var start = p.Pos[d];
                VideoPlay(12f, () => { for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && p.SlotUid[s] == du) return p.Pos[s] + Vector3.up * 0.4f; return start; }, 5f, 25f, 30f);
                fig.AppendLine("tour: division and walk home of daughter uid " + du + " at tick " + app.Host.Tick);
            }
            Speed(1f);
            VideoPlay(6f, () => Centre("Brain"), 22f, 0f, 40f);                                       // neurons firing (sparks), brain folds pulsing
            VideoPlay(6f, () => Centre("Gut"), 32f, 0f, 45f);                                         // gut lining absorbing and exporting
            VideoPlay(6f, () => Centre("Heart"), 22f, 0f, 40f);                                       // heart muscle and mound beating
            foreach (var org in new[] { "Lung", "Liver", "Kidney", "Fat", "Marrow" })
                VideoPlay(3.5f, () => Centre(org), Dist(org), 0f, 48f);
            VideoPlay(3f, () => Vector3.zero, 0f, 0f, 0f, true);
            fig.AppendLine("tour: " + vframe + " frames at 15 fps (" + F(vframe / 15f, "0.0") + " s) in video_tour/");
        }

        // ------------------------------------------------------------ the lethal gut free-rider run

        static void FreeRider()
        {
            Open("E02-spec0", 1440);
            var w = app.Host.W;
            int fi = RegIdx("Fat"), hi = RegIdx("Heart");
            VideoStart("freerider");
            foreach (int day in new[] { 1, 8, 16 })
            {
                if (w.Tick < day * 1440) app.AdvanceTicks(day * 1440 - w.Tick);
                if (app.Host.Dead) { fails.AppendLine("free rider: body dead before day " + day); break; }
                app.Living.Snap(app.Chron);
                Speed(1f);
                for (int i = 0; i < 60; i++) app.Frame(1f / 30f);
                VideoPlay(4f, () => Centre("Gut"), 24f, 0f, 45f);
                VideoPlay(3f, () => Centre("Fat"), Dist("Fat"), 0f, 48f);
                VideoPlay(3f, () => Centre("Heart"), Dist("Heart"), 0f, 45f);
                fig.AppendLine("free rider day " + day + ": " + OrganFacts(fi) + " | " + OrganFacts(hi));
                if (day == 1) { Still("fat_high.png", Centre("Fat"), Dist("Fat"), 0f, 48f); Still("heart_before.png", Centre("Heart"), Dist("Heart"), 0f, 45f); fig.AppendLine("fat_high.png, heart_before.png: " + OrganFacts(fi) + " | " + OrganFacts(hi)); }
                if (day == 16) { Still("fat_low.png", Centre("Fat"), Dist("Fat"), 0f, 48f); fig.AppendLine("fat_low.png: " + OrganFacts(fi)); }
            }
            // the heart at failure: run on until the body dies, keeping the last frames
            int guard = 0;
            while (!app.Host.Dead && guard++ < 2000) app.AdvanceTicks(10);
            fig.AppendLine("free rider: body died at tick " + w.Tick + " (" + w.DeathCause + ")");
            for (int i = 0; i < 45; i++) app.UpdateVisuals(1f / 30f, 0f);
            Still("heart_failure.png", Centre("Heart"), Dist("Heart"), 0f, 45f);
            fig.AppendLine("heart_failure.png: " + OrganFacts(hi));
            VideoPlay(3f, () => Centre("Heart"), Dist("Heart"), 0f, 45f);
            fig.AppendLine("freerider video: " + vframe + " frames at 15 fps in video_freerider/");
        }
    }
}
