using System;
using System.Collections.Generic;
using System.Globalization;
using Cell.Sim;

namespace Cell.Run
{
    public sealed class LineResult
    {
        public string Id, Text, Measured, Status; // Status: met | NOT met | n/a
        public LineResult(string id, string text, string measured, string status) { Id = id; Text = text; Measured = measured; Status = status; }
        public static string Met(bool b) => b ? "met" : "NOT met";
    }

    /// <summary>Measures ACCEPTANCE lines from one recorded run. Thresholds are the frozen ones in ACCEPTANCE.md; nothing here
    /// is tuned. A line that the run cannot show (event missing, run too short, type absent) is "n/a" with the reason.</summary>
    public static class Lines
    {
        const int Day = Budget.TicksPerDay;
        static string P(double v) => double.IsNaN(v) ? "n/a" : v.ToString("F1", CultureInfo.InvariantCulture) + " %";
        public static double Pct(long v, long reference) => reference == 0 ? double.NaN : v * 100.0 / reference;

        /// <summary>The four designed normal bands (ACCEPTANCE Definitions), as % of day 0.</summary>
        public static readonly (string name, double lo, double hi)[] Bands =
        {
            ("blood glucose (arterial conc.)", 50, 300), ("arterial oxygen", 50, double.PositiveInfinity), ("blood urea (venous conc.)", 0, 500), ("body water", 90, 110),
        };
        public static long[] BandSeries(Recorder r, int k) => k == 0 ? r.ArtGlu : k == 1 ? r.ArtO2 : k == 2 ? r.VenUrea : r.BodyWater;

        public static bool InBand(Recorder r, int k, int t)
        {
            var s = BandSeries(r, k); double v = Pct(s[t], s[0]);
            return !double.IsNaN(v) && v >= Bands[k].lo && v <= Bands[k].hi;
        }

        /// <summary>Share of ticks after day 2 inside band k, percent; NaN if no such ticks or no day-0 reference.</summary>
        public static double BandShare(Recorder r, int k)
        {
            if (BandSeries(r, k)[0] == 0) return double.NaN;
            int n = 0, inb = 0;
            for (int t = 2 * Day + 1; t <= r.LastTick; t++) { n++; if (InBand(r, k, t)) inb++; }
            return n == 0 ? double.NaN : inb * 100.0 / n;
        }

        static double Mean(int[] a, int from, int to)
        {
            from = Math.Max(0, from); if (to <= from) return double.NaN;
            double s = 0; for (int t = from; t < to; t++) s += a[t]; return s / (to - from);
        }

        static int NeedDeaths(Recorder r, int day)
        {
            int n = 0;
            for (int t = 0; t < r.NTypes; t++) for (int c = 1; c <= 6; c++) n += r.DeathsOfCause(day, t, c);
            return n;
        }

        static int RoleDeaths(World w, Role role)
        {
            int n = 0;
            for (int t = 0; t < w.Reg.TypeById.Length; t++) { var d = w.Reg.TypeById[t]; if (d != null && (d.Roles & role) != 0) n += w.Ledger.DeathsOf(t); }
            return n;
        }

        static int RoleCount0(World w, Role role) => w.Count0Role(role);

        public static List<LineResult> Evaluate(Recorder r, Simulation sim, int scenarioId, string fixture)
        {
            var L = new List<LineResult>();
            var w = sim.W;
            // ---- Always (A1-A4 as far as one run shows them)
            bool allBal = true; foreach (var d in sim.Days) allBal &= d.Check.Balanced;
            L.Add(new LineResult("A1-A3", "Matter, energy and cell ledgers balance at every day end", $"{sim.Days.Count} day ends, {(allBal ? "all balanced" : "RESIDUAL")}", LineResult.Met(allBal)));
            int sid = scenarioId;
            if (sid == 1) Healthy(L, r, sim, fixture);
            else if (sid == 2) Fasting(L, r, sim);
            else if (sid == 3) Dehydration(L, r, sim);
            else if (sid == 4) LowOxygen(L, r, sim);
            else if (sid == 5) Bleeding(L, r, sim);
            else if (sid == 6) Infection(L, r, sim);
            else if (sid == 7) Exertion(L, r, sim);
            if (fixture != "adult")
                foreach (var l in L) if (l.Id != "A1-A3") l.Measured += $" [fixture '{fixture}', not the adult body: measured, not acceptance evidence]";
            return L;
        }

