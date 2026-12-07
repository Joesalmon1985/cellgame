using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace CellView.EditorTools
{
    /// <summary>Windows player build (VIEWER.md D6) into Viewer/Builds/Windows/ (ignored by git). The shaders are loaded by name
    /// from Assets/CellView/Resources, which a build always includes; the one scene is the viewer scene.</summary>
    public static class ViewerBuild
    {
        public static string BuildDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "Windows"));
        public const string ExeName = "CellViewer.exe";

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
            var opts = new BuildPlayerOptions
            {
                scenes = new[] { ViewerCapture.ScenePath },
                locationPathName = Path.Combine(BuildDir, ExeName),
                target = BuildTarget.StandaloneWindows64,
                options = BuildOptions.None,
            };
            PlayerSettings.productName = "Cellular Life viewer";
            PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
            PlayerSettings.defaultScreenWidth = 1600; PlayerSettings.defaultScreenHeight = 1000;
            PlayerSettings.runInBackground = true;
            var report = BuildPipeline.BuildPlayer(opts);
            var s = report.summary;
            Debug.Log("CellView build: " + s.result + ", " + s.totalSize / (1024 * 1024) + " MB, " + s.totalTime.TotalSeconds.ToString("0") + " s, " + opts.locationPathName);
            Directory.CreateDirectory(ViewerCapture.OutDir);
            File.WriteAllText(Path.Combine(ViewerCapture.OutDir, "build.txt"), "build " + s.result + ", size " + s.totalSize + " bytes, time " + s.totalTime.TotalSeconds.ToString("0") + " s, errors " + s.totalErrors + ", output " + opts.locationPathName + "\n");
            return s.result == BuildResult.Succeeded;
        }
    }
}
