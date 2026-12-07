using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Gas
{
    /// <summary>Diagnostics for tuning the gas loop (explicit: not part of the suite). Writes out/cell/gas-probe-*.txt.</summary>
    public class GasProbe
    {
        public static string OutDir
        {
            get { var d = Path.GetFullPath(Path.Combine(Src.SimDir, "..", "..", "out", "cell")); Directory.CreateDirectory(d); return d; }
        }

        public static string Line(World w)
        {
            int pb = w.BloodPool(Budget.CBrain), pbt = w.TissuePool(Budget.CBrain), pl = w.TissuePool(Budget.CLung), ph = w.TissuePool(Budget.CHeart);
            int pv = w.BloodPool(Budget.CVenous), pa = w.BloodPool(Budget.CArterial), plc = w.BloodPool(Budget.CLung);
            long C(int p, int s) => w.PoolVol[p] > 0 ? w.Amount(p, s) * 1000 / w.PoolVol[p] : 0;
            int minNO2 = int.MaxValue, minNAtp = int.MaxValue, maxNCO2 = 0, maxDmg = 0, maxHDmg = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (w.CAlive[i] == 0) continue;
                if (w.CType[i] == Budget.TNeuron && w.CPool[i] == pbt) { minNO2 = Math.Min(minNO2, w.Inv[i * World.CS + S.O2]); minNAtp = Math.Min(minNAtp, w.Inv[i * World.CS + S.ATP]); maxNCO2 = Math.Max(maxNCO2, w.Inv[i * World.CS + S.CO2]); maxDmg = Math.Max(maxDmg, w.CDamage[i]); }
                if (w.CType[i] == Budget.THeartMuscle) maxHDmg = Math.Max(maxHDmg, w.CDamage[i]);
            }
            return $"t={w.Tick} air={w.AirO2Percent} Q={w.CardiacOutput} pump={w.PumpWorkPrev} breath={w.BreathWorkPrev} artO2={GasWorld.ArterialO2(w)} " +
                $"cO2[lungcap={C(plc, S.O2)} art={C(pa, S.O2)} ven={C(pv, S.O2)} braincap={C(pb, S.O2)} brainT={C(pbt, S.O2)} heartT={C(ph, S.O2)} lungT={C(pl, S.O2)}] " +
                $"cCO2[art={C(pa, S.CO2)} ven={C(pv, S.CO2)} braincap={C(pb, S.CO2)} brainT={C(pbt, S.CO2)}] lacBrainT={C(pbt, S.Lactate)} " +
                $"drive[lung={w.Signal(pl, Sig.NeuralDrive)} heart={w.Signal(ph, Sig.NeuralDrive)}] neurons={w.CountByType[Budget.TNeuron]}(b{GasWorld.AliveIn(w, Budget.TNeuron, Budget.CBrain)}h{GasWorld.AliveIn(w, Budget.TNeuron, Budget.CHeart)}l{GasWorld.AliveIn(w, Budget.TNeuron, Budget.CLung)}) minNO2={minNO2} minNAtp={minNAtp} maxNCO2={maxNCO2} maxNDmg={maxDmg} maxHDmg={maxHDmg} " +
                $"glia={w.CountByType[Budget.TGlia]} heart={w.CountByType[Budget.THeartMuscle]} alv={w.CountByType[Budget.TAlveolar]} ves={w.CountByType[Budget.TVesselLining]} br={w.CountByType[GasTestBudget.TBreatherStandIn]} needDeaths={GasWorld.DeathsByNeed(w)}";
        }

        static void Probe(string name, ScenarioBuilder sc, int ticks, int every)
        {
            var w = GasWorld.Build(1, out var cl);
            var sim = new Simulation(w, sc);
            var sb = new StringBuilder();
            long air0 = 0, co20 = 0, taken0 = 0; int t0 = 0;
            sb.AppendLine("designed whole-body O2/tick " + 28573063 / 1440 + "; clamp demand O2/day " + cl.Demand.TotalO2PerDay);
            while (w.Tick < ticks)
            {
                sim.StepTick();
                if (w.Tick % every == 0)
                {
                    long air = w.Ledger.ExtOf(Iface.Air, S.O2), co2 = w.Ledger.ExtOf(Iface.Air, S.CO2);
                    int dt = w.Tick - t0;
                    sb.AppendLine(Line(w) + $" airO2/t={(air - air0) / dt} airCO2/t={(co2 - co20) / dt} clampO2/t={(cl.Demand.O2Taken - taken0) / dt} short={cl.Demand.O2Short}");
                    air0 = air; co20 = co2; taken0 = cl.Demand.O2Taken; t0 = w.Tick;
                }
            }
            sb.AppendLine("ledger " + w.CheckLedgers());
            sb.AppendLine("organism " + (w.OrganismDead ? "dead " + w.DeathTick + " " + w.DeathCause : "alive"));
            for (int t = 0; t < w.CountByType.Length; t++)
            {
                if (w.Ledger.Count0[t] == 0) continue;
                var dc = new StringBuilder();
                for (int c = 1; c < CauseInfo.Count; c++) { int n = w.Ledger.Deaths[t * CauseInfo.Count + c]; if (n > 0) dc.Append(CauseInfo.Names[c]).Append('=').Append(n).Append(' '); }
                sb.AppendLine($"  {w.Reg.TypeById[t].Name} {w.Ledger.Count0[t]} -> {w.CountByType[t]} {dc}");
            }
            sb.AppendLine("ATP made " + w.Ledger.AtpMade + " upkeep " + w.Ledger.AtpUpkeep + " action " + w.Ledger.AtpAction);
            for (int c = 0; c < w.NC; c++)
                sb.AppendLine($"  {w.Comps[c].Name}: recipeO2 {-w.Ledger.RecipeNetComp[c * S.Count + S.O2]} deliv {w.Ledger.CapToTissue[c * S.Count + S.O2]}");
            File.WriteAllText(Path.Combine(OutDir, "gas-probe-" + name + ".txt"), sb.ToString());
        }

        [Test, Explicit]
        public void ProbeStartNeurons()
        {
            var w = GasWorld.Build(1);
            var sb = new StringBuilder();
            for (int k = 0; k < 40; k++)
            {
                w.Step();
                for (int i = 0; i < w.High; i++)
                    if (w.CType[i] == Budget.TNeuron && (w.CAlive[i] != 0 || w.CLastCause[i] != 0))
                        sb.AppendLine($"t={w.Tick} i={i} alive={w.CAlive[i]} pool={w.CPool[i]} atp={w.Inv[i * World.CS + S.ATP]} lac={w.Inv[i * World.CS + S.Lactate]} o2={w.Inv[i * World.CS + S.O2]} dmg={w.CDamage[i]} cause={w.CLastCause[i]} poolLac={w.Amount(w.CPool[i], S.Lactate)}");
            }
            File.WriteAllText(Path.Combine(OutDir, "gas-probe-start.txt"), sb.ToString());
        }

        [Test, Explicit]
        public void ProbeNoRedCells() { var sc = new ScenarioBuilder(); sc.Removal(60, Budget.TRedCell); Probe("noredcells", sc, 1440, 20); }

        [Test, Explicit]
        public void ProbeRest() { var sc = new ScenarioBuilder(); Probe("rest", sc, 1440, 20); }

        [Test, Explicit]
        public void ProbeS04() { var sc = new ScenarioBuilder(); S04LowOxygen.Define(sc, 60, food: false); Probe("s04", sc, 1440, 20); }

        [Test, Explicit]
        public void ProbeS04Zero() { var sc = new ScenarioBuilder(); S04LowOxygen.Define(sc, 0, food: false); Probe("s04zero", sc, 400, 2); }
    }
}

namespace Cell.Tests.Gas
{
    public class GasProbeArterial
    {
        [NUnit.Framework.Test, NUnit.Framework.Explicit]
        public void ProbeArterialNoise()
        {
            var r = new GasLoopTests.Run(1, new Cell.Sim.ScenarioBuilder(), 1440);
            var sb = new System.Text.StringBuilder();
            int below = 0, n = 0; long min = long.MaxValue, max = 0, sum = 0;
            for (int t = 120; t <= r.Ticks; t++) { n++; if (r.ArtO2[t] * 2 < r.ArtO2Day0) below++; min = System.Math.Min(min, r.ArtO2[t]); max = System.Math.Max(max, r.ArtO2[t]); sum += r.ArtO2[t]; }
            sb.AppendLine($"day0 {r.ArtO2Day0} ticks>=120: below50% {below}/{n} min {min} max {max} mean {sum / n}");
            for (int t = 1; t <= 30; t++) sb.Append(r.ArtO2[t]).Append(' ').Append(r.Q[t]).Append(" | ");
            System.IO.File.WriteAllText(System.IO.Path.Combine(GasProbe.OutDir, "gas-probe-arterial.txt"), sb.ToString());
        }
    }
}
