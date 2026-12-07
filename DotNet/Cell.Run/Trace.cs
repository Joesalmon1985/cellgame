using System;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>--trace N: every N ticks print key pool levels and populations (debug aid).</summary>
    static class Trace
    {
        public static void Attach(Simulation sim, int n)
        {
            sim.OnTick = s =>
            {
                var w = s.W;
                int g = -1; for (int i = 0; i < w.High; i++) if (w.CType[i] == Budget.TPlaceholderGut) { g = i; break; }
                if (g >= 0 && w.Tick < 100) Console.WriteLine($"   t{w.Tick} gut{g} alive={w.CAlive[g]} atp={w.CellSlot(g, S.ATP)} glu={w.CellSlot(g, S.Glucose)} o2={w.CellSlot(g, S.O2)} co2={w.CellSlot(g, S.CO2)} water={w.CellSlot(g, S.Water)} aa={w.CellSlot(g, S.AminoAcid)} fa={w.CellSlot(g, S.FattyAcid)} min={w.CellSlot(g, S.Mineral)} body={w.BodyPermille(g)} dmg={w.CDamage[g]} cause={w.CLastCause[g]}");
                if (w.Tick % n != 0) return;
                int lumen = w.FindExteriorPool(Iface.GutLumen), art = w.BloodPool(Budget.CArterial), gt = w.TissuePool(Budget.CGut), mt = w.TissuePool(Budget.CMuscle);
                var sb = new System.Text.StringBuilder();
                for (int t = 0; t < w.CountByType.Length; t++) if (w.Ledger.Count0[t] > 0 || w.CountByType[t] > 0) sb.Append(w.Reg.TypeById[t].Name.Replace("Placeholder", "P")).Append('=').Append(w.CountByType[t]).Append(' ');
                Console.WriteLine($"t{w.Tick} Q={w.CardiacOutput} lumen glu={w.Amount(lumen, S.Glucose)} aa={w.Amount(lumen, S.AminoAcid)} water={w.Amount(lumen, S.Water)} | art glu={w.Amount(art, S.Glucose)} o2={w.Amount(art, S.O2)} co2={w.Amount(art, S.CO2)} water={w.Amount(art, S.Water)} | gutT glu={w.Amount(gt, S.Glucose)} muscT glu={w.Amount(mt, S.Glucose)} o2={w.Amount(mt, S.O2)} aa={w.Amount(mt, S.AminoAcid)} | {sb}");
            };
        }
    }
}
