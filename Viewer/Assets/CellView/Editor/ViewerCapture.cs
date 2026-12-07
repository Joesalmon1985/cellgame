using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>Batchmode entry points: the one-object viewer scene, and the screenshot / figures run used by
    /// AgentScripts/viewer-check.ps1. Renders in edit mode: the viewer's CommandBuffer on a hidden camera, camera.Render()
    /// into a RenderTexture, ReadPixels, PNG.</summary>
    public static class ViewerCapture
    {
        public const string ScenePath = "Assets/CellView/Scenes/Viewer.unity";

        public static string RepoRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
        public static string OutDir => Path.Combine(RepoRoot, "out", "viewer");

        [MenuItem("CellView/Create viewer scene")]
        public static void CreateScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("CellView");
            go.AddComponent<ViewerBehaviour>();
            Directory.CreateDirectory(Path.GetDirectoryName(ScenePath));
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
            AssetDatabase.SaveAssets();
            UnityEngine.Debug.Log("CellView: scene written to " + ScenePath);
        }

        /// <summary>-executeMethod CellView.EditorTools.ViewerCapture.RunBatch: screenshots and figures to out/viewer/; exits 0 on PASS.</summary>
        public static void RunBatch()
        {
            int code = 1;
            try { code = Run(OutDir) ? 0 : 1; }
            catch (Exception e) { UnityEngine.Debug.LogError("CellView capture failed: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        /// <summary>-executeMethod CellView.EditorTools.ViewerCapture.PlaySmoke: opens the viewer scene and enters Play mode;
        /// <see cref="PlaySmokeRunner"/> (survives the domain reload) lets the MonoBehaviour run and exits. Exits 0 on PASS.</summary>
        public static void PlaySmoke()
        {
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetInt(PlaySmokeRunner.Key, 1);
            EditorApplication.EnterPlaymode();
        }

        [MenuItem("CellView/Capture screenshots to out-viewer")]
        public static void RunMenu() { Run(OutDir); }

        public static bool Run(string outDir)
        {
            Directory.CreateDirectory(outDir);
            var inv = CultureInfo.InvariantCulture;
            var fig = new StringBuilder();
            var fails = new StringBuilder();
            const int W = 1600, H = 1000;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "CellView capture" };
            var camGo = new GameObject("CellView capture camera") { hideFlags = HideFlags.HideAndDontSave };
            var cam = camGo.AddComponent<Camera>();
            cam.enabled = false;
            cam.targetTexture = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                fig.AppendLine("preset M0-reference seed 1");
                fig.AppendLine("graphics " + SystemInfo.graphicsDeviceType + " instancing " + SystemInfo.supportsInstancing);
                fig.AppendLine("terrain vertices " + app.Land.TerrainVertices + ", fluid vertices " + app.Land.FluidVertices + ", blob vertices " + app.Renderer.BlobMesh.vertexCount);
                fig.AppendLine("layout grid " + app.Layout.GridW + "x" + app.Layout.GridH + ", bounds " + app.Layout.Bounds);

                Settle(app, 90);
                Shot(app, cam, rt, tex, Path.Combine(outDir, "overview_t0000.png"), null, fig, fails);

                app.AdvanceTicks(120);
                Settle(app, 90);
                Shot(app, cam, rt, tex, Path.Combine(outDir, "overview_t0120.png"), null, fig, fails);

                var sw = Stopwatch.StartNew();
                app.AdvanceTicks(1440 - 120);
                sw.Stop();
                double tps = 1320 / sw.Elapsed.TotalSeconds;
                fig.AppendLine(string.Format(inv, "kernel stepping flat out in the editor: {0:0} ticks/s (1320 ticks in {1:0.00} s, observer attached, events drained)", tps, sw.Elapsed.TotalSeconds));

                // visual update cost at 15 ticks/s (cosmetic motion + instance buffers), mean over 120 frames
                Settle(app, 30);
                double sum = 0, max = 0;
                for (int i = 0; i < 120; i++) { app.UpdateVisuals(1f / 30f, 15f); sum += app.LastVisualMs; max = Math.Max(max, app.LastVisualMs); }
                fig.AppendLine(string.Format(inv, "visual update (Animate + Fill): mean {0:0.00} ms, max {1:0.00} ms per frame", sum / 120, max));

                var w = app.Host.W;
                fig.AppendLine("tick " + w.Tick + " (" + app.Host.ClockText() + "), live " + w.Live + ", organism " + (w.OrganismDead ? "DEAD (" + w.DeathCause + ")" : "alive"));
                fig.AppendLine("instances drawn " + app.Renderer.InstancesDrawn + " in " + app.Renderer.BatchesUsed + " batches; population active " + app.Pop.ActiveCount);
                fig.AppendLine("pool changes at last sync " + app.Pop.PoolChangesLastSync);
                if (app.Renderer.InstancesDrawn != w.Live) fails.AppendLine("instances drawn " + app.Renderer.InstancesDrawn + " != World.Live " + w.Live);
                if (app.Host.Sim.Days.Count > 0) fig.AppendLine("day 1 hash " + app.Host.Sim.Days[0].Hash.ToString("x16"));
                // blobs by area kind
                int[] byKind = new int[3]; int trunk = 0;
                for (int s = 0; s < app.Pop.Cap; s++)
                {
                    if (app.Pop.Active[s] == 0) continue;
                    int pool = app.Pop.SlotPool[s]; byKind[pool % 3]++;
                    if (app.Layout.Regions[pool / 3].IsTrunk) trunk++;
                }
                fig.AppendLine("creatures by area: blood " + byKind[0] + " (trunks " + trunk + "), tissue " + byKind[1] + ", exterior " + byKind[2]);

                Shot(app, cam, rt, tex, Path.Combine(outDir, "overview_t1440.png"), null, fig, fails);
                var heart = Find(app, "Heart"); var lung = Find(app, "Lung");
                var mid = (heart + lung) * 0.5f;
                Shot(app, cam, rt, tex, Path.Combine(outDir, "mid_t1440.png"), v => v.LookAt(new Vector3(mid.x, 0, mid.y - 8f), 95f, 0f, 52f), fig, fails);
                var gut = Find(app, "Gut");
                Shot(app, cam, rt, tex, Path.Combine(outDir, "close_t1440.png"), v => v.LookAt(new Vector3(gut.x + 4f, 0, gut.y - 6f), 34f, 20f, 42f), fig, fails);
            }
            finally
            {
                app.Dispose();
                cam.targetTexture = null;
                UnityEngine.Object.DestroyImmediate(camGo);
                UnityEngine.Object.DestroyImmediate(tex);
                rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            }
            bool ok = fails.Length == 0;
            fig.AppendLine(ok ? "CAPTURE PASS" : "CAPTURE FAIL:\n" + fails);
            File.WriteAllText(Path.Combine(outDir, "figures.txt"), fig.ToString());
            UnityEngine.Debug.Log("CellView capture figures:\n" + fig);
            return ok;
        }

        static Vector2 Find(ViewerApp app, string name)
        {
            foreach (var r in app.Layout.Regions) if (r.Name == name) return r.Center;
            return app.Layout.BodyCenter;
        }

        static void Settle(ViewerApp app, int frames)
        {
            for (int i = 0; i < frames; i++) app.UpdateVisuals(1f / 30f, 15f);
        }

        static void Shot(ViewerApp app, Camera cam, RenderTexture rt, Texture2D tex, string path, Action<ObserverCamera> place, StringBuilder fig, StringBuilder fails)
        {
            app.View.Overview();
            place?.Invoke(app.View);
            app.Render(cam);
            cam.targetTexture = rt;
            cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            // simple image statistics so a black or uniform frame fails without anyone looking
            var px = tex.GetPixels32();
            double sum = 0, sum2 = 0; int reddish = 0;
            for (int i = 0; i < px.Length; i += 7)
            {
                double l = (0.2126 * px[i].r + 0.7152 * px[i].g + 0.0722 * px[i].b) / 255.0;
                sum += l; sum2 += l * l;
                if (px[i].r > px[i].g + 25 && px[i].r > 60) reddish++;
            }
            int n = (px.Length + 6) / 7;
            double mean = sum / n, sd = Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
            double redFrac = reddish / (double)n;
            fig.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}: mean luminance {1:0.000}, sd {2:0.000}, red-dominant pixels {3:0.0}%", Path.GetFileName(path), mean, sd, redFrac * 100));
            if (mean < 0.03 || sd < 0.02) fails.AppendLine(Path.GetFileName(path) + " looks blank (mean " + mean.ToString("0.000") + ", sd " + sd.ToString("0.000") + ")");
        }
    }

    /// <summary>Play-mode smoke check driven from editor updates; armed by <see cref="ViewerCapture.PlaySmoke"/> through SessionState
    /// so it survives the domain reload on entering Play mode. Runs 150 frames at 60 ticks/s, then checks stepping and instance count.</summary>
    [InitializeOnLoad]
    public static class PlaySmokeRunner
    {
        public const string Key = "CellView.PlaySmoke";
        static int frames;

        static PlaySmokeRunner()
        {
            if (SessionState.GetInt(Key, 0) == 1) EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { if (++frames > 20000) Finish(false, "never entered play mode"); return; }
            var vb = UnityEngine.Object.FindAnyObjectByType<ViewerBehaviour>();
            if (vb == null || vb.App == null) { if (++frames > 2000) Finish(false, "no ViewerBehaviour/App"); return; }
            if (frames < 1000) { frames = 1000; vb.App.Host.SpeedIndex = Array.IndexOf(SimHost.Speeds, 60); }
            if (++frames < 1150) return;
            var app = vb.App; var w = app.Host.W;
            bool ok = w.Tick > 0 && app.Renderer.InstancesDrawn == w.Live && Camera.allCamerasCount > 0;
            Finish(ok, "play mode: 150 frames, tick " + w.Tick + ", live " + w.Live + ", instances " + app.Renderer.InstancesDrawn + ", cameras " + Camera.allCamerasCount + ", last frame visual " + app.LastVisualMs.ToString("0.00") + " ms");
        }

        static void Finish(bool ok, string msg)
        {
            EditorApplication.update -= Tick;
            SessionState.SetInt(Key, 0);
            Directory.CreateDirectory(ViewerCapture.OutDir);
            File.WriteAllText(Path.Combine(ViewerCapture.OutDir, "playmode.txt"), msg + (ok ? "\nPLAYMODE PASS\n" : "\nPLAYMODE FAIL\n"));
            UnityEngine.Debug.Log("CellView " + msg);
            EditorApplication.Exit(ok ? 0 : 1);
        }
    }
}
