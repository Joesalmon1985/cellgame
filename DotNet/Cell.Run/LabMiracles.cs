using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using Cell.Sim;
using Cell.Sim.Game;

namespace Cell.Run
{
    /// <summary>`cell-run lab --miracles` (K2, GAMEPLAY.md section 3-E): matched counterfactuals on K1's endangered checkpoints
    /// (pinch_points.json per_seed.checkpoints, out/cell/lab/ckpt). Per checkpoint: no intervention, and each candidate miracle
    /// (MiracleBook) cast at the checkpoint tick, both continued over a recovery period (the pinch point's run end plus
    /// RecoveryDays). Each branch is a fresh world loaded from a copy of the checkpoint bytes; no live session is touched.
    /// Measures survival, death tick, neurons, stress deaths after the cast, the primary indicator at the end (recovered:
    /// inside the early-warning edge), recurrence (back beyond the edge after recovering) and side effects (other indicators).
    /// Classification against doing nothing; for beneficial miracles, the intervention window: the latest cast after the
    /// first-warning checkpoint that still saves the life (bisection). Writes the "miracles" section of each pinch point in
    /// the catalogue and out/cell/lab/miracles.csv.  --only ids  --threads N  --catalogue PATH  --no-window</summary>
    static class LabMiracles
    {
        const int D = Budget.TicksPerDay, H = 60;
        public const int RecoveryDays = 5;
        /// <summary>Neurons and stress deaths: differences that count as better or worse.</summary>
        public const int NeuronDiff = 1, DeathDiff = 10;

        /// <summary>Candidate miracles per pinch point: plausible answers, some of which may miss the real problem.</summary>
        public static readonly Dictionary<string, string[]> Candidates = new Dictionary<string, string[]>
        {
            ["maternal_o2"] = new[] { "blood_air", "blood_air_strong", "brain_air", "brain_air_day", "breath_long", "vigour_brain", "heal_brain", "sugar_big" },
            ["maternal_fuel"] = new[] { "sugar", "sugar_big", "amino_big", "fat_big", "vigour_heart", "insulin", "blood_air" },
            ["birth_air"] = new[] { "breath", "breath_long", "breath_day", "breath_2d", "brain_air_2d", "blood_air", "blood_air_strong", "brain_air", "drive", "vigour_brain", "epo" },
            ["hunger_child"] = new[] { "sugar", "sugar_big", "fat_big", "fat_huge", "amino_big", "insulin", "water", "vigour_brain" },
            ["malnutrition_child"] = new[] { "sugar_big", "fat_big", "fat_huge", "amino_big", "insulin", "water" },
            ["hunger_adult"] = new[] { "sugar", "sugar_big", "fat_big", "fat_huge", "amino_big", "insulin", "water", "vigour_brain" },
            ["infection_child"] = new[] { "purge", "purge_big", "heal_skin", "vigour_heart", "cleanse_kidney", "breath_long" },
            ["infection_adult"] = new[] { "purge", "purge_big", "heal_skin", "vigour_heart", "cleanse_kidney", "breath_long" },
            ["low_air_adult"] = new[] { "breath", "breath_long", "breath_day", "breath_day_strong", "blood_air", "brain_air", "brain_air_day", "drive", "epo", "vigour_brain" },
        };

        sealed class Ck { public string Pinch, File, State; public int Seed, Tick, Level; public PinchDef P; public long Warn; public long[] Healthy; public bool Falls; }

        sealed class Res
        {
            public string Miracle; public int Delay;
            public bool Died; public int DeathTick = -1; public string Cause = "";
            public int Neurons, NeuronsAtCast; public long StressDeaths, PrimaryEnd, PrimaryWorst; public bool Recovered, Recurred; public int Cost; public bool Rejected;
            public int TicksBeyondWarn; public long LiveEnd;
        }

        static GameConfig LabCfg() => new GameConfig { Challenges = false, MaxPowerMilli = 1000000000, StartPowerMilli = 1000000000, RechargeMilliPerDay = 0 };

        public static int RunEnd(PinchDef p, int level) => p.Start < Budget.LifeBirthDay * D ? Budget.LifeBirthDay * D + 6 * D : p.RunEnd(level) + RecoveryDays * D;

        static bool Beyond(Ck c, long v) => c.Falls ? v < c.Warn : v > c.Warn;

