using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>V7 CPU frame time (visual update + render submission) at ~3000 creatures, overview and close. Uses only the public
    /// viewer API so the same file measures the V6 baseline. -executeMethod CellView.EditorTools.V7Perf.Run (env V7_TAG).</summary>
    public static class V7Perf
    {
        public static void Run()
        {
            int code = 0;
            var sb = new StringBuilder();
            try
            {
                string tag = Environment.GetEnvironmentVariable("V7_TAG") ?? "run";
                var app = ViewerApp.Create("M0-reference", 1);
                app.AdvanceTicks(240);
                var rt = new RenderTexture(960, 600, 24); var go = new GameObject("perf") { hideFlags = HideFlags.HideAndDontSave };
                var cam = go.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt;
                sb.AppendLine(tag + ": " + app.Host.W.Live + " creatures");
                foreach (var view in new[] { "overview", "close" })
                {
                    if (view == "overview") app.View.Overview(); else app.View.LookAt(new Vector3(app.Layout.Regions[RegionIdx(app, "Gut")].Center.x, 0f, app.Layout.Regions[RegionIdx(app, "Gut")].Center.y), 26f, 0f, 50f);
                    for (int i = 0; i < 20; i++) { app.UpdateVisuals(1f / 60f, 1f); app.Render(cam); cam.Render(); }
                    double vis = 0, ren = 0; int n = 120;
                    var sw = new Stopwatch();
                    for (int i = 0; i < n; i++)
                    {
                        sw.Restart(); app.UpdateVisuals(1f / 60f, 1f); sw.Stop(); vis += sw.Elapsed.TotalMilliseconds;
                        sw.Restart(); app.Render(cam); cam.Render(); sw.Stop(); ren += sw.Elapsed.TotalMilliseconds;
                    }
                    sb.AppendLine(string.Format(System.Globalization.CultureInfo.InvariantCulture, "  {0}: visual update {1:0.00} ms + render submit {2:0.00} ms = {3:0.00} ms per frame (culled {4}, particles {5})", view, vis / n, ren / n, (vis + ren) / n, app.Renderer.Culled, app.Renderer.EffectsDrawn));
                }
                cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(go); rt.Release(); app.Dispose();
            }
            catch (Exception e) { sb.AppendLine("FAILED " + e); code = 1; }
            File.WriteAllText(Path.Combine(ViewerCapture.OutDir, "v7", "perf_" + (Environment.GetEnvironmentVariable("V7_TAG") ?? "run") + ".txt"), sb.ToString());
            EditorApplication.Exit(code);
        }
        static int RegionIdx(ViewerApp a, string n) { for (int i = 0; i < a.Layout.Regions.Length; i++) if (a.Layout.Regions[i].Name == n) return i; return 0; }
    }
}
