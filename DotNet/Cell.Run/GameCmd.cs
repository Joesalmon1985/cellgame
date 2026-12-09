using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Cell.Sim;
using Cell.Sim.Game;

namespace Cell.Run
{
    /// <summary>`cell-run game`: a headless game (MVP.md G2-G4) with no player intervention unless --script is given.
    ///   --mode guardian|sandbox|observer  --schedule classic|gameplay (K1)  --seed N  --days D (absolute, default until death or 1240)  --no-challenges
    ///   --wear-odds N  --somatic P  --save-at D1,D2 (game saves, .cgsave)  --load FILE  --out DIR
    ///   --script FILE: lines "tick power comp cell param value" (cell -1 = none) submitted at those ticks
    ///   --trace N: every N ticks all PinchIndicators to trace.csv
    ///   K2: --strategy never|informed|spendthrift (one checkpoint campaign answered by a bot); --bots (Bots.Cmd)
    /// Writes alerts.txt, vitals.csv (daily), report.txt and history.txt.</summary>
    public static class GameCmd
    {
        /// <summary>`cell-run probe --load CKPT --day D --kind hunger|injury|infection|bleed|combined [--sev S] [--after DAYS]`: an
        /// S09 Life checkpoint continued with one challenge at day D (vulnerability with age, MVP.md). Prints the day of death or
        /// the lowest live count, fat and arterial glucose, and the recovery.</summary>
        public static int Probe(Dictionary<string, string> o)
        {
            var w = Checkpoint.Load(Registry.Default, File.ReadAllBytes(Program.Opt(o, "load", "")));
            int day = Program.OptI(o, "day", w.Tick / Budget.TicksPerDay + 1), sev = Program.OptI(o, "sev", 3), after = Program.OptI(o, "after", 30);
            string kind = Program.Opt(o, "kind", "hunger");
            var plan = new List<Challenge>();
            void Add(ChallengeKind k, int start, int end) => plan.Add(new Challenge { Kind = k, Severity = sev, Start = start, End = end, Warn = start - 1440 });
            int t0 = day * Budget.TicksPerDay;
            if (kind == "hunger" || kind == "combined") Add(ChallengeKind.Hunger, t0, t0 + (1 + sev) * Budget.TicksPerDay);
            if (kind == "injury" || kind == "combined") Add(ChallengeKind.Injury, t0 + 600, t0 + 660);
            if (kind == "infection" || kind == "combined") Add(ChallengeKind.Infection, t0 + 600, t0 + 660);
            if (kind == "bleed") Add(ChallengeKind.BloodLoss, t0 + 600, t0 + 660);
            var sim = new Simulation(w, ChallengeDirector.Build(plan, "probe"));
            long minLive = long.MaxValue, minGlc = long.MaxValue; int art = w.BloodPool(Budget.CArterial);
            int baseLive = w.Live, back = -1;
            while (w.Tick < (day + after) * Budget.TicksPerDay && !w.OrganismDead)
            {
                sim.StepTick();
                if (w.Tick < t0) continue;
                if (w.Tick % 60 == 0)
                {
                    minLive = Math.Min(minLive, w.Live); minGlc = Math.Min(minGlc, w.PoolAmt[art * World.PS + S.Glucose] * 1000 / Math.Max(1, w.PoolVol[art]));
                    if (back < 0 && w.Tick > t0 + 2 * Budget.TicksPerDay && w.Live * 100 >= baseLive * 95) back = w.Tick;
                }
            }
            Console.WriteLine($"probe {kind} sev {sev} at day {day}: {(w.OrganismDead ? $"DEAD day {w.DeathTick / 1440.0:F2} ({w.DeathCause})" : "survived")}  live {baseLive} min {minLive}  min art glucose {minGlc}  recovered to 95% live at day {(back < 0 ? "-" : (back / 1440.0).ToString("F1"))}");
            return 0;
        }


