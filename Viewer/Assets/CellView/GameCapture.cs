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

        int CountFormed() { int c = 0; foreach (var f in App.Layout.Formed) if (f >= 0.99f) c++; return c; }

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

        IEnumerator CaptureRun(string dir)
        {
            Directory.CreateDirectory(dir);
            var log = new StringBuilder(); var fails = new StringBuilder();
            var inv = CultureInfo.InvariantCulture;
            Screen.SetResolution(1600, 900, FullScreenMode.Windowed);
            yield return Frames(30);
            log.AppendLine("window " + Screen.width + "x" + Screen.height + ", graphics " + SystemInfo.graphicsDeviceType + ", version " + GameSaves.Version);
            var h = App.Host;

            // 1 main menu and help
            OpenMainMenu();
            yield return Frames(40);
            yield return Shot(dir, "01_menu", log, fails);
            helpOpen = true; yield return Frames(5);
            yield return Shot(dir, "02_help", log, fails);
            helpOpen = false;

            // 2 gestation HUD: Guardian seed 1, grown flat out to day 4, then x4 with the heart selected
            NewGame(GameMode.Guardian, 1);
            h = App.Host; h.Paused = true;
            // embryo growth (Growth.cs): the speck at conception, then as the cells multiply and the organs form
            foreach (int at in new[] { 0, 120, 480, 1440, 2 * Budget.TicksPerDay })
            {
                if (at > h.Tick) App.AdvanceTicks(at - (int)h.Tick);
                yield return Frames(150);
                yield return Shot(dir, "02g_growth_t" + at.ToString("0000", inv), log, fails);
                log.AppendLine(string.Format(inv, "  growth: live {0}, size {1:0.000}, view {2:0.00}, reach {3}, formed organs {4}/{5}, vessels unformed {6:0.00}",
                    h.W.Live, App.Growth.Size, App.Growth.View, App.Layout.GrowReach == float.MaxValue ? "whole body" : App.Layout.GrowReach.ToString("0.0", inv),
                    CountFormed(), App.Layout.Formed.Length, App.Layout.VesselUnformed));
            }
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

        End:
            bool ok = fails.Length == 0;
            log.AppendLine(ok ? "GAME CAPTURE PASS" : "GAME CAPTURE FAIL\n" + fails);
            File.WriteAllText(Path.Combine(dir, "game_capture.txt"), log.ToString());
            UnityEngine.Debug.Log("CellView game capture:\n" + log);
            yield return Frames(2);
            Application.Quit(ok ? 0 : 1);
        }
    }
}