        static void Healthy(List<LineResult> L, Recorder r, Simulation sim, string fixture)
        {
            var w = sim.W;
            int days = r.LastTick / Day;
            bool alive = !w.OrganismDead;
            L.Add(new LineResult("B1", "The organism is alive at day 30", alive ? $"alive at day {days}" : $"dead at tick {w.DeathTick} ({w.DeathCause})", days < 30 && alive ? "n/a" : LineResult.Met(alive && days >= 30)));
            var worst = ""; double worstDev = 0; bool b2 = true;
            for (int t = 0; t < r.NTypes; t++)
            {
                int c0 = r.Count0(t); if (c0 == 0) continue;
                int c = r.Count(r.LastTick, t); double dev = Math.Abs(c - c0) * 100.0 / c0;
                if (dev > worstDev) { worstDev = dev; worst = $"{w.Reg.TypeById[t].Name} {c0} -> {c}"; }
                if (dev > 15) b2 = false;
            }
            L.Add(new LineResult("B2", "Every type's population at day 30 is within 15 % of day 0", $"largest change {worstDev:F1} % ({worst}) at day {days}", days < 30 ? "n/a (run shorter than 30 days)" : LineResult.Met(b2)));
            int nd = RoleDeaths(w, Role.Neuron), hd = RoleDeaths(w, Role.Pump);
            bool hasNeuronOrPump = RoleCount0(w, Role.Neuron) + RoleCount0(w, Role.Pump) > 0;
            L.Add(new LineResult("B3", "No neuron and no heart muscle cell dies", $"neuron deaths {nd}, heart muscle (pump) deaths {hd}", hasNeuronOrPump ? LineResult.Met(nd == 0 && hd == 0) : "n/a (no neurons or pumps in fixture)"));
            var sb = new List<string>(); bool b4 = true, any = false;
            for (int k = 0; k < Bands.Length; k++)
            {
                double s = BandShare(r, k);
                sb.Add($"{Bands[k].name} {P(s)}");
                if (!double.IsNaN(s)) { any = true; if (s < 95) b4 = false; }
            }
            L.Add(new LineResult("B4", "Glucose, arterial O2, urea and body water inside their bands on at least 95 % of ticks after day 2", string.Join("; ", sb), any ? LineResult.Met(b4) : "n/a"));
            int pop0 = 0; for (int t = 0; t < r.NTypes; t++) pop0 += r.Count0(t);
            int worstDay = 0, worstN = 0; bool b5 = true;
            for (int d = 1; d <= days && d < r.MaxDays; d++)
            {
                int n = NeedDeaths(r, d) - NeedDeaths(r, d - 1);
                if (n > worstN) { worstN = n; worstDay = d; }
                if (n * 100 > pop0) b5 = false;
            }
            L.Add(new LineResult("B5", "Deaths from an unmet need at most 1 % of the population per day, every day", $"worst day {worstDay}: {worstN} need deaths (limit {pop0 / 100} at {pop0} cells)", LineResult.Met(b5)));
        }

        // first periodic meal schedule end (fast start) and the first meal schedule starting after it (refeed)
        static void FastWindow(ScenarioBuilder sc, EvKind kind, out int fastStart, out int refeed)
        {
            fastStart = -1; refeed = -1;
            foreach (var e in sc.Events) if (e.Kind == kind && e.End > 0 && e.Period > 0) { int lastFire = e.Start + (e.End - 1 - e.Start) / e.Period * e.Period; int endF = lastFire + 1; if (fastStart < 0 || endF > fastStart) fastStart = endF; }
            if (fastStart < 0) return;
            foreach (var e in sc.Events) if (e.Kind == kind && e.Start >= fastStart && (refeed < 0 || e.Start < refeed)) refeed = e.Start;
        }

        static int FirstTick(Recorder r, int from, int to, Func<int, bool> f)
        {
            for (int t = Math.Max(0, from); t <= Math.Min(to, r.LastTick); t++) if (f(t)) return t;
            return -1;
        }

