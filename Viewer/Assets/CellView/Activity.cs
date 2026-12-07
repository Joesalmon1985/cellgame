using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Procedural activity primitives (V6 A1). Every kernel rule maps to one through <see cref="ActivityTable"/>; the
    /// creature shader plays the body part (ActKind gesture) and <see cref="Effects"/> the particles of what really moved.</summary>
    public enum Prim : byte
    {
        None = 0, Absorb, Release, Digest, Build, Store, Mobilise, Contract, Migrate, Secrete, Nerve, Attack, Repair, Divide, Shed, Morph, Exchange,
    }

    /// <summary>One rule's presentation, derived only from the rule definition in the registry (Fn, Slot, Target, TargetComp,
    /// Channel, Recipe, Burst): what was taken from where and released to where.</summary>
    public struct ActRow
    {
        public Prim P;
        public Fn Fn;
        public ActKind Gesture;
        /// <summary>Pool substance the rule moves across the membrane (Absorb, Transport), else -1. Metabolise, Synthesise and
        /// Store convert inside the cell: nothing crosses, so they emit no particles.</summary>
        public int Substance;
        /// <summary>Signal channel the rule emits (Signal, Connect), else -1.</summary>
        public int Signal;
        public Target Target;
        public int TargetComp;
        /// <summary>True: from the creature to the target (release, signal); false: from the source into the creature.</summary>
        public bool Outward;
        public string Name;
        public bool Known;
    }

    /// <summary>The single activity table (V6 A1, A2): rule id -> primitive, moved substance, direction. Built from the
    /// registry's rule definitions, so every registered rule is covered and a new rule maps by its function.</summary>
    public static class ActivityTable
    {
        /// <summary>Pseudo-rule for the passive O2 exchange of a light cell (red cell loading in the lung, unloading in organs;
        /// kernel Engine.Exchange and RedCellUnload, seen as a change of World.Inv[O2] between ticks). Not a kernel rule.</summary>
        public const int ExchangeO2 = -1000;

        static ActRow[] rows; static Registry builtFor;

        public static ActRow[] For(Registry reg)
        {
            if (rows == null || builtFor != reg)
            {
                int max = 0; foreach (var r in reg.Rules.All) max = Mathf.Max(max, r.Id);
                var a = new ActRow[max + 1];
                foreach (var r in reg.Rules.All) a[r.Id] = Of(reg, r);
                rows = a; builtFor = reg;
            }
            return rows;
        }

        public static bool TryGet(Registry reg, int rule, out ActRow row)
        {
            if (rule == ExchangeO2) { row = new ActRow { P = Prim.Exchange, Fn = Fn.None, Gesture = ActKind.Absorb, Substance = S.O2, Signal = -1, Target = Target.PairedPool, Name = "O2 exchange (passive)", Known = true }; return true; }
            var t = For(reg);
            if (rule < 0 || rule >= t.Length || !t[rule].Known) { row = default; return false; }
            row = t[rule]; return true;
        }

        /// <summary>The mapping, from the rule definition only.</summary>
        public static ActRow Of(Registry reg, Rule r)
        {
            var a = new ActRow { Fn = r.Fn, Gesture = (ActKind)(byte)r.Fn, Substance = -1, Signal = -1, Target = r.Target, TargetComp = r.TargetComp, Name = r.Name, Known = true };
            switch (r.Fn)
            {
                case Fn.Absorb: a.P = Prim.Absorb; a.Substance = S.SubstanceOfSlot(r.Slot); break;
                case Fn.Transport: a.P = Prim.Release; a.Substance = S.SubstanceOfSlot(r.Slot); a.Outward = true; break;
                case Fn.Metabolise: a.P = Prim.Digest; break;
                case Fn.Synthesise: a.P = Prim.Build; break;
                case Fn.Store:
                {
                    // a Store recipe that makes glycogen or stored fat stores; one that uses them up (or makes glucose) mobilises
                    var rec = r.Recipe >= 0 && r.Recipe < reg.RecipeById.Length ? reg.RecipeById[r.Recipe] : null;
                    bool stores = false;
                    if (rec != null) foreach (var o in rec.OutSlot) if (o == S.Glycogen || o == S.StoredFat) stores = true;
                    a.P = stores ? Prim.Store : Prim.Mobilise;
                    break;
                }
                case Fn.Move: a.P = r.Target == Target.OwnPool ? Prim.Contract : Prim.Migrate; break;
                case Fn.Signal: a.P = Prim.Secrete; a.Signal = r.Channel; a.Outward = true; break;
                case Fn.Connect: a.P = Prim.Nerve; a.Signal = r.Channel; a.Outward = true; break;
                case Fn.Defend: a.P = Prim.Attack; break;
                case Fn.Repair: a.P = Prim.Repair; break;
                case Fn.Divide: a.P = Prim.Divide; break;
                case Fn.Differentiate: a.P = r.Burst > 0 ? Prim.Shed : Prim.Morph; break;
                default: a.Known = false; break;
            }
            return a;
        }

        /// <summary>Particle colour (rgb) and emission strength (a) of a pool substance.</summary>
        public static Vector4 SubstanceColor(int s)
        {
            switch (s)
            {
                case S.O2: return new Vector4(0.3f, 0.6f, 1.0f, 1.25f);          // luminous blue
                case S.Glucose: return new Vector4(1.0f, 0.62f, 0.15f, 1.0f);     // amber globules
                case S.AminoAcid: return new Vector4(0.5f, 0.8f, 0.35f, 0.8f);   // small organic motes
                case S.FattyAcid: return new Vector4(1.0f, 0.85f, 0.25f, 0.85f);    // yellow oily droplets
                case S.Water: return new Vector4(0.55f, 0.75f, 0.95f, 0.55f);         // clear blue
                case S.Urea: return new Vector4(0.42f, 0.36f, 0.2f, 0.25f);       // dark, discoloured
                case S.CO2: return new Vector4(0.3f, 0.3f, 0.34f, 0.2f);
                case S.Lactate: return new Vector4(0.9f, 0.45f, 0.55f, 0.7f);
                case S.Mineral: return new Vector4(0.75f, 0.75f, 0.7f, 0.45f);
                default: return new Vector4(0.8f, 0.8f, 0.8f, 0.6f);
            }
        }

        /// <summary>Bioluminescent spark colour of a signal channel.</summary>
        public static Vector4 SignalColor(int ch)
        {
            switch (ch)
            {
                case Sig.Insulin: return new Vector4(1.0f, 0.8f, 0.3f, 1.6f);
                case Sig.Epo: return new Vector4(1.0f, 0.3f, 0.35f, 1.6f);
                case Sig.NeuralDrive: return new Vector4(0.35f, 0.9f, 1.0f, 1.8f);
                case Sig.Morphogen: return new Vector4(0.75f, 0.45f, 1.0f, 1.6f);
                case Sig.Damage: return new Vector4(1.0f, 0.4f, 0.2f, 1.4f);
                default: return new Vector4(0.85f, 0.85f, 1.0f, 1.4f);
            }
        }
    }

    /// <summary>Short-lived particles of real resource movement and signalling (V6 A2): a bounded ring (the oldest particle is
    /// reused when full), so effects never build a backlog. Each particle flies from a start to an end point on an arc.
    /// Kind: 0 droplet (substance), 1 spark (signal), 2 dark mote (pathogen).</summary>
    public sealed class Effects
    {
        public const int Cap = 2046;
        public readonly Vector3[] From = new Vector3[Cap], To = new Vector3[Cap];
        public readonly float[] Start = new float[Cap], Dur = new float[Cap], Size = new float[Cap], Arc = new float[Cap];
        public readonly Vector4[] Col = new Vector4[Cap];
        public readonly byte[] Kind = new byte[Cap];
        int head;
        public long Emitted, Overwritten;
        /// <summary>Particles emitted per pool substance (0..10) and per signal channel (12 + channel).</summary>
        public readonly long[] ByWhat = new long[12 + Sig.Count];
        /// <summary>Test hook: (slot, rule, what) for every emission; what = substance, or 12 + signal channel.</summary>
        public System.Action<int, int, int> Log;

        public void Clear() { for (int i = 0; i < Cap; i++) Dur[i] = 0f; head = 0; }

        public void Emit(float now, Vector3 a, Vector3 b, Vector4 col, float dur, float size, float arc, byte kind)
        {
            int i = head; head = (head + 1) % Cap;
            if (Dur[i] > 0f && now < Start[i] + Dur[i]) Overwritten++;
            From[i] = a; To[i] = b; Start[i] = now; Dur[i] = dur; Size[i] = size; Arc[i] = arc; Col[i] = col; Kind[i] = kind;
            Emitted++;
        }

        /// <summary>Particles alive at time `now` (also counts ones waiting for their staggered start).</summary>
        public int Alive(float now)
        {
            int n = 0;
            for (int i = 0; i < Cap; i++) if (Dur[i] > 0f && now < Start[i] + Dur[i]) n++;
            return n;
        }
    }
}
