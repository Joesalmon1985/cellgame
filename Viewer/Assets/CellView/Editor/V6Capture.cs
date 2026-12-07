using System;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;
using UnityEditor;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>V6 phase 1 captures (out/viewer/v6/): a walker and a red cell followed at x0.25 (contact sheets and frame dumps
    /// for a video), side-on close views (feet on the ground, swimmers in the fluid) and the figures: relocations by kind per
    /// tick at x1 and at max speed, queue high-water mark, snaps by cause, visual update time.
    /// -executeMethod CellView.EditorTools.V6Capture.RunBatch; exits 0 on PASS.</summary>
    public static class V6Capture
    {
        const int FW = 640, FH = 400;

        public static void RunBatch()
        {
            int code = 1;
            try { code = Run(Path.Combine(ViewerCapture.OutDir, "v6")) ? 0 : 1; }
            catch (Exception e) { Debug.LogError("CellView V6 capture failed: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("CellView/V6 capture to out-viewer-v6")]
        public static void RunMenu() { Run(Path.Combine(ViewerCapture.OutDir, "v6")); }

        static ViewerApp app; static Camera cam; static RenderTexture rt; static Texture2D tex;

        static string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);

        public static bool Run(string dir)
        {
            Directory.CreateDirectory(dir);
            var fig = new StringBuilder(); var fails = new StringBuilder();
            rt = new RenderTexture(FW, FH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "CellView V6" };
            var go = new GameObject("CellView V6 camera") { hideFlags = HideFlags.HideAndDontSave };
            cam = go.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt;
            tex = new Texture2D(FW, FH, TextureFormat.RGB24, false);
            app = ViewerApp.Create("M0-reference", 1);
            try
            {
                app.AdvanceTicks(1440);
                var p = app.Pop; var h = app.Host;
                fig.AppendLine("V6 phase 1 figures, preset M0-reference seed 1, from tick " + h.Tick + ", live " + h.W.Live);
                fig.AppendLine("cached routes " + app.Routes.Routes.Count + " (pool pairs one or two kernel hops apart)");

                app.AdvanceTicks(1);
                h.SpeedIndex = Array.IndexOf(SimHost.Speeds, 0.25f); h.Paused = false;

                // ---- follow a red cell at x0.25 (venous trunk -> heart -> lung -> heart -> artery -> organ) ----
                int red = -1;
                for (int s = 0; s < p.Cap && red < 0; s++)
                    if (p.Active[s] != 0 && p.SlotType[s] == Budget.TRedCell && !p.Travelling(s) && p.At[s].Kind == PlaceKind.Branch && p.At[s].Region == 1) red = s;
                // red cells rarely rest in the venous trunk at x0.25 (multi-hop rides); one resting in a systemic capillary loop
                // leaves through the venous trunk on its next ride
                for (int s = 0; s < p.Cap && red < 0; s++)
                    if (p.Active[s] != 0 && p.SlotType[s] == Budget.TRedCell && !p.Travelling(s) && p.At[s].Kind == PlaceKind.Loop && p.At[s].Region != app.Routes.LungLocal) red = s;
                if (red < 0)
                {
                    int nRed = 0, trav = 0, dis = 0; var kinds = new int[3]; var areas = new int[3];
                    for (int s = 0; s < p.Cap; s++)
                    {
                        if (p.Active[s] == 0 || p.SlotType[s] != Budget.TRedCell) continue;
                        nRed++; if (p.LegCount[s] > 0) trav++; if (p.DisStart[s] >= 0f) dis++;
                        kinds[(int)p.At[s].Kind]++; areas[p.SlotPool[s] % 3]++;
                    }
                    fails.AppendLine("no red cell in the venous trunk: red " + nRed + ", travelling " + trav + ", dissolving " + dis + ", at point/loop/branch " + kinds[0] + "/" + kinds[1] + "/" + kinds[2] + ", kernel blood/tissue/exterior " + areas[0] + "/" + areas[1] + "/" + areas[2] + ", type id " + Budget.TRedCell);
                }
                else Follow("red", red, p.SlotUid[red], 16f, 1f, 4, 14f, 45f, dir, fig, fails, false);

                // ---- side-on close views ----
                h.Paused = true;
                SideOn(dir, fig, fails);

                // ---- figures after the slow follows (they ran early in day 2, when the marrow is releasing) ----
                // ---- relocation counts per tick at x1 and at max speed ----
                foreach (var tps in new[] { 1f, -1f })
                {
                    h.SpeedIndex = Array.IndexOf(SimHost.Speeds, tps); h.Paused = false;
                    var r0 = (long[])p.RelocCounts.Clone(); var s0 = (long[])p.SnapCounts.Clone(); long pc0 = p.PoolChanges, m0 = p.MergedMoves, qm0 = p.Queue.Merged, qd0 = p.Queue.Dropped;
                    int t0 = h.Tick; int frames = tps > 0f ? 300 : 120; float dt = tps > 0f ? 1f / 30f : 1f / 60f;
                    double ms = 0;
                    for (int i = 0; i < frames; i++) { app.Frame(dt); ms += app.LastVisualMs; }
                    int ticks = Math.Max(1, h.Tick - t0);
                    var sb = new StringBuilder((tps > 0 ? "x1" : "max") + ": " + ticks + " ticks in " + frames + " frames, pool changes per tick " + F((p.PoolChanges - pc0) / (double)ticks, "0.0") + "; relocations started per tick:");
                    for (int k = 0; k < 5; k++) sb.Append(" " + (RelocKind)k + " " + F((p.RelocCounts[k] - r0[k]) / (double)ticks));
                    sb.Append("; pool changes merged into a later relocation per tick " + F((p.MergedMoves - m0) / (double)ticks, "0.0"));
                    sb.Append("; gestures dropped per tick " + F((p.Queue.Dropped - qd0) / (double)ticks, "0.0"));
                    sb.Append("; snaps: spawn " + (p.SnapCounts[0] - s0[0]) + ", reconcile " + (p.SnapCounts[1] - s0[1]) + ", dissolve " + (p.SnapCounts[2] - s0[2]) + ", unexplained " + (p.SnapCounts[3] - s0[3]));
                    sb.Append("; mean visual update " + F(ms / frames) + " ms");
                    fig.AppendLine(sb.ToString());
                    if (p.SnapCounts[3] != s0[3]) fails.AppendLine("unexplained jumps at " + (tps > 0 ? "x1" : "max") + ": " + (p.SnapCounts[3] - s0[3]) + " (largest " + F(p.MaxUnexplained) + ")");
                }
                fig.AppendLine("dissolves: no route " + p.DissolveNoRoute + ", too far on foot " + p.DissolveTooFar + "; relocations started before the previous one ended " + p.UnfinishedAtNext
                    + (p.MaxUnexplained > 0 ? "; largest unexplained: " + p.LastUnexplainedInfo : ""));
                fig.AppendLine("queue high-water mark " + p.Queue.HighWater + " entries (live " + h.W.Live + ", bound " + AnimQueue.KindCount + " x slots), pending now " + p.Queue.Pending + ", merged " + p.Queue.Merged + ", dropped " + p.Queue.Dropped);
                // visual cost at adult population
                h.Paused = true;
                double sum = 0, max = 0;
                for (int i = 0; i < 120; i++) { app.UpdateVisuals(1f / 30f, 1f); sum += app.LastVisualMs; max = Math.Max(max, app.LastVisualMs); }
                fig.AppendLine("visual update (queue dispatch + motion + instance fill + landscape) at " + p.ActiveCount + " creatures: mean " + F(sum / 120) + " ms, max " + F(max) + " ms");

                // ---- follow a walker at x0.25 ----
                // The kernel has no locomotion for tissue cells: ground walks come only from daughters settling after a birth
                // (about one per 50-100 ticks). Scan at x1 for the tick a walk starts, then replay a fresh world (deterministic)
                // to just before it and watch that walk at x0.25.
                int wTick = -1; long wuid = -1; int scanFrom = h.Tick;
                h.SpeedIndex = Array.IndexOf(SimHost.Speeds, 1f); h.Paused = false;
                for (int i = 0; i < 6000 && wuid < 0; i++)
                {
                    app.Frame(0.1f);
                    for (int s = 0; s < p.Cap; s++)
                        if (p.Active[s] != 0 && p.LegCount[s] > 0 && p.Swimming[s] == 0 && (p.MoveKind[s] == RelocKind.Walk || p.MoveKind[s] == RelocKind.Run || p.MoveKind[s] == RelocKind.Migrate)) { wuid = p.SlotUid[s]; wTick = h.Tick; break; }
                }
                fig.AppendLine("walker scan at x1 from tick " + scanFrom + ": " + (wuid < 0 ? "no ground walk by tick " + h.Tick : "first ground walk uid " + wuid + " at tick " + wTick));
                if (wuid >= 0)
                {
                    app.Dispose();
                    app = ViewerApp.Create("M0-reference", 1);
                    app.AdvanceTicks(Math.Max(0, wTick - 3));
                    p = app.Pop; h = app.Host;
                    h.SpeedIndex = Array.IndexOf(SimHost.Speeds, 0.25f); h.Paused = false;
                    int walker = -1;
                    for (int i = 0; i < 30 * 30 && walker < 0; i++)
                    {
                        app.Frame(1f / 30f);
                        for (int s = 0; s < p.Cap; s++)
                            if (p.Active[s] != 0 && p.LegCount[s] > 0 && p.Swimming[s] == 0 && (p.MoveKind[s] == RelocKind.Walk || p.MoveKind[s] == RelocKind.Run || p.MoveKind[s] == RelocKind.Migrate)) { walker = s; break; }
                    }
                    if (walker < 0) fails.AppendLine("walker replay: no ground walk started by tick " + h.Tick + " at x0.25");
                    else Follow("walker", walker, p.SlotUid[walker], 4.5f, 0.375f, 4, 6f, 30f, dir, fig, fails, true);
                }
                else fails.AppendLine("no ground walk found in the x1 scan (ticks " + scanFrom + "-" + h.Tick + ")");

            }
            finally
            {
                app.Dispose(); app = null;
                cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            }
            bool ok = fails.Length == 0;
            fig.AppendLine(ok ? "V6 CAPTURE PASS" : "V6 CAPTURE FAIL:\n" + fails);
            File.WriteAllText(Path.Combine(dir, "v6_figures.txt"), fig.ToString());
            Debug.Log("CellView V6 figures:\n" + fig);
            return ok;
        }

        static string PoolName(int pool) => pool < 0 ? "-" : app.Layout.Regions[pool / 3].Name + "." + "BTE"[pool % 3];

        /// <summary>Plays at the current speed for `seconds`, the camera following one creature; a thumbnail every `every`
        /// seconds into a contact sheet, every frame into a video frame folder.</summary>
        static void Follow(string name, int slot, long uid, float seconds, float every, int cols, float dist, float pitch, string dir, StringBuilder fig, StringBuilder fails, bool sideAtMiddle)
        {
            var p = app.Pop; var h = app.Host;
            int frames = Mathf.RoundToInt(seconds * 30f), step = Mathf.Max(1, Mathf.RoundToInt(every * 30f));
            int thumbs = (frames + step - 1) / step, rows = (thumbs + cols - 1) / cols;
            var sheet = new Texture2D(FW * cols, FH * rows, TextureFormat.RGB24, false);
            var vid = Path.Combine(dir, "video_" + name); Directory.CreateDirectory(vid);
            foreach (var f in Directory.GetFiles(vid, "*.png")) File.Delete(f);
            var log = new StringBuilder("frame, tick, shown pool, kernel pool, travelling, kind, swimming, position\n");
            int t0 = h.Tick, shownChanges = 0, lastShown = p.DispPool[slot];
            float yaw = 25f;
            for (int i = 0; i < frames; i++)
            {
                if (p.Active[slot] == 0 || p.SlotUid[slot] != uid) { log.AppendLine(i + ": the creature died or left view"); break; }
                var at = p.Pos[slot] + Vector3.up * 0.4f;
                if (sideAtMiddle && i == frames / 2) Render(Path.Combine(dir, "side_walker.png"), at, 4.5f, p.Yaw[slot] + 90f, 10f, null, 0, 0);
                app.View.LookAt(at, dist, yaw, pitch);
                app.Frame(1f / 30f);
                at = p.Pos[slot] + Vector3.up * 0.4f;
                bool thumb = i % step == 0;
                Render(Path.Combine(vid, "f" + i.ToString("0000") + ".png"), at, dist, yaw, pitch, thumb ? sheet : null, (i / step) % cols, rows - 1 - (i / step) / cols);
                if (p.DispPool[slot] != lastShown) { shownChanges++; lastShown = p.DispPool[slot]; }
                if (thumb) log.AppendLine(i + ", " + h.Tick + ", " + PoolName(p.DispPool[slot]) + ", " + PoolName(p.SlotPool[slot]) + ", " + p.Travelling(slot) + ", " + p.MoveKind[slot] + ", " + p.Swimming[slot] + ", " + p.Pos[slot].ToString("F2"));
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(dir, "follow_" + name + "_sheet.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            File.WriteAllText(Path.Combine(dir, "follow_" + name + ".txt"), log.ToString());
            fig.AppendLine("follow " + name + " (uid " + uid + ", " + app.Host.W.Reg.TypeById[p.SlotType[slot]].Name + ") at x0.25 for " + F(seconds, "0.0") + " s: ticks " + (h.Tick - t0) + ", shown pool changes " + shownChanges + "; sheet follow_" + name + "_sheet.png, frames video_" + name + "/");
        }

        static void Render(string path, Vector3 at, float dist, float yaw, float pitch, Texture2D sheet, int cx, int cy)
        {
            app.View.LookAt(at, dist, yaw, pitch);
            app.Renderer.Fill(app.Pop, app.View.Eye);
            app.Render(cam);
            cam.targetTexture = rt; cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            if (sheet != null) sheet.ReadPixels(new Rect(0, 0, FW, FH), cx * FW, cy * FH);
            tex.ReadPixels(new Rect(0, 0, FW, FH), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            if (path != null) File.WriteAllBytes(path, tex.EncodeToPNG());
        }

        static void SideOn(string dir, StringBuilder fig, StringBuilder fails)
        {
            var p = app.Pop; var L = app.Layout;
            // swimmers: a red cell in a trunk channel, camera low across the channel
            int sw = -1;
            for (int s = 0; s < p.Cap && sw < 0; s++)
                if (p.Active[s] != 0 && p.Swimming[s] != 0 && p.SlotType[s] == Budget.TRedCell && p.At[s].Kind == PlaceKind.Branch && !p.Travelling(s) && p.At[s].Param > 0.2f) sw = s;
            // red cells pass through the trunks within a tick or two; a red cell resting in an organ's capillary loop will do
            for (int s = 0; s < p.Cap && sw < 0; s++)
                if (p.Active[s] != 0 && p.Swimming[s] != 0 && p.SlotType[s] == Budget.TRedCell && p.At[s].Kind != PlaceKind.Point && !p.Travelling(s)) sw = s;
            if (sw >= 0)
            {
                var c = app.Routes.PosOf(p.At[sw], out var tan, out _);
                float yaw = Mathf.Atan2(tan.x, tan.y) * Mathf.Rad2Deg + 90f;
                Render(Path.Combine(dir, "side_channel.png"), p.Pos[sw] + Vector3.up * 0.3f, 6f, yaw, 10f, null, 0, 0);
                float surf = L.FluidAt(p.Pos[sw].x, p.Pos[sw].z), floor = L.HeightAt(p.Pos[sw].x, p.Pos[sw].z);
                fig.AppendLine("side_channel.png: red cell origin " + F(p.Pos[sw].y) + ", fluid surface " + F(surf) + ", channel floor " + F(floor) + ", body height " + F(p.BodyHeight[Budget.TRedCell]));
            }
            else fails.AppendLine("no resting swimmer for the side-on channel view");
            // tissue: a fixed cell in the gut, camera low
            int ts = -1;
            for (int s = 0; s < p.Cap && ts < 0; s++)
                if (p.Active[s] != 0 && p.SlotPool[s] % 3 == 1 && L.Regions[p.SlotPool[s] / 3].Name == "Liver" && p.Swimming[s] == 0) ts = s;
            if (ts >= 0)
            {
                Render(Path.Combine(dir, "side_tissue.png"), p.Pos[ts] + Vector3.up * 0.5f, 5f, 30f, 10f, null, 0, 0);
                fig.AppendLine("side_tissue.png: tissue cell lowest mesh point " + F(p.Pos[ts].y + p.FootOffset[p.SlotType[ts]]) + ", ground " + F(L.HeightAt(p.Pos[ts].x, p.Pos[ts].z)));
            }
        }
    }
}