        static void Fasting(List<LineResult> L, Recorder r, Simulation sim)
        {
            FastWindow(sim.Scenario, EvKind.Meal, out int fs, out int rf);
            if (fs < 0) { L.Add(new LineResult("C2", "S02 fasting lines", "no meal schedule with an end found", "n/a")); return; }
            long g0 = r.Glycogen[Math.Min(fs, r.LastTick)], f0 = r.StoredFat[Math.Min(fs, r.LastTick)];
            int end = rf > 0 ? rf : r.LastTick;
            int tg = FirstTick(r, fs, end, t => r.Glycogen[t] * 2 <= g0), tf = FirstTick(r, fs, end, t => r.StoredFat[t] * 10 <= f0 * 9);
            bool a = tg >= 0 && (tf < 0 || tg < tf);
            L.Add(new LineResult("C2a", "Total glycogen falls by at least 50 % before total stored fat falls by 10 %", $"fast from tick {fs}: glycogen -50 % at tick {(tg < 0 ? "never" : tg.ToString())}, stored fat -10 % at tick {(tf < 0 ? "never" : tf.ToString())}", LineResult.Met(a)));
            long fEnd = r.StoredFat[Math.Min(end, r.LastTick)];
            L.Add(new LineResult("C2b", "Stored fat falls over the fast", $"stored fat {f0} -> {fEnd} ({P(Pct(fEnd, f0))})", LineResult.Met(fEnd < f0)));
            double minG = double.MaxValue; int minT = 0;
            for (int t = 1; t <= r.LastTick; t++) { double v = Pct(r.ArtGlu[t], r.ArtGlu[0]); if (v < minG) { minG = v; minT = t; } }
            L.Add(new LineResult("C2c", "Arterial glucose never in its critical band (below 25 % of day 0)", $"minimum {P(minG)} at tick {minT}", LineResult.Met(minG >= 25)));
            if (rf < 0 || rf > r.LastTick) { L.Add(new LineResult("C2d", "Glycogen back to at least 80 % of day 0 within 2 days of refeeding", "no refeeding inside the run", "n/a")); return; }
            int tb = FirstTick(r, rf, rf + 2 * Day, t => r.Glycogen[t] * 10 >= r.Glycogen[0] * 8);
            L.Add(new LineResult("C2d", "Glycogen back to at least 80 % of day 0 within 2 days of refeeding", tb < 0 ? $"not within 2 days of tick {rf} (max reached {P(Pct(Max(r.Glycogen, rf, rf + 2 * Day, r), r.Glycogen[0]))})" : $"at tick {tb} ({(tb - rf) / 60.0:F1} h after refeeding)", rf + 2 * Day > r.LastTick && tb < 0 ? "n/a (run too short)" : LineResult.Met(tb >= 0)));
        }

        static long Max(long[] a, int from, int to, Recorder r) { long m = long.MinValue; for (int t = from; t <= Math.Min(to, r.LastTick); t++) m = Math.Max(m, a[t]); return m; }

        static long UrineDay(Recorder r, int d) => (d + 1) * Day <= r.LastTick && d >= 0 ? r.UrineWaterOut[(d + 1) * Day] - r.UrineWaterOut[d * Day] : -1;

