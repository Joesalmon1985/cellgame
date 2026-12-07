using System;
using System.IO;
using NUnit.Framework;
using Cell.Sim;
using Cell.Tests.Water;
using Cell.Tests.Fixtures;

namespace Cell.Tests.Gas
{
    /// <summary>Diagnostic only (explicit): Epo under low kidney O2 setups, to check loop C's Epo line against A11.</summary>
    [TestFixture, Explicit]
    public class GasProbeEpo
    {
        static long Max(System.Collections.Generic.List<long> v, int from) { long m = 0; for (int k = from; k < v.Count; k++) m = Math.Max(m, v[k]); return m; }

        static System.Collections.Generic.IEnumerable<string> Deaths(World w)
        {
            for (int c = 0; c < CauseInfo.Count; c++) { long n = w.Ledger.Deaths[Budget.TKidneyTubule * CauseInfo.Count + c]; if (n > 0) yield return CauseInfo.Names[c] + " " + n; }
        }

        [Test]
        public void ProbeEpo()
        {
            var sw = new StringWriter();
            foreach (var (name, blood, tissue) in new[] { ("blood2+tissue2.9", 20L, 29L), ("blood2+tissue2.5", 20L, 25L), ("tissue2.9", -1L, 29L), ("tissue2.5", -1L, 25L) })
            {
                var r = new WaterRun(1, setup: w =>
                {
                    if (blood >= 0) w.TestBoundaries.Add(new PoolClamp(w.BloodPool(Budget.CKidney), S.O2, blood * w.PoolVol[w.BloodPool(Budget.CKidney)] / 10 + 0 * w.PoolVol[w.BloodPool(Budget.CKidney)]));
                    if (tissue >= 0) w.TestBoundaries.Add(new PoolClamp(w.TissuePool(Budget.CKidney), S.O2, tissue * w.PoolVol[w.TissuePool(Budget.CKidney)] / 10));
                }, days: 1);
                sw.WriteLine($"{name}: marrow Epo max {Max(r.MarrowEpo, 120)}, kidney blood Epo max {Max(r.KidneyEpo, 120)}, red births {WaterMeasure.Births(r.W, Budget.TRedCell)}, tubules {r.W.CountByType[Budget.TKidneyTubule]}, tubule deaths by cause {string.Join(",", Deaths(r.W))}");
            }
            File.WriteAllText(Path.Combine(GasProbe.OutDir, "gas-probe-epo.txt"), sw.ToString());
        }
    }
}
