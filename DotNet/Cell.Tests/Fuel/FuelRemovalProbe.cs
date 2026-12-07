using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Tests.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Fuel
{
    /// <summary>Iteration aid ([Explicit], not in the suite): removal runs on the fuel fixture, summary per case.</summary>
    public class FuelRemovalProbe
    {
        [Test, Explicit]
        public void CriticalDips()
        {
            var o = new StringBuilder();
            foreach (bool brain in new[] { false, true })
            {
                var r = new FuelRun(2, 6, brainLike: brain);
                o.AppendLine("brain " + brain);
                for (int t = 1; t <= r.Ticks; t++) if (r.Glucose[t] * 4 < r.Glucose[0]) o.AppendLine($"  {t} {r.Glucose[t]} glyc {r.Glycogen[t]} ins {r.LiverInsulin[t]}");
            }
            File.WriteAllText(Path.Combine(Src.SimDir, "..", "..", "out", "cell", "fuel-dips.txt"), o.ToString());
        }

        [Test, Explicit]
        public void KetoWindow()
        {
            var w = FuelFixture.Build(1, out var cl, brainLike: true);
            var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(2).Define(sb);
            var sim = new Simulation(w, sb);
            sim.RunUntil(3000);
            int l = w.LocalOfComp[Budget.CLiver];
            long lac0 = w.Ledger.RecipeNetComp[l * S.Count + S.Lactate], dr0 = cl.Brain.DrawnLactate, bg0 = cl.Brain.BrainGlucose;
            var o = new StringBuilder();
            int lt = w.TissuePool(Budget.CLiver), lb = w.BloodPool(Budget.CLiver), v = w.BloodPool(Budget.CVenous);
            for (int t = 0; t < 240; t++)
            {
                sim.StepTick();
                if (t % 20 == 0)
                {
                    o.Append($"{w.Tick} livT {w.Amount(lt, S.Lactate) * 1000 / w.PoolVol[lt]} livB {w.Amount(lb, S.Lactate) * 1000 / w.PoolVol[lb]} ven {w.Amount(v, S.Lactate) * 1000 / w.PoolVol[v]} cells:");
                    for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == Budget.TLiverCell) o.Append($" {w.CellSlot(i, S.Lactate)}/{w.CellSlot(i, S.FattyAcid)}/{w.CellSlot(i, S.Glycogen)}/{w.CellSlot(i, S.ATP)}");
                    o.AppendLine();
                }
            }
            o.AppendLine($"liver lactate made in 240 ticks {w.Ledger.RecipeNetComp[l * S.Count + S.Lactate] - lac0}; drawn {cl.Brain.DrawnLactate - dr0}; brain glucose {cl.Brain.BrainGlucose - bg0}");
            for (int c = 0; c < w.NC; c++) { long x = w.Ledger.RecipeNetComp[c * S.Count + S.Lactate]; if (x != 0) o.AppendLine($"  local {c} lactate net {x}"); }
            File.WriteAllText(Path.Combine(Src.SimDir, "..", "..", "out", "cell", "fuel-keto.txt"), o.ToString());
        }

        [Test, Explicit]
        public void Removals()
        {
            var o = new StringBuilder("case scen days firstCrit minGluPermille insMaxAfter120 glyc60 glycEnd glycMax needDeaths o2musDemand\n");
            foreach (var (name, scen, days, type) in new[] {
                ("control1", 1, 3, -1), ("beta", 1, 2, Budget.TBetaCell), ("gut", 1, 3, Budget.TGutLining),
                ("control2", 2, 4, -1), ("liver", 2, 4, Budget.TLiverCell), ("fat", 2, 4, Budget.TFatCell) })
            {
                var w = FuelFixture.Build(1, out _);
                var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(scen).Define(sb);
                if (type >= 0) sb.Removal(60, type);
                var sim = new Simulation(w, sb);
                long g0 = FuelFixture.ArterialGlucoseConc(w), minG = long.MaxValue, glyc60 = 0, glycMax = 0; int first = -1, ins = 0;
                for (int t = 0; t < days * Budget.TicksPerDay; t++)
                {
                    sim.StepTick();
                    long g = FuelFixture.ArterialGlucoseConc(w) * 1000 / g0; minG = Math.Min(minG, g);
                    if (first < 0 && g < 250) first = w.Tick;
                    if (w.Tick > 120) ins = Math.Max(ins, FuelFixture.InsulinMax(w));
                    long gl = FuelFixture.Glycogen(w); if (w.Tick == 61) glyc60 = gl; if (w.Tick > 61) glycMax = Math.Max(glycMax, gl);
                }
                o.AppendLine($"{name} {scen} {days} {first} {minG} {ins} {glyc60} {FuelFixture.Glycogen(w)} {glycMax} {FuelFixture.NeedDeaths(w)}");
            }
            foreach (int lvl in new[] { 0, 5 })
            {
                var w = FuelFixture.Build(1, out _);
                var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(1).Define(sb);
                int mt = w.TissuePool(Budget.CMuscle), lt = w.TissuePool(Budget.CLung), l = w.LocalOfComp[Budget.CMuscle];
                var sim = new Simulation(w, sb);
                sim.RunUntil(600);
                long o2a = -w.Ledger.RecipeNetComp[l * S.Count + S.O2];
                w.TestBoundaries.Add(new SignalClamp(mt, Sig.Demand, lvl));
                w.TestBoundaries.Add(new SignalClamp(lt, Sig.NeuralDrive, lvl * 10));
                long br = 0, mw = 0;
                for (int t = 0; t < 60; t++) { sim.StepTick(); br += w.BreathWorkPrev; mw += w.WorkPrev[l]; }
                long o2b = -w.Ledger.RecipeNetComp[l * S.Count + S.O2];
                o.AppendLine($"demand {lvl}: muscle O2 used in 60 ticks {o2b - o2a}; breath work sum {br}; muscle work sum {mw}; lactate muscle tissue {w.Amount(mt, S.Lactate)}");
            }
            File.WriteAllText(Path.Combine(Src.SimDir, "..", "..", "out", "cell", "fuel-removal.txt"), o.ToString());
        }
    }
}