        static void Dehydration(List<LineResult> L, Recorder r, Simulation sim)
        {
            FastWindow(sim.Scenario, EvKind.Water, out int ds, out int rw);
            if (ds < 0) { L.Add(new LineResult("C3", "S03 dehydration lines", "no water schedule with an end found", "n/a")); return; }
            // first full dry day: the day after the last drink; dry days run up to the first drink again
            int d0 = (ds + Day - 1) / Day, d1 = rw > 0 ? rw / Day : d0 + 1;
            long before = d0 >= 1 ? UrineDay(r, d0 - 1) : -1;
            var dry = new List<string>(); bool falls = before >= 0, any = false;
            for (int d = d0; d < d1; d++) { long u = UrineDay(r, d); if (u < 0) continue; any = true; dry.Add($"day {d}: {u}"); if (u >= before) falls = false; }
            L.Add(new LineResult("C3a", "Urine water per day falls during the dry days", $"day {d0 - 1} (drinking): {before}; dry {string.Join(", ", dry)}", before < 0 || !any ? "n/a" : LineResult.Met(falls)));
            L.Add(new LineResult("C3b", "The organism survives", sim.W.OrganismDead ? $"dead at tick {sim.W.DeathTick} ({sim.W.DeathCause})" : $"alive at day {r.LastTick / Day}", LineResult.Met(!sim.W.OrganismDead)));
            double minW = double.MaxValue; int minT = 0;
            for (int t = ds; t <= Math.Min(r.LastTick, rw > 0 ? rw : r.LastTick); t++) { double v = Pct(r.BodyWater[t], r.BodyWater[0]); if (v < minW) { minW = v; minT = t; } }
            if (rw < 0 || rw > r.LastTick) { L.Add(new LineResult("C3c", "Body water back in band within 2 days of drinking", $"lowest {P(minW)} at tick {minT}; no drinking resumes inside the run", "n/a")); return; }
            // back in band: from the first tick in band on, it stays in band to the end of the 2-day window
            int lastOut = -1; for (int t = rw; t <= Math.Min(rw + 2 * Day, r.LastTick); t++) if (!InBand(r, 3, t)) lastOut = t;
            int tb = lastOut < 0 ? rw : lastOut + 1;
            bool ok = tb <= Math.Min(rw + 2 * Day, r.LastTick) && rw + 2 * Day <= r.LastTick;
            L.Add(new LineResult("C3c", "Body water back in band within 2 days of drinking", $"lowest {P(minW)} at tick {minT}; drinking again at tick {rw}; " + (tb <= Math.Min(rw + 2 * Day, r.LastTick) ? $"in band from tick {tb} ({(tb - rw) / 60.0:F1} h after) to the end of the window, at {P(Pct(r.BodyWater[Math.Min(rw + 2 * Day, r.LastTick)], r.BodyWater[0]))}" : $"still out of band at tick {Math.Min(rw + 2 * Day, r.LastTick)} ({P(Pct(r.BodyWater[Math.Min(rw + 2 * Day, r.LastTick)], r.BodyWater[0]))})"),
                rw + 2 * Day > r.LastTick ? "n/a (run too short)" : LineResult.Met(ok)));
        }

        /// <summary>Rate rise as ACCEPTANCE defines it: mean over the challenge window against the mean over the 60 ticks before.</summary>
        public static double Rise(int[] a, int start, int end) { double b = Mean(a, start - 60, start), m = Mean(a, start, end); return b > 0 ? (m / b - 1) * 100 : double.NaN; }

        static void LowOxygen(List<LineResult> L, Recorder r, Simulation sim)
        {
            ScenarioEvent low = null, back = null;
            foreach (var e in sim.Scenario.Events) if (e.Kind == EvKind.AirO2) { if (low == null && e.Value < Budget.NormalAirO2Percent) low = e; else if (low != null && back == null && e.Start > low.Start) back = e; }
            if (low == null) { L.Add(new LineResult("C4", "S04 lines", "no low-oxygen event", "n/a")); return; }
            var w = sim.W;
            if (low.Value == 0)
            {
                bool died = w.OrganismDead && w.DeathCause == "all neurons dead";
                L.Add(new LineResult("C4b", "Air O2 0 %: all brain neurons dead within 30 ticks; organism death recorded as \"all neurons dead\"", w.OrganismDead ? $"organism dead at tick {w.DeathTick} ({w.DeathCause}), {w.DeathTick - low.Start} ticks after the change" : "organism alive", LineResult.Met(died && w.DeathTick - low.Start <= 30)));
                return;
            }
            int s = low.Start, e2 = back != null ? back.Start : r.LastTick + 1;
            if (s >= r.LastTick) { L.Add(new LineResult("C4a", "S04 lines", "challenge after run end", "n/a")); return; }
            double br = Rise(r.Breath, s, Math.Min(e2, r.LastTick + 1)), hr = Rise(r.Pump, s, Math.Min(e2, r.LastTick + 1));
            L.Add(new LineResult("C4a-1", $"Air O2 {low.Value} %: breathing rate rises by at least 20 %", $"breathing {P(br)}", double.IsNaN(br) ? "n/a" : LineResult.Met(br >= 20)));
            L.Add(new LineResult("C4a-2", $"Air O2 {low.Value} %: heart rate rises by at least 20 %", $"heart {P(hr)}", double.IsNaN(hr) ? "n/a" : LineResult.Met(hr >= 20)));
            int nd = RoleDeaths(w, Role.Neuron);
            L.Add(new LineResult("C4a-3", "No neuron dies", $"neuron deaths {nd}", RoleCount0(w, Role.Neuron) == 0 ? "n/a (no neurons in fixture)" : LineResult.Met(nd == 0)));
        }