        static Res Run(Ck c, string miracle, int delay, int end = -1)
        {
            var bytes = System.IO.File.ReadAllBytes(c.File);
            var g = c.P.Branch(bytes, c.Level, -1, LabCfg());
            var r = new Res { Miracle = miracle ?? "nothing", Delay = delay };
            if (end < 0) end = RunEnd(c.P, c.Level);
            int cast = c.Tick + delay;
            long d0 = 0; bool back = false; r.PrimaryWorst = c.Falls ? long.MaxValue : long.MinValue;
            while (!g.Ended && g.W.Tick < end)
            {
                if (g.W.Tick == cast)
                {
                    d0 = PinchIndicators.StressDeaths(g.W); r.NeuronsAtCast = g.W.CountByType[Budget.TNeuron];
                    if (miracle != null)
                    {
                        var cmd = MiracleBook.Find(miracle).Build(g.W);
                        g.Submit(cmd);
                    }
                }
                g.Step();
                if (miracle != null && g.W.Tick == cast + 1) { var h = g.History.LastOrDefault(); if (h != null) { r.Cost = h.Cost; r.Rejected = h.Status == CmdStatus.Rejected; } }
                if (g.W.Tick > cast && g.W.Tick % 10 == 0)
                {
                    long v = PinchIndicators.Read(g.W, c.P.Primary);
                    bool bey = Beyond(c, v);
                    // gestation indicators are judged before birth only (the newborn's blood is another range)
                    if (c.P.Start >= Budget.LifeBirthDay * D || g.W.Tick < Budget.LifeBirthDay * D)
                    {
                        if (bey) { r.TicksBeyondWarn += 10; if (back) r.Recurred = true; } else if (r.TicksBeyondWarn > 0) back = true;
                        r.PrimaryWorst = c.Falls ? Math.Min(r.PrimaryWorst, v) : Math.Max(r.PrimaryWorst, v);
                        r.PrimaryEnd = v;
                    }
                }
            }
            if (g.W.Tick <= cast) { d0 = PinchIndicators.StressDeaths(g.W); r.NeuronsAtCast = g.W.CountByType[Budget.TNeuron]; }
            r.Died = g.W.OrganismDead; if (r.Died) { r.DeathTick = g.W.DeathTick; r.Cause = g.W.DeathCause ?? ""; }
            r.Neurons = g.W.CountByType[Budget.TNeuron]; r.LiveEnd = g.W.Live;
            r.StressDeaths = PinchIndicators.StressDeaths(g.W) - d0;
            r.Recovered = !r.Died && !Beyond(c, r.PrimaryEnd);
            return r;
        }

        /// <summary>+1 better, -1 worse, 0 no clear difference, against doing nothing on the same checkpoint.</summary>
        static int Compare(Res m, Res none)
        {
            if (m.Rejected) return 0;
            if (m.Died != none.Died) return m.Died ? -1 : 1;
            if (m.Died) return 0;   // both die: a later death is brief relief, not recovery
            int s = 0;
            if (m.Neurons - none.Neurons >= NeuronDiff) s++; else if (none.Neurons - m.Neurons >= NeuronDiff) s--;
            if (none.StressDeaths - m.StressDeaths >= DeathDiff) s++; else if (m.StressDeaths - none.StressDeaths >= DeathDiff) s--;
            return Math.Sign(s);
        }

