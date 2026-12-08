using System;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;
using UnityEditor;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>V7 captures (out/viewer/v7/): the Life world through gestation and birth. Reads the kernel only.
    /// -executeMethod CellView.EditorTools.V7Capture.RunLife (env V7_PHASE selects a stage list, V7_DAYS overrides the days).</summary>
    public static class V7Capture
    {
        const int FW = 960, FH = 600;
        public static ViewerApp app; static Camera cam; static RenderTexture rt; static Texture2D tex;
        public static string Dir; static StringBuilder log = new StringBuilder();

        public static string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);

        /// <summary>L1-life uses scenario 8 (no birth). For captures only: slot the S09 birth scenario in as preset L2-birth
        /// (the lead adds the same preset to SimHost.ScenarioPresets at merge).</summary>
        public static void UseBirthPreset()
        {
            SimHost.ScenarioPresets[0] = new Cell.Sim.Scenarios.EvoPreset { Name = "L2-birth", Fixture = "life", Scenario = "9", Days = 60, Description = "Life with birth" };
        }

        public static void Begin(string sub)
        {
            Dir = Path.Combine(ViewerCapture.OutDir, "v7", sub); Directory.CreateDirectory(Dir);
            rt = new RenderTexture(FW, FH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
            var go = new GameObject("V7 cam") { hideFlags = HideFlags.HideAndDontSave };
            cam = go.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt;
            tex = new Texture2D(FW, FH, TextureFormat.RGB24, false);
            log.Clear();
        }
        public static void End(string name)
        {
            File.WriteAllText(Path.Combine(Dir, name), log.ToString());
            if (cam != null) { cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(cam.gameObject); }
            UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            app?.Dispose(); app = null;
        }
        public static void Log(string s) { log.AppendLine(s); Debug.Log("V7 " + s); }

        public static void Shot(string name, Vector3 at, float dist, float yaw, float pitch, float frames = 2)
        {
            for (int i = 0; i < frames; i++) app.UpdateVisuals(1f / 30f, 0f);
            app.View.LookAt(at, dist, yaw, pitch);
            app.Renderer.Fill(app.Pop, app.View.Eye, app.View.Forward, app.View.FieldOfView);
            app.Render(cam);
            cam.targetTexture = rt; cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, FW, FH), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(Dir, name + ".png"), tex.EncodeToPNG());
        }

        public static int RegionOf(string name) { for (int i = 0; i < app.Layout.Regions.Length; i++) if (app.Layout.Regions[i].Name == name) return i; return -1; }
        public static Vector3 CenterOf(string name)
        {
            int r = RegionOf(name); if (r < 0) return Vector3.zero;
            var c = app.Layout.Regions[r].Center; return new Vector3(c.x, app.Layout.HeightAt(c.x, c.y), c.y);
        }

        public static string Census()
        {
            var w = app.Host.W; var sb = new StringBuilder();
            sb.Append("tick ").Append(w.Tick).Append(" alive ").Append(app.Pop.ActiveCount).Append(" |");
            var cnt = new int[app.Layout.Regions.Length];
            for (int s = 0; s < w.High; s++) if (w.CAlive[s] != 0 && w.CPool[s] >= 0) cnt[w.CPool[s] / 3]++;
            for (int r = 0; r < cnt.Length; r++) if (cnt[r] > 0) sb.Append(' ').Append(app.Layout.Regions[r].Name).Append('=').Append(cnt[r]);
            return sb.ToString();
        }

        static ViewerApp Birth() { UseBirthPreset(); return ViewerApp.Create("L2-birth", 1); }


        // ------------------------------------------------------------------ placenta, birth and nursery
        /// <summary>Placenta and the nursery regions before birth, then the birth and the placenta withering (animation seconds).</summary>
        public static void RunBirth()
        {
            int code = 0;
            try
            {
                Begin("birth");
                app = Birth();
                app.AdvanceTicks(20 * 1440);
                Log("day 20 " + Census());
                var pl = CenterOf("EmbryoOuter");
                Shot("placenta_day20", pl, 34f, 0f, 50f);
                Shot("placenta_day20_top", pl, 30f, 0f, 80f);
                Shot("placenta_close", pl + new Vector3(0, 0, -6f), 12f, 0f, 35f);
                foreach (var n in new[] { "EmbryoInner", "EmbryoEctoderm", "EmbryoMesoderm", "EmbryoEndoderm" })
                    if (RegionOf(n) >= 0) Shot("nursery_" + n + "_day20", CenterOf(n), 24f, 0f, 50f);
                app.AdvanceTicks(40 * 1440 - 3 - app.Host.W.Tick);
                Log("before birth " + Census());
                Shot("placenta_day40_before", pl, 34f, 0f, 50f);
                // step through the birth tick and play the animation clock at x1 (one tick a second: nothing else moves much)
                app.Host.SpeedIndex = Array.IndexOf(SimHost.Speeds, 1f); app.Host.Paused = false;
                float t = 0f; int shot = 0; var marks = new[] { 0.3f, 1.5f, 3f, 5f, 8f, 12f, 18f };
                int guard = 0;
                while (shot < marks.Length && guard++ < 3000)
                {
                    app.Frame(1f / 30f); t += 1f / 30f;
                    if (app.Host.W.Tick >= 57600 && marks[shot] <= t - TimeBirth(ref birthT, t, app))
                    {
                        Shot("birth_t" + F(marks[shot], "0.0").Replace('.', '_'), pl, 34f, 0f, 50f, 0);
                        Log("birth +" + marks[shot] + "s withered " + app.Pop.Withered + " placenta wither " + F(app.Living.Organs.Shown[RegionOf("EmbryoOuter")].z) + " " + Census());
                        shot++;
                    }
                }
                Shot("placenta_after_overview", Vector3.zero + new Vector3(app.Layout.Bounds.center.x, 0, app.Layout.Bounds.center.y), 330f, 0f, 62f);
            }
            catch (Exception e) { Debug.LogError("V7 birth failed: " + e); code = 1; }
            try { End("birth_log.txt"); } catch { }
            EditorApplication.Exit(code);
        }
        static float birthT = -1f;
        static float TimeBirth(ref float bt, float t, ViewerApp a) { if (bt < 0f) bt = t; return bt; }

        public static void RunLife()
        {
            int code = 0;
            try
            {
                Begin("life");
                var sw = System.Diagnostics.Stopwatch.StartNew();
                app = (Environment.GetEnvironmentVariable("V7_BIRTH") == "0" ? ViewerApp.Create("L1-life", 1) : Birth());
                var days = (Environment.GetEnvironmentVariable("V7_DAYS") ?? "2,12,39,41").Split(',');
                foreach (var ds in days)
                {
                    int d = int.Parse(ds);
                    int target = d * 1440;
                    while (app.Host.W.Tick < target) app.AdvanceTicks(Math.Min(720, target - app.Host.W.Tick));
                    Log("day " + d + " t=" + F(sw.Elapsed.TotalSeconds, "0") + "s " + Census());
                    Shot("day" + d + "_overview", Vector3.zero + new Vector3(app.Layout.Bounds.center.x, 0, app.Layout.Bounds.center.y), 330f, 0f, 62f);
                    foreach (var n in new[] { "EmbryoOuter", "EmbryoInner", "EmbryoEctoderm", "EmbryoMesoderm", "EmbryoEndoderm", "Heart" })
                    {
                        if (RegionOf(n) < 0) continue;
                        Shot("day" + d + "_" + n, CenterOf(n), 30f, 0f, 45f);
                    }
                }
            }
            catch (Exception e) { Debug.LogError("V7 life failed: " + e); code = 1; }
            try { End("life_log.txt"); } catch { }
            EditorApplication.Exit(code);
        }
    }
}
