using System;
using System.IO;
using System.Text;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests.Fuel
{
    /// <summary>Iteration aid, not part of the suite ([Explicit]): writes an hourly trace of the fuel fixture to out/cell/.</summary>
    public class FuelProbe
    {
        [Test, Explicit]
        public void TraceS01() => Trace(1, 3, "fuel-probe-s01.txt");
        [Test, Explicit]
        public void TraceS02() => Trace(2, 7, "fuel-probe-s02.txt");
        [Test, Explicit]
        public void TraceS02Brain() => Trace(2, 7, "fuel-probe-s02-brain.txt", true);
        [Test, Explicit]
        public void TraceS01Brain() => Trace(1, 3, "fuel-probe-s01-brain.txt", true);

        static int CountIn(World w, int type, int comp) { int n = 0; for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == type && w.CPool[i] / 3 == w.LocalOfComp[comp]) n++; return n; }

        static void Trace(int scen, int days, string file, bool brain = false)
        {
            var w = FuelFixture.Build(1, out var cl, brainLike: brain);
            var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(scen).Define(sb);
            var sim = new Simulation(w, sb);
            var o = new StringBuilder();
            int lumen = w.ExteriorPool(Budget.CGut), liverT = w.TissuePool(Budget.CLiver), musT = w.TissuePool(Budget.CMuscle), fatT = w.TissuePool(Budget.CFat);
            o.AppendLine("tick glu_art fa_art aa_art urea_ven lumenG lumenAA lumenFA lumenW insLiver insMus glycL glycM fat counts(fat,gut,mus,liv,beta) needDeaths otherSwitched O2liverT O2musT atpLiv0 atpMus0 lacVen");
            for (int t = 0; t <= days * Budget.TicksPerDay; t++)
            {
                if (t % 60 == 0)
                {
                    int a = w.BloodPool(Budget.CArterial), v = w.BloodPool(Budget.CVenous);
                    long lco2 = 0, lurea = 0, llac = 0, lo2 = long.MaxValue; for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == Budget.TLiverCell) { lco2 = Math.Max(lco2, w.CellSlot(i, S.CO2)); lurea = Math.Max(lurea, w.CellSlot(i, S.Urea)); llac = Math.Max(llac, w.CellSlot(i, S.Lactate)); lo2 = Math.Min(lo2, w.CellSlot(i, S.O2)); }
                    int liv0 = -1, mus0 = -1; for (int i = 0; i < w.High; i++) { if (!w.IsAlive(i)) continue; if (liv0 < 0 && w.CType[i] == Budget.TLiverCell) liv0 = i; if (mus0 < 0 && w.CType[i] == Budget.TSkeletalMuscle) mus0 = i; }
                    o.AppendLine($"{w.Tick} {FuelFixture.ArterialGlucoseConc(w)} {w.Amount(a, S.FattyAcid) * 1000 / w.PoolVol[a]} {w.Amount(a, S.AminoAcid) * 1000 / w.PoolVol[a]} {w.Amount(v, S.Urea) * 1000 / w.PoolVol[v]} " +
                        $"{w.Amount(lumen, S.Glucose)} {w.Amount(lumen, S.AminoAcid)} {w.Amount(lumen, S.FattyAcid)} {w.Amount(lumen, S.Water)} {w.Signal(liverT, Sig.Insulin)} {w.Signal(musT, Sig.Insulin)} " +
                        $"{FuelFixture.CellTotal(w, S.Glycogen, Budget.TLiverCell)} {FuelFixture.CellTotal(w, S.Glycogen, Budget.TSkeletalMuscle)} {FuelFixture.StoredFat(w)} " +
                        $"{w.CountByType[Budget.TFatCell]},{w.CountByType[Budget.TGutLining]},{w.CountByType[Budget.TSkeletalMuscle]},{w.CountByType[Budget.TLiverCell]},{w.CountByType[Budget.TBetaCell]},{w.CountByType[FuelTestBudget.TVesselStandIn]} {FuelFixture.NeedDeaths(w)} {(brain ? cl.Brain.LactateTicks : cl.Other.SwitchedTicks)} " +
                        $"{w.Amount(liverT, S.O2) * 1000 / w.PoolVol[liverT]} {w.Amount(musT, S.O2) * 1000 / w.PoolVol[musT]} {(liv0 >= 0 ? w.CellSlot(liv0, S.ATP) : -1)} {(mus0 >= 0 ? w.CellSlot(mus0, S.ATP) : -1)} {w.Amount(v, S.Lactate) * 1000 / w.PoolVol[v]} L:{lco2}/{lurea}/{llac}/{lo2}");
                }
                if (t == days * Budget.TicksPerDay) break;
                sim.StepTick();
            }
            o.AppendLine("deaths by type x cause:");
            for (int ty = 0; ty < w.CountByType.Length; ty++) for (int c = 0; c < CauseInfo.Count; c++) { int n = w.Ledger.Deaths[ty * CauseInfo.Count + c]; if (n > 0) o.AppendLine($"  type {ty} {CauseInfo.Names[c]} {n}"); }
            o.AppendLine("muscle in Lung alive: " + CountIn(w, Budget.TSkeletalMuscle, Budget.CLung) + " in Muscle " + CountIn(w, Budget.TSkeletalMuscle, Budget.CMuscle));
            o.AppendLine("births: gut " + w.Ledger.Births[Budget.TGutLining]);
            o.AppendLine("ledger: " + w.CheckLedgers());
            if (brain) o.AppendLine($"brain-like drawn: brain/day design {cl.Brain.BrainGlucosePerDay} others glu/day {cl.Brain.GlucosePerDay}; drawn glu {cl.Brain.DrawnGlucose} brain glu {cl.Brain.BrainGlucose} lactate {cl.Brain.DrawnLactate} switched {cl.Brain.SwitchedTicks} fa {cl.Brain.DrawnFatty} aa {cl.Brain.DrawnAmino}");
            else o.AppendLine($"other drawn: glu {cl.Other.DrawnGlucose} fa {cl.Other.DrawnFatty} aa {cl.Other.DrawnAmino} (per day design glu {cl.Other.GlucosePerDay} fa {cl.Other.FattyPerDay} aa {cl.Other.AminoPerDay})");
            int d = Math.Max(1, w.Tick / Budget.TicksPerDay);
            var m = new BudgetModel(Registry.Default);
            foreach (int c in new[] { Budget.CGut, Budget.CLiver, Budget.CMuscle, Budget.CFat, Budget.CPancreas, Budget.CLung })
            {
                int l = w.LocalOfComp[c];
                m.UseByComp.TryGetValue(c, out var des);
                o.AppendLine($"  comp {c}: O2 design {des?[S.O2]} measured/day {-w.Ledger.RecipeNetComp[l * S.Count + S.O2] / d}; urea made/day {w.Ledger.RecipeNetComp[l * S.Count + S.Urea] / d} design {-(des?[S.Urea] ?? 0)}; lactate net made/day {w.Ledger.RecipeNetComp[l * S.Count + S.Lactate] / d}; glucose net made/day {w.Ledger.RecipeNetComp[l * S.Count + S.Glucose] / d}");
            }
            string dir = Path.Combine(Src.SimDir, "..", "..", "out", "cell");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, file), o.ToString());
        }
    }
}
