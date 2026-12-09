using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Cell.Sim;
using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>Save files (GameSession.Save / Load) in Application.persistentDataPath/saves, the bundled adult-crisis start and
    /// the version line. Pure file handling; the session itself owns the save format.</summary>
    public static class GameSaves
    {
        public const string Ext = ".cgsave";
        public const int AdultDay = 290;
        public const string AdultFile = "sandbox-adult-crisis-d290" + Ext;   // O1: a Sandbox scenario (free miracles), not a Guardian start

        public static string SaveDir => Path.Combine(Application.persistentDataPath, "saves");

        public sealed class Entry { public string Path, Name; public DateTime When; public long Bytes; }

        /// <summary>Writes the session to a new file named after mode, seed and age. Returns the path.</summary>
        public static string Save(GameSession g, string dir = null)
        {
            dir = dir ?? SaveDir;
            Directory.CreateDirectory(dir);
            string age = g.W.Tick < GameTime.BirthTick ? "gest-d" + g.W.Tick / Budget.TicksPerDay : "age" + Math.Max(0, GameTime.AgeTenths(g.W)) / 10;
            string name = g.Cfg.Mode.ToString().ToLowerInvariant() + "-s" + g.Cfg.Seed + "-" + age + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + Ext;
            string path = System.IO.Path.Combine(dir, name);
            File.WriteAllBytes(path, g.Save());
            return path;
        }

        public static GameSession Load(string path) => GameSession.Load(File.ReadAllBytes(path));

        public static List<Entry> List(string dir = null)
        {
            dir = dir ?? SaveDir;
            var l = new List<Entry>();
            if (!Directory.Exists(dir)) return l;
            foreach (var f in Directory.GetFiles(dir, "*" + Ext))
            {
                var fi = new FileInfo(f);
                l.Add(new Entry { Path = f, Name = System.IO.Path.GetFileNameWithoutExtension(f), When = fi.LastWriteTime, Bytes = fi.Length });
            }
            l.Sort((a, b) => b.When.CompareTo(a.When));
            return l;
        }

        // ------------------------------------------------------------------ adult crisis start

        /// <summary>The shipped save (StreamingAssets, written by ViewerBuild) and the cache a player run writes when it had to
        /// generate one itself.</summary>
        public static string BundledAdult => System.IO.Path.Combine(Application.streamingAssetsPath, AdultFile);
        public static string CachedAdult => System.IO.Path.Combine(Application.persistentDataPath, AdultFile);

        /// <summary>Loads the adult-crisis start from the bundle or the cache. Null (with the reason) if neither loads: a missing
        /// file, or a save written by another kernel version.</summary>
        public static GameSession TryLoadAdult(out string why)
        {
            why = "";
            foreach (var p in new[] { BundledAdult, CachedAdult })
            {
                if (!File.Exists(p)) { why += System.IO.Path.GetFileName(p) + " missing at " + System.IO.Path.GetDirectoryName(p) + "; "; continue; }
                try { var g = Load(p); if (!g.Ended) return g; why += p + " holds an ended life; "; }
                catch (Exception e) { why += p + ": " + e.Message + "; "; }
            }
            return null;
        }

        /// <summary>The adult-crisis world: a Sandbox game (free miracles, O1), seed 1, no intervention, run headless to the end of day 290
        /// (age 25), as `cell-run game --save-at 290`.</summary>
        public static byte[] GenerateAdult(Action<float> progress = null, Func<bool> cancelled = null)
        {
            var g = GameSession.New(new GameConfig { Mode = GameMode.Sandbox, Seed = 1 });
            int end = AdultDay * Budget.TicksPerDay;
            while (g.W.Tick < end && !g.Ended)
            {
                g.Step();
                g.NewAlerts.Clear();
                if ((g.W.Tick & 255) == 0) { progress?.Invoke(g.W.Tick / (float)end); if (cancelled != null && cancelled()) return null; }
            }
            return g.Save();
        }

        /// <summary>Generates the adult start on a worker thread (only while nothing else steps a kernel world), then writes
        /// the cache. Poll <see cref="Progress"/>, <see cref="Done"/> and <see cref="Error"/>.</summary>
        public sealed class AdultJob
        {
            public volatile float Progress;
            public volatile bool Done, Cancel;
            public string Error;
            public readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
            readonly string cache = CachedAdult;

            public AdultJob()
            {
                var t = new Thread(Run) { IsBackground = true, Name = "Cellular Life adult save", Priority = System.Threading.ThreadPriority.BelowNormal };
                t.Start();
            }

            void Run()
            {
                try
                {
                    var bytes = GenerateAdult(p => Progress = p, () => Cancel);
                    if (bytes != null) { Directory.CreateDirectory(System.IO.Path.GetDirectoryName(cache)); File.WriteAllBytes(cache, bytes); }
                    else Error = "cancelled";
                }
                catch (Exception e) { Error = e.Message; }
                Done = true;
            }
        }

        // ------------------------------------------------------------------ version

        static string version;
        /// <summary>The version line: StreamingAssets/version.txt (written by ViewerBuild from git), else the editor marker.</summary>
        public static string Version
        {
            get
            {
                if (version != null) return version;
                version = "development (editor)";
                try
                {
                    string p = System.IO.Path.Combine(Application.streamingAssetsPath, "version.txt");
                    if (File.Exists(p)) version = File.ReadAllText(p).Trim();
                }
                catch (Exception) { }
                return version;
            }
        }
    }
}
