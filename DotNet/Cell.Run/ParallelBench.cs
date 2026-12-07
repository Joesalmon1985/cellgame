using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>One body's result in a parallel bench run.</summary>
    public sealed class BodyResult
    {
        public ulong Seed;
        public ulong[] DayHashes;   // hash at every day end, warm-up day included
        public int DaysRun, TimedTicks;
        public long AllocBytes;     // allocated by this body's thread inside the timed loop
        public bool Balanced, Alive;
        public int Cells0, LiveEnd;
    }

    /// <summary>N independent bodies, one dedicated thread each. Each thread builds its own World and Simulation; the only
    /// shared objects are the immutable Registry and its definitions. Every body runs a 1-day untimed warm-up, then all start the
    /// timed days together (barrier). Day-end hashes are recorded into a preallocated array (World.Hash allocates nothing), so
    /// the timed loop is the bare tick loop. Wall-clock timing lives only here, never in Cell.Sim.</summary>
    public static class ParallelBench
    {
        public sealed class Result
        {
            public BodyResult[] Bodies;
            public double WallSec, BuildSec;
            public long ManagedBytesAfterBuild, WorkingSetAfterBuild, PeakWorkingSet;
            public int Gen0, Gen1, Gen2;
        }

        public const int WarmupDays = 1;

        public static Result Run(Registry reg, string fixture, string scenario, ulong[] seeds, int days)
        {
            int n = seeds.Length;
            var bodies = new BodyResult[n];
            var ready = new Barrier(n + 1);
            var go = new ManualResetEventSlim(false);
            var done = new CountdownEvent(n);
            var errors = new List<Exception>();
            var threads = new Thread[n];
            var buildSw = Stopwatch.StartNew();
            for (int k = 0; k < n; k++)
            {
                int kk = k;
                threads[k] = new Thread(() =>
                {
                    try
                    {
                        var sim = Setup.Make(reg, fixture, scenario, seeds[kk], out _, out _);
                        sim.RecordDays = false;
                        var r = new BodyResult { Seed = seeds[kk], DayHashes = new ulong[WarmupDays + days], Cells0 = sim.W.Live };
                        int d = StepDays(sim, r.DayHashes, 0, WarmupDays);
                        ready.SignalAndWait();
                        go.Wait();
                        int t0 = sim.W.Tick;
                        long a0 = GC.GetAllocatedBytesForCurrentThread();
                        d = StepDays(sim, r.DayHashes, d, WarmupDays + days);
                        r.AllocBytes = GC.GetAllocatedBytesForCurrentThread() - a0;
                        r.TimedTicks = sim.W.Tick - t0;
                        r.DaysRun = d;
                        r.Balanced = sim.W.CheckLedgers().Balanced;
                        r.Alive = !sim.W.OrganismDead;
                        r.LiveEnd = sim.W.Live;
                        bodies[kk] = r;
                    }
                    catch (Exception e) { lock (errors) errors.Add(e); try { ready.RemoveParticipant(); } catch (InvalidOperationException) { } }
                    finally { done.Signal(); }
                }, 16 * 1024 * 1024) { IsBackground = true, Name = "body-" + k };
                threads[k].Start();
            }
            ready.SignalAndWait();
            buildSw.Stop();
            var res = new Result { BuildSec = buildSw.Elapsed.TotalSeconds };
            res.ManagedBytesAfterBuild = GC.GetTotalMemory(false);
            using (var p = Process.GetCurrentProcess()) res.WorkingSetAfterBuild = p.WorkingSet64;
            int g0 = GC.CollectionCount(0), g1 = GC.CollectionCount(1), g2 = GC.CollectionCount(2);
            var sw = Stopwatch.StartNew();
            go.Set();
            done.Wait();
            sw.Stop();
            res.WallSec = sw.Elapsed.TotalSeconds;
            res.Gen0 = GC.CollectionCount(0) - g0; res.Gen1 = GC.CollectionCount(1) - g1; res.Gen2 = GC.CollectionCount(2) - g2;
            using (var p = Process.GetCurrentProcess()) { p.Refresh(); res.PeakWorkingSet = p.PeakWorkingSet64; }
            if (errors.Count > 0) throw new AggregateException(errors);
            res.Bodies = bodies;
            return res;
        }

        /// <summary>Steps whole days, writing the day-end hash; stops at the end of the day in which the organism died
        /// (as Simulation.RunUntil does). Returns the number of day-end hashes written.</summary>
        public static int StepDays(Simulation sim, ulong[] hashes, int d, int untilDay)
        {
            var w = sim.W;
            while (d < untilDay)
            {
                int end = (w.Tick / Budget.TicksPerDay + 1) * Budget.TicksPerDay;
                while (w.Tick < end) sim.StepTick();
                hashes[d++] = w.Hash();
                if (w.OrganismDead) break;
            }
            return d;
        }

        /// <summary>The same body run alone on the calling thread: day-end hashes for comparison.</summary>
        public static ulong[] Alone(Registry reg, string fixture, string scenario, ulong seed, int totalDays, out int daysRun)
        {
            var sim = Setup.Make(reg, fixture, scenario, seed, out _, out _);
            sim.RecordDays = false;
            var h = new ulong[totalDays];
            daysRun = StepDays(sim, h, 0, totalDays);
            return h;
        }

        // ------------------------------------------------------------------ runner verb

        public static ulong[] Seeds(ulong first, int n) { var s = new ulong[n]; for (int k = 0; k < n; k++) s[k] = first + (ulong)k; return s; }

        /// <summary>bench --bodies N [--verify]: one row. --row prints a machine line for the table driver.</summary>
        public static int BenchBodies(Dictionary<string, string> o, Registry reg, string fixture)
        {
            int n = Program.OptI(o, "bodies", 1), days = Program.OptI(o, "days", 30);
            ulong seed = (ulong)Program.OptI(o, "seed", 1);
            string scen = Program.Opt(o, "scenario", "1");
            var res = Run(reg, fixture, scen, Seeds(seed, n), days);
            long alloc = 0, allocMax = 0; int balanced = 0, alive = 0; long cells = 0, ticks = 0;
            foreach (var b in res.Bodies) { alloc += b.AllocBytes; allocMax = Math.Max(allocMax, b.AllocBytes); if (b.Balanced) balanced++; if (b.Alive) alive++; cells += b.Cells0; ticks += b.TimedTicks; }
            string verify = "not run";
            bool verifyOk = true;
            if (o.ContainsKey("verify"))
            {
                int same = 0;
                foreach (var b in res.Bodies)
                {
                    var h = Alone(reg, fixture, scen, b.Seed, WarmupDays + days, out int dr);
                    bool eq = dr == b.DaysRun;
                    for (int d = 0; eq && d < dr; d++) eq = h[d] == b.DayHashes[d];
                    if (eq) same++;
                }
                verifyOk = same == n;
                verify = $"{same}/{n} bodies equal alone";
            }
            double tps = ticks / res.WallSec, dps = n * (double)days / res.WallSec;
            var row = new BenchRow
            {
                Bodies = n, Cells = cells, Days = days, WallSec = res.WallSec, BuildSec = res.BuildSec, TicksPerSec = tps, SimDaysPerSec = dps,
                PerBodyDaysPerSec = days / res.WallSec, ManagedMB = res.ManagedBytesAfterBuild / 1048576.0, WorkingSetMB = res.WorkingSetAfterBuild / 1048576.0,
                PeakWorkingSetMB = res.PeakWorkingSet / 1048576.0, AllocMaxBytes = allocMax, AllocTotalBytes = alloc, Gen0 = res.Gen0, Gen2 = res.Gen2,
                Balanced = balanced, Alive = alive, Verify = verify,
            };
            if (o.ContainsKey("row")) { Console.WriteLine("ROW " + row.ToCsv()); return balanced == n && verifyOk ? 0 : 1; }
            Console.WriteLine($"bench fixture={fixture} scenario={scen} bodies={n} cells(start, all bodies)={cells} timed days={days} (after {WarmupDays} warm-up day) threads={n} cores={Environment.ProcessorCount}");
            Console.WriteLine($"  wall {res.WallSec:F2} s for {days} days  ({res.WallSec * 30 / days:F2} s per 30 days)  build+warm-up {res.BuildSec:F2} s");
            Console.WriteLine($"  {tps:F0} body-ticks/s  {dps:F2} simulated body-days/s  {days / res.WallSec:F2} days/s per body");
            Console.WriteLine($"  memory: managed heap {row.ManagedMB:F1} MB, working set {row.WorkingSetMB:F1} MB after build; peak working set {row.PeakWorkingSetMB:F1} MB");
            Console.WriteLine($"  allocations in timed loops: max {allocMax} bytes per body, total {alloc} bytes; collections gen0 {res.Gen0} gen2 {res.Gen2}");
            Console.WriteLine($"  ledgers balanced {balanced}/{n}; organisms alive {alive}/{n}; parallel = alone: {verify}");
            Console.WriteLine($"  label: throughput on the '{fixture}' fixture, not a biological result");
            return balanced == n && verifyOk ? 0 : 1;
        }

        /// <summary>bench --table: one child process per row (clean memory and JIT state per row), rows 1,2,4,8,16,32.</summary>
        public static int BenchTable(Dictionary<string, string> o, string fixture)
        {
            int days = Program.OptI(o, "days", 30);
            string scen = Program.Opt(o, "scenario", "1");
            string outDir = Program.Opt(o, "out", Path.Combine("out", "cell", "bench"));
            var counts = new List<int>();
            foreach (var s in Program.Opt(o, "rows", "1,2,4,8,16,32").Split(',')) counts.Add(int.Parse(s, CultureInfo.InvariantCulture));
            int verifyAt = o.ContainsKey("verify-all") ? 1 : counts[counts.Count - 1];
            if (o.ContainsKey("no-verify")) verifyAt = int.MaxValue;
            string exe = Environment.ProcessPath;
            var rows = new List<BenchRow>();
            bool ok = true;
            foreach (int n in counts)
            {
                string args = $"bench --bodies {n} --days {days} --fixture {fixture} --scenario {scen} --seed {Program.OptI(o, "seed", 1)} --row" + (n >= verifyAt ? " --verify" : "");
                Console.Error.WriteLine($"[table] {n} bodies ...");
                var psi = new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                using (var p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd(); string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();
                    string line = null;
                    foreach (var l in stdout.Split('\n')) if (l.StartsWith("ROW ")) line = l.Substring(4).Trim();
                    if (line == null) { Console.Error.WriteLine(stdout + stderr); ok = false; continue; }
                    if (p.ExitCode != 0) ok = false;
                    rows.Add(BenchRow.FromCsv(line));
                }
            }
            if (rows.Count == 0) return 1;
            double base1 = rows[0].Bodies == 1 ? rows[0].TicksPerSec : double.NaN;
            foreach (var r in rows) r.Efficiency = double.IsNaN(base1) ? double.NaN : r.TicksPerSec / (r.Bodies * base1);
            Directory.CreateDirectory(outDir);
            var csv = new StringBuilder(BenchRow.Header + ",efficiency\n");
            foreach (var r in rows) csv.Append(r.ToCsv()).Append(',').Append(F(r.Efficiency, 3)).Append('\n');
            File.WriteAllText(Path.Combine(outDir, "bench-table.csv"), csv.ToString());
            string md = Markdown(rows, fixture, scen, days);
            File.WriteAllText(Path.Combine(outDir, "bench-table.md"), md);
            Console.Write(md);
            Console.WriteLine($"written: {Path.Combine(outDir, "bench-table.md")} and bench-table.csv");
            return ok ? 0 : 1;
        }

        static string F(double v, int dec) => double.IsNaN(v) ? "n/a" : v.ToString("F" + dec, CultureInfo.InvariantCulture);

        public static string Markdown(List<BenchRow> rows, string fixture, string scen, int days)
        {
            var sb = new StringBuilder();
            sb.Append($"# Benchmark: 1 to {rows[rows.Count - 1].Bodies} bodies\n\n");
            sb.Append($"Throughput on the '{fixture}' fixture, not a biological result. Scenario {scen}, {days} timed days per body after a {WarmupDays}-day warm-up; ");
            sb.Append($"one thread per body, {Environment.ProcessorCount} logical processors, {Environment.OSVersion}, .NET {Environment.Version}; each row in its own process. ");
            sb.Append("Efficiency = body-ticks/s at N divided by N times body-ticks/s at 1. Memory: managed heap and working set after building all bodies; peak working set of the row's process.\n\n");
            sb.Append("| Bodies | Cells | Wall s (" + days + " d) | Body-ticks/s | Sim days/s (all) | Days/s per body | Efficiency | Managed MB | Working set MB | Peak WS MB | Alloc max B/body | Gen0 | Ledgers | Alive | Parallel = alone |\n");
            sb.Append("|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|\n");
            foreach (var r in rows)
                sb.Append($"| {r.Bodies} | {r.Cells} | {F(r.WallSec, 2)} | {F(r.TicksPerSec, 0)} | {F(r.SimDaysPerSec, 2)} | {F(r.PerBodyDaysPerSec, 2)} | {F(r.Efficiency, 2)} | {F(r.ManagedMB, 1)} | {F(r.WorkingSetMB, 1)} | {F(r.PeakWorkingSetMB, 1)} | {r.AllocMaxBytes} | {r.Gen0} | {r.Balanced}/{r.Bodies} | {r.Alive}/{r.Bodies} | {r.Verify} |\n");
            var one = rows.Find(r => r.Bodies == 1); var last = rows[rows.Count - 1];
            sb.Append("\nTargets (ACCEPTANCE P1, P2): ");
            if (one != null) sb.Append($"1 body 30 days {F(one.WallSec * 30 / days, 2)} s (target at most 20 s: {(one.WallSec * 30 / days <= 20 ? "met" : "NOT met")}); ");
            if (last.Bodies == 32) sb.Append($"32 bodies 30 days {F(last.WallSec * 30 / days, 2)} s (target at most 120 s: {(last.WallSec * 30 / days <= 120 ? "met" : "NOT met")}).");
            sb.Append('\n');
            return sb.ToString();
        }
    }

    public sealed class BenchRow
    {
        public int Bodies, Days, Gen0, Gen2, Balanced, Alive;
        public long Cells, AllocMaxBytes, AllocTotalBytes;
        public double WallSec, BuildSec, TicksPerSec, SimDaysPerSec, PerBodyDaysPerSec, ManagedMB, WorkingSetMB, PeakWorkingSetMB, Efficiency = double.NaN;
        public string Verify = "";

        public const string Header = "bodies,cells,days,wall_s,build_s,body_ticks_per_s,sim_days_per_s,days_per_s_per_body,managed_mb,working_set_mb,peak_working_set_mb,alloc_max_bytes_per_body,alloc_total_bytes,gen0,gen2,balanced,alive,parallel_equals_alone";
        static string D(double v) => v.ToString("R", CultureInfo.InvariantCulture);
        public string ToCsv() => string.Join(",", Bodies, Cells, Days, D(WallSec), D(BuildSec), D(TicksPerSec), D(SimDaysPerSec), D(PerBodyDaysPerSec), D(ManagedMB), D(WorkingSetMB), D(PeakWorkingSetMB), AllocMaxBytes, AllocTotalBytes, Gen0, Gen2, Balanced, Alive, Verify.Replace(',', ';'));
        public static BenchRow FromCsv(string line)
        {
            var p = line.Split(',');
            double P(int i) => double.Parse(p[i], CultureInfo.InvariantCulture);
            return new BenchRow
            {
                Bodies = int.Parse(p[0]), Cells = long.Parse(p[1]), Days = int.Parse(p[2]), WallSec = P(3), BuildSec = P(4), TicksPerSec = P(5), SimDaysPerSec = P(6),
                PerBodyDaysPerSec = P(7), ManagedMB = P(8), WorkingSetMB = P(9), PeakWorkingSetMB = P(10), AllocMaxBytes = long.Parse(p[11]), AllocTotalBytes = long.Parse(p[12]),
                Gen0 = int.Parse(p[13]), Gen2 = int.Parse(p[14]), Balanced = int.Parse(p[15]), Alive = int.Parse(p[16]), Verify = p[17],
            };
        }
    }
}
