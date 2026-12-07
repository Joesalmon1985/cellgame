using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Cell.Sim;
using Cell.Sim.Scenarios;

namespace Cell.Run
{
    /// <summary>cell-run all: the record set on the adult. S01 30 days seeds 1-3; S02, S03, S04 60 % and 0 %, S05, S06, S07 and the
    /// S07 no-neuron control on seed 1; each with its HTML report. Then the ablate table (seed 1) and the bench table (child
    /// processes, skipped with --no-bench). Writes index.html linking everything into --out (default out/cell/final).
    /// Every run is an independent deterministic body; the runs execute in parallel; wall times here are runner-only.</summary>
    public static class All
    {
        sealed class Job { public string Name, Title; public int Sid; public ulong Seed; public Func<ScenarioBuilder> Make; public RecordedRun R; }

        static ScenarioBuilder ById(int id) { var b = new ScenarioBuilder(); Registry.Default.Scenario(id).Define(b); return b; }

        public static int Cmd(Dictionary<string, string> o)
        {
            var reg = Registry.Default;
            string fixture = Program.Opt(o, "fixture", Setup.DefaultFixture(reg));
            string dir = Program.Opt(o, "out", Path.Combine("out", "cell", "final"));
            Directory.CreateDirectory(dir);
            var total = Stopwatch.StartNew();
            var jobs = new List<Job>();
            for (ulong s = 1; s <= 3; s++) jobs.Add(new Job { Name = $"s01-seed{s}", Title = $"S01 healthy life, 30 days, seed {s}", Sid = 1, Seed = s, Make = () => ById(1) });
            jobs.Add(new Job { Name = "s02-seed1", Title = "S02 fasting 3 days then refeeding", Sid = 2, Seed = 1, Make = () => ById(2) });
            jobs.Add(new Job { Name = "s03-seed1", Title = "S03 dehydration: no water on days 2-3", Sid = 3, Seed = 1, Make = () => ById(3) });
            jobs.Add(new Job { Name = "s04-60-seed1", Title = $"S04 air O2 {Budget.S04LowPercent} % for 12 hours", Sid = 4, Seed = 1, Make = () => ById(4) });
            jobs.Add(new Job { Name = "s04-0-seed1", Title = "S04 air O2 0 % (control)", Sid = 4, Seed = 1, Make = () => { var b = new ScenarioBuilder(); S04LowOxygen.Define(b, 0); return b; } });
            jobs.Add(new Job { Name = "s05-seed1", Title = "S05 bleeding 20 % of blood from Skin", Sid = 5, Seed = 1, Make = () => ById(5) });
            jobs.Add(new Job { Name = "s06-seed1", Title = "S06 infection", Sid = 6, Seed = 1, Make = () => ById(6) });
            jobs.Add(new Job { Name = "s07-seed1", Title = "S07 exertion: muscle demand 5x for 30 minutes", Sid = 7, Seed = 1, Make = () => ById(7) });
            jobs.Add(new Job { Name = "s07-noneurons-seed1", Title = "S07 exertion, no neurons (control)", Sid = 7, Seed = 1, Make = () => { var b = new ScenarioBuilder(); S07Exertion.Define(b, true); return b; } });

            var sw = Stopwatch.StartNew();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, j =>
            {
                var sc = j.Make();
                j.R = RecordedRun.Execute(reg, fixture, sc, j.Sid, sc.Name, j.Seed, sc.Days);
                j.R.Name = j.Name;
                Report.WriteAll(Path.Combine(dir, j.Name), j.R);
            });
            double runSec = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"[all] {jobs.Count} scenario runs with reports: {runSec:F1} s");

            sw.Restart();
            int ablateCode = Ablate.Cmd(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["fixture"] = fixture, ["seed"] = "1", ["out"] = Path.Combine(dir, "ablate") });
            double ablateSec = sw.Elapsed.TotalSeconds;
            Console.WriteLine($"[all] ablate: {ablateSec:F1} s");

            double benchSec = double.NaN; int benchCode = 0; bool bench = !o.ContainsKey("no-bench");
            if (bench)
            {
                sw.Restart();
                benchCode = ParallelBench.BenchTable(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["fixture"] = fixture, ["out"] = Path.Combine(dir, "bench") }, fixture);
                benchSec = sw.Elapsed.TotalSeconds;
                Console.WriteLine($"[all] bench table: {benchSec:F1} s");
            }

            bool balanced = true; foreach (var j in jobs) foreach (var d in j.R.Sim.Days) balanced &= d.Check.Balanced;
            var h = new StringBuilder();
            h.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>Cellular Life: final adult reports</title><style>");
            h.Append("body{font-family:Segoe UI,Arial,sans-serif;margin:24px;max-width:1100px;color:#222}table{border-collapse:collapse;margin:8px 0}td,th{border:1px solid #ddd;padding:4px 8px;font-size:13px;vertical-align:top}th{background:#f4f4f4}");
            h.Append(".met{color:#0b6b1d;font-weight:600}.not{color:#b3261e;font-weight:600}.na{color:#777}.sub{color:#666;font-size:13px}</style></head><body>");
            h.Append($"<h1>Cellular Life: final adult reports</h1><p class=\"sub\">Fixture <b>{Svg.E(fixture)}</b>. Generated by <code>cell-run all</code>. Scenario runs {runSec:F1} s, ablate {ablateSec:F1} s{(bench ? $", bench table {benchSec:F1} s" : ", bench skipped (--no-bench)")}, total {total.Elapsed.TotalSeconds:F1} s wall. Ledgers {(balanced ? "balanced at every day end of every run" : "RESIDUAL in some run")}.</p>");
            h.Append("<h2>Scenario runs</h2><table><tr><th>Run</th><th>Organism</th><th>Lines</th></tr>");
            foreach (var j in jobs)
            {
                var w = j.R.Sim.W; var ls = new StringBuilder();
                foreach (var l in j.R.Lines) ls.Append($"<span class=\"{(l.Status == "met" ? "met" : l.Status.StartsWith("NOT") ? "not" : "na")}\">{Svg.E(l.Id)} {Svg.E(l.Status)}</span>; ");
                h.Append($"<tr><td><a href=\"{j.Name}/report.html\">{Svg.E(j.Title)}</a></td><td>{(w.OrganismDead ? $"dead at tick {w.DeathTick} ({Svg.E(w.DeathCause)})" : "alive")}</td><td>{ls}</td></tr>");
            }
            h.Append("</table>");
            h.Append($"<h2>Removal table</h2><p><a href=\"ablate/ablate.md\">ablate.md</a> &middot; <a href=\"ablate/ablate.csv\">ablate.csv</a> (seed 1; one-time and sustained removal; exit {ablateCode})</p>");
            if (bench) h.Append($"<h2>Benchmark</h2><p><a href=\"bench/bench-table.md\">bench-table.md</a> &middot; <a href=\"bench/bench-table.csv\">bench-table.csv</a> (throughput, not a biological result; exit {benchCode})</p>");
            h.Append("</body></html>");
            File.WriteAllText(Path.Combine(dir, "index.html"), h.ToString());
            Console.WriteLine($"[all] total {total.Elapsed.TotalSeconds:F1} s; index: {Path.GetFullPath(Path.Combine(dir, "index.html"))}");
            return balanced && ablateCode == 0 && benchCode == 0 ? Program.ExitOk : Program.ExitFail;
        }
    }
}
