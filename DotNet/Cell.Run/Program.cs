using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>cell-run: run | bench | budget [--compare] | report | ablate. Wall-clock timing lives only here, never in Cell.Sim.</summary>
    public static class Program
    {
        public const int ExitOk = 0, ExitFail = 1, ExitUsage = 2, ExitNotImplemented = 3;

        public static int Main(string[] args)
        {
            if (args.Length == 0) return Usage();
            var o = ParseOptions(args);
            try
            {
                switch (args[0])
                {
                    case "run": return Run(o);
                    case "bench": return BenchCmd(o);
                    case "budget": return BudgetCmd(o);
                    case "report": return Report.Cmd(o);
                    case "ablate": return Ablate.Cmd(o);
                    case "all": return All.Cmd(o);
                    case "evo": return Evo.Cmd(o);
                    case "life": return Life.Cmd(o);
                    case "game": return GameCmd.Cmd(o);
                    case "probe": return GameCmd.Probe(o);
                    case "lab": return Lab.Cmd(o);
                    case "fork": return Fork.Cmd(o);
                    default: return Usage();
                }
            }
            catch (Exception e) { Console.Error.WriteLine(e); return ExitFail; }
        }

        static int Usage()
        {
            Console.Error.WriteLine("usage: cell-run run|bench|budget|report|ablate [--fixture placeholder|adult|budget-partial] [--scenario 1|file] [--days N] [--seed S] [--out dir] [--compare] [--check] [--no-neurons (scenario 7 control)]");
            Console.Error.WriteLine("  run ... --out dir            also records hourly series and writes report.html + CSV into dir");
            Console.Error.WriteLine("  bench [--bodies N [--verify]] [--table [--rows 1,2,4,8,16,32] [--verify-all|--no-verify]]   (fixture default: adult if registered)");
            Console.Error.WriteLine("  report [--scenario id] [--seed S] [--days N] [--name run-name]   -> out/cell/<run-name>/report.html");
            Console.Error.WriteLine("  ablate [--seed S] [--days 3]  -> out/cell/ablate/ablate.md + .csv");
            Console.Error.WriteLine("  all [--out out/cell/final] [--no-bench]  -> every adult report, the ablate table, the bench table and index.html");
            Console.Error.WriteLine("  lab [--seeds 1,2,3] [--only id,..] [--threads N] [--regrow] [--catalogue docs/cellular/pinch_points.json]  -> pinch-point laboratory (out/cell/lab)");
            Console.Error.WriteLine("  life [--fixture embryo|adult] [--scenario id|file] [--seed S] [--days N] [--sample ticks] [--pools] [--types] [--evo preset] [--out dir]  -> streaming lifecycle telemetry");
            return ExitUsage;
        }

        static Dictionary<string, string> ParseOptions(string[] args)
        {
            var o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < args.Length; i++)
            {
                if (!args[i].StartsWith("--")) continue;
                string k = args[i].Substring(2);
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--")) o[k] = args[++i]; else o[k] = "true";
            }
            return o;
        }

        internal static string Opt(Dictionary<string, string> o, string k, string d) => o.TryGetValue(k, out var v) ? v : d;
        internal static int OptI(Dictionary<string, string> o, string k, int d) => o.TryGetValue(k, out var v) ? int.Parse(v, CultureInfo.InvariantCulture) : d;

        static Simulation Make(Dictionary<string, string> o, ulong seed, out ScenarioBuilder sc)
        {
            var reg = Registry.Default;
            var w = Setup.BuildWorld(reg, Opt(o, "fixture", "placeholder"), seed);
            sc = Setup.Scenario(reg, Opt(o, "scenario", "1"), out _, o.ContainsKey("no-neurons"));
            return new Simulation(w, sc);
        }

        /// <summary>run: one body; prints a line per day; --check runs the scenario twice and compares day-end hashes; exits 1 on any ledger residual.</summary>
        static int Run(Dictionary<string, string> o)
        {
            ulong seed = (ulong)OptI(o, "seed", 1);
            var sim = Make(o, seed, out var sc);
            int days = OptI(o, "days", sc.Days);
            string outDir = Opt(o, "out", null);
            if (o.ContainsKey("trace")) Trace.Attach(sim, OptI(o, "trace", 20));
            Recorder rec = null;
            if (outDir != null) { rec = new Recorder(sim.W, days * Budget.TicksPerDay); rec.Attach(sim); }
            sim.RunDays(days);
            bool ok = true;
            var sb = new StringBuilder("day,tick,live,hash,balanced,residual,organism_dead\n");
            foreach (var d in sim.Days)
            {
                Console.WriteLine($"day {d.Day,3} live {d.Live,5} hash {d.Hash:x16} ledgers {(d.Check.Balanced ? "balanced" : "RESIDUAL " + d.Check)}{(d.OrganismDead ? " ORGANISM DEAD" : "")}");
                sb.Append($"{d.Day},{d.Tick},{d.Live},{d.Hash:x16},{d.Check.Balanced},{d.Check},{d.OrganismDead}\n");
                ok &= d.Check.Balanced;
            }
            var w = sim.W;
            Console.WriteLine($"organism: {(w.OrganismDead ? "dead at tick " + w.DeathTick + " (" + w.DeathCause + ")" : "alive")}");
            Console.WriteLine("population by type (day 0 -> end), births, deaths by cause:");
            for (int t = 0; t < w.CountByType.Length; t++)
            {
                if (w.Ledger.Count0[t] == 0 && w.CountByType[t] == 0 && w.Ledger.DeathsOf(t) == 0) continue;
                var dc = new StringBuilder();
                for (int c = 1; c < CauseInfo.Count; c++) { int n = w.Ledger.Deaths[t * CauseInfo.Count + c]; if (n > 0) dc.Append(CauseInfo.Names[c]).Append('=').Append(n).Append(' '); }
                Console.WriteLine($"  {w.Reg.TypeById[t].Name,-20} {w.Ledger.Count0[t],5} -> {w.CountByType[t],5}  births {w.Ledger.Births[t] + w.Ledger.BurstBirths[t],5}  deaths {dc}");
            }
            if (o.ContainsKey("check"))
            {
                var sim2 = Make(o, seed, out _);
                sim2.RunDays(days);
                for (int k = 0; k < sim.Days.Count; k++)
                    if (k >= sim2.Days.Count || sim2.Days[k].Hash != sim.Days[k].Hash) { Console.WriteLine($"DETERMINISM FAIL at day {sim.Days[k].Day}"); ok = false; break; }
                if (ok) Console.WriteLine($"determinism: {sim.Days.Count} day-end hashes equal across two runs");
            }
            if (outDir != null)
            {
                Directory.CreateDirectory(outDir); File.WriteAllText(Path.Combine(outDir, "days.csv"), sb.ToString());
                string scen = Opt(o, "scenario", "1");
                int sid = File.Exists(scen) ? -1 : int.Parse(scen, CultureInfo.InvariantCulture);
                string fx = Opt(o, "fixture", "placeholder");
                var rr = new RecordedRun { Sim = sim, Rec = rec, ScenarioId = sid, Fixture = fx, ScenarioSpec = scen, Seed = seed, Days = days, Lines = Lines.Evaluate(rec, sim, sid, fx) };
                Report.WriteAll(outDir, rr);
                Console.WriteLine("report: " + Path.GetFullPath(Path.Combine(outDir, "report.html")) + " (recorded hourly; --check compares with an unrecorded run)");
            }
            Console.WriteLine(ok ? "RUN OK" : "RUN FAILED");
            return ok ? ExitOk : ExitFail;
        }

        /// <summary>bench dispatch: --table (1..32 rows, child processes), --bodies N (parallel), else the single-body bench.
        /// Fixture default: "adult" if registered, else "placeholder".</summary>
        static int BenchCmd(Dictionary<string, string> o)
        {
            var reg = Registry.Default;
            string fixture = Opt(o, "fixture", Setup.DefaultFixture(reg));
            o["fixture"] = fixture;
            if (o.ContainsKey("table")) return ParallelBench.BenchTable(o, fixture);
            if (o.ContainsKey("bodies")) return ParallelBench.BenchBodies(o, reg, fixture);
            return Bench(o);
        }

        /// <summary>bench: one body, --days (default 30), clean timing of the tick loop, ticks/s, allocations in the steady-state loop.</summary>
        static int Bench(Dictionary<string, string> o)
        {
            ulong seed = (ulong)OptI(o, "seed", 1);
            int days = OptI(o, "days", 30);
            var sim = Make(o, seed, out _);
            sim.RecordDays = false;
            // warm-up: one day (JIT, tiered compilation), not timed
            sim.RunDays(1);
            int startTick = sim.W.Tick, target = startTick + days * Budget.TicksPerDay;
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            int gc0 = GC.CollectionCount(0);
            var sw = Stopwatch.StartNew();
            while (sim.W.Tick < target) sim.StepTick();
            sw.Stop();
            long alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
            int ticks = sim.W.Tick - startTick;
            var check = sim.W.CheckLedgers();
            double sec = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"bench fixture={Opt(o, "fixture", "placeholder")} cells(start)={sim.W.Ledger.Count0Sum()} live(end)={sim.W.Live} days={days} ticks={ticks}");
            Console.WriteLine($"  wall {sec:F2} s  ({sec * 30 / days:F2} s per 30 days)  {ticks / sec:F0} ticks/s  {days / sec:F2} sim days/s");
            Console.WriteLine($"  allocations in timed loop: {alloc} bytes  gen0 collections: {GC.CollectionCount(0) - gc0}");
            Console.WriteLine($"  ledgers at end: {(check.Balanced ? "balanced" : "RESIDUAL " + check)}  organism: {(sim.W.OrganismDead ? "dead (" + sim.W.DeathCause + ")" : "alive")}");
            Console.WriteLine($"  label: throughput on the '{Opt(o, "fixture", "placeholder")}' fixture, not a biological result");
            return check.Balanced ? ExitOk : ExitFail;
        }

        /// <summary>budget: the paper budget; --compare runs the fixture for --days and prints designed vs measured per compartment and day.</summary>
        static int BudgetCmd(Dictionary<string, string> o)
        {
            var reg = Registry.Default;
            var m = new BudgetModel(reg);
            Console.Write(m.Describe(reg));
            if (!o.ContainsKey("compare")) return ExitOk;
            ulong seed = (ulong)OptI(o, "seed", 1);
            int days = OptI(o, "days", 2);
            var sim = Make(o, seed, out _);
            sim.RunDays(days);
            var w = sim.W;
            int d = Math.Max(1, w.Tick / Budget.TicksPerDay);
            Console.WriteLine($"COMPARE designed vs measured, per day, fixture={Opt(o, "fixture", "placeholder")}, {d} day(s)");
            Console.WriteLine("  use = consumed - produced by recipes in the compartment; deliv = net capillary->tissue delivery");
            int[] subs = { S.O2, S.CO2, S.Glucose, S.AminoAcid, S.FattyAcid, S.Urea, S.Lactate };
            for (int c = 0; c < w.NC; c++)
            {
                int id = w.Comps[c].Id;
                m.UseByComp.TryGetValue(id, out var designed);
                var line = new StringBuilder($"  {w.Comps[c].Name,-9}");
                foreach (int s in subs)
                {
                    long meas = -w.Ledger.RecipeNetComp[c * S.Count + s] / d;
                    long del = w.Ledger.CapToTissue[c * S.Count + s] / d;
                    line.Append($" {S.Names[s]}: use {(designed != null ? designed[s] : 0)}/{meas} deliv {del};");
                }
                Console.WriteLine(line.ToString());
            }
            Console.WriteLine("  interfaces measured per day: " + string.Join(" ", Iface_(w, d)));
            return ExitOk;
        }

        static IEnumerable<string> Iface_(World w, int d)
        {
            for (int i = 1; i < IfaceInfo.Count; i++)
                for (int s = 0; s < S.PoolCount; s++)
                {
                    long v = w.Ledger.Ext[i * S.Count + s];
                    if (v != 0) yield return $"{(Iface)i}.{S.Names[s]}={v / d}";
                }
        }
    }

    static class LedgerExt
    {
        public static long Count0Sum(this Ledger l) { long n = 0; foreach (var c in l.Count0) n += c; return n; }
    }
}