        /// <summary>--bot: a simple guardian that answers the measured crises with the matching miracle (balance check: can a
        /// player who reacts carry the body to old age?). It reads only what the HUD shows.</summary>
        static void Bot(GameSession g)
        {
            var v = g.V; var w = g.W;
            void Cast(Command c) { if (g.PreviewOf(c).Valid) g.Submit(c); }
            if (v.Pathogen > 40000)
            {
                // smite where the load is highest
                int best = -1; long most = 0;
                for (int l = 0; l < w.NC; l++) { long x = w.Pathogen[3 * l] + w.Pathogen[3 * l + 1]; if (x > most) { most = x; best = w.Comps[l].Id; } }
                if (best >= 0) Cast(new Command { Power = Power.Smite, Comp = best, Param = 1 });
            }
            else if (v.ArtO2 < 25000) Cast(new Command { Power = Power.Oxygenate, Comp = Budget.CLung });
            else if (v.ArtGlucose < 4000) Cast(new Command { Power = Power.Nourish, Comp = Budget.CGut, Param = S.Glucose });
            else if (v.Condition < 40 && v.Weakest == "water") Cast(new Command { Power = Power.Hydrate, Comp = Budget.CGut });
            else if (v.MeanDamagePermille > 150) Cast(new Command { Power = Power.Heal, Comp = Budget.CSkin });
        }

