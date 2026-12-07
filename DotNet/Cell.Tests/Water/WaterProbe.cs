using System;
using System.IO;
using System.Text;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests.Water
{
    /// <summary>Diagnostic run of the water fixture (explicit only): writes a per-quarter-day table to out/cell/water-probe.txt.</summary>
    public class WaterProbe
    {
        static long Conc(World w, int comp, int s) { int p = w.TissuePool(comp); return w.Amount(p, s) * 1000 / w.PoolVol[p]; }

        [Test, Explicit]
        public void Probe()
        {
            int days = int.TryParse(Environment.GetEnvironmentVariable("WATER_PROBE_DAYS"), out var d) ? d : 3;
            long o2 = long.TryParse(Environment.GetEnvironmentVariable("WATER_PROBE_O2"), out var o) ? o : WaterFixture.ArterialO2PerVol;
            var w = WaterFixture.Build(1, true, o2);
            var sim = new Simulation(w, null);
            var sb = new StringBuilder();
            long w0 = WaterMeasure.BodyWater(w), u0 = WaterMeasure.VenousUrea(w);
            sb.AppendLine($"water0 {w0} urea0 {u0} otherUrea/day {WaterFixture.OtherUreaPerDay} waterIn/day {WaterFixture.WaterInPerDay}");
            int ki = w.TissuePool(Budget.CKidney), kb = w.BloodPool(Budget.CKidney), mt = w.TissuePool(Budget.CMarrow);
            for (int step = 1; step <= days * 8; step++)
            {
                sim.RunUntil(step * 180);
                var L = w.Ledger;
                sb.Append($"t {w.Tick,5} water% {WaterMeasure.BodyWater(w) * 1000 / w0,5} urea% {WaterMeasure.VenousUrea(w) * 100 / Math.Max(1, u0),5} urineW {WaterMeasure.UrineOut(w, S.Water),10} urineU {WaterMeasure.UrineOut(w, S.Urea),8} urineM {WaterMeasure.UrineOut(w, S.Mineral),6} skinW {WaterMeasure.SurfaceOut(w, S.Water),10}");
                sb.Append($" kidO2 {w.Amount(ki, S.O2) * 1000 / w.PoolVol[ki],6} kidCapW {w.Amount(kb, S.Water) * 1000 / w.PoolVol[kb],8} epoMar {w.Signal(mt, Sig.Epo),4} skT W/O2/G {Conc(w, Budget.CSkin, S.Water)}/{Conc(w, Budget.CSkin, S.O2)}/{Conc(w, Budget.CSkin, S.Glucose)} maT W/O2/AA/FA {Conc(w, Budget.CMarrow, S.Water)}/{Conc(w, Budget.CMarrow, S.O2)}/{Conc(w, Budget.CMarrow, S.AminoAcid)}/{Conc(w, Budget.CMarrow, S.FattyAcid)} crowdMar {w.Signal(mt, Sig.Crowding),5}");
                foreach (int t in new[] { 1, 2, 3, 8, 9, 16, 18, 19 }) sb.Append($" {w.Reg.TypeById[t].Name.Substring(0, 4)} {w.CountByType[t]}/{WaterMeasure.Births(w, t)}");
                sb.Append($" bal {w.CheckLedgers().Balanced}");
                sb.AppendLine();
            }
            for (int t = 0; t < w.CountByType.Length; t++)
            {
                if (w.Ledger.Count0[t] == 0 && w.CountByType[t] == 0) continue;
                var dc = new StringBuilder();
                for (int c = 1; c < CauseInfo.Count; c++) { int n = w.Ledger.Deaths[t * CauseInfo.Count + c]; if (n > 0) dc.Append(CauseInfo.Names[c]).Append('=').Append(n).Append(' '); }
                sb.AppendLine($"  {w.Reg.TypeById[t].Name,-22} {w.Ledger.Count0[t],5} -> {w.CountByType[t],5} births {WaterMeasure.Births(w, t),5} deaths {dc}");
            }
            // per compartment measured recipe use vs designed
            var m = new BudgetModel(Registry.Default);
            int dd = Math.Max(1, w.Tick / Budget.TicksPerDay);
            foreach (int c in new[] { Budget.CKidney, Budget.CSkin, Budget.CMarrow, Budget.CMuscle })
            {
                int lc = w.LocalOfComp[c];
                m.UseByComp.TryGetValue(c, out var des);
                sb.Append($"  {c,2}");
                foreach (int s in new[] { S.O2, S.Glucose, S.AminoAcid, S.FattyAcid, S.Urea }) sb.Append($" {S.Names[s]} des {(des == null ? 0 : des[s])} meas {-w.Ledger.RecipeNetComp[lc * S.Count + s] / dd};");
                sb.AppendLine();
            }
            sb.AppendLine($"ATP made {w.Ledger.AtpMade / dd} upkeep {w.Ledger.AtpUpkeep / dd} action {w.Ledger.AtpAction / dd} per day");
            for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && (w.CType[i] == 16 || w.CType[i] == 8 || w.CType[i] == 9 && i % 7 == 0 || w.CType[i] == 19 && i % 5 == 0 || w.CType[i] == 18 && i % 9 == 0))
                    sb.AppendLine($"  cell {i} {w.Reg.TypeById[w.CType[i]].Name} age {w.CAge[i]} dmg {w.CDamage[i]} atp {w.CellSlot(i, S.ATP)} o2 {w.CellSlot(i, S.O2)} water {w.CellSlot(i, S.Water)} urea {w.CellSlot(i, S.Urea)} body {w.BodyPermille(i)} aa {w.CellSlot(i, S.AminoAcid)} fa {w.CellSlot(i, S.FattyAcid)} glc {w.CellSlot(i, S.Glucose)}");
            string dir = Path.Combine(Src.SimDir, "..", "..", "out", "cell");
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "water-probe.txt"), sb.ToString());
        }
    }
}
