using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Sim.Scenarios;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Fix N diagnostics (explicit, not in the suite): the brain during S04 on the adult. GAS_PROBE_PCT (60),
    /// GAS_PROBE_SEED (1), GAS_PROBE_FROM/TO (ticks), GAS_PROBE_EVERY. Writes out/cell/adult/gas-probe-PCT-sSEED.txt: per tick
    /// brain blood/tissue O2, red cells in Brain, lung/heart drive, breath and pump work, and each brain neuron's O2, ATP, lactate, damage.</summary>
    public class GasAdultProbe
    {
        static int Env(string n, int d) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        [Test, Explicit]
        public void BrainDuringS04()
        {
            int pct = Env("GAS_PROBE_PCT", 60), seed = Env("GAS_PROBE_SEED", 1);
            int from = Env("GAS_PROBE_FROM", 200), to = Env("GAS_PROBE_TO", 1000), every = Env("GAS_PROBE_EVERY", 1);
            var w = AdultFixture.BuildAdult((ulong)seed);
            ScenarioBuilder sc; if (pct >= 100) sc = AdultWorld.Scenario(1); else { sc = new ScenarioBuilder(); S04LowOxygen.Define(sc, pct); } // 100: S01
            var sim = new Simulation(w, sc);
            var sb = new StringBuilder();
            int brB = w.BloodPool(Budget.CBrain), brT = brB + 1, lungT = w.BloodPool(Budget.CLung) + 1, heartT = w.BloodPool(Budget.CHeart) + 1;
            sb.AppendLine("tick artO2 | brainBlood O2 CO2 | brainTis O2 lac glu | rbc o2/rbc | driveLung driveHeart | breath pump | neurons: O2/ATP/lac/dmg ...");
            int lastN = w.CountByType[Budget.TNeuron];
            for (int t = 1; t <= to && !w.OrganismDead; t++)
            {
                sim.StepTick();
                bool show = t >= from && (t - from) % every == 0;
                int nNow = w.CountByType[Budget.TNeuron];
                if (nNow != lastN) { show = true; lastN = nNow; }
                if (!show) continue;
                int rc = 0; long ro = 0;
                for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == brB && w.CType[i] == Budget.TRedCell) { rc++; ro += w.Inv[i * World.CS + S.O2]; }
                sb.Append($"{t,4} {AdultWorld.ArterialO2(w) / Math.Max(1, w.PoolVol[w.BloodPool(Budget.CArterial)])} | {AdultWorld.Conc(w, brB, S.O2)} {AdultWorld.Conc(w, brB, S.CO2)} | {AdultWorld.Conc(w, brT, S.O2)} {AdultWorld.Conc(w, brT, S.Lactate)} {AdultWorld.Conc(w, brT, S.Glucose)} | {rc} {(rc > 0 ? ro / rc : 0)} | {w.Signal(lungT, Sig.NeuralDrive)} {w.Signal(heartT, Sig.NeuralDrive)} | heartTisO2 {AdultWorld.Conc(w, heartT, S.O2)} lungTisO2 {AdultWorld.Conc(w, lungT, S.O2)} | {w.BreathWorkPrev} {w.PumpWorkPrev} |");
                for (int i = 0; i < w.High; i++)
                {
                    if (w.CAlive[i] == 0 || w.CType[i] != Budget.TNeuron) continue;
                    int b = i * World.CS;
                    sb.Append($" {(w.CPool[i] == brT ? "" : "*")}{w.Inv[b + S.O2]}/{w.Inv[b + S.ATP]}/{w.Inv[b + S.Lactate]}/{w.CDamage[i]}");
                }
                sb.AppendLine();
            }
            sb.AppendLine($"dead {w.OrganismDead} tick {w.DeathTick} cause {w.DeathCause}; neuron deaths {w.Ledger.DeathsOf(Budget.TNeuron)}");
            sb.Append(AdultProbe.Snapshot(w));
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"gas-probe-{pct}-s{seed}.txt"), sb.ToString());
        }
    }
}

