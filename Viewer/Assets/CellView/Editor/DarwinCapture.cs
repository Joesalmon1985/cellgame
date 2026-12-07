using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;
using UnityEditor;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>D-part capture (VIEWER.md, Agent D): the default Darwinian run, one lethal run and one mutation run, rendered
    /// with the lineage overlay at several days, with a text file per run giving for every frame the kernel's own lineage counts
    /// in the target tissue, the organism state and every organ's judged condition. Also organ faces in thriving and declining
    /// states, panels, timeline, legend and chart images, and performance figures. Output: out/viewer/darwin/.</summary>
    public static partial class ViewerCapture
    {
        struct DarwinRun { public string Label, Preset; public ulong Seed; public int[] Days; }

        static readonly DarwinRun[] DarwinRuns =
        {
            new DarwinRun { Label = "default", Preset = Experiments.DefaultPreset, Seed = (ulong)Experiments.DefaultSeed, Days = new[] { 0, 2, 4, 6, 8, 10, 14, 18, 21, 30 } },
            new DarwinRun { Label = "lethal", Preset = "E02-spec0", Seed = 1, Days = new[] { 0, 1, 3, 6, 10, 14, 17, 30 } },
            new DarwinRun { Label = "mutation", Preset = "E06-high", Seed = 1, Days = new[] { 0, 5, 15, 30, 50, 70, 85, 120 } },
            new DarwinRun { Label = "crowded", Preset = "E05-crowd500-single", Seed = 1, Days = new[] { 0, 1, 2, 3 } },
        };

        /// <summary>-executeMethod CellView.EditorTools.ViewerCapture.RunDarwinBatch: exits 0 on PASS.</summary>
        public static void RunDarwinBatch()
        {
            int code = 1;
            try { code = RunDarwin(Path.Combine(OutDir, "darwin")) ? 0 : 1; }
            catch (Exception e) { UnityEngine.Debug.LogError("CellView darwin capture failed: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("CellView/Capture Darwinian runs to out-viewer-darwin")]
        public static void RunDarwinMenu() { RunDarwin(Path.Combine(OutDir, "darwin")); }

        public static bool RunDarwin(string outDir)
        {
            if (Directory.Exists(outDir)) Directory.Delete(outDir, true);
            Directory.CreateDirectory(outDir);
            var fig = new StringBuilder(); var fails = new StringBuilder();
            const int W = 1600, H = 1000;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "CellView darwin" };
            var camGo = new GameObject("CellView darwin camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            ViewerApp app = null;
            try
            {
                foreach (var run in DarwinRuns)
                {
                    if (app == null) app = ViewerApp.Create(run.Preset, run.Seed); else app.Restart(run.Preset, run.Seed);
                    app.Overlay.Mode = OverlayMode.Lineage;
                    OneRun(app, run, cam, rt, tex, outDir, fig, fails);
                }
            }
            finally
            {
                app?.Dispose();
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(camGo); UnityEngine.Object.DestroyImmediate(tex);
                rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            }
            bool ok = fails.Length == 0;
            fig.AppendLine(ok ? "DARWIN CAPTURE PASS" : "DARWIN CAPTURE FAIL:\n" + fails);
            File.WriteAllText(Path.Combine(outDir, "darwin_figures.txt"), fig.ToString());
            UnityEngine.Debug.Log("CellView darwin capture:\n" + fig);
            return ok;
        }

        static int RegionOf(ViewerApp app, string name)
        {
            for (int c = 0; c < app.Layout.Regions.Length; c++) if (app.Layout.Regions[c].Name == name) return c;
            return -1;
        }

        static void OneRun(ViewerApp app, DarwinRun run, Camera cam, RenderTexture rt, Texture2D tex, string outDir, StringBuilder fig, StringBuilder fails)
        {
            var inv = CultureInfo.InvariantCulture;
            var txt = new StringBuilder();
            var w = app.Host.W; var ch = app.Chron;
            txt.AppendLine("run " + run.Label + ": preset " + run.Preset + ", seed " + run.Seed + " (" + Experiments.Title(run.Preset, false) + ")");
            txt.AppendLine("lineage counts below are counted here from the kernel (World.CAlive, CType, CLineage), not from the viewer's chronicle");
            int target = ch.TargetType, tcomp = ch.TargetComp;
            int gut = tcomp >= 0 ? tcomp : RegionOf(app, "Gut"), heart = RegionOf(app, "Heart");
            var sw = new Stopwatch();
            bool perfDone = run.Label != "default";
            bool deadShot = false;
            foreach (int day in run.Days)
            {
                int goal = day * SimHost.TicksPerDay;
                sw.Restart();
                while (w.Tick < goal && !w.OrganismDead) app.AdvanceTicks(Math.Min(60, goal - w.Tick));
                sw.Stop();
                bool last = day == run.Days[run.Days.Length - 1];
                if (w.OrganismDead && w.Tick < goal && deadShot && !last) continue;   // already captured the death frame
                if (w.OrganismDead) deadShot = true;
                Settle(app, 45);
                app.Living.Snap(ch);
                app.RefreshPanel();
                string tag = run.Label + "_d" + (w.Tick / SimHost.TicksPerDay).ToString("000") + (w.OrganismDead ? "_dead" : "");
                // kernel's own counts
                int l1 = 0, l2 = 0, l0 = 0, tot = 0;
                for (int i = 0; i < w.High; i++)
                    if (w.CAlive[i] != 0 && w.CType[i] == target) { tot++; int l = w.CLineage[i]; if (l == 1) l1++; else if (l == 2) l2++; else l0++; }
                txt.AppendLine();
                txt.AppendLine(string.Format(inv, "== frame {0}: tick {1} ({2}), stepping {3:0.0} s ==", tag, w.Tick, CreatureInspector.Clock(w.Tick), sw.Elapsed.TotalSeconds));
                txt.AppendLine("target tissue (" + (target >= 0 ? w.Reg.TypeById[target].Name : "-") + "): total " + tot + ", reference (green) " + l1 + ", variant (purple) " + l2 + ", other " + l0 + "; clones present " + ch.TargetClones.Count
                    + (ch.TargetMeanSpecialist.Count > 0 && ch.TargetMeanSpecialist[ch.Last] >= 0 ? ", mean specialist " + ch.TargetMeanSpecialist[ch.Last].ToString("0", inv) : ""));
                txt.AppendLine("organism: " + (w.OrganismDead ? "DEAD at tick " + w.DeathTick + " (" + w.DeathCause + ")" : "alive") + ", mood " + ch.OrganismFace.Mood + " (" + ch.OrganismWorst + ")"
                    + string.Format(inv, ", stored fat {0:0}% of start, arterial glucose {1:0}%, heart {2} permille, neurons {3} permille", ch.Fat0 > 0 ? 100.0 * ch.StoredFat[ch.Last] / ch.Fat0 : 0, ch.Glucose0 > 0 ? 100.0 * ch.ArtGlucose[ch.Last] / ch.Glucose0 : 0, ch.Organism.HeartPermille, ch.Organism.NeuronPermille));
                txt.AppendLine("organ conditions (residents / design, label, vitality, crowding, damage, face mood, worst need):");
                for (int c = 0; c < ch.NC; c++)
                {
                    if (ch.DesignTotal[c] <= 0) continue;
                    var R = ch.Regions[c]; var st = R.State;
                    txt.AppendLine(string.Format(inv, "  {0,-9} {1,4} / {2,-4} {3,-10} vit {4:0.00} crowd {5:0.00} dmg {6:0.00}  {7,-10} {8}",
                        w.Comps[c].Name, R.Residents, ch.DesignTotal[c], st.Label, st.Vitality, st.Crowding, st.Damage, st.Face.Mood, st.Face.Worst));
                }
                // pictures: target tissue close-up (lineage overlay) and the overview
                if (gut >= 0)
                {
                    var g = app.Layout.Regions[gut].Center;
                    Shot(app, cam, rt, tex, Path.Combine(outDir, tag + "_gut.png"), v => v.LookAt(new Vector3(g.x, 0, g.y - 3f), 36f, 0f, 58f), fig, fails);
                    if (run.Label == "mutation")
                    {
                        // spontaneous mutation keeps one lineage: the specialist gene overlay shows the clones' export gene
                        app.Overlay.Mode = OverlayMode.Specialist;
                        Shot(app, cam, rt, tex, Path.Combine(outDir, tag + "_gut_specialist.png"), v => v.LookAt(new Vector3(g.x, 0, g.y - 3f), 36f, 0f, 58f), fig, fails);
                        app.Overlay.Mode = OverlayMode.Lineage;
                    }
                }
                Shot(app, cam, rt, tex, Path.Combine(outDir, tag + "_overview.png"), null, fig, fails);
                txt.AppendLine("pictures: " + tag + "_gut.png, " + tag + "_overview.png");
                if (!perfDone && day >= 4)
                {
                    perfDone = true;
                    Performance(app, cam, fig);
                }
                if (w.OrganismDead && last) break;
            }
            // faces and landscape at the end of the run (declining) and panels
            FaceShots(app, run.Label + "_end", gut, heart, cam, rt, tex, outDir, fig, fails);
            app.Charts.Update(ch);
            File.WriteAllBytes(Path.Combine(outDir, run.Label + "_chart_lineage.png"), app.Charts.Lineage.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(outDir, run.Label + "_chart_populations.png"), app.Charts.Populations.EncodeToPNG());
            File.WriteAllBytes(Path.Combine(outDir, run.Label + "_chart_blood.png"), app.Charts.Blood.EncodeToPNG());
            var pan = new StringBuilder();
            app.RefreshPanel();
            pan.AppendLine("--- organism panel (biological names) ---"); pan.Append(CreatureInspector.ToText(app.OrganismLines));
            foreach (int c in new[] { gut, heart })
            {
                if (c < 0) continue;
                app.SelectRegion(c);
                pan.AppendLine("--- tissue panel: " + w.Comps[c].Name + " (biological names) ---"); pan.Append(CreatureInspector.ToText(app.RegionLines));
            }
            app.Terms.Alien = true; app.RefreshPanel();
            pan.AppendLine("--- tissue panel: " + (gut >= 0 ? w.Comps[gut].Name : "-") + " (alien-world names) ---"); pan.Append(CreatureInspector.ToText(app.RegionLines));
            pan.AppendLine("--- organism panel (alien-world names) ---"); pan.Append(CreatureInspector.ToText(app.OrganismLines));
            app.Terms.Alien = false; app.SelectedRegion = -1;
            File.WriteAllText(Path.Combine(outDir, run.Label + "_panels.txt"), pan.ToString());
            File.WriteAllText(Path.Combine(outDir, run.Label + "_timeline.txt"), "--- biological names ---\n" + ch.TimelineText(false) + "--- alien-world names ---\n" + ch.TimelineText(true));
            File.WriteAllText(Path.Combine(outDir, run.Label + "_frames.txt"), txt.ToString());
            fig.AppendLine(run.Label + ": " + run.Preset + " seed " + run.Seed + " ended at tick " + w.Tick + (w.OrganismDead ? " (dead: " + w.DeathCause + ")" : " (alive)") + ", timeline events " + ch.Events.Count);
            if (run.Label == "default")
            {
                // day-0 faces of the same organs for the thriving/declining comparison come from a fresh run of the same preset
                app.Restart(run.Preset, run.Seed);
                app.Overlay.Mode = OverlayMode.Lineage;
                Settle(app, 30); app.Living.Snap(app.Chron);
                FaceShots(app, run.Label + "_start", gut, heart, cam, rt, tex, outDir, fig, fails);
                LegendText(outDir);
            }
        }

        static void FaceShots(ViewerApp app, string tag, int gut, int heart, Camera cam, RenderTexture rt, Texture2D tex, string outDir, StringBuilder fig, StringBuilder fails)
        {
            foreach (int c in new[] { gut, heart, -1 })
            {
                if (c < -1) continue;
                var p = app.Living.FacePosition(c, out float size);
                string n = c < 0 ? "organism" : app.Layout.Regions[c].Name.ToLowerInvariant();
                Shot(app, cam, rt, tex, Path.Combine(outDir, tag + "_face_" + n + ".png"), v => v.LookAt(p - new Vector3(0f, 0f, size * 0.1f), size * 2.4f, 0f, 48f), fig, fails);
            }
        }

        static void LegendText(string outDir)
        {
            var sb = new StringBuilder();
            var list = new List<LegendEntry>();
            foreach (OverlayMode m in Enum.GetValues(typeof(OverlayMode)))
            {
                CreatureOverlay.Legend(m, list);
                sb.AppendLine("== " + CreatureOverlay.ModeNames[(int)m] + " / " + CreatureOverlay.ModeNamesAlien[(int)m] + " ==");
                foreach (var e in list) sb.AppendLine("  #" + ColorUtility.ToHtmlStringRGB(e.Color) + "  " + e.Bio + "  |  " + e.Alien);
            }
            File.WriteAllText(Path.Combine(outDir, "legend.txt"), sb.ToString());
        }

        /// <summary>Performance with the lineage overlay on: visual update cost, and ticks per second at the time-boxed maximum
        /// speed with every frame rendered (Frame + Render + camera render into the capture texture).</summary>
        static void Performance(ViewerApp app, Camera cam, StringBuilder fig)
        {
            var inv = CultureInfo.InvariantCulture;
            double sum = 0, max = 0;
            for (int i = 0; i < 120; i++) { app.UpdateVisuals(1f / 60f, 240f); sum += app.LastVisualMs; max = Math.Max(max, app.LastVisualMs); }
            fig.AppendLine(string.Format(inv, "performance at tick {0}, {1} creatures, lineage overlay on: visual update (Animate + Fill + landscape/faces) mean {2:0.00} ms, max {3:0.00} ms",
                app.Host.Tick, app.Host.W.Live, sum / 120, max));
            var h = app.Host;
            int speed = h.SpeedIndex; bool paused = h.Paused;
            h.SpeedIndex = SimHost.Speeds.Length - 1; h.Paused = false;
            app.View.Overview();
            long t0 = h.TotalTicksStepped;
            var sw = Stopwatch.StartNew();
            double renderMs = 0;
            const int frames = 120;
            var rs = new Stopwatch();
            for (int i = 0; i < frames && !h.Dead; i++)
            {
                app.Frame(1f / 60f);
                rs.Restart(); app.Render(cam); cam.Render(); rs.Stop(); renderMs += rs.Elapsed.TotalMilliseconds;
            }
            sw.Stop();
            long ticks = h.TotalTicksStepped - t0;
            double secs = sw.Elapsed.TotalSeconds;
            fig.AppendLine(string.Format(inv, "max speed with creatures drawn (step time box {0} ms): {1} ticks in {2} frames, {3:0.00} s wall: {4:0} ticks/s, {5:0.0} frames/s, render {6:0.0} ms per frame; a 30-day run (43,200 ticks) takes about {7:0} s at this rate",
                h.MaxStepMs, ticks, frames, secs, ticks / secs, frames / secs, renderMs / frames, 43200.0 / Math.Max(1.0, ticks / secs)));
            h.SpeedIndex = speed; h.Paused = paused;
        }
    }
}
