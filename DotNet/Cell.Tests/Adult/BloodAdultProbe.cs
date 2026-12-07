using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Explicit diagnostic (fix agent H): blood-cell line, Epo and kidney O2 in the adult. BLOOD_PROBE_DAYS, BLOOD_PROBE_SCEN,
    /// BLOOD_PROBE_SEED, BLOOD_PROBE_EVERY. Writes out/cell/adult/blood-SCEN-SEED.txt.</summary>
    public class BloodAdultProbe
    {
        static int Env(string n, int d) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        [Test, Explicit]
        public void BloodTrace()
        {
            int days = Env("BLOOD_PROBE_DAYS", 6), scen = Env("BLOOD_PROBE_SCEN", 1), seed = Env("BLOOD_PROBE_SEED", 1), every = Env("BLOOD_PROBE_EVERY", 120);
            var w = AdultFixture.BuildAdult((ulong)seed);
            var sim = new Simulation(w, AdultWorld.Scenario(scen));
            int kt = w.TissuePool(Budget.CKidney), kb = w.BloodPool(Budget.CKidney), mt = w.TissuePool(Budget.CMarrow), mb = w.BloodPool(Budget.CMarrow);
            var sb = new StringBuilder();
            int[] b0 = new int[20];
            long kMin = long.MaxValue, kMax = 0;
            sb.AppendLine("tick red plat phag lymph skin prog | births red plat phag | progAges(0-719,720-1439,1440-2159,2160+) | kidO2 min max kidBloodO2 rbcKid | epoKid epoMarrow | marrowCrowd");
            for (int t = 1; t <= days * Budget.TicksPerDay; t++)
            {
                sim.StepTick();
                long ko = AdultWorld.Conc(w, kt, S.O2); kMin = Math.Min(kMin, ko); kMax = Math.Max(kMax, ko);
                if (t % every != 0) continue;
                int[] ages = new int[4]; int rk = 0;
                for (int i = 0; i < w.High; i++)
                {
                    if (w.CAlive[i] == 0) continue;
                    if (w.CType[i] == Budget.TProgenitor) ages[Math.Min(3, w.CAge[i] / 720)]++;
                    if (w.CType[i] == Budget.TRedCell && w.CPool[i] == kb) rk++;
                }
                var bb = w.Ledger.Births;
                sb.AppendLine($"{t} {w.CountByType[Budget.TRedCell]} {w.CountByType[Budget.TPlatelet]} {w.CountByType[Budget.TPhagocyte]} {w.CountByType[Budget.TLymphocyte]} {w.CountByType[Budget.TSkin]} {w.CountByType[Budget.TProgenitor]}"
                    + $" | {bb[1] - b0[1]} {bb[2] - b0[2]} {bb[3] - b0[3]} | {ages[0]},{ages[1]},{ages[2]},{ages[3]} | {kMin} {kMax} {AdultWorld.Conc(w, kb, S.O2)} {rk} | {w.Signal(kb, Sig.Epo)} {w.Signal(mt, Sig.Epo)} | {w.Signal(mt, Sig.Crowding)}"
                    + (w.OrganismDead ? " DEAD" : ""));
                for (int k = 1; k < 20; k++) b0[k] = bb[k];
                kMin = long.MaxValue; kMax = 0;
            }
            sb.AppendLine("ledger " + w.CheckLedgers());
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"blood-{scen}-{seed}.txt"), sb.ToString());
        }
    }
}
