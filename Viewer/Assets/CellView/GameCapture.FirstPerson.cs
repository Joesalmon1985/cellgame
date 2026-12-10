using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>U3 capture parts: first-person stills (entering, walking, riding a vessel, back out, at a decision, a death seen
    /// from inside and the return), a staged emergence (a newborn whose mother is not shown), frame times at ordinary speeds,
    /// and a short video of real play (frame dumps; viewer-check turns them into an mp4 with ffmpeg).</summary>
    public sealed partial class ViewerBehaviour
    {
        string FpLine()
        {
            var fp = App.FirstPerson;
            return string.Format(CultureInfo.InvariantCulture, "first person: {0}, uid {1}, slot {2}, \"{3}\", eye {4}, eye above ground {5:0.00}, view {6}, depth {7}",
                fp.State, fp.Uid, fp.Slot, FirstPersonCaption, fp.CameraPos, fp.CameraPos.y - App.Layout.HeightAt(fp.CameraPos.x, fp.CameraPos.z), CurrentView, Views.Depth);
        }

        /// <summary>After c07 (a creature selected in a region view): the second click enters its eyes; a walk; a blood rider; back.</summary>
        IEnumerator FirstPersonShots(string dir, StringBuilder log, StringBuilder fails)
        {
            var before = CurrentView; var c = App.View;
            var f0 = c.Focus; float d0 = c.Distance, y0 = c.Yaw, p0 = c.Pitch;
            int hist = App.Host.Game.History.Count;
            CampaignClick(App.Selection.Uid);
            if (CurrentView.Kind != ViewKind.FirstPerson) { fails.AppendLine("the second click did not enter first person"); yield break; }
            yield return Frames(14);
            yield return Shot(dir, "f01_fp_entering", log, fails);
            yield return Frames(30);
            log.AppendLine("  " + FpLine());
            var p = App.Pop; var w = App.Host.W; var L = App.Layout;
            // a ground walker on a journey (walking, not riding)
            // on foot: a resident stepping about its own ground first (journeys often turn into blood rides), else a journey
            // within one region
            // (immune cells are left out: they walk a few steps, then take the blood)
            bool OnFoot(int s, int pass) => p.Active[s] != 0 && p.Swimming[s] == 0 && p.BudStart[s] < 0f && !w.Reg.TypeById[w.TypeIdOf(s)].Light
                && !w.Reg.TypeById[w.TypeIdOf(s)].Name.Contains("Lymph") &&!w.Reg.TypeById[w.TypeIdOf(s)].Name.Contains("Phag")
                && App.Growth.RevealedAt(p.Pos[s].x, p.Pos[s].z)
                && (pass == 2 ? p.LegCount[s] > 0 || p.Speed[s] > 0.05f : pass == 1 ? p.LegCount[s] > 0 && p.SlotPool[s] / 3 == p.DispPool[s] / 3 : p.LegCount[s] == 0 && p.Speed[s] > 0.3f);
            // the creature that covered most ground on foot over a second at x4 (none of the time in a fluid)
            int walker = -1;
            {
                SetCampaignSpeed(6);
                var start = new Vector3[p.Cap]; var uidAt = new long[p.Cap]; var ok = new bool[p.Cap];
                for (int s = 0; s < p.Cap; s++) { ok[s] = OnFoot(s, 2) || (p.Active[s] != 0 && p.Swimming[s] == 0 && !w.Reg.TypeById[w.TypeIdOf(s)].Light); start[s] = p.Pos[s]; uidAt[s] = p.SlotUid[s]; }
                for (int f = 0; f < 40; f++)
                {
                    yield return null;
                    for (int s = 0; s < p.Cap; s++) if (ok[s] && (p.Active[s] == 0 || p.SlotUid[s] != uidAt[s] || p.Swimming[s] != 0)) ok[s] = false;
                }
                float bestD = 0.25f;
                for (int s = 0; s < p.Cap; s++)
                {
                    if (!ok[s] || !App.Growth.RevealedAt(p.Pos[s].x, p.Pos[s].z) || w.Reg.TypeById[w.TypeIdOf(s)].Name.Contains("Phag") || w.Reg.TypeById[w.TypeIdOf(s)].Name.Contains("Lymph")) continue;
                    float d = new Vector2(p.Pos[s].x - start[s].x, p.Pos[s].z - start[s].z).magnitude;
                    if (d > bestD) { bestD = d; walker = s; }
                }
                SetCampaignSpeed(5);
                if (walker >= 0) { EnterFirstPerson(walker, p.SlotUid[walker]); log.AppendLine("  walker moved " + bestD.ToString("0.0", CultureInfo.InvariantCulture) + " units in 40 frames at x4"); }
            }
            if (walker >= 0)
            {
                yield return Frames(60);
                log.AppendLine("  walker " + w.Reg.TypeById[w.TypeIdOf(App.FirstPerson.Slot >= 0 ? App.FirstPerson.Slot : walker)].Name + ": " + FpLine());
                yield return Shot(dir, "f02_fp_walker_on_foot", log, fails);
            }
            else log.AppendLine("  no creature walking on foot at this moment");
            // a blood rider in a channel: the "riding the current" view, then on until it reaches another region
            int rider = -1;
            for (int s = 0; s < p.Cap && rider < 0; s++)
                if (p.Active[s] != 0 && p.Swimming[s] != 0 && p.LegCount[s] > 0 && p.DispPool[s] >= 0 && App.Growth.RevealedAt(p.Pos[s].x, p.Pos[s].z)
                    && L.HeightAt(p.Pos[s].x, p.Pos[s].z) < p.Pos[s].y + 0.3f) rider = s;   // in transit, in an open channel (not under ground)
            for (int s = 0; s < p.Cap && rider < 0; s++)
                if (p.Active[s] != 0 && p.Swimming[s] != 0 && p.DispPool[s] >= 0 && App.Growth.RevealedAt(p.Pos[s].x, p.Pos[s].z)) rider = s;
            if (rider >= 0)
            {
                EnterFirstPerson(rider, p.SlotUid[rider]);
                SetCampaignSpeed(6); yield return Frames(90);   // under way, so it looks along its travel
                // on until it rides an open channel (some stretches of its route run under tissue with no channel drawn)
                for (int k = 0; k < 900 && App.FirstPerson.Slot >= 0; k++)
                {
                    int cs = App.FirstPerson.Slot; var fp = p.Pos[cs];
                    if (L.HeightAt(fp.x, fp.z) < fp.y + 0.3f && App.Growth.RevealedAt(fp.x, fp.z)) break;
                    if (App.Host.WaitingForDecision) ChooseButton(3);
                    yield return null;
                }
                SetCampaignSpeed(5);
                yield return Frames(30);
                int rs = App.FirstPerson.Slot;
                if (rs >= 0)
                {
                    log.AppendLine("  rider " + w.Reg.TypeById[w.TypeIdOf(rs)].Name + ": " + FpLine() + ", riding " + App.FirstPerson.Riding);
                    yield return Shot(dir, "f03_fp_riding_blood", log, fails);
                    int from = p.DispPool[rs] / 3;
                    SetCampaignSpeed(6);
                    int f = 0;
                    for (; f < 1500 && App.FirstPerson.Active && App.FirstPerson.Slot >= 0; f++)
                    {
                        int cs = App.FirstPerson.Slot;
                        if (p.DispPool[cs] >= 0 && p.DispPool[cs] / 3 != from && p.LegCount[cs] == 0) break;
                        if (App.Host.WaitingForDecision) ChooseButton(3);
                        yield return null;
                    }
                    SetCampaignSpeed(5);
                    yield return Frames(3);   // as it comes in
                    if (App.FirstPerson.Active && App.FirstPerson.Slot >= 0)
                    {
                        int cs = App.FirstPerson.Slot;
                        log.AppendLine("  rider from " + L.Regions[from].Name + " to " + L.Regions[Mathf.Max(0, p.DispPool[cs]) / 3].Name + " after " + f + " frames at x4: " + FpLine());
                        yield return Shot(dir, "f03b_fp_rider_arrives", log, fails);
                    }
                    else log.AppendLine("  the rider was lost on the way");
                }
            }
            else log.AppendLine("  no blood rider on grown ground to ride with");
            ChangeView();
            yield return Frames(60);
            log.AppendLine("  change view: back to " + CurrentView + " (was " + before + "), first person " + App.FirstPerson.State);
            if (CurrentView.Kind != before.Kind || CurrentView.Region != before.Region) fails.AppendLine("Change View did not return to the view before first person");
            if (c.Focus.x != f0.x || c.Focus.z != f0.z || c.Distance != d0 || c.Yaw != y0 || c.Pitch != p0) fails.AppendLine("the observer camera moved during first person");
            if (App.Host.Game.History.Count != hist) fails.AppendLine("first person sent a command");
            yield return Shot(dir, "f04_fp_back", log, fails);
        }

        /// <summary>At a pending decision: in the eyes of a resident of the speaking organ (or anyone), the buttons and the cue.</summary>
        IEnumerator FirstPersonDecisionShot(string dir, StringBuilder log, StringBuilder fails, Decision d)
        {
            var p = App.Pop; int local = App.Host.W.LocalOfCompSafe(d.Comp), who = -1;
            for (int s = 0; s < p.Cap && who < 0; s++) if (p.Active[s] != 0 && p.DispPool[s] >= 0 && p.DispPool[s] / 3 == local && p.Swimming[s] == 0) who = s;
            for (int s = 0; s < p.Cap && who < 0; s++) if (p.Active[s] != 0 && p.Swimming[s] == 0) who = s;
            if (who < 0 || !EnterFirstPerson(who, p.SlotUid[who])) { fails.AppendLine("no creature to see the decision through"); yield break; }
            yield return Frames(80);
            log.AppendLine("  at the decision: " + FpLine() + "; clock waits " + App.Host.WaitingForDecision);
            yield return Shot(dir, "f05_fp_decision", log, fails);
            ChangeView();
            yield return Frames(50);
        }

        /// <summary>Before birth: in the eyes of a placental creature, which the kernel removes at birth (Cause.Removed): its
        /// death seen from inside, then the glide back to the view before.</summary>
        IEnumerator FirstPersonDeath(string dir, StringBuilder log, StringBuilder fails)
        {
            var h = App.Host; var p = App.Pop; int outer = h.W.LocalOfCompSafe(Budget.CEmbryoOuter), who = -1;
            for (int s = 0; s < p.Cap && who < 0; s++) if (p.Active[s] != 0 && p.DispPool[s] >= 0 && p.DispPool[s] / 3 == outer && p.Swimming[s] == 0) who = s;
            if (who < 0) { log.AppendLine("  no placental creature to follow into the birth"); yield break; }
            var before = CurrentView;
            EnterFirstPerson(who, p.SlotUid[who]);
            string name = CreatureNames.Of(h.Game.Cfg.Seed, p.SlotUid[who]);
            SetCampaignSpeed(6);
            for (int f = 0; f < 3000 && App.FirstPerson.State != FirstPersonView.Phase.Dying && App.FirstPerson.Active && !h.Over; f++)
            {
                if (h.WaitingForDecision) ChooseButton(3);
                yield return null;
            }
            if (App.FirstPerson.State != FirstPersonView.Phase.Dying) { fails.AppendLine("the followed placental creature did not die at birth"); yield break; }
            SetCampaignSpeed(5);
            log.AppendLine("  " + name + " died at " + GameTime.AgeText(h.W) + " (tick " + h.Tick + "); " + FpLine());
            yield return Frames(45);
            yield return Shot(dir, "f06_fp_death", log, fails);
            yield return WaitUntil(() => App.FirstPerson.State == FirstPersonView.Phase.Off, 400);
            yield return Frames(10);
            log.AppendLine("  after the death: view " + CurrentView + " (was " + before + "), first person " + App.FirstPerson.State);
            if (CurrentView.Kind == ViewKind.FirstPerson || CurrentView.Kind != before.Kind) fails.AppendLine("the death did not return to the previous view");
            yield return Shot(dir, "f07_fp_death_return", log, fails);
            SetCampaignSpeed(0);
        }

        /// <summary>U3: a newborn whose mother is not shown, staged deterministically: the host steps until a birth, and the
        /// birth event is handed to the population without its mother (OtherSlot -1: as when she is not shown, e.g. born and
        /// gone within one frame). The population then raises the daughter out of inhabited ground. Two stills.</summary>
        IEnumerator StagedEmergence(string dir, StringBuilder log, StringBuilder fails)
        {
            var h = App.Host; var p = App.Pop;
            SetCampaignSpeed(0);
            yield return Frames(2);
            int slot = -1; long uid = -1;
            for (int k = 0; k < 600 && slot < 0 && !h.WaitingForDecision; k++)
            {
                h.Advance(1);
                var ev = h.FrameEvents;
                for (int i = 0; i < ev.Count; i++)
                    if (ev[i].Kind == ObsKind.Birth && ev[i].OtherSlot >= 0)
                    {
                        var e = ev[i]; e.OtherSlot = -1; e.OtherUid = -1; ev[i] = e;
                        if (slot < 0) { slot = e.Slot; uid = e.Uid; }
                    }
            }
            if (slot < 0) { fails.AppendLine("no birth to stage an emergence with"); yield break; }
            long n0 = p.Emerged;
            yield return null;   // the next frame applies the events: the daughter rises
            if (p.FirstFrom[slot] != CreaturePopulation.FromGround || p.SlotUid[slot] != uid) { fails.AppendLine("the staged newborn did not rise out of the ground"); yield break; }
            App.View.LookAt(p.Pos[slot], 14f, 0f, 38f);
            yield return Frames(3);
            yield return Shot(dir, "e3_staged_emerging", log, fails);
            yield return Frames(80);
            yield return Shot(dir, "e4_staged_emerged", log, fails);
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "  staged emergence: slot {0} ({1}) in {2}, emerged {3} -> {4}, on grown ground {5}, height above ground {6:0.00}",
                slot, h.W.Reg.TypeById[h.W.CType[slot]].Name, App.Layout.Regions[Mathf.Max(0, p.DispPool[slot]) / 3].Name, n0, p.Emerged,
                App.Growth.RevealedAt(p.Pos[slot].x, p.Pos[slot].z), p.Pos[slot].y - App.Layout.HeightAt(p.Pos[slot].x, p.Pos[slot].z)));
            if (!App.Growth.RevealedAt(p.Pos[slot].x, p.Pos[slot].z)) fails.AppendLine("the staged newborn stands on ground not grown");
            App.View.Overview();
        }

        /// <summary>Frame times at x15 and x60 (ordinary speeds) for the log.</summary>
        IEnumerator OrdinarySpeeds(StringBuilder log)
        {
            var h = App.Host;
            foreach (int step in new[] { 7, 8 })
            {
                SetCampaignSpeed(step);
                yield return Frames(20);
                var ws = Stopwatch.StartNew(); int frames = 0; double fsum = 0, vis = 0; long t0 = h.TotalTicksStepped;
                while (ws.Elapsed.TotalSeconds < 3.0 && !h.WaitingForDecision && !h.Over) { yield return null; frames++; fsum += Time.unscaledDeltaTime; vis += App.LastVisualMs; }
                log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0} at {1}: {2:0.0} frames/s (frame {3:0.0} ms, visual update {4:0.00} ms), {5:0} ticks/s, {6} creatures",
                    CampaignSpeed.Label(step), GameTime.AgeText(h.W), frames / ws.Elapsed.TotalSeconds, fsum / System.Math.Max(1, frames) * 1000, vis / System.Math.Max(1, frames), (h.TotalTicksStepped - t0) / ws.Elapsed.TotalSeconds, h.W.Live));
            }
        }

        // ------------------------------------------------------------------ video

        int videoFrame; RenderTexture videoRt; Texture2D videoTex; string videoDir; float videoNext;
        const float VideoFps = 15f;

        /// <summary>Records the screen into videoDir at about VideoFps (960x540 jpg frames) until stopped.</summary>
        IEnumerator VideoGrab()
        {
            videoRt = new RenderTexture(960, 540, 0); videoTex = new Texture2D(960, 540, TextureFormat.RGB24, false);
            videoNext = 0f;
            while (videoDir != null)
            {
                yield return new WaitForEndOfFrame();
                if (videoDir == null) break;
                if (Time.unscaledTime < videoNext) continue;
                videoNext = Mathf.Max(videoNext + 1f / VideoFps, Time.unscaledTime - 0.5f / VideoFps);
                var shot = ScreenCapture.CaptureScreenshotAsTexture();
                Graphics.Blit(shot, videoRt);
                var prev = RenderTexture.active; RenderTexture.active = videoRt;
                videoTex.ReadPixels(new Rect(0, 0, 960, 540), 0, 0); videoTex.Apply(); RenderTexture.active = prev;
                File.WriteAllBytes(Path.Combine(videoDir, "f" + videoFrame.ToString("0000") + ".jpg"), videoTex.EncodeToJPG(88));
                videoFrame++;
                Destroy(shot);
            }
        }

        /// <summary>About 45 s of real play in the built player: conception growing, the first decision answered with a miracle,
        /// two Change View glides, then a first-person stretch and back. Frames go to DIR/video_play (viewer-check: play.mp4).</summary>
        IEnumerator VideoCapture(string dir, StringBuilder log, StringBuilder fails)
        {
            const ulong seed = 5;
            NewCampaign(seed);
            var h = App.Host; var g = h.Game;
            videoDir = Path.Combine(dir, "video_play"); Directory.CreateDirectory(videoDir);
            foreach (var f in Directory.GetFiles(videoDir)) File.Delete(f);
            videoFrame = 0;
            StartCoroutine(VideoGrab());
            var wall = Stopwatch.StartNew();
            // conception: the founder and its first daughters, the ground spreading (x60, then x240)
            yield return Frames(60);
            SetCampaignSpeed(8);
            for (float t = 0; t < 6f; t += Time.unscaledDeltaTime) yield return null;
            SetCampaignSpeed(9);
            for (float t = 0; t < 6f; t += Time.unscaledDeltaTime) { if (h.WaitingForDecision) break; yield return null; }
            // a cut to the first decision (flat out, not recorded)
            string pausedDir = videoDir; videoDir = null; yield return null;
            AdvanceToDecision(200 * Budget.TicksPerDay);
            if (!h.WaitingForDecision) { fails.AppendLine("video: no decision to answer"); yield break; }
            App.Pop.Reconcile(); App.View.Overview();
            videoDir = pausedDir; StartCoroutine(VideoGrab());
            SetCampaignSpeed(7);
            for (float t = 0; t < 5f; t += Time.unscaledDeltaTime) yield return null;
            var d = g.PendingDecision; int pick = 3;
            for (int b = 0; b < 3; b++) { int o = DecisionButtons.OptionOf(d, b); if (o >= 0 && g.CanAfford(o)) { pick = b; break; } }
            ChooseButton(pick);
            log.AppendLine("video: decision #" + d.Number + " (" + d.PinchId + ") answered with button " + (pick + 1) + " (" + d.Options[DecisionButtons.OptionOf(d, pick)].Name + ")");
            for (float t = 0; t < 4f; t += Time.unscaledDeltaTime) yield return null;
            // Change View twice
            for (int k = 0; k < 2; k++) { ChangeView(); for (float t = 0; t < 3.2f; t += Time.unscaledDeltaTime) yield return null; }
            // first person: a resident of this region, clicked twice
            var p = App.Pop; int who = -1;
            for (int s = 0; s < p.Cap && who < 0; s++)
                if (p.Active[s] != 0 && p.Swimming[s] == 0 && (CurrentView.Kind != ViewKind.Region || p.DispPool[s] / 3 == CurrentView.Region)) who = s;
            if (who >= 0)
            {
                SetCampaignSpeed(6);
                App.Selection.Select(who, p.SlotUid[who]); CampaignClick(-1);
                for (float t = 0; t < 1.5f; t += Time.unscaledDeltaTime) yield return null;
                CampaignClick(App.Selection.Uid);
                for (float t = 0; t < 12f; t += Time.unscaledDeltaTime) { if (h.WaitingForDecision) ChooseButton(3); yield return null; }
                ChangeView();
                for (float t = 0; t < 3f; t += Time.unscaledDeltaTime) yield return null;
            }
            videoDir = null;
            yield return Frames(3);
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "video: {0} frames ({1:0.0} s at {2} fps) in {3:0.0} s of wall time -> {4}", videoFrame, videoFrame / VideoFps, VideoFps, wall.Elapsed.TotalSeconds, pausedDir));
            if (videoFrame < 300) fails.AppendLine("video: only " + videoFrame + " frames");
        }
    }
}
