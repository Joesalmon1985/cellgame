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
                    + $" | {bb[1] - b0[1]} {bb[2] - b0[2]} {bb[3] - b0[3]} | {ages[0]},{ages[1]},{ages[2]},{ages[3]} | {kMin} {kMax} {AdultWorld.Conc(w, kb, S.O2)} {rk} | {w.Signal(kb, Sig.Epo)} {w.Signal(mt, Sig.Epo)} | {w.Signal(mt, Sig.Crowding)} | lymphT dmg {w.Signal(3 * w.LocalOfCompSafe(Budget.CLymph) + 1, Sig.Damage)} crowd {w.Signal(3 * w.LocalOfCompSafe(Budget.CLymph) + 1, Sig.Crowding)} path {w.Pathogen[3 * w.LocalOfCompSafe(Budget.CLymph) + 1]} lymphBirths {bb[Budget.TLymphocyte] - b0[Budget.TLymphocyte]}"
                    + (w.OrganismDead ? " DEAD" : ""));
                for (int k = 1; k < 20; k++) b0[k] = bb[k];
                kMin = long.MaxValue; kMax = 0;
            }
            sb.AppendLine("ledger " + w.CheckLedgers());
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"blood-{scen}-{seed}.txt"), sb.ToString());
        }

        /// <summary>Kidney tissue O2 (mean per 240 ticks), red cells in the kidney capillary and tubule ATP in the water fixture, the defence
        /// fixture and the adult, 1 day, no scenario events. Writes out/cell/adult/blood-kidney-o2.txt.</summary>
        [Test, Explicit]
        public void KidneyO2ByFixture()
        {
            var sb = new StringBuilder();
            Trace(sb, "water", Cell.Tests.Water.WaterFixture.Build(1));
            Trace(sb, "defense", Cell.Tests.Defense.DefenseFixture.Build(1));
            Trace(sb, "adult", AdultFixture.BuildAdult(1));
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, "blood-kidney-o2.txt"), sb.ToString());
        }

        static void Trace(StringBuilder sb, string name, World w)
        {
            var sim = new Simulation(w, new ScenarioBuilder());
            int kt = w.TissuePool(Budget.CKidney), kb = w.BloodPool(Budget.CKidney);
            long sum = 0; int n = 0; long mn = long.MaxValue, mx = 0;
            for (int t = 1; t <= Budget.TicksPerDay; t++)
            {
                sim.StepTick();
                long c0 = AdultWorld.Conc(w, kt, S.O2); sum += c0; n++; mn = Math.Min(mn, c0); mx = Math.Max(mx, c0);
                if (t % 120 != 0) continue;
                int rk = 0; long ro = 0, atp = 0; int nt = 0;
                for (int i = 0; i < w.High; i++)
                {
                    if (w.CAlive[i] == 0) continue;
                    if (w.CType[i] == Budget.TRedCell && w.CPool[i] == kb) { rk++; ro += w.Inv[i * World.CS + S.O2]; }
                    if (w.CType[i] == Budget.TKidneyTubule) { nt++; atp += w.Inv[i * World.CS + S.ATP]; }
                }
                for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CType[i] == Budget.TKidneyTubule) { int b = i * World.CS; sb.AppendLine($"   tubule atp {w.Inv[b + S.ATP]} o2 {w.Inv[b + S.O2]} glu {w.Inv[b + S.Glucose]} fa {w.Inv[b + S.FattyAcid]} aa {w.Inv[b + S.AminoAcid]} lac {w.Inv[b + S.Lactate]} co2 {w.Inv[b + S.CO2]} water {w.Inv[b + S.Water]}; tissue glu {AdultWorld.Conc(w, kt, S.Glucose)} fa {AdultWorld.Conc(w, kt, S.FattyAcid)} aa {AdultWorld.Conc(w, kt, S.AminoAcid)} lac {AdultWorld.Conc(w, kt, S.Lactate)}"); break; }
                sb.AppendLine($"{name} t {t} red {w.CountByType[Budget.TRedCell]} kidneyTissueO2 mean {sum / n} min {mn} max {mx} bloodO2 {AdultWorld.Conc(w, kb, S.O2)} rbcKid {rk} o2/rbc {(rk > 0 ? ro / rk : 0)} tubules {nt} atp {(nt > 0 ? atp / nt : 0)} epoKid {w.Signal(kb, Sig.Epo)}");
                sum = 0; n = 0; mn = long.MaxValue; mx = 0;
                for (int c = 0; c < CauseInfo.Count; c++) { int k = w.Ledger.Deaths[Budget.TKidneyTubule * CauseInfo.Count + c]; if (k > 0) sb.AppendLine($"  tubule deaths {(Cause)c} {k} by tick {t}"); }
            }
        }

        /// <summary>Death causes of brain neurons and glia in loop A's brain vessel-lining removal (GasRemovalTests), for checking H1's effect.</summary>
        [Test, Explicit]
        public void GasBrainVesselRemovalCauses()
        {
            var sc = new ScenarioBuilder { Days = 3 }; sc.Removal(60, Budget.TVesselLining, Budget.CBrain);
            var r = new Cell.Tests.Gas.GasLoopTests.Run(1, sc, 3 * Budget.TicksPerDay);
            var sb = new StringBuilder();
            foreach (int t in new[] { Budget.TNeuron, Budget.TGlia })
                for (int c = 0; c < CauseInfo.Count; c++) { int k = r.W.Ledger.Deaths[t * CauseInfo.Count + c]; if (k > 0) sb.Append($"{r.W.Reg.TypeById[t].Name} {(Cause)c} {k}; "); }
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, "blood-gas-brain.txt"), sb.ToString());
        }
    }
}
