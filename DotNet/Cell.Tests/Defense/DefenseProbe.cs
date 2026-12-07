using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Defense
{
    /// <summary>Explicit probe: writes out/cell/defense-probe.txt (deaths by type and cause, counts per day). DEFENSE_PROBE = healthy|bleed|infection.</summary>
    public class DefenseProbe
    {
        [Test, Explicit]
        public void Probe()
        {
            string which = Environment.GetEnvironmentVariable("DEFENSE_PROBE") ?? "healthy";
            int days = int.TryParse(Environment.GetEnvironmentVariable("DEFENSE_PROBE_DAYS"), out var d) ? d : 2;
            IScenario s = which == "bleed" ? new S05Bleeding() : which == "infection" ? (IScenario)new S06Infection() : new S01Healthy();
            var b = DefenseFixture.Scenario(s);
            string rm = Environment.GetEnvironmentVariable("DEFENSE_PROBE_REMOVE");
            if (int.TryParse(rm, out var rt)) DefenseFixture.RemoveFrom(b, 60, rt);
            ulong seed = ulong.TryParse(Environment.GetEnvironmentVariable("DEFENSE_PROBE_SEED"), out var sd) ? sd : 1;
            var r = new DefenseRun(seed, b, days);
            var w = r.W; var sb = new StringBuilder();
            sb.AppendLine($"{which} {days} days; dead {w.OrganismDead} {w.DeathTick} {w.DeathCause}");
            for (int t = 0; t < w.CountByType.Length; t++)
            {
                if (w.Ledger.Count0[t] == 0 && w.CountByType[t] == 0) continue;
                sb.Append($"type {t} {w.Reg.TypeById[t]?.Name}: count0 {w.Ledger.Count0[t]} now {w.CountByType[t]} births {w.Ledger.Births[t] + w.Ledger.BurstBirths[t]} deaths:");
                for (int c = 0; c < CauseInfo.Count; c++) { int n = w.Ledger.Deaths[t * CauseInfo.Count + c]; if (n > 0) sb.Append($" {CauseInfo.Names[c]}={n}"); }
                sb.AppendLine();
            }
            foreach (int c in new[] { Budget.CLymph, Budget.CSkin, Budget.CMarrow, Budget.CKidney, Budget.CArterial, Budget.CVenous })
            {
                int pb = w.BloodPool(c), pt = w.TissuePool(c);
                sb.AppendLine($"comp {c}: blood O2/vol {w.Amount(pb, S.O2) / Math.Max(1, w.PoolVol[pb])} glu/vol {w.Amount(pb, S.Glucose) / Math.Max(1, w.PoolVol[pb])}; tissue O2/vol {(w.PoolVol[pt] > 0 ? w.Amount(pt, S.O2) / w.PoolVol[pt] : -1)} glu/vol {(w.PoolVol[pt] > 0 ? w.Amount(pt, S.Glucose) / w.PoolVol[pt] : -1)} AA/vol {(w.PoolVol[pt] > 0 ? w.Amount(pt, S.AminoAcid) / w.PoolVol[pt] : -1)}");
            }
            { int lb = w.BloodPool(Budget.CLymph), n = 0; long o2 = 0; for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == lb && w.CType[i] == Budget.TRedCell) { n++; o2 += w.CellSlot(i, S.O2); }
              int lc = w.LocalOfComp[Budget.CLymph]; sb.AppendLine($"lymph capillary red cells {n} O2 {o2}; CapToTissue O2 lymph {w.Ledger.CapToTissue[lc * S.Count + S.O2]} skin {w.Ledger.CapToTissue[w.LocalOfComp[Budget.CSkin] * S.Count + S.O2]}; vessels {w.VesselCount[lc]} cardiac {w.CardiacOutput}"); }
            for (int k = 0; k < r.Load.Count; k += 60)
                sb.AppendLine($"tick {k + 1}: load {r.Load[k]} lymphLoad {r.LymphLoad[k]} breach {r.BreachDamage[k]} surfGlu {r.SurfaceGlucose[k]} red {r.Red[k]} pl {r.Platelets[k]} ph {r.Phagocytes[k]} phSkin {r.PhagocytesInSkin[k]} ly {r.Lymphocytes[k]} water {r.BodyWater[k] * 1000 / r.Water0}");
            string dir = Path.Combine(Src.SimDir, "..", "..", "out", "cell"); Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "defense-probe-" + which + ".txt"), sb.ToString());
        }
    
        [Test, Explicit]
        public void WaterStemRemovalProbe()
        {
            int rmT = int.TryParse(Environment.GetEnvironmentVariable("DEFENSE_PROBE_REMOVE"), out var rt) ? rt : Budget.TBloodStem;
            var r = new Cell.Tests.Water.WaterRun(1, sc => { if (rmT > 0) sc.Removal(60, rmT); });
            TestContext.WriteLine($"surface water day1 {Cell.Tests.Water.WaterRun.Sum(r.SurfaceWater, 61, 1501)} total load {Cell.Sim.Physiology.DefensePathogen.TotalLoad(r.W)} skinB dmg {r.W.Signal(r.W.BloodPool(Budget.CSkin), Sig.Damage)} skinT water {r.W.Amount(r.W.TissuePool(Budget.CSkin), S.Water) / r.W.PoolVol[r.W.TissuePool(Budget.CSkin)]} barrier {Cell.Sim.Physiology.WaterSkin.BarrierPermille(r.W)} bodywater {r.Water[r.Water.Count-1]*1000/r.Water0}");
            var w = r.W;
            TestContext.WriteLine($"dead {w.OrganismDead} tick {w.DeathTick} cause {w.DeathCause}; days {r.Sim.Days.Count}; phago {w.CountByType[Budget.TPhagocyte]} deaths age {w.Ledger.Deaths[Budget.TPhagocyte * CauseInfo.Count + (int)Cause.Age]}");
            foreach (var d in r.Sim.Days) TestContext.WriteLine($"day {d.Day}: phago {d.CountByType[Budget.TPhagocyte]} prog {d.CountByType[Budget.TProgenitor]} live {d.Live}");
        }
    }
}
