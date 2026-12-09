using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>U1 (GAMEPLAY.md 3-H): the campaign's speed ladder for Decrease / Increase Speed. Step 0 is zero (paused); then
    /// one tick every 20, 10 and 5 real seconds; then faster up to max. Cosmetic animation runs on real time at every step,
    /// including zero. Applied to the host through Paused, SpeedIndex and, for steps the speed table lacks, TpsOverride. The
    /// current step is always read back from the host, so pause menus and decisions never leave it stale.</summary>
    public static class CampaignSpeed
    {
        /// <summary>Ticks per real second per step: 0 = paused, -1 = max (one tick is one simulated minute).</summary>
        public static readonly float[] Ladder = { 0f, 0.05f, 0.1f, 0.2f, 0.5f, 1f, 4f, 15f, 60f, 240f, -1f };
        /// <summary>The step a new campaign starts at: one tick a second.</summary>
        public const int Start = 5;
        public static int Max => Ladder.Length - 1;

        public static int StepOf(SimHost h)
        {
            if (h.Paused) return 0;
            if (h.IsMaxSpeed) return Max;
            float tps = h.SpeedTps; int best = 1; float bd = float.MaxValue;
            for (int i = 1; i < Max; i++) { float d = Mathf.Abs(Ladder[i] - tps); if (d < bd) { bd = d; best = i; } }
            return best;
        }

        public static void Apply(SimHost h, int step)
        {
            step = Mathf.Clamp(step, 0, Max);
            if (step == 0) { h.Paused = true; return; }
            h.CancelStep(); h.ClearAlertStop();
            float tps = Ladder[step];
            int idx = tps < 0f ? SimHost.Speeds.Length - 1 : System.Array.IndexOf(SimHost.Speeds, tps);
            if (idx >= 0) { h.SpeedIndex = idx; h.TpsOverride = 0f; }
            else
            {
                // a step the speed table lacks (one tick every 5 s): the nearest slower entry, overridden
                int k = 0; for (int i = 0; i < SimHost.Speeds.Length; i++) if (SimHost.Speeds[i] > 0f && SimHost.Speeds[i] <= tps) k = i;
                h.SpeedIndex = k; h.TpsOverride = tps;
            }
            h.Paused = false;
        }

        public static string Label(int step)
        {
            float t = Ladder[Mathf.Clamp(step, 0, Max)];
            if (t == 0f) return "paused";
            if (t < 0f) return "fastest";
            if (t < 1f) return "one moment every " + Mathf.RoundToInt(1f / t) + " s";
            return "x" + t.ToString("0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Real seconds between ticks at a step (0 for paused and max).</summary>
        public static float SecondsPerTick(int step) { float t = Ladder[Mathf.Clamp(step, 0, Max)]; return t > 0f ? 1f / t : 0f; }
    }

    /// <summary>U1: the views Change View cycles through. A view is the whole-world overview, a region, or (a later agent) a
    /// creature in first person.</summary>
    public enum ViewKind : byte { Overview = 0, Region = 1, FirstPerson = 2 }

    public struct ViewEntry
    {
        public ViewKind Kind;
        /// <summary>Layout region (local compartment index) for Region views; -1 otherwise.</summary>
        public int Region;
        /// <summary>Creature slot and observer uid for FirstPerson views; -1 otherwise.</summary>
        public int Slot; public long Uid;
        public static ViewEntry Overview => new ViewEntry { Kind = ViewKind.Overview, Region = -1, Slot = -1, Uid = -1 };
        public static ViewEntry OfRegion(int r) => new ViewEntry { Kind = ViewKind.Region, Region = r, Slot = -1, Uid = -1 };
        public static ViewEntry OfCreature(int slot, long uid) => new ViewEntry { Kind = ViewKind.FirstPerson, Region = -1, Slot = slot, Uid = uid };
        public override string ToString() => Kind == ViewKind.Region ? "region " + Region : Kind == ViewKind.FirstPerson ? "first person uid " + Uid : "overview";
    }

    /// <summary>U1 view-stack hook (for the first-person agent): the current view and the views it was entered from. Change View
    /// replaces the current overview/region view; a first-person view is pushed on top, and Change View (or the creature's
    /// death) pops back to the view below it.</summary>
    public sealed class ViewStack
    {
        readonly List<ViewEntry> stack = new List<ViewEntry> { ViewEntry.Overview };
        public ViewEntry Current => stack[stack.Count - 1];
        public int Depth => stack.Count;
        public void Reset() { stack.Clear(); stack.Add(ViewEntry.Overview); }
        /// <summary>Replaces the current view (Change View between overview and regions).</summary>
        public void Replace(ViewEntry v) { stack[stack.Count - 1] = v; }
        /// <summary>Enters a view on top of the current one (first person).</summary>
        public void Push(ViewEntry v) { stack.Add(v); }
        /// <summary>"Return to the previous view": drops the current view if there is one below it. Returns the new current view.</summary>
        public ViewEntry Back() { if (stack.Count > 1) stack.RemoveAt(stack.Count - 1); return Current; }
    }

    /// <summary>U1: which regions Change View offers. A region is developed when the embryo growth state (Growth.cs, U2) shows
    /// it as a recognisable organ (stage 4 and up), it has live residents (OrganLife), and it is not a blood trunk. Regions
    /// join the cycle as they become recognisable.</summary>
    public static class CampaignViews
    {
        public const float FormedAt = EmbryoGrowth.Recognisable;

        public static void Developed(ViewerApp app, List<int> into)
        {
            into.Clear();
            var L = app.Layout; var last = app.Living.Organs.Last;
            for (int r = 0; r < L.Regions.Length; r++)
            {
                var reg = L.Regions[r];
                if (reg.IsTrunk || r >= L.Stage.Length || L.Stage[r] < FormedAt) continue;
                if (r >= last.Length || last[r].Cells <= 0) continue;
                into.Add(r);
            }
        }

        /// <summary>The view after the current one: overview, then each developed region in layout order, then overview again.
        /// A current region that is no longer listed continues with the next listed region after it.</summary>
        public static ViewEntry Next(ViewEntry current, List<int> developed)
        {
            if (developed.Count == 0) return ViewEntry.Overview;
            if (current.Kind != ViewKind.Region) return ViewEntry.OfRegion(developed[0]);
            for (int i = 0; i < developed.Count; i++) if (developed[i] > current.Region) return ViewEntry.OfRegion(developed[i]);
            return ViewEntry.Overview;
        }
    }

    /// <summary>U1: the four bottom buttons against a pending decision. Buttons 0-2 are the miracles in the kernel's order (fewer
    /// may be offered: the rest are blank); button 3 is Do Nothing (the decision's last option).</summary>
    public static class DecisionButtons
    {
        public const int Count = 4;
        /// <summary>The decision option a button answers with, or -1 for a blank button.</summary>
        public static int OptionOf(Decision d, int button)
        {
            if (d == null || button < 0 || button >= Count) return -1;
            if (button == Count - 1) return d.NothingIndex;
            return button < d.NothingIndex ? button : -1;
        }
    }

    /// <summary>U1: answering a pending decision from the four buttons. The kernel does the work (GameSession.CanAfford, Decide:
    /// a miracle goes through Submit, is costed and booked to Iface.Divine); the host then resumes at the given ladder step.</summary>
    public static class CampaignControl
    {
        /// <summary>Answers with a button. A blank or unaffordable button changes nothing, costs nothing and returns false.</summary>
        public static bool Answer(SimHost h, int button, int resumeStep, out DecisionOption chosen)
        {
            chosen = null;
            var g = h.Game;
            var d = g != null ? g.PendingDecision : null;
            int opt = DecisionButtons.OptionOf(d, button);
            if (opt < 0 || !g.CanAfford(opt)) return false;
            if (!g.Decide(opt)) return false;
            chosen = d.Options[opt];
            CampaignSpeed.Apply(h, resumeStep);
            return true;
        }
    }

    /// <summary>U1 / C6: what the campaign shows for a selected creature: its name (CreatureNames.Of(campaign seed, observer uid))
    /// and a few plain facts. Reads the kernel only.</summary>
    public static class CreatureFacts
    {
        public static string Name(ulong seed, Observer o, int slot) => CreatureNames.Of(seed, o.Uid[slot]);

        public static string Type(World w, Terms terms, int slot)
        {
            var td = w.Reg.TypeById[w.TypeIdOf(slot)];
            return terms.Type(td != null ? td.Name : "creature");
        }

        /// <summary>Age as the player reads it: campaign days and hours of the creature's own life.</summary>
        public static string Age(World w, int slot)
        {
            int a = w.CAge[slot];
            int d = a / Budget.TicksPerDay, h = a % Budget.TicksPerDay / 60;
            return d > 0 ? d + (d == 1 ? " day " : " days ") + h + " h old" : h > 0 ? h + " h old" : "newborn";
        }

        public static string Doing(World w, Observer o, int slot)
        {
            int lr = o.LastRule[slot];
            var td = w.Reg.TypeById[w.TypeIdOf(slot)];
            if (lr < 0) return td != null && td.Light ? "riding the blood" : "resting";
            int ago = w.Tick - o.LastTick[slot];
            string what = Miracles.RuleLabel(lr).ToLowerInvariant();
            return ago <= 2 ? what : what + " (a while ago)";
        }

        public static string Needs(World w, Terms terms, int slot)
        {
            var td = w.Reg.TypeById[w.TypeIdOf(slot)];
            var lv = td != null && td.B != null ? NeedLevels.Of(td.B) : default;
            Wellbeing.Read(w, slot, out var v);
            var wb = Wellbeing.Judge(v, lv);
            string mood = terms.MoodName(wb.Mood);
            return wb.Worst != Need.None && wb.WorstComfort < 1f ? mood + ", short of " + terms.NeedName(wb.Worst).ToLowerInvariant() : mood + ", wants for nothing";
        }

        /// <summary>One short line of facts: type, age, what it is doing, needs.</summary>
        public static string Line(World w, Observer o, Terms terms, int slot) =>
            Type(w, terms, slot) + "  ·  " + Age(w, slot) + "  ·  " + Doing(w, o, slot) + "  ·  " + Needs(w, terms, slot);
    }
}
