using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Diagnostics for the integrated adult (explicit, not in the suite). ADULT_PROBE_TICKS, ADULT_PROBE_EVERY,
    /// ADULT_PROBE_SCEN, ADULT_PROBE_SEED. Writes out/cell/adult/probe.txt: per-compartment concentrations and per-type cell state.</summary>
    public class AdultProbe
    {
        public static string OutDir
        {
            get { var d = Path.GetFullPath(Path.Combine(Src.SimDir, "..", "..", "out", "cell", "adult")); Directory.CreateDirectory(d); return d; }
        }

        static int Env(string n, int d) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        public static string Snapshot(World w)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"== t={w.Tick} Q={w.CardiacOutput} pump={w.PumpWorkPrev} breath={w.BreathWorkPrev} artO2={AdultWorld.ArterialO2(w)} live={w.Live}");
            sb.AppendLine("comp       | blood O2 CO2 glu lac fa aa urea water | tissue O2 CO2 glu lac fa aa urea water | ins epo dmg crowd drive");
            for (int c = 0; c < w.NC; c++)
            {
                int pb = 3 * c, pt = 3 * c + 1;
                long C(int p, int s) => w.PoolVol[p] > 0 ? w.PoolAmt[p * World.PS + s] * 1000 / w.PoolVol[p] : -1;
                string P(int p) => $"{C(p, S.O2) / 1000,5} {C(p, S.CO2) / 1000,5} {C(p, S.Glucose) / 1000,5} {C(p, S.Lactate) / 1000,5} {C(p, S.FattyAcid) / 1000,5} {C(p, S.AminoAcid) / 1000,5} {C(p, S.Urea) / 1000,5} {C(p, S.Water) / 1000,6}";
                int rc = 0; long ro = 0; for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == pb && w.CType[i] == Budget.TRedCell) { rc++; ro += w.Inv[i * World.CS + S.O2]; }
                sb.AppendLine($"{w.Comps[c].Name,-10} | {P(pb)} | {P(pt)} | {w.Signal(pb, Sig.Insulin)} {w.Signal(pb, Sig.Epo)} {w.Signal(pt, Sig.Damage)} {w.Signal(pt, Sig.Crowding)} {w.Signal(pt, Sig.NeuralDrive)} | rbc {rc} o2/rbc {(rc > 0 ? ro / rc : 0)} ves {w.VesselCount[c]}");
            }
            sb.AppendLine("type            n | mean ATP O2 CO2 glu lac fa aa water glyc fat | dmg max | body permille min");
            for (int t = 1; t <= 19; t++)
            {
                int n = 0, dmax = 0, bmin = int.MaxValue; long[] sum = new long[S.CellSlots];
                for (int i = 0; i < w.High; i++)
                {
                    if (w.CAlive[i] == 0 || w.CType[i] != t) continue;
                    n++; for (int s = 0; s < S.CellSlots; s++) sum[s] += w.Inv[i * World.CS + s];
                    dmax = Math.Max(dmax, w.CDamage[i]); bmin = Math.Min(bmin, w.BodyPermille(i));
                }
                if (n == 0) { sb.AppendLine($"{w.Reg.TypeById[t].Name,-15} 0"); continue; }
                long M(int s) => sum[s] / n;
                sb.AppendLine($"{w.Reg.TypeById[t].Name,-15} {n,4} | {M(S.ATP)} {M(S.O2)} {M(S.CO2)} {M(S.Glucose)} {M(S.Lactate)} {M(S.FattyAcid)} {M(S.AminoAcid)} {M(S.Water)} {M(S.Glycogen)} {M(S.StoredFat)} | {dmax} | {bmin}");
            }
            sb.Append("deaths by need so far:");
            for (int t = 1; t <= 19; t++)
            {
                long d = AdultWorld.NeedDeaths(w, t); if (d == 0) continue;
                sb.Append($" {w.Reg.TypeById[t].Name}={d}(");
                for (int c = (int)Cause.Energy; c <= (int)Cause.Integrity; c++) { int k = w.Ledger.Deaths[t * CauseInfo.Count + c]; if (k > 0) sb.Append($"{(Cause)c}{k} "); }
                sb.Append(')');
            }
            sb.AppendLine();
            return sb.ToString();
        }

        [Test, Explicit]
        public void Probe()
        {
            int ticks = Env("ADULT_PROBE_TICKS", 120), every = Env("ADULT_PROBE_EVERY", 10), scen = Env("ADULT_PROBE_SCEN", 1), seed = Env("ADULT_PROBE_SEED", 1);
            var w = AdultFixture.BuildAdult((ulong)seed);
            var sim = new Simulation(w, AdultWorld.Scenario(scen));
            var sb = new StringBuilder();
            sb.Append(Snapshot(w));
            while (w.Tick < ticks && !(w.OrganismDead && w.Tick % Budget.TicksPerDay == 0))
            {
                sim.StepTick();
                if (w.Tick % every == 0) sb.Append(Snapshot(w));
            }
            sb.AppendLine("organism " + (w.OrganismDead ? "dead " + w.DeathTick + " " + w.DeathCause : "alive"));
            sb.AppendLine("ledger " + w.CheckLedgers());
            File.WriteAllText(Path.Combine(OutDir, "probe.txt"), sb.ToString());
        }
    }
}

