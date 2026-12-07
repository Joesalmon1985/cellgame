using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    public enum OverlayMode : byte { Off = 0, Lineage = 1, Specialist = 2, CrowdSense = 3, Age = 4, Children = 5, Reserves = 6, WorstNeed = 7, Damage = 8 }

    /// <summary>Optional second channel of an overlay: a skin pattern id per creature (0 none, 1 stripes, 2 spots, 3 rings).</summary>
    public interface ICreaturePattern { float PatternFor(World w, int slot); }

    public struct LegendEntry { public Color Color; public string Bio, Alien; }

    /// <summary>Colour overlays (D2) through the renderer's <see cref="ICreatureOverlay"/> hook. Every colour is a pure function
    /// of kernel values for the creature, named per mode. No allocation per call.</summary>
    public sealed class CreatureOverlay : ICreatureOverlay, ICreaturePattern
    {
        public OverlayMode Mode;
        public Observer Obs;      // children count (Observer.Children)
        public bool Enabled => Mode != OverlayMode.Off;
        readonly NeedLevels[] levels;
        readonly int[] lifespan, reserveDesign;

        public CreatureOverlay(World w, Observer o)
        {
            Obs = o;
            int nt = w.Reg.TypeById.Length;
            levels = new NeedLevels[nt]; lifespan = new int[nt]; reserveDesign = new int[nt];
            for (int t = 0; t < nt; t++)
            {
                var td = w.Reg.TypeById[t];
                if (td == null || td.B == null) continue;
                levels[t] = NeedLevels.Of(td.B);
                lifespan[t] = td.B.LifespanTicks;
                reserveDesign[t] = ReserveOf(td.B.Start);
            }
        }

        public static readonly string[] ModeNames = { "type (off)", "lineage", "specialist gene", "crowd_sense gene", "age", "children", "reserves", "worst need", "damage" };
        public static readonly string[] ModeNamesAlien = { "kind (off)", "kin-line", "sharing", "crowd-heeding", "age", "offspring", "stores", "worst lack", "wounds" };

        // ---------------- pure colour functions ----------------

        public static readonly Color Untracked = new Color(0.42f, 0.40f, 0.43f);
        public static readonly Color ReferenceGreen = new Color(0.20f, 0.78f, 0.30f);
        public static readonly Color VariantPurple = new Color(0.62f, 0.22f, 0.92f);

        /// <summary>Base hue of a founder lineage: 1 reference = green, 2 variant = purple, others by golden-angle hue.</summary>
        public static Color LineageBase(int lineage)
        {
            if (lineage <= 0) return Untracked;
            if (lineage == 1) return ReferenceGreen;
            if (lineage == 2) return VariantPurple;
            float h = Mathf.Repeat(0.11f + lineage * 0.618034f, 1f);
            return Color.HSVToRGB(h, 0.75f, 0.85f);
        }

        /// <summary>Lineage colour with a clone shade: the founder clone of a lineage is the base hue; every other clone id gets
        /// its own brightness and a small hue shift (golden-ratio steps of the clone id, so a mutant differs from its parent).</summary>
        public static Color LineageColor(int lineage, int clone, bool founderClone)
        {
            var c = LineageBase(lineage);
            if (lineage <= 0 || founderClone) return c;
            float f = Mathf.Repeat(clone * 0.618034f, 1f);
            Color.RGBToHSV(c, out float h, out float s, out float v);
            h = Mathf.Repeat(h + (f - 0.5f) * 0.14f, 1f);
            v = Mathf.Clamp01(0.45f + 0.55f * Mathf.Repeat(f * 2.3f + 0.17f, 1f));
            s = Mathf.Clamp01(s * (0.7f + 0.3f * f));
            return Color.HSVToRGB(h, s, v);
        }

        /// <summary>Gene ramp: 0 red (does nothing for others) - 500 amber - 1000 green (reference); above 1000 cyan.</summary>
        public static Color GeneRamp(int permille)
        {
            float x = permille / 1000f;
            if (x <= 0.5f) return Color.Lerp(new Color(0.95f, 0.12f, 0.10f), new Color(1.0f, 0.70f, 0.10f), x * 2f);
            if (x <= 1f) return Color.Lerp(new Color(1.0f, 0.70f, 0.10f), new Color(0.20f, 0.85f, 0.30f), (x - 0.5f) * 2f);
            return Color.Lerp(new Color(0.20f, 0.85f, 0.30f), new Color(0.15f, 0.75f, 1.0f), Mathf.Clamp01(x - 1f));
        }

        /// <summary>0..1 ramp: dark violet - red - yellow - white (age, children, damage).</summary>
        public static Color Heat(float x)
        {
            x = Mathf.Clamp01(x);
            if (x < 0.33f) return Color.Lerp(new Color(0.18f, 0.10f, 0.45f), new Color(0.85f, 0.15f, 0.20f), x / 0.33f);
            if (x < 0.66f) return Color.Lerp(new Color(0.85f, 0.15f, 0.20f), new Color(1.0f, 0.82f, 0.15f), (x - 0.33f) / 0.33f);
            return Color.Lerp(new Color(1.0f, 0.82f, 0.15f), new Color(1f, 1f, 0.92f), (x - 0.66f) / 0.34f);
        }

        /// <summary>Reserve ramp: 0 empty red - 1 design yellow-green - 2 x design cyan.</summary>
        public static Color ReserveRamp(float r)
        {
            if (r < 1f) return Color.Lerp(new Color(0.9f, 0.1f, 0.1f), new Color(0.65f, 0.9f, 0.25f), Mathf.Clamp01(r));
            return Color.Lerp(new Color(0.65f, 0.9f, 0.25f), new Color(0.2f, 0.85f, 1f), Mathf.Clamp01(r - 1f));
        }

        public static readonly Color[] NeedColors =
        {
            new Color(0.35f, 0.55f, 0.40f),   // none: content, muted green
            new Color(1.0f, 0.85f, 0.15f),    // energy
            new Color(0.25f, 0.45f, 1.0f),    // oxygen
            new Color(0.95f, 0.50f, 0.10f),   // nutrition
            new Color(0.30f, 0.90f, 0.95f),   // hydration
            new Color(0.55f, 0.85f, 0.15f),   // waste
            new Color(0.95f, 0.15f, 0.30f),   // integrity
        };

        /// <summary>Design reserves of a type: ATP + Glycogen + StoredFat in its starting inventory (TypeBudget.Start).</summary>
        static int ReserveOf(int[] start)
        {
            int n = 0;
            for (int i = 0; i + 1 < start.Length; i += 2)
                if (start[i] == S.ATP || start[i] == S.Glycogen || start[i] == S.StoredFat) n += start[i + 1];
            return n;
        }

        /// <summary>The overlay colour for one live creature: rgb and strength. Reads per mode: lineage World.CLineage, CClone,
        /// Clones[c].Parent (founder clone = no parent); specialist / crowd_sense World.CGene; age World.CAge against TypeBudget.LifespanTicks; children
        /// Observer.Children; reserves World.Inv[ATP + Glycogen + StoredFat] against the type's design (TypeBudget.Start);
        /// worst need Wellbeing.OfCellWith (World.Inv, BodyPermille, PoolSig, CDamage); damage World.CDamage / Budget.DamageMax.</summary>
        public static Vector4 Compute(OverlayMode mode, World w, Observer o, int s, NeedLevels[] lv, int[] life, int[] resv)
        {
            switch (mode)
            {
                case OverlayMode.Lineage:
                    {
                        if (!w.EvoOn) return V(Untracked, 0.85f);
                        int l = w.CLineage[s], c = w.CClone[s];
                        if (l <= 0) return V(Untracked * 0.8f, 0.9f);
                        return V(LineageColor(l, c, c < 0 || c >= w.Clones.Count || w.Clones[c].Parent < 0), 0.97f);
                    }
                case OverlayMode.Specialist:
                    if (!w.EvoOn) return V(Untracked, 0.85f);
                    if (w.CLineage[s] <= 0) return V(Untracked * 0.8f, 0.9f);
                    return V(GeneRamp(w.CGene[s * Gene.Count + Gene.Specialist]), 0.97f);
                case OverlayMode.CrowdSense:
                    if (!w.EvoOn) return V(Untracked, 0.85f);
                    if (w.CLineage[s] <= 0) return V(Untracked * 0.8f, 0.9f);
                    return V(GeneRamp(w.CGene[s * Gene.Count + Gene.CrowdSense]), 0.97f);
                case OverlayMode.Age:
                    {
                        int t = w.CType[s]; int L = t < life.Length ? life[t] : 0;
                        float a = L > 0 ? w.CAge[s] / (float)L : 0.5f;
                        return V(Heat(1f - Mathf.Clamp01(a)), 0.95f);   // young = bright, old = dark
                    }
                case OverlayMode.Children:
                    {
                        int n = o != null ? o.Children[s] : 0;
                        if (n <= 0) return V(new Color(0.16f, 0.14f, 0.30f), 0.95f);
                        return V(Heat(0.3f + 0.7f * Mathf.Clamp01(n / 8f)), 0.97f);
                    }
                case OverlayMode.Reserves:
                    {
                        int t = w.CType[s], b = s * World.CS;
                        int have = w.Inv[b + S.ATP] + w.Inv[b + S.Glycogen] + w.Inv[b + S.StoredFat];
                        int d = t < resv.Length ? resv[t] : 0;
                        return V(ReserveRamp(d > 0 ? have / (float)d : 1f), 0.95f);
                    }
                case OverlayMode.WorstNeed:
                    {
                        int t = w.CType[s];
                        var wb = Wellbeing.OfCellWith(w, s, t < lv.Length ? lv[t] : default);
                        if (wb.WorstComfort >= Wellbeing.UneasyBelow) return V(NeedColors[0], 0.8f);
                        float sev = Mathf.Clamp01((Wellbeing.UneasyBelow - wb.WorstComfort) / 1.3f);
                        return V(Color.Lerp(NeedColors[0], NeedColors[(int)wb.Worst], 0.45f + 0.55f * sev), 0.97f);
                    }
                case OverlayMode.Damage:
                    return V(Heat(w.CDamage[s] / (float)Budget.DamageMax * 2.5f), 0.95f);
            }
            return Vector4.zero;
        }

        static Vector4 V(Color c, float a) => new Vector4(c.r, c.g, c.b, a);

        public Vector4 ColorFor(World w, int slot) => Compute(Mode, w, Obs, slot, levels, lifespan, reserveDesign);

        /// <summary>Pattern per founder lineage in lineage mode: reference none, variant stripes, further lineages spots or rings
        /// (World.CLineage); everything else none.</summary>
        public float PatternFor(World w, int slot)
        {
            if (Mode != OverlayMode.Lineage || !w.EvoOn) return 0f;
            int l = w.CLineage[slot];
            return l <= 1 ? 0f : l == 2 ? 1f : 2f + (l % 2);
        }

        // ---------------- legend ----------------

        public static void Legend(OverlayMode mode, List<LegendEntry> into)
        {
            into.Clear();
            void E(Color c, string b, string a) => into.Add(new LegendEntry { Color = c, Bio = b, Alien = a });
            switch (mode)
            {
                case OverlayMode.Off: E(new Color(0.7f, 0.5f, 0.5f), "natural skin colour of each cell type", "each kind in its own hide"); break;
                case OverlayMode.Lineage:
                    E(ReferenceGreen, "reference lineage (founders with reference genes)", "the old kin-line");
                    E(VariantPurple, "variant lineage (striped skin)", "the odd kin-line (striped hide)");
                    E(LineageColor(1, 7, false), "a mutant clone: lighter or darker shade of its lineage", "a changed child's kin: another shade");
                    E(Untracked, "untracked cells (not in the experiment)", "bystanders (grey)");
                    break;
                case OverlayMode.Specialist:
                case OverlayMode.CrowdSense:
                    bool sp = mode == OverlayMode.Specialist;
                    E(GeneRamp(0), sp ? "0: does no specialist work for the body" : "0: ignores crowding", sp ? "shares nothing" : "heeds no crowding");
                    E(GeneRamp(500), sp ? "500: does half" : "500: perceives half the crowding", sp ? "shares half" : "heeds half");
                    E(GeneRamp(1000), sp ? "1000: reference, does all its work" : "1000: reference", sp ? "shares all" : "heeds fully");
                    if (!sp) E(GeneRamp(2000), "2000: twice as sensitive", "heeds twice");
                    E(Untracked, "untracked cells", "bystanders");
                    break;
                case OverlayMode.Age:
                    E(Heat(1f), "newborn", "newborn"); E(Heat(0.5f), "half its lifespan", "middle-aged"); E(Heat(0f), "at its expected lifespan", "ancient");
                    break;
                case OverlayMode.Children:
                    E(new Color(0.16f, 0.14f, 0.30f), "no children yet", "childless"); E(Heat(0.3f + 0.7f / 8f), "1 child", "one offspring");
                    E(Heat(0.65f), "4 children", "four"); E(Heat(1f), "8 or more children", "eight or more");
                    break;
                case OverlayMode.Reserves:
                    E(ReserveRamp(0f), "empty (ATP + glycogen + stored fat)", "stores empty"); E(ReserveRamp(1f), "at the designed amount", "as made");
                    E(ReserveRamp(2f), "twice the design", "brimming");
                    break;
                case OverlayMode.WorstNeed:
                    for (int k = 0; k < NeedColors.Length; k++)
                        E(NeedColors[k], k == 0 ? "content (no need below comfort)" : ("short of " + Terms.NeedNames((Need)k).Bio), k == 0 ? "wants nothing" : ("lacking " + Terms.NeedNames((Need)k).Alien));
                    break;
                case OverlayMode.Damage:
                    E(Heat(0f), "unharmed", "whole"); E(Heat(0.5f), "damage 20% of lethal", "wounded"); E(Heat(1f), "damage 40% of lethal or more", "torn");
                    break;
            }
        }
    }
}
