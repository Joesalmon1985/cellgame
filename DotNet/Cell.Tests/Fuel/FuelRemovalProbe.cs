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
        public void C2Summary()
        {
            var o = new StringBuilder();
            foreach (bool brain in new[] { false, true })
            {
                var r = new FuelRun(2, 6, brainLike: brain);
                long g0 = r.Glycogen[0], f0 = r.Fat[0]; int gh = -1, ft = -1, back = -1;
                for (int t = 0; t <= 4 * 1440; t++) { if (gh < 0 && r.Glycogen[t] * 2 <= g0) gh = t; if (ft < 0 && r.Fat[t] * 10 <= f0 * 9) ft = t; }
                for (int t = 4 * 1440; t <= 6 * 1440; t++) if (back < 0 && r.Glycogen[t] * 10 >= g0 * 8) back = t;
                long mn = long.MaxValue; int mt = 0; for (int t = 1; t <= r.Ticks; t++) if (r.Glucose[t] < mn) { mn = r.Glucose[t]; mt = t; }
                int v = r.W.BloodPool(Budget.CVenous);
                o.AppendLine($"brain {brain}: glyc0 {g0} half at {gh}; fat0 {f0} -10% at {ft}; fat fast {r.Fat[1440]} refeed {r.Fat[5760]}; min glucose {mn} at {mt} (day0 {r.Glucose[0]}); glycogen 80% back at {back}, max after refeed {r.Max(r.Glycogen, 5760, r.Ticks)}; needDeaths {FuelFixture.NeedDeaths(r.W)}; liverLactate {r.W.Ledger.RecipeNetComp[r.W.LocalOfComp[Budget.CLiver] * S.Count + S.Lactate]}");
                if (brain) o.AppendLine($"  brain design glucose/day {r.Clamps.Brain.BrainGlucosePerDay}; drawn lactate {r.Clamps.Brain.DrawnLactate}; brain glucose {r.Clamps.Brain.BrainGlucose}; others switched {r.Clamps.Brain.SwitchedTicks}");
                long atp = 0; for (int i = 0; i < r.W.High; i++) if (r.W.IsAlive(i) && r.W.CType[i] == Budget.TLiverCell) atp = System.Math.Max(atp, r.W.CellSlot(i, S.ATP));
                o.AppendLine($"  max liver cell ATP at end {atp}");
            }
            var s1 = new FuelRun(2, 4, brainLike: true);
            long lmax = 0; // venous lactate during fast sampled at the end of day 3
            int vv = s1.W.BloodPool(Budget.CVenous);
            o.AppendLine($"  venous lactate conc at end of day 4 (brain run) {s1.W.Amount(vv, S.Lactate) * 1000 / s1.W.PoolVol[vv]} {lmax}");
            File.WriteAllText(Path.Combine(Src.SimDir, "..", "..", "out", "cell", "fuel-c2.txt"), o.ToString());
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
