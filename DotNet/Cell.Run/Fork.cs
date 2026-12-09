using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Cell.Sim;
using Cell.Sim.Game;

namespace Cell.Run
{
    /// <summary>K4 (GAMEPLAY.md section 6): `cell-run fork --seeds 1,3 --pinch hunger_child [--nth 1] [--options nothing,fat_big]
    /// [--days 15] [--every 60] [--follow pinch=miracle,...] [--strategy never] [--out DIR]`. Plays the campaign (with no intervention,
    /// or answered by a bot strategy) to the n-th decision of that pinch point (the session save is cached in DIR), then branches
    /// it once per option: the pending decision is answered with Do Nothing and the option's miracles are cast through the
    /// decision path (FromDecision, costed). An option is "a+b@8" (a at the decision, b 8 hours later; "b@30m": 30 minutes). The
    /// life then runs on with its live detector; later decisions are answered with Do Nothing, or with --follow's miracle for that
    /// pinch point (cast whether offered or not). Writes per branch trace-*.csv (indicators, kidney, heart and gut detail every
    /// --every ticks) and appends the deaths and follow-up decisions to summary.txt.</summary>
    public static class Fork
    {
        public static int Cmd(Dictionary<string, string> o)
        {
            var seeds = Program.Opt(o, "seeds", "1").Split(',').Select(int.Parse).ToList();
            string pinch = Program.Opt(o, "pinch", "hunger_child");
            int nth = Program.OptI(o, "nth", 1), days = Program.OptI(o, "days", 15), every = Program.OptI(o, "every", 60);
            var options = Program.Opt(o, "options", "nothing,fat_big,fat_huge").Split(',').ToList();
            string dir = Program.Opt(o, "out", Path.Combine("out", "cell", "k4", "fork"));
            var strat = (Bots.Strategy)Enum.Parse(typeof(Bots.Strategy), Program.Opt(o, "strategy", "never"), true);
            var follow = Program.Opt(o, "follow", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
            bool trace = !o.ContainsKey("no-trace");
            int threads = Program.OptI(o, "threads", Math.Max(1, Environment.ProcessorCount - 2));
            Directory.CreateDirectory(dir);
            var saves = new Dictionary<int, byte[]>();
            Parallel.ForEach(seeds, new ParallelOptions { MaxDegreeOfParallelism = threads }, seed =>
            {
                var b = Prepare(seed, pinch, nth, strat, dir);
                lock (saves) saves[seed] = b;
            });
            var jobs = new List<(int seed, string opt)>();
            foreach (var s in seeds) if (saves[s] != null) foreach (var op in options) jobs.Add((s, op));
            var res = new Dictionary<(int, string), string>();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, j =>
            {
                string tp = trace ? Path.Combine(dir, $"trace-s{j.seed}-{(strat == Bots.Strategy.Never ? "" : strat.ToString().ToLowerInvariant() + "-")}{pinch}{nth}-{j.opt.Replace("@", "_at").Replace("+", "_")}.csv") : null;
                var x = Branch(saves[j.seed], j.opt, days, every, follow, tp);
                lock (res) res[(j.seed, j.opt)] = x;
            });
            var lines = jobs.Select(j => $"seed {j.seed,2} {pinch}#{nth} {j.opt,-22} {res[(j.seed, j.opt)]}").ToList();
            File.AppendAllLines(Path.Combine(dir, "summary.txt"), new[] { "--- fork " + string.Join(" ", o.Select(kv => "--" + kv.Key + " " + kv.Value)) }.Concat(lines));
            foreach (var l in lines) Console.WriteLine(l);
            return 0;
        }

        /// <summary>The session save at the n-th decision of the pinch point (cached).</summary>
        static byte[] Prepare(int seed, string pinch, int nth, Bots.Strategy strat, string dir)
        {
            string path = Path.Combine(dir, $"s{seed}-{(strat == Bots.Strategy.Never ? "" : strat.ToString().ToLowerInvariant() + "-")}{pinch}{nth}.cgsave");
            if (File.Exists(path)) return File.ReadAllBytes(path);
            var g = GameSession.New(GameConfig.Campaign((ulong)seed));
            var rng = Rng.Create((ulong)seed * 7919 + 17);
            int seen = 0;
            while (!g.Ended && g.W.Tick < 1300 * Budget.TicksPerDay)
            {
                if (g.WaitingForDecision)
                {
                    if (g.PendingDecision.PinchId == pinch && ++seen == nth) { var b = g.Save(); File.WriteAllBytes(path, b); return b; }
                    int i = Bots.Choose(strat, g, ref rng);
                    if (!g.Decide(i)) g.Decide(g.PendingDecision.NothingIndex);
                    continue;
                }
                g.Step();
            }
            Console.WriteLine($"seed {seed}: no decision {pinch}#{nth}");
            return null;
        }

