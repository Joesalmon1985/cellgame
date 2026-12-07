using System.Collections.Generic;
using System.Text;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>One line of the inspection panel. Bar in [0, 1] (or -1 for none); Crit = where the critical level sits on the bar.</summary>
    public struct PanelLine
    {
        public string Label, Value;
        public float Bar, Crit;
        public bool Header, Alarm;
        public static PanelLine Text(string label, string value) => new PanelLine { Label = label, Value = value, Bar = -1f, Crit = -1f };
        public static PanelLine Head(string label) => new PanelLine { Label = label, Value = "", Bar = -1f, Crit = -1f, Header = true };
        public override string ToString() => Header ? "== " + Label + " ==" : Label + ": " + Value + (Bar >= 0f ? "  [" + new string('#', Mathf.RoundToInt(Bar * 20f)) + new string('.', 20 - Mathf.RoundToInt(Bar * 20f)) + "]" : "");
    }

    /// <summary>Builds the selected creature's panel content from the kernel only (C5). A plain function so tests can compare it
    /// with World / Observer values.</summary>
    public static class CreatureInspector
    {
        public const int TicksPerDay = 1440;

        public static string Clock(int ticks)
        {
            if (ticks < 0) return "-";
            int d = ticks / TicksPerDay, h = ticks % TicksPerDay / 60, m = ticks % 60;
            return d + "d " + h.ToString("00") + "h " + m.ToString("00") + "m";
        }

        static string AreaName(int pool) => (AreaKind)(pool % 3) == AreaKind.Blood ? "blood" : (AreaKind)(pool % 3) == AreaKind.Tissue ? "tissue" : "exterior";

        static PanelLine NeedLine(Terms terms, Need need, float comfort, string value, bool checkedNeed)
        {
            var l = PanelLine.Text(terms.NeedName(need) + " need", checkedNeed ? value : value + " (not checked for this type)");
            l.Bar = Mathf.Clamp01((comfort + 1f) * 0.5f); l.Crit = 0.5f; l.Alarm = comfort < 0f;
            return l;
        }

        /// <summary>Fills lines with the creature in kernel slot s (must be alive). Reads World.CType, CPool, Inv, CDamage, CAge,
        /// CDeathAge, CBornTick, CLastCause, CLineage, CClone, CGene, EvoOn, BodyPermille, PoolSig; Observer.Uid, ParentUid,
        /// Children, LastRule, LastFn, LastTick, SkippedSpec; Registry type budgets and rule names.</summary>
        public static void Build(World w, Observer o, Terms terms, int s, List<PanelLine> lines, string animation = null)
        {
            lines.Clear();
            int t = w.CType[s];
            var td = t >= 0 && t < w.Reg.TypeById.Length ? w.Reg.TypeById[t] : null;
            string tname = td != null ? td.Name : "type " + t;
            int pool = w.CPool[s];
            lines.Add(PanelLine.Head(terms.Type(tname)));
            lines.Add(PanelLine.Text("uid", o.Uid[s].ToString()));
            lines.Add(PanelLine.Text("slot", s.ToString()));
            lines.Add(PanelLine.Text("type", terms.Type(tname) + " [" + tname + ", id " + t + "]"));
            string comp = pool / 3 < w.Comps.Length ? w.Comps[pool / 3].Name : "?";
            lines.Add(PanelLine.Text("region", terms.Region(comp) + ", " + AreaName(pool) + " (pool " + pool + ")"));
            if (w.EvoOn)
            {
                lines.Add(PanelLine.Text("lineage", w.CLineage[s].ToString()));
                lines.Add(PanelLine.Text("clone", w.CClone[s].ToString()));
            }
            else { lines.Add(PanelLine.Text("lineage", "no evolution in this run")); lines.Add(PanelLine.Text("clone", "no evolution in this run")); }
            long par = o.ParentUid[s];
            string parTxt = "none (fixture cell or alive when observing began)";
            if (par >= 0)
            {
                int ps = -1;
                for (int i = 0; i < w.High; i++) if (o.Uid[i] == par && w.CAlive[i] != 0) { ps = i; break; }
                parTxt = par + (ps >= 0 ? " (alive, slot " + ps + ")" : " (no longer alive)");
            }
            lines.Add(PanelLine.Text("parent uid", parTxt));
            lines.Add(PanelLine.Text("children", o.Children[s].ToString()));
            lines.Add(PanelLine.Text("age", Clock(w.CAge[s]) + " (" + w.CAge[s] + " ticks)"));
            lines.Add(PanelLine.Text("expected lifespan", w.CDeathAge[s] > 0 ? Clock(w.CDeathAge[s]) + " (" + w.CDeathAge[s] + " ticks)" : "no age limit"));
            lines.Add(PanelLine.Text("born", w.CBornTick[s] >= 0 ? "tick " + w.CBornTick[s] : "at the start"));
            int lr = o.LastRule[s];
            string act = "none yet";
            if (lr >= 0)
            {
                string rn = w.Reg.Rules.Has(lr) ? w.Reg.Rules.Get(lr).Name : "rule " + lr;
                act = rn + " (" + terms.FnName(o.LastFn[s]) + "), " + (w.Tick - o.LastTick[s]) + " ticks ago";
            }
            else if (td != null && td.Light) act = "rides the blood (light cell, no rules)";
            lines.Add(PanelLine.Text("current action", act));
            if (animation != null) lines.Add(PanelLine.Text("animation", animation));
            lines.Add(PanelLine.Text("last rule id", lr.ToString()));
            lines.Add(PanelLine.Text("skipped specialist work", o.SkippedSpec[s] >= 0 ? (w.Tick - o.SkippedSpec[s]) + " ticks ago" : "never"));

            // needs and mood
            var lv = td != null && td.B != null ? NeedLevels.Of(td.B) : default;
            Wellbeing.Read(w, s, out var v);
            var wb = Wellbeing.Judge(v, lv);
            lines.Add(PanelLine.Head("needs"));
            var mood = PanelLine.Text("mood", terms.MoodName(wb.Mood) + ", wellbeing " + wb.Wellbeing.ToString("0.00") +
                (wb.Worst != Need.None && wb.WorstComfort < 1f ? ", worst need " + terms.NeedName(wb.Worst) : ", no need short"));
            mood.Alarm = wb.Mood == Mood.Distressed;
            lines.Add(mood);
            lines.Add(NeedLine(terms, Need.Energy, wb.Energy, terms.Substance(S.ATP) + " " + v.Atp + ", critical below " + lv.AtpCrit + (lv.AtpIsUpkeep ? " (upkeep per tick)" : ""), lv.AtpCrit > 0));
            lines.Add(NeedLine(terms, Need.Oxygen, wb.Oxygen, terms.Substance(S.O2) + " " + v.O2 + ", critical below " + lv.O2Crit, lv.O2Crit > 0));
            lines.Add(NeedLine(terms, Need.Nutrition, wb.Nutrition, "body " + v.BodyPermille + " permille of design, critical below " + lv.NutCrit, lv.NutCrit > 0));
            lines.Add(NeedLine(terms, Need.Hydration, wb.Hydration, terms.Substance(S.Water) + " " + v.Water + ", critical below " + lv.WaterCrit, lv.WaterCrit > 0));
            lines.Add(NeedLine(terms, Need.Waste, wb.Waste, terms.Substance(S.CO2) + " " + v.CO2 + "/" + lv.CO2Crit + ", " + terms.Substance(S.Lactate) + " " + v.Lactate + "/" + lv.LactateCrit +
                ", " + terms.Substance(S.Urea) + " " + v.Urea + "/" + lv.UreaCrit + " (critical above)", lv.CO2Crit > 0 || lv.LactateCrit > 0 || lv.UreaCrit > 0));
            lines.Add(NeedLine(terms, Need.Integrity, wb.Integrity, "local damage signal " + v.DamageSignal + ", critical above " + lv.IntegrityCrit, lv.IntegrityCrit > 0));
            var ns = new StringBuilder();
            for (int k = 0; k < Terms.NotSimulated.Length; k++) { if (k > 0) ns.Append(", "); ns.Append(terms.NotSimulatedName(k)); }
            lines.Add(PanelLine.Text("not simulated (held fixed)", ns.ToString()));
            var dl = PanelLine.Text("damage", w.CDamage[s] + " of " + Budget.DamageMax);
            dl.Bar = Mathf.Clamp01(w.CDamage[s] / (float)Budget.DamageMax); dl.Alarm = w.CDamage[s] > 0;
            lines.Add(dl);
            lines.Add(PanelLine.Text("last cause", terms.CauseName(w.CLastCause[s])));

            lines.Add(PanelLine.Head("inventory"));
            for (int k = 0; k < S.CellSlots; k++) lines.Add(PanelLine.Text(terms.Substance(k), w.Inv[s * World.CS + k].ToString()));

            lines.Add(PanelLine.Head("heritable parameters"));
            if (w.EvoOn) for (int g = 0; g < Gene.Count; g++) lines.Add(PanelLine.Text(Gene.Names[g], w.CGene[s * Gene.Count + g].ToString()));
            else lines.Add(PanelLine.Text("genes", "no evolution in this run"));
        }

        public static string Find(List<PanelLine> lines, string label)
        {
            for (int i = 0; i < lines.Count; i++) if (!lines[i].Header && lines[i].Label == label) return lines[i].Value;
            return null;
        }

        public static string ToText(List<PanelLine> lines)
        {
            var sb = new StringBuilder();
            foreach (var l in lines) sb.AppendLine(l.ToString());
            return sb.ToString();
        }
    }

    /// <summary>The observer's selected creature (C5): identity by uid; follows death through the observer's Death event and then
    /// keeps the panel on the corpse's last values.</summary>
    public sealed class Selection
    {
        public int Slot = -1;
        public long Uid = -1;
        public bool Follow;
        public bool Dead { get; private set; }
        public int DeathCause { get; private set; }
        public int DeathTick { get; private set; }
        public readonly List<PanelLine> Lines = new List<PanelLine>();
        public bool Has => Slot >= 0;

        public void Select(int slot, long uid) { Slot = slot; Uid = uid; Dead = false; Lines.Clear(); }
        public void Clear() { Slot = -1; Uid = -1; Dead = false; Follow = false; Lines.Clear(); }

        /// <summary>Notes the death of the selected creature (Observer Death event: A = cause).</summary>
        public void ApplyEvents(List<ObsEvent> events)
        {
            if (Slot < 0 || Dead) return;
            for (int i = 0; i < events.Count; i++)
                if (events[i].Kind == ObsKind.Death && events[i].Uid == Uid) { Dead = true; DeathCause = events[i].A; DeathTick = events[i].Tick; }
        }

        /// <summary>Rebuilds the panel while alive; once dead keeps the last values and adds the death line.</summary>
        public void Refresh(World w, Observer o, Terms terms, CreaturePopulation pop = null)
        {
            if (Slot < 0) return;
            if (!Dead && (Slot >= w.High || w.CAlive[Slot] == 0 || o.Uid[Slot] != Uid)) { Dead = true; DeathTick = w.Tick; DeathCause = -1; }
            if (!Dead) { CreatureInspector.Build(w, o, terms, Slot, Lines, pop != null ? pop.AnimLabel(Slot) : null); return; }
            if (Lines.Count > 0 && Lines[0].Label.StartsWith("DIED")) return;
            var l = PanelLine.Head("DIED at tick " + DeathTick + ": " + (DeathCause >= 0 ? terms.CauseName(DeathCause) : "cause not seen") + " (last values below)");
            l.Alarm = true;
            Lines.Insert(0, l);
        }
    }
}
