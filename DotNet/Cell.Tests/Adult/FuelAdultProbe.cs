using System;
using System.IO;
using System.Text;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Tests.Fuel;
using NUnit.Framework;

namespace Cell.Tests.Adult
{
    /// <summary>Explicit diagnostic (fix agent G): the adult's glucose regulation. Env FA_SCEN (1), FA_DAYS (2), FA_SEED (1),
    /// FA_STEP (60 = hourly). Writes out/cell/adult/fueladult-s{scen}-seed{seed}.txt: per step arterial glucose % of day 0,
    /// Insulin in the liver pool, liver tissue glucose, liver and muscle glycogen, stored fat, venous lactate and fatty acid,
    /// gut lumen glucose; then band permille after day 2 (or day 1), min/max, need deaths by type and cause, C2 lines (S02).</summary>
    public class FuelAdultProbe
    {
        static int Env(string n, int d) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrEmpty(v) ? d : int.Parse(v); }

        [Test, Explicit]
        public void Trace()
        {
            int scen = Env("FA_SCEN", 1), days = Env("FA_DAYS", 2), step = Env("FA_STEP", 60); ulong seed = (ulong)Env("FA_SEED", 1);
            int D = Budget.TicksPerDay, ticks = days * D;
            var w = AdultFixture.BuildAdult(seed);
            var sim = new Simulation(w, AdultWorld.Scenario(scen));
            int art = w.BloodPool(Budget.CArterial), ven = w.BloodPool(Budget.CVenous), liv = w.TissuePool(Budget.CLiver), lum = w.ExteriorPool(Budget.CGut);
            int pan = w.TissuePool(Budget.CPancreas), brain = w.TissuePool(Budget.CBrain);
            long g0 = AdultWorld.Conc(w, art, S.Glucose);
            var glu = new long[ticks + 1]; var gly = new long[ticks + 1]; var fat = new long[ticks + 1];
            long o20 = AdultWorld.ArterialO2(w), urea0 = Math.Max(1, AdultWorld.Conc(w, ven, S.Urea)), water0 = AdultWorld.BodyWater(w);
            int o2ok = 0, ureaok = 0, waterok = 0, nb = 0;
            int from = days > 2 ? 2 * D + 1 : D + 1;
            var sb = new StringBuilder();
            sb.AppendLine($"scen {scen} seed {seed} days {days}; day-0 arterial glucose {g0}/1000vol");
            sb.AppendLine("tick   glu%  ins  livGlu  livGly   musGly   fat      venLac venFA  brLac lumGlu  live  panGlu panBld stem marGlu marO2");
            for (int t = 1; t <= ticks && !w.OrganismDead; t++)
            {
                sim.StepTick();
                glu[t] = AdultWorld.Conc(w, art, S.Glucose); gly[t] = FuelFixture.Glycogen(w); fat[t] = FuelFixture.StoredFat(w);
                if (t >= from)
                {
                    nb++;
                    if (AdultWorld.ArterialO2(w) * 100 / o20 >= 50) o2ok++;
                    if (AdultWorld.Conc(w, ven, S.Urea) * 100 / urea0 <= 500) ureaok++;
                    long wp = AdultWorld.BodyWater(w) * 100 / water0; if (wp >= 90 && wp <= 110) waterok++;
                }
                if (t % step == 0)
                    sb.AppendLine($"{t,5} {glu[t] * 100 / g0,5} {w.Signal(liv, Sig.Insulin),5} {AdultWorld.Conc(w, liv, S.Glucose),6} {FuelFixture.CellTotal(w, S.Glycogen, Budget.TLiverCell),7} {FuelFixture.CellTotal(w, S.Glycogen, Budget.TSkeletalMuscle),7} {fat[t],9} {AdultWorld.Conc(w, ven, S.Lactate),6} {AdultWorld.Conc(w, ven, S.FattyAcid),5} {AdultWorld.Conc(w, brain, S.Lactate),6} {w.Amount(lum, S.Glucose),7} {w.Live,5} {AdultWorld.Conc(w, pan, S.Glucose),6} {AdultWorld.Conc(w, pan - 1, S.Glucose),6} {w.CountByType[Budget.TBloodStem],3} {AdultWorld.Conc(w, w.TissuePool(Budget.CMarrow), S.Glucose),6} {AdultWorld.Conc(w, w.TissuePool(Budget.CMarrow), S.O2),6}");
            }
            int last = w.OrganismDead ? Math.Min(ticks, w.DeathTick) : ticks;
            int ok = 0, n = 0; long mn = long.MaxValue, mx = 0; int crit = -1;
            for (int t = from; t <= last; t++) { n++; long p = glu[t] * 100 / g0; if (p >= 50 && p <= 300) ok++; mn = Math.Min(mn, p); mx = Math.Max(mx, p); }
            for (int t = 1; t <= last; t++) if (crit < 0 && glu[t] * 4 < g0) crit = t;
            sb.AppendLine($"organism {(w.OrganismDead ? "DEAD tick " + w.DeathTick + " " + w.DeathCause : "alive")}");
            sb.AppendLine($"glucose band permille from tick {from}: {(n == 0 ? 0 : ok * 1000 / n)}  min {mn}% max {mx}%  first critical tick {crit}");
            sb.AppendLine($"O2 {(nb == 0 ? 0 : o2ok * 1000 / nb)} urea {(nb == 0 ? 0 : ureaok * 1000 / nb)} water {(nb == 0 ? 0 : waterok * 1000 / nb)}");
            sb.AppendLine("need deaths by type (cause:count); counts day0 -> end");
            for (int ty = 1; ty <= 19; ty++)
            {
                var line = new StringBuilder();
                for (int c = 1; c <= 6; c++) { long d = w.Ledger.Deaths[ty * CauseInfo.Count + c]; if (d > 0) line.Append($" {CauseInfo.Names[c]}:{d}"); }
                sb.AppendLine($"  {Registry.Default.TypeById[ty].Name,-14} {w.Ledger.Count0[ty],5} -> {w.CountByType[ty],5}{line}");
            }
            if (scen == 2)
            {
                int fast = Cell.Sim.Scenarios.S02Fasting.FastStartDay * D, refeed = Cell.Sim.Scenarios.S02Fasting.RefeedDay * D;
                if (last >= refeed)
                {
                    long gf = gly[fast], ff = fat[fast]; int half = -1, f10 = -1;
                    for (int t = fast; t <= refeed; t++) { if (half < 0 && gly[t] * 2 <= gf) half = t; if (f10 < 0 && fat[t] * 10 <= ff * 9) f10 = t; }
                    long gm = 0; for (int t = refeed; t <= last; t++) gm = Math.Max(gm, gly[t]);
                    sb.AppendLine($"C2: glycogen fast start {gf}, half at {half}; fat {ff} -> {fat[refeed]}, -10% at {f10}; crit {crit}; gly max refeed {gm} = {gm * 100 / Math.Max(1, gly[1])}% of day0 {gly[1]}");
                }
            }
            Directory.CreateDirectory(AdultProbe.OutDir);
            File.WriteAllText(Path.Combine(AdultProbe.OutDir, $"fueladult-s{scen}-seed{seed}.txt"), sb.ToString());
        }
    }
}
