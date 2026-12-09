using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace CellView.EditorTools
{
    /// <summary>Windows player build (VIEWER.md D6, GAME_UI.md) into Viewer/Builds/Windows/ (ignored by git): CellularLife.exe,
    /// windowed 1600x900, opening on the main menu. Before building it writes StreamingAssets (ignored by git): version.txt from
    /// git, and the adult-crisis save (a Guardian game, seed 1, grown headless to day 290) made with cell-run when its exe is
    /// built, else in the editor. The shaders are loaded by name from Assets/CellView/Resources, which a build always includes.</summary>
    public static class ViewerBuild
    {
        public static string BuildDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Windows"));
        public const string ExeName = "CellularLife.exe";
        public static string StreamingDir => Path.Combine(Application.dataPath, "StreamingAssets");

        [MenuItem("CellView/Build Windows player")]
        public static void BuildMenu() { Build(); }

        /// <summary>-executeMethod CellView.EditorTools.ViewerBuild.BuildBatch: exits 0 when the build succeeded.</summary>
        public static void BuildBatch()
        {
            int code = 1;
            try { code = Build() ? 0 : 1; }
            catch (Exception e) { Debug.LogError("CellView build failed: " + e); }
            EditorApplication.Exit(code);
        }

        public static bool Build()
        {
            Directory.CreateDirectory(BuildDir);
            foreach (var sh in new[] { "CellView/Flesh", "CellView/Creature" })
                if (Shader.Find(sh) == null) { Debug.LogError("CellView build: shader missing " + sh); return false; }
            string version = WriteVersion();
            if (!EnsureAdultSave(out string saveNote)) return false;
            AssetDatabase.Refresh();
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ViewerCapture.ScenePath },
                locationPathName = Path.Combine(BuildDir, ExeName),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            PlayerSettings.productName = "Cellular Life";
            PlayerSettings.bundleVersion = "0.1-mvp";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600; PlayerSettings.defaultScreenHeight = 900;
            PlayerSettings.resizableWindow = true;
            PlayerSettings.runInBackground = true;
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            Debug.Log("CellView build: " + s.result + ", " + s.totalSize / (1024 * 1024) + " MB, " + s.totalTime.TotalSeconds.ToString("0") + " s, " + opts.locationPathName);
            Directory.CreateDirectory(ViewerCapture.OutDir);
            File.WriteAllText(Path.Combine(ViewerCapture.OutDir, "build.txt"), "build " + s.result + ", size " + s.totalSize + " bytes, time " + s.totalTime.TotalSeconds.ToString("0") + " s, errors " + s.totalErrors + ", output " + opts.locationPathName + ", version " + version + ", " + saveNote + "\n");
            if (s.result == BuildResult.Succeeded) File.WriteAllText(Path.Combine(Path.GetDirectoryName(BuildDir), "README.txt"), Readme(version));
            return s.result == BuildResult.Succeeded;
        }

        static string Git(string args)
        {
            try
            {
                var psi = new ProcessStartInfo("git", args) { WorkingDirectory = ViewerCapture.RepoRoot, RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
                using (var p = Process.Start(psi)) { string o = p.StandardOutput.ReadToEnd().Trim(); p.WaitForExit(); return p.ExitCode == 0 ? o : null; }
            }
            catch (Exception) { return null; }
        }

        /// <summary>StreamingAssets/version.txt: branch, short commit (+ "dirty" with uncommitted changes) and build date.</summary>
        static string WriteVersion()
        {
            string commit = Git("rev-parse --short HEAD") ?? "unknown";
            string branch = Git("rev-parse --abbrev-ref HEAD") ?? "?";
            string dirty = string.IsNullOrEmpty(Git("status --porcelain --untracked-files=no")) ? "" : "+dirty";
            string v = "0.1-mvp " + branch + "@" + commit + dirty + ", built " + DateTime.Now.ToString("yyyy-MM-dd");
            Directory.CreateDirectory(StreamingDir);
            File.WriteAllText(Path.Combine(StreamingDir, "version.txt"), v + "\n");
            return v;
        }

        /// <summary>The bundled adult-crisis save. Regenerated when missing or when it no longer loads with this kernel.</summary>
        public static bool EnsureAdultSave(out string note)
        {
            Directory.CreateDirectory(StreamingDir);
            string dst = Path.Combine(StreamingDir, GameSaves.AdultFile);
            if (File.Exists(dst))
            {
                try
                {
                    var g = Cell.Sim.Game.GameSession.Load(File.ReadAllBytes(dst));
                    if (g.W.Tick == GameSaves.AdultDay * Cell.Sim.Budget.TicksPerDay && g.Cfg.Mode == Cell.Sim.Game.GameMode.Sandbox) { note = "adult save kept (" + new FileInfo(dst).Length + " bytes)"; return true; }
                }
                catch (Exception e) { Debug.Log("CellView build: adult save does not load (" + e.Message + "), regenerating"); }
            }
            var sw = Stopwatch.StartNew();
            string exe = Path.Combine(ViewerCapture.RepoRoot, "DotNet", "Cell.Run", "bin", "Release", "net10.0", "cell-run.exe");
            string tmp = Path.Combine(ViewerCapture.RepoRoot, "out", "viewer", "adult-save");
            if (File.Exists(exe))
            {
                Directory.CreateDirectory(tmp);
                var psi = new ProcessStartInfo(exe, "game --mode sandbox --seed 1 --save-at " + GameSaves.AdultDay + " --days " + GameSaves.AdultDay + " --out \"" + tmp + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
                using (var p = Process.Start(psi)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); }
                string made = Path.Combine(tmp, "game-d" + GameSaves.AdultDay + GameSaves.Ext);
                if (File.Exists(made))
                {
                    try { Cell.Sim.Game.GameSession.Load(File.ReadAllBytes(made)); File.Copy(made, dst, true); note = "adult save made by cell-run in " + sw.Elapsed.TotalSeconds.ToString("0") + " s"; return true; }
                    catch (Exception e) { Debug.Log("CellView build: cell-run save does not load in Unity (" + e.Message + "), generating in the editor"); }
                }
            }
            Debug.Log("CellView build: generating the adult save in the editor (a few minutes)");
            var bytes = GameSaves.GenerateAdult(p => EditorUtility.DisplayProgressBar("Cellular Life", "Growing the adult-crisis save", p));
            EditorUtility.ClearProgressBar();
            if (bytes == null) { note = "adult save FAILED"; Debug.LogError("CellView build: adult save failed"); return false; }
            File.WriteAllBytes(dst, bytes);
            note = "adult save made in the editor in " + sw.Elapsed.TotalSeconds.ToString("0") + " s";
            return true;
        }

        static string Readme(string version) =>
@"Cellular Life (MVP build " + version + @")
=========================================

Launch
  Windows/CellularLife.exe   (double-click; opens windowed at 1600x900 on the main menu; the window can be resized)
  Optional: CellularLife.exe -screen-width 1920 -screen-height 1080 -screen-fullscreen 1

Main menu
  Guardian                 a new life from one founding cell (enter a seed); limited miracle power that recharges with time
  Sandbox: adult crisis    a sandbox scenario with free miracles, from a bundled save at age 25 (day 290)
  Sandbox                  as Guardian but miracles are free; trials can be switched off
  Observer                 watch a life with no intervention, or open the scientific experiment presets
  Load game                saves made with Ctrl+S or the pause menu (Esc)

Playing
  One tick is one simulated minute. One life-year is 10 simulated days; birth comes after 40 days.
  Space pause, 1-9/0 speeds (x0.05 ... max), K fast-forward to the next alert, Y next life-year, T what alerts do.
  Click an organ or a creature, pick a miracle (F2-F11 or the toolbar), Enter to cast. P possesses the selected creature.
  H or F1 shows every key.

Files
  Saves: %USERPROFILE%\AppData\LocalLow\DefaultCompany\Cellular Life\saves\*.cgsave
  Log:   %USERPROFILE%\AppData\LocalLow\DefaultCompany\Cellular Life\Player.log
";
    }
}
