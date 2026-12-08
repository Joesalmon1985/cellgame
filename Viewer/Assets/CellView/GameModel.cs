using System.Collections.Generic;
using System.Text;
using Cell.Sim;
using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>A miracle target picked in the viewer: a creature (kernel slot plus its born tick, the identity check the
    /// session uses because slots are reused) or an organ region (local compartment index and kernel compartment id).</summary>
    public struct MiracleTarget
    {
        public int Cell, CellBorn, Local, Comp;
        public static readonly MiracleTarget None = new MiracleTarget { Cell = -1, CellBorn = int.MinValue, Local = -1, Comp = -1 };
        public bool IsCell => Cell >= 0;
        public bool Any => Cell >= 0 || Comp >= 0;

        public static MiracleTarget OfCell(World w, int cell) => new MiracleTarget { Cell = cell, CellBorn = w.BornTickOf(cell), Local = w.PoolOf(cell) / 3, Comp = w.Comps[w.PoolOf(cell) / 3].Id };
        public static MiracleTarget OfRegion(World w, int local) => local < 0 || local >= w.Comps.Length ? None : new MiracleTarget { Cell = -1, CellBorn = int.MinValue, Local = local, Comp = w.Comps[local].Id };
    }

    /// <summary>The miracle toolbar's model (GAME_UI.md): powers, their option choices, and how a toolbar choice plus a target
    /// becomes a <see cref="Command"/>. Plain code so the EditMode tests drive exactly what the UI submits.</summary>
    public static class Miracles
    {
        public static readonly Power[] Toolbar = { Power.Nourish, Power.Hydrate, Power.Oxygenate, Power.Heal, Power.Cleanse, Power.Energise, Power.Inspire, Power.Smite, Power.Bless, Power.Possess };
        public static readonly KeyCode[] Keys = { KeyCode.F2, KeyCode.F3, KeyCode.F4, KeyCode.F5, KeyCode.F6, KeyCode.F7, KeyCode.F8, KeyCode.F9, KeyCode.F10, KeyCode.F11 };
        public static readonly int[] NourishChoices = { S.Glucose, S.AminoAcid, S.FattyAcid };
        public static readonly string[] NourishNames = { "glucose", "amino acids", "fatty acids" };
        public static readonly int[] InspireChoices = { Sig.Insulin, Sig.Epo, Sig.NeuralDrive, Sig.Demand };
        public static readonly string[] InspireNames = { "insulin", "Epo", "nerve drive", "work demand" };

        public static string Name(Power p) => p == Power.Energise ? "Energise" : p.ToString();

        public static string Blurb(Power p)
        {
            switch (p)
            {
                case Power.Nourish: return "Food into an organ's blood (into the gut lumen for the gut), or into one creature.";
                case Power.Hydrate: return "Water into an organ's blood (the gut lumen for the gut), or into one creature.";
                case Power.Oxygenate: return "Oxygen into an organ's blood and tissue, or into one creature.";
                case Power.Heal: return "Repairs damage (never wear) of one creature, or of every damaged creature in an organ.";
                case Power.Cleanse: return "Removes urea, lactate and half the CO2 from an organ.";
                case Power.Energise: return "ATP for one creature, or two hours of ATP for every creature in an organ.";
                case Power.Inspire: return "Raises a signal in an organ: insulin, Epo, nerve drive or work demand.";
                case Power.Smite: return "Destroys one creature, or up to 25000 pathogens in an organ.";
                case Power.Bless: return "Sets a heritable gene of one creature; its daughters inherit it.";
                case Power.Possess: return "Take control of one creature and order its actions.";
                default: return "";
            }
        }

        /// <summary>The powers that only work on an organ / only on a creature.</summary>
        public static bool OrganOnly(Power p) => p == Power.Cleanse || p == Power.Inspire;
        public static bool CreatureOnly(Power p) => p == Power.Bless || p == Power.Possess;
        public static bool HasChoice(Power p) => p == Power.Nourish || p == Power.Inspire || p == Power.Bless;

        /// <summary>The command a toolbar cast submits. option: index into the power's choice list (Nourish substance, Inspire
        /// channel, Bless gene); value: Bless gene value. An organ-only power aimed at a creature goes to the creature's organ.</summary>
        public static Command Build(Power p, MiracleTarget t, int option, int value)
        {
            var c = new Command { Power = p };
            if (p == Power.Nourish) c.Param = NourishChoices[Mathf.Clamp(option, 0, NourishChoices.Length - 1)];
            else if (p == Power.Inspire) c.Param = InspireChoices[Mathf.Clamp(option, 0, InspireChoices.Length - 1)];
            else if (p == Power.Bless) { c.Param = Mathf.Clamp(option, 0, Gene.Count - 1); c.Value = value; }
            else if (p == Power.Smite && !t.IsCell) c.Param = 1;   // pathogens in the organ
            if (OrganOnly(p)) c.Comp = t.Comp;
            else if (t.IsCell) { c.Cell = t.Cell; c.CellBorn = t.CellBorn; }
            else if (!CreatureOnly(p)) c.Comp = t.Comp;
            return c;
        }

        public static string OptionName(Power p, int option)
        {
            if (p == Power.Nourish) return NourishNames[Mathf.Clamp(option, 0, NourishNames.Length - 1)];
            if (p == Power.Inspire) return InspireNames[Mathf.Clamp(option, 0, InspireNames.Length - 1)];
            if (p == Power.Bless) return Gene.Names[Mathf.Clamp(option, 0, Gene.Count - 1)];
            return "";
        }

        public static int OptionCount(Power p) => p == Power.Nourish ? NourishChoices.Length : p == Power.Inspire ? InspireChoices.Length : p == Power.Bless ? Gene.Count : 0;

        /// <summary>A player-facing line for a resolved command.</summary>
        public static string ResultText(Command c)
        {
            string what = c.Power == Power.Order ? "Order " + RuleLabel(c.Param) : Name(c.Power);
            if (c.Status == CmdStatus.Done && c.Power == Power.Order) return what + ": carried out" + (c.Cost > 0 ? " (-" + c.Cost + " power)" : "");
            if (c.Status == CmdStatus.Done) return what + ": " + c.Result + (c.Cost > 0 ? " (-" + c.Cost + " power)" : "");
            if (c.Status == CmdStatus.Rejected) return what + " refused: " + c.Result;
            return what + ": waiting for the next tick";
        }

        /// <summary>"GutLining.ExportGlucose" style rule names as words.</summary>
        public static string RuleLabel(int id)
        {
            string n = GameSession.RuleName(id);
            int dot = n.LastIndexOf('.'); if (dot >= 0 && dot < n.Length - 1) n = n.Substring(dot + 1);
            var sb = new StringBuilder(n.Length + 8);
            for (int i = 0; i < n.Length; i++)
            {
                char ch = n[i];
                if (ch == '_' || ch == '-') { sb.Append(' '); continue; }
                bool prevUpper = i > 0 && char.IsUpper(n[i - 1]);
                if (i > 0 && char.IsUpper(ch) && !prevUpper && n[i - 1] != ' ') sb.Append(' ');
                // words go lower case; acronyms (runs of capitals, e.g. AA, O2) stay as they are
                bool acronym = prevUpper || (i + 1 < n.Length && char.IsUpper(n[i + 1]));
                sb.Append(i == 0 ? char.ToUpperInvariant(ch) : char.IsUpper(ch) && !acronym ? char.ToLowerInvariant(ch) : ch);
            }
            return sb.ToString();
        }
    }

    /// <summary>One legal action of a possessed creature (a rule of its type, in the type's priority order).</summary>
    public struct PossessAction { public int RuleId; public string Label; }

    /// <summary>The possession panel's model: the possessed creature's legal actions and the Order / Release commands.</summary>
    public static class Possession
    {
        public static void Actions(World w, int cell, List<PossessAction> into)
        {
            into.Clear();
            if (cell < 0 || cell >= w.HighWater || !w.IsAlive(cell)) return;
            foreach (int id in w.RuleIdsOf(cell)) into.Add(new PossessAction { RuleId = id, Label = Miracles.RuleLabel(id) });
        }

        public static Command Order(int ruleId) => new Command { Power = Power.Order, Param = ruleId };
        public static Command Release() => new Command { Power = Power.Release };
    }

    /// <summary>Player-facing names and colours of the life stages.</summary>
    public static class Stages
    {
        public static string Name(Stage s) => GameSession.StageNames[(int)s];

        public static string Motto(Stage s)
        {
            switch (s)
            {
                case Stage.Genesis: return "One cell becomes a body in the womb";
                case Stage.Independence: return "Born: the body must breathe, eat and drink for itself";
                case Stage.Growth: return "Youth: the body grows into its strength";
                case Stage.Prosperity: return "Prime of life";
                case Stage.Adversity: return "Middle age: the trials grow harder";
                default: return "Old age: the creatures wear out";
            }
        }

        /// <summary>Ambience tint of the stage (background and vignette).</summary>
        public static Color Tint(Stage s)
        {
            switch (s)
            {
                case Stage.Genesis: return new Color(0.95f, 0.45f, 0.62f);
                case Stage.Independence: return new Color(1f, 0.66f, 0.48f);
                case Stage.Growth: return new Color(0.62f, 0.86f, 0.52f);
                case Stage.Prosperity: return new Color(1f, 0.82f, 0.42f);
                case Stage.Adversity: return new Color(0.95f, 0.45f, 0.3f);
                default: return new Color(0.62f, 0.55f, 0.78f);
            }
        }

        public static Color Background(Stage s)
        {
            var b = Looks.Background; var t = Tint(s);
            return new Color(b.r + t.r * 0.035f, b.g + t.g * 0.03f, b.b + t.b * 0.035f);
        }
    }

    /// <summary>Toasts and cast bursts shown over the world. Animation runs on real time; nothing here touches the kernel.</summary>
    public sealed class GameFeed
    {
        public sealed class Toast { public string Text; public AlertLevel Level; public float Age, Life; public int AtTick, Repeats; public bool Pause; }
        public sealed class Burst { public Vector3 Pos; public int Slot = -1; public float Age, Life = 1.6f; public Color Color; public bool Waiting; public Command Cmd; }

        public readonly List<Toast> Toasts = new List<Toast>();
        public readonly List<Toast> History = new List<Toast>();
        public readonly List<Burst> Bursts = new List<Burst>();
        public const int MaxToasts = 6, MaxHistory = 200;

        public void Add(string text, AlertLevel level, int tick, bool pause = false)
        {
            // a repeat of a message still on screen refreshes it and counts up instead of pushing others out
            for (int i = 0; i < Toasts.Count; i++)
                if (Toasts[i].Text == text && Toasts[i].Level == level)
                {
                    var r = Toasts[i]; r.Repeats++; r.Age = 0f; r.AtTick = tick; Toasts.RemoveAt(i); Toasts.Add(r);
                    return;
                }
            var t = new Toast { Text = text, Level = level, AtTick = tick, Pause = pause, Life = level == AlertLevel.Critical ? 14f : level == AlertLevel.Warning ? 10f : 6f };
            Toasts.Add(t); History.Add(t);
            if (Toasts.Count > MaxToasts) Toasts.RemoveAt(0);
            if (History.Count > MaxHistory) History.RemoveAt(0);
        }

        public void Update(float dt)
        {
            for (int i = Toasts.Count - 1; i >= 0; i--) { Toasts[i].Age += dt; if (Toasts[i].Age > Toasts[i].Life) Toasts.RemoveAt(i); }
            for (int i = Bursts.Count - 1; i >= 0; i--)
            {
                var b = Bursts[i];
                if (b.Waiting && b.Cmd != null && b.Cmd.Status != CmdStatus.Pending) { b.Waiting = false; b.Age = 0f; b.Color = b.Cmd.Status == CmdStatus.Done ? new Color(1f, 0.9f, 0.55f) : new Color(0.75f, 0.45f, 0.5f);
                    if (b.Cmd.Status == CmdStatus.Done) { if (b.Cmd.Power == Power.Possess) MiracleFx.Possessed(b.Pos); else MiracleFx.Cast(b.Cmd.Power, b.Pos, b.Slot >= 0 ? 1.5f : 6f); } }   // Phase 7 organic miracle effects
                b.Age += dt;
                if (!b.Waiting && b.Age > b.Life) Bursts.RemoveAt(i);
                else if (b.Waiting && b.Age > 600f) Bursts.RemoveAt(i);
            }
        }

        public void Clear() { Toasts.Clear(); History.Clear(); Bursts.Clear(); }
    }
}
