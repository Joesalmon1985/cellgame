using System.IO;
using System.Text;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests.Embryo
{
    /// <summary>Diagnostics for the embryo (explicit: not part of the suite). Writes out/cell/embryo-probe*.txt.</summary>
    public class EmbryoProbe
    {
        [Test, Explicit("probe")]
        public void ProbeS00() => Probe(0, "embryo-probe.txt", 1);

        [Test, Explicit("probe")]
        public void ProbeS00Cut() => Probe(Budget.TicksPerDay, "embryo-probe-cut.txt", 1);

        static void Probe(int cut, string file, ulong seed)
        {
            var sim = EmbryoWorld.Make(seed, cut);
            var sb = new StringBuilder();
            int days = Budget.S00Days;
            while (sim.W.Tick < days * Budget.TicksPerDay && !(sim.W.OrganismDead && sim.W.Tick % Budget.TicksPerDay == 0))
            {
                sim.StepTick();
                int t = sim.W.Tick;
                if (t <= 300 ? t % 10 == 0 : t % 60 == 0) sb.AppendLine(EmbryoWorld.Line(sim.W));
                if (t % 240 == 0) sb.AppendLine("  deaths so far: " + EmbryoWorld.Deaths(sim.W));
            }
            sb.AppendLine("adult types arisen: " + string.Join(",", EmbryoWorld.AdultTypesArisen(sim.W)));
            sb.AppendLine("deaths: " + EmbryoWorld.Deaths(sim.W));
            sb.AppendLine("organism dead: " + sim.W.OrganismDead + " " + sim.W.DeathCause + " at " + sim.W.DeathTick);
            sb.AppendLine("ledger: " + sim.W.CheckLedgers());
            File.WriteAllText(Path.Combine(EmbryoWorld.OutDir, file), sb.ToString());
        }
    }
}

namespace Cell.Tests.Embryo
{
    public class EmbryoTraceProbe
    {
        [Test, Explicit("probe")]
        public void TraceTrophoblasts()
        {
            var sim = EmbryoWorld.Make(1, 0);
            var sb = new StringBuilder();
            var w = sim.W;
            while (w.Tick < 800)
            {
                sim.StepTick();
                if (w.Tick < 380 || w.Tick % 2 != 0) continue;
                int pe = w.ExteriorPool(Budget.CEmbryoOuter);
                sb.Append($"t={w.Tick} matGlc={w.Amount(pe, S.Glucose)} matAA={w.Amount(pe, S.AminoAcid)} ");
                for (int i = 0; i < w.High; i++)
                    if (w.CAlive[i] != 0 && w.CType[i] == Budget.TTrophoblast)
                        sb.Append($"[{i} a{w.CAge[i]} atp{w.CellSlot(i, S.ATP)} g{w.CellSlot(i, S.Glucose)} o{w.CellSlot(i, S.O2)} aa{w.CellSlot(i, S.AminoAcid)} b{w.BodyPermille(i)} d{w.CDamage[i]}] ");
                sb.AppendLine();
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(EmbryoWorld.OutDir, "embryo-trace.txt"), sb.ToString());
        }
    }
}