namespace Cell.Tests.Adult
{
    /// <summary>Fix N diagnostic (explicit): death causes of brain neurons and glia after Brain vessel-lining removal in the gas fixture.</summary>
    public class GasVesselRemovalCauseProbe
    {
        [Test, Explicit]
        public void BrainCellDeathCauses()
        {
            var sc = new Cell.Sim.ScenarioBuilder { Days = 3 }; sc.Removal(60, Cell.Sim.Budget.TVesselLining, Cell.Sim.Budget.CBrain);
            var sb = new System.Text.StringBuilder();
            {   // per-tick glia state in Brain tissue after the removal (O2/CO2/lactate/ATP/damage)
                var r2 = new Cell.Tests.Gas.GasLoopTests.Run(1, sc, 0);
                var w2 = r2.W; var sim2 = r2.Sim; int pbt = w2.TissuePool(Cell.Sim.Budget.CBrain);
                for (int t = 1; t <= 4320; t++)
                {
                    sim2.StepTick();
                    if (t < 90 || t % 40 != 0) continue;
                    sb.Append($"{t} tis O2 {w2.Amount(pbt, Cell.Sim.S.O2) / 600} CO2 {w2.Amount(pbt, Cell.Sim.S.CO2) / 600} lac {w2.Amount(pbt, Cell.Sim.S.Lactate) / 600} glu {w2.Amount(pbt, Cell.Sim.S.Glucose) / 600} |");
                    for (int i = 0; i < w2.High; i++) if (w2.CAlive[i] != 0 && w2.CType[i] == Cell.Sim.Budget.TGlia && w2.CPool[i] == pbt)
                    { int b = i * Cell.Sim.World.CS; sb.Append($" {w2.Inv[b + Cell.Sim.S.O2]}/{w2.Inv[b + Cell.Sim.S.CO2]}/{w2.Inv[b + Cell.Sim.S.Lactate]}/{w2.Inv[b + Cell.Sim.S.ATP]}/{w2.Inv[b + Cell.Sim.S.Glucose]}/{w2.CDamage[i]}"); }
                    sb.AppendLine();
                }
            }
            var r = new Cell.Tests.Gas.GasLoopTests.Run(1, sc, 3 * Cell.Sim.Budget.TicksPerDay);
            foreach (int t in new[] { Cell.Sim.Budget.TNeuron, Cell.Sim.Budget.TGlia })
            {
                sb.Append(r.W.Reg.TypeById[t].Name + ":");
                for (int c = 1; c < Cell.Sim.CauseInfo.Count; c++) { int k = r.W.Ledger.Deaths[t * Cell.Sim.CauseInfo.Count + c]; if (k > 0) sb.Append($" {(Cell.Sim.Cause)c}={k}"); }
                sb.AppendLine();
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(AdultProbe.OutDir, "gas-vessel-causes.txt"), sb.ToString());
        }
    }
}

namespace Cell.Tests.Adult
{
    /// <summary>Fix N diagnostic (explicit): brain/lung/heart NeuralDrive, breath and pump work at rest (no scenario events), every 60 ticks.</summary>
    public class GasRestDriveProbe
    {
        [Test, Explicit]
        public void RestDrive()
        {
            var w = Cell.Sim.Fixtures.AdultFixture.BuildAdult(1);
            var sim = new Cell.Sim.Simulation(w, new Cell.Sim.ScenarioBuilder());
            var sb = new System.Text.StringBuilder("tick brainDrive lungDrive heartDrive breath pump kidneyTisO2\n");
            int br = w.TissuePool(Cell.Sim.Budget.CBrain), lu = w.TissuePool(Cell.Sim.Budget.CLung), he = w.TissuePool(Cell.Sim.Budget.CHeart), kt = w.TissuePool(Cell.Sim.Budget.CKidney);
            for (int t = 1; t <= 1800; t++)
            {
                sim.StepTick();
                if (t % 60 != 0) continue;
                sb.AppendLine($"{t} {w.Signal(br, Cell.Sim.Sig.NeuralDrive)} {w.Signal(lu, Cell.Sim.Sig.NeuralDrive)} {w.Signal(he, Cell.Sim.Sig.NeuralDrive)} {w.BreathWorkPrev} {w.PumpWorkPrev} {AdultWorld.Conc(w, kt, Cell.Sim.S.O2)}");
            }
            sb.AppendLine($"dead {w.OrganismDead} tick {w.DeathTick} cause {w.DeathCause}; neuron deaths {w.Ledger.DeathsOf(Cell.Sim.Budget.TNeuron)}");
            sb.Append(AdultProbe.Snapshot(w));
            System.IO.File.WriteAllText(System.IO.Path.Combine(AdultProbe.OutDir, "gas-rest-drive.txt"), sb.ToString());
        }
    }
}

