using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Explicit diagnostic: recipe net glucose, lactate and fatty acid per compartment per tick over two windows
    /// (ADULT_PROBE_SCEN, ADULT_W1 / ADULT_W2 = "from-to"). Writes out/cell/adult/fueluse.txt.</summary>
    public class AdultFuelUseProbe
    {
        static int[] Win(string n, string d) { var v = Environment.GetEnvironmentVariable(n); var p = (string.IsNullOrEmpty(v) ? d : v).Split('-'); return new[] { int.Parse(p[0]), int.Parse(p[1]) }; }

        [Test, Explicit]
        public void FuelUse()
        {
            var w1 = Win("ADULT_W1", "1000-1300"); var w2 = Win("ADULT_W2", "1600-1900");
            int scen = int.Parse(Environment.GetEnvironmentVariable("ADULT_PROBE_SCEN") ?? "2");
            var w = AdultFixture.BuildAdult(1);
            var sim = new Simulation(w, AdultWorld.Scenario(scen));
            var sb = new StringBuilder();
            long[] a = null;
            int[] subs = { S.Glucose, S.Lactate, S.FattyAcid, S.AminoAcid, S.Glycogen };
            foreach (var win in new[] { w1, w2 })
            {
                while (w.Tick < win[0]) sim.StepTick();
                a = (long[])w.Ledger.RecipeNetComp.Clone();
                while (w.Tick < win[1]) sim.StepTick();
                int n = win[1] - win[0];
                sb.AppendLine($"window {win[0]}-{win[1]}: recipe net per tick (glucose lactate fatty amino glycogen)");
                for (int c = 0; c < w.NC; c++)
                {
                    var line = new StringBuilder($"  {w.Comps[c].Name,-10}");
                    foreach (int s in subs) line.Append($" {(w.Ledger.RecipeNetComp[c * S.Count + s] - a[c * S.Count + s]) / n,8}");
                    sb.AppendLine(line.ToString());
                }
            }
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, "fueluse.txt"), sb.ToString());
        }
    }
}
