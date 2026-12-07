using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>One run with the hourly/per-tick recorder attached, plus its acceptance lines.</summary>
    public sealed class RecordedRun
    {
        public Simulation Sim; public Recorder Rec; public int ScenarioId; public string Fixture, ScenarioSpec, Name; public ulong Seed; public int Days;
        public List<LineResult> Lines;
        public double WallSec;

        public static RecordedRun Execute(Registry reg, string fixture, string scenario, ulong seed, int days, Action<Simulation> extra = null, int snapTick = -1, bool noNeurons = false)
        {
            var sim = Setup.Make(reg, fixture, scenario, seed, out var sc, out int sid, noNeurons);
            return Execute(sim, sc, sid, fixture, scenario, seed, days, extra, snapTick);
        }

        /// <summary>Same, for a scenario built by the caller (variants such as S04 at 0 %); scenarioId selects the lines.</summary>
        public static RecordedRun Execute(Registry reg, string fixture, ScenarioBuilder sc, int scenarioId, string label, ulong seed, int days)
        {
            var sim = new Simulation(Setup.BuildWorld(reg, fixture, seed), sc);
            return Execute(sim, sc, scenarioId, fixture, label, seed, days, null, -1);
        }

        static RecordedRun Execute(Simulation sim, ScenarioBuilder sc, int sid, string fixture, string scenario, ulong seed, int days, Action<Simulation> extra, int snapTick)
        {
            if (days <= 0) days = sc.Days;
            var r = new RecordedRun { Sim = sim, ScenarioId = sid, Fixture = fixture, ScenarioSpec = scenario, Seed = seed, Days = days };
            r.Rec = new Recorder(sim.W, days * Budget.TicksPerDay) { SnapTick = snapTick };
            extra?.Invoke(sim);
            r.Rec.Attach(sim);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            sim.RunDays(days);
            r.WallSec = sw.Elapsed.TotalSeconds;
            r.Lines = Cell.Run.Lines.Evaluate(r.Rec, sim, sid, fixture);
            return r;
        }
    }

    /// <summary>cell-run report: runs a scenario with the recorder and writes a static self-contained HTML report (inline CSS and
    /// SVG; no scripts, fonts or network) plus CSV files into out/cell/&lt;run-name&gt;/. `cell-run run --out dir` writes the same files.</summary>
    public static class Report
    {
        const int Day = Budget.TicksPerDay;
        static readonly CultureInfo IC = CultureInfo.InvariantCulture;

        public static int Cmd(Dictionary<string, string> o)
        {
            var reg = Registry.Default;
            string fixture = Program.Opt(o, "fixture", Setup.DefaultFixture(reg));
            string scen = Program.Opt(o, "scenario", "1");
            ulong seed = (ulong)Program.OptI(o, "seed", 1);
            int days = Program.OptI(o, "days", 0);
            bool noNeurons = o.ContainsKey("no-neurons");
            string name = Program.Opt(o, "name", $"{fixture}-s{Path.GetFileNameWithoutExtension(scen)}{(noNeurons ? "-noneurons" : "")}-seed{seed}" + (days > 0 ? $"-{days}d" : ""));
            string dir = Program.Opt(o, "out", Path.Combine("out", "cell", name));
            var r = RecordedRun.Execute(reg, fixture, scen, seed, days, noNeurons: noNeurons);
            r.Name = name;
            WriteAll(dir, r);
            foreach (var d in r.Sim.Days) if (!d.Check.Balanced) Console.WriteLine($"day {d.Day} RESIDUAL {d.Check}");
            Console.WriteLine($"{r.Sim.Scenario.Name} fixture={fixture} seed={seed} days={r.Days} wall {r.WallSec:F1} s; organism {(r.Sim.W.OrganismDead ? "dead at tick " + r.Sim.W.DeathTick + " (" + r.Sim.W.DeathCause + ")" : "alive")}");
            foreach (var l in r.Lines) Console.WriteLine($"  {l.Id,-7} {l.Status,-8} {l.Text} :: {l.Measured}");
            Console.WriteLine("report: " + Path.GetFullPath(Path.Combine(dir, "report.html")));
            bool ok = true; foreach (var d in r.Sim.Days) ok &= d.Check.Balanced;
            return ok ? 0 : 1;
        }

        // ------------------------------------------------------------------ CSV
        public static void WriteAll(string dir, RecordedRun r)
        {
            Directory.CreateDirectory(dir);
            if (r.Name == null) r.Name = Path.GetFileName(Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar));
            var rec = r.Rec; var w = r.Sim.W;
            var s = new StringBuilder("tick,day,art_glucose_conc,art_glucose_pct_day0,art_o2,art_o2_pct_day0,venous_urea_conc,venous_urea_pct_day0,body_water,body_water_pct_day0,venous_lactate_conc,lactate_total,glycogen_total,stored_fat_total,pathogen_total,insulin_sum,breathing_work,heart_work,cardiac_output,live_cells,air_o2_percent,surface_water_out_cum,urine_water_out_cum,air_o2_in_cum\n");
            foreach (int t in HourTicks(rec))
                s.Append(string.Join(",", t, (t / (double)Day).ToString("0.###", IC), rec.ArtGlu[t], Pc(rec.ArtGlu, t), rec.ArtO2[t], Pc(rec.ArtO2, t), rec.VenUrea[t], Pc(rec.VenUrea, t), rec.BodyWater[t], Pc(rec.BodyWater, t),
                    rec.VenLactate[t], rec.Lactate[t], rec.Glycogen[t], rec.StoredFat[t], rec.Pathogen[t], rec.Insulin[t], rec.Breath[t], rec.Pump[t], rec.Cardiac[t], rec.Live[t], rec.AirPercent[t],
                    rec.SurfaceWaterOut[t], rec.UrineWaterOut[t], rec.AirO2In[t])).Append('\n');
            File.WriteAllText(Path.Combine(dir, "series.csv"), s.ToString());

            var types = TypesPresent(rec);
            var p = new StringBuilder("tick,day"); foreach (int t in types) p.Append(',').Append(w.Reg.TypeById[t].Name); p.Append('\n');
            foreach (int tk in HourTicks(rec)) { p.Append(tk).Append(',').Append((tk / (double)Day).ToString("0.###", IC)); foreach (int t in types) p.Append(',').Append(rec.Count(tk, t)); p.Append('\n'); }
            File.WriteAllText(Path.Combine(dir, "population.csv"), p.ToString());

            var d = new StringBuilder("day,births_total,deaths_total");
            for (int c = 1; c < CauseInfo.Count; c++) d.Append(",deaths_").Append(CauseInfo.Names[c]);
            foreach (int t in types) d.Append(",births_").Append(w.Reg.TypeById[t].Name);
            d.Append(",ledgers_balanced,residual,hash\n");
            for (int day = 1; day <= rec.DaysRecorded; day++)
            {
                var row = DailyRow(rec, day, types);
                var de = day - 1 < r.Sim.Days.Count ? r.Sim.Days[day - 1] : null;
                d.Append(day).Append(',').Append(row.births).Append(',').Append(row.deaths);
                foreach (var v in row.byCause) d.Append(',').Append(v);
                foreach (var v in row.birthsByType) d.Append(',').Append(v);
                d.Append(',').Append(de != null && de.Check.Balanced).Append(',').Append(de != null ? de.Check.ToString() : "").Append(',').Append(de != null ? de.Hash.ToString("x16") : "").Append('\n');
            }
            File.WriteAllText(Path.Combine(dir, "daily.csv"), d.ToString());

            var ev = new StringBuilder("tick,day,kind,detail\n");
            foreach (var e in EventList(r)) ev.Append(e.tick).Append(',').Append((e.tick / (double)Day).ToString("0.###", IC)).Append(',').Append(e.kind).Append(',').Append(e.detail.Replace(',', ';')).Append('\n');
            File.WriteAllText(Path.Combine(dir, "events.csv"), ev.ToString());

            var li = new StringBuilder("id,status,line,measured\n");
            foreach (var l in r.Lines) li.Append(Csv(l.Id)).Append(',').Append(Csv(l.Status)).Append(',').Append(Csv(l.Text)).Append(',').Append(Csv(l.Measured)).Append('\n');
            File.WriteAllText(Path.Combine(dir, "lines.csv"), li.ToString());

            File.WriteAllText(Path.Combine(dir, "report.html"), Html(r));
        }

        static string Csv(string v) => "\"" + (v ?? "").Replace("\"", "\"\"") + "\"";
        static string Pc(long[] a, int t) { double v = Lines.Pct(a[t], a[0]); return double.IsNaN(v) ? "" : v.ToString("0.##", IC); }

        static IEnumerable<int> HourTicks(Recorder rec) { for (int t = 0; t <= rec.LastTick; t += 60) yield return t; if (rec.LastTick % 60 != 0) yield return rec.LastTick; }

        static List<int> TypesPresent(Recorder rec)
        {
            var l = new List<int>();
            for (int t = 0; t < rec.NTypes; t++)
            {
                if (rec.W.Reg.TypeById[t] == null) continue;
                bool any = rec.Count0(t) > 0;
                for (int tk = 0; !any && tk <= rec.LastTick; tk += 60) any = rec.Count(tk, t) > 0;
                if (any) l.Add(t);
            }
            return l;
        }

        static (int births, int deaths, int[] byCause, int[] birthsByType) DailyRow(Recorder rec, int day, List<int> types)
        {
            var bc = new int[CauseInfo.Count - 1]; int births = 0, deaths = 0; var bt = new int[types.Count];
            for (int t = 0; t < rec.NTypes; t++)
            {
                int b = rec.Births[day * rec.NTypes + t] - rec.Births[(day - 1) * rec.NTypes + t];
                births += b;
                int ix = types.IndexOf(t); if (ix >= 0) bt[ix] = b;
                for (int c = 1; c < CauseInfo.Count; c++) { int n = rec.DeathsOfCause(day, t, c) - rec.DeathsOfCause(day - 1, t, c); bc[c - 1] += n; deaths += n; }
            }
            return (births, deaths, bc, bt);
        }

        // ------------------------------------------------------------------ events
        public static List<(int tick, string kind, string detail)> EventList(RecordedRun r)
        {
            var list = new List<(int, string, string)>();
            var reg = r.Sim.W.Reg;
            foreach (var e in r.Sim.Scenario.Events)
            {
                string what = Describe(e, reg);
                if (e.Period > 0 && (e.Kind == EvKind.Meal || e.Kind == EvKind.Water || e.Kind == EvKind.Maternal))
                {
                    list.Add((e.Start, e.Kind + " schedule starts", what));
                    if (e.End > 0) list.Add((e.End, e.Kind + " schedule ends", what));
                    continue;
                }
                for (int t = e.Start; t <= r.Rec.LastTick; t += Math.Max(1, e.Period))
                {
                    if (e.End > 0 && t >= e.End) break;
                    list.Add((t, e.Kind.ToString(), what));
                    if (e.Period <= 0) break;
                }
            }
            list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
            return list;
        }

        static string Describe(ScenarioEvent e, Registry reg)
        {
            string comp = e.Comp >= 0 && e.Comp < reg.CompById.Length && reg.CompById[e.Comp] != null ? reg.CompById[e.Comp].Name : e.Comp < 0 ? "anywhere" : "comp " + e.Comp;
            switch (e.Kind)
            {
                case EvKind.AirO2: return $"air O2 {e.Value} % of normal";
                case EvKind.Removal: return $"remove {(e.Count < 0 ? "all" : e.Count.ToString())} {(e.Type >= 0 && e.Type < reg.TypeById.Length && reg.TypeById[e.Type] != null ? reg.TypeById[e.Type].Name : "type " + e.Type)} ({comp})";
                case EvKind.Injury: return $"injury {comp}: {e.Count} cells, {e.Value / 10.0:F1} % of blood, damage {e.Duration}";
                case EvKind.Pathogen: return $"pathogen {comp} load {e.Amounts[0]}";
                case EvKind.Exertion: return $"exertion {comp} level {e.Value} for {e.Duration} ticks";
                default:
                    var sb = new StringBuilder(); for (int s = 0; s < S.PoolCount; s++) if (e.Amounts[s] > 0) sb.Append(S.Names[s]).Append(' ').Append(e.Amounts[s]).Append(' ');
                    return (e.Period > 0 ? $"every {e.Period} ticks from {e.Start}" + (e.End > 0 ? $" until {e.End}" : "") + ": " : "") + sb.ToString().Trim();
            }
        }

        static List<Svg.Marker> Markers(RecordedRun r)
        {
            var m = new List<Svg.Marker>();
            foreach (var e in EventList(r))
            {
                bool routine = (e.kind.StartsWith("Meal") || e.kind.StartsWith("Water")) && e.kind.EndsWith("starts") && e.tick < Day;
                if (routine) continue;
                m.Add(new Svg.Marker { X = e.tick / (double)Day, Label = e.kind.Replace(" schedule", "") + (e.kind == "AirO2" ? " " + e.detail.Replace("air O2 ", "").Replace(" of normal", "") : "") });
            }
            var w = r.Sim.W;
            if (w.OrganismDead) m.Add(new Svg.Marker { X = w.DeathTick / (double)Day, Label = "organism death" });
            return m;
        }

        // ------------------------------------------------------------------ HTML
        static Svg.Series SerTick(string name, int from, int to, Func<int, double> f, string color = null)
        {
            var xs = new List<double>(); var ys = new List<double>();
            for (int t = from; t <= to; t++) { xs.Add(t / (double)Day); ys.Add(f(t)); }
            return new Svg.Series { Name = name, Color = color, X = xs.ToArray(), Y = ys.ToArray() };
        }

        /// <summary>Per-tick detail of a short challenge (S07 exertion: 1 hour before to 2 hours after) and per-day urine water
        /// (S03 dehydration); the hourly charts above cannot show a 30-minute event.</summary>
        static void ChallengeDetail(StringBuilder h, RecordedRun r, Recorder rec, List<Svg.Marker> marks)
        {
            ScenarioEvent ex = null; foreach (var e in r.Sim.Scenario.Events) if (e.Kind == EvKind.Exertion) { ex = e; break; }
            if (ex != null)
            {
                int a = Math.Max(0, ex.Start - 60), b = Math.Min(rec.LastTick, ex.Start + Math.Max(1, ex.Duration) + 120);
                var m = new List<Svg.Marker> { new Svg.Marker { X = ex.Start / (double)Day, Label = "exertion" }, new Svg.Marker { X = (ex.Start + ex.Duration) / (double)Day, Label = "end" } };
                h.Append("<h2>Exertion window (per tick)</h2><p class=\"sub\">One hour before the exertion to two hours after it; x axis in days.</p>");
                h.Append(Svg.Line("Breathing and heart work (mean over the last ticks)", "work units per tick", new List<Svg.Series> { SerTick("breathing", a, b, t => rec.Breath[t]), SerTick("heart", a, b, t => rec.Pump[t]) }, m, yMinForce: 0));
                h.Append(Svg.Line("Lactate: Venous pool and Muscle tissue pool concentration", "amount per 1000 volume", new List<Svg.Series> { SerTick("venous", a, b, t => rec.VenLactate[t]), SerTick("muscle tissue", a, b, t => rec.MuscleLactate[t]) }, m, yMinForce: 0));
                h.Append(Svg.Line("Muscle tissue pool O2 concentration", "amount per 1000 volume", new List<Svg.Series> { SerTick("muscle tissue O2", a, b, t => rec.MuscleO2[t]) }, m, yMinForce: 0));
                h.Append(Svg.Line("Damage of skeletal muscle cells in the Muscle compartment (sum and largest one cell)", "damage", new List<Svg.Series> { SerTick("sum", a, b, t => rec.MuscleDmgSum[t]), SerTick("largest", a, b, t => rec.MuscleDmgMax[t]) }, m, yMinForce: 0));
            }
            bool water = false; foreach (var e in r.Sim.Scenario.Events) if (e.Kind == EvKind.Water && e.End > 0) water = true;
            int nd = rec.DaysRecorded;
            if (water && nd > 0)
            {
                var v = new double[nd][];
                for (int d = 0; d < nd; d++) v[d] = new double[] { rec.UrineWaterOut[(d + 1) * Day] - rec.UrineWaterOut[d * Day], rec.SurfaceWaterOut[(d + 1) * Day] - rec.SurfaceWaterOut[d * Day] };
                h.Append("<h2>Water out per day</h2>");
                h.Append(Svg.StackedBars("Urine and BodySurface water per day (bar 1 = day 0)", "water units", new[] { "urine", "body surface" }, v));
            }
        }

        static Svg.Series Ser(Recorder rec, string name, Func<int, double> f, string color = null)
        {
            var xs = new List<double>(); var ys = new List<double>();
            foreach (int t in HourTicks(rec)) { xs.Add(t / (double)Day); ys.Add(f(t)); }
            return new Svg.Series { Name = name, Color = color, X = xs.ToArray(), Y = ys.ToArray() };
        }

        static string StatusCell(string st)
        {
            string cls = st == "met" ? "ok" : st.StartsWith("NOT") ? "bad" : "na";
            string mark = st == "met" ? "&#10003; " : st.StartsWith("NOT") ? "&#10007; " : "&#8211; ";
            return $"<td class=\"{cls}\">{mark}{Svg.E(st)}</td>";
        }

        public static string Html(RecordedRun r)
        {
            var rec = r.Rec; var w = r.Sim.W; var marks = Markers(r);
            var h = new StringBuilder();
            string title = $"Cellular Life run: {r.Name}";
            h.Append("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\"><title>").Append(Svg.E(title)).Append("</title><style>");
            h.Append("body{background:#fafaf7;color:#191919;font:14px/1.45 system-ui,-apple-system,'Segoe UI',sans-serif;margin:0 auto;max-width:960px;padding:24px}");
            h.Append("h1{font-size:22px;margin:0 0 4px}h2{font-size:17px;margin:28px 0 8px;border-bottom:1px solid #ddd;padding-bottom:4px}p.sub{color:#666;margin:0 0 12px}");
            h.Append("table{border-collapse:collapse;font-size:12.5px;margin:6px 0 12px}th,td{border:1px solid #e0e0e0;padding:3px 7px;text-align:left;vertical-align:top}th{background:#f0f0ec}");
            h.Append("td.num{text-align:right;font-variant-numeric:tabular-nums}td.ok{color:#0b6b1d;font-weight:600}td.bad{color:#b3261e;font-weight:600}td.na{color:#666}");
            h.Append(".chart{background:#fff;border:1px solid #e6e6e6;border-radius:6px;margin:6px 0;max-width:100%;height:auto}.grid{display:flex;flex-wrap:wrap;gap:8px}");
            h.Append(".note{background:#fff6dd;border:1px solid #f0d890;padding:8px 12px;border-radius:6px}.alive{color:#0b6b1d;font-weight:600}.dead{color:#b3261e;font-weight:600}details{margin:6px 0}");
            h.Append("</style></head><body>");
            h.Append($"<h1>{Svg.E(title)}</h1><p class=\"sub\">{Svg.E(r.Sim.Scenario.Name)} &middot; fixture <b>{Svg.E(r.Fixture)}</b> &middot; seed {r.Seed} &middot; {rec.DaysRecorded} of {r.Days} days run &middot; {w.Ledger.Count0Sum()} cells at day 0, {w.Live} at end &middot; one tick = one simulated minute</p>");
            if (r.Fixture != "adult") h.Append($"<p class=\"note\">Fixture '{Svg.E(r.Fixture)}' is not the adult body. Everything below is measured on it, but it is not biological evidence for the adult acceptance lines.</p>");
            h.Append("<p>Organism: ").Append(w.OrganismDead ? $"<span class=\"dead\">dead at tick {w.DeathTick} (day {w.DeathTick / (double)Day:F2}), cause: {Svg.E(w.DeathCause)}</span>" : "<span class=\"alive\">alive at the end of the run</span>").Append("</p>");

            h.Append("<h2>Challenge outcome: acceptance lines measured in this run</h2>");
            h.Append("<table><tr><th>Line</th><th>Status</th><th>Acceptance line (ACCEPTANCE.md)</th><th>Measured</th></tr>");
            foreach (var l in r.Lines) h.Append($"<tr><td>{Svg.E(l.Id)}</td>{StatusCell(l.Status)}<td>{Svg.E(l.Text)}</td><td>{Svg.E(l.Measured)}</td></tr>");
            h.Append("</table>");
            if (r.ScenarioId < 1 || r.ScenarioId > 7) h.Append("<p class=\"sub\">This scenario has no challenge lines of its own; only the always-lines are shown.</p>");

            h.Append("<h2>Substance levels (hourly, percent of day 0)</h2><p class=\"sub\">Shaded: designed normal band from ACCEPTANCE.md (checked on every tick after day 2). Dashed lines: scenario events.</p>");
            string[] names = { "Blood glucose (Arterial pool concentration)", "Arterial oxygen (Arterial pool O2 + O2 in " + (rec.CountsRedCells ? "red cells" : "light carrier cells") + " there)", "Blood urea (Venous pool concentration)", "Body water (all pools and cells)" };
            for (int k = 0; k < 4; k++)
            {
                var a = Lines.BandSeries(rec, k); int kk = k;
                var band = Lines.Bands[k];
                string bl = double.IsInfinity(band.hi) ? $"normal: at least {band.lo:0} %" : band.lo <= 0 ? $"normal: at most {band.hi:0} %" : $"normal: {band.lo:0} to {band.hi:0} %";
                double share = Lines.BandShare(rec, k);
                string t2 = names[k] + (double.IsNaN(share) ? "" : $" — in band {share:F1} % of ticks after day 2");
                if (a[0] == 0) { h.Append($"<p class=\"sub\">{Svg.E(names[k])}: day-0 value is 0, no percent chart.</p>"); continue; }
                h.Append(Svg.Line(t2, "% of day 0", new List<Svg.Series> { Ser(rec, names[k], t => Lines.Pct(a[t], a[0]), Svg.Palette[0]) }, marks, band.lo, band.hi, bandLabel: bl, yMinForce: 0));
            }
            void Abs(string nm, long[] a, string unit)
            {
                bool pct = a[0] != 0;
                h.Append(Svg.Line(nm + (pct ? "" : " (absolute; day 0 is 0)"), pct ? "% of day 0" : unit, new List<Svg.Series> { Ser(rec, nm, t => pct ? Lines.Pct(a[t], a[0]) : a[t], Svg.Palette[0]) }, marks, yMinForce: 0));
            }
            Abs("Lactate (Venous pool concentration)", rec.VenLactate, "amount per 1000 volume");
            Abs("Stored fat (whole body)", rec.StoredFat, "units");
            Abs("Glycogen (whole body)", rec.Glycogen, "units");

            h.Append("<h2>Rates and flows</h2>");
            h.Append(Svg.Line("Breathing and heart work (mean Move work over the last ticks)", "work units per tick", new List<Svg.Series> { Ser(rec, "breathing", t => rec.Breath[t]), Ser(rec, "heart", t => rec.Pump[t]) }, marks, yMinForce: 0));
            bool anyPath = false; for (int t = 0; t <= rec.LastTick && !anyPath; t++) anyPath = rec.Pathogen[t] != 0;
            if (anyPath) h.Append(Svg.Line("Pathogen load (all pools)", "load", new List<Svg.Series> { Ser(rec, "pathogen", t => rec.Pathogen[t], Svg.Palette[7]) }, marks, yMinForce: 0));
            h.Append(Svg.Line("Water out per hour through BodySurface and Urine", "water units per hour", new List<Svg.Series> {
                Ser(rec, "body surface", t => t >= 60 ? rec.SurfaceWaterOut[t] - rec.SurfaceWaterOut[t - 60] : double.NaN),
                Ser(rec, "urine", t => t >= 60 ? rec.UrineWaterOut[t] - rec.UrineWaterOut[t - 60] : double.NaN) }, marks, yMinForce: 0));

            ChallengeDetail(h, r, rec, marks);

            h.Append("<h2>Population per cell type (hourly)</h2><p class=\"sub\">Count of living cells; grey line at the day-0 count.</p><div class=\"grid\">");
            var types = TypesPresent(rec);
            foreach (int t in types)
            {
                int c0 = rec.Count0(t);
                var ser = new List<Svg.Series> { Ser(rec, w.Reg.TypeById[t].Name, tk => rec.Count(tk, t), Svg.Palette[0]) };
                var s0 = Ser(rec, "day 0", tk => c0, "#b3b3b3"); ser.Insert(0, s0);
                int end = rec.Count(rec.LastTick, t);
                h.Append(SmallLine($"{w.Reg.TypeById[t].Name}: {c0} → {end}", ser));
            }
            h.Append("</div>");

            h.Append("<h2>Births and deaths per day, with causes</h2>");
            int nd = rec.DaysRecorded;
            if (nd > 0)
            {
                string[] cats = { "unmet need (Energy, Oxygen, Nutrition, Hydration, Waste, Integrity)", "age", "injury, removal, pathogen" };
                var vals = new double[nd][]; var births = new double[nd][];
                for (int d = 1; d <= nd; d++)
                {
                    var row = DailyRow(rec, d, types);
                    double need = 0; for (int c = 0; c < 6; c++) need += row.byCause[c];
                    vals[d - 1] = new[] { need, row.byCause[(int)Cause.Age - 1], row.deaths - need - row.byCause[(int)Cause.Age - 1] };
                    births[d - 1] = new double[] { row.births };
                }
                h.Append(Svg.StackedBars("Deaths per day by cause group", "cells", cats, vals));
                h.Append(Svg.StackedBars("Births per day (divisions and burst daughters)", "cells", new[] { "births" }, births));
                h.Append("<details><summary>Table: births and deaths per day by cause and type</summary><table><tr><th>Day</th><th>Births</th><th>Deaths</th>");
                for (int c = 1; c < CauseInfo.Count; c++) h.Append("<th>").Append(CauseInfo.Names[c]).Append("</th>");
                foreach (int t in types) h.Append("<th>births ").Append(Svg.E(w.Reg.TypeById[t].Name)).Append("</th>");
                h.Append("</tr>");
                for (int d = 1; d <= nd; d++)
                {
                    var row = DailyRow(rec, d, types);
                    h.Append($"<tr><td class=\"num\">{d}</td><td class=\"num\">{row.births}</td><td class=\"num\">{row.deaths}</td>");
                    foreach (var v in row.byCause) h.Append($"<td class=\"num\">{v}</td>");
                    foreach (var v in row.birthsByType) h.Append($"<td class=\"num\">{v}</td>");
                    h.Append("</tr>");
                }
                h.Append("</table></details>");
                h.Append("<p>Deaths over the whole run by type and cause:</p><table><tr><th>Type</th><th>Day 0</th><th>End</th><th>Births</th><th>Deaths by cause</th></tr>");
                foreach (int t in types)
                {
                    var dc = new StringBuilder();
                    for (int c = 1; c < CauseInfo.Count; c++) { int n = w.Ledger.Deaths[t * CauseInfo.Count + c]; if (n > 0) dc.Append(CauseInfo.Names[c]).Append(' ').Append(n).Append("; "); }
                    h.Append($"<tr><td>{Svg.E(w.Reg.TypeById[t].Name)}</td><td class=\"num\">{rec.Count0(t)}</td><td class=\"num\">{w.CountByType[t]}</td><td class=\"num\">{w.Ledger.Births[t] + w.Ledger.BurstBirths[t]}</td><td>{Svg.E(dc.ToString())}</td></tr>");
                }
                h.Append("</table>");
            }

            h.Append("<h2>Ledger residuals per day</h2><p class=\"sub\">Matter per substance, mass, ATP and cell counts; all zero = balanced (ACCEPTANCE A1-A3). Hash = World.Hash() at the day end.</p>");
            h.Append("<table><tr><th>Day</th><th>Tick</th><th>Live</th><th>Balanced</th><th>Residuals</th><th>Day-end hash</th></tr>");
            foreach (var d in r.Sim.Days) h.Append($"<tr><td class=\"num\">{d.Day}</td><td class=\"num\">{d.Tick}</td><td class=\"num\">{d.Live}</td>{StatusCell(d.Check.Balanced ? "met" : "NOT met")}<td>{Svg.E(d.Check.ToString())}</td><td><code>{d.Hash:x16}</code></td></tr>");
            h.Append("</table>");

            h.Append("<h2>Scenario events</h2><table><tr><th>Tick</th><th>Day</th><th>Event</th><th>Detail</th></tr>");
            foreach (var e in EventList(r))
            {
                if ((e.kind == "Meal" || e.kind == "Water")) continue;
                h.Append($"<tr><td class=\"num\">{e.tick}</td><td class=\"num\">{e.tick / (double)Day:F3}</td><td>{Svg.E(e.kind)}</td><td>{Svg.E(e.detail)}</td></tr>");
            }
            h.Append("</table>");
            h.Append($"<p class=\"sub\">Files beside this report: series.csv (hourly levels), population.csv, daily.csv, events.csv, lines.csv. Recording reads the world after each tick and never writes to it (run <code>cell-run run --check</code> to compare hashes with an unrecorded run). Simulated in {r.WallSec:F1} s wall time.</p>");
            h.Append("</body></html>");
            return h.ToString();
        }

        static string SmallLine(string title, List<Svg.Series> s) => Svg.Line(title, "cells", s, null, width: 300, height: 150, yMinForce: 0, legend: false);
    }
}
