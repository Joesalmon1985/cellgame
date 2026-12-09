using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Cell.Sim;
using Cell.Sim.Game;

namespace Cell.Run
{
    /// <summary>K2 (GAMEPLAY.md 3-I): the three decision strategies. Each answers GameSession.PendingDecision through
    /// GameSession.Decide, the same API the UI uses, and sees only the decision (organ, message, options with cost), the meter,
    /// the indicator value the detector reported and (informed only) the laboratory catalogue.</summary>
    public static class Bots
    {
        public enum Strategy { Never = 0, Informed = 1, Spendthrift = 2 }

        /// <summary>Informed play: keep this much power in reserve unless the problem is urgent.</summary>
        public static int ReserveMilli = 30000;

        public static int Choose(Strategy s, GameSession g, ref Rng rng)
        {
            var d = g.PendingDecision;
            switch (s)
            {
                case Strategy.Never: return d.NothingIndex;
                case Strategy.Spendthrift:
                {
                    // always a miracle when one is affordable: a random one (seeded, never the world's generator)
                    var ok = new List<int>();
                    for (int k = 0; k < d.NothingIndex; k++) if (g.CanAfford(k)) ok.Add(k);
                    return ok.Count == 0 ? d.NothingIndex : ok[rng.NextInt(ok.Count)];
                }
                default: return Informed(g, d);
            }
        }

        /// <summary>Uses the catalogue classification: the cheapest beneficial option (else a partly beneficial one), only when
        /// the problem is one the body does not usually ride out at this size, and keeps a reserve unless it is urgent.</summary>
        static int Informed(GameSession g, Decision d)
        {
            if (RecoversAlone(g, d)) return d.NothingIndex;
            // the option that saved the most endangered laboratory states (then the cheaper)
            int best = -1, bestRank = 0;
            var e = PinchCatalogue.Find(d.PinchId);
            for (int k = 0; k < d.NothingIndex; k++)
            {
                var m = e.Miracles.FirstOrDefault(x => x.Id == d.Options[k].MiracleId);
                if (!m.Helps || !g.CanAfford(k)) continue;
                int rank = 1 + m.Survived * 1000 / Math.Max(1, m.Of) + (m.Class == "beneficial" ? 1000 : 0);
                if (rank > bestRank || (rank == bestRank && d.Options[k].Cost < d.Options[best].Cost)) { best = k; bestRank = rank; }
            }
            if (best < 0) return d.NothingIndex;
            bool urgent = d.EtaTicks < Budget.TicksPerDay || g.W.CountByType[Budget.TNeuron] <= g.Cfg.Detect.FewNeurons + 1;
            if (!urgent && g.PowerMilli - d.Options[best].Cost * 1000 < ReserveMilli) return d.NothingIndex;
            return best;
        }

