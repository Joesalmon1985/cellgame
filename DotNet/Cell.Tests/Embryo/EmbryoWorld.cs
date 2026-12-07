using System;
using System.IO;
using System.Linq;
using System.Text;
using Cell.Sim;
using Cell.Sim.Scenarios;

namespace Cell.Tests.Embryo
{
    /// <summary>Helpers for the embryo tests: the registered fixture "embryo" and scenario S00 (or its supply-cut control).</summary>
    public static class EmbryoWorld
    {
        public static readonly int[] EmbryoTypes = { Budget.TBlastomere, Budget.TTrophoblast, Budget.TEctoderm, Budget.TMesoderm, Budget.TEndoderm };

        public static Simulation Make(ulong seed = 1, int cutTick = 0)
        {
            var reg = Registry.Default;
            var w = reg.Fixture("embryo").Build(seed, reg);
            var b = new ScenarioBuilder();
            S00Embryo.Define(b, cutTick);
            return new Simulation(w, b);
        }

        public static string OutDir
        {
            get { var d = Path.GetFullPath(Path.Combine(Src.SimDir, "..", "..", "out", "cell")); Directory.CreateDirectory(d); return d; }
        }

        /// <summary>Adult types (ids 1-19) that have arisen by Differentiate (burst daughters or type change) so far.</summary>
        public static int[] AdultTypesArisen(World w) =>
            Enumerable.Range(1, 19).Where(t => t < w.Ledger.BurstBirths.Length && (w.Ledger.BurstBirths[t] + w.Ledger.DiffIn[t]) > 0).ToArray();

        public static string Counts(World w)
        {
            var sb = new StringBuilder();
            for (int t = 0; t < w.CountByType.Length; t++)
                if (w.CountByType[t] > 0) sb.Append(w.Reg.TypeById[t].Name).Append('=').Append(w.CountByType[t]).Append(' ');
            return sb.ToString().TrimEnd();
        }

        public static string Line(World w)
        {
            var sb = new StringBuilder();
            sb.Append($"t={w.Tick} live={w.Live} ").Append(Counts(w));
            foreach (var c in new[] { Budget.CEmbryoOuter, Budget.CEmbryoInner, Budget.CEmbryoEctoderm, Budget.CEmbryoMesoderm, Budget.CEmbryoEndoderm })
            {
                int p = w.TissuePool(c);
                long C(int s) => w.Amount(p, s) * 1000 / w.PoolVol[p];
                sb.Append($" | {c}: n={w.CellsInPool[p]} morph={w.Signal(p, Sig.Morphogen)} O2={C(S.O2)} glc={C(S.Glucose)} aa={C(S.AminoAcid)} fa={C(S.FattyAcid)} co2={C(S.CO2)} w={C(S.Water) / 1000}");
            }
            int pe = w.ExteriorPool(Budget.CEmbryoOuter);
            sb.Append($" | mat glc={w.Amount(pe, S.Glucose)} aa={w.Amount(pe, S.AminoAcid)} O2={w.Amount(pe, S.O2)}");
            return sb.ToString();
        }

        public static string Deaths(World w)
        {
            var sb = new StringBuilder();
            for (int t = 0; t < w.CountByType.Length; t++)
                for (int c = 0; c < CauseInfo.Count; c++)
                {
                    int d = w.Ledger.Deaths[t * CauseInfo.Count + c];
                    if (d > 0) sb.Append(w.Reg.TypeById[t].Name).Append(':').Append(CauseInfo.Names[c]).Append('=').Append(d).Append(' ');
                }
            return sb.ToString().TrimEnd();
        }
    }
}
