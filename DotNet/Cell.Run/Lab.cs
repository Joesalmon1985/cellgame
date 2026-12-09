using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Cell.Sim;
using Cell.Sim.Game;

namespace Cell.Run
{
    /// <summary>`cell-run lab` (K1, GAMEPLAY.md section 3-C): maps the pinch points of Cell.Sim.Game.PinchPoints.
    /// The healthy campaign (GameSession, challenges off) is grown once per seed and checkpointed at the stage days
    /// (out/cell/lab/grow). Every experiment branches a fresh world from a copy of those bytes (GameSession.Branch), so no live
    /// session and no checkpoint file is ever changed. Per pinch point and seed, in parallel: a healthy control; the failure
    /// boundary by bisection between a survived and a fatal level; the deterioration onset by bisection; for lasting stresses
    /// the point of no return (the latest stress end that is still survived); endangered-state checkpoints of the fatal level
    /// (out/cell/lab/ckpt). Seeds 4 and 5 are added to a pinch point whose seeds disagree. Writes the catalogue
    /// (default docs/cellular/pinch_points.json), out/cell/lab/runs.csv and out/cell/lab/summary.txt.
    ///   --seeds 1,2,3  --only id1,id2  --threads N  --regrow  --catalogue PATH  --out DIR  --no-extra-seeds</summary>
    static class Lab
    {
        const int D = Budget.TicksPerDay, H = 60;
        /// <summary>Deviation of an indicator from its matched-control band, permille, at which it counts as a warning.</summary>
        public const int WarnDevPermille = 100;
        /// <summary>Back within this deviation counts as recovered.</summary>
        public const int RecoverDevPermille = 50;
        /// <summary>Extra cell deaths (not removal, injury or age) over the matched control that count as harm.</summary>
        public const int HarmCells = 10;

        sealed class RunRes
        {
            public int Level, EndOverride = -1, RunEnd, DeathTick = -1;
            public bool Died; public string Cause = "";
            public readonly List<int> Ticks = new List<int>();
            public readonly List<long[]> Vals = new List<long[]>();
            public long ValAt(int tick, Indicator i)
            {
                int k = Ticks.BinarySearch(tick); if (k < 0) k = Math.Max(0, ~k - 1);
                return Vals.Count == 0 ? 0 : Vals[Math.Min(k, Vals.Count - 1)][(int)i];
            }
        }

        sealed class Job
        {
            public PinchDef P; public int Seed;
            public RunRes Ctrl;
            public readonly SortedDictionary<int, RunRes> ByLevel = new SortedDictionary<int, RunRes>();
            public readonly List<RunRes> Pnr = new List<RunRes>();
            public int? Fatal, Survived, Onset, OnsetBelow; public int PnrSafe = -1, PnrFatal = -1;
            public readonly List<(string file, int tick, int level, string what)> Ckpts = new List<(string, int, int, string)>();
            public int Runs; public double WallSec;
        }

        static string outRoot = Path.Combine("out", "cell", "lab");
        static readonly ConcurrentDictionary<string, byte[]> ckCache = new ConcurrentDictionary<string, byte[]>();
        static readonly object growLock = new object();
        static readonly Dictionary<int, object> seedLocks = new Dictionary<int, object>();