namespace Cell.Tests.Adult
{
    /// <summary>Fix N diagnostic (explicit): the brain in S02 (fasting) on the adult, seed 1, every 60 ticks: brain blood and tissue
    /// lactate and glucose, mean glia glucose/lactate/ATP, brain recipe-net glucose per tick over the last 60 ticks. Writes gas-s02-brain.txt.</summary>
    public class GasS02BrainProbe
    {
        [Test, Explicit]
        public void BrainInFast()
        {
            var w = Cell.Sim.Fixtures.AdultFixture.BuildAdult(1);
            var sim = new Cell.Sim.Simulation(w, AdultWorld.Scenario(2));
            int bb = w.BloodPool(Cell.Sim.Budget.CBrain), bt = bb + 1, art = w.BloodPool(Cell.Sim.Budget.CArterial), cb = Cell.Sim.Budget.CBrain;
            var sb = new System.Text.StringBuilder("tick artLac artGlu | brBloodLac brBloodGlu | brTisLac brTisGlu | glia glu/lac/atp | brain glucose use per tick | neurons\n");
            long last = 0;
            for (int t = 1; t <= 3600 && !w.OrganismDead; t++)
            {
                sim.StepTick();
                if (t % 60 != 0) continue;
                long g = 0, l = 0, a = 0; int n = 0;
                for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CType[i] == Cell.Sim.Budget.TGlia && w.CPool[i] == bt)
                { int b = i * Cell.Sim.World.CS; g += w.Inv[b + Cell.Sim.S.Glucose]; l += w.Inv[b + Cell.Sim.S.Lactate]; a += w.Inv[b + Cell.Sim.S.ATP]; n++; }
                n = System.Math.Max(1, n);
                long cum = w.Ledger.RecipeNetComp[cb * Cell.Sim.S.Count + Cell.Sim.S.Glucose];
                sb.AppendLine($"{t} {AdultWorld.Conc(w, art, Cell.Sim.S.Lactate)} {AdultWorld.Conc(w, art, Cell.Sim.S.Glucose)} | {AdultWorld.Conc(w, bb, Cell.Sim.S.Lactate)} {AdultWorld.Conc(w, bb, Cell.Sim.S.Glucose)} | {AdultWorld.Conc(w, bt, Cell.Sim.S.Lactate)} {AdultWorld.Conc(w, bt, Cell.Sim.S.Glucose)} | {g / n}/{l / n}/{a / n} | {(last - cum) / 60} | {w.CountByType[Cell.Sim.Budget.TNeuron]}");
                last = cum;
                if (t == 1680 || t == 1200)
                {
                    var cnt = new int[128]; var gl = new long[128];
                    for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && (w.CPool[i] == bt || w.CPool[i] == bb)) { cnt[w.CType[i]]++; gl[w.CType[i]] += w.Inv[i * Cell.Sim.World.CS + Cell.Sim.S.Glucose]; }
                    sb.Append("  brain cells (type n glu):"); for (int k = 0; k < cnt.Length; k++) if (cnt[k] > 0) sb.Append($" {k}:{cnt[k]}:{gl[k]}"); sb.AppendLine();
                }
            }
            sb.AppendLine($"dead {w.OrganismDead} tick {w.DeathTick} cause {w.DeathCause}; neuron deaths {w.Ledger.DeathsOf(Cell.Sim.Budget.TNeuron)}");
            System.IO.File.WriteAllText(System.IO.Path.Combine(AdultProbe.OutDir, "gas-s02-brain.txt"), sb.ToString());
        }
    }
}

