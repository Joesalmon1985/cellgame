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
    ///   --mode guardian|sandbox|observer  --seed N  --days D (absolute, default until death or 1240)  --no-challenges
    ///   --wear-odds N  --somatic P  --save-at D1,D2 (game saves, .cgsave)  --load FILE  --out DIR
    ///   --script FILE: lines "tick power comp cell param value" (cell -1 = none) submitted at those ticks
    /// Writes alerts.txt, vitals.csv (daily), report.txt and history.txt.</summary>
    public static class GameCmd
    {
        public static int Cmd(Dictionary<string, string> o)
        {
            var cfg = new GameConfig
            {
                Mode = (GameMode)Enum.Parse(typeof(GameMode), Program.Opt(o, "mode", "guardian"), true),
                Seed = (ulong)Program.OptI(o, "seed", 1),
                WearOddsTicks = Program.OptI(o, "wear-odds", GameTime.CampaignWearOddsTicks),
                SomaticPermille = Program.OptI(o, "somatic", GameTime.CampaignSomaticPermille),
                Challenges = !o.ContainsKey("no-challenges"),
            };
            string outDir = Program.Opt(o, "out", Path.Combine("out", "cell", "game", cfg.Mode.ToString().ToLowerInvariant() + "-s" + cfg.Seed));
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
            var alerts = new StreamWriter(Path.Combine(outDir, "alerts.txt"));
            var vit = new StreamWriter(Path.Combine(outDir, "vitals.csv"));
            vit.WriteLine("tick,age_tenths,stage,condition,weakest,power,live,art_o2,art_glucose,stored_fat,fat_full_permille,body_water,pathogen,mean_damage_permille,ageing_permille,senescent_stem_permille,clones,ledger_ok");
            var sw = Stopwatch.StartNew();
            int si = 0, unbalanced = 0;
            Console.WriteLine($"game: mode {cfg.Mode} seed {cfg.Seed} wear-odds {cfg.WearOddsTicks} somatic {cfg.SomaticPermille} challenges {g.Plan.Count}");
            while (g.W.Tick < endTick && !g.Ended)
            {
                while (si < script.Count && script[si].tick <= g.W.Tick) g.Submit(script[si++].c);
                g.Step();
                foreach (var a in g.TakeAlerts()) alerts.WriteLine($"{GameSession.TickText(a.Tick),-18} {a}");
                if (g.W.Tick % Budget.TicksPerDay == 0)
                {
                    var v = g.V; var chk = g.W.CheckLedgers(); if (!chk.Balanced) unbalanced++;
                    vit.WriteLine($"{g.W.Tick},{GameTime.AgeTenths(g.W)},{g.Stage},{v.Condition},{v.Weakest},{g.PowerMilli / 1000},{v.Live},{v.ArtO2},{v.ArtGlucose},{v.StoredFat},{v.FatFullPermille},{v.BodyWater},{v.Pathogen},{v.MeanDamagePermille},{v.AgeingPermille},{v.SenescentStemPermille},{(g.W.EvoOn ? g.W.Clones.Count - 1 : 0)},{(chk.Balanced ? 1 : 0)}");
                    int day = g.W.Tick / Budget.TicksPerDay;
                    if (saveDays.Contains(day)) File.WriteAllBytes(Path.Combine(outDir, $"game-d{day}.cgsave"), g.Save());
                    if (day % 50 == 0) Console.WriteLine($"  day {day} {GameTime.AgeText(g.W)} {g.Stage} condition {v.Condition} ({v.Weakest}) live {v.Live} ageing {v.AgeingPermille} {sw.Elapsed.TotalSeconds:F0}s");
                }
            }
            alerts.Close(); vit.Close();
            File.WriteAllLines(Path.Combine(outDir, "history.txt"), g.History.Select(c => c.ToString()));
            var rep = g.Report();
            rep.Add($"ledger days unbalanced: {unbalanced}; runtime {sw.Elapsed.TotalSeconds:F1} s ({(g.W.Tick / Math.Max(0.001, sw.Elapsed.TotalSeconds)):F0} ticks/s)");
            File.WriteAllLines(Path.Combine(outDir, "report.txt"), rep);
            foreach (var l in rep) Console.WriteLine(l);
            return unbalanced == 0 ? 0 : 1;
        }
    }
}
