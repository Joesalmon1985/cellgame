using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>cell-run evo: somatic-evolution experiments on one tissue of the adult (default: gut lining).
    /// Two founder lineages: A (reference genes) and B (genes from --gene, reference when absent). B starts as --frac permille of
    /// the target type's cells, or exactly --mutants cells. Mode M1 (no mutation) unless --mut gives a mutation rate (M2).
    /// Nothing selects winners: lineage counts change only by the cells' own divisions and deaths.</summary>
    static class Evo
    {
        sealed class Row { public int Tick; public int[] N = new int[2]; public long[] Births = new long[2], Deaths = new long[2], SpecDone = new long[2], SpecSkip = new long[2]; public int[] MeanGene = new int[Gene.Count * 2]; public long ArtGlucose, ArtAmino, ArtFatty, BodyWater, StoredFat, HeartFA, HeartATP; public int HeartN; public int Live; public bool Dead; }

        sealed class Result
        {
            public ulong Seed; public List<Row> Rows = new List<Row>(); public bool Dead; public int DeathTick = -1; public string DeathCause;
            public int B0, N0, FixTick = -1, LossTick = -1; public long CapBlocked; public int Clones; public long[] DeathsByCause = new long[2 * CauseInfo.Count]; public int[] HeartDeaths = new int[CauseInfo.Count];
            public List<Clone> CloneTable;
        }

        public static int Cmd(Dictionary<string, string> o)
        {
            string exp = Program.Opt(o, "exp", "custom");
            string typeName = Program.Opt(o, "type", "GutLining");
            int days = Program.OptI(o, "days", 30);
            string scen = Program.Opt(o, "scenario", "1");
            var seeds = ParseSeeds(Program.Opt(o, "seeds", "1-10"));
            int frac = Program.OptI(o, "frac", 500), mutants = Program.OptI(o, "mutants", 0);
            int mut = Program.OptI(o, "mut", 0), step = Program.OptI(o, "mutstep", 100);
            var genesB = ParseGenes(Program.Opt(o, "gene", ""));
            var mutGenes = Program.Opt(o, "mutgenes", "specialist,crowd_sense").Split(',').Select(n => Array.IndexOf(Gene.Names, n.Trim())).Where(g => g >= 0).ToList();
            string outDir = Program.Opt(o, "out", Path.Combine("out", "cell", "evo", exp));
            var reg = Registry.Default;
            int type = Array.FindIndex(reg.TypeById, t => t != null && t.Name == typeName);
            if (type < 0) { Console.Error.WriteLine("no type " + typeName); return 2; }
            var spec = new SortedSet<int>(Program.Opt(o, "spec", "230,231,232,233").Split(',').Select(s => int.Parse(s, CultureInfo.InvariantCulture)));

            var results = new Result[seeds.Count];
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Parallel.For(0, seeds.Count, k =>
            {
                ulong seed = seeds[k];
                var sim = Setup.Make(reg, "adult", scen, seed, out _, out _);
                var w = sim.W;
                var cfg = new EvoConfig { Mode = mut > 0 ? EvoMode.M2 : EvoMode.M1, SpecialistRules = spec, MutPermille = mut, MutStep = step, Seed = seed };
                cfg.MutableTypes.Add(type); foreach (var g in mutGenes) cfg.MutableGenes.Add(g);
                w.EnableEvo(cfg);
                var r = new Result { Seed = seed };
                // founder assignment: a seeded shuffle of the target type's cells (separate generator; the world's is untouched)
                var cells = new List<int>(); for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == type) cells.Add(i);
                var rng = Rng.Create(seed * 7919UL + 17UL);
                for (int i = cells.Count - 1; i > 0; i--) { int j = rng.NextInt(i + 1); (cells[i], cells[j]) = (cells[j], cells[i]); }
                int nb = mutants > 0 ? Math.Min(mutants, cells.Count) : cells.Count * frac / 1000;
                var refG = new int[Gene.Count]; for (int g = 0; g < Gene.Count; g++) refG[g] = 1000;
                var gB = (int[])refG.Clone(); foreach (var kv in genesB) gB[kv.Key] = kv.Value;
                for (int c = 0; c < cells.Count; c++) w.SetCellStrategy(cells[c], c < nb ? 2 : 1, c < nb ? gB : refG);   // lineage 0 = untracked cells
                r.B0 = nb; r.N0 = cells.Count;
                int art = 3 * w.ArterialLocal;
                int heart = Array.FindIndex(reg.TypeById, t => t != null && t.Name == "HeartMuscle");
                void Sample()
                {
                    var row = new Row { Tick = w.Tick, Live = w.Live, Dead = w.OrganismDead };
                    var sum = new long[Gene.Count * 2];
                    for (int i = 0; i < w.High; i++)
                    {
                        if (!w.IsAlive(i) || w.CType[i] != type) continue;
                        int l = w.CLineage[i] - 1; if (l < 0) continue; row.N[l]++;
                        for (int g = 0; g < Gene.Count; g++) sum[l * Gene.Count + g] += w.CGene[i * Gene.Count + g];
                    }
                    for (int l = 0; l < 2; l++)
                    {
                        row.Births[l] = w.LinBirths[l + 1]; row.SpecDone[l] = w.LinSpecDone[l + 1]; row.SpecSkip[l] = w.LinSpecSkipped[l + 1];
                        long d = 0; for (int c = 0; c < CauseInfo.Count; c++) d += w.LinDeaths[(l + 1) * CauseInfo.Count + c]; row.Deaths[l] = d;
                        for (int g = 0; g < Gene.Count; g++) row.MeanGene[l * Gene.Count + g] = row.N[l] > 0 ? (int)(sum[l * Gene.Count + g] / row.N[l]) : 0;
                    }
                    row.ArtGlucose = w.Amount(art, S.Glucose); row.ArtAmino = w.Amount(art, S.AminoAcid); row.ArtFatty = w.Amount(art, S.FattyAcid);
                    for (int i = 0; i < w.High; i++)
                    {
                        if (!w.IsAlive(i)) continue;
                        row.StoredFat += w.CellSlot(i, S.StoredFat);
                        if (w.CType[i] == heart) { row.HeartN++; row.HeartFA += w.CellSlot(i, S.FattyAcid); row.HeartATP += w.CellSlot(i, S.ATP); }
                    }
                    long water = 0; for (int p = 0; p < w.NP; p++) if (p % 3 != 2) water += w.Amount(p, S.Water); row.BodyWater = water;
                    r.Rows.Add(row);
                    if (r.FixTick < 0 && row.N[0] == 0 && row.N[1] > 0) r.FixTick = w.Tick;
                    if (r.LossTick < 0 && row.N[1] == 0 && row.N[0] > 0) r.LossTick = w.Tick;
                }
                Sample();
                for (int d = 0; d < days && !w.OrganismDead; d++)
                    for (int h = 0; h < 24; h++) { for (int m = 0; m < 60; m++) sim.StepTick(); Sample(); }
                r.Dead = w.OrganismDead; r.DeathTick = w.DeathTick; r.DeathCause = w.DeathCause;
                r.CapBlocked = w.CapBlocked.Sum();
                if (heart >= 0) for (int c = 0; c < CauseInfo.Count; c++) r.HeartDeaths[c] = w.Ledger.Deaths[heart * CauseInfo.Count + c]; r.Clones = w.Clones.Count; r.CloneTable = new List<Clone>(w.Clones);
                for (int l = 0; l < 2; l++) for (int c = 0; c < CauseInfo.Count; c++) r.DeathsByCause[l * CauseInfo.Count + c] = w.LinDeaths[(l + 1) * CauseInfo.Count + c];
                results[k] = r;
            });
            Directory.CreateDirectory(outDir);
            Write(outDir, exp, typeName, results, genesB, mutants, frac, mut, step, days, scen, sw.Elapsed.TotalSeconds);
            return 0;
        }

        static void Write(string dir, string exp, string typeName, Result[] rs, Dictionary<int, int> genesB, int mutants, int frac, int mut, int step, int days, string scen, double secs)
        {
            var ts = new StringBuilder("seed,tick,n_A,n_B,births_A,births_B,deaths_A,deaths_B,spec_done_A,spec_done_B,spec_skip_A,spec_skip_B");
            for (int l = 0; l < 2; l++) foreach (var gn in Gene.Names) ts.Append(",mean_").Append(gn).Append(l == 0 ? "_A" : "_B");
            ts.Append(",art_glucose,art_amino,art_fatty,body_water,stored_fat,heart_n,heart_fa,heart_atp,live,organism_dead\n");
            foreach (var r in rs) foreach (var x in r.Rows)
            {
                ts.Append($"{r.Seed},{x.Tick},{x.N[0]},{x.N[1]},{x.Births[0]},{x.Births[1]},{x.Deaths[0]},{x.Deaths[1]},{x.SpecDone[0]},{x.SpecDone[1]},{x.SpecSkip[0]},{x.SpecSkip[1]}");
                foreach (var v in x.MeanGene) ts.Append(',').Append(v);
                ts.Append($",{x.ArtGlucose},{x.ArtAmino},{x.ArtFatty},{x.BodyWater},{x.StoredFat},{x.HeartN},{x.HeartFA},{x.HeartATP},{x.Live},{(x.Dead ? 1 : 0)}\n");
            }
            File.WriteAllText(Path.Combine(dir, "series.csv"), ts.ToString());
            var cl = new StringBuilder("seed,clone,parent,lineage,born_tick," + string.Join(",", Gene.Names) + "\n");
            foreach (var r in rs) foreach (var c in r.CloneTable) cl.Append($"{r.Seed},{c.Id},{c.Parent},{c.Lineage},{c.BornTick},{string.Join(",", c.Genes)}\n");
            File.WriteAllText(Path.Combine(dir, "clones.csv"), cl.ToString());

            var md = new StringBuilder();
            string gdesc = genesB.Count == 0 ? "reference genes (neutral marker)" : string.Join(", ", genesB.Select(kv => Gene.Names[kv.Key] + "=" + kv.Value));
            md.Append($"# {exp}: {typeName}, lineage B = {gdesc}\n\n");
            md.Append($"Adult fixture, scenario {scen}, {days} days, {rs.Length} seeds; B starts as {(mutants > 0 ? mutants + " cells" : frac + " permille")}; mode {(mut > 0 ? $"M2 (mutation {mut} permille per division, step up to {step})" : "M1 (no mutation)")}. Wall {secs:F1} s.\n\n");
            md.Append("Frequency = B cells / all cells of the type. Per-capita births = lineage births / mean lineage count over the run (hourly samples while the type is present). Organism: alive at the end, or the death tick and cause.\n\n");
            md.Append("| Seed | B at start | B freq start -> end | Fixed / lost (tick) | Births per cell A / B | Deaths A / B | Spec. actions per cell-hour A / B | Art. glucose end (% of t0) | Organism | Cap-blocked divisions | Clones |\n|---:|---:|---|---|---|---|---|---:|---|---:|---:|\n");
            int fixedB = 0, lostB = 0, dead = 0; double sumF = 0;
            foreach (var r in rs)
            {
                var last = r.Rows.Last(); var first = r.Rows[0];
                double f0 = Freq(first), f1 = Freq(last);
                double mA = r.Rows.Average(x => (double)x.N[0]), mB = r.Rows.Average(x => (double)x.N[1]);
                string pa = mA > 0 ? (last.Births[0] / mA).ToString("F1", CultureInfo.InvariantCulture) : "-";
                string pb = mB > 0 ? (last.Births[1] / mB).ToString("F1", CultureInfo.InvariantCulture) : "-";
                double hA = r.Rows.Sum(x => (double)x.N[0]), hB = r.Rows.Sum(x => (double)x.N[1]);
                string sa = hA > 0 ? (last.SpecDone[0] / hA).ToString("F1", CultureInfo.InvariantCulture) : "-";
                string sb = hB > 0 ? (last.SpecDone[1] / hB).ToString("F1", CultureInfo.InvariantCulture) : "-";
                string fx = r.FixTick >= 0 ? "B fixed " + r.FixTick : r.LossTick >= 0 ? "B lost " + r.LossTick : "both present";
                long g0 = first.ArtGlucose; string gl = g0 > 0 ? (100.0 * last.ArtGlucose / g0).ToString("F0", CultureInfo.InvariantCulture) : "-";
                md.Append($"| {r.Seed} | {r.B0}/{r.N0} | {f0:F2} -> {f1:F2} | {fx} | {pa} / {pb} | {last.Deaths[0]} / {last.Deaths[1]} | {sa} / {sb} | {gl} | {(r.Dead ? "dead " + r.DeathTick + " (" + r.DeathCause + ")" : "alive")} | {r.CapBlocked} | {r.Clones} |\n");
                if (r.FixTick >= 0) fixedB++; if (r.LossTick >= 0) lostB++; if (r.Dead) dead++; sumF += f1;
            }
            md.Append($"\nSummary: B fixed in {fixedB}, lost in {lostB}, both present in {rs.Length - fixedB - lostB} of {rs.Length} seeds; mean final B frequency {sumF / rs.Length:F2}; organism died in {dead}.\n");
            md.Append("\nDeaths by cause, all seeds: ");
            for (int l = 0; l < 2; l++)
            {
                md.Append(l == 0 ? "A: " : "; B: ");
                for (int c = 1; c < CauseInfo.Count; c++) { long n = rs.Sum(r => r.DeathsByCause[l * CauseInfo.Count + c]); if (n > 0) md.Append(CauseInfo.Names[c]).Append('=').Append(n).Append(' '); }
            }
            md.Append("\n\nHeart muscle deaths by cause, all seeds: ");
            for (int c = 1; c < CauseInfo.Count; c++) { long n = rs.Sum(r => (long)r.HeartDeaths[c]); if (n > 0) md.Append(CauseInfo.Names[c]).Append('=').Append(n).Append(' '); }
            md.Append("\n\nFiles: series.csv (hourly per seed: lineage counts, cumulative births, deaths, specialist actions done and skipped, mean genes, arterial glucose and amino acid, body water), clones.csv (clone table: the family tree at mutation resolution).\n");
            File.WriteAllText(Path.Combine(dir, "summary.md"), md.ToString());
            Console.Write(md.ToString());
        }

        static double Freq(Row x) { int n = x.N[0] + x.N[1]; return n > 0 ? (double)x.N[1] / n : 0; }

        static List<ulong> ParseSeeds(string s)
        {
            var l = new List<ulong>();
            foreach (var part in s.Split(','))
            {
                var ab = part.Split('-');
                ulong a = ulong.Parse(ab[0], CultureInfo.InvariantCulture), b = ab.Length > 1 ? ulong.Parse(ab[1], CultureInfo.InvariantCulture) : a;
                for (ulong x = a; x <= b; x++) l.Add(x);
            }
            return l;
        }

        static Dictionary<int, int> ParseGenes(string s)
        {
            var d = new Dictionary<int, int>();
            foreach (var kv in s.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var p = kv.Split('=');
                int g = Array.IndexOf(Gene.Names, p[0].Trim());
                if (g < 0) throw new ArgumentException("unknown gene " + p[0]);
                d[g] = int.Parse(p[1], CultureInfo.InvariantCulture);
            }
            return d;
        }
    }
}
