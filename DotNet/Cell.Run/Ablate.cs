using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>cell-run ablate: the ACCEPTANCE removal table. For each row whose type exists in the chosen fixture: a removal run
    /// (every cell of the type removed at tick 60 by the scenario Removal event) and the unmodified control with the same seed and
    /// scenario. The failure signature is measured in both; a row is met when the removal run shows it and the control does not.
    /// Nothing is hard-coded: rows whose type is absent, or whose scenario is not registered, are "n/a" with the reason.
    /// Runs execute in parallel (independent bodies). Output: out/cell/ablate/ablate.md and ablate.csv.</summary>
    public static class Ablate
    {
        public const int At = 60;
        const int Day = Budget.TicksPerDay;

        sealed class Row
        {
            public string Name, Expected; public int Type, Comp = -1, Scenario = 1, Days; public bool InjuryIfNoS05;
            /// <summary>R29: the body regrows this type from another type, so the verdict uses sustained removal.</summary>
            public bool Regrown;
            public Func<RecordedRun, RecordedRun, (bool rem, bool ctl, string measured)> Check;
        }

        sealed class Outcome { public string Name, Expected, Scenario, Status1, Measured1, StatusS, MeasuredS, Verdict, Basis; public int Days; }

        /// <summary>The five types regrown from other types (R29): Progenitor from BloodStem; RedCell, Platelet, Phagocyte, Lymphocyte from Progenitor.</summary>
        static bool IsRegrown(int t) => t == Budget.TProgenitor || t == Budget.TRedCell || t == Budget.TPlatelet || t == Budget.TPhagocyte || t == Budget.TLymphocyte;

        static (bool, bool, string) Pair(Func<RecordedRun, (bool, string)> f, RecordedRun r, RecordedRun c)
        { var a = f(r); var b = f(c); return (a.Item1, b.Item1, $"removal: {a.Item2} | control: {b.Item2}"); }

        static int FirstTick(Recorder r, int from, int to, Func<int, bool> f) { for (int t = Math.Max(0, from); t <= Math.Min(to, r.LastTick); t++) if (f(t)) return t; return -1; }
        static string Tk(int t) => t < 0 ? "never" : "tick " + t;
        static bool BelowPct(long[] a, int t, int pct) => a[0] > 0 && a[t] * 100 < a[0] * (long)pct;
        static bool AbovePct(long[] a, int t, int pct) => a[0] > 0 && a[t] * 100 > a[0] * (long)pct;
        static int Deaths(World w, int type, Cause c) => type < w.Ledger.Count0.Length ? w.Ledger.Deaths[type * CauseInfo.Count + (int)c] : 0;
        static int CompDeaths(Recorder r, int compId, params Cause[] causes)
        {
            int local = r.W.LocalOfCompSafe(compId); if (local < 0) return 0;
            int n = 0; foreach (var c in causes) n += r.CompDeaths[local * CauseInfo.Count + (int)c]; return n;
        }
        static string Org(World w) => w.OrganismDead ? $"organism dead at tick {w.DeathTick} ({w.DeathCause})" : "organism alive";

        static List<Row> Rows()
        {
            var L = new List<Row>();
            L.Add(new Row { Name = "Red cell", Type = Budget.TRedCell, Expected = "arterial oxygen below 50 % of day 0 within 60 ticks; deaths by Oxygen follow",
                Check = (r, c) => Pair(x => { int t = FirstTick(x.Rec, At + 1, At + 60, k => BelowPct(x.Rec.ArtO2, k, 50)); int od = x.Sim.W.Ledger.DeathsBy(Cause.Oxygen); return (t >= 0 && od > 0, $"O2 < 50 % at {Tk(t)}, Oxygen deaths {od}"); }, r, c) });
            L.Add(new Row { Name = "Platelet", Type = Budget.TPlatelet, Scenario = 5, Expected = "in S05, blood loss (BodySurface water outflow) does not stop within 1 day",
                Check = (r, c) => Pair(x => { ScenarioEvent inj = FirstEv(x, EvKind.Injury); if (inj == null) return (false, "no injury event"); int t = Lines.BleedStops(x.Rec, inj.Start + 1, Day); return (t < 0, $"outflow back to pre-injury rate at {Tk(t)}"); }, r, c) });
            L.Add(new Row { Name = "Phagocyte", Type = Budget.TPhagocyte, Scenario = 6, Expected = "in S06, pathogen load not cleared; organism dies or load still rising at day 3",
                Check = (r, c) => Pair(x => { var q = x.Rec; int t3 = Math.Min(3 * Day, q.LastTick), t2 = Math.Min(2 * Day, q.LastTick); bool s = q.Pathogen[t3] > 0 && (x.Sim.W.OrganismDead || q.Pathogen[t3] > q.Pathogen[t2]); return (s, $"load day 2 {q.Pathogen[t2]}, day 3 {q.Pathogen[t3]}, {Org(x.Sim.W)}"); }, r, c) });
            L.Add(new Row { Name = "Lymphocyte", Type = Budget.TLymphocyte, Scenario = 6, Expected = "in S06, clearance takes longer than in the control",
                Check = (r, c) => { int a = Clear(r), b = Clear(c); return (b >= 0 && (a < 0 || a > b), false, $"removal: cleared at {Tk(a)} | control: cleared at {Tk(b)}"); } });
            L.Add(new Row { Name = "Neuron", Type = Budget.TNeuron, Scenario = 4, Expected = "in S04 at 60 %, breathing and heart rates do not rise by 20 %; organism death (all neurons dead) is recorded",
                Check = (r, c) => Pair(x => { var e = FirstEv(x, EvKind.AirO2); if (e == null) return (false, "no AirO2 event"); int end = Math.Min(e.Start + Budget.S04Duration, x.Rec.LastTick + 1); double br = Lines.Rise(x.Rec.Breath, e.Start, end), hr = Lines.Rise(x.Rec.Pump, e.Start, end); bool noRise = !(br >= 20) && !(hr >= 20); bool died = x.Sim.W.DeathCause == "all neurons dead"; return (noRise && died, $"breathing {F(br)} %, heart {F(hr)} %, {Org(x.Sim.W)}"); }, r, c) });
            L.Add(new Row { Name = "Glia", Type = Budget.TGlia, Expected = "neurons die (Energy) within 3 days",
                Check = (r, c) => Pair(x => { int n = Deaths(x.Sim.W, Budget.TNeuron, Cause.Energy); return (n > 0, $"neuron Energy deaths {n}"); }, r, c) });
            L.Add(new Row { Name = "Vessel lining (Muscle)", Type = Budget.TVesselLining, Comp = Budget.CMuscle, Expected = "that organ's cells die (Energy or Oxygen) within 3 days",
                Check = (r, c) => Pair(x => { int n = CompDeaths(x.Rec, Budget.CMuscle, Cause.Energy, Cause.Oxygen); return (n > 0, $"Muscle compartment Energy/Oxygen deaths {n}"); }, r, c) });
            L.Add(new Row { Name = "Skin", Type = Budget.TSkin, Expected = "BodySurface water loss rises at least 50 %; pathogen entry rises",
                Check = (r, c) =>
                {
                    long lr = Loss(r), lc = Loss(c); long pr = MaxP(r), pc = MaxP(c);
                    bool water = lc > 0 && lr * 2 >= lc * 3; string path = pr == 0 && pc == 0 ? "pathogen entry not measurable (no pathogen in this scenario)" : $"pathogen max {pr} vs {pc}";
                    return (water && (pr == 0 && pc == 0 || pr > pc), false, $"surface water loss after removal {lr} vs control {lc} ({(lc > 0 ? (lr * 100.0 / lc - 100).ToString("F0", CultureInfo.InvariantCulture) : "n/a")} %); {path}");
                } });
            L.Add(new Row { Name = "Fibroblast", Type = Budget.TFibroblast, Scenario = 5, InjuryIfNoS05 = true, Expected = "after an injury, the Damage signal in the wound pool does not fall below 10 % of its peak within 2 days",
                Check = (r, c) => Pair(x => Wound(x), r, c) });
            L.Add(new Row { Name = "Fat cell", Type = Budget.TFatCell, Scenario = 2, Days = 7, Expected = "in S02, glucose falls below its critical band earlier than in the control",
                Check = (r, c) => { int a = Crit(r), b = Crit(c); return (a >= 0 && (b < 0 || a < b), false, $"removal: glucose < 25 % at {Tk(a)}; actual failure: {DeathAt(r)} | control: glucose < 25 % at {Tk(b)}; {DeathAt(c)} (verdict per the stated signature)"); } });
            L.Add(new Row { Name = "Gut lining", Type = Budget.TGutLining, Expected = "glucose falls below its critical band within 2 days; body water below band within 3 days",
                Check = (r, c) => { var (a, sa) = Gut(r); var (b, sb) = Gut(c); return (a, b, $"removal: {sa} | control: {sb} (verdict per the stated signature; its glucose part contradicts C2, where a 3-day fast never makes glucose critical)"); } });
            L.Add(new Row { Name = "Alveolar", Type = Budget.TAlveolar, Expected = "arterial oxygen below 50 % within 60 ticks",
                Check = (r, c) => Pair(x => { int t = FirstTick(x.Rec, At + 1, At + 60, k => BelowPct(x.Rec.ArtO2, k, 50)); return (t >= 0, $"O2 < 50 % at {Tk(t)}"); }, r, c) });
            L.Add(new Row { Name = "Skeletal muscle (Lung)", Type = Budget.TSkeletalMuscle, Comp = Budget.CLung, Expected = "Air O2 inflow stops; arterial oxygen below 50 % within 60 ticks",
                Check = (r, c) => Pair(x => { var q = x.Rec; int a = Math.Min(At + Budget.WorkWindow + 1, q.LastTick), b = Math.Min(At + 60, q.LastTick); long inflow = q.AirO2In[b] - q.AirO2In[a]; int t = FirstTick(q, At + 1, At + 60, k => BelowPct(q.ArtO2, k, 50)); return (inflow == 0 && t >= 0, $"Air O2 in over ticks {a}-{b}: {inflow}; O2 < 50 % at {Tk(t)}"); }, r, c) });
            L.Add(new Row { Name = "Heart muscle", Type = Budget.THeartMuscle, Expected = "organism death (all heart muscle dead) at the removal tick; cardiac output 0",
                Check = (r, c) => Pair(x => { var w = x.Sim.W; long q = x.Rec.Cardiac[Math.Min(At + Budget.WorkWindow + 1, x.Rec.LastTick)]; bool s = w.DeathCause == "all heart muscle dead" && w.DeathTick == At + 1 && q == 0; return (s, $"{Org(w)}; cardiac output at tick {At + Budget.WorkWindow + 1}: {q}"); }, r, c) });
            L.Add(new Row { Name = "Liver cell", Type = Budget.TLiverCell, Scenario = 2, Days = 8, Expected = "in S02, glucose below critical band within 1 day of fasting; blood urea above band within 3 days of feeding",
                Check = (r, c) => Pair(x => { int fs = FastStart(x), rf = Refeed(x, fs);
                    // R30: glucose from the removal tick or from the fast, whichever comes first (within 1 day of either)
                    int g1 = FirstTick(x.Rec, At, At + Day, k => BelowPct(x.Rec.ArtGlu, k, 25)), g2 = fs < 0 ? -1 : FirstTick(x.Rec, fs, fs + Day, k => BelowPct(x.Rec.ArtGlu, k, 25));
                    int g = g1 >= 0 && (g2 < 0 || g1 <= g2) ? g1 : g2;
                    long uMin = long.MaxValue, uMax = 0; int ue = rf < 0 ? -1 : Math.Min(rf + 3 * Day, x.Rec.LastTick); for (int t = rf; rf >= 0 && t <= ue; t++) { uMin = Math.Min(uMin, x.Rec.VenUrea[t]); uMax = Math.Max(uMax, x.Rec.VenUrea[t]); }
                    string urea = rf < 0 || rf > x.Rec.LastTick ? "run ends before refeeding" : $"{Pc(uMin, x.Rec.VenUrea[0])}-{Pc(uMax, x.Rec.VenUrea[0])} % of day 0 from refeeding to +3 days";
                    return (g >= 0, $"glucose < 25 % at {Tk(g)} (within 1 day of removal at {At}: {Tk(g1)}; of the fast from {Tk(fs)}: {Tk(g2)}); {DeathAt(x)}; urea line not modelled (urea falls; ammonia absent), excluded from the verdict: urea {urea}, minimum after removal {MinP(x.Rec.VenUrea, x.Rec)} %"); }, r, c) });
            L.Add(new Row { Name = "Kidney tubule", Type = Budget.TKidneyTubule, Expected = "blood urea above band within 3 days",
                Check = (r, c) => Pair(x => { int u = FirstTick(x.Rec, At, At + 3 * Day, k => AbovePct(x.Rec.VenUrea, k, 500)); return (u >= 0, $"urea > 500 % at {Tk(u)}"); }, r, c) });
            L.Add(new Row { Name = "Beta cell", Type = Budget.TBetaCell, Expected = "after meals, Insulin stays 0 and glycogen stores do not rise",
                Check = (r, c) => Pair(x => { var q = x.Rec; int t0 = Math.Min(At + 240, q.LastTick); long ins = 0, g0 = q.Glycogen[t0], gmax = 0; for (int t = t0; t <= q.LastTick; t++) { ins = Math.Max(ins, q.Insulin[t]); gmax = Math.Max(gmax, q.Glycogen[t]); } return (ins == 0 && gmax <= g0, $"from tick {t0} (residual Insulin decayed; R30): max Insulin (all pools) {ins}; glycogen at tick {t0} {g0}, max after {gmax}"); }, r, c) });
            L.Add(new Row { Name = "Blood stem cell", Type = Budget.TBloodStem, Expected = "progenitors run out within 3 days; red cells then fall without replacement",
                Check = (r, c) => Pair(x => { var q = x.Rec; int t = FirstTick(q, At, At + 3 * Day, k => q.Count(k, Budget.TProgenitor) == 0); int rc0 = q.Count(At, Budget.TRedCell), rc1 = q.Count(q.LastTick, Budget.TRedCell); return (t >= 0 && rc1 < rc0, $"progenitors 0 at {Tk(t)}; red cells {rc0} -> {rc1}"); }, r, c) });
            L.Add(new Row { Name = "Progenitor", Type = Budget.TProgenitor, Expected = "red cell, platelet and phagocyte counts fall at their death rates with no births",
                Check = (r, c) => Pair(x => { var q = x.Rec; int d = q.DaysRecorded; var sb = new StringBuilder(); bool all = true; bool any = false;
                    foreach (int t in new[] { Budget.TRedCell, Budget.TPlatelet, Budget.TPhagocyte })
                    {
                        if (q.Count0(t) == 0) continue; any = true;
                        int births = x.Sim.W.Ledger.Births[t] + x.Sim.W.Ledger.BurstBirths[t] - q.BirthsAtSnap[t]; int a = q.Count(At, t), b = q.Count(q.LastTick, t);
                        all &= births == 0 && b < a; sb.Append($"{x.Sim.W.Reg.TypeById[t].Name} {a} -> {b} (tick {q.LastTick}), births after removal {births}; ");
                    }
                    return (any && all, sb.ToString()); }, r, c) });
            return L;
        }

        static string F(double v) => double.IsNaN(v) ? "n/a" : v.ToString("F1", CultureInfo.InvariantCulture);
        static ScenarioEvent FirstEv(RecordedRun x, EvKind k) { foreach (var e in x.Sim.Scenario.Events) if (e.Kind == k) return e; return null; }
        static int Clear(RecordedRun x) { var e = FirstEv(x, EvKind.Pathogen); if (e == null) return -1; return FirstTick(x.Rec, e.Start + 1, x.Rec.LastTick, t => x.Rec.Pathogen[t] == 0); }
        static int Crit(RecordedRun x) => FirstTick(x.Rec, 1, x.Rec.LastTick, t => BelowPct(x.Rec.ArtGlu, t, 25));
        static long Loss(RecordedRun x) { int b = Math.Min(At + Day, x.Rec.LastTick); return x.Rec.SurfaceWaterOut[b] - x.Rec.SurfaceWaterOut[At]; }
        static long MaxP(RecordedRun x) { long m = 0; for (int t = At; t <= x.Rec.LastTick; t++) m = Math.Max(m, x.Rec.Pathogen[t]); return m; }
        static int FastStart(RecordedRun x)
        {
            int fs = -1;
            foreach (var e in x.Sim.Scenario.Events) if (e.Kind == EvKind.Meal && e.End > 0 && e.Period > 0) { int last = e.Start + (e.End - 1 - e.Start) / e.Period * e.Period + 1; if (last > fs) fs = last; }
            return fs;
        }
        static string Pc(long v, long v0) => v0 == 0 ? "n/a" : (v * 100.0 / v0).ToString("F0", CultureInfo.InvariantCulture);
        static string DeathAt(RecordedRun x)
        {
            var w = x.Sim.W; if (!w.OrganismDead) return "organism alive";
            int t = Math.Min(w.DeathTick, x.Rec.LastTick);
            return $"organism dead at tick {w.DeathTick} ({w.DeathCause}), arterial glucose then {Pc(x.Rec.ArtGlu[t], x.Rec.ArtGlu[0])} % of day 0";
        }
        static (bool, string) Gut(RecordedRun x)
        {
            var q = x.Rec; int g = FirstTick(q, At, At + 2 * Day, k => BelowPct(q.ArtGlu, k, 25)); int wt = FirstTick(q, At, At + 3 * Day, k => BelowPct(q.BodyWater, k, 90));
            return (g >= 0 && wt >= 0, $"glucose < 25 % at {Tk(g)}, water < 90 % at {Tk(wt)}; over the run glucose min {MinP(q.ArtGlu, q)} %, body water min {MinP(q.BodyWater, q)} %; {DeathAt(x)}");
        }
        static int Refeed(RecordedRun x, int fs)
        {
            if (fs < 0) return -1; int rf = -1;
            foreach (var e in x.Sim.Scenario.Events) if (e.Kind == EvKind.Meal && e.Start >= fs && (rf < 0 || e.Start < rf)) rf = e.Start;
            return rf;
        }
        static (bool, string) Wound(RecordedRun x)
        {
            var inj = FirstEv(x, EvKind.Injury); if (inj == null) return (false, "no injury event");
            int local = x.Sim.W.LocalOfCompSafe(inj.Comp); if (local < 0) return (false, "wound compartment absent");
            var q = x.Rec; int peak = 0, pt = inj.Start;
            for (int t = inj.Start; t <= q.LastTick; t++) { int v = q.Damage[t * q.NC + local]; if (v > peak) { peak = v; pt = t; } }
            int fall = FirstTick(q, pt, pt + 2 * Day, t => q.Damage[t * q.NC + local] * 10 < peak);
            return (peak > 0 && fall < 0 && pt + 2 * Day <= q.LastTick, $"Damage peak {peak} at tick {pt}; below 10 % at {Tk(fall)}");
        }

        public static int Cmd(Dictionary<string, string> o)
        {
            var reg = Registry.Default;
            string fixture = Program.Opt(o, "fixture", Setup.DefaultFixture(reg));
            ulong seed = (ulong)Program.OptI(o, "seed", 1);
            int minDays = Program.OptI(o, "days", 3);
            string dir = Program.Opt(o, "out", Path.Combine("out", "cell", "ablate"));
            var sw = System.Diagnostics.Stopwatch.StartNew();

            // which types the fixture has at tick 0
            var probe = Setup.BuildWorld(reg, fixture, seed);
            var count0 = (int[])probe.Ledger.Count0.Clone();
            bool Has(int t) => t < count0.Length && count0[t] > 0;
            bool HasScenario(int id) => reg.Scenarios.ContainsKey(id);

            var rows = Rows();
            // every applicable row runs twice: one-time removal at tick At, and sustained removal (every cell of the type removed at
            // tick At and on every tick after: the same Removal event with period 1). Verdict: sustained for the regrown types (R29).
            var jobs = new List<(string key, int scenario, bool injury, int type, int comp, bool sustained, int days)>();
            var keyOf = new Dictionary<Row, (string one, string sus, string ctl)>();
            var outcomes = new Outcome[rows.Count];
            for (int k = 0; k < rows.Count; k++)
            {
                var row = rows[k]; row.Regrown = IsRegrown(row.Type);
                int scen = row.Scenario; bool injury = false;
                if (!HasScenario(scen) && row.InjuryIfNoS05) { scen = 1; injury = true; }
                string sname = injury ? "S01 + injury in Skin at tick 120 (S05 not registered)" : "S0" + scen;
                outcomes[k] = new Outcome { Name = row.Name, Expected = row.Expected, Scenario = sname, Basis = row.Regrown ? "sustained" : "one-time" };
                if (!Has(row.Type)) { outcomes[k].Status1 = outcomes[k].StatusS = outcomes[k].Verdict = "n/a"; outcomes[k].Measured1 = outcomes[k].MeasuredS = $"type {row.Type} not in fixture '{fixture}'"; continue; }
                if (!HasScenario(scen)) { outcomes[k].Status1 = outcomes[k].StatusS = outcomes[k].Verdict = "n/a"; outcomes[k].Measured1 = outcomes[k].MeasuredS = $"scenario S0{scen} not registered yet"; continue; }
                var sc0 = Setup.Scenario(reg, scen.ToString(CultureInfo.InvariantCulture), out _);
                int days = Math.Min(10, Math.Max(Math.Max(minDays, row.Days), sc0.Days));
                outcomes[k].Days = days;
                string ctl = $"ctl-{scen}-{injury}-{days}", one = $"one-{scen}-{injury}-{row.Type}-{row.Comp}-{days}", sus = $"sus-{scen}-{injury}-{row.Type}-{row.Comp}-{days}";
                keyOf[row] = (one, sus, ctl);
                if (!jobs.Exists(j => j.key == ctl)) jobs.Add((ctl, scen, injury, -1, -1, false, days));
                jobs.Add((one, scen, injury, row.Type, row.Comp, false, days));
                jobs.Add((sus, scen, injury, row.Type, row.Comp, true, days));
            }
            // generic section: every type present at tick 0 that no table row covers, S01, one-time removal vs control
            var covered = new HashSet<int>(); foreach (var r in rows) covered.Add(r.Type);
            var generic = new List<int>();
            for (int t = 0; t < count0.Length; t++) if (count0[t] > 0 && !covered.Contains(t)) generic.Add(t);
            int gDays = Math.Min(10, Math.Max(minDays, Setup.Scenario(reg, "1", out _).Days));
            string gCtl = $"ctl-1-False-{gDays}";
            if (generic.Count > 0 && !jobs.Exists(j => j.key == gCtl)) jobs.Add((gCtl, 1, false, -1, -1, false, gDays));
            foreach (int t in generic) jobs.Add(($"gen-{t}", 1, false, t, -1, false, gDays));

            var results = new Dictionary<string, RecordedRun>();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount }, j =>
            {
                var rr = RecordedRun.Execute(reg, fixture, j.scenario.ToString(CultureInfo.InvariantCulture), seed, j.days, sim =>
                {
                    if (j.injury) sim.Scenario.Injury(120, Budget.CSkin, 0, 0, 1000);
                    if (j.type >= 0) { var e = sim.Scenario.Removal(At, j.type, j.comp); if (j.sustained) e.Period = 1; }
                }, At);
                lock (results) results[j.key] = rr;
            });

            bool Bal(RecordedRun x) => x.Sim.Days.TrueForAll(d => d.Check.Balanced);
            for (int k = 0; k < rows.Count; k++)
            {
                if (!keyOf.TryGetValue(rows[k], out var key)) continue;
                var c = results[key.ctl];
                foreach (bool sus in new[] { false, true })
                {
                    var r = results[sus ? key.sus : key.one];
                    var (rem, ctl, meas) = rows[k].Check(r, c);
                    string st = rem && !ctl ? "met" : "NOT met";
                    meas += (rem && ctl ? " [control also shows the signature]" : "") + (Bal(r) && Bal(c) ? "" : " [LEDGER RESIDUAL]");
                    if (sus) { outcomes[k].StatusS = st; outcomes[k].MeasuredS = meas; } else { outcomes[k].Status1 = st; outcomes[k].Measured1 = meas; }
                }
                outcomes[k].Verdict = rows[k].Regrown ? outcomes[k].StatusS : outcomes[k].Status1;
            }

            var md = new StringBuilder();
            md.Append($"# Removal table (cell-run ablate)\n\nFixture '{fixture}', seed {seed}. Signatures as in ACCEPTANCE.md \"Removal tests\"; measured, not inferred. Met = the removal run shows the measured signature and the unmodified control (same seed, scenario and length) does not.\n\n");
            md.Append($"Methods. Every applicable row is run two ways against the same control:\n\n");
            md.Append($"- **One-time removal:** every cell of the type is removed at tick {At} (ScenarioBuilder.Removal, one event). Cells the body makes later are kept.\n");
            md.Append($"- **Sustained removal (R29):** every cell of the type is removed at tick {At} and on every tick after it (the same Removal event with period 1), so the type stays absent although the body regrows it.\n");
            md.Append("- **Verdict:** sustained removal for the five types the body regrows from other types (Progenitor from BloodStem; RedCell, Platelet, Phagocyte, Lymphocyte from Progenitor); one-time removal for every other type.\n");
            md.Append($"- **Length:** at least {minDays} days, the scenario's own length if longer, a row's own minimum if set, at most 10. S02 rows: Fat cell 7 days (the whole fast, ticks 1141-6179, and 2 days of refeeding); Liver cell 8 days (refeeding at tick 6180 plus the 3 days of feeding its urea signature needs, to tick 10500).\n");
            md.Append("- **Row measures (R30):** Liver: glucose critical within 1 day of the removal or of the fast, whichever comes first; its urea part is not modelled (no ammonia: without a liver urea falls), reported but excluded from the verdict. Beta: Insulin and glycogen from tick 300 (residual Insulin decayed), not from the removal tick. Fat and Gut: the actual failure (organism death, cause, tick and glucose then; glucose and water minima) is reported beside the stated signature; the verdict stays per the stated signature.\n");
            if (fixture != "adult") md.Append($"\nFixture '{fixture}' is not the adult body: rows for adult types it lacks are n/a, and any result here is not acceptance evidence.\n");
            md.Append("\n| Removed | Scenario, days | Expected failure (signature) | Verdict | Verdict uses | One-time | Sustained | Measured, one-time | Measured, sustained |\n|---|---|---|---|---|---|---|---|---|\n");
            var csv = new StringBuilder("removed,scenario,days,expected,verdict,verdict_basis,status_one_time,status_sustained,measured_one_time,measured_sustained\n");
            int met = 0, notMet = 0, na = 0;
            foreach (var oc in outcomes)
            {
                md.Append($"| {oc.Name} | {oc.Scenario}{(oc.Days > 0 ? ", " + oc.Days + " d" : "")} | {oc.Expected} | **{oc.Verdict}** | {oc.Basis} | {oc.Status1} | {oc.StatusS} | {oc.Measured1.Replace("|", "/")} | {oc.MeasuredS.Replace("|", "/")} |\n");
                csv.Append(string.Join(",", Q(oc.Name), Q(oc.Scenario), oc.Days, Q(oc.Expected), Q(oc.Verdict), Q(oc.Basis), Q(oc.Status1), Q(oc.StatusS), Q(oc.Measured1), Q(oc.MeasuredS))).Append('\n');
                if (oc.Verdict == "met") met++; else if (oc.Verdict == "n/a") na++; else notMet++;
            }
            md.Append($"\nVerdicts: {met} met, {notMet} not met, {na} not applicable in this fixture or not yet runnable.\n");
            if (generic.Count > 0)
            {
                var c = results[gCtl];
                md.Append($"\n## Other types in this fixture (no row in the ACCEPTANCE table): one-time removal at tick {At} in S01, {gDays} days, measured against the control\n\n");
                md.Append("| Removed | Count at day 0 | Organism | Unmet-need deaths | Min arterial O2 % | Min glucose % | Max urea % | Min body water % |\n|---|---:|---|---:|---:|---:|---:|---:|\n");
                md.Append($"| (control) | - | {Org(c.Sim.W)} | {NeedDeaths(c)} | {MinP(c.Rec.ArtO2, c.Rec)} | {MinP(c.Rec.ArtGlu, c.Rec)} | {MaxPc(c.Rec.VenUrea, c.Rec)} | {MinP(c.Rec.BodyWater, c.Rec)} |\n");
                foreach (int t in generic)
                {
                    var r = results[$"gen-{t}"];
                    md.Append($"| {reg.TypeById[t].Name} | {count0[t]} | {Org(r.Sim.W)} | {NeedDeaths(r)} | {MinP(r.Rec.ArtO2, r.Rec)} | {MinP(r.Rec.ArtGlu, r.Rec)} | {MaxPc(r.Rec.VenUrea, r.Rec)} | {MinP(r.Rec.BodyWater, r.Rec)} |\n");
                    csv.Append(Q(reg.TypeById[t].Name)).Append(",S01,(no ACCEPTANCE row),measured,").Append(Q($"{Org(r.Sim.W)}; need deaths {NeedDeaths(r)} vs control {NeedDeaths(c)}")).Append('\n');
                }
            }
            md.Append($"\n{jobs.Count} runs, {sw.Elapsed.TotalSeconds:F1} s wall ({Environment.ProcessorCount} logical processors, runs in parallel).\n");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "ablate.md"), md.ToString());
            File.WriteAllText(Path.Combine(dir, "ablate.csv"), csv.ToString());
            Console.Write(md.ToString());
            Console.WriteLine("written: " + Path.GetFullPath(Path.Combine(dir, "ablate.md")) + " and ablate.csv");
            return 0;
        }

        static string Q(string s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        static int NeedDeaths(RecordedRun x) { int n = 0; for (int c = 1; c <= 6; c++) n += x.Sim.W.Ledger.DeathsBy((Cause)c); return n; }
        static string MinP(long[] a, Recorder r) { if (a[0] == 0) return "n/a"; long m = long.MaxValue; for (int t = 1; t <= r.LastTick; t++) m = Math.Min(m, a[t]); return (m * 100.0 / a[0]).ToString("F1", CultureInfo.InvariantCulture); }
        static string MaxPc(long[] a, Recorder r) { if (a[0] == 0) return "n/a"; long m = long.MinValue; for (int t = 1; t <= r.LastTick; t++) m = Math.Max(m, a[t]); return (m * 100.0 / a[0]).ToString("F1", CultureInfo.InvariantCulture); }
    }
}