        static ScenarioEvent First(ScenarioBuilder sc, EvKind k) { foreach (var e in sc.Events) if (e.Kind == k) return e; return null; }

        /// <summary>First tick after `from` (within `within` ticks) at which the hourly BodySurface water outflow is at most 110 % of
        /// the hourly outflow over the 60 ticks before `from`; -1 if never.</summary>
        public static int BleedStops(Recorder r, int from, int within)
        {
            if (from < 60 || from > r.LastTick) return -1;
            long baseHour = r.SurfaceWaterOut[from - 1] - r.SurfaceWaterOut[from - 61];
            for (int t = from + 60; t <= Math.Min(from + within, r.LastTick); t++)
                if ((r.SurfaceWaterOut[t] - r.SurfaceWaterOut[t - 60]) * 10 <= baseHour * 11) return t;
            return -1;
        }

        static void Bleeding(List<LineResult> L, Recorder r, Simulation sim)
        {
            var inj = First(sim.Scenario, EvKind.Injury);
            if (inj == null) { L.Add(new LineResult("C5", "S05 lines", "no injury event", "n/a")); return; }
            int ts = BleedStops(r, inj.Start + 1, Day);
            L.Add(new LineResult("C5a", "BodySurface outflow stops within 1 day", ts < 0 ? "hourly outflow still above 110 % of pre-injury after 1 day" : $"back to pre-injury rate at tick {ts} ({(ts - inj.Start) / 60.0:F1} h)", inj.Start + Day > r.LastTick && ts < 0 ? "n/a (run too short)" : LineResult.Met(ts >= 0)));
            int c0 = r.Count0(Budget.TRedCell);
            if (c0 == 0) { L.Add(new LineResult("C5b", "Red cell count back within 10 % of day 0 inside 10 days", "no red cells in fixture", "n/a")); return; }
            int tb = FirstTick(r, inj.Start + 1, inj.Start + 10 * Day, t => r.Count(t, Budget.TRedCell) * 10 >= c0 * 9);
            int min = int.MaxValue; for (int t = inj.Start + 1; t <= r.LastTick; t++) min = Math.Min(min, r.Count(t, Budget.TRedCell));
            L.Add(new LineResult("C5b", "Red cell count back within 10 % of day 0 inside 10 days", $"day 0 {c0}, minimum {min}, back at tick {(tb < 0 ? "never" : tb.ToString())}", tb < 0 && inj.Start + 10 * Day > r.LastTick ? "n/a (run too short)" : LineResult.Met(tb >= 0)));
        }

        static void Infection(List<LineResult> L, Recorder r, Simulation sim)
        {
            var ev = First(sim.Scenario, EvKind.Pathogen);
            if (ev == null) { L.Add(new LineResult("C6", "S06 lines", "no pathogen event", "n/a")); return; }
            int tc = FirstTick(r, ev.Start + 1, r.LastTick, t => r.Pathogen[t] == 0);
            long peak = Max(r.Pathogen, ev.Start, r.LastTick, r);
            L.Add(new LineResult("C6", "Pathogen load cleared (0) and the organism survives", $"peak load {peak}; cleared at tick {(tc < 0 ? "never" : tc.ToString())}; organism {(sim.W.OrganismDead ? "dead (" + sim.W.DeathCause + ")" : "alive")}", LineResult.Met(tc >= 0 && !sim.W.OrganismDead)));
        }

