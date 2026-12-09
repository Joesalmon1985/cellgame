using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Game;
using UnityEditor;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>U3 profile of a womb frame at about 2,600 creatures (gestation day 12, campaign seed 5 without challenges): the
    /// kernel tick alone, the host's per-tick work (chronicle, events), and the parts of a viewer frame (stepping, growth,
    /// animation, instance fill, render submission) at x15, x60 and the fastest step. Editor Mono, batchmode with graphics.
    /// -executeMethod CellView.EditorTools.U3Perf.Run (env U3_TAG) writes out/viewer/u3/perf_TAG.txt.</summary>
    public static class U3Perf
    {
        public static void Run()
        {
            int code = 0;
            var sb = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            string tag = Environment.GetEnvironmentVariable("U3_TAG") ?? "run";
            try
            {
                var g = GameSession.New(new GameConfig { Seed = 5, Challenges = false });
                var app = ViewerApp.CreateGame(g);
                var sw = Stopwatch.StartNew();
                app.AdvanceTicks(12 * Budget.TicksPerDay - app.Host.Tick);
                sb.AppendLine(string.Format(inv, "{0}: grown to day 12 in {1:0.0} s; {2} creatures", tag, sw.Elapsed.TotalSeconds, g.W.Live));
                for (int i = 0; i < 40; i++) app.UpdateVisuals(0.05f, 1f);

                // the kernel tick alone (session step, observer events cleared) and the host's tick (adds chronicle and event copies)
                int n = 300;
                sw.Restart();
                for (int i = 0; i < n; i++) { g.Step(); app.Host.Obs.ClearEvents(); }
                double kern = sw.Elapsed.TotalMilliseconds / n;
                sw.Restart();
                app.Host.Advance(n);
                double host = sw.Elapsed.TotalMilliseconds / n;
                app.Host.FrameEvents.Clear(); app.AdvanceTicks(0);
                sb.AppendLine(string.Format(inv, "  kernel GameSession.Step {0:0.000} ms/tick ({1:0} ticks/s); host tick (chronicle, events) {2:0.000} ms/tick ({3:0} ticks/s)", kern, 1000 / kern, host, 1000 / host));
                {
                    // the same world copied, with no observer attached (as cell-run steps it headless)
                    var bare = GameSession.Branch(new GameConfig { Seed = 5, Challenges = false }, Checkpoint.Load(Registry.Default, Checkpoint.Save(g.W)), new System.Collections.Generic.List<Challenge>());
                    for (int i = 0; i < 30; i++) bare.Step();
                    sw.Restart();
                    for (int i = 0; i < n; i++) bare.Step();
                    double b = sw.Elapsed.TotalMilliseconds / n;
                    sb.AppendLine(string.Format(inv, "  the same world without the observer: {0:0.000} ms/tick ({1:0} ticks/s)", b, 1000 / b));
                }

                var rt = new RenderTexture(1600, 900, 24); var go = new GameObject("perf") { hideFlags = HideFlags.HideAndDontSave };
                var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt;
                app.View.Overview();
                foreach (int step in new[] { 7, 8, CampaignSpeed.Max })
                {
                    CampaignSpeed.Apply(app.Host, step);
                    for (int i = 0; i < 10; i++) { app.Frame(0.05f); app.Render(cam); cam.Render(); }
                    double fr = 0, st = 0, vis = 0, gro = 0, ani = 0, ren = 0, aft = 0; long ticks = 0; int frames = 40;
                    var total = Stopwatch.StartNew(); var s2 = new Stopwatch();
                    float dt = 1f / 30f;
                    for (int i = 0; i < frames; i++)
                    {
                        s2.Restart(); app.Frame(dt); double f = s2.Elapsed.TotalMilliseconds;
                        st += app.Host.LastStepMs; vis += app.LastVisualMs; gro += app.LastGrowthMs; ani += app.LastAnimateMs; aft += app.LastAfterMs; ticks += app.Host.LastTicksStepped;
                        s2.Restart(); app.Render(cam); cam.Render(); ren += s2.Elapsed.TotalMilliseconds;
                        fr += f;
                        dt = (float)((f + s2.Elapsed.TotalMilliseconds) / 1000.0);
                    }
                    double secs = total.Elapsed.TotalSeconds;
                    sb.AppendLine(string.Format(inv, "  {0}: frame {1:0.0} ms = step {2:0.0} + visual {3:0.0} (growth {4:0.0} of which stamping {11:0.0}, animate {5:0.0}, fill+rest {6:0.0}) + other {7:0.0}, render submit {8:0.0} ms; {9:0} ticks/s, {10:0.0} frames/s",
                        CampaignSpeed.Label(step), (fr + ren) / frames, st / frames, vis / frames, gro / frames, ani / frames, (vis - gro - ani) / frames, (fr - st - vis) / frames, ren / frames, ticks / secs, frames / secs, aft / frames));
                }
                cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(go); rt.Release(); app.Dispose();
            }
            catch (Exception e) { sb.AppendLine("FAILED " + e); code = 1; }
            string dir = Path.Combine(ViewerCapture.OutDir, "u3"); Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "perf_" + tag + ".txt"), sb.ToString());
            EditorApplication.Exit(code);
        }
    }
}