        public static int Cmd(Dictionary<string, string> o)
        {
            if (o.ContainsKey("bots")) return Bots.Cmd(o);
            if (o.ContainsKey("detect-trace")) return Bots.DetectTrace(o);
            if (o.ContainsKey("strategy"))
            {
                // K2: one checkpoint campaign (GameConfig.Campaign) answered by a bot strategy
                var cc = GameConfig.Campaign((ulong)Program.OptI(o, "seed", 1));
                if (o.ContainsKey("recharge")) cc.RechargeMilliPerDay = Program.OptI(o, "recharge", cc.RechargeMilliPerDay);
                var st = (Bots.Strategy)Enum.Parse(typeof(Bots.Strategy), Program.Opt(o, "strategy", "never"), true);
                string od = Program.Opt(o, "out", Path.Combine("out", "cell", "game", "campaign-" + st.ToString().ToLowerInvariant() + "-s" + cc.Seed));
                var r = Bots.Play(cc, st, Program.OptI(o, "days", 300) * Budget.TicksPerDay, od);
                Console.WriteLine($"campaign {st} seed {cc.Seed}: {(r.Died ? "died " + Bots.Age(r.DeathTick) + " (" + r.Cause + ")" : "alive at " + Bots.Age(r.EndTick))}, decisions {r.Decisions}, miracles {r.Miracles}, power spent {r.PowerSpent} ({r.Wall:F0} s); {Path.GetFullPath(od)}");
                return 0;
            }
            var cfg = new GameConfig
            {
                Mode = (GameMode)Enum.Parse(typeof(GameMode), Program.Opt(o, "mode", "guardian"), true),
                Seed = (ulong)Program.OptI(o, "seed", 1),
                WearOddsTicks = Program.OptI(o, "wear-odds", GameTime.CampaignWearOddsTicks),
                SomaticPermille = Program.OptI(o, "somatic", GameTime.CampaignSomaticPermille),
                Challenges = !o.ContainsKey("no-challenges"),
                Schedule = (ChallengeSchedule)Enum.Parse(typeof(ChallengeSchedule), Program.Opt(o, "schedule", "classic"), true),
            };
            string outDir = Program.Opt(o, "out", Path.Combine("out", "cell", "game", cfg.Mode.ToString().ToLowerInvariant() + (cfg.Schedule == ChallengeSchedule.Gameplay ? "-gameplay" : "") + "-s" + cfg.Seed));
            Directory.CreateDirectory(outDir);
            if (o.ContainsKey("low-priority")) try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
            string load = Program.Opt(o, "load", "");
            var g = load.Length > 0 ? GameSession.Load(File.ReadAllBytes(load)) : GameSession.New(cfg);
            int endTick = Program.OptI(o, "days", Budget.LifeBirthDay + ChallengeDirector.HorizonDays) * Budget.TicksPerDay;
            var saveDays = new SortedSet<int>(Program.Opt(o, "save-at", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
            var script = new List<(int tick, Command c)>();
            string sp = Program.Opt(o, "script", "");
            if (sp.Length > 0)
                foreach (var line in File.ReadAllLines(sp))
                {
                    var f = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (f.Length < 6 || f[0].StartsWith("#")) continue;
                    script.Add((int.Parse(f[0]), new Command { Power = (Power)Enum.Parse(typeof(Power), f[1], true), Comp = int.Parse(f[2]), Cell = int.Parse(f[3]), Param = int.Parse(f[4]), Value = int.Parse(f[5]) }));
                }
            script.Sort((a, b) => a.tick.CompareTo(b.tick));
            bool bot = o.ContainsKey("bot");
            var alerts = new StreamWriter(Path.Combine(outDir, "alerts.txt"));
            var vit = new StreamWriter(Path.Combine(outDir, "vitals.csv"));
            vit.WriteLine("tick,age_tenths,stage,condition,weakest,power,live,art_o2,art_glucose,stored_fat,fat_full_permille,body_water,pathogen,mean_damage_permille,ageing_permille,senescent_stem_permille,clones,ledger_ok,neurons,heart,kidney,fat_cells");
            int traceEvery = Program.OptI(o, "trace", 0);
            StreamWriter trace = null;
            if (traceEvery > 0) { trace = new StreamWriter(Path.Combine(outDir, "trace.csv")); trace.WriteLine("tick," + string.Join(",", PinchIndicators.Names)); }
            var sw = Stopwatch.StartNew();
            int si = 0, unbalanced = 0;
            Console.WriteLine($"game: mode {cfg.Mode} schedule {g.Cfg.Schedule} seed {cfg.Seed} wear-odds {cfg.WearOddsTicks} somatic {cfg.SomaticPermille} challenges {g.Plan.Count}");
            while (g.W.Tick < endTick && !g.Ended)
            {
                while (si < script.Count && script[si].tick <= g.W.Tick) g.Submit(script[si++].c);
                if (bot && g.W.Tick % 60 == 0 && g.W.Tick > GameTime.BirthTick) Bot(g);
                g.Step();
                foreach (var a in g.TakeAlerts()) alerts.WriteLine($"{GameSession.TickText(a.Tick),-18} {a}");
                if (trace != null && g.W.Tick % traceEvery == 0) trace.WriteLine(g.W.Tick + "," + string.Join(",", PinchIndicators.ReadAll(g.W)));
                if (g.W.Tick % Budget.TicksPerDay == 0)
                {
                    var v = g.V; var chk = g.W.CheckLedgers(); if (!chk.Balanced) unbalanced++;
                    vit.WriteLine($"{g.W.Tick},{GameTime.AgeTenths(g.W)},{g.Stage},{v.Condition},{v.Weakest},{g.PowerMilli / 1000},{v.Live},{v.ArtO2},{v.ArtGlucose},{v.StoredFat},{v.FatFullPermille},{v.BodyWater},{v.Pathogen},{v.MeanDamagePermille},{v.AgeingPermille},{v.SenescentStemPermille},{(g.W.EvoOn ? g.W.Clones.Count - 1 : 0)},{(chk.Balanced ? 1 : 0)},{g.W.CountByType[Budget.TNeuron]},{g.W.CountByType[Budget.THeartMuscle]},{g.W.CountByType[Budget.TKidneyTubule]},{g.W.CountByType[Budget.TFatCell]}");
                    int day = g.W.Tick / Budget.TicksPerDay;
                    if (saveDays.Contains(day)) File.WriteAllBytes(Path.Combine(outDir, $"game-d{day}.cgsave"), g.Save());
                    if (day % 50 == 0) Console.WriteLine($"  day {day} {GameTime.AgeText(g.W)} {g.Stage} condition {v.Condition} ({v.Weakest}) live {v.Live} ageing {v.AgeingPermille} {sw.Elapsed.TotalSeconds:F0}s");
                }
            }
            alerts.Close(); vit.Close(); trace?.Close();
            File.WriteAllLines(Path.Combine(outDir, "history.txt"), g.History.Select(c => c.ToString()));
            var rep = g.Report();
            rep.Add($"ledger days unbalanced: {unbalanced}; runtime {sw.Elapsed.TotalSeconds:F1} s ({(g.W.Tick / Math.Max(0.001, sw.Elapsed.TotalSeconds)):F0} ticks/s)");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), rep);
            foreach (var l in rep) Console.WriteLine(l);
            return unbalanced == 0 ? 0 : 1;
        }
    }
}
