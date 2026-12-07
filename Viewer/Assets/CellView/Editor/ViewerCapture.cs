using System;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using Cell.Sim;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>Batchmode entry points: the one-object viewer scene, and the screenshot / figures run used by
    /// AgentScripts/viewer-check.ps1. Renders in edit mode: the viewer's CommandBuffer on a hidden camera, camera.Render()
    /// into a RenderTexture, ReadPixels, PNG.</summary>
    public static partial class ViewerCapture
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
                fig.AppendLine("terrain vertices " + app.Land.TerrainVertices + ", fluid vertices " + app.Land.FluidVertices + ", creature meshes " + app.Renderer.Meshes.Length);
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
                CreatureFigures(app, fig, fails);
                // organ close-ups: the camera looks at the organ's tissue creatures from a few creature-heights away
                foreach (var organ in new[] { "Gut", "Marrow", "Lung", "Brain", "Liver", "Skin" })
                {
                    var f = TissueFocus(app, organ);
                    Shot(app, cam, rt, tex, Path.Combine(outDir, "organ_" + organ.ToLowerInvariant() + ".png"), v => v.LookAt(f, 13f, 25f, 40f), fig, fails);
                }
                var ch = ChannelFocus(app, true);
                Shot(app, cam, rt, tex, Path.Combine(outDir, "channel_arterial.png"), v => v.LookAt(ch, 8f, 70f, 38f), fig, fails);
                var vch = ChannelFocus(app, false);
                Shot(app, cam, rt, tex, Path.Combine(outDir, "channel_venous.png"), v => v.LookAt(vch, 8f, 70f, 38f), fig, fails);
                LiveFrames(app, cam, rt, tex, outDir, fig, fails);
                Lineup(app, cam, rt, tex, outDir, fig, fails);
                Faces(app, cam, rt, tex, outDir, fig, fails);
                Panel(app, outDir, fig, fails);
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

        // ---------------- creature figures, line-up sheets and panel (Agent C) ----------------

        static void CreatureFigures(ViewerApp app, StringBuilder fig, StringBuilder fails)
        {
            var inv = CultureInfo.InvariantCulture;
            var w = app.Host.W; var r = app.Renderer;
 {
                var sa = new StringBuilder("running action animations at the last fill:");
                for (int k = 1; k < r.ActCounts.Length; k++) if (r.ActCounts[k] > 0) sa.Append(" " + (ActKind)k + " " + r.ActCounts[k] + ";");
                fig.AppendLine(sa.ToString());
            }
            fig.AppendLine("corpses drawn " + r.CorpsesDrawn + ", far-LOD instances " + r.FarDrawn + " (overview camera at last fill)");
            fig.AppendLine("moods (day-1 body): content " + r.MoodCounts[0] + ", uneasy " + r.MoodCounts[1] + ", distressed " + r.MoodCounts[2]);
            var sbn = new StringBuilder("worst need (comfort below 1):");
            for (int k = 1; k <= 6; k++) sbn.Append(" " + (Need)k + " " + r.WorstNeedCounts[k] + ";");
            fig.AppendLine(sbn.ToString() + " none " + r.WorstNeedCounts[0]);
            // mood by type
            var types = w.Reg.TypeById;
            var mt = new int[types.Length, 3];
            var worstBy = new int[types.Length, 7];
            for (int s = 0; s < w.High; s++)
            {
                if (w.CAlive[s] == 0) continue;
                var wb = Wellbeing.OfCell(w, s);
                mt[w.CType[s], (int)wb.Mood]++;
                if (wb.Mood != Mood.Content) worstBy[w.CType[s], (int)wb.Worst]++;
            }
            for (int t = 0; t < types.Length; t++)
            {
                if (types[t] == null || mt[t, 0] + mt[t, 1] + mt[t, 2] == 0) continue;
                var line = new StringBuilder("  " + types[t].Name + ": content " + mt[t, 0] + ", uneasy " + mt[t, 1] + ", distressed " + mt[t, 2]);
                if (mt[t, 1] + mt[t, 2] > 0) { line.Append(" (worst:"); for (int k = 1; k <= 6; k++) if (worstBy[t, k] > 0) line.Append(" " + (Need)k + " " + worstBy[t, k]); line.Append(")"); }
                fig.AppendLine(line.ToString());
            }
            // red cells: real O2 in arterial vs venous trunk pools, and the sac inflation the viewer derives from it
            int red = Budget.TRedCell;
            var lv = r.LevelsOf(red);
            foreach (var trunk in new[] { "Arterial", "Venous" })
            {
                int local = -1; for (int c = 0; c < w.Comps.Length; c++) if (w.Comps[c].Name == trunk) local = c;
                if (local < 0) continue;
                long sum = 0; int n = 0; float inf = 0f;
                for (int s = 0; s < w.High; s++)
                {
                    if (w.CAlive[s] == 0 || w.CType[s] != red || w.CPool[s] != 3 * local) continue;
                    sum += w.Inv[s * World.CS + S.O2]; n++;
                    inf += CreatureLook.FromKernel(w, s, r.Rows[red], lv, types[red]).P0.x;
                }
                fig.AppendLine(string.Format(inv, "red cells in the {0} trunk: {1}, mean Inv[O2] {2:0.0} (design fill {3}), mean sac inflation {4:0.000}", trunk, n, n > 0 ? sum / (double)n : 0, lv.O2Norm, n > 0 ? inf / n : 0));
            }
            // mesh sizes
            int maxNear = 0, maxFar = 0;
            var sb = new StringBuilder("creature mesh vertices (near/far):");
            for (int t = 0; t < types.Length; t++)
            {
                if (types[t] == null) continue;
                int vn = r.Meshes[t * 2].vertexCount, vf = r.Meshes[t * 2 + 1].vertexCount;
                maxNear = Math.Max(maxNear, vn); maxFar = Math.Max(maxFar, vf);
                if (t <= 19) sb.Append(" " + types[t].Name + " " + vn + "/" + vf + ";");
            }
            fig.AppendLine(sb.ToString());
            fig.AppendLine("largest near mesh " + maxNear + " vertices (budget " + CreatureKit.NearVertexBudget + "), largest far mesh " + maxFar + " (budget " + CreatureKit.FarVertexBudget + ")");
            if (maxNear > CreatureKit.NearVertexBudget || maxFar > CreatureKit.FarVertexBudget) fails.AppendLine("creature mesh over vertex budget");
        }

        /// <summary>Plays 60 frames at 15 ticks/s (kernel stepping through SimHost as in Play mode) so actions, births and deaths animate,
        /// reports what was running, and shoots the gut and marrow mid-action.</summary>
        static void LiveFrames(ViewerApp app, Camera cam, RenderTexture rt, Texture2D tex, string outDir, StringBuilder fig, StringBuilder fails)
        {
            var h = app.Host; h.Paused = false; h.SpeedIndex = Array.IndexOf(SimHost.Speeds, 15f);
            var r = app.Renderer;
            var acts = new int[r.ActCounts.Length]; int corpses = 0, frames = 60; double ms = 0;
            var f = TissueFocus(app, "Marrow");
            app.View.LookAt(f, 13f, 25f, 40f);
            for (int i = 0; i < frames; i++)
            {
                app.Frame(1f / 30f);        // steps the kernel (SimHost), syncs, animates, fills
                ms += app.LastVisualMs;
                for (int k = 0; k < acts.Length; k++) acts[k] += r.ActCounts[k];
                corpses = Math.Max(corpses, r.CorpsesDrawn);
            }
            var sa = new StringBuilder("live 60 frames at 15 ticks/s (2 s, " + "ticks to " + h.Tick + "): mean visual update " + (ms / frames).ToString("0.00", CultureInfo.InvariantCulture) + " ms; mean running action animations per frame:");
            for (int k = 1; k < acts.Length; k++) if (acts[k] > 0) sa.Append(" " + (ActKind)k + " " + (acts[k] / (float)frames).ToString("0.0", CultureInfo.InvariantCulture) + ";");
            fig.AppendLine(sa.ToString());
            fig.AppendLine("most corpses on screen during the live frames: " + corpses);
            Shot(app, cam, rt, tex, Path.Combine(outDir, "live_marrow.png"), v => v.LookAt(f, 13f, 25f, 40f), fig, fails);
            var g = TissueFocus(app, "Gut");
            Shot(app, cam, rt, tex, Path.Combine(outDir, "live_gut.png"), v => v.LookAt(g, 11f, -30f, 38f), fig, fails);
        }

        static Vector3 TissueFocus(ViewerApp app, string organ)
        {
            var p = app.Pop; var L = app.Layout;
            Vector3 sum = Vector3.zero; int n = 0;
            for (int s = 0; s < p.Cap; s++)
            {
                if (p.Active[s] == 0) continue;
                int pool = p.SlotPool[s];
                if (pool % 3 != (int)AreaKind.Tissue || L.Regions[pool / 3].Name != organ) continue;
                sum += p.Pos[s]; n++;
            }
            if (n == 0) { var c = Find(app, organ); return new Vector3(c.x, 0, c.y); }
            // the creature nearest the organ's tissue centroid
            var mean = sum / n; float best = float.MaxValue; Vector3 at = mean;
            for (int s = 0; s < p.Cap; s++)
            {
                if (p.Active[s] == 0) continue;
                int pool = p.SlotPool[s];
                if (pool % 3 != (int)AreaKind.Tissue || L.Regions[pool / 3].Name != organ) continue;
                float d = (p.Pos[s] - mean).sqrMagnitude; if (d < best) { best = d; at = p.Pos[s]; }
            }
            return at + new Vector3(0, 0.5f, 0);
        }

        static Vector3 ChannelFocus(ViewerApp app, bool arterial)
        {
            var p = app.Pop; var L = app.Layout;
            int red = Budget.TRedCell;
            for (int s = 0; s < p.Cap; s++)
            {
                if (p.Active[s] == 0 || p.SlotType[s] != red) continue;
                var r = L.Regions[p.SlotPool[s] / 3];
                var at = p.At[s];
                if (r.IsTrunk && r.Name == (arterial ? "Arterial" : "Venous") && !p.Travelling(s) && at.Kind == PlaceKind.Branch && at.Param > 0.3f && at.Param < 0.9f) return p.Pos[s];
            }
            return new Vector3(L.BodyCenter.x, 0, L.BodyCenter.y);
        }

        static void RenderCustom(ViewerApp app, Camera cam, RenderTexture rt, Texture2D tex, string path, Vector3 eye, Vector3 at, float fogFar, StringBuilder fig, StringBuilder fails)
        {
            app.DetachCamera();
            var cb = new UnityEngine.Rendering.CommandBuffer { name = "CellView sheet" };
            app.Renderer.Draw(cb);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.16f, 0.06f, 0.09f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye, Vector3.up));
            cam.fieldOfView = 30f; cam.nearClipPlane = 0.1f; cam.farClipPlane = 200f;
            Looks.SetGlobals(fogFar, fogFar * 3f);
            cam.AddCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardOpaque, cb);
            cam.targetTexture = rt;
            cam.Render();
            cam.RemoveCommandBuffer(UnityEngine.Rendering.CameraEvent.AfterForwardOpaque, cb);
            cb.Release();
            Save(rt, tex, path, fig, fails);
        }

        /// <summary>Line-up sheet: every adult type (ids 1..19) side by side in two rows, content and fully supplied.</summary>
        static void Lineup(ViewerApp app, Camera cam, RenderTexture rt, Texture2D tex, string outDir, StringBuilder fig, StringBuilder fails)
        {
            var r = app.Renderer; var types = app.Host.W.Reg.TypeById;
            var order = new List<int>();
            for (int t = 1; t <= 19 && t < types.Length; t++) if (types[t] != null) order.Add(t);
            var txt = new StringBuilder("Line-up order (lineup_adult.png), left to right; top row first, then bottom row\n");
            var origin = new Vector3(0, 300f, 0);
            int perRow = 10;
            r.BeginFrame();
            for (int i = 0; i < order.Count; i++)
            {
                int t = order[i], row = i / perRow, col = i % perRow;
                int inRow = row == 0 ? Math.Min(perRow, order.Count) : order.Count - perRow;
                var pos = origin + new Vector3((col - (inRow - 1) * 0.5f) * 1.75f, row == 0 ? 1.9f : -0.4f, row == 0 ? 0f : 1.2f);
                var look = SheetLook(app, t, 0);
                float sz = r.Rows[t].Size;
                r.Add(t, 0, Matrix4x4.TRS(pos, Quaternion.Euler(0, 205f, 0), Vector3.one * sz), look);
                txt.AppendLine((i + 1) + ". row " + (row + 1) + " col " + (col + 1) + ": " + types[t].Name + " = " + Terms.BioType(types[t].Name) + " / " + Terms.AlienType(types[t].Name) + " (gait " + r.Rows[t].Gait + ")");
            }
            r.EndFrame();
            File.WriteAllText(Path.Combine(outDir, "lineup_adult.txt"), txt.ToString());
            RenderCustom(app, cam, rt, tex, Path.Combine(outDir, "lineup_adult.png"), origin + new Vector3(0, 1.8f, -19.5f), origin + new Vector3(0, 1.2f, 0), 60f, fig, fails);
            // close half-sheets so faces and anatomy read at full size
            for (int half = 0; half < 2; half++)
            {
                r.BeginFrame();
                int start = half * 10, end = Math.Min(order.Count, start + 10);
                for (int i = start; i < end; i++)
                {
                    int t = order[i], k = i - start, row = k / 5, col = k % 5;
                    var pos = origin + new Vector3((col - 2f) * 1.7f, row == 0 ? 1.75f : -0.25f, row == 0 ? 0f : 0.8f);
                    r.Add(t, 0, Matrix4x4.TRS(pos, Quaternion.Euler(0, 210f, 0), Vector3.one * r.Rows[t].Size), SheetLook(app, t, 0));
                }
                r.EndFrame();
                RenderCustom(app, cam, rt, tex, Path.Combine(outDir, "lineup_adult_" + (half + 1) + ".png"), origin + new Vector3(0, 1.8f, -10.5f), origin + new Vector3(0, 1.25f, 0), 60f, fig, fails);
            }
        }

        /// <summary>A look for the sheets from synthetic kernel-like values judged by the real Wellbeing function.
        /// state 0 content (design levels), 1 uneasy, 2 distressed (oxygen past critical), 3.. need gestures.</summary>
        static CreatureLook SheetLook(ViewerApp app, int t, int state)
        {
            var lv = app.Renderer.LevelsOf(t);
            var v = new NeedValues { Atp = lv.AtpNorm, O2 = lv.O2Norm, BodyPermille = 1000, Water = lv.WaterNorm, CO2 = lv.CO2Norm, Lactate = lv.LactateNorm, Urea = lv.UreaNorm };
            int damage = 0;
            switch (state)
            {
                case 1: v.O2 = lv.O2Crit + (lv.O2Norm - lv.O2Crit) / 8; break;               // uneasy: oxygen near critical
                case 2: v.O2 = lv.O2Crit / 3; damage = 250; break;                          // distressed: oxygen past critical, damaged
                case 3: v.O2 = lv.O2Crit / 3; break;                                        // oxygen gasp
                case 4: v.Atp = lv.AtpCrit / 3; break;                                      // energy droop
                case 5: v.Water = lv.WaterCrit * 2 / 3; break;                              // hydration: shrivelled, panting
                case 6: v.BodyPermille = lv.NutCrit * 2 / 3; break;                         // nutrition: thin, clutching belly
                case 7: v.CO2 = lv.CO2Crit * 3 / 2; break;                                  // waste: queasy, green
                case 8: damage = 400; v.DamageSignal = lv.IntegrityCrit * 3 / 2; break;      // integrity: wincing, limping
            }
            v.Damage = damage;
            var wb = Wellbeing.Judge(v, lv);
            var row = app.Renderer.Rows[t];
            var L = new CreatureLook { P0 = new Vector4(row.Glow == GlowSource.Sacs || row.Glow == GlowSource.Frills ? 0.85f : 0.45f, 0f, 0f, 0.7f) };
            float energy = lv.AtpNorm > 0 ? Mathf.Clamp01(v.Atp / (float)lv.AtpNorm) : 0.6f;
            CreatureLook.SetMood(ref L, wb, damage, energy, row.Glow == GlowSource.Sacs ? 1.1f : 0.6f, row.GlowCol);
            L.P1 = new Vector4(0, -1f, 0f, 0f);
            L.P2 = new Vector4((float)row.Gait, 0f, 0f, 0f);
            return L;
        }

        static readonly string[] FaceStates = { "content", "uneasy (oxygen near critical)", "distressed (oxygen past critical, damage 250)", "oxygen gasp", "energy droop", "hydration (shrivelled, panting)", "nutrition (thin, clutching belly)", "waste (queasy, green)", "integrity (wince, limp)" };

        static void Faces(ViewerApp app, Camera cam, RenderTexture rt, Texture2D tex, string outDir, StringBuilder fig, StringBuilder fails)
        {
            var r = app.Renderer; var types = app.Host.W.Reg.TypeById;
            int t = Budget.TSkin;
            var origin = new Vector3(0, 340f, 0);
            var txt = new StringBuilder("Face sheet (faces_" + types[t].Name + ".png): one " + types[t].Name + " in each state, left to right, top row then bottom row; values judged by Wellbeing.Judge\n");
            r.BeginFrame();
            for (int i = 0; i < FaceStates.Length; i++)
            {
                int row = i < 5 ? 0 : 1, col = row == 0 ? i : i - 5;
                int inRow = row == 0 ? 5 : FaceStates.Length - 5;
                var pos = origin + new Vector3((col - (inRow - 1) * 0.5f) * 1.6f, row == 0 ? 1.65f : -0.2f, row == 0 ? 0f : 0.6f);
                var look = SheetLook(app, t, i);
                r.Add(t, 0, Matrix4x4.TRS(pos, Quaternion.Euler(0, 180f, 0), Vector3.one * r.Rows[t].Size), look);
                txt.AppendLine((i + 1) + ". " + FaceStates[i] + ": mood " + look.Wb.Mood + ", wellbeing " + look.Wb.Wellbeing.ToString("0.00", CultureInfo.InvariantCulture) + ", worst need " + look.Wb.Worst);
            }
            r.EndFrame();
            File.WriteAllText(Path.Combine(outDir, "faces.txt"), txt.ToString());
            RenderCustom(app, cam, rt, tex, Path.Combine(outDir, "faces_" + types[t].Name + ".png"), origin + new Vector3(0, 1.7f, -9.5f), origin + new Vector3(0, 1.15f, 0), 60f, fig, fails);
            // close-up of three faces
            r.BeginFrame();
            for (int i = 0; i < 3; i++)
                r.Add(t, 0, Matrix4x4.TRS(origin + new Vector3((i - 1) * 1.25f, 0, 0), Quaternion.Euler(0, 180f, 0), Vector3.one * r.Rows[t].Size), SheetLook(app, t, i));
            r.EndFrame();
            float hy = 0.92f * r.Rows[t].Size;
            RenderCustom(app, cam, rt, tex, Path.Combine(outDir, "faces_closeup.png"), origin + new Vector3(0, hy + 0.12f, -4.4f), origin + new Vector3(0, hy - 0.1f, 0), 60f, fig, fails);
        }

        /// <summary>Selects a creature as a user would (ray from the camera) and writes its panel text; checks a few values.</summary>
        static void Panel(ViewerApp app, string outDir, StringBuilder fig, StringBuilder fails)
        {
            var w = app.Host.W; var o = app.Host.Obs;
            int pick = -1;
            for (int s = 0; s < w.High && pick < 0; s++) if (w.CAlive[s] != 0 && o.ParentUid[s] >= 0 && o.LastRule[s] >= 0) pick = s;
            for (int s = 0; s < w.High && pick < 0; s++) if (w.CAlive[s] != 0 && o.LastRule[s] >= 0) pick = s;
            if (pick < 0) { fails.AppendLine("no creature to inspect"); return; }
            // a ray from above straight down onto the creature selects it
            app.UpdateVisuals(1f / 30f, 0f);
            var at = app.Pop.Pos[pick] + Vector3.up * 0.5f;
            int got = app.SelectAt(new Ray(at + Vector3.up * 8f, Vector3.down));   // straight down onto it
            var sb = new StringBuilder();
            sb.AppendLine("Selected by a camera ray aimed at slot " + pick + "; picked slot " + got + " at tick " + w.Tick);
            sb.AppendLine("--- biological names ---");
            sb.Append(CreatureInspector.ToText(app.Selection.Lines));
            app.Terms.Alien = true; app.RefreshPanel();
            sb.AppendLine("--- alien-world names ---");
            sb.Append(CreatureInspector.ToText(app.Selection.Lines));
            app.Terms.Alien = false; app.RefreshPanel();
            File.WriteAllText(Path.Combine(outDir, "panel.txt"), sb.ToString());
            if (got < 0) fails.AppendLine("ray selection found nothing");
            fig.AppendLine("panel: slot " + got + " (" + (got >= 0 ? w.Reg.TypeById[w.CType[got]].Name : "-") + ") written to panel.txt");
            app.Selection.Clear();
        }

        static void Save(RenderTexture rt, Texture2D tex, string path, StringBuilder fig, StringBuilder fails)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            var px = tex.GetPixels32();
            double sum = 0, sum2 = 0;
            for (int i = 0; i < px.Length; i += 7) { double l = (0.2126 * px[i].r + 0.7152 * px[i].g + 0.0722 * px[i].b) / 255.0; sum += l; sum2 += l * l; }
            int n = (px.Length + 6) / 7; double mean = sum / n, sd = Math.Sqrt(Math.Max(0, sum2 / n - mean * mean));
            fig.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}: mean luminance {1:0.000}, sd {2:0.000}", Path.GetFileName(path), mean, sd));
            if (sd < 0.02) fails.AppendLine(Path.GetFileName(path) + " looks blank");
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
            app.UpdateVisuals(1e-4f, 15f);   // level of detail for this camera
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
            if (frames < 1000) { frames = 1000; vb.App.Host.SpeedIndex = Array.IndexOf(SimHost.Speeds, 60f); }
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
