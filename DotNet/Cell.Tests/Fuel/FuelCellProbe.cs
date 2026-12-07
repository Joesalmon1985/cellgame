using System.IO;
using System.Text;
using Cell.Sim;
using NUnit.Framework;

namespace Cell.Tests.Fuel
{
    /// <summary>Iteration aid ([Explicit], not in the suite): per-tick trace of the first cell of a type in the fuel fixture.</summary>
    public class FuelCellProbe
    {
        [TestCase(Budget.TLiverCell, 150), TestCase(Budget.TSkeletalMuscle, 1500), TestCase(Budget.TGutLining, 300), TestCase(Budget.TFatCell, 1500), TestCase(Budget.TBetaCell, 240, true), TestCase(Budget.TLiverCell, 3040, true, 2, 3000), Explicit]
        public void TraceCell(int type, int ticks, bool brain = false, int scen = 1, int from = 0)
        {
            var w = FuelFixture.Build(1, out _, brainLike: brain);
            var sb = new ScenarioBuilder(); FuelFixture.Reg.Scenario(scen).Define(sb);
            var sim = new Simulation(w, sb);
            int c = -1; for (int i = 0; i < w.High; i++) if (w.CType[i] == type) { c = i; break; }
            var o = new StringBuilder("tick ATP O2 CO2 Water Glu AA FA Glyc Urea Lac BodyAA BodyFA dmg cause poolGlu poolAA poolFA poolO2 ins\n");
            for (int t = 0; t < ticks && w.IsAlive(c); t++)
            {
                int p = w.CPool[c];
                if (t < from) { sim.StepTick(); continue; }
                o.Append($"{w.Tick} {w.CellSlot(c, S.ATP)} {w.CellSlot(c, S.O2)} {w.CellSlot(c, S.CO2)} {w.CellSlot(c, S.Water)} {w.CellSlot(c, S.Glucose)} {w.CellSlot(c, S.AminoAcid)} {w.CellSlot(c, S.FattyAcid)} {w.CellSlot(c, S.Glycogen)} {w.CellSlot(c, S.Urea)} {w.CellSlot(c, S.Lactate)} {w.CellSlot(c, S.BodyAA)} {w.CellSlot(c, S.BodyFA)} {w.CDamage[c]} {w.CLastCause[c]} ");
                o.Append($"{w.Amount(p, S.Glucose) * 1000 / w.PoolVol[p]} {w.Amount(p, S.AminoAcid) * 1000 / w.PoolVol[p]} {w.Amount(p, S.FattyAcid) * 1000 / w.PoolVol[p]} {w.Amount(p, S.O2) * 1000 / w.PoolVol[p]} {w.Signal(p, Sig.Insulin)}\n");
                sim.StepTick();
            }
            o.Append("alive " + w.IsAlive(c) + " cause " + w.CLastCause[c]);
            string dir = Path.Combine(Src.SimDir, "..", "..", "out", "cell");
            File.WriteAllText(Path.Combine(dir, "fuel-cell-" + type + (brain ? "-brain" : "") + ".txt"), o.ToString());
        }
    }
}
