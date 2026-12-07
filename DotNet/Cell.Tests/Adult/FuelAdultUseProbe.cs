using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Explicit diagnostic (fix agent G): glucose and lactate used per cell type and compartment in a window of an
    /// adult scenario (env FU_SCEN 2, FU_FROM 2600, FU_TO 3000, FU_SEED 1, FU_REMOVE type removed at tick 60). Use = the sum of each cell's per-tick decreases
    /// of its glucose (or lactate) slot (one action per tick, so a decrease is a burn, a give or a conversion).
    /// Writes out/cell/adult/fueladult-use.txt.</summary>
    public class FuelAdultUseProbe
    {
        static int Env(string n, int d) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        [Test, Explicit]
        public void Use()
        {
            int scen = Env("FU_SCEN", 2), from = Env("FU_FROM", 2600), to = Env("FU_TO", 3000); ulong seed = (ulong)Env("FU_SEED", 1);
            var w = AdultFixture.BuildAdult(seed);
            var sb0 = AdultWorld.Scenario(scen); int rm = Env("FU_REMOVE", 0); if (rm > 0) sb0.Removal(60, rm);
            var sim = new Simulation(w, sb0);
            int art = w.BloodPool(Budget.CArterial); long g0 = AdultWorld.Conc(w, art, S.Glucose);
            var trace = new StringBuilder();
            for (int t = 1; t <= from; t++) { sim.StepTick(); if (t % 120 == 0) trace.Append($" {t}:{AdultWorld.Conc(w, art, S.Glucose) * 100 / g0}%"); }
            int nt = 20, nc = w.NC;
            var glu = new long[nt * nc]; var lac = new long[nt * nc];
            var pg = new int[w.Cap]; var pl = new int[w.Cap];
            for (int t = from; t < to && !w.OrganismDead; t++)
            {
                for (int c = 0; c < w.High; c++) { pg[c] = w.CellSlot(c, S.Glucose); pl[c] = w.CellSlot(c, S.Lactate); }
                sim.StepTick();
                for (int c = 0; c < w.High; c++)
                {
                    if (!w.IsAlive(c)) continue;
                    int k = w.CType[c] * nc + w.CPool[c] / 3;
                    int dg = pg[c] - w.CellSlot(c, S.Glucose); if (dg > 0) glu[k] += dg;
                    int dl = pl[c] - w.CellSlot(c, S.Lactate); if (dl > 0) lac[k] += dl;
                }
            }
            var sb = new StringBuilder();
            sb.AppendLine($"removed type {rm}; arterial glucose % of day 0 every 120 ticks:{trace}");
            sb.AppendLine($"scen {scen} seed {seed} ticks {from}-{to}: per tick glucose / lactate used, by type and compartment");
            int n = Math.Max(1, to - from);
            for (int ty = 1; ty < nt; ty++)
                for (int c = 0; c < nc; c++)
                {
                    long g = glu[ty * nc + c] / n, l = lac[ty * nc + c] / n;
                    if (g > 0 || l > 0) sb.AppendLine($"  {Registry.Default.TypeById[ty].Name,-14} {w.Comps[c].Name,-9} glu {g,5} lac {l,5}");
                }
            Directory.CreateDirectory(AdultProbe.OutDir);
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, "fueladult-use.txt"), sb.ToString());
        }
    }
}
