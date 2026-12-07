using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Scenarios;
using Cell.Tests.Defense;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Explicit diagnostic: kidney tissue O2, Epo and red cells in loop D's bleed fixture (writes out/cell/adult/epo-defense-SEED.txt).</summary>
    public class AdultEpoProbe
    {
        [Test, Explicit]
        public void DefenseBleedEpo()
        {
            ulong seed = ulong.Parse(Environment.GetEnvironmentVariable("ADULT_PROBE_SEED") ?? "1");
            var w = DefenseFixture.Build(seed);
            var sim = new Simulation(w, DefenseFixture.Scenario(new S05Bleeding()));
            int kt = w.TissuePool(Budget.CKidney), kb = w.BloodPool(Budget.CKidney), mt = w.TissuePool(Budget.CMarrow);
            var sb = new StringBuilder();
            sb.AppendLine($"red0 {w.CountByType[Budget.TRedCell]}");
            long minO2 = long.MaxValue, maxO2 = 0; int epoTicks = 0;
            for (int t = 1; t <= 11 * Budget.TicksPerDay; t++)
            {
                sim.StepTick();
                long o2 = w.Amount(kt, S.O2) * 1000 / Math.Max(1, w.PoolVol[kt]);
                minO2 = Math.Min(minO2, o2); maxO2 = Math.Max(maxO2, o2); if (w.Signal(kb, Sig.Epo) > 0) epoTicks++;
                if (t % 240 == 0)
                {
                    sb.AppendLine($"t {t} red {w.CountByType[Budget.TRedCell]} prog {w.CountByType[Budget.TProgenitor]} kidneyO2conc min {minO2} max {maxO2} epoTicks {epoTicks} epoMarrow {w.Signal(mt, Sig.Epo)}");
                    minO2 = long.MaxValue; maxO2 = 0; epoTicks = 0;
                }
            }
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"epo-defense-{seed}.txt"), sb.ToString());
        }
    }
}
