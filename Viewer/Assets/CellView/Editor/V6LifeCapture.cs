using System;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;
using UnityEditor;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>V6 phase 2 captures (out/viewer/v6/life/): slow sequences of real kernel events and activities, each a contact
    /// sheet, a frame folder for a video and a text file with the kernel facts shown (uids, rules, amounts, ticks), plus the gut
    /// free-rider run at three stages without the overlay. -executeMethod CellView.EditorTools.V6LifeCapture.RunBatch.</summary>
    public static class V6LifeCapture
    {
        const int FW = 640, FH = 400;
        static ViewerApp app; static Camera cam; static RenderTexture rt; static Texture2D tex;
        static string dir; static StringBuilder fig, fails;

        public static void RunBatch()
        {
            int code = 1;
            try { code = Run(Path.Combine(ViewerCapture.OutDir, "v6", "life")) ? 0 : 1; }
            catch (Exception e) { Debug.LogError("CellView V6 life capture failed: " + e); code = 1; }
            EditorApplication.Exit(code);
        }

        [MenuItem("CellView/V6 life capture to out-viewer-v6-life")]
        public static void RunMenu() { Run(Path.Combine(ViewerCapture.OutDir, "v6", "life")); }

        static string F(double v, string f = "0.00") => v.ToString(f, CultureInfo.InvariantCulture);

        public static bool Run(string outDir)
        {
            dir = outDir; Directory.CreateDirectory(dir);
            fig = new StringBuilder(); fails = new StringBuilder();
            rt = new RenderTexture(FW, FH, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "CellView V6 life" };
            var go = new GameObject("CellView V6 life camera") { hideFlags = HideFlags.HideAndDontSave };
            cam = go.AddComponent<Camera>(); cam.enabled = false; cam.targetTexture = rt;
            tex = new Texture2D(FW, FH, TextureFormat.RGB24, false);
            try
            {
                Healthy();
                Bleeding();
                Infection();
                FreeRider();
            }
            finally
            {
                app?.Dispose(); app = null;
                cam.targetTexture = null; UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(tex); rt.Release(); UnityEngine.Object.DestroyImmediate(rt);
            }
            bool ok = fails.Length == 0;
            fig.AppendLine(ok ? "V6 LIFE CAPTURE PASS" : "V6 LIFE CAPTURE FAIL:\n" + fails);
            File.WriteAllText(Path.Combine(dir, "life_figures.txt"), fig.ToString());
            Debug.Log("CellView V6 life figures:\n" + fig);
            return ok;
        }

        static void Open(string preset, int ticks)
        {
            app?.Dispose();
            app = ViewerApp.Create(preset, 1);
            if (ticks > 0) app.AdvanceTicks(ticks);
        }

        static void Speed(float tps) { app.Host.SpeedIndex = Array.IndexOf(SimHost.Speeds, tps); app.Host.Paused = false; }

        static string TypeName(int t) => app.Host.W.Reg.TypeById[t] != null ? app.Host.W.Reg.TypeById[t].Name : "type " + t;
        static string RuleName(int r) => r >= 0 && app.Host.W.Reg.Rules.Has(r) ? app.Host.W.Reg.Rules.Get(r).Name : "-";
        static string PoolName(int pool) => pool < 0 ? "-" : app.Layout.Regions[pool / 3].Name + "." + "BTE"[pool % 3];
        /// <summary>Red-cell trip stage of a pool: 0 venous trunk, 1 lung blood, 2 arterial trunk, 3 another organ's blood, -1 other.</summary>
        static int Cls(int pool)
        {
            if (pool < 0 || pool % 3 != 0) return -1;
            string r = app.Layout.Regions[pool / 3].Name;
            return r == "Venous" ? 0 : r == "Lung" ? 1 : r == "Arterial" ? 2 : r == "Heart" ? -1 : 3;
        }

        /// <summary>Plays `seconds` at the current speed with the camera on focus(); a thumbnail every `every` seconds into a
        /// contact sheet (with a line from note()), every second frame into video_name/ (15 frames a second).</summary>
        static void Seq(string name, float seconds, float every, Func<Vector3> focus, float dist, float yaw, float pitch, Func<string> note, string head)
        {
            int frames = Mathf.RoundToInt(seconds * 30f), step = Mathf.Max(1, Mathf.RoundToInt(every * 30f)), cols = 4;
            int thumbs = (frames + step - 1) / step, rows = (thumbs + cols - 1) / cols;
            var sheet = new Texture2D(FW * cols, FH * rows, TextureFormat.RGB24, false);
            var vid = Path.Combine(dir, "video_" + name); Directory.CreateDirectory(vid);
            foreach (var f in Directory.GetFiles(vid, "*.png")) File.Delete(f);
            var log = new StringBuilder(head + "\nframe, tick, " + (note != null ? "facts" : "") + "\n");
            for (int i = 0; i < frames; i++)
            {
                app.Frame(1f / 30f);
                var at = focus();
                bool thumb = i % step == 0;
                if (thumb || (i & 1) == 0)
                    Render((i & 1) == 0 ? Path.Combine(vid, "f" + (i / 2).ToString("0000") + ".png") : null, at, dist, yaw, pitch, thumb ? sheet : null, (i / step) % cols, rows - 1 - (i / step) / cols);
                if (thumb) log.AppendLine(i + ", " + app.Host.Tick + (note != null ? ", " + note() : ""));
            }
            sheet.Apply();
            File.WriteAllBytes(Path.Combine(dir, name + "_sheet.png"), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);
            File.WriteAllText(Path.Combine(dir, name + ".txt"), log.ToString());
            fig.AppendLine(name + ": " + head.Replace('\n', ' ') + " (sheet " + name + "_sheet.png)");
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

        static void Still(string name, Vector3 at, float dist, float yaw, float pitch)
        {
            app.UpdateVisuals(1f / 30f, 0f);
            Render(Path.Combine(dir, name), at, dist, yaw, pitch, null, 0, 0);
        }

        /// <summary>Plays frames without rendering until `found` returns a slot (or the frame budget runs out).</summary>
        static int Wait(int frames, Func<int> found)
        {
            for (int i = 0; i < frames; i++)
            {
                app.Frame(1f / 30f);
                int s = found();
                if (s >= 0) return s;
            }
            return -1;
        }

        static int SlotOf(long uid) { var p = app.Pop; for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && p.SlotUid[s] == uid) return s; return -1; }

        static int NewCorpse(int cause, bool plug, ref int seen)
        {
            var p = app.Pop;
            for (int i = 0; i < p.Corpses.Length; i++)
            {
                var c = p.Corpses[i];
                if (!c.Used || c.Cause != cause || c.Plug != plug || p.Time - c.Start > 0.2f || c.Uid == seen) continue;
                seen = (int)c.Uid; return i;
            }
            return -1;
        }

        static void Death(string name, int ci, string why)
        {
            var p = app.Pop; var c = p.Corpses[ci];
            var at = c.Pos + Vector3.up * 0.3f;
            Seq(name, Mathf.Max(2.5f, c.Seconds + 0.3f), 0.5f, () => at, 4.5f, c.Yaw + 120f, 22f, null,
                "death uid " + c.Uid + ", " + TypeName(c.Type) + ", cause " + CauseInfo.Names[c.Cause] + (c.Plug ? " (platelet plug at the Skin capillary breach)" : "") + ", tick " + app.Host.Tick + ", " + why);
        }

        // ------------------------------------------------------------ healthy body (M0-reference, day 2)

        static void Healthy()
        {
            Open("M0-reference", 1440);
            var p = app.Pop; var o = app.Host.Obs; var w = app.Host.W;
            Speed(0.25f);
            // a real division (Birth event: gut lining, skin, lymphocyte ...), the mother followed
            int d = Wait(30 * 240, () => { for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && p.BudStart[s] >= 0f && p.BurstBorn[s] == 0 && SlotOf(o.ParentUid[s]) >= 0) return s; return -1; });
            if (d < 0) fails.AppendLine("no division with a visible mother within 240 s at x0.25");
            else
            {
                int m = SlotOf(o.ParentUid[d]); long du = p.SlotUid[d];
                var at = p.Pos[m] + Vector3.up * 0.4f;
                Seq("division", 7f, 0.5f, () => at, 4.2f, p.Yaw[m] + 20f, 28f,
                    () => { int ds = SlotOf(du); return ds < 0 ? "daughter gone" : "daughter grow " + F(p.Grow[ds]) + ", body " + w.BodyPermille(ds) + " permille, " + p.AnimLabel(ds) + "; mother " + p.AnimLabel(m); },
                    "Birth event tick " + w.CBornTick[d] + ": mother uid " + p.SlotUid[m] + " (" + TypeName(p.SlotType[m]) + ", rule " + RuleName(o.LastRule[m]) + ", children " + o.Children[m] + "), daughter uid " + du + " in " + PoolName(p.SlotPool[d]));
            }
            // a real burst: a progenitor in the marrow sheds a litter (BurstBirth events). Bursts come in waves: find the next
            // one flat out, then replay the world (deterministic) to just before it and watch it at x0.25
            int tb = -1;
            for (int i = 0; i < 1500 && tb < 0; i++)
            {
                app.AdvanceTicks(1);
                for (int s = 0; s < p.Cap && tb < 0; s++)
                    if (p.Active[s] != 0 && p.BurstBorn[s] != 0 && w.CBornTick[s] >= w.Tick - 1) { int mm = SlotOf(o.ParentUid[s]); if (mm >= 0 && p.SlotType[mm] == Budget.TProgenitor) tb = w.CBornTick[s]; }
            }
            if (tb >= 0) { Open("M0-reference", tb - 1); p = app.Pop; o = app.Host.Obs; w = app.Host.W; Speed(0.25f); }
            int b = tb < 0 ? -1 : Wait(30 * 120, () => { for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && p.BudStart[s] >= 0f && p.BurstBorn[s] != 0) { int mm = SlotOf(o.ParentUid[s]); if (mm >= 0 && p.SlotType[mm] == Budget.TProgenitor) return s; } return -1; });
            if (b < 0) fails.AppendLine("no burst birth with a visible progenitor within 120 s");
            else
            {
                int m = SlotOf(o.ParentUid[b]); int litter = 0; long mu = p.SlotUid[m];
                for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && o.ParentUid[s] == mu && p.BudStart[s] >= 0f) litter++;
                var at = p.Pos[m] + Vector3.up * 0.3f;
                Seq("burst", 9f, 0.5f, () => at, 5.5f, p.Yaw[m] + 30f, 35f, () => { int k = 0; for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && o.ParentUid[s] == mu && p.BudStart[s] >= 0f) k++; return "buds still forming " + k; },
                    "BurstBirth events tick " + w.Tick + ": progenitor uid " + mu + " (rule " + RuleName(o.LastRule[m]) + "), " + litter + " daughters of " + TypeName(p.SlotType[b]) + " in " + PoolName(p.SlotPool[b]));
            }
            // a red cell loading O2 in the lung loop and unloading it in an organ loop
            // scan flat out for a red cell that really goes venous -> lung -> arterial -> organ within 30 ticks, then replay the world
            // (deterministic) to the start of that trip and follow it at x1 (about a tick a second), so loading and unloading both show
            int red = -1, t0 = w.Tick, tEnd = -1; long ru = -1;
            {
                var stage = new int[p.Cap]; var uid0 = new long[p.Cap];
                for (int s = 0; s < p.Cap; s++) { uid0[s] = p.Active[s] != 0 && p.SlotType[s] == Budget.TRedCell ? p.SlotUid[s] : -1; stage[s] = uid0[s] >= 0 && Cls(p.SlotPool[s]) == 0 ? 1 : 0; }
                for (int i = 0; i < 30 && ru < 0; i++)
                {
                    app.AdvanceTicks(1); p = app.Pop;
                    for (int s = 0; s < p.Cap && ru < 0; s++)
                    {
                        if (stage[s] == 0 || p.Active[s] == 0 || p.SlotUid[s] != uid0[s]) continue;
                        if (Cls(p.SlotPool[s]) == stage[s]) stage[s]++;
                        if (stage[s] == 4) { ru = uid0[s]; tEnd = w.Tick; }
                    }
                }
                if (ru >= 0) { Open("M0-reference", t0); p = app.Pop; o = app.Host.Obs; w = app.Host.W; red = SlotOf(ru); }
            }
            if (red < 0) fails.AppendLine("no red cell found going venous -> lung -> arterial -> organ within 30 ticks");
            else
            {
                Speed(1f);
                fig.AppendLine("redcell_o2: uid " + ru + " goes venous -> lung -> arterial -> organ between ticks " + t0 + " and " + tEnd + " (flat-out scan, then replay)");
                Seq("redcell_o2", tEnd - t0 + 6f, 1f, () => { int s = SlotOf(ru); return s >= 0 ? p.Pos[s] + Vector3.up * 0.3f : Vector3.zero; }, 7f, 35f, 40f,
                    () => { int s = SlotOf(ru); return s < 0 ? "-" : "shown " + PoolName(p.DispPool[s]) + ", kernel " + PoolName(p.SlotPool[s]) + ", Inv[O2] " + w.Inv[s * World.CS + S.O2] + ", " + p.AnimLabel(s); },
                    "red cell uid " + ru + ": passive O2 exchange (World.Inv[O2] change between ticks), blue motes in when it rises, out to the tissue when it falls");
            }
            // heart muscle contracting with its real Move work
            int hm = -1;
            for (int s = 0; s < p.Cap && hm < 0; s++) if (p.Active[s] != 0 && p.SlotType[s] == Budget.THeartMuscle) hm = s;
            if (hm >= 0)
            {
                var at = p.Pos[hm] + Vector3.up * 0.5f;
                Seq("heart", 8f, 0.5f, () => at, 5f, 40f, 20f, () => "rule " + RuleName(o.LastRule[hm]) + " at tick " + o.LastTick[hm] + ", PumpWorkPrev " + w.PumpWorkPrev + ", strength " + F(p.WorkStrength(hm)) + ", " + p.AnimLabel(hm),
                    "heart muscle uid " + p.SlotUid[hm] + ": Move on its own pool (HeartContractRest / Driven) each tick, beat strength = World.PumpWorkPrev / highest seen");
            }
            // a neuron sending drive pulses (Connect -> Lung / Heart)
            int ne = -1;
            for (int s = 0; s < p.Cap && ne < 0; s++) if (p.Active[s] != 0 && p.SlotType[s] == Budget.TNeuron) ne = s;
            if (ne >= 0)
            {
                var at = p.Pos[ne] + Vector3.up * 0.5f;
                Seq("neuron", 10f, 0.5f, () => at, 26f, 200f, 38f, () => "rule " + RuleName(o.LastRule[ne]) + " at tick " + o.LastTick[ne] + ", " + p.AnimLabel(ne),
                    "neuron uid " + p.SlotUid[ne] + " in " + PoolName(p.SlotPool[ne]) + ": Connect rules send NeuralDrive to the Lung / Heart tissue (cyan sparks towards that region)");
            }
            // a fat cell at its reserves now (high, healthy body)
            int fc = -1;
            for (int s = 0; s < p.Cap && fc < 0; s++) if (p.Active[s] != 0 && p.SlotType[s] == Budget.TFatCell) fc = s;
            if (fc >= 0)
            {
                Still("fat_high.png", p.Pos[fc] + Vector3.up * 0.5f, 4f, 30f, 18f);
                fig.AppendLine("fat_high.png: fat cell uid " + p.SlotUid[fc] + " StoredFat " + w.Inv[fc * World.CS + S.StoredFat] + " (design " + NeedLevels.Start(w.Reg.TypeById[Budget.TFatCell].B, S.StoredFat) + "), tick " + w.Tick);
            }
            // death by ageing
            int seen = -1;
            int ci = -1;
            for (int i = 0; i < 30 * 60 && ci < 0; i++) { app.Frame(1f / 30f); ci = NewCorpse((int)Cause.Age, false, ref seen); }
            if (ci < 0) fails.AppendLine("no ageing death within 60 s");
            else Death("death_age", ci, "lifespan reached (World.CDeathAge)");
            fig.AppendLine("visual update at " + p.ActiveCount + " creatures (healthy, x0.25, last frame): " + F(app.LastVisualMs) + " ms; particles alive " + p.Fx.Alive(p.Time) + ", emitted " + p.Fx.Emitted);
        }

        // ------------------------------------------------------------ S05 bleeding: removed skin cells, platelet plug, injury

        static void Bleeding()
        {
            Open("S05-bleeding", 118);
            var p = app.Pop;
            Speed(0.25f);
            int seen = -1, ci = -1;
            for (int i = 0; i < 30 * 30 && ci < 0; i++) { app.Frame(1f / 30f); ci = NewCorpse((int)Cause.Removed, false, ref seen); }
            if (ci < 0) fails.AppendLine("S05: no Removed death at the injury");
            else Death("death_removed", ci, "scenario removal of skin cells at the injury (S05, tick 120)");
            ci = -1;
            for (int i = 0; i < 30 * 30 && ci < 0; i++) { app.Frame(1f / 30f); ci = NewCorpse((int)Cause.Injury, true, ref seen); }
            if (ci < 0) fails.AppendLine("S05: no platelet plug");
            else
            {
                var c = p.Corpses[ci]; var at = c.Pos + Vector3.up * 0.3f; int skinB = PoolOfCorpse(c);
                Seq("wound_platelets", 10f, 0.5f, () => at, 6f, 60f, 35f, () => "platelets used in the plug so far " + p.Plugs + ", Skin capillary Damage " + app.Host.W.Signal(skinB, Sig.Damage),
                    "S05 wound: platelets in the breached Skin capillary are used up in the plug (DefenseClot: cause Injury in Skin.B), first plug uid " + c.Uid + " at tick " + app.Host.Tick);
            }
            ci = -1;
            for (int i = 0; i < 30 * 30 && ci < 0; i++) { app.Frame(1f / 30f); ci = NewCorpse((int)Cause.Injury, false, ref seen); }
            if (ci < 0) fails.AppendLine("S05: no non-platelet injury death");
            else Death("death_injury", ci, "bled out through the breach (DefenseClot, cause Injury)");
        }

        static int PoolOfCorpse(Corpse c) { var w = app.Host.W; for (int l = 0; l < w.Comps.Length; l++) if (w.Comps[l].Id == Budget.CSkin) return 3 * l; return 0; }

        // ------------------------------------------------------------ S06 infection: phagocytes engulf the pathogen

        static void Infection()
        {
            Open("S06-infection", 130);
            var p = app.Pop; var o = app.Host.Obs;
            Speed(0.25f);
            int ph = Wait(30 * 60, () => { for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && p.SlotType[s] == Budget.TPhagocyte && (o.LastRule[s] == 400 || o.LastRule[s] == 407) && p.Act[s] == ActKind.Defend && p.ActProgress(s) >= 0f) return s; return -1; });
            if (ph < 0) { fails.AppendLine("S06: no phagocyte attacking within 60 s"); return; }
            long pu = p.SlotUid[ph]; int pool = p.SlotPool[ph];
            var at = p.Pos[ph] + Vector3.up * 0.4f;
            Seq("infection_phagocyte", 10f, 0.5f, () => at, 5f, 50f, 30f, () => { int s = SlotOf(pu); return s < 0 ? "-" : "rule " + RuleName(o.LastRule[s]) + ", pathogen load " + app.Host.W.Pathogen[pool] + ", " + p.AnimLabel(s); },
                "S06: phagocyte uid " + pu + " in " + PoolName(pool) + " runs KillPathogen (Defend): pathogen load falls; dark motes are drawn in");
        }

        // ------------------------------------------------------------ E02-spec0: the gut free rider, from day 1 to failure

        static int Held(World w, int s) => w.Inv[s * World.CS + S.Glucose] + w.Inv[s * World.CS + S.AminoAcid] + w.Inv[s * World.CS + S.FattyAcid];

        static void FreeRider()
        {
            Open("E02-spec0", 60);
            var p = app.Pop; var w = app.Host.W;
            // build each creature's real record of specialist work (CreaturePopulation.Generous) tick by tick
            for (int t = 0; t < 90; t++) { app.AdvanceTicks(1); p = app.Pop; }
            // gut absorption: a generous reference cell beside a free rider, both with a record
            int a = -1, b = -1, nRef = 0, nFree = 0, nExp = 0;
            for (int t = 0; t < 120 && b < 0; t++)
            {
                if (t > 0) { app.AdvanceTicks(1); p = app.Pop; }
                for (int s = 0; s < p.Cap && b < 0; s++)
                {
                    if (p.Active[s] == 0 || p.SlotType[s] != Budget.TGutLining) continue;
                    if (w.CLineage[s] != 1) { if (t == 0) nFree++; continue; }
                    if (t == 0) nRef++;
                    if (p.Generous[s] < 0.6f) continue;               // a reference cell with a generous record
                    nExp++;
                    float best = 1e9f;
                    for (int k = 0; k < p.Cap; k++)
                        if (p.Active[k] != 0 && p.SlotType[k] == Budget.TGutLining && w.CLineage[k] != 1 && p.Generous[k] >= 0f && p.Generous[k] < 0.3f)
                        { float d = (p.Pos[k] - p.Pos[s]).sqrMagnitude; if (d < best && d < 16f) { best = d; a = s; b = k; } }
                }
            }
            fig.AppendLine("E02 gut at tick " + w.Tick + ": reference " + nRef + ", free rider " + nFree + ", exporting reference sightings " + nExp);
            if (b < 0) fails.AppendLine("E02: no reference / free-rider gut pair");
            else
            {
                long ua = p.SlotUid[a], ub = p.SlotUid[b];
                int ea = 0, eb = 0;
                p.Fx.Log = (s, rule, what) => { if (rule >= 230 && rule <= 233) { if (p.SlotUid[s] == ua) ea++; else if (p.SlotUid[s] == ub) eb++; } };
                Speed(1f);     // x1: about one tick a second, so exports (several per minute per reference cell) fall in the window
                var at = (p.Pos[a] + p.Pos[b]) * 0.5f + Vector3.up * 0.4f;
                Seq("gut_pair", 30f, 1f, () => at, 5.5f, 20f, 32f,
                    () => { int sa = SlotOf(ua), sb = SlotOf(ub); return "reference " + (sa < 0 ? "-" : RuleName(app.Host.Obs.LastRule[sa]) + " held G+AA+FA " + Held(w, sa) + " record " + F(p.Generous[sa])) + " exports " + ea + " | free rider " + (sb < 0 ? "-" : RuleName(app.Host.Obs.LastRule[sb]) + " held G+AA+FA " + Held(w, sb) + " record " + F(p.Generous[sb])) + " exports " + eb; },
                    "E02-spec0 tick " + w.Tick + ": reference gut cell uid " + ua + " (lineage 1, specialist 1000) beside free rider uid " + ub + " (lineage 2, specialist 0); export particles only for GutExport* rules that fired");
                p.Fx.Log = null;
                fig.AppendLine("gut_pair export bursts: reference " + ea + ", free rider " + eb);
                if (ea == 0 || eb != 0) fails.AppendLine("gut_pair: expected exports only from the reference cell (" + ea + " / " + eb + ")");
            }
            // stages without the overlay: day 1, 8 and 16
            foreach (int day in new[] { 1, 8, 16 })
            {
                int target = day * 1440;
                if (w.Tick < target) { app.AdvanceTicks(target - w.Tick); p = app.Pop; }
                if (app.Host.Dead) { fails.AppendLine("E02 body dead before day " + day); break; }
                long ex = 0;
                p.Fx.Log = (s, rule, what) => { if (rule >= 230 && rule <= 233) ex++; };
                p.FxRange = 1e9f;
                Speed(1f);
                for (int i = 0; i < 30 * 6; i++) app.Frame(1f / 30f);
                p.Fx.Log = null; p.FxRange = 55f;
                long fat = 0; int fatN = 0, gutRef = 0, gutFree = 0;
                for (int s = 0; s < w.High; s++)
                {
                    if (w.CAlive[s] == 0) continue;
                    if (w.CType[s] == Budget.TFatCell) { fat += w.Inv[s * World.CS + S.StoredFat]; fatN++; }
                    if (w.CType[s] == Budget.TGutLining) { if (w.CLineage[s] == 2) gutFree++; else gutRef++; }
                }
                var gut = Array.Find(app.Layout.Regions, r => r.Name == "Gut");
                var heart = Array.Find(app.Layout.Regions, r => r.Name == "Heart");
                var gc = new Vector3(gut.Center.x, app.Layout.HeightAt(gut.Center.x, gut.Center.y), gut.Center.y);
                var hc = new Vector3(heart.Center.x, app.Layout.HeightAt(heart.Center.x, heart.Center.y), heart.Center.y);
                string tag = "day" + day.ToString("00");
                Still("gutrun_" + tag + "_gut.png", gc, 26f, 20f, 45f);
                Still("gutrun_" + tag + "_heart.png", hc, 14f, 20f, 35f);
                Still("gutrun_" + tag + "_body.png", new Vector3(app.Layout.BodyCenter.x, 0f, app.Layout.BodyCenter.y), 150f, 0f, 60f);
                int fc = -1;
                for (int s = 0; s < p.Cap && fc < 0; s++) if (p.Active[s] != 0 && p.SlotType[s] == Budget.TFatCell) fc = s;
                if (fc >= 0 && day == 16) Still("fat_low.png", p.Pos[fc] + Vector3.up * 0.5f, 4f, 30f, 18f);
                fig.AppendLine("gut free-rider run " + tag + " (tick " + w.Tick + ", no overlay): gut lining reference " + gutRef + " / free rider " + gutFree
                    + "; export particle bursts in 6 s at x1 " + ex + "; StoredFat in " + fatN + " fat cells " + fat + (fatN > 0 ? " (mean " + fat / fatN + ")" : "")
                    + "; PumpWorkPrev " + w.PumpWorkPrev + "; live " + w.Live + (fc >= 0 && day == 16 ? "; fat_low.png uid " + p.SlotUid[fc] + " StoredFat " + w.Inv[fc * World.CS + S.StoredFat] : ""));
            }
            // death by energy failure late in the run: find the tick flat out, then replay it slowly
            int found = -1; long e0 = p.DeathsByCause[(int)Cause.Energy];
            for (int i = 0; i < 4000 && !app.Host.Dead; i++)
            {
                app.AdvanceTicks(1);
                if (app.Pop.DeathsByCause[(int)Cause.Energy] > e0) { found = app.Host.Tick; break; }
            }
            if (found < 0) { fails.AppendLine("E02: no energy death found by tick " + app.Host.Tick); return; }
            Open("E02-spec0", found - 2);
            p = app.Pop;
            Speed(0.25f);
            int seen = -1, ci = -1;
            for (int i = 0; i < 30 * 20 && ci < 0; i++) { app.Frame(1f / 30f); ci = NewCorpse((int)Cause.Energy, false, ref seen); }
            if (ci < 0) fails.AppendLine("E02: replay did not show the energy death at tick " + found);
            else Death("death_energy", ci, "energy failure (ATP below critical) late in the free-rider run");
        }
    }
}