namespace Cell.Tests.Adult
{
    /// <summary>Fix N diagnostic (explicit): heart muscle fuel in S02 with and without fat cells (removed at tick 60), seed GAS_HF_SEED (1).
    /// Every GAS_HF_EVERY (20) ticks from GAS_HF_FROM (900): arterial glucose %, heart cells' ATP/glucose/fatty/lactate/O2 (mean),
    /// heart tissue glucose/fatty/lactate concentration, heart work. Then fate, first arterial glucose below 25 %, need deaths by type.
    /// Writes out/cell/adult/gas-heart-fuel-sSEED.txt.</summary>
    public class GasHeartFuelProbe
    {
        static int Env(string n, int d) { var v = System.Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        [Test, Explicit]
        public void HeartFuelInFast()
        {
            int seed = Env("GAS_HF_SEED", 1), every = Env("GAS_HF_EVERY", 20), from = Env("GAS_HF_FROM", 900), days = Env("GAS_HF_DAYS", 6);
            var sb = new System.Text.StringBuilder();
            foreach (bool remove in new[] { false, true })
            {
                var w = Cell.Sim.Fixtures.AdultFixture.BuildAdult((ulong)seed);
                var sc = AdultWorld.Scenario(2); if (remove) sc.Removal(60, Cell.Sim.Budget.TFatCell);
                var sim = new Cell.Sim.Simulation(w, sc);
                int art = w.BloodPool(Cell.Sim.Budget.CArterial), ht = w.TissuePool(Cell.Sim.Budget.CHeart);
                long g0 = AdultWorld.Conc(w, art, Cell.Sim.S.Glucose); int crit = -1;
                sb.AppendLine($"== S02 {(remove ? "fat cells removed at 60" : "control")}, seed {seed}");
                sb.AppendLine(" tick glu% | heart cell atp glu fa lac o2 | tissue glu fa lac | pump");
                for (int t = 1; t <= days * Cell.Sim.Budget.TicksPerDay && !w.OrganismDead; t++)
                {
                    sim.StepTick();
                    long gp = AdultWorld.Conc(w, art, Cell.Sim.S.Glucose) * 100 / System.Math.Max(1, g0);
                    if (crit < 0 && t > 60 && gp < 25) crit = t;
                    if (t < from || t % every != 0) continue;
                    long a = 0, g = 0, f = 0, l = 0, o = 0; int n = 0;
                    for (int c = 0; c < w.High; c++) if (w.CAlive[c] != 0 && w.CType[c] == Cell.Sim.Budget.THeartMuscle)
                    { int b = c * Cell.Sim.World.CS; n++; a += w.Inv[b + Cell.Sim.S.ATP]; g += w.Inv[b + Cell.Sim.S.Glucose]; f += w.Inv[b + Cell.Sim.S.FattyAcid]; l += w.Inv[b + Cell.Sim.S.Lactate]; o += w.Inv[b + Cell.Sim.S.O2]; }
                    n = System.Math.Max(1, n);
                    sb.AppendLine($"{t,5} {gp,4} | {a / n} {g / n} {f / n} {l / n} {o / n} | {AdultWorld.Conc(w, ht, Cell.Sim.S.Glucose)} {AdultWorld.Conc(w, ht, Cell.Sim.S.FattyAcid)} {AdultWorld.Conc(w, ht, Cell.Sim.S.Lactate)} | {w.PumpWorkPrev}");
                }
                sb.AppendLine($"first arterial glucose < 25 % after tick 60: {crit}; organism {(w.OrganismDead ? "DEAD tick " + w.DeathTick + " " + w.DeathCause : "alive")}");
                sb.AppendLine($"heart deaths {w.Ledger.DeathsOf(Cell.Sim.Budget.THeartMuscle)}, neuron deaths {w.Ledger.DeathsOf(Cell.Sim.Budget.TNeuron)}");
            }
            System.IO.File.WriteAllText(System.IO.Path.Combine(AdultProbe.OutDir, $"gas-heart-fuel-s{seed}.txt"), sb.ToString());
        }
    }
}
