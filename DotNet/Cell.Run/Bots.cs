using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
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
        /// <summary>K3: informed play casts a miracle dearer than this only when the problem is less than 6 hours from critical.</summary>
        public static int ExpensiveCost = 60;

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
            // the option that did best in the campaign counterfactuals (lives, then neurons; K3 campaign_whatif in the
            // catalogue), then saved the most endangered laboratory states (then the cheaper)
            int best = -1; long bestRank = 0;
            var e = PinchCatalogue.Find(d.PinchId);
            for (int k = 0; k < d.NothingIndex; k++)
            {
                var m = e.Miracles.FirstOrDefault(x => x.Id == d.Options[k].MiracleId);
                if (!m.Helps || !g.CanAfford(k)) continue;
                long rank = 1 + m.Survived * 1000 / Math.Max(1, m.Of) + (m.Class == "beneficial" ? 1000 : 0) + Evidence(d.PinchId, m.Id) * 10000L;
                if (rank > bestRank || (rank == bestRank && d.Options[k].Cost < d.Options[best].Cost)) { best = k; bestRank = rank; }
            }
            if (best < 0) return d.NothingIndex;
            // conserve power: a dear miracle (Energise, the strong doses) only when the problem is hours from critical
            if (d.Options[best].Cost > ExpensiveCost && d.EtaTicks >= 6 * 60) return d.NothingIndex;
            bool urgent = d.EtaTicks < Budget.TicksPerDay || g.W.CountByType[Budget.TNeuron] <= g.Cfg.Detect.FewNeurons + 1;
            if (!urgent && g.PowerMilli - d.Options[best].Cost * 1000 < ReserveMilli) return d.NothingIndex;
            return best;
        }

        /// <summary>K3: the campaign counterfactual evidence of the catalogue (pinch_points.json "campaign_whatif", written by
        /// `cell-run game --bots --whatif --whatif-into`): per pinch point and miracle, permille of tried decisions on which it
        /// saved a life that doing nothing lost, minus twice those it lost, plus a tenth of those on which it kept neurons that
        /// doing nothing lost. 0 when the catalogue has no such section.</summary>
        static int Evidence(string pinch, string miracle)
        {
            if (evidence == null)
                lock (evLock)
                    if (evidence == null)
                    {
                        var ev = new Dictionary<(string, string), int>();
                        string path = Path.Combine("docs", "cellular", "pinch_points.json");
                        if (File.Exists(path))
                            foreach (var p in JsonNode.Parse(File.ReadAllText(path))["pinch_points"].AsArray())
                            {
                                var w = p["campaign_whatif"]; if (w == null) continue;
                                foreach (var c in w["miracles"].AsArray())
                                {
                                    int tried = (int)c["tried"]; if (tried == 0) continue;
                                    int score = ((int)c["saved"] - 2 * (int)c["lost"]) * 1000 / tried + ((int)c["kept_neurons"] - (int)c["lost_neurons"]) * 100 / tried;
                                    ev[((string)p["id"], (string)c["miracle"])] = score;
                                }
                            }
                        evidence = ev;
                    }
            return evidence.TryGetValue((pinch, miracle), out var v) ? v : 0;
        }
        static Dictionary<(string, string), int> evidence;
        static readonly object evLock = new object();

        /// <summary>The catalogue's view of whether the body rides this out alone: below the deterioration onset of the
        /// laboratory (K1) for instant insults, problems with no option that saves (womb), and the slow drains while the brain
        /// is still whole.</summary>
        static bool RecoversAlone(GameSession g, Decision d)
        {
            int neurons = g.W.CountByType[Budget.TNeuron];
            switch (d.PinchId)
            {
                // pinch_points.json: harm from 81k, death from 106k: below 95k the body fights it off (with some harm)
                // K3: below the laboratory's harm onset (81k; was 95k, but in the K3 campaign a 92-94k infection killed bodies
                // with 7 neurons: sepsis barely depends on the brain)
                case "infection_child": case "infection_adult": return d.Value < 81000 && neurons > g.Cfg.Detect.FragileNeurons;
                // K3: the womb's air at the campaign magnitude costs neurons for life, and the catalogue has a beneficial
                // miracle for it; the womb's food has none (every miracle ineffective), so nothing is the informed answer
                case "maternal_o2": return false;
                case "maternal_fuel": case "dehydration_child": case "dehydration_adult": return true;
                // K3: a child's hunger alarm never ended in harm in the campaign what-ifs (20 of 20), so a child with more than
                // FewNeurons rides it out; an adult famine killed a 6-neuron body
                case "hunger_child": case "malnutrition_child": return neurons > g.Cfg.Detect.FewNeurons && d.EtaTicks > 3 * Budget.TicksPerDay;
                case "hunger_adult": return neurons > g.Cfg.Detect.FewNeurons + 1 && d.EtaTicks > 3 * Budget.TicksPerDay;
                default: return false;
            }
        }

        // ------------------------------------------------------------------ the run

        public sealed class Sample { public int Tick, Neurons, Gut; public long StressDeaths; }

        public sealed class Run
        {
            public int Seed; public Strategy Strat;
            public bool Died; public int DeathTick = -1; public string Cause = "", Kind = "";
            public int Decisions, Miracles, PowerSpent, PowerEnd, NeuronsEnd, EndTick; public double Wall;
            /// <summary>Womb: lowest fetal arterial O2 and glucose from day 4 to birth, neurons a day after birth (-1: not reached).</summary>
            public long WombMinO2 = long.MaxValue, WombMinGlc = long.MaxValue; public int NeuronsBorn = -1;
            public readonly List<(Decision d, DecisionRecord r, int neurons, long stress, int power)> Log = new List<(Decision, DecisionRecord, int, long, int)>();
            public readonly List<Sample> Samples = new List<Sample>();
            public List<Challenge> Plan;
            /// <summary>K3 --whatif: the world at each decision (checkpoint bytes), for counterfactual branches.</summary>
            public readonly List<(Decision d, byte[] world)> At = new List<(Decision, byte[])>();
        }

        /// <summary>K3 `--whatif`: keep the world at every decision for the counterfactual branches.</summary>
        public static bool KeepWorlds;
        /// <summary>K3 `--whatif-days`: how long each counterfactual branch runs after the decision (days; 0 = to the run end).</summary>
        public static int WhatIfDays = 5;

        /// <summary>One counterfactual: the world at a decision continued with one option (cast as the decision would) and no
        /// later miracles, on the same plan, for WhatIfDays. A Guardian session without checkpoints, so the command is applied
        /// directly with unlimited power (cost is not the question here).</summary>
        static (bool died, int deathTick, int neurons, long stress, string cause) Branch(Run r, int seed, byte[] world, string miracle, int endTick)
        {
            var cfg = new GameConfig { Mode = GameMode.Guardian, Seed = (ulong)seed, Schedule = ChallengeSchedule.Gameplay, MaxPowerMilli = 1000000000, StartPowerMilli = 1000000000, RechargeMilliPerDay = 0 };
            var g = GameSession.Branch(cfg, Checkpoint.Load(Registry.Default, world), r.Plan);
            long s0 = PinchIndicators.StressDeaths(g.W);
            if (miracle != null) g.Submit(MiracleBook.Find(miracle).Build(g.W));
            // womb harm shows at birth (neurons die weeks after the stress): womb branches run to two days after birth
            int end = WhatIfDays > 0 ? Math.Min(endTick, Math.Max(g.W.Tick + WhatIfDays * Budget.TicksPerDay, g.W.Tick < GameTime.BirthTick ? GameTime.BirthTick + 2 * Budget.TicksPerDay : 0)) : endTick;
            while (!g.Ended && g.W.Tick < end) g.Step();
            return (g.W.OrganismDead, g.W.OrganismDead ? g.W.DeathTick : -1, g.W.CountByType[Budget.TNeuron], PinchIndicators.StressDeaths(g.W) - s0, g.W.DeathCause ?? "");
        }

        static List<string> WhatIf(List<Run> never, int endTick, int threads)
        {
            var jobs = new List<(Run r, int k, int i)>();
            // every catalogue miracle of the pinch point (not only those offered), and nothing (index 0)
            string[] Ids(Decision d) => new string[] { null }.Concat(PinchCatalogue.Find(d.PinchId).Miracles.Select(m => m.Id)).ToArray();
            foreach (var r in never) for (int k = 0; k < r.At.Count; k++) for (int i = 0; i < Ids(r.At[k].d).Length; i++) jobs.Add((r, k, i));
            var res = new Dictionary<(int, int, int), (bool died, int deathTick, int neurons, long stress, string cause)>();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, j =>
            {
                var x = Branch(j.r, j.r.Seed, j.r.At[j.k].world, Ids(j.r.At[j.k].d)[j.i], endTick);
                lock (res) res[(j.r.Seed, j.k, j.i)] = x;
            });
            // per pinch point and miracle, against doing nothing on the same decision
            var agg = new SortedDictionary<string, SortedDictionary<string, int[]>>(StringComparer.Ordinal);   // tried, saved, lost, kept, lostN
            foreach (var r in never)
                for (int k = 0; k < r.At.Count; k++)
                {
                    var d = r.At[k].d; var ids = Ids(d); var none = res[(r.Seed, k, 0)];
                    if (!agg.TryGetValue(d.PinchId, out var pm)) agg[d.PinchId] = pm = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
                    for (int i = 1; i < ids.Length; i++)
                    {
                        var x = res[(r.Seed, k, i)];
                        if (!pm.TryGetValue(ids[i], out var a)) pm[ids[i]] = a = new int[5];
                        a[0]++;
                        if (none.died && !x.died) a[1]++; else if (!none.died && x.died) a[2]++;
                        else if (!x.died && x.neurons > none.neurons) a[3]++; else if (!x.died && x.neurons < none.neurons) a[4]++;
                    }
                }
            WhatIfAgg = agg;
            var l = new List<string> { "", $"what-if at each never-intervene decision (each option cast, then no help, {(WhatIfDays > 0 ? WhatIfDays + " days" : "to the run end")}): died (age) or neurons / extra stress deaths" };
            foreach (var r in never)
                for (int k = 0; k < r.At.Count; k++)
                {
                    var d = r.At[k].d;
                    l.Add($"  seed {r.Seed,2} #{d.Number,-2} {GameSession.TickText(d.Tick),-18} {d.PinchId,-19} value {d.Value,-8} n {r.Log[k].neurons,2} | " + string.Join(" | ", Ids(d).Select((id, i) =>
                    {
                        var x = res[(r.Seed, k, i)];
                        return $"{id ?? "nothing"}{(id != null && d.Options.Any(o => o.MiracleId == id) ? "*" : "")}: " + (x.died ? "DIED " + GameSession.TickText(x.deathTick) : $"n{x.neurons} s{x.stress}");
                    })));
                }
            l.Add(""); l.Add("what-if summary per pinch point (tried, saved a life nothing lost, lost a life nothing kept, kept neurons, lost neurons):");
            foreach (var kv in agg) l.Add($"  {kv.Key,-19} " + string.Join(" | ", kv.Value.Select(m => $"{m.Key} {m.Value[0]}/{m.Value[1]}/{m.Value[2]}/{m.Value[3]}/{m.Value[4]}")));
            return l;
        }

        public static SortedDictionary<string, SortedDictionary<string, int[]>> WhatIfAgg;

        /// <summary>Writes the what-if summary into the catalogue (each pinch point's "campaign_whatif"), replacing an old one.</summary>
        static void MergeWhatIf(string path, string note)
        {
            var root = JsonNode.Parse(File.ReadAllText(path));
            foreach (var p in root["pinch_points"].AsArray())
            {
                string id = (string)p["id"];
                if (!WhatIfAgg.TryGetValue(id, out var pm)) continue;
                var arr = new JsonArray();
                foreach (var m in pm) arr.Add(new JsonObject { ["miracle"] = m.Key, ["tried"] = m.Value[0], ["saved"] = m.Value[1], ["lost"] = m.Value[2], ["kept_neurons"] = m.Value[3], ["lost_neurons"] = m.Value[4] });
                p.AsObject().Remove("campaign_whatif");
                p.AsObject().Add("campaign_whatif", new JsonObject { ["method"] = note, ["miracles"] = arr });
            }
            File.WriteAllText(path, root.ToJsonString(new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
        }

        /// <summary>K3 tuning aid (`--tweak`): changes to the Gameplay plan before the life starts, e.g.
        /// "MaternalHypoxia=850/36h;MaternalShortage=100/8d;Infection#3=100000". Kind[#n] picks the n-th (from 1) challenge of that
        /// kind before age 27; value is Level, optionally "/Nh" or "/Nd" for the duration. Empty: the plan as the kernel has it.</summary>
        public static string Tweak = "";

        static GameSession NewSession(GameConfig cfg)
        {
            if (string.IsNullOrEmpty(Tweak)) return GameSession.New(cfg);
            var plan = ChallengeDirector.Plan(cfg);
            foreach (var item in Tweak.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split('='); var kn = kv[0].Split('#');
                var kind = (ChallengeKind)Enum.Parse(typeof(ChallengeKind), kn[0], true); int nth = kn.Length > 1 ? int.Parse(kn[1]) : 0;
                var vd = kv[1].Split('/');
                int seen = 0;
                foreach (var c in plan)
                {
                    if (c.Kind != kind || c.Start >= GameTime.BirthTick + GameplaySchedule.RandomFromYears * GameTime.TicksPerYear) continue;
                    seen++;
                    if (nth != 0 && seen != nth) continue;
                    if (vd[0].Length > 0) c.Level = int.Parse(vd[0]);
                    if (vd.Length > 1)
                    {
                        int n = int.Parse(vd[1].Substring(0, vd[1].Length - 1));
                        c.End = c.Start + n * (vd[1].EndsWith("d") ? Budget.TicksPerDay : 60);
                    }
                }
            }
            // as GameSession.New, with the changed plan
            var reg = Registry.Default;
            var w = new Cell.Sim.Fixtures.LifeFixture().Build(cfg.Seed, reg);
            w.WearOddsTicks = cfg.WearOddsTicks;
            var evo = new EvoConfig { Mode = cfg.SomaticPermille > 0 ? EvoMode.M2 : EvoMode.M1, MutPermille = cfg.SomaticPermille, MutStep = 100, Seed = cfg.Seed };
            if (cfg.SomaticPermille > 0)
            {
                evo.MutableGenes.Add(Gene.CrowdSense);
                for (int t = 1; t < reg.TypeById.Length; t++) { var td = reg.TypeById[t]; if (td != null && td.B.Family != "Embryo") evo.MutableTypes.Add(t); }
            }
            w.EnableEvo(evo);
            return GameSession.Branch(cfg, w, plan);
        }

        /// <summary>K3 tuning aid (`--detect`): "Field=value,Field=value" on DetectorSettings.</summary>
        public static string DetectTweak = "";
        /// <summary>K3 tuning aid (`--magnitude`): "miracle=magnitude[/hours],..." on MiracleBook (process-wide).</summary>
        public static void ApplyMagnitudes(string spec)
        {
            foreach (var item in spec.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split('='); var m = MiracleBook.Find(kv[0]); var vh = kv[1].Split('/');
                m.Magnitude = int.Parse(vh[0]); if (vh.Length > 1) m.Hours = int.Parse(vh[1]);
            }
        }
        static void ApplyDetect(DetectorSettings d)
        {
            foreach (var item in DetectTweak.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var kv = item.Split('='); var f = typeof(DetectorSettings).GetField(kv[0]);
                f.SetValue(d, f.FieldType == typeof(bool) ? (object)bool.Parse(kv[1]) : int.Parse(kv[1]));
            }
        }

        public static Run Play(GameConfig cfg, Strategy s, int endTick, string outDir)
        {
            var sw = Stopwatch.StartNew();
            ApplyDetect(cfg.Detect);
            var g = NewSession(cfg);
            var rng = Rng.Create(cfg.Seed * 7919 + 17);
            var r = new Run { Seed = (int)cfg.Seed, Strat = s, Plan = g.Plan };
            while (!g.Ended && g.W.Tick < endTick)
            {
                if (g.WaitingForDecision)
                {
                    var d = g.PendingDecision;
                    int pw = g.PowerMilli;
                    if (KeepWorlds && s == Strategy.Never) r.At.Add((d, Checkpoint.Save(g.W)));
                    int i = Choose(s, g, ref rng);
                    if (!g.Decide(i)) g.Decide(d.NothingIndex);
                    var rec = g.Decisions[g.Decisions.Count - 1];
                    r.Log.Add((d, rec, g.W.CountByType[Budget.TNeuron], PinchIndicators.StressDeaths(g.W), pw));
                    continue;
                }
                g.Step();
                if (g.W.Tick % 30 == 0 && g.W.Tick >= 4 * Budget.TicksPerDay && g.W.Tick < GameTime.BirthTick)
                {
                    r.WombMinO2 = Math.Min(r.WombMinO2, PinchIndicators.Read(g.W, Indicator.ArtO2)); r.WombMinGlc = Math.Min(r.WombMinGlc, PinchIndicators.Read(g.W, Indicator.ArtGlucose));
                }
                if (g.W.Tick == GameTime.BirthTick + Budget.TicksPerDay) r.NeuronsBorn = g.W.CountByType[Budget.TNeuron];
                if (g.W.Tick % 60 == 0) r.Samples.Add(new Sample { Tick = g.W.Tick, Neurons = g.W.CountByType[Budget.TNeuron], Gut = g.W.CountByType[Budget.TGutLining], StressDeaths = PinchIndicators.StressDeaths(g.W) });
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
            Tweak = Program.Opt(o, "tweak", ""); DetectTweak = Program.Opt(o, "detect", "");
            ApplyMagnitudes(Program.Opt(o, "magnitude", ""));
            KeepWorlds = o.ContainsKey("whatif"); WhatIfDays = Program.OptI(o, "whatif-days", WhatIfDays);
            var jobs = new List<(int seed, Strategy s)>();
            foreach (var s in strats) foreach (var seed in seeds) jobs.Add((seed, s));
            var runs = new Dictionary<(int, Strategy), Run>();
            var sw = Stopwatch.StartNew();
            Parallel.ForEach(jobs, new ParallelOptions { MaxDegreeOfParallelism = threads }, j =>
            {
                var cfg = GameConfig.Campaign((ulong)j.seed); cfg.RechargeMilliPerDay = recharge;
                var r = Play(cfg, j.s, endTick, Path.Combine(outDir, j.s.ToString().ToLowerInvariant() + "-s" + j.seed));
                lock (runs) runs[(j.seed, j.s)] = r;
                Console.WriteLine($"  {j.s,-11} seed {j.seed}: {(r.Died ? "died " + Age(r.DeathTick) + " (" + r.Cause + ")" : "alive at " + Age(r.EndTick))}, decisions {r.Decisions}, miracles {r.Miracles}, power spent {r.PowerSpent}, neurons {r.NeuronsEnd} (born {r.NeuronsBorn}), womb min O2 {r.WombMinO2} glucose {r.WombMinGlc}, womb decisions {r.Log.Count(x => x.d.Tick < GameTime.BirthTick)} ({r.Wall:F0} s)");
            });
            var lines = new List<string> { $"cell-run game --bots: seeds {string.Join(",", seeds)}, {endTick / Budget.TicksPerDay} days, recharge {recharge} milli/day, reserve {ReserveMilli / 1000}{(Tweak.Length > 0 ? ", tweak " + Tweak : "")}{(DetectTweak.Length > 0 ? ", detect " + DetectTweak : "")}{(o.ContainsKey("magnitude") ? ", magnitude " + o["magnitude"] : "")}; {sw.Elapsed.TotalSeconds:F0} s", "" };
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
            lines.AddRange(FollowUps(runs.Values.OrderBy(r => r.Strat).ThenBy(r => r.Seed).ToList()));
            if (strats.Contains(Strategy.Never)) lines.AddRange(Accuracy(seeds.Select(x => runs[(x, Strategy.Never)]).ToList()));
            if (KeepWorlds && strats.Contains(Strategy.Never))
            {
                lines.AddRange(WhatIf(seeds.Select(x => runs[(x, Strategy.Never)]).ToList(), endTick, threads));
                string into = Program.Opt(o, "whatif-into", "");
                if (into.Length > 0) MergeWhatIf(into, $"K3 cell-run game --bots --whatif: the Campaign (gameplay schedule) on seeds {string.Join(",", seeds)} played with no intervention; at every decision the world is branched and each catalogue miracle cast (unlimited power, no later help) and run {WhatIfDays} days, against doing nothing on the same branch. saved: nothing died, the miracle lived; lost: the reverse; kept/lost_neurons: both lived, more/fewer neurons at the end");
            }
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

        /// <summary>K4: the gut lining follow-up. Every fat miracle cast at a hunger decision, whether a gut_overload decision
        /// followed (and how many hours later), what was chosen there, the lowest gut lining count in the 2 days after the cast,
        /// and whether the life lasted 12 days after the cast; plus gut_overload decisions with no oil before them (false alarms
        /// of this watch) and gut collapses (fewer than 5 lining cells) with no decision before them (missed).</summary>
        static List<string> FollowUps(List<Run> runs)
        {
            var l = new List<string> { "", "gut lining follow-up (K4): oil cast at a hunger decision -> gut_overload decision?" };
            int casts = 0, detected = 0, rescued = 0, chosenHelp = 0, lived = 0; var leads = new List<int>();
            foreach (var r in runs)
            {
                for (int k = 0; k < r.Log.Count; k++)
                {
                    var x = r.Log[k];
                    if (x.r.MiracleId != "fat_big" && x.r.MiracleId != "fat_huge") continue;
                    casts++;
                    int t0 = x.d.Tick;
                    var f = r.Log.Skip(k + 1).FirstOrDefault(y => y.d.PinchId == "gut_overload" && y.d.Tick <= t0 + 2 * Budget.TicksPerDay);
                    int minGut = r.Samples.Where(s => s.Tick > t0 && s.Tick <= t0 + 2 * Budget.TicksPerDay).Select(s => s.Gut).DefaultIfEmpty(-1).Min();
                    bool alive12 = !r.Died || r.DeathTick > t0 + 12 * Budget.TicksPerDay;
                    if (alive12) lived++;
                    if (f.d != null) { detected++; leads.Add(f.d.Tick - t0); if (f.r.MiracleId == "amino_big") { chosenHelp++; if (alive12) rescued++; } }
                    l.Add($"  {r.Strat,-11} seed {r.Seed,2} {GameSession.TickText(t0),-12} {x.d.PinchId,-13} {x.r.MiracleId,-8} -> {(f.d == null ? "no gut decision" : $"gut_overload +{(f.d.Tick - t0) / 60}h value {f.d.Value} eta {(f.d.EtaTicks == int.MaxValue ? "-" : (f.d.EtaTicks / 60) + "h")} [{string.Join(" ", f.d.Options.Take(f.d.NothingIndex).Select(o => o.MiracleId))}] chose {f.r.MiracleId ?? "nothing"}")}; gut min {minGut}; {(alive12 ? "alive 12 days later" : "died " + Age(r.DeathTick) + " (" + r.Cause + ")")}");
                }
                foreach (var x in r.Log.Where(y => y.d.PinchId == "gut_overload"))
                    if (!r.Log.Any(y => (y.r.MiracleId == "fat_big" || y.r.MiracleId == "fat_huge") && y.d.Tick < x.d.Tick && y.d.Tick >= x.d.Tick - 2 * Budget.TicksPerDay))
                        l.Add($"  {r.Strat,-11} seed {r.Seed,2} gut_overload at {GameSession.TickText(x.d.Tick)} value {x.d.Value} with no oil in the 2 days before");
                int prev = 99;
                foreach (var s in r.Samples)
                {
                    if (s.Gut < 5 && prev >= 5 && s.Tick > GameTime.BirthTick + 2 * Budget.TicksPerDay && !r.Log.Any(y => y.d.PinchId == "gut_overload" && y.d.Tick <= s.Tick && y.d.Tick > s.Tick - 2 * Budget.TicksPerDay))
                        l.Add($"  {r.Strat,-11} seed {r.Seed,2} gut lining below 5 at {GameSession.TickText(s.Tick)} with no gut decision before it");
                    prev = s.Gut;
                }
            }
            leads.Sort();
            l.Add($"  oil casts {casts}: gut decision followed {detected} ({(leads.Count == 0 ? "-" : $"{leads[0] / 60}-{leads[leads.Count - 1] / 60} h after the oil")}), Builder's Bread chosen {chosenHelp}, of those alive 12 days later {rescued}; all oil casts alive 12 days later {lived}");
            return l;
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