        static string Branch(byte[] save, string opt, int days, int every, Dictionary<string, string> follow, string tracePath)
        {
            var g = GameSession.Load(save);
            var d0 = g.PendingDecision; int t0 = d0.Tick;
            g.Decide(d0.NothingIndex);
            var casts = new List<(string id, int at)>();
            foreach (var part in opt.Split('+'))
            {
                if (part == "nothing") continue;
                var ia = part.Split('@');
                int dt = ia.Length > 1 ? (ia[1].EndsWith("m") ? int.Parse(ia[1].TrimEnd('m')) : int.Parse(ia[1]) * 60) : 0;
                casts.Add((ia[0], t0 + dt));
            }
            string castNote = "";
            StreamWriter tw = tracePath != null ? new StreamWriter(tracePath) : null;
            tw?.WriteLine("tick,age_days," + string.Join(",", PinchIndicators.Names) + ",kid_fa,kid_atp,kid_o2,kid_dmg,kid_wear,kid_cause,heart_fa,heart_atp,heart_o2,heart_dmg,heart_wear,heart_cause,kidpool_fa,heartpool_fa,kidtis_o2,hearttis_o2,power,lumen_glc,lumen_fa,lumen_aa,gutpool_glc,gutpool_fa,gut_cells,gut_glc,gut_fa,gut_atp,insulin_art,gut_aa");
            var followUps = new List<string>();
            int end = t0 + days * Budget.TicksPerDay;
            while (!g.Ended && g.W.Tick < end)
            {
                for (int k = 0; k < casts.Count; k++)
                    if (casts[k].at >= 0 && g.W.Tick >= casts[k].at)
                    {
                        var c = MiracleBook.Find(casts[k].id).Build(g.W); c.FromDecision = true;
                        var p = g.Submit(c); if (!p.Valid) castNote += $" ({casts[k].id} refused: {p.Reason})";
                        casts[k] = (casts[k].id, -1);
                    }
                if (g.WaitingForDecision)
                {
                    var d = g.PendingDecision;
                    string pick = follow.TryGetValue(d.PinchId, out var m) ? m : null;
                    followUps.Add($"{GameSession.TickText(d.Tick)} (+{(d.Tick - t0) / 60}h) {d.PinchId} value {d.Value} eta {(d.EtaTicks == int.MaxValue ? "-" : (d.EtaTicks / 60) + "h")} n{g.W.CountByType[Budget.TNeuron]} [{string.Join(" ", d.Options.Take(d.NothingIndex).Select(x => x.MiracleId))}]{(pick != null ? " -> " + pick : "")}");
                    g.Decide(d.NothingIndex);
                    if (pick != null) { var c = MiracleBook.Find(pick).Build(g.W); c.FromDecision = true; g.Submit(c); }
                    continue;
                }
                g.Step();
                if (tw != null && g.W.Tick % every == 0) tw.WriteLine(Row(g));
            }
            tw?.Close();
            var w = g.W;
            return (w.OrganismDead ? $"DIED {GameSession.TickText(w.DeathTick)} (+{(w.DeathTick - t0) / 60}h) {w.DeathCause}" : $"alive {GameSession.TickText(w.Tick)}")
                + $" neurons {w.CountByType[Budget.TNeuron]} kidney {w.CountByType[Budget.TKidneyTubule]} heart {w.CountByType[Budget.THeartMuscle]} gut {w.CountByType[Budget.TGutLining]} fat {PinchIndicators.FatFullPermille(w)} stress {PinchIndicators.StressDeaths(w)}{castNote}"
                + (followUps.Count > 0 ? "\n      follow-ups: " + string.Join("\n                  ", followUps) : "");
        }

        static string Row(GameSession g)
        {
            var w = g.W;
            var ind = PinchIndicators.ReadAll(w);
            List<int> Of(int type) { var c = new List<int>(); for (int i = 0; i < w.HighWater; i++) if (w.IsAlive(i) && w.TypeIdOf(i) == type) c.Add(i); return c; }
            string Cells(int type)
            {
                var c = Of(type);
                string J(Func<int, long> f) => string.Join("/", c.Select(i => f(i)));
                return string.Join(",", J(i => w.SlotOf(i, S.FattyAcid)), J(i => w.SlotOf(i, S.ATP)), J(i => w.SlotOf(i, S.O2)), J(i => w.DamageOf(i)), J(i => w.WearOf(i)), J(i => w.CLastCause[i]));
            }
            int lum = w.FindExteriorPool(Iface.GutLumen);
            long Amt(int pool, int s) => pool >= 0 ? w.PoolAmt[pool * World.PS + s] : -1;
            long Conc(int pool, int s) => w.PoolVol[pool] > 0 ? w.PoolAmt[pool * World.PS + s] * 1000 / w.PoolVol[pool] : 0;
            var gut = Of(Budget.TGutLining);
            return $"{w.Tick},{(w.Tick - GameTime.BirthTick) / (double)Budget.TicksPerDay:F2}," + string.Join(",", ind) + "," + Cells(Budget.TKidneyTubule) + "," + Cells(Budget.THeartMuscle)
                + $",{Conc(w.BloodPool(Budget.CKidney), S.FattyAcid)},{Conc(w.BloodPool(Budget.CHeart), S.FattyAcid)},{Conc(w.TissuePool(Budget.CKidney), S.O2)},{Conc(w.TissuePool(Budget.CHeart), S.O2)},{g.PowerMilli / 1000}"
                + $",{Amt(lum, S.Glucose)},{Amt(lum, S.FattyAcid)},{Amt(lum, S.AminoAcid)},{Conc(w.BloodPool(Budget.CGut), S.Glucose)},{Conc(w.BloodPool(Budget.CGut), S.FattyAcid)},{gut.Count},{gut.Sum(i => (long)w.SlotOf(i, S.Glucose))},{gut.Sum(i => (long)w.SlotOf(i, S.FattyAcid))},{(gut.Count > 0 ? gut.Sum(i => (long)w.SlotOf(i, S.ATP)) / gut.Count : 0)},{w.PoolSig[w.BloodPool(Budget.CArterial) * World.NSig + Sig.Insulin]},{gut.Sum(i => (long)w.SlotOf(i, S.AminoAcid))}";
        }
    }
}
