using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Tests.Fuel;
using Cell.Tests.Fixtures;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Explicit diagnostic (fix agent G): the Lung skeletal muscle in the loop B fixture at rest and on NeuralDrive 50.
    /// Writes out/cell/adult/fueladult-breath.txt: per tick breath work, insulin and glucose in the Lung tissue, and the
    /// summed ATP, glucose, glycogen and fatty acid slots of the Lung skeletal muscle cells.</summary>
    public class FuelAdultBreathProbe
    {
        [Test, Explicit]
        public void Trace()
        {
            var sb = new StringBuilder();
            foreach (int drive in new[] { 0, 50 })
            {
                var w = FuelFixture.Build(1, out _);
                var scen = new ScenarioBuilder(); FuelFixture.Reg.Scenario(1).Define(scen);
                var sim = new Simulation(w, scen);
                sim.RunUntil(600);
                int lt = w.TissuePool(Budget.CLung), lb = w.BloodPool(Budget.CLung);
                if (drive > 0) w.TestBoundaries.Add(new SignalClamp(lt, Sig.NeuralDrive, drive));
                sb.AppendLine($"drive {drive}");
                for (int t = 0; t < 60; t++)
                {
                    sim.StepTick();
                    long atp = 0, g = 0, gy = 0, fa = 0, o2 = 0; int n = 0;
                    for (int c = 0; c < w.High; c++)
                        if (w.IsAlive(c) && w.CPool[c] == lt && w.CType[c] == Budget.TSkeletalMuscle)
                        { if (drive > 0 && t < 12) sb.AppendLine($"   c{c} atp {w.CellSlot(c, S.ATP)} glu {w.CellSlot(c, S.Glucose)} gly {w.CellSlot(c, S.Glycogen)} fa {w.CellSlot(c, S.FattyAcid)} o2 {w.CellSlot(c, S.O2)} water {w.CellSlot(c, S.Water)} lac {w.CellSlot(c, S.Lactate)}"); n++; atp += w.CellSlot(c, S.ATP); g += w.CellSlot(c, S.Glucose); gy += w.CellSlot(c, S.Glycogen); fa += w.CellSlot(c, S.FattyAcid); o2 += w.CellSlot(c, S.O2); }
                    sb.AppendLine($"{t} drive {w.Signal(lt, Sig.NeuralDrive)} bw {w.BreathWorkPrev} ins {w.Signal(lt, Sig.Insulin)}/{w.Signal(lb, Sig.Insulin)} tGlu {w.Amount(lt, S.Glucose)} bGlu {w.Amount(lb, S.Glucose)} tFA {w.Amount(lt, S.FattyAcid)} tO2 {w.Amount(lt, S.O2)} n {n} atp {atp} glu {g} gly {gy} fa {fa} o2 {o2}");
                }
            }
            {
                var w = AdultFixture.BuildAdult(1);
                var sim = new Simulation(w, AdultWorld.Scenario(1));
                int lt = w.TissuePool(Budget.CLung); var hist = new int[20];
                for (int t = 0; t < Budget.TicksPerDay; t++) { sim.StepTick(); int d = w.Signal(lt, Sig.NeuralDrive) / 5; hist[Math.Min(19, d)]++; }
                sb.Append("adult S01 day 1 Lung NeuralDrive histogram (bins of 5):");
                for (int k = 0; k < 20; k++) sb.Append($" {k * 5}:{hist[k]}");
                sb.AppendLine();
            }
            Directory.CreateDirectory("C:/Users/joesa/Documents/Cursor/RhytmDrama/cellgame-g/out/cell/adult");
            File.WriteAllText("C:/Users/joesa/Documents/Cursor/RhytmDrama/cellgame-g/out/cell/adult/fueladult-breath.txt", sb.ToString());
        }
    }
}
