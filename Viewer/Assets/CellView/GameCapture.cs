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
    /// <summary>Scripted game-shell captures (GAME_UI.md): `CellularLife.exe -cellgame-capture DIR` (windowed, not -batchmode:
    /// IMGUI only renders to a real back buffer) plays through the menu, gestation, the adult start, a miracle, possession, an
    /// omen and an end of life, saves full-window screenshots (HUD included) and performance figures, then quits (exit 0 on PASS).
    /// It drives the same calls as the player (StartGame, Arm/Cast, SubmitTracked, RequestStep, StartForward).</summary>
    public sealed partial class ViewerBehaviour
    {
        string captureDir;

        void StartCaptureIfAsked()
        {
            var args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++) if (args[i] == "-cellgame-capture") captureDir = args[i + 1];
            if (captureDir != null) StartCoroutine(CaptureRun(captureDir));
        }


        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator Shot(string dir, string name, StringBuilder log, StringBuilder fails)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            string path = Path.Combine(dir, name + ".png");
            File.WriteAllBytes(path, tex.EncodeToPNG());
            var px = tex.GetPixels32(); double sum = 0; int n = 0;
            for (int i = 0; i < px.Length; i += 11) { sum += (px[i].r + px[i].g + px[i].b) / 765.0; n++; }
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "{0}.png {1}x{2}, mean luminance {3:0.000}, tick {4}, {5}", name, tex.width, tex.height, sum / n, App.Host.Tick, App.Host.IsGame ? GameTime.AgeText(App.Host.W) : App.Host.Preset));
            if (sum / n < 0.02) fails.AppendLine(name + " looks blank");
            Destroy(tex);
        }

        IEnumerator WaitUntil(System.Func<bool> cond, int maxFrames)
        {
            for (int i = 0; i < maxFrames && !cond(); i++) yield return null;
        }

        /// <summary>Steps flat out (AdvanceTicks, no drawing) until a decision is pending, the life ends or the tick limit.</summary>
        void AdvanceToDecision(int limit)
        {
            var h = App.Host;
            while (!h.WaitingForDecision && !h.Over && h.Tick < limit) App.AdvanceTicks(System.Math.Min(1440, limit - h.Tick));
        }

        string DecisionText(Decision d)
        {
            var g = App.Host.Game; var sb = new StringBuilder();
            sb.Append("decision #" + d.Number + " at " + GameSession.TickText(d.Tick) + ", " + d.PinchId + ", " + d.Region + ": \"" + d.Message + "\"; power " + g.PowerMilli / 1000 + "; options:");
            for (int i = 0; i < d.Options.Length; i++) sb.Append(" [" + (i == d.NothingIndex ? 4 : i + 1) + "] " + d.Options[i].Name + " (" + d.Options[i].Cost + (g.CanAfford(i) ? "" : ", unaffordable") + ")");
            return sb.ToString();
        }

        /// <summary>U1 campaign capture: campaign seed 5, run until each decision is raised (generous caps: the schedule and the
        /// detector are tuned elsewhere, so no decision time is assumed). Miracle at the first decision, Do Nothing at the second. The end screen comes from a staged
        /// lethal thin-air branch of the same body (GameSession.Branch, the laboratory's API), which raises its own decision.</summary>
        IEnumerator CampaignCapture(string dir, StringBuilder log, StringBuilder fails, System.Action<bool> done)
        {
            var inv = CultureInfo.InvariantCulture;
            const ulong seed = 5;
            NewCampaign(seed);
            var h = App.Host; var g = h.Game;
            if (!IsCampaign) { fails.AppendLine("Guardian did not start a campaign"); done(false); yield break; }
            yield return Frames(150);
            yield return Shot(dir, "c01_conception", log, fails);
            log.AppendLine("campaign seed " + seed + ": step " + CampaignStep + " (" + CampaignSpeed.Label(CampaignStep) + "), developed regions " + DevelopedRegions.Count);

            // the slowest step: the world keeps moving between ticks
            SetCampaignSpeed(1);
            int t0 = h.Tick; float anim0 = App.Pop.Time;
            yield return Frames(180);
            yield return Shot(dir, "c02_speed_slowest", log, fails);
            log.AppendLine(string.Format(inv, "slowest step ({0}): {1} ticks in {2:0.0} s of animation", CampaignSpeed.Label(1), h.Tick - t0, App.Pop.Time - anim0));

            // to the first decision at x15
            SetCampaignSpeed(7);
            var sw = Stopwatch.StartNew();
            AdvanceToDecision(200 * Budget.TicksPerDay);
            sw.Stop();
            log.AppendLine(string.Format(inv, "flat out to the first decision: tick {0} in {1:0.0} s", h.Tick, sw.Elapsed.TotalSeconds));
            if (!h.WaitingForDecision) { fails.AppendLine("no first decision by day 200" + (h.Over ? " (died: " + h.W.DeathCause + ")" : "")); done(false); yield break; }
            var d = g.PendingDecision;
            log.AppendLine(DecisionText(d));
            yield return Frames(90);
            int tWait = h.Tick;
            yield return Shot(dir, "c03_decision_pending", log, fails);
            if (h.Tick != tWait) fails.AppendLine("the clock moved while a decision was pending");
            // a narrower window
            Screen.SetResolution(1100, 800, FullScreenMode.Windowed);
            yield return Frames(40);
            yield return Shot(dir, "c03n_decision_narrow", log, fails);
            Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            yield return Frames(40);
            // choose the first affordable miracle
            int pick = -1;
            for (int b = 0; b < 3 && pick < 0; b++) { int o = DecisionButtons.OptionOf(d, b); if (o >= 0 && g.CanAfford(o)) pick = b; }
            if (pick < 0) { fails.AppendLine("no affordable miracle at the first decision"); done(false); yield break; }
            int p0 = g.PowerMilli, hist = g.History.Count;
            if (!ChooseButton(pick)) { fails.AppendLine("ChooseButton refused an affordable miracle"); done(false); yield break; }
            yield return WaitUntil(() => g.History.Count > hist, 600);
            yield return Frames(12);
            var cmd = g.History.Count > hist ? g.History[g.History.Count - 1] : null;
            log.AppendLine("chose button " + (pick + 1) + ": " + (cmd != null ? cmd.ToString() : "NOT APPLIED") + "; power " + p0 / 1000 + " -> " + g.PowerMilli / 1000 + "; resumed at step " + CampaignStep + " (before the decision " + SpeedBeforeDecision + ")");
            if (cmd == null || cmd.Status != CmdStatus.Done) fails.AppendLine("the chosen miracle did not resolve Done");
            if (CampaignStep != 7) fails.AppendLine("did not resume at the speed before the decision");
            yield return Shot(dir, "c04_after_choice", log, fails);

            // Change View on two organs (smooth glides)
            int regions = 0;
            for (int k = 0; k < 12 && regions < 2; k++)
            {
                ChangeView();
                if (CurrentView.Kind != ViewKind.Region) continue;
                regions++;
                yield return Frames(110);
                string rn = App.Layout.Regions[CurrentView.Region].Name;
                yield return Shot(dir, "c0" + (4 + regions) + "_view_" + rn.ToLowerInvariant(), log, fails);
                log.AppendLine("change view -> " + rn + " (developed: " + string.Join(", ", DevelopedNames()) + "), glide finished " + !Gliding);
            }
            if (regions < 2) fails.AppendLine("Change View found fewer than two developed regions");

            // a selected creature with its name, then a second click (the first-person hook, no effect yet)
            int cell = -1;
            if (CurrentView.Kind == ViewKind.Region)
                for (int i = 0; i < App.Pop.Cap && cell < 0; i++)
                    if (App.Pop.Active[i] != 0 && h.W.IsAlive(i) && h.W.PoolOf(i) / 3 == CurrentView.Region) cell = i;
            for (int i = 0; i < App.Pop.Cap && cell < 0; i++) if (App.Pop.Active[i] != 0 && h.W.IsAlive(i)) cell = i;
            if (cell < 0) { fails.AppendLine("no creature to select"); done(false); yield break; }
            SetCampaignSpeed(CampaignSpeed.Start);
            App.Selection.Select(cell, App.Pop.SlotUid[cell]); CampaignClick(-1);
            App.View.LookAt(App.Pop.Pos[cell], 24f, App.View.Yaw, 50f);
            yield return Frames(40);
            yield return Shot(dir, "c07_creature_selected", log, fails);
            string expect = CreatureNames.Of(seed, h.Obs.Uid[cell]);
            log.AppendLine("selected slot " + cell + ": \"" + SelectedName + "\" (CreatureNames.Of " + expect + ")");
            if (SelectedName != expect) fails.AppendLine("selected name differs from CreatureNames.Of");
            // U3: the second click enters its first-person view (GameCapture.FirstPerson.cs)
            {
                var e = FirstPersonShots(dir, log, fails); while (e.MoveNext()) yield return e.Current;
                log.AppendLine("second click on the same creature: hook raised " + SecondClicks + " time(s)");
            }

            // ordinary speeds, then the fastest step, with the existing aggregation
            App.Selection.Clear(); Views.Replace(ViewEntry.Overview); GlideTo(ViewEntry.Overview); FinishGlide();
            {
                var e = OrdinarySpeeds(log); while (e.MoveNext()) yield return e.Current;
            }
            SetCampaignSpeed(CampaignSpeed.Max);
            long s0 = h.TotalTicksStepped; var ws = Stopwatch.StartNew(); int frames = 0; double fsum = 0;
            while (ws.Elapsed.TotalSeconds < 4.0 && !h.WaitingForDecision && !h.Over) { yield return null; frames++; fsum += Time.unscaledDeltaTime; }
            yield return Shot(dir, "c08_speed_fast", log, fails);
            log.AppendLine(string.Format(inv, "fastest step at {0}: {1:0} ticks/s, {2:0.0} frames/s (frame {3:0.0} ms), {4} creatures", GameTime.AgeText(h.W), (h.TotalTicksStepped - s0) / ws.Elapsed.TotalSeconds, frames / ws.Elapsed.TotalSeconds, fsum / System.Math.Max(1, frames) * 1000, h.W.Live));

            // the second decision: Do Nothing
            SetCampaignSpeed(9);
            sw.Restart();
            AdvanceToDecision(h.Tick + 300 * Budget.TicksPerDay);
            sw.Stop();
            log.AppendLine(string.Format(inv, "flat out to the second decision: tick {0} in {1:0.0} s", h.Tick, sw.Elapsed.TotalSeconds));
            if (!h.WaitingForDecision) { fails.AppendLine("no second decision within 300 days" + (h.Over ? " (died: " + h.W.DeathCause + ")" : "")); done(false); yield break; }
            d = g.PendingDecision;
            log.AppendLine(DecisionText(d));
            yield return Frames(60);
            yield return Shot(dir, "c09_decision2_pending", log, fails);
            {
                var e = FirstPersonDecisionShot(dir, log, fails, d); while (e.MoveNext()) yield return e.Current;
            }
            p0 = g.PowerMilli; int nd = g.Decisions.Count;
            if (!ChooseButton(3)) fails.AppendLine("Do Nothing was refused");
            yield return Frames(30);
            log.AppendLine("chose Do Nothing: power " + p0 / 1000 + " -> " + g.PowerMilli / 1000 + ", decisions answered " + g.Decisions.Count + ", resumed at step " + CampaignStep);
            if (g.Decisions.Count != nd + 1 || g.Decisions[g.Decisions.Count - 1].MiracleId != null) fails.AppendLine("Do Nothing was not recorded");
            yield return Shot(dir, "c10_after_nothing", log, fails);

            // the Esc menu
            OpenPause(); yield return Frames(8);
            yield return Shot(dir, "c11_esc_menu", log, fails);
            Resume();

            // end of life with the retry button: a staged branch of this body (the CampaignTests womb recipe, which raises a
            // decision, then the mother's air nearly gone for days until the body fails)
            int s1 = h.Tick + 300, s2 = s1 + 8 * 60;
            var plan = new System.Collections.Generic.List<Challenge>
            {
                new Challenge { Kind = ChallengeKind.MaternalHypoxia, Level = 300, Warn = s1 - Budget.TicksPerDay, Start = s1, End = s2 },
                new Challenge { Kind = ChallengeKind.MaternalShortage, Level = 30, Warn = s1 - Budget.TicksPerDay, Start = s1, End = s1 + 2 * Budget.TicksPerDay },
                new Challenge { Kind = ChallengeKind.MaternalHypoxia, Level = 30, Warn = s2 - Budget.TicksPerDay, Start = s2, End = s2 + 6 * Budget.TicksPerDay },
            };
            var cfg = GameConfig.Campaign(seed); cfg.Detect.WombFrom = 0;
            var staged = GameSession.Branch(cfg, Checkpoint.Load(Registry.Default, Checkpoint.Save(h.W)), plan);
            StartGame(staged, GuardianSpeed, null);
            h = App.Host; g = h.Game;
            int answered = 0;
            for (int guard = 0; guard < 400 && !h.Over; guard++)
            {
                AdvanceToDecision(h.Tick + 120);
                if (h.WaitingForDecision) { ChooseButton(3); answered++; }
            }
            log.AppendLine("staged womb stress, then the mother's air at 3 %: " + (h.Over ? "died at " + GameTime.AgeText(h.W) + ", " + h.W.DeathCause : "still alive") + "; decisions answered with Do Nothing " + answered + "; last decision save " + (g.LastDecisionSave != null));
            yield return WaitUntil(() => screen == GameScreen.EndOfLife, 600);
            yield return Frames(20);
            if (screen != GameScreen.EndOfLife) fails.AppendLine("no end screen in the campaign");
            if (g.LastDecisionSave == null) fails.AppendLine("no last decision to return to");
            yield return Shot(dir, "c12_end_retry", log, fails);
            // the retry restores the staged branch's own session at its last decision (power as it was then)
            int savedPower = GameSession.Load(g.LastDecisionSave).PowerMilli;
            if (ReturnToLastDecision())
            {
                yield return Frames(60);
                log.AppendLine("return to the last decision: pending " + (App.Host.WaitingForDecision ? DecisionText(App.Host.Game.PendingDecision) : "NONE") + "; stage card " + (stageCard < 5f ? "SHOWN" : "not shown"));
                if (!App.Host.WaitingForDecision) fails.AppendLine("return to the last decision did not restore a pending decision");
                if (stageCard < 5f) fails.AppendLine("the stage title card replayed on the retry");
                if (App.Host.Game.PowerMilli != savedPower) fails.AppendLine("the retry shows power " + App.Host.Game.PowerMilli + ", the saved session had " + savedPower);
                yield return Shot(dir, "c13_retry_pending", log, fails);
            }
            else fails.AppendLine("ReturnToLastDecision returned nothing");
            done(true);
        }

        System.Collections.Generic.IEnumerable<string> DevelopedNames() { foreach (int r in DevelopedRegions) yield return App.Layout.Regions[r].Name; }

        IEnumerator CaptureRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder(); var fails = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            yield return Frames(30);
            log.AppendLine("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType + ", version " + GameSaves.Version);
            var h = App.Host;
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cellgame-growth-only") >= 0)
            {
                var gr = GrowthCapture(dir, log, fails);
                while (gr.MoveNext()) yield return gr.Current;
                goto End;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cellgame-campaign-only") >= 0)
            {
                var e = CampaignCapture(dir, log, fails, r => { });
                while (e.MoveNext()) yield return e.Current;
                goto End;
            }
            if (System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-cellgame-video-only") >= 0)
            {
                var e = VideoCapture(dir, log, fails);
                while (e.MoveNext()) yield return e.Current;
                goto End;
            }

            // 1 main menu and help
            OpenMainMenu();
            yield return Frames(40);
            yield return Shot(dir, "01_menu", log, fails);
            helpOpen = true; yield return Frames(5);
            yield return Shot(dir, "02_help", log, fails);
            helpOpen = false;

            // 1b the campaign (U1): seven buttons, two decisions answered by script, views, speeds, a named creature, the Esc
            // menu, and an end screen with "return to the last decision"
            {
                bool ok = true;
                var e = CampaignCapture(dir, log, fails, r => ok = r);
                while (e.MoveNext()) yield return e.Current;
                if (!ok) goto End;
            }
            h = App.Host;

            // 1c U2: the world grows into existence (GameCapture.Growth.cs)
            {
                var gr = GrowthCapture(dir, log, fails);
                while (gr.MoveNext()) yield return gr.Current;
            }

            // 2 gestation HUD: Guardian seed 1, grown flat out to day 4, then x4 with the heart selected
            NewGame(GameMode.Guardian, 1);
            h = App.Host; h.Paused = true;
            var sw = Stopwatch.StartNew();
            App.AdvanceTicks(4 * Budget.TicksPerDay + 600 - (int)h.Tick);
            sw.Stop();
            log.AppendLine(string.Format(inv, "gestation flat out (viewer AdvanceTicks, no rendering): {0} ticks in {1:0.0} s = {2:0} ticks/s, live {3}", h.Tick, sw.Elapsed.TotalSeconds, h.Tick / sw.Elapsed.TotalSeconds, h.W.Live));
            int heart = h.W.LocalOfCompSafe(Budget.CHeart);
            App.SelectRegion(heart); App.LookAtRegion(heart);
            h.SpeedIndex = GuardianSpeed; h.Paused = false;
            yield return Frames(120);
            yield return Shot(dir, "03_gestation_hud", log, fails);

            // 3 after birth: the adult-crisis start (bundled save, day 290)
            var adult = GameSaves.TryLoadAdult(out string why);
            if (adult == null) { fails.AppendLine("no adult save: " + why); log.AppendLine("adult save missing: " + why); goto End; }
            StartGame(adult, LoadSpeed, "Adult crisis start: age 25, the trials of adulthood lie ahead");
            h = App.Host;
            yield return Frames(150);
            int liver = h.W.LocalOfCompSafe(Budget.CLiver);
            App.SelectRegion(liver);
            yield return Frames(30);
            yield return Shot(dir, "04_adult_hud", log, fails);

            // performance: x15 frame time, then max speed (alerts ignored) for 6 s
            {
                double fsum = 0, fmax = 0, vis = 0; int frames = 0;
                for (int i = 0; i < 180; i++) { yield return null; fsum += Time.unscaledDeltaTime; fmax = System.Math.Max(fmax, Time.unscaledDeltaTime); vis += App.LastVisualMs; frames++; }
                log.AppendLine(string.Format(inv, "x15 at age 25 ({0} creatures, {1} instances): frame mean {2:0.0} ms, max {3:0.0} ms, visual update mean {4:0.00} ms", h.W.Live, App.Renderer.InstancesDrawn, fsum / frames * 1000, fmax * 1000, vis / frames));
                h.OnAlert = SimHost.AlertPolicy.Off; h.SpeedIndex = SimHost.Speeds.Length - 1;
                long t0 = h.TotalTicksStepped; var ws = Stopwatch.StartNew(); frames = 0; fsum = 0;
                while (ws.Elapsed.TotalSeconds < 6.0 && !h.Over) { yield return null; frames++; fsum += Time.unscaledDeltaTime; }
                double secs = ws.Elapsed.TotalSeconds; long ticks = h.TotalTicksStepped - t0;
                log.AppendLine(string.Format(inv, "max speed in the viewer (turbo budget {0} ms): {1} ticks in {2:0.0} s = {3:0} ticks/s, {4:0.0} frames/s (frame {5:0.0} ms); 80 campaign years would take {6:0.0} min", h.TurboStepMs, ticks, secs, ticks / secs, frames / secs, fsum / frames * 1000, GameTime.TargetYears * (double)GameTime.TicksPerYear / (ticks / secs) / 60));
                h.OnAlert = SimHost.AlertPolicy.Pause; h.SpeedIndex = LoadSpeed; h.Paused = true; h.ClearAlertStop();
            }
            if (h.Over) { fails.AppendLine("the adult died during the speed test"); goto End; }
            OpenPause(); yield return Frames(5);
            yield return Shot(dir, "05_pause_menu", log, fails);
            Resume(); h.Paused = true;

            // 4 a miracle: Nourish (glucose) on the liver: preview, then the cast and its burst
            liver = h.W.LocalOfCompSafe(Budget.CLiver);
            App.SelectRegion(liver); App.LookAtRegion(liver);
            option[(int)Power.Nourish] = 0; Arm(0); UpdatePreview();
            yield return Frames(20);
            yield return Shot(dir, "06_miracle_preview", log, fails);
            int before = h.Game.History.Count;
            Cast();
            h.SpeedIndex = System.Array.IndexOf(SimHost.Speeds, 4f); h.Paused = false;
            yield return WaitUntil(() => h.Game.History.Count > before, 600);
            h.Paused = true;
            yield return Frames(14);
            var cmd = h.Game.History.Count > before ? h.Game.History[h.Game.History.Count - 1] : null;
            log.AppendLine("cast: " + (cmd != null ? cmd.ToString() : "NOT APPLIED"));
            if (cmd == null || cmd.Status != CmdStatus.Done) fails.AppendLine("the Nourish cast did not resolve Done");
            yield return Shot(dir, "07_miracle_cast", log, fails);
            armed = -1;

            // 5 possession: a gut tissue creature with actions, possessed through the toolbar path, then one order
            int cell = -1; var w = h.W; int gut = w.LocalOfCompSafe(Budget.CGut);
            for (int i = 0; i < w.HighWater && cell < 0; i++)
                if (w.IsAlive(i) && w.PoolOf(i) == gut * 3 + 1 && w.RuleIdsOf(i).Length > 1 && i < App.Pop.Cap && App.Pop.Active[i] != 0) cell = i;
            for (int i = 0; i < w.HighWater && cell < 0; i++) if (w.IsAlive(i) && w.RuleIdsOf(i).Length > 1 && App.Pop.Active[i] != 0) cell = i;
            if (cell < 0) { fails.AppendLine("no creature to possess"); goto End; }
            App.Selection.Select(cell, App.Pop.SlotUid[cell]); App.SelectedRegion = -1; App.RefreshPanel();
            Arm(9); UpdatePreview(); Cast();
            h.RequestStep();
            yield return WaitUntil(() => w.PossessedCell == cell, 600);
            if (w.PossessedCell != cell) { fails.AppendLine("possession did not take"); goto End; }
            var pos = App.Pop.Pos[cell];
            App.View.LookAt(pos, 14f, 30f, 42f);
            yield return Frames(20);
            if (possActions.Count > 0)
            {
                SubmitTracked(Possession.Order(possActions[0].RuleId), -1);
                h.RequestStep();
                yield return WaitUntil(() => lastOrder != null, 600);
            }
            yield return Frames(20);
            log.AppendLine("possessed slot " + cell + " (" + w.Reg.TypeById[w.TypeIdOf(cell)].Name + "), actions " + possActions.Count + ", last order: " + lastOrder);
            yield return Shot(dir, "08_possession", log, fails);
            SubmitTracked(Possession.Release(), -1); h.RequestStep();
            yield return WaitUntil(() => w.PossessedCell < 0, 600);
            App.Selection.Clear();

            // 6 an omen: flat out to the tick before the next challenge's warning, then one step with alerts set to pause
            var nx = h.Game.Next();
            if (nx == null) { fails.AppendLine("no next challenge"); goto End; }
            sw.Restart();
            int ahead = nx.Warn - h.Tick - 1;
            if (ahead > 0) App.AdvanceTicks(ahead);
            sw.Stop();
            log.AppendLine(string.Format(inv, "adult flat out to the omen (viewer AdvanceTicks): {0} ticks in {1:0.0} s = {2:0} ticks/s, live {3}", ahead, sw.Elapsed.TotalSeconds, ahead / System.Math.Max(0.001, sw.Elapsed.TotalSeconds), h.W.Live));
            if (h.Over) { fails.AppendLine("died before the omen: " + h.W.DeathCause); goto End; }
            Feed.Toasts.Clear();
            h.Paused = true; h.RequestStep();
            yield return WaitUntil(() => h.Tick >= nx.Warn, 600);
            App.View.Overview();
            yield return Frames(30);
            log.AppendLine("omen alert: " + (h.AlertStop != null ? h.AlertStop.ToString() : "none") + "; paused " + h.Paused);
            if (h.AlertStop == null || !h.AlertStop.Key.StartsWith("warn")) fails.AppendLine("the omen did not stop playback");
            yield return Shot(dir, "09_omen_alert", log, fails);

            // 7 end of life: a Sandbox life smitten in the womb (every creature, one command each) shows the end screen
            NewGame(GameMode.Sandbox, 7);
            h = App.Host; h.Paused = true;
            App.AdvanceTicks(2 * Budget.TicksPerDay);
            w = h.W; int smites = 0;
            for (int i = 0; i < w.HighWater; i++) if (w.IsAlive(i)) { SubmitTracked(new Command { Power = Power.Smite, Cell = i, CellBorn = w.BornTickOf(i) }, -1); smites++; }
            h.RequestStep();
            yield return WaitUntil(() => screen == GameScreen.EndOfLife, 900);
            yield return Frames(20);
            log.AppendLine("end of life after " + smites + " smites: " + (h.Over ? h.W.DeathCause + ", " + h.Game.DeathKind() : "still alive") + ", screen " + screen);
            if (screen != GameScreen.EndOfLife) fails.AppendLine("no end-of-life screen");
            yield return Shot(dir, "10_end_of_life", log, fails);

            // 8 U3: about 45 s of real play recorded (video_play/, play.mp4 by viewer-check)
            {
                var e = VideoCapture(dir, log, fails);
                while (e.MoveNext()) yield return e.Current;
            }

        End:
            bool pass = fails.Length == 0;
            log.AppendLine(pass ? "GAME CAPTURE PASS" : "GAME CAPTURE FAIL\n" + fails);
            File.WriteAllText(Path.Combine(dir, "game_capture.txt"), log.ToString());
            UnityEngine.Debug.Log("CellView game capture:\n" + log);
            yield return Frames(2);
            Application.Quit(pass ? 0 : 1);
        }
    }
}