        /// <summary>The catalogue's view of whether the body rides this out alone: below the deterioration onset of the
        /// laboratory (K1) for instant insults, problems with no option that saves (womb), and the slow drains while the brain
        /// is still whole.</summary>
        static bool RecoversAlone(GameSession g, Decision d)
        {
            int neurons = g.W.CountByType[Budget.TNeuron];
            switch (d.PinchId)
            {
                // pinch_points.json: harm from 81k, death from 106k: below 95k the body fights it off (with some harm)
                case "infection_child": case "infection_adult": return d.Value < 95000 && neurons > g.Cfg.Detect.FragileNeurons;
                case "maternal_o2": case "maternal_fuel": case "dehydration_child": case "dehydration_adult": return true;
                case "hunger_child": case "hunger_adult": case "malnutrition_child": return neurons > g.Cfg.Detect.FewNeurons + 1 && d.EtaTicks > 3 * Budget.TicksPerDay;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ the run

        public sealed class Sample { public int Tick, Neurons; public long StressDeaths; }

        public sealed class Run
        {
            public int Seed; public Strategy Strat;
            public bool Died; public int DeathTick = -1; public string Cause = "", Kind = "";
            public int Decisions, Miracles, PowerSpent, PowerEnd, NeuronsEnd, EndTick; public double Wall;
            public readonly List<(Decision d, DecisionRecord r, int neurons, long stress, int power)> Log = new List<(Decision, DecisionRecord, int, long, int)>();
            public readonly List<Sample> Samples = new List<Sample>();
            public List<Challenge> Plan;
        }

        public static Run Play(GameConfig cfg, Strategy s, int endTick, string outDir)
        {
            var sw = Stopwatch.StartNew();
            var g = GameSession.New(cfg);
            var rng = Rng.Create(cfg.Seed * 7919 + 17);
            var r = new Run { Seed = (int)cfg.Seed, Strat = s, Plan = g.Plan };
            while (!g.Ended && g.W.Tick < endTick)
            {
                if (g.WaitingForDecision)
                {
                    var d = g.PendingDecision;
                    int pw = g.PowerMilli;
                    int i = Choose(s, g, ref rng);
                    if (!g.Decide(i)) g.Decide(d.NothingIndex);
                    var rec = g.Decisions[g.Decisions.Count - 1];
                    r.Log.Add((d, rec, g.W.CountByType[Budget.TNeuron], PinchIndicators.StressDeaths(g.W), pw));
                    continue;
                }
                g.Step();
                if (g.W.Tick % 60 == 0) r.Samples.Add(new Sample { Tick = g.W.Tick, Neurons = g.W.CountByType[Budget.TNeuron], StressDeaths = PinchIndicators.StressDeaths(g.W) });
            }
            r.Died = g.W.OrganismDead; r.DeathTick = r.Died ? g.W.DeathTick : -1; r.Cause = g.W.DeathCause ?? ""; r.Kind = g.DeathKind();
            r.Decisions = g.Decisions.Count; r.Miracles = g.Decisions.Count(x => x.MiracleId != null); r.PowerSpent = g.Stats.PowerSpentMilli / 1000; r.PowerEnd = g.PowerMilli / 1000;
            r.NeuronsEnd = g.W.CountByType[Budget.TNeuron]; r.EndTick = g.W.Tick; r.Wall = sw.Elapsed.TotalSeconds;
            if (outDir != null)
            {
                Directory.CreateDirectory(outDir);
                File.WriteAllLines(Path.Combine(outDir, "decisions.txt"), r.Log.Select(x =>
                    $"{x.d.Number,2} {GameSession.TickText(x.d.Tick),-18} {x.d.PinchId,-19} {x.d.Region,-12} value {x.d.Value,-9} eta {(x.d.EtaTicks == int.MaxValue ? "-" : (x.d.EtaTicks / 60) + "h"),-6} neurons {x.neurons,2} power {x.power / 1000,3} | "
                    + string.Join(" | ", x.d.Options.Select((o, k) => (k == x.r.Option ? "*" : "") + (o.MiracleId ?? "nothing") + " " + o.Cost))));
                File.WriteAllLines(Path.Combine(outDir, "report.txt"), g.Report());
                File.WriteAllLines(Path.Combine(outDir, "history.txt"), g.History.Select(c => c.ToString()));
            }
            return r;
        }

        // ------------------------------------------------------------------ `cell-run game --bots`

        /// <summary>`cell-run game --bots [--seeds 1,2,3,4,5,6] [--days 300] [--strategies never,informed,spendthrift] [--threads N]
        /// [--recharge MILLI_PER_DAY]`: the three strategies on matched seeds and the same Gameplay schedule (GameConfig.Campaign),
        /// a table of survival, age at death, power and decisions, and the detector's accuracy measured on the never-intervene
        /// runs (out/cell/game/bots).</summary>
        public static int Cmd(Dictionary<string, string> o)
        {
            var seeds = Program.Opt(o, "seeds", "1,2,3,4,5,6").Split(',').Select(int.Parse).ToList();
            var strats = Program.Opt(o, "strategies", "never,informed,spendthrift").Split(',').Select(x => (Strategy)Enum.Parse(typeof(Strategy), x, true)).ToList();
            int endTick = Program.OptI(o, "days", 300) * Budget.TicksPerDay;
            int threads = Program.OptI(o, "threads", Math.Max(1, Environment.ProcessorCount - 2));
            string outDir = Program.Opt(o, "out", Path.Combine("out", "cell", "game", "bots"));
            int recharge = Program.OptI(o, "recharge", GameConfig.CampaignRechargeMilliPerDay);
            if (o.ContainsKey("reserve")) ReserveMilli = Program.OptI(o, "reserve", ReserveMilli);
            var jobs = new List<(int seed, Strategy s)>();
            foreach (var s in strats) foreach (var seed in seeds) jobs.Add((seed, s));
            var runs = new Dictionary<(int, Strategy), Run>();
            var sw = Stopwatch.StartNew();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, j =>
            {
                var cfg = GameConfig.Campaign((ulong)j.seed); cfg.RechargeMilliPerDay = recharge;
                var r = Play(cfg, j.s, endTick, Path.Combine(outDir, j.s.ToString().ToLowerInvariant() + "-s" + j.seed));
                lock (runs) runs[(j.seed, j.s)] = r;
                Console.WriteLine($"  {j.s,-11} seed {j.seed}: {(r.Died ? "died " + Age(r.DeathTick) + " (" + r.Cause + ")" : "alive at " + Age(r.EndTick))}, decisions {r.Decisions}, miracles {r.Miracles}, power spent {r.PowerSpent}, neurons {r.NeuronsEnd} ({r.Wall:F0} s)");
            });
            var lines = new List<string> { $"cell-run game --bots: seeds {string.Join(",", seeds)}, {endTick / Budget.TicksPerDay} days, recharge {recharge} milli/day, reserve {ReserveMilli / 1000}; {sw.Elapsed.TotalSeconds:F0} s", "" };
            lines.Add($"{"strategy",-12} {"alive",-6} {"ages at death",-34} {"decisions",-10} {"miracles",-9} {"power spent",-12} {"neurons at end",-16} decisions before age 25");
            foreach (var s in strats)
            {
                var rs = seeds.Select(x => runs[(x, s)]).ToList();
                int age25 = GameTime.BirthTick + 25 * GameTime.TicksPerYear;
                lines.Add($"{s,-12} {rs.Count(r => !r.Died) + "/" + rs.Count,-6} {string.Join(", ", rs.Where(r => r.Died).Select(r => Age(r.DeathTick))),-34} {string.Join(",", rs.Select(r => r.Decisions)),-10} {string.Join(",", rs.Select(r => r.Miracles)),-9} {string.Join(",", rs.Select(r => r.PowerSpent)),-12} {string.Join(",", rs.Select(r => r.NeuronsEnd)),-16} {string.Join(",", rs.Select(r => r.Log.Count(x => x.d.Tick < age25)))}");
            }
            lines.Add("");
            lines.Add("per seed (survival or age at death):");
            foreach (var seed in seeds) lines.Add($"  seed {seed}: " + string.Join("  ", strats.Select(s => { var r = runs[(seed, s)]; return $"{s} {(r.Died ? "died " + Age(r.DeathTick) : "alive")}"; })));
            if (strats.Contains(Strategy.Never)) lines.AddRange(Accuracy(seeds.Select(x => runs[(x, Strategy.Never)]).ToList()));
            Directory.CreateDirectory(outDir);
            File.WriteAllLines(Path.Combine(outDir, "summary.txt"), lines);
            foreach (var l in lines) Console.WriteLine(l);
            return 0;
        }

        public static string Age(int tick) => GameSession.TickText(tick);

        /// <summary>`cell-run game --detect-trace DIR --seed N` (tuning aid): the detector replayed over a trace.csv written by
        /// `cell-run game --schedule gameplay --trace 30` (no intervention), printing what it would raise.</summary>
        public static int DetectTrace(Dictionary<string, string> o)
        {
            var cfg = GameConfig.Campaign((ulong)Program.OptI(o, "seed", 1));
            var plan = Cell.Sim.Game.ChallengeDirector.Plan(cfg);
            var det = new Detector(cfg.Detect);
            var lines = File.ReadAllLines(Path.Combine(Program.Opt(o, "detect-trace", ""), "trace.csv"));
            foreach (var line in lines.Skip(1))
            {
                var f = line.Split(',').Select(long.Parse).ToArray();
                int tick = (int)f[0]; var ind = f.Skip(1).ToArray();
                if (!det.Due(tick, plan)) continue;
                var x = det.Check(tick, ind, plan);
                if (x == null) continue;
                det.Mark(x.Value, tick);
                Console.WriteLine($"{GameSession.TickText(tick),-18} {x.Value.PinchId,-19} value {x.Value.Value,-10} mean {x.Value.Mean,-10} rate/h {x.Value.RatePerHour,-8} eta {(x.Value.EtaTicks == int.MaxValue ? "-" : (x.Value.EtaTicks / 60) + "h"),-6} prio {x.Value.Priority} neurons {ind[(int)Indicator.Neurons]}");
            }
            return 0;
        }

        /// <summary>Harm after a tick: death, a neuron lost, or StressHarm extra stress deaths within the window.</summary>
        public const int HarmWindow = 5 * Budget.TicksPerDay, StressHarm = 10;

        /// <summary>Detector accuracy on runs with no intervention: an alarm is a false alarm when nothing harmful follows it
        /// within HarmWindow (the body was fine with no help); a missed failure is a death (or a neuron lost) with no alarm in
        /// the HarmWindow before it; advance warning is the time from the alarm to the first harm that followed it.</summary>
        static List<string> Accuracy(List<Run> runs)
        {
            var l = new List<string> { "", "detector accuracy (never-intervene runs):" };
            int alarms = 0, falseAlarms = 0, harmful = 0; var lead = new List<int>(); var deathLead = new List<int>(); int deaths = 0, missedDeaths = 0, losses = 0, missedLosses = 0;
            var byPinch = new SortedDictionary<string, (int n, int harm)>();
            foreach (var r in runs)
            {
                foreach (var x in r.Log)
                {
                    alarms++;
                    int t0 = x.d.Tick; int harmAt = -1;
                    var after = r.Samples.Where(s => s.Tick > t0 && s.Tick <= t0 + HarmWindow).ToList();
                    foreach (var s in after) if (s.Neurons < x.neurons || s.StressDeaths - x.stress >= StressHarm) { harmAt = s.Tick; break; }
                    if (r.Died && r.DeathTick > t0 && r.DeathTick <= t0 + HarmWindow && (harmAt < 0 || r.DeathTick < harmAt)) harmAt = r.DeathTick;
                    var bp = byPinch.TryGetValue(x.d.PinchId, out var v) ? v : (0, 0);
                    if (harmAt < 0) falseAlarms++; else { harmful++; lead.Add(harmAt - t0); }
                    byPinch[x.d.PinchId] = (bp.Item1 + 1, bp.Item2 + (harmAt < 0 ? 0 : 1));
                    l.Add($"  seed {r.Seed} #{x.d.Number} {GameSession.TickText(t0),-18} {x.d.PinchId,-19} {(harmAt < 0 ? "fine with no help" : "harm " + ((harmAt - t0) / 60) + " h later")}");
                }
                // missed: neuron losses and death with no alarm in the window before
                int prevN = -1;
                foreach (var s in r.Samples)
                {
                    if (prevN >= 0 && s.Neurons < prevN && s.Tick > GameTime.BirthTick + 60)
                    {
                        losses++;
                        if (!r.Log.Any(x => x.d.Tick <= s.Tick && x.d.Tick > s.Tick - HarmWindow)) { missedLosses++; l.Add($"  seed {r.Seed} neuron lost at {GameSession.TickText(s.Tick)} with no alarm before it"); }
                    }
                    prevN = s.Neurons;
                }
                if (r.Died)
                {
                    deaths++;
                    var before = r.Log.Where(x => x.d.Tick <= r.DeathTick).Select(x => x.d.Tick).DefaultIfEmpty(-1).Max();
                    if (before >= 0 && before > r.DeathTick - HarmWindow) deathLead.Add(r.DeathTick - before);
                    if (!r.Log.Any(x => x.d.Tick <= r.DeathTick && x.d.Tick > r.DeathTick - HarmWindow)) { missedDeaths++; l.Add($"  seed {r.Seed} death at {GameSession.TickText(r.DeathTick)} ({r.Cause}) with no decision before it"); }
                }
            }
            lead.Sort();
            l.Add($"  alarms {alarms}: followed by harm {harmful}, fine with no help (false alarms) {falseAlarms}");
            l.Add($"  deaths {deaths}, missed (no decision in the {HarmWindow / Budget.TicksPerDay} days before) {missedDeaths}; neuron losses after birth {losses}, with no alarm before {missedLosses}");
            l.Add($"  advance warning before harm (ticks): {(lead.Count == 0 ? "-" : $"min {lead[0]}, median {lead[(lead.Count - 1) / 2]}, max {lead[lead.Count - 1]}")}");
            deathLead.Sort();
            l.Add($"  advance warning before death (ticks from the last decision): {(deathLead.Count == 0 ? "-" : string.Join(", ", deathLead))}");
            foreach (var kv in byPinch) l.Add($"  {kv.Key,-19} alarms {kv.Value.n}, followed by harm {kv.Value.harm}");
            return l;
        }
    }
}
