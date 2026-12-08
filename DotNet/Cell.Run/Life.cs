using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Cell.Sim;
using Cell.Sim.Scenarios;

namespace Cell.Run
{
    /// <summary>cell-run life: streaming, bounded-memory telemetry for long or developmental runs (lifecycle work).
    /// Builds the world through EvoSetup (as cell-run evo and the viewer do), attaches the read-only Observer, steps with
    /// Simulation.StepTick and writes rows as it goes: series.csv (whole body), population.csv (cells by type), evo.csv
    /// (with --evo), pools.csv (--pools: every pool's concentrations), types.csv (--types: per-type cell state and the rule
    /// each cell last acted on), failure.csv (hourly, the last --ring hours before organism death), milestones.csv,
    /// differentiation.csv and summary.txt. Memory does not grow with run length (only the day-end list kept by Simulation).</summary>
    static class Life
    {
        public static int Cmd(Dictionary<string, string> o)
        {
            string fixture = Program.Opt(o, "fixture", "embryo"), scen = Program.Opt(o, "scenario", fixture == "adult" ? "1" : fixture == "life" ? "8" : "0"), evo = Program.Opt(o, "evo", "none");
            string outDir = Program.Opt(o, "out", Path.Combine("out", "cell", "life", fixture + "-s" + Program.Opt(o, "seed", "1")));
            ulong seed = (ulong)Program.OptI(o, "seed", 1);
            int days = Program.OptI(o, "days", 30), sample = Program.OptI(o, "sample", 60), ringHours = Program.OptI(o, "ring", 168), maxWallMin = Program.OptI(o, "maxwall", 0);
            bool pools = o.ContainsKey("pools"), types = o.ContainsKey("types");
            if (o.ContainsKey("low-priority")) try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
            Directory.CreateDirectory(outDir);
            var reg = Registry.Default;
            var sim = EvoSetup.Make(reg, fixture, scen, seed, out var sc, out _);
            // LC18: --load continues a saved world under the given scenario (events fire at absolute ticks, so a scenario that
            // shares the saving run's events continues it exactly); --save-at D1,D2,... writes checkpoints at those day ends.
            string loadPath = Program.Opt(o, "load", "");
            if (loadPath.Length > 0) sim = new Simulation(Checkpoint.Load(reg, File.ReadAllBytes(loadPath)), sc);
            var saveDays = new SortedSet<int>(Program.Opt(o, "save-at", "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries).Select(int.Parse));
            string until = Program.Opt(o, "until", "");   // "event": stop at the end of the day of the first significant event
            var w = sim.W;
            var obs = Observer.Attach(w);
            EvoApplied applied = default; EvoPreset preset = null;
            if (evo != "none")
            {
                preset = EvoSetup.Preset(evo);
                var spec = preset.Evo;
                if (o.ContainsKey("mutgenes")) spec.MutGenes = Program.Opt(o, "mutgenes", "").Split(',').Select(n => Array.IndexOf(Gene.Names, n.Trim())).Where(g => g >= 0).ToList();
                if (o.ContainsKey("mut")) spec.MutPermille = Program.OptI(o, "mut", 0);
                if (o.ContainsKey("mutstep")) spec.MutStep = Program.OptI(o, "mutstep", 100);
                applied = EvoSetup.ApplyEvo(w, spec, seed);
            }
            // LC21 somatic mutation (Life world, mutation-enabled mode): from conception, every division of an adult-tissue cell has
            // a chance (permille) of a daughter mutation in its growth-inhibition sensitivity (crowd_sense, step up to 100 permille).
            if (o.ContainsKey("wear-odds")) w.WearOddsTicks = Program.OptI(o, "wear-odds", Budget.LifeWearOddsTicks);   // LC21 ageing rate (timescale)
            int somatic = Program.OptI(o, "somatic", 0);
            if (somatic > 0 && evo == "none" && loadPath.Length == 0)
            {
                var cfg = new EvoConfig { Mode = EvoMode.M2, MutPermille = somatic, MutStep = 100, Seed = seed };
                cfg.MutableGenes.Add(Gene.CrowdSense);
                for (int t = 1; t < reg.TypeById.Length; t++) { var tdef = reg.TypeById[t]; if (tdef != null && tdef.B.Family != "Embryo") cfg.MutableTypes.Add(t); }
                w.EnableEvo(cfg);
            }
            int nT = w.CountByType.Length;
            var names = Enumerable.Range(0, nT).Select(t => reg.TypeById[t]?.Name ?? ("T" + t)).ToArray();
            var typesUsed = Enumerable.Range(0, nT).Where(t => reg.TypeById[t] != null).ToArray();
            var gen = new int[w.Cap]; int maxGenEver = 0; long mutations = 0;
            var firstSeen = new int[nT]; for (int t = 0; t < nT; t++) firstSeen[t] = w.CountByType[t] > 0 ? 0 : -1;
            var diff = new SortedDictionary<(int, int), (int n, int first)>();
            int pa = w.LocalOfCompSafe(Budget.CArterial) >= 0 ? w.BloodPool(Budget.CArterial) : -1;
            int pv = w.LocalOfCompSafe(Budget.CVenous) >= 0 ? w.BloodPool(Budget.CVenous) : -1;
            int pmat = w.FindExteriorPool(Iface.Maternal);
            var inv = CultureInfo.InvariantCulture;
            string Day(int tick) => (tick / 1440.0).ToString("F3", inv);

            string head = "tick,day,live,organism_dead,births_cum,deaths_cum," + string.Join(",", CauseInfo.Names.Skip(1).Select(n => "deaths_" + n)) +
                ",art_glucose_conc,art_fatty_conc,art_amino_conc,art_o2_conc,ven_urea_conc,ven_lactate_conc,body_water,glycogen_total,stored_fat_total,pool_fatty_total,pool_amino_total,pool_urea_total,pathogen_total," +
                "breath_work,pump_work,cardiac_output,fixture_cells_alive,oldest_born_cell_age_days,max_gen_alive,mean_gen_alive_x100,max_gen_ever,mutations_cum," +
                "maternal_in_glucose,maternal_in_o2,maternal_in_amino,maternal_in_fatty,maternal_pool_glucose,gut_in_glucose,gut_in_fatty,gut_in_amino,urine_out_urea,umbilical_rate,vessel_cells,cap_blocked_cum,space_blocked_cum,ledger_balanced_lastday,ledger_residual_lastday";
            var series = new StreamWriter(Path.Combine(outDir, "series.csv")); series.WriteLine(head);
            var pop = new StreamWriter(Path.Combine(outDir, "population.csv")); pop.WriteLine("tick,day," + string.Join(",", typesUsed.Select(t => names[t])));
            StreamWriter evoW = null, poolW = null, typeW = null;
            if (preset != null) { evoW = new StreamWriter(Path.Combine(outDir, "evo.csv")); evoW.WriteLine("tick,day,n_type,mean_specialist,min_specialist,max_specialist,mean_crowd_sense,min_crowd_sense,max_crowd_sense,clones_alive,top_clone_share_permille,top_clone,n_lineage1,n_lineage2,mutations_cum,births_type_cum"); }
            int[] poolSubs = { S.O2, S.CO2, S.Water, S.Glucose, S.AminoAcid, S.FattyAcid, S.Lactate, S.Urea, S.Mineral };
            if (pools) { poolW = new StreamWriter(Path.Combine(outDir, "pools.csv")); poolW.WriteLine("tick,day,comp,pool,volume,cells,crowding,morphogen," + string.Join(",", poolSubs.Select(s => S.Names[s] + "_conc"))); }
            if (types) { typeW = new StreamWriter(Path.Combine(outDir, "types.csv")); typeW.WriteLine("tick,day,type,n,mean_atp,mean_glucose,mean_o2,mean_amino,mean_fatty,mean_body_aa,mean_body_fa,mean_damage,mean_age_ticks,rule_counts"); }
            var ring = new Queue<string>();
            long Conc(int pool, int s) => pool < 0 || w.PoolVol[pool] <= 0 ? 0 : w.PoolAmt[pool * World.PS + s] * 1000 / w.PoolVol[pool];

            string Row()
            {
                long water = 0, gly = 0, fat = 0, path = 0, pfa = 0, paa = 0, purea = 0;
                for (int p = 0; p < w.NP; p++)
                {
                    int b = p * World.PS;
                    water += w.PoolAmt[b + S.Water]; gly += w.PoolAmt[b + S.Glycogen]; fat += w.PoolAmt[b + S.StoredFat]; path += w.Pathogen[p];
                    if (p % 3 != 2) { pfa += w.PoolAmt[b + S.FattyAcid]; paa += w.PoolAmt[b + S.AminoAcid]; purea += w.PoolAmt[b + S.Urea]; }
                }
                int fixtureAlive = 0, oldestBorn = int.MaxValue, maxGen = 0; long sumGen = 0;
                for (int i = 0; i < w.High; i++)
                {
                    if (w.CAlive[i] == 0) continue;
                    int b = i * World.CS; water += w.Inv[b + S.Water]; gly += w.Inv[b + S.Glycogen]; fat += w.Inv[b + S.StoredFat];
                    if (w.CBornTick[i] < 0) fixtureAlive++; else if (w.CBornTick[i] < oldestBorn) oldestBorn = w.CBornTick[i];
                    if (gen[i] > maxGen) maxGen = gen[i]; sumGen += gen[i];
                }
                var L = w.Ledger;
                long births = 0, deaths = 0; for (int t = 0; t < nT; t++) { births += L.Births[t] + L.BurstBirths[t]; deaths += L.DeathsOf(t); }
                var sb = new StringBuilder();
                sb.Append(w.Tick).Append(',').Append(Day(w.Tick)).Append(',').Append(w.Live).Append(',').Append(w.OrganismDead ? 1 : 0).Append(',').Append(births).Append(',').Append(deaths);
                for (int c = 1; c < CauseInfo.Count; c++) sb.Append(',').Append(L.DeathsBy((Cause)c));
                sb.Append(',').Append(Conc(pa, S.Glucose)).Append(',').Append(Conc(pa, S.FattyAcid)).Append(',').Append(Conc(pa, S.AminoAcid)).Append(',').Append(Conc(pa, S.O2))
                  .Append(',').Append(Conc(pv, S.Urea)).Append(',').Append(Conc(pv, S.Lactate));
                sb.Append(',').Append(water).Append(',').Append(gly).Append(',').Append(fat).Append(',').Append(pfa).Append(',').Append(paa).Append(',').Append(purea).Append(',').Append(path);
                sb.Append(',').Append(w.BreathWorkPrev).Append(',').Append(w.PumpWorkPrev).Append(',').Append(w.CardiacOutput);
                sb.Append(',').Append(fixtureAlive).Append(',').Append(oldestBorn == int.MaxValue ? "" : ((w.Tick - oldestBorn) / 1440.0).ToString("F1", inv));
                sb.Append(',').Append(maxGen).Append(',').Append(w.Live > 0 ? sumGen * 100 / w.Live : 0).Append(',').Append(maxGenEver).Append(',').Append(mutations);
                sb.Append(',').Append(L.ExtOf(Iface.Maternal, S.Glucose)).Append(',').Append(L.ExtOf(Iface.Maternal, S.O2)).Append(',').Append(L.ExtOf(Iface.Maternal, S.AminoAcid)).Append(',').Append(L.ExtOf(Iface.Maternal, S.FattyAcid))
                  .Append(',').Append(pmat >= 0 ? w.PoolAmt[pmat * World.PS + S.Glucose] : 0)
                  .Append(',').Append(L.ExtOf(Iface.GutLumen, S.Glucose)).Append(',').Append(L.ExtOf(Iface.GutLumen, S.FattyAcid)).Append(',').Append(L.ExtOf(Iface.GutLumen, S.AminoAcid)).Append(',').Append(-L.ExtOf(Iface.Urine, S.Urea));
                sb.Append(',').Append(w.UmbilicalRateNow).Append(',').Append(w.CountByType[Budget.TVesselLining])
                  .Append(',').Append(w.CapBlocked?.Sum() ?? 0).Append(',').Append(w.SpaceBlocked?.Sum() ?? 0);
                if (sim.Days.Count > 0) { var d = sim.Days[sim.Days.Count - 1]; sb.Append(',').Append(d.Check.Balanced ? 1 : 0).Append(",\"").Append(d.Check.ToString()).Append('"'); } else sb.Append(",,");
                return sb.ToString();
            }

            void Sample()
            {
                pop.Write(w.Tick); pop.Write(','); pop.Write(Day(w.Tick));
                foreach (var t in typesUsed) { pop.Write(','); pop.Write(w.CountByType[t]); }
                pop.WriteLine();
                if (evoW != null)
                {
                    int n = 0; long ss = 0, sc2 = 0; int smin = int.MaxValue, smax = -1, cmin = int.MaxValue, cmax = -1, n1 = 0, n2 = 0;
                    var cl = new SortedDictionary<int, int>();
                    for (int i = 0; i < w.High; i++)
                    {
                        if (w.CAlive[i] == 0 || w.CType[i] != applied.Type) continue;
                        n++; int s = w.CGene[i * Gene.Count + Gene.Specialist], c = w.CGene[i * Gene.Count + Gene.CrowdSense];
                        ss += s; sc2 += c; smin = Math.Min(smin, s); smax = Math.Max(smax, s); cmin = Math.Min(cmin, c); cmax = Math.Max(cmax, c);
                        if (w.CLineage[i] == 1) n1++; else if (w.CLineage[i] == 2) n2++;
                        cl.TryGetValue(w.CClone[i], out var k); cl[w.CClone[i]] = k + 1;
                    }
                    int top = -1, topN = 0; foreach (var kv in cl) if (kv.Value > topN) { top = kv.Key; topN = kv.Value; }
                    long bt = w.Ledger.Births[applied.Type] + w.Ledger.BurstBirths[applied.Type];
                    evoW.WriteLine(string.Join(",", w.Tick, Day(w.Tick), n, n > 0 ? ss / n : 0, n > 0 ? smin : 0, n > 0 ? smax : 0, n > 0 ? sc2 / n : 0, n > 0 ? cmin : 0, n > 0 ? cmax : 0, cl.Count, n > 0 ? topN * 1000 / n : 0, top, n1, n2, mutations, bt));
                }
                if (poolW != null)
                {
                    var cells = new int[w.NP]; for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0) cells[w.CPool[i]]++;
                    for (int p = 0; p < w.NP; p++)
                    {
                        if (w.PoolVol[p] <= 0) continue;
                        poolW.Write($"{w.Tick},{Day(w.Tick)},{w.Comps[p / 3].Name},{(p % 3 == 0 ? "blood" : p % 3 == 1 ? "tissue" : "exterior")},{w.PoolVol[p]},{cells[p]},{w.PoolSig[p * World.NSig + Sig.Crowding]},{w.PoolSig[p * World.NSig + Sig.Morphogen]}");
                        foreach (var s in poolSubs) { poolW.Write(','); poolW.Write(Conc(p, s)); }
                        poolW.WriteLine();
                    }
                }
                if (typeW != null)
                {
                    foreach (var t in typesUsed)
                    {
                        if (w.CountByType[t] == 0) continue;
                        long n = 0, atp = 0, glu = 0, o2 = 0, aa = 0, fa = 0, baa = 0, bfa = 0, dmg = 0, age = 0;
                        var rc = new SortedDictionary<string, int>();
                        for (int i = 0; i < w.High; i++)
                        {
                            if (w.CAlive[i] == 0 || w.CType[i] != t) continue;
                            int b = i * World.CS; n++;
                            atp += w.Inv[b + S.ATP]; glu += w.Inv[b + S.Glucose]; o2 += w.Inv[b + S.O2]; aa += w.Inv[b + S.AminoAcid]; fa += w.Inv[b + S.FattyAcid];
                            baa += w.Inv[b + S.BodyAA]; bfa += w.Inv[b + S.BodyFA]; dmg += w.CDamage[i]; age += w.CAge[i];
                            string r = obs.LastTick[i] > w.Tick - sample && obs.LastRule[i] >= 0 ? reg.Rules.Get(obs.LastRule[i]).Name : "none";
                            rc.TryGetValue(r, out var k); rc[r] = k + 1;
                        }
                        typeW.WriteLine($"{w.Tick},{Day(w.Tick)},{names[t]},{n},{atp / n},{glu / n},{o2 / n},{aa / n},{fa / n},{baa / n},{bfa / n},{dmg / n},{age / n},\"{string.Join(" ", rc.Select(kv => kv.Key + "=" + kv.Value))}\"");
                    }
                }
            }

            var sw = Stopwatch.StartNew();
            int endTick = days * Budget.TicksPerDay; bool stoppedWall = false;
            series.WriteLine(Row()); Sample();
            // LC18 significant events (streamed to events.csv): birth, an organ type gone or back, the first cap or space block,
            // scenario challenges (injury, infection, removal), organism death.
            var evW = new StreamWriter(Path.Combine(outDir, "events.csv")); evW.WriteLine("tick,day,event,detail");
            var present = new bool[nT]; for (int t = 0; t < nT; t++) present[t] = w.CountByType[t] > 0;
            bool wasCord = w.CordOpen; long capB = w.CapBlocked?.Sum() ?? 0; bool sigSeen = false, wasDead = w.OrganismDead;
            void Ev(string kind, string detail) { evW.WriteLine($"{w.Tick},{Day(w.Tick)},{kind},\"{detail}\""); if (kind != "organ_formed") sigSeen = true; }
            while (w.Tick < endTick)
            {
                sim.StepTick();
                foreach (var e in obs.Events)
                {
                    switch (e.Kind)
                    {
                        case ObsKind.Birth: case ObsKind.BurstBirth: gen[e.Slot] = gen[e.OtherSlot] + 1; if (gen[e.Slot] > maxGenEver) maxGenEver = gen[e.Slot]; break;
                        case ObsKind.Mutation: mutations++; break;
                        case ObsKind.Differentiation:
                            var key = (e.A, e.B); diff[key] = diff.TryGetValue(key, out var v) ? (v.n + 1, v.first) : (1, w.Tick); break;
                    }
                    if (e.Kind != ObsKind.Death && e.Type >= 0 && e.Type < nT && firstSeen[e.Type] < 0) firstSeen[e.Type] = w.Tick;
                }
                obs.ClearEvents();
                foreach (var e in sc.Events)
                    if ((e.Kind == EvKind.Injury || e.Kind == EvKind.Pathogen || e.Kind == EvKind.Removal) && e.FiresAt(w.Tick - 1, 0)) Ev("challenge_" + e.Kind, "comp " + e.Comp);
                if (wasCord && !w.CordOpen) { Ev("birth", "live " + w.Live); wasCord = false; }
                for (int t = 0; t < nT; t++)
                {
                    bool now = w.CountByType[t] > 0;
                    if (now != present[t] && (w.Tick % 60 == 0)) { Ev(now ? (w.Ledger.DeathsOf(t) > 0 ? "organ_back" : "organ_formed") : "organ_lost", names[t]); present[t] = now; }
                }
                long cb2 = w.CapBlocked?.Sum() ?? 0;
                if (capB == 0 && cb2 > 0) Ev("cap_blocked", "first"); capB = cb2;
                if (!wasDead && w.OrganismDead) { Ev("organism_death", w.DeathCause); wasDead = true; }
                if (w.Tick % Budget.TicksPerDay == 0 && saveDays.Contains(w.Tick / Budget.TicksPerDay))
                { File.WriteAllBytes(Path.Combine(outDir, $"ckpt-d{w.Tick / Budget.TicksPerDay}.bin"), Checkpoint.Save(w)); Ev("checkpoint", $"ckpt-d{w.Tick / Budget.TicksPerDay}.bin"); }
                if (until == "event" && sigSeen && w.Tick % Budget.TicksPerDay == 0) break;
                if (w.Tick % 60 == 0) { ring.Enqueue(Row()); while (ring.Count > ringHours) ring.Dequeue(); }
                if (w.Tick % sample == 0) { series.WriteLine(Row()); Sample(); }
                if (w.Tick % (Budget.TicksPerDay * 365) == 0) { series.Flush(); pop.Flush(); evoW?.Flush(); Console.WriteLine($"[{outDir}] day {w.Tick / 1440} live {w.Live} wall {sw.Elapsed.TotalMinutes:F1} min"); }
                if (w.OrganismDead && w.Tick % Budget.TicksPerDay == 0) break;
                if (maxWallMin > 0 && sw.Elapsed.TotalMinutes > maxWallMin && w.Tick % Budget.TicksPerDay == 0) { stoppedWall = true; break; }
            }
            if (w.Tick % sample != 0) { series.WriteLine(Row()); Sample(); }
            evW.Close(); series.Close(); pop.Close(); evoW?.Close(); poolW?.Close(); typeW?.Close();
            if (w.OrganismDead) File.WriteAllText(Path.Combine(outDir, "failure.csv"), head + "\n" + string.Join("\n", ring) + "\n");
            if (diff.Count > 0) File.WriteAllText(Path.Combine(outDir, "differentiation.csv"), "from,to,count,first_tick,first_day\n" + string.Concat(diff.Select(kv => $"{names[kv.Key.Item1]},{names[kv.Key.Item2]},{kv.Value.n},{kv.Value.first},{Day(kv.Value.first)}\n")));
            File.WriteAllText(Path.Combine(outDir, "milestones.csv"), "type,first_present_tick,first_present_day,count_start,count_end,births,deaths\n" +
                string.Concat(typesUsed.Where(t => firstSeen[t] >= 0).OrderBy(t => firstSeen[t]).Select(t => $"{names[t]},{firstSeen[t]},{Day(firstSeen[t])},{w.Ledger.Count0[t]},{w.CountByType[t]},{w.Ledger.Births[t] + w.Ledger.BurstBirths[t]},{w.Ledger.DeathsOf(t)}\n")));

            int unbalanced = sim.Days.Count(d => !d.Check.Balanced);
            var su = new StringBuilder();
            su.AppendLine($"source_commit: {Program.Opt(o, "commit", "not recorded (pass --commit)")}");
            su.AppendLine($"fixture: {fixture}   scenario: {scen} ({sc.Name})   seed: {seed}   evo: {evo}{(somatic > 0 ? $"   somatic: {somatic} permille per division (crowd_sense)" : "")}{(preset?.Evo != null ? $" (mut {preset.Evo.MutPermille} permille, step {preset.Evo.MutStep}, genes {string.Join("+", preset.Evo.MutGenes.Select(g => Gene.Names[g]))}, type {preset.Evo.TypeName})" : "")}");
            su.AppendLine($"requested_days: {days}   simulated_days: {w.Tick / 1440.0:F2}   stopped_by_wall_limit: {stoppedWall}   runtime_s: {sw.Elapsed.TotalSeconds:F1}");
            su.AppendLine($"organism: {(w.OrganismDead ? $"DEAD at tick {w.DeathTick} (day {w.DeathTick / 1440.0:F2}): {w.DeathCause}" : "alive")}");
            su.AppendLine($"live_cells_end: {w.Live}   max_generation_ever: {maxGenEver}   mutations: {mutations}");
            var firstBad = sim.Days.FirstOrDefault(d => !d.Check.Balanced);
            su.AppendLine($"ledger: {sim.Days.Count} day ends checked, {unbalanced} unbalanced{(unbalanced > 0 ? ", first: day " + firstBad.Day + " " + firstBad.Check : "")}");
            long tb = 0, td = 0;
            su.AppendLine("type                   start    end   births   deaths by cause");
            foreach (var t in typesUsed)
            {
                long b = w.Ledger.Births[t] + w.Ledger.BurstBirths[t]; int dsum = w.Ledger.DeathsOf(t); tb += b; td += dsum;
                if (w.Ledger.Count0[t] == 0 && w.CountByType[t] == 0 && b == 0) continue;
                var dc = string.Concat(Enumerable.Range(1, CauseInfo.Count - 1).Where(c => w.Ledger.Deaths[t * CauseInfo.Count + c] > 0).Select(c => $"{CauseInfo.Names[c]}={w.Ledger.Deaths[t * CauseInfo.Count + c]} "));
                string blk = (w.CapBlocked != null && w.CapBlocked[t] > 0 ? $"  [cap-blocked {w.CapBlocked[t]}]" : "") + (w.SpaceBlocked != null && w.SpaceBlocked[t] > 0 ? $"  [space-blocked {w.SpaceBlocked[t]}]" : "");
                su.AppendLine($"{names[t],-20} {w.Ledger.Count0[t],7} {w.CountByType[t],6} {b,8}   {dc}{blk}");
            }
            su.AppendLine($"total_births: {tb}   total_deaths: {td}");
            File.WriteAllText(Path.Combine(outDir, "summary.txt"), su.ToString());
            Console.Write(su.ToString());
            return unbalanced == 0 ? Program.ExitOk : Program.ExitFail;
        }
    }
}