        public static int Cmd(Dictionary<string, string> o)
        {
            if (o.ContainsKey("miracles")) return LabMiracles.Cmd(o);
            outRoot = Program.Opt(o, "out", outRoot);
            var seeds = Program.Opt(o, "seeds", "1,2,3").Split(',').Select(int.Parse).ToList();
            var only = Program.Opt(o, "only", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            int threads = Program.OptI(o, "threads", Math.Max(1, Environment.ProcessorCount - 2));
            bool regrow = o.ContainsKey("regrow"), extra = !o.ContainsKey("no-extra-seeds");
            string catPath = Program.Opt(o, "catalogue", Path.Combine("docs", "cellular", "pinch_points.json"));
            Directory.CreateDirectory(Path.Combine(outRoot, "grow")); Directory.CreateDirectory(Path.Combine(outRoot, "ckpt"));
            var pinches = PinchPoints.All.Where(p => only.Count == 0 || only.Contains(p.Id)).ToList();
            var sw = Stopwatch.StartNew();
            var popt = new ParallelOptions { MaxDegreeOfParallelism = threads };
            if (regrow) foreach (var f in Directory.GetFiles(Path.Combine(outRoot, "grow"))) File.Delete(f);
            Parallel.ForEach(seeds, popt, s => Grow(s));
            Console.WriteLine($"lab: grown seeds {string.Join(",", seeds)} ({sw.Elapsed.TotalSeconds:F0} s); {pinches.Count} pinch points, {threads} threads");

            var jobs = new List<Job>();
            foreach (var p in pinches) foreach (var s in seeds) jobs.Add(new Job { P = p, Seed = s });
            // longest first (gestation) so the wall time is not set by a late start
            Parallel.ForEach(jobs.OrderByDescending(j => j.P.CkptDay < Budget.LifeBirthDay ? 1 : 0), popt, j => Search(j));
            if (extra)
            {
                var more = new List<Job>();
                foreach (var p in pinches.Where(p => !p.Excess))
                {
                    var js = jobs.Where(j => j.P == p).ToList();
                    if (!Disagree(p, js)) continue;
                    foreach (int s in new[] { 4, 5 }) if (!seeds.Contains(s)) more.Add(new Job { P = p, Seed = s });
                }
                if (more.Count > 0)
                {
                    Console.WriteLine($"lab: seeds disagree on {string.Join(", ", more.Select(j => j.P.Id).Distinct())}; adding seeds 4 and 5");
                    Parallel.ForEach(more.Select(j => j.Seed).Distinct(), popt, s => Grow(s));
                    Parallel.ForEach(more, popt, j => Search(j));
                    jobs.AddRange(more);
                }
            }
            double wall = sw.Elapsed.TotalSeconds;
            WriteRuns(jobs);
            var summary = new List<string>();
            var cat = Catalogue(pinches, jobs, wall, summary);
            File.WriteAllText(catPath, cat);
            File.WriteAllLines(Path.Combine(outRoot, "summary.txt"), summary);
            foreach (var l in summary) Console.WriteLine(l);
            Console.WriteLine($"lab: {jobs.Sum(j => j.Runs)} runs in {wall:F0} s; catalogue {Path.GetFullPath(catPath)}");
            return 0;
        }

        // ------------------------------------------------------------------ growth

        public static string GrowPath(int seed, int day) => Path.Combine(outRoot, "grow", $"s{seed}-d{day}.ckpt");

        /// <summary>The healthy campaign (challenges off, campaign wear) to each stage day, checkpointed once per seed.</summary>
        static void Grow(int seed)
        {
            object lk; lock (growLock) { if (!seedLocks.TryGetValue(seed, out lk)) seedLocks[seed] = lk = new object(); }
            lock (lk)
            {
                var days = PinchPoints.CheckpointDays();
                if (days.All(d => File.Exists(GrowPath(seed, d)))) return;
                var g = GameSession.New(new GameConfig { Seed = (ulong)seed, Challenges = false });
                foreach (int d in days)
                {
                    g.RunUntil(d * D, false);
                    if (g.W.OrganismDead) throw new InvalidOperationException($"healthy campaign seed {seed} died before day {d}");
                    File.WriteAllBytes(GrowPath(seed, d), Checkpoint.Save(g.W));
                }
            }
        }

        static byte[] Ck(int seed, int day) => ckCache.GetOrAdd(seed + ":" + day, _ => File.ReadAllBytes(GrowPath(seed, day)));

        // ------------------------------------------------------------------ one experiment

        static RunRes Run(Job j, int level, int endOverride = -1, int runEnd = -1, int[] saveAt = null, string saveTag = null)
        {
            var p = j.P;
            var ck = Ck(j.Seed, p.CkptDay);
            var g = p.Branch((byte[])ck.Clone(), level, endOverride);
            var r = new RunRes { Level = level, EndOverride = endOverride, RunEnd = runEnd > 0 ? runEnd : p.RunEnd(level) };
            int from = p.Start - D;
            while (!g.Ended && g.W.Tick < r.RunEnd)
            {
                g.Step();
                int t = g.W.Tick;
                // hourly, every 10 ticks in the first day of the stress (fast failures)
                if (t >= from && (t % H == 0 || (t >= p.Start && t < p.Start + D && t % 10 == 0))) { r.Ticks.Add(t); r.Vals.Add(PinchIndicators.ReadAll(g.W)); }
                if (saveAt != null && Array.IndexOf(saveAt, t) >= 0)
                {
                    string f = Path.Combine(outRoot, "ckpt", $"{p.Id}-s{j.Seed}-L{level}-t{t}.ckpt");
                    File.WriteAllBytes(f, Checkpoint.Save(g.W));
                    lock (j.Ckpts) j.Ckpts.Add((f.Replace('\\', '/'), t, level, saveTag + (Array.IndexOf(saveAt, t) == 0 ? "first warning" : "midway to the point of no return")));
                }
            }
            r.Died = g.W.OrganismDead; if (r.Died) { r.DeathTick = g.W.DeathTick; r.Cause = g.W.DeathCause ?? ""; }
            j.Runs++;
            return r;
        }

        static RunRes At(Job j, int level)
        {
            if (!j.ByLevel.TryGetValue(level, out var r)) j.ByLevel[level] = r = Run(j, level);
            return r;
        }

        // ------------------------------------------------------------------ analysis helpers

        static long Floor(Indicator i) => i == Indicator.Pathogen ? 10000 : i == Indicator.VenUrea ? 1000 : 1;
        static bool IsDeathCount(Indicator i) => i >= Indicator.DeathsOxygen && i <= Indicator.DeathsStress;

        /// <summary>Matched-control band of an indicator over [from, to].</summary>
        static (long lo, long hi) Band(RunRes ctrl, Indicator i, int from, int to)
        {
            long lo = long.MaxValue, hi = long.MinValue;
            for (int k = 0; k < ctrl.Ticks.Count; k++) { int t = ctrl.Ticks[k]; if (t < from || t > to) continue; long v = ctrl.Vals[k][(int)i]; lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            if (lo == long.MaxValue) { lo = hi = 0; }
            return (lo, hi);
        }

        /// <summary>Deviation (permille) of a value outside the band in the given direction (0 inside).</summary>
        static long Dev(long v, (long lo, long hi) b, bool falls, Indicator i)
        {
            if (falls) return v < b.lo ? (b.lo - v) * 1000 / Math.Max(Math.Abs(b.lo), Floor(i)) : 0;
            return v > b.hi ? (v - b.hi) * 1000 / Math.Max(Math.Abs(b.hi), Floor(i)) : 0;
        }

        static long Extra(RunRes r, RunRes ctrl, Indicator i, int from, int to)
        {
            long a = r.ValAt(to, i) - r.ValAt(from, i), c = ctrl.ValAt(to, i) - ctrl.ValAt(from, i);
            return a - c;
        }

        static int LastTick(RunRes r) => r.Ticks.Count > 0 ? r.Ticks[r.Ticks.Count - 1] : 0;

        /// <summary>Indicator deviations of a gestation stress are judged before birth (the newborn's blood is another range);
        /// deaths are still counted to the run end.</summary>
        static int DevEnd(PinchDef p, int runEnd) => p.Start < LifePlanBirth ? Math.Min(runEnd, LifePlanBirth - 1) : runEnd;
        static readonly int LifePlanBirth = Budget.LifeBirthDay * D;

        static long MaxDev(Job j, RunRes r, Indicator i, bool falls)
        {
            int end = DevEnd(j.P, r.RunEnd);
            var b = Band(j.Ctrl, i, j.P.Start, end);
            long m = 0;
            for (int k = 0; k < r.Ticks.Count; k++) if (r.Ticks[k] >= j.P.Start && r.Ticks[k] <= end) m = Math.Max(m, Dev(r.Vals[k][(int)i], b, falls, i));
            return m;
        }

        static long ExtraStress(Job j, RunRes r) => Extra(r, j.Ctrl, Indicator.DeathsStress, j.P.Start, LastTick(r));

        static bool Harmed(Job j, RunRes r) => r.Died || ExtraStress(j, r) >= HarmCells || (!j.P.Instant && MaxDev(j, r, j.P.Primary, j.P.Falls) >= WarnDevPermille);

        /// <summary>First tick at or after the stress start when an indicator leaves its control band by the warning deviation
        /// (death counters: HarmCells extra deaths). -1 if never.</summary>
        static int FirstMove(Job j, RunRes r, Indicator i, bool falls)
        {
            int end = DevEnd(j.P, r.RunEnd);
            var b = Band(j.Ctrl, i, j.P.Start, end);
            long c0 = j.Ctrl.ValAt(j.P.Start, i), r0 = r.ValAt(j.P.Start, i);
            for (int k = 0; k < r.Ticks.Count; k++)
            {
                int t = r.Ticks[k]; if (t < j.P.Start) continue;
                if (!IsDeathCount(i) && t > end) break;
                if (IsDeathCount(i)) { if ((r.Vals[k][(int)i] - r0) - (j.Ctrl.ValAt(t, i) - c0) >= HarmCells) return t; }
                else if (Dev(r.Vals[k][(int)i], b, falls, i) >= WarnDevPermille) return t;
            }
            return -1;
        }

        static bool Recovered(Job j, RunRes r)
        {
            if (r.Died || r.Ticks.Count == 0) return false;
            int end = DevEnd(j.P, r.RunEnd);
            var b = Band(j.Ctrl, j.P.Primary, j.P.Start, end);
            return Dev(r.ValAt(end, j.P.Primary), b, j.P.Falls, j.P.Primary) < RecoverDevPermille;
        }

        // ------------------------------------------------------------------ the search for one pinch point and seed

        static bool Worse(PinchDef p, int a, int b) => p.HigherIsWorse ? a > b : a < b;   // a more severe than b
        static int Mid(PinchDef p, int a, int b) => (a + b) / 2;

        static void Search(Job j)
        {
            var sw = Stopwatch.StartNew();
            var p = j.P;
            int ctrlEnd = p.Excess ? p.ExcessLevels.Max(l => p.RunEnd(l)) : p.RunEnd(p.Max);
            j.Ctrl = Run(j, p.Healthy, -1, ctrlEnd);
            if (p.Excess) { foreach (int l in p.ExcessLevels) At(j, l); j.WallSec = sw.Elapsed.TotalSeconds; return; }

            // failure boundary: survived lo, fatal hi
            int lo = p.Healthy; int? hi = null;
            if (At(j, p.Mild).Died) hi = p.Mild;
            else
            {
                lo = p.Mild;
                if (At(j, p.Severe).Died) hi = p.Severe;
                else { lo = p.Severe; if (p.Max != p.Severe) { if (At(j, p.Max).Died) hi = p.Max; else lo = p.Max; } }
            }
            if (hi.HasValue)
                for (int it = 0; it < 8 && Math.Abs(hi.Value - lo) > p.Tol; it++)
                {
                    int m = Mid(p, lo, hi.Value); if (m == lo || m == hi.Value) break;
                    if (At(j, m).Died) hi = m; else lo = m;
                }
            j.Fatal = hi; j.Survived = lo;

            // deterioration onset: the least severe harmed level, between the healthy level and the most severe tried
            int? onHi = null;
            foreach (var kv in j.ByLevel.OrderBy(kv => p.HigherIsWorse ? kv.Key : -kv.Key)) if (Harmed(j, kv.Value)) { onHi = kv.Key; break; }
            if (onHi.HasValue)
            {
                int onLo = p.Healthy;
                foreach (var kv in j.ByLevel) if (Worse(p, onHi.Value, kv.Key) && Worse(p, kv.Key, onLo) && !Harmed(j, kv.Value)) onLo = kv.Key;
                for (int it = 0; it < 6 && Math.Abs(onHi.Value - onLo) > p.Tol; it++)
                {
                    int m = Mid(p, onLo, onHi.Value); if (m == onLo || m == onHi.Value) break;
                    if (Harmed(j, At(j, m))) onHi = m; else onLo = m;
                }
                j.Onset = onHi; j.OnsetBelow = onLo;
            }

            if (hi.HasValue)
            {
                var fr = j.ByLevel[hi.Value];
                int warn = FirstMove(j, fr, p.Primary, p.Falls);
                // point of no return: the latest end of a lasting stress that is still survived
                if (!p.Instant)
                {
                    int res = p.UnitTicks > 0 ? p.UnitTicks : p.Kind == ChallengeKind.LowOxygen || p.Kind == ChallengeKind.MaternalHypoxia ? 10 : p.Kind == ChallengeKind.MaternalShortage ? H : D;
                    int safe = p.Start, fatal = Math.Min(p.StressEnd(hi.Value), fr.DeathTick > 0 ? fr.DeathTick : int.MaxValue);
                    fatal = p.Start + (fatal - p.Start + res - 1) / res * res;
                    for (int it = 0; it < 7 && fatal - safe > res; it++)
                    {
                        int m = p.Start + ((safe + fatal) / 2 - p.Start) / res * res;
                        if (m <= safe || m >= fatal) break;
                        var pr = Run(j, hi.Value, m); j.Pnr.Add(pr);
                        if (pr.Died) fatal = m; else safe = m;
                    }
                    j.PnrSafe = safe; j.PnrFatal = fatal;
                }
                // endangered states for the next agent: at the first warning and midway to the point of no return (or death)
                if (j.Seed <= 2)
                {
                    if (warn < 0) warn = p.Start + 10;   // no warning before death: the state just after the stress began
                    int end = !p.Instant && j.PnrFatal > 0 ? j.PnrFatal : fr.DeathTick;
                    int mid = Math.Max(warn + 10, (warn + end) / 2 / 10 * 10);
                    var save = mid < end ? new[] { warn, mid } : new[] { warn };
                    Run(j, hi.Value, -1, Math.Max(save.Max(), p.Start) + 1, save, "fatal level, ");
                }
            }
            j.WallSec = sw.Elapsed.TotalSeconds;
        }

        static bool Disagree(PinchDef p, List<Job> js)
        {
            int withFail = js.Count(j => j.Fatal.HasValue);
            if (withFail > 0 && withFail < js.Count) return true;
            if (withFail == 0) return false;
            int a = js.Min(j => j.Fatal.Value), b = js.Max(j => j.Fatal.Value);
            return Math.Abs(b - a) > Math.Max(3 * p.Tol, Math.Abs(p.Max - p.Healthy) / 4);
        }

        // ------------------------------------------------------------------ output

        static void WriteRuns(List<Job> jobs)
        {
            var sb = new StringBuilder("pinch,seed,level,end_override,run_end,died,death_tick,cause,harmed,extra_stress_deaths,primary_max_dev_permille,primary_first_move_tick,recovered\n");
            foreach (var j in jobs.OrderBy(j => j.P.Id).ThenBy(j => j.Seed))
            {
                void Row(RunRes r) => sb.Append($"{j.P.Id},{j.Seed},{r.Level},{r.EndOverride},{r.RunEnd},{(r.Died ? 1 : 0)},{r.DeathTick},\"{r.Cause}\",{(Harmed(j, r) ? 1 : 0)},{ExtraStress(j, r)},{MaxDev(j, r, j.P.Primary, j.P.Falls)},{FirstMove(j, r, j.P.Primary, j.P.Falls)},{(Recovered(j, r) ? 1 : 0)}\n");
                Row(j.Ctrl); foreach (var r in j.ByLevel.Values) Row(r); foreach (var r in j.Pnr) Row(r);
            }
            File.WriteAllText(Path.Combine(outRoot, "runs.csv"), sb.ToString());
        }

        static long Median(IEnumerable<long> xs) { var a = xs.OrderBy(x => x).ToList(); return a.Count == 0 ? 0 : a[(a.Count - 1) / 2]; }

        static string Commit()
        {
            try
            {
                var psi = new ProcessStartInfo("git", "rev-parse --short HEAD") { RedirectStandardOutput = true, UseShellExecute = false };
                using (var pr = Process.Start(psi)) { string s = pr.StandardOutput.ReadToEnd().Trim(); pr.WaitForExit(); return s; }
            }
            catch (Exception) { return "unknown"; }
        }

        static string Catalogue(List<PinchDef> pinches, List<Job> jobs, double wall, List<string> summary)
        {
            var root = new Dictionary<string, object>
            {
                ["schema"] = "cellular-life pinch points v1 (K1, GAMEPLAY.md 3-C)",
                ["commit"] = Commit(),
                ["generated_by"] = "cell-run lab --seeds " + string.Join(",", jobs.Select(j => j.Seed).Distinct().OrderBy(s => s).Take(3)),
                ["lab_wall_seconds"] = (int)wall,
                ["runs"] = jobs.Sum(j => j.Runs),
                ["definitions"] = new Dictionary<string, object>
                {
                    ["indicators"] = "Cell.Sim.Game.PinchIndicators.Read(World, Indicator): pure reads, no world or RNG change. Concentrations per 1000 volume units.",
                    ["control"] = "matched healthy run: same seed, same checkpoint, no stress (GameSession.Branch with an empty plan)",
                    ["healthy_range"] = "min and max of the primary indicator in the matched controls from the stress start to the run end of the mildest level (gestation stresses: to birth)",
                    ["early_warning"] = $"the primary indicator {WarnDevPermille} permille (10 %) beyond the healthy range; first_warning is when a fatal run crosses it",
                    ["critical"] = "lasting stresses: primary value when the point of no return is reached in the fatal runs (median of seeds); instantaneous insults: midway between the most severe survived and the least severe fatal extreme",
                    ["deterioration"] = $"harm: organism death, or at least {HarmCells} extra cell deaths (not removal, injury or age) over the control, or (lasting stresses) the primary indicator beyond the early-warning edge",
                    ["point_of_no_return"] = "lasting stresses: the earliest stress end (ticks after the stress start) at which the fatal level is still fatal; ending the stress earlier is survived. Bisected at the pinch point's resolution.",
                    ["intervention_window_ticks"] = "point of no return minus first warning, per seed; instantaneous insults: death minus first warning (an upper bound: no miracle was tried)",
                    ["recovers_alone"] = $"harmed but surviving runs whose primary indicator was back within {RecoverDevPermille} permille of the healthy range at the run end, over all harmed surviving runs",
                    ["checkpoints"] = "World checkpoints (Checkpoint.Load) of the fatal level; continue with PinchPoints.Find(id).Branch(bytes, level) to replay the stress (out/ is not committed: regenerate with cell-run lab)",
                },
            };
            var list = new List<object>();
            summary.Add($"{"id",-20} {"stage",-11} {"indicator",-15} {"healthy",-22} {"warning",-12} {"critical",-12} {"onset",-8} {"fatal",-8} {"window h",-12} recovers");
            foreach (var p in pinches)
            {
                var js = jobs.Where(j => j.P == p).OrderBy(j => j.Seed).ToList();
                long lo = long.MaxValue, hi = long.MinValue;
                foreach (var j in js) { var b = Band(j.Ctrl, p.Primary, p.Start, DevEnd(p, p.Excess ? p.RunEnd(p.ExcessLevels[0]) : p.RunEnd(p.Mild))); lo = Math.Min(lo, b.lo); hi = Math.Max(hi, b.hi); }
                long warnV = p.Falls ? lo - Math.Max(Math.Abs(lo), Floor(p.Primary)) * WarnDevPermille / 1000 : hi + Math.Max(Math.Abs(hi), Floor(p.Primary)) * WarnDevPermille / 1000;
                var e = new Dictionary<string, object>
                {
                    ["id"] = p.Id, ["stage"] = p.Stage, ["challenge_kind"] = p.Kind.ToString(), ["parameter"] = p.Parameter,
                    ["checkpoint_day"] = p.CkptDay, ["stress_start_tick"] = p.Start, ["healthy_level"] = p.Healthy,
                    ["seeds"] = js.Select(j => j.Seed).ToArray(),
                    ["levels_tried"] = js.SelectMany(j => j.ByLevel.Keys).Distinct().OrderBy(x => x).ToArray(),
                    ["indicator"] = new Dictionary<string, object>
                    {
                        ["name"] = PinchIndicators.Names[(int)p.Primary], ["function"] = $"PinchIndicators.Read(w, Indicator.{p.Primary})",
                        ["direction"] = p.Falls ? "falls" : "rises", ["healthy_range"] = new[] { lo, hi },
                    },
                    ["secondary_indicators"] = p.Secondary.Select(i => PinchIndicators.Names[(int)i]).ToArray(),
                };
                var ind = (Dictionary<string, object>)e["indicator"];
                if (p.Excess)
                {
                    var res = new List<object>(); bool harmful = false;
                    foreach (int l in p.ExcessLevels)
                    {
                        var rs = js.Select(j => (j, r: j.ByLevel[l])).ToList();
                        bool h = rs.Any(x => Harmed(x.j, x.r) && (x.r.Died || ExtraStress(x.j, x.r) >= HarmCells));
                        harmful |= h;
                        res.Add(new Dictionary<string, object>
                        {
                            ["level"] = l, ["deaths"] = rs.Count(x => x.r.Died), ["extra_stress_deaths"] = rs.Select(x => ExtraStress(x.j, x.r)).ToArray(),
                            ["primary_peak"] = rs.Select(x => p.Falls ? x.r.Vals.Min(v => v[(int)p.Primary]) : x.r.Vals.Max(v => v[(int)p.Primary])).ToArray(),
                            ["back_in_range_at_end"] = rs.Count(x => Recovered(x.j, x.r)),
                        });
                    }
                    e["excess_results"] = res;
                    e["verdict"] = harmful ? "harmful excess: extra cell deaths or death" : "harmless accumulation: no extra cell deaths, no organism death";
                    list.Add(e);
                    summary.Add($"{p.Id,-20} {p.Stage,-11} {ind["name"],-15} {lo + ".." + hi,-22} excess: {e["verdict"]}");
                    continue;
                }
                var fat = js.Where(j => j.Fatal.HasValue).ToList();
                var perSeed = new List<object>(); var windows = new List<long>(); var crit = new List<long>();
                foreach (var j in js)
                {
                    var d = new Dictionary<string, object> { ["seed"] = j.Seed, ["survived_level"] = j.Survived, ["fatal_level"] = j.Fatal, ["onset_level"] = j.Onset, ["last_unharmed_level"] = j.OnsetBelow, ["runs"] = j.Runs };
                    if (j.Fatal.HasValue)
                    {
                        var fr = j.ByLevel[j.Fatal.Value];
                        int warn = FirstMove(j, fr, p.Primary, p.Falls);
                        d["death_tick"] = fr.DeathTick; d["death_after_start_ticks"] = fr.DeathTick - p.Start; d["cause"] = fr.Cause;
                        d["first_warning_after_start_ticks"] = warn < 0 ? (int?)null : warn - p.Start;
                        var moves = new List<object>();
                        foreach (var i in new[] { p.Primary }.Concat(p.Secondary))
                        {
                            bool falls = i == p.Primary ? p.Falls : (i == Indicator.VenUrea || IsDeathCount(i) || i == Indicator.Pathogen) ? false : true;
                            int t = FirstMove(j, fr, i, falls);
                            moves.Add(new Dictionary<string, object> { ["indicator"] = PinchIndicators.Names[(int)i], ["first_move_after_start_ticks"] = t < 0 ? (int?)null : t - p.Start });
                        }
                        d["indicators_first_move"] = moves;
                        if (!p.Instant && j.PnrFatal > 0)
                        {
                            d["point_of_no_return_after_start_ticks"] = j.PnrFatal - p.Start; d["last_survived_stress_end_after_start_ticks"] = j.PnrSafe - p.Start;
                            crit.Add(fr.ValAt(Math.Min(j.PnrFatal, LastTick(fr)), p.Primary));
                            if (warn > 0) windows.Add(j.PnrFatal - warn);
                        }
                        else if (p.Instant)
                        {
                            if (warn > 0) windows.Add(fr.DeathTick - warn);
                            var sv = j.ByLevel[j.Survived.Value];
                            long ex(RunRes r) => p.Falls ? r.Vals.Where((v, k) => r.Ticks[k] >= p.Start).Min(v => v[(int)p.Primary]) : r.Vals.Where((v, k) => r.Ticks[k] >= p.Start).Max(v => v[(int)p.Primary]);
                            if (j.Survived.Value != p.Healthy) crit.Add((ex(sv) + ex(fr)) / 2);
                        }
                    }
                    d["checkpoints"] = j.Ckpts.Select(c => new Dictionary<string, object> { ["file"] = c.file, ["tick"] = c.tick, ["level"] = c.level, ["state"] = c.what }).ToArray();
                    perSeed.Add(d);
                }
                // autonomous recovery among harmed survivors
                int harmedSurv = 0, recov = 0;
                foreach (var j in js) foreach (var r in j.ByLevel.Values) if (!r.Died && Harmed(j, r)) { harmedSurv++; if (Recovered(j, r)) recov++; }
                long? critV = crit.Count > 0 ? Median(crit) : (long?)null;
                ind["early_warning_threshold"] = warnV;
                ind["early_warning_range"] = critV.HasValue ? new[] { warnV, critV.Value } : new[] { warnV };
                ind["critical_threshold"] = critV;
                e["failure_condition"] = fat.Count == 0 ? "no organism death up to the most severe level tried" : "organism death (World.OrganismDead): " + string.Join("; ", fat.Select(j => j.ByLevel[j.Fatal.Value].Cause).Distinct());
                e["fatal_level"] = fat.Count == 0 ? null : new Dictionary<string, object> { ["min"] = fat.Min(j => p.HigherIsWorse ? j.Fatal.Value : -j.Fatal.Value) * (p.HigherIsWorse ? 1 : -1), ["max"] = fat.Max(j => p.HigherIsWorse ? j.Fatal.Value : -j.Fatal.Value) * (p.HigherIsWorse ? 1 : -1), ["seeds_with_failure"] = fat.Count };
                var ons = js.Where(j => j.Onset.HasValue).Select(j => j.Onset.Value).ToList();
                e["deterioration_onset_level"] = ons.Count == 0 ? null : (object)(p.HigherIsWorse ? ons.Min() : ons.Max());
                e["intervention_window_ticks"] = windows.Count == 0 ? null : new Dictionary<string, object> { ["min"] = windows.Min(), ["median"] = Median(windows), ["basis"] = p.Instant ? "death minus first warning (upper bound)" : "point of no return minus first warning" };
                e["recovers_alone"] = new Dictionary<string, object> { ["harmed_survivors"] = harmedSurv, ["recovered"] = recov, ["likelihood"] = harmedSurv == 0 ? "n/a" : recov * 3 >= harmedSurv * 2 ? "high" : recov * 3 >= harmedSurv ? "medium" : "low" };
                e["per_seed"] = perSeed;
                list.Add(e);
                string win = windows.Count == 0 ? "-" : $"{windows.Min() / 60}-{Median(windows) / 60}";
                summary.Add($"{p.Id,-20} {p.Stage,-11} {ind["name"],-15} {lo + ".." + hi,-22} {warnV,-12} {(critV.HasValue ? critV.Value.ToString() : "-"),-12} {(ons.Count == 0 ? "-" : string.Join("/", ons)),-8} {(fat.Count == 0 ? "none" : string.Join("/", fat.Select(j => j.Fatal.Value))),-8} {win,-12} {recov}/{harmedSurv}");
            }
            root["pinch_points"] = list;
            return JsonSerializer.Serialize(root, new JsonSerializerOptions { WriteIndented = true });
        }
    }
}