        public static int Cmd(Dictionary<string, string> o)
        {
            string catPath = Program.Opt(o, "catalogue", Path.Combine("docs", "cellular", "pinch_points.json"));
            int threads = Program.OptI(o, "threads", Math.Max(1, Environment.ProcessorCount - 2));
            var only = Program.Opt(o, "only", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
            bool window = !o.ContainsKey("no-window");
            var root = JsonNode.Parse(File.ReadAllText(catPath));
            var cks = new List<Ck>();
            foreach (var pn in root["pinch_points"].AsArray())
            {
                string id = (string)pn["id"];
                if (!Candidates.ContainsKey(id) || (only.Count > 0 && !only.Contains(id))) continue;
                var ind = pn["indicator"];
                foreach (var ps in pn["per_seed"].AsArray())
                    foreach (var ck in ps["checkpoints"].AsArray())
                    {
                        var c = new Ck { Pinch = id, File = (string)ck["file"], Tick = (int)ck["tick"], Level = (int)ck["level"], State = (string)ck["state"], Seed = (int)ps["seed"], P = PinchPoints.Find(id) };
                        c.Warn = (long)ind["early_warning_threshold"]; c.Falls = (string)ind["direction"] == "falls";
                        if (!File.Exists(c.File)) { Console.WriteLine($"lab --miracles: missing {c.File} (run cell-run lab)"); return 1; }
                        cks.Add(c);
                    }
                // thin air at birth gives no warning (dead within half an hour): the only checkpoint is the omen a day ahead,
                // so the healthy campaign at day 39 (the omen tick) is branched with the fatal levels and the miracle cast there
                if (id == "birth_air")
                    foreach (int seed in new[] { 1, 2 })
                        foreach (int level in new[] { 40, 45 })
                        {
                            var p = PinchPoints.Find(id);
                            cks.Add(new Ck { Pinch = id, File = Lab.GrowPath(seed, p.CkptDay), Tick = p.Start - ChallengeDirector.WarnTicks, Level = level, State = "omen, a day before the stress", Seed = seed, P = p,
                                Warn = (long)ind["early_warning_threshold"], Falls = true });
                        }
            }
            var sw = Stopwatch.StartNew();
            var popt = new ParallelOptions { MaxDegreeOfParallelism = threads };
            var jobs = new List<(Ck c, string m)>();
            foreach (var c in cks) { jobs.Add((c, null)); foreach (var m in Candidates[c.Pinch]) jobs.Add((c, m)); }
            var results = new Dictionary<(Ck, string), Res>();
            object lk = new object();
            // longest (gestation) first
            Parallel.ForEach(jobs.OrderBy(j => j.c.Tick), popt, j => { var r = Run(j.c, j.m, 0); lock (lk) results[(j.c, j.m ?? "")] = r; });
            Console.WriteLine($"lab --miracles: {jobs.Count} counterfactuals on {cks.Count} checkpoints in {sw.Elapsed.TotalSeconds:F0} s");

            // classification per pinch point
            var verdicts = new Dictionary<string, Dictionary<string, string>>();
            foreach (var g in cks.GroupBy(c => c.Pinch))
            {
                var v = new Dictionary<string, string>();
                foreach (var m in Candidates[g.Key])
                {
                    var cmp = g.Select(c => Compare(results[(c, m)], results[(c, "")])).ToList();
                    int better = cmp.Count(x => x > 0), worse = cmp.Count(x => x < 0);
                    v[m] = worse > better ? "harmful" : better > 0 && better >= worse * 2 && better * 2 >= cmp.Count ? "beneficial" : better > worse && better >= 2 ? "partial" : "ineffective";
                }
                verdicts[g.Key] = v;
            }

            // intervention window: latest cast after the first-warning checkpoint that still saves, per beneficial miracle
            var windows = new Dictionary<(Ck, string), (int saved, int lost)>();
            if (window)
            {
                var wj = new List<(Ck c, string m)>();
                foreach (var c in cks.Where(c => c.State.EndsWith("first warning")))
                    foreach (var m in Candidates[c.Pinch])
                        if (verdicts[c.Pinch][m] != "harmful" && verdicts[c.Pinch][m] != "ineffective" && results[(c, "")].Died && !results[(c, m)].Died) wj.Add((c, m));
                Parallel.ForEach(wj, popt, j =>
                {
                    int lo = 0, hi = results[(j.c, "")].DeathTick - j.c.Tick;   // cast at lo saves; at hi (death) it cannot
                    int res = Math.Max(10, (hi - lo) / 64 / 10 * 10);
                    for (int it = 0; it < 7 && hi - lo > res; it++)
                    {
                        int mid = (lo + hi) / 2 / 10 * 10; if (mid <= lo || mid >= hi) break;
                        if (Run(j.c, j.m, mid).Died) hi = mid; else lo = mid;
                    }
                    lock (lk) windows[(j.c, j.m)] = (lo, hi);
                });
                Console.WriteLine($"lab --miracles: windows for {wj.Count} saves in {sw.Elapsed.TotalSeconds:F0} s");
            }

            // output: csv, summary, catalogue
            var csv = new StringBuilder("pinch,seed,ckpt_tick,state,miracle,cost,rejected,died,death_tick,cause,neurons_at_cast,neurons_end,stress_deaths,primary_worst,primary_end,ticks_beyond_warning,recovered,recurred,vs_nothing,window_saved_ticks,window_lost_ticks\n");
            foreach (var c in cks)
                foreach (var m in new string[] { "" }.Concat(Candidates[c.Pinch]))
                {
                    var r = results[(c, m)];
                    var wn = windows.TryGetValue((c, m), out var x) ? x : (-1, -1);
                    csv.Append($"{c.Pinch},{c.Seed},{c.Tick},{c.State},{r.Miracle},{r.Cost},{(r.Rejected ? 1 : 0)},{(r.Died ? 1 : 0)},{r.DeathTick},\"{r.Cause}\",{r.NeuronsAtCast},{r.Neurons},{r.StressDeaths},{r.PrimaryWorst},{r.PrimaryEnd},{r.TicksBeyondWarn},{(r.Recovered ? 1 : 0)},{(r.Recurred ? 1 : 0)},{(m == "" ? 0 : Compare(r, results[(c, "")]))},{wn.Item1},{wn.Item2}\n");
                }
            Directory.CreateDirectory(Path.Combine("out", "cell", "lab"));
            File.WriteAllText(Path.Combine("out", "cell", "lab", "miracles.csv"), csv.ToString());

            foreach (var pn in root["pinch_points"].AsArray())
            {
                string id = (string)pn["id"];
                if (!verdicts.ContainsKey(id)) continue;
                var mine = cks.Where(c => c.Pinch == id).ToList();
                var none = new JsonArray();
                foreach (var c in mine) none.Add(Row(c, results[(c, "")], null));
                var arr = new JsonArray();
                foreach (var m in Candidates[id])
                {
                    var def = MiracleBook.Find(m);
                    var rows = new JsonArray();
                    foreach (var c in mine) rows.Add(Row(c, results[(c, m)], windows.TryGetValue((c, m), out var wn) ? wn : ((int, int)?)null));
                    var saves = mine.Where(c => windows.ContainsKey((c, m))).Select(c => windows[(c, m)].saved).ToList();
                    arr.Add(new JsonObject
                    {
                        ["miracle"] = m, ["name"] = def.Name, ["power"] = def.Power.ToString(), ["magnitude"] = Math.Max(1, def.Magnitude), ["hours"] = def.Hours,
                        ["cost"] = mine.Select(c => results[(c, m)].Cost).Max(),
                        ["classification"] = verdicts[id][m],
                        ["survived"] = mine.Count(c => !results[(c, m)].Died), ["of"] = mine.Count,
                        ["latest_saving_cast_after_first_warning_ticks"] = saves.Count == 0 ? null : (JsonNode)saves.Min(),
                        ["runs"] = rows,
                    });
                }
                pn["miracles"] = new JsonObject
                {
                    ["method"] = $"K2 cell-run lab --miracles: matched branches of each endangered checkpoint, cast at the checkpoint tick, observed to the pinch point's run end plus {RecoveryDays} days (gestation: birth plus 6 days); classification against doing nothing: beneficial when it does better (survival first; when both die no difference counts; among survivors at least {NeuronDiff} neuron or {DeathDiff} fewer stress deaths) on at least half the checkpoints and worse on at most half as many; partial when better on at least two checkpoints and more often than worse, but below that (one better checkpoint alone is within the seed-to-seed noise of these marginal states); harmful when worse more often than better; else ineffective",
                    ["nothing"] = none,
                    ["candidates"] = arr,
                };
            }
            File.WriteAllText(catPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

            foreach (var g in cks.GroupBy(c => c.Pinch))
            {
                Console.WriteLine($"{g.Key}: nothing survives {g.Count(c => !results[(c, "")].Died)}/{g.Count()}  neurons {string.Join(",", g.Select(c => results[(c, "")].Neurons))}  stress deaths {string.Join(",", g.Select(c => results[(c, "")].StressDeaths))}");
                foreach (var m in Candidates[g.Key])
                {
                    var rs = g.Select(c => results[(c, m)]).ToList();
                    var wn = g.Where(c => windows.ContainsKey((c, m))).Select(c => windows[(c, m)].saved).ToList();
                    Console.WriteLine($"   {m,-17} cost {rs.Max(r => r.Cost),3} {verdicts[g.Key][m],-11} survives {rs.Count(r => !r.Died)}/{rs.Count}  neurons {string.Join(",", rs.Select(r => r.Neurons))}  stress deaths {string.Join(",", rs.Select(r => r.StressDeaths))}  recovered {rs.Count(r => r.Recovered)} recurred {rs.Count(r => r.Recurred)}{(wn.Count > 0 ? "  window " + string.Join(",", wn) : "")}");
                }
            }
            Console.WriteLine($"lab --miracles: done in {sw.Elapsed.TotalSeconds:F0} s; catalogue {Path.GetFullPath(catPath)}");
            return 0;
        }

        static JsonObject Row(Ck c, Res r, (int saved, int lost)? wn) => new JsonObject
        {
            ["seed"] = c.Seed, ["checkpoint_tick"] = c.Tick, ["state"] = c.State, ["died"] = r.Died, ["death_tick"] = r.Died ? r.DeathTick : (JsonNode)null,
            ["neurons_end"] = r.Neurons, ["stress_deaths_after_cast"] = r.StressDeaths, ["primary_worst"] = r.PrimaryWorst, ["primary_end"] = r.PrimaryEnd,
            ["recovered"] = r.Recovered, ["recurred"] = r.Recurred,
            ["window_saved_at_ticks"] = wn.HasValue ? wn.Value.saved : (JsonNode)null,
        };
    }
}
