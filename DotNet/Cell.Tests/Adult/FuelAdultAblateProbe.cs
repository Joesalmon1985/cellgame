using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Tests.Fuel;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Explicit diagnostic (fix agent G): the fuel organs' removal rows on the adult. For each of fat cell (S02), liver
    /// cell (S02), gut lining (S01) and beta cell (S01), and a control, removes every cell of the type at tick 60 and logs every
    /// FAB_STEP ticks (60) arterial glucose %, body water %, venous urea %, max Insulin, total glycogen and stored fat, live
    /// cells; then the organism's fate and need deaths by type. Env FAB_DAYS (6), FAB_SEED (1).
    /// Writes out/cell/adult/fueladult-ablate.txt.</summary>
    public class FuelAdultAblateProbe
    {
        static int Env(string n, int d) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        static string Heart(World w, int ht)
        {
            long a = 0, g = 0, f = 0, l = 0, o = 0; int n = 0;
            for (int c = 0; c < w.High; c++) if (w.IsAlive(c) && w.CType[c] == Budget.THeartMuscle) { n++; a += w.CellSlot(c, S.ATP); g += w.CellSlot(c, S.Glucose); f += w.CellSlot(c, S.FattyAcid); l += w.CellSlot(c, S.Lactate); o += w.CellSlot(c, S.O2); }
            n = Math.Max(1, n);
            return $"{a / n} {g / n} {f / n} {l / n} {o / n}  {AdultWorld.Conc(w, ht, S.Glucose)} {AdultWorld.Conc(w, ht, S.FattyAcid)} {AdultWorld.Conc(w, ht, S.Lactate)}";
        }

        [Test, Explicit]
        public void Ablate()
        {
            int days = Env("FAB_DAYS", 6), step = Env("FAB_STEP", 60); ulong seed = (ulong)Env("FAB_SEED", 1);
            var sb = new StringBuilder();
            var rows = new (string name, int type, int scen)[] { ("control S01", 0, 1), ("control S02", 0, 2), ("fat cell", Budget.TFatCell, 2), ("liver cell", Budget.TLiverCell, 2), ("gut lining", Budget.TGutLining, 1), ("beta cell", Budget.TBetaCell, 1) };
            foreach (var row in rows)
            {
                var w = AdultFixture.BuildAdult(seed);
                var scb = AdultWorld.Scenario(row.scen); if (row.type > 0) scb.Removal(60, row.type);
                var sim = new Simulation(w, scb);
                int art = w.BloodPool(Budget.CArterial), ven = w.BloodPool(Budget.CVenous);
                long g0 = AdultWorld.Conc(w, art, S.Glucose), u0 = Math.Max(1, AdultWorld.Conc(w, ven, S.Urea)), w0 = AdultWorld.BodyWater(w);
                sb.AppendLine($"== {row.name} (S0{row.scen}), seed {seed}");
                sb.AppendLine(" tick  glu%  water%  urea%  insMax  glycogen  storedFat   live | heart: atp glu fa lac o2 (cell mean), tissue glu fa lac conc");
                int ht = w.TissuePool(Budget.CHeart);
                int crit = -1;
                for (int t = 1; t <= days * Budget.TicksPerDay && !w.OrganismDead; t++)
                {
                    sim.StepTick();
                    long gp = AdultWorld.Conc(w, art, S.Glucose) * 100 / g0;
                    if (crit < 0 && t > 60 && gp < 25) crit = t;
                    if (t % step == 0)
                    {
                        int ins = 0; for (int p = 0; p < w.NP; p++) ins = Math.Max(ins, w.Signal(p, Sig.Insulin));
                        sb.AppendLine($"{t,5} {gp,5} {AdultWorld.BodyWater(w) * 100 / w0,6} {AdultWorld.Conc(w, ven, S.Urea) * 100 / u0,6} {ins,7} {FuelFixture.Glycogen(w),9} {FuelFixture.StoredFat(w),10} {w.Live,6} | {Heart(w, ht)}");
                    }
                }
                sb.AppendLine($"first glucose < 25 % after removal: {crit}; organism {(w.OrganismDead ? "DEAD tick " + w.DeathTick + " " + w.DeathCause : "alive")}");
                for (int ty = 1; ty <= 19; ty++)
                {
                    var line = new StringBuilder();
                    for (int c = 1; c <= 6; c++) { long d = w.Ledger.Deaths[ty * CauseInfo.Count + c]; if (d > 0) line.Append($" {CauseInfo.Names[c]}:{d}"); }
                    if (line.Length > 0) sb.AppendLine($"  {Registry.Default.TypeById[ty].Name,-14}{line}");
                }
            }
            Directory.CreateDirectory(AdultProbe.OutDir);
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, "fueladult-ablate.txt"), sb.ToString());
        }
    }
}
