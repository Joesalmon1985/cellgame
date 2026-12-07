using System;
using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Numbers behind the tissue panel, counted live from the kernel (tests compare them with their own count).</summary>
    public sealed class TissueFacts
    {
        public int Comp = -1, Residents, Design, Distressed, Uneasy;
        public int[] ByType = new int[0], DesignByType = new int[0];
        public readonly int[] Lineage = new int[4];          // residents of the target type by lineage 0, 1, 2, other
        public readonly Dictionary<int, int> Clones = new Dictionary<int, int>();
        public readonly int[] WorstNeed = new int[7];        // residents not content, by worst need below comfort
        public float MeanWellbeing;
    }

    /// <summary>Tissue (organ region) panel and organism panel (D3, D4). Plain functions over World, Observer and Chronicle.</summary>
    public static class TissuePanel
    {
        static readonly int[] KeySubs = { S.O2, S.CO2, S.Water, S.Glucose, S.AminoAcid, S.FattyAcid, S.Urea, S.Lactate };

        /// <summary>Counts a compartment's residents from the kernel: World.CAlive, CType, CPool (pool / 3 = compartment), and for
        /// the experiment's target type World.CLineage and CClone; wellbeing through Wellbeing.OfCell.</summary>
        public static void Count(World w, Chronicle ch, int comp, TissueFacts f)
        {
            int nt = ch.NT;
            if (f.ByType.Length != nt) { f.ByType = new int[nt]; f.DesignByType = new int[nt]; }
            Array.Clear(f.ByType, 0, nt); Array.Clear(f.Lineage, 0, 4); Array.Clear(f.WorstNeed, 0, 7); f.Clones.Clear();
            f.Comp = comp; f.Residents = 0; f.Distressed = 0; f.Uneasy = 0; f.MeanWellbeing = 0f;
            for (int t = 0; t < nt; t++) f.DesignByType[t] = ch.Design[comp * nt + t];
            f.Design = ch.DesignTotal[comp];
            for (int i = 0; i < w.High; i++)
            {
                if (w.CAlive[i] == 0 || w.CPool[i] / 3 != comp) continue;
                int t = w.CType[i];
                if (ch.Design[comp * nt + t] <= 0) continue;
                f.Residents++; f.ByType[t]++;
                var wb = Wellbeing.OfCell(w, i);
                f.MeanWellbeing += wb.Wellbeing;
                if (wb.Mood == Mood.Distressed) f.Distressed++; else if (wb.Mood == Mood.Uneasy) f.Uneasy++;
                if (wb.Mood != Mood.Content && wb.WorstComfort < Wellbeing.UneasyBelow) f.WorstNeed[(int)wb.Worst]++;
                if (w.EvoOn && t == ch.TargetType)
                {
                    int l = w.CLineage[i]; f.Lineage[l >= 0 && l < 3 ? l : 3]++;
                    f.Clones.TryGetValue(w.CClone[i], out int n); f.Clones[w.CClone[i]] = n + 1;
                }
            }
            if (f.Residents > 0) f.MeanWellbeing /= f.Residents;
        }

        static string Pct(float a, float b) => b > 0 ? (100f * a / b).ToString("0") + "%" : "-";

        /// <summary>The tissue panel for one compartment (local index). Reads, besides <see cref="Count"/>: World.PoolAmt / PoolVol
        /// (blood 3c and tissue 3c+1 pools), PoolSig (Crowding, Damage, Demand), LinSpecDone / LinSpecSkipped (per lineage, the
        /// experiment's specialist work), the chronicle's event tallies (Observer Birth / Death) and ledger window (RecipeNetComp).</summary>
        public static void Build(World w, Chronicle ch, Terms terms, int comp, List<PanelLine> lines, TissueFacts f)
        {
            lines.Clear();
            Count(w, ch, comp, f);
            string name = w.Comps[comp].Name;
            lines.Add(PanelLine.Head(terms.Region(name)));
            var st = ch.Regions[comp].State;
            var cond = PanelLine.Text(terms.Alien ? "state" : "condition", RegionCondition.LabelText(st.Label, terms.Alien) + "  (vitality " + st.Vitality.ToString("0.00") + ", mood " + terms.MoodName(st.Face.Mood) + (st.Face.Worst != Need.None ? ", lacking " + terms.NeedName(st.Face.Worst) : "") + ")");
            cond.Alarm = st.Label >= RegionLabel.Declining; cond.Bar = st.Vitality; lines.Add(cond);
            lines.Add(PanelLine.Text("population", f.Residents + " of " + f.Design + " design (" + Pct(f.Residents, f.Design) + ")"));
            for (int t = 0; t < f.ByType.Length; t++)
            {
                if (f.DesignByType[t] <= 0 && f.ByType[t] <= 0) continue;
                var l = PanelLine.Text("  " + terms.Type(w.Reg.TypeById[t].Name), f.ByType[t] + " / " + f.DesignByType[t]);
                l.Bar = Mathf.Clamp01(f.DesignByType[t] > 0 ? f.ByType[t] / (2f * f.DesignByType[t]) : 1f); l.Crit = 0.5f;   // tick = design
                l.Alarm = f.DesignByType[t] > 0 && f.ByType[t] * 2 < f.DesignByType[t];
                lines.Add(l);
            }
            if (w.EvoOn && comp == ch.TargetComp)
            {
                lines.Add(PanelLine.Head(terms.Alien ? "kin-lines of the " + terms.Type(w.Reg.TypeById[ch.TargetType].Name) + "s" : "lineages (" + terms.Type(w.Reg.TypeById[ch.TargetType].Name) + ")"));
                int tot = f.Lineage[0] + f.Lineage[1] + f.Lineage[2] + f.Lineage[3];
                lines.Add(PanelLine.Text(terms.Alien ? "old (green)" : "reference (green)", f.Lineage[1] + " (" + Pct(f.Lineage[1], tot) + ")"));
                lines.Add(PanelLine.Text(terms.Alien ? "odd (purple)" : "variant (purple)", f.Lineage[2] + " (" + Pct(f.Lineage[2], tot) + ")"));
                if (f.Lineage[0] + f.Lineage[3] > 0) lines.Add(PanelLine.Text("other", (f.Lineage[0] + f.Lineage[3]).ToString()));
                lines.Add(PanelLine.Text(terms.Alien ? "kin-groups" : "clones present", f.Clones.Count + (f.Clones.Count > 0 ? ", largest " + Largest(f) : "")));
                lines.Add(PanelLine.Text(terms.Alien ? "shared / withheld" : "specialist work done / skipped",
                    "reference " + w.LinSpecDone[1] + " / " + w.LinSpecSkipped[1] + "; variant " + w.LinSpecDone[2] + " / " + w.LinSpecSkipped[2]));
                if (ch.TargetMeanSpecialist.Count > 0 && ch.TargetMeanSpecialist[ch.Last] >= 0f)
                    lines.Add(PanelLine.Text(terms.Alien ? "mean sharing" : "mean specialist gene", ch.TargetMeanSpecialist[ch.Last].ToString("0") + " (at last hourly sample)"));
            }
            lines.Add(PanelLine.Head(terms.Alien ? "births and deaths" : "births and deaths (all cells here)"));
            lines.Add(PanelLine.Text("births", ch.Births[comp] + " total, " + ch.RecentBirths(comp) + " in the last " + Chronicle.WindowHours + " h"));
            var dl = PanelLine.Text("deaths", ch.Deaths[comp] + " total, " + ch.RecentDeaths(comp) + " in the last " + Chronicle.WindowHours + " h");
            lines.Add(dl);
            string causes = "";
            for (int c = 1; c < CauseInfo.Count; c++) { int n = ch.DeathsByCause[comp * CauseInfo.Count + c]; if (n > 0) causes += (causes.Length > 0 ? ", " : "") + terms.CauseName(c) + " " + n; }
            if (causes.Length > 0) lines.Add(PanelLine.Text("  by cause", causes));

            lines.Add(PanelLine.Head(terms.Alien ? "what flows here" : "substances (per 1000 volume: blood / tissue)"));
            int bp = comp * 3, tp = comp * 3 + 1;
            foreach (int s in KeySubs)
                lines.Add(PanelLine.Text(terms.Substance(s), Conc(w, bp, s) + " / " + Conc(w, tp, s)));
            if (ch.RecipeWindow(comp, S.Glucose, out _, out int ticks) && ticks > 0)
            {
                lines.Add(PanelLine.Head(terms.Alien ? "made (+) or used (-) here, last " + ticks / 60 + " h" : "net production (+) / consumption (-), last " + ticks / 60 + " h (ledger)"));
                foreach (int s in new[] { S.O2, S.CO2, S.Glucose, S.AminoAcid, S.FattyAcid, S.Glycogen, S.StoredFat, S.Urea, S.Lactate })
                {
                    ch.RecipeWindow(comp, s, out long net, out _);
                    if (net != 0) lines.Add(PanelLine.Text(terms.Substance(s), (net > 0 ? "+" : "") + net + "  (" + (net * 60.0 / ticks).ToString("+0;-0;0") + " per h)"));
                }
            }
            lines.Add(PanelLine.Head(terms.Alien ? "lacks" : "local shortages"));
            bool any = false;
            for (int k = 1; k <= 6; k++)
            {
                if (f.WorstNeed[k] <= 0) continue;
                any = true;
                var l = PanelLine.Text(terms.NeedName((Need)k), f.WorstNeed[k] + " of " + f.Residents + " residents near or past critical");
                l.Alarm = true; lines.Add(l);
            }
            if (!any) lines.Add(PanelLine.Text(terms.Alien ? "none" : "none", terms.Alien ? "every resident has what it needs" : "no resident need below comfort"));
            lines.Add(PanelLine.Text(terms.Alien ? "moods" : "resident moods", (f.Residents - f.Distressed - f.Uneasy) + " " + terms.MoodName(Mood.Content) + ", " + f.Uneasy + " " + terms.MoodName(Mood.Uneasy) + ", " + f.Distressed + " " + terms.MoodName(Mood.Distressed)));
            lines.Add(PanelLine.Head(terms.Alien ? "signals" : "signals (tissue pool)"));
            lines.Add(PanelLine.Text("crowding", w.PoolSig[tp * World.NSig + Sig.Crowding].ToString()));
            lines.Add(PanelLine.Text("damage", w.PoolSig[tp * World.NSig + Sig.Damage].ToString()));
            lines.Add(PanelLine.Text("demand", w.PoolSig[tp * World.NSig + Sig.Demand].ToString()));
        }

        static string Largest(TissueFacts f)
        {
            int best = -1, n = 0;
            foreach (var kv in f.Clones) if (kv.Value > n || (kv.Value == n && kv.Key < best)) { n = kv.Value; best = kv.Key; }
            return "clone " + best + " (" + n + ")";
        }

        static string Conc(World w, int pool, int s)
        {
            long v = w.PoolVol[pool];
            return v > 0 ? (w.PoolAmt[pool * World.PS + s] * 1000.0 / v).ToString("0") : "-";
        }

        /// <summary>The organism panel (D4): from the chronicle's latest sample and World.OrganismDead / DeathTick / DeathCause,
        /// CountByType and Ledger.Count0.</summary>
        public static void Organism(World w, Chronicle ch, Terms terms, List<PanelLine> lines)
        {
            lines.Clear();
            lines.Add(PanelLine.Head(terms.Alien ? "The world-body" : "Organism"));
            var st = PanelLine.Text(terms.Alien ? "state" : "status", w.OrganismDead ? (terms.Alien ? "DEAD" : "DEAD") + " at " + CreatureInspector.Clock(w.DeathTick) + ": " + w.DeathCause : "alive, " + CreatureInspector.Clock(w.Tick));
            st.Alarm = w.OrganismDead; lines.Add(st);
            var mood = PanelLine.Text("mood", terms.MoodName(ch.OrganismFace.Mood) + " (" + ch.OrganismWorst + ")");
            mood.Alarm = ch.OrganismFace.Mood != Mood.Content; lines.Add(mood);
            int k = ch.Last;
            lines.Add(PanelLine.Head(terms.Alien ? "the Bright River carries (per 1000)" : "arterial blood (per 1000 volume, % of start)"));
            AddLevel(lines, terms.Substance(S.O2), ch.ArtO2[k], ch.O20);
            AddLevel(lines, terms.Substance(S.Glucose), ch.ArtGlucose[k], ch.Glucose0);
            AddLevel(lines, terms.Substance(S.AminoAcid), ch.ArtAmino[k], ch.Amino0);
            AddLevel(lines, terms.Substance(S.FattyAcid), ch.ArtFatty[k], ch.Fatty0);
            lines.Add(PanelLine.Text(terms.Alien ? "dew in the body" : "body water", ch.BodyWater[k] + " (" + Pct(ch.BodyWater[k], ch.Water0) + ")"));
            var fat = PanelLine.Text(terms.Substance(S.StoredFat), ch.StoredFat[k] + " (" + Pct(ch.StoredFat[k], ch.Fat0) + ")");
            fat.Bar = Mathf.Clamp01(ch.Fat0 > 0 ? ch.StoredFat[k] / (float)ch.Fat0 : 0f); fat.Alarm = fat.Bar < 0.2f; lines.Add(fat);
            lines.Add(PanelLine.Text(terms.Alien ? "heartbeat work" : "pump work (mean)", w.PumpWorkPrev + " (" + Pct(w.PumpWorkPrev, ch.Pump0) + " of start)"));
            lines.Add(PanelLine.Head(terms.Alien ? "creatures by kind (now / at the start)" : "populations (now / start)"));
            var cnt = ch.TypeCounts[k];
            for (int t = 0; t < cnt.Length; t++)
            {
                int c0 = w.Ledger.Count0[t];
                if (c0 <= 0 && cnt[t] <= 0) continue;
                var l = PanelLine.Text("  " + terms.Type(w.Reg.TypeById[t].Name), cnt[t] + " / " + c0);
                l.Alarm = c0 > 0 && cnt[t] * 2 < c0; lines.Add(l);
            }
            if (w.EvoOn && ch.TargetType >= 0)
            {
                var lin = ch.TargetLineage[k];
                lines.Add(PanelLine.Text(terms.Alien ? "Fringefeeder kin" : "target tissue lineages", "reference " + lin[1] + ", variant " + lin[2] + (lin[0] + lin[3] > 0 ? ", other " + (lin[0] + lin[3]) : "") + "; clones " + ch.TargetClones.Count));
            }
        }

        static void AddLevel(List<PanelLine> lines, string label, float v, float v0)
        {
            var l = PanelLine.Text(label, v.ToString("0.0") + " (" + Pct(v, v0) + ")");
            l.Alarm = v0 > 0 && v < 0.5f * v0; lines.Add(l);
        }
    }
}
