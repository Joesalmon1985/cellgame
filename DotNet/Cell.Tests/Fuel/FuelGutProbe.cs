using System.IO;
using System.Text;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests.Fuel
{
    /// <summary>Iteration aid ([Explicit], not in the suite): gut lining averages per tick in a window.</summary>
    public class FuelGutProbe
    {
        [Test, Explicit]
        public void TraceGut()
        {
            var w = FuelFixture.Build(1, out _);
            var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(1).Define(sb);
            var sim = new Simulation(w, sb);
            var o = new StringBuilder("tick n ATPmin ATPavg Glu AA FA Water dmgMax body poolGlu poolAA poolFA lumenG lumenAA lumenW\n");
            int lumen = w.ExteriorPool(Budget.CGut), pt = w.TissuePool(Budget.CGut);
            for (int t = 0; t < 620; t++)
            {
                if (t >= 380 && t % 3 == 0)
                {
                    long n = 0, amin = long.MaxValue, a = 0, g = 0, aa = 0, fa = 0, wa = 0, dm = 0, body = 0;
                    for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == Budget.TGutLining)
                    { n++; long x = w.CellSlot(i, S.ATP); amin = System.Math.Min(amin, x); a += x; g += w.CellSlot(i, S.Glucose); aa += w.CellSlot(i, S.AminoAcid); fa += w.CellSlot(i, S.FattyAcid); wa += w.CellSlot(i, S.Water); dm = System.Math.Max(dm, w.CDamage[i]); body += w.BodyPermille(i); }
                    if (n == 0) n = 1;
                    o.AppendLine($"{w.Tick} {w.CountByType[Budget.TGutLining]} {amin} {a / n} {g / n} {aa / n} {fa / n} {wa / n} {dm} {body / n} {w.Amount(pt, S.Glucose) * 1000 / w.PoolVol[pt]} {w.Amount(pt, S.AminoAcid) * 1000 / w.PoolVol[pt]} {w.Amount(pt, S.FattyAcid) * 1000 / w.PoolVol[pt]} {w.Amount(lumen, S.Glucose)} {w.Amount(lumen, S.AminoAcid)} {w.Amount(lumen, S.Water)}");
                }
                sim.StepTick();
            }
            File.WriteAllText(Path.Combine(Src.SimDir, "..", "..", "out", "cell", "fuel-gut.txt"), o.ToString());
        }
    }
}