namespace Cell.Tests.Adult
{
    /// <summary>Per-tick trace of the first ADULT_CELL_N cells of type ADULT_CELL_TYPE in compartment ADULT_CELL_COMP (explicit).</summary>
    public class AdultCellProbe
    {
        static int Env(string n, int d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        [Test, Explicit]
        public void CellTrace()
        {
            int type = Env("ADULT_CELL_TYPE", Budget.TSkeletalMuscle), comp = Env("ADULT_CELL_COMP", Budget.CLung), ncell = Env("ADULT_CELL_N", 1);
            int ticks = Env("ADULT_PROBE_TICKS", 40), scen = Env("ADULT_PROBE_SCEN", 1), from = Env("ADULT_CELL_FROM", 0);
            var w = AdultFixture.BuildAdult((ulong)Env("ADULT_PROBE_SEED", 1));
            var sim = new Simulation(w, AdultWorld.Scenario(scen));
            var ids = new System.Collections.Generic.List<int>();
            int pool = w.TissuePool(comp);
            for (int i = 0; i < w.High && ids.Count < ncell; i++) if (w.CAlive[i] != 0 && w.CType[i] == type && (w.CPool[i] == pool || w.CPool[i] == w.BloodPool(comp))) ids.Add(i);
            var sb = new System.Text.StringBuilder();
            while (w.Tick < ticks)
            {
                sim.StepTick();
                if (w.Tick < from) continue;
                foreach (int i in ids)
                {
                    int b = i * World.CS;
                    sb.AppendLine($"t{w.Tick} c{i} alive={w.CAlive[i]} atp={w.Inv[b + S.ATP]} o2={w.Inv[b + S.O2]} co2={w.Inv[b + S.CO2]} glu={w.Inv[b + S.Glucose]} lac={w.Inv[b + S.Lactate]} fa={w.Inv[b + S.FattyAcid]} aa={w.Inv[b + S.AminoAcid]} water={w.Inv[b + S.Water]} urea={w.Inv[b + S.Urea]} glyc={w.Inv[b + S.Glycogen]} bodyAA={w.Inv[b + S.BodyAA]} bodyFA={w.Inv[b + S.BodyFA]} dmg={w.CDamage[i]} cause={w.CLastCause[i]} | poolO2={AdultWorld.Conc(w, w.CPool[i], S.O2)} poolGlu={AdultWorld.Conc(w, w.CPool[i], S.Glucose)} poolFA={AdultWorld.Conc(w, w.CPool[i], S.FattyAcid)} poolLac={AdultWorld.Conc(w, w.CPool[i], S.Lactate)} drive={w.Signal(w.CPool[i], Sig.NeuralDrive)} ins={w.Signal(w.CPool[i], Sig.Insulin)} breath={w.BreathWork}/{w.BreathWorkPrev} pump={w.PumpWorkPrev}");
                }
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(AdultProbe.OutDir, $"cell-{type}-{comp}.txt"), sb.ToString());
        }
    }
}

namespace Cell.Tests.Adult
{
    /// <summary>Glucose trace every ADULT_PROBE_EVERY ticks (explicit): arterial glucose, lumen glucose, insulin, glycogen by organ.</summary>
    public class AdultGlucoseProbe
    {
        static int Env(string n, int d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        [Test, Explicit]
        public void GlucoseTrace()
        {
            int ticks = Env("ADULT_PROBE_TICKS", 2880), every = Env("ADULT_PROBE_EVERY", 10), from = Env("ADULT_CELL_FROM", 0);
            var w = AdultFixture.BuildAdult((ulong)Env("ADULT_PROBE_SEED", 1));
            var sim = new Simulation(w, AdultWorld.Scenario(Env("ADULT_PROBE_SCEN", 1)));
            var sb = new System.Text.StringBuilder();
            int art = w.BloodPool(Budget.CArterial), lumen = w.FindExteriorPool(Iface.GutLumen), lt = w.TissuePool(Budget.CLiver), mt = w.TissuePool(Budget.CMuscle), pt = w.TissuePool(Budget.CPancreas);
            while (w.Tick < ticks)
            {
                sim.StepTick();
                if (w.Tick < from || w.Tick % every != 0) continue;
                long lg = 0, mg = 0, lglu = 0;
                for (int i = 0; i < w.High; i++)
                {
                    if (w.CAlive[i] == 0) continue;
                    if (w.CType[i] == Budget.TLiverCell) { lg += w.Inv[i * World.CS + S.Glycogen]; lglu += w.Inv[i * World.CS + S.Glucose]; }
                    if (w.CType[i] == Budget.TSkeletalMuscle) mg += w.Inv[i * World.CS + S.Glycogen];
                }
                sb.AppendLine($"t{w.Tick} artGlu={AdultWorld.Conc(w, art, S.Glucose)} lumenGlu={w.Amount(lumen, S.Glucose)} liverT={AdultWorld.Conc(w, lt, S.Glucose)} muscT={AdultWorld.Conc(w, mt, S.Glucose)} pancT={AdultWorld.Conc(w, pt, S.Glucose)} insArt={w.Signal(art, Sig.Insulin)} insLiver={w.Signal(lt, Sig.Insulin)} liverGly={lg} liverCellGlu={lglu} muscGly={mg} artFA={AdultWorld.Conc(w, art, S.FattyAcid)} artLac={AdultWorld.Conc(w, art, S.Lactate)}");
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(AdultProbe.OutDir, "glucose.txt"), sb.ToString());
        }
    }
}