        static void Exertion(List<LineResult> L, Recorder r, Simulation sim)
        {
            var ev = First(sim.Scenario, EvKind.Exertion);
            if (ev == null) { L.Add(new LineResult("C7", "S07 lines", "no exertion event", "n/a")); return; }
            int s = ev.Start, e = ev.Start + Math.Max(1, ev.Duration);
            if (e + 120 > r.LastTick) { L.Add(new LineResult("C7", "S07 lines", "run ends before exertion end + 2 hours", "n/a")); return; }
            bool noNeurons = false;
            foreach (var x in sim.Scenario.Events) if (x.Kind == EvKind.Removal && x.Type == Budget.TNeuron && x.Start <= s) noNeurons = true;
            double br = Rise(r.Breath, s, e), hr = Rise(r.Pump, s, e);
            string rates = $"breathing {Mean(r.Breath, s - 60, s):F1} -> {Mean(r.Breath, s, e):F1} ({P(br)}), heart {Mean(r.Pump, s - 60, s):F1} -> {Mean(r.Pump, s, e):F1} ({P(hr)})";
            int mdPeak = 0, mdMax = 0, mdT = -1;
            for (int t = s; t <= e + 120; t++) { if (r.MuscleDmgSum[t] > mdPeak) { mdPeak = r.MuscleDmgSum[t]; mdT = t; } mdMax = Math.Max(mdMax, r.MuscleDmgMax[t]); }
            int m0 = r.Count(s, Budget.TSkeletalMuscle), m1 = r.Count(e + 120, Budget.TSkeletalMuscle);
            string dmg = $"Muscle-compartment muscle damage before {r.MuscleDmgSum[Math.Max(0, s - 1)]}, peak sum {mdPeak} (largest one cell {mdMax}) at tick {mdT}, " +
                         $"muscle tissue O2 conc. {r.MuscleO2[s - 1]} -> min {MinL(r.MuscleO2, s, e + 120)}; skeletal muscle count {m0} -> {m1} at exertion end + 2 h";
            if (noNeurons)
            {
                L.Add(new LineResult("C7a", "Breathing and heart rates rise (no-neuron control: shown for comparison, not a line)", rates, "n/a (control)"));
                L.Add(new LineResult("C7c", "Without neurons muscle cells take damage", dmg + (sim.W.OrganismDead ? $"; organism death recorded at tick {sim.W.DeathTick} ({sim.W.DeathCause}), cells kept running" : ""), LineResult.Met(mdPeak > r.MuscleDmgSum[Math.Max(0, s - 1)] || m1 < m0)));
                return;
            }
            L.Add(new LineResult("C7a", "Breathing and heart rates rise", rates, double.IsNaN(br) || double.IsNaN(hr) ? "n/a" : LineResult.Met(br > 0 && hr > 0)));
            // the venous lactate series is noisy tick to tick (about +-5 %), so as for the rates: window mean against the mean of the 60 ticks before
            double pre = MeanL(r.VenLactate, s - 60, s), win = MeanL(r.VenLactate, s, e); long peak = Max(r.VenLactate, s, e, r);
            int back = FirstTick(r, e, e + 120, t => r.VenLactate[t] <= pre * 1.1);
            L.Add(new LineResult("C7b", "Lactate rises and returns within 2 hours", $"venous lactate conc. mean {pre:F0} in the 60 ticks before, {win:F0} during ({P(win / pre * 100 - 100)} change), peak {peak}; at or below 110 % of before at tick {(back < 0 ? "never" : back + $" ({back - e} ticks after the exertion ends)")}; Muscle tissue lactate {r.MuscleLactate[s - 1]} -> peak {Max(r.MuscleLactate, s, e, r)}", LineResult.Met(win > pre && back >= 0)));
            L.Add(new LineResult("C7c-ref", "With neurons (reference for the no-neuron control): muscle damage", dmg, "n/a (reference)"));
        }

        static double MeanL(long[] a, int from, int to) { from = Math.Max(0, from); if (to <= from) return double.NaN; double x = 0; for (int t = from; t < to; t++) x += a[t]; return x / (to - from); }
        static long MinL(long[] a, int from, int to) { long m = long.MaxValue; for (int t = from; t <= to; t++) m = Math.Min(m, a[t]); return m; }
    }
}
