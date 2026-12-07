using System;
using System.Collections.Generic;
using UnityEngine;

namespace CellView
{
    /// <summary>How a creature gets about. Swimmers ride the blood (light cells and circulating cells), walkers stand on the
    /// tissue floor, crawlers move low, anchored creatures stay put and only sway, clingers lie flat on a channel wall.</summary>
    public enum Gait : byte { Walk = 0, Swim = 1, Crawl = 2, Anchored = 3, Cling = 4 }

    /// <summary>Anatomical adaptations. Function shows through anatomy only: sacs, claws, tendrils, organs. Nothing manufactured.</summary>
    [Flags]
    public enum Parts
    {
        None = 0,
        Tusks = 1 << 0, Ears = 1 << 1, Arms = 1 << 2, Legs = 1 << 3,
        BackSacs = 1 << 4,      // oxygen sacs on the back (red cell)
        BellySac = 1 << 5,      // swollen storage belly (fat cell)
        Claws = 1 << 6,         // long curved claws (phagocyte)
        Teeth = 1 << 7,         // big jaw with a row of teeth (phagocyte)
        Tendrils = 1 << 8,      // long branching glowing tendrils (neuron, short ones on glia)
        Feelers = 1 << 9,       // many small absorbing finger-like appendages (gut lining)
        Flat = 1 << 10,         // flattened, splayed body (vessel lining)
        Spinnerets = 1 << 11,   // fibre spinnerets on the forearms with trailing fibres (fibroblast)
        GlowPods = 1 << 12,     // luminous pods on shoulders and crest (beta cell)
        ChestOrgan = 1 << 13,   // a big working organ on the chest or belly (heart drum, liver brewing organ)
        Frills = 1 << 14,       // fanned breathing frills on the back (alveolar)
        Pads = 1 << 15,         // adhesive pads on hands and feet (platelet)
        Antennae = 1 << 16,     // sensing stalks with bulb tips (lymphocyte)
        Knobs = 1 << 17,        // horny knobs along back and shoulders: thick living hide (skin)
        Snout = 1 << 18,        // long drooping sifting snout (kidney tubule)
        Brawn = 1 << 19,        // massive shoulders and forearms (muscle)
        Plain = 1 << 20,        // undifferentiated: smooth egg body, nubs instead of tusks (stem cells)
        Fins = 1 << 21,         // paddle hands and fin ears for swimming (blood riders)
    }

    /// <summary>Which organ glows, and with what kernel quantity (see CreatureLook.FromKernel).</summary>
    public enum GlowSource : byte { None = 0, Sacs = 1, Organ = 2, Tendrils = 3, Pods = 4, Frills = 5, Feelers = 6, Core = 7 }

    /// <summary>One row of the anatomy table: the look of one kernel cell type.</summary>
    public sealed class AnatomyRow
    {
        public string Type;                    // kernel type name (TypeDef.Name)
        public Gait Gait;
        public Parts Parts;
        public GlowSource Glow;
        public float Size = 1f;                // overall height multiplier (standard creature is about 1.15 units tall before Size)
        public float Head = 1f, BodyW = 1f, BodyH = 1f, Leg = 1f, Arm = 1f, Ear = 1f, Tusk = 1f, Eye = 1f;
        public Color Skin, Accent, Bone, EyeCol, GlowCol;
        public int Count = 0;                  // number of tendrils / feelers / knobs where used
        public uint Seed = 1;
        public AnatomyRow Clone(string type) { var r = (AnatomyRow)MemberwiseClone(); r.Type = type; return r; }
    }

    /// <summary>The anatomy table: one row per kernel cell type name (19 adult, 5 embryo, 7 kernel placeholders).
    /// Unknown types fall back to the stem-cell look (<see cref="Fallback"/>).</summary>
    public static class AnatomyTable
    {
        static readonly Dictionary<string, AnatomyRow> rows = new Dictionary<string, AnatomyRow>();
        public static readonly AnatomyRow Fallback;
        public static IEnumerable<AnatomyRow> Rows => rows.Values;
        public static bool Has(string type) => type != null && rows.ContainsKey(type);
        public static AnatomyRow Get(string type) => type != null && rows.TryGetValue(type, out var r) ? r : Fallback;

        static Color C(float r, float g, float b) => new Color(r, g, b, 1f);
        static readonly Color Ivory = C(0.93f, 0.87f, 0.70f);
        static readonly Color EyeWarm = C(1.0f, 0.86f, 0.45f);

        const Parts Orc = Parts.Tusks | Parts.Ears | Parts.Arms | Parts.Legs;

        static AnatomyRow Add(AnatomyRow r) { rows[r.Type] = r; return r; }

        static AnatomyTable()
        {
            // ---- blood riders ----
            Add(new AnatomyRow { Type = "RedCell", Gait = Gait.Swim, Parts = Orc | Parts.BackSacs | Parts.Fins, Glow = GlowSource.Sacs,
                Size = 0.62f, Head = 1.05f, BodyW = 0.95f, BodyH = 0.8f, Leg = 0.6f, Arm = 0.8f, Ear = 0.7f, Tusk = 0.6f,
                Skin = C(0.78f, 0.10f, 0.10f), Accent = C(0.98f, 0.55f, 0.50f), Bone = Ivory, EyeCol = C(1f, 0.92f, 0.75f), GlowCol = C(0.25f, 0.55f, 1.0f), Seed = 101 });
            Add(new AnatomyRow { Type = "Platelet", Gait = Gait.Swim, Parts = Parts.Ears | Parts.Arms | Parts.Legs | Parts.Pads | Parts.Knobs, Glow = GlowSource.Core,
                Size = 0.42f, Head = 1.15f, BodyW = 0.9f, BodyH = 0.75f, Leg = 0.6f, Arm = 0.8f, Ear = 0.6f, Eye = 1.2f, Count = 5,
                Skin = C(0.95f, 0.78f, 0.45f), Accent = C(1.0f, 0.93f, 0.70f), Bone = C(0.85f, 0.6f, 0.3f), EyeCol = C(1f, 0.95f, 0.8f), GlowCol = C(1.0f, 0.85f, 0.4f), Seed = 102 });
            Add(new AnatomyRow { Type = "Phagocyte", Gait = Gait.Crawl, Parts = Orc | Parts.Claws | Parts.Teeth | Parts.Brawn, Glow = GlowSource.Organ,
                Size = 1.35f, Head = 1.05f, BodyW = 1.25f, BodyH = 1.05f, Leg = 0.9f, Arm = 1.35f, Ear = 0.8f, Tusk = 1.4f,
                Skin = C(0.86f, 0.84f, 0.74f), Accent = C(0.62f, 0.66f, 0.50f), Bone = C(0.98f, 0.95f, 0.85f), EyeCol = C(1f, 0.55f, 0.25f), GlowCol = C(0.9f, 0.6f, 0.2f), Seed = 103 });
            Add(new AnatomyRow { Type = "Lymphocyte", Gait = Gait.Walk, Parts = Orc | Parts.Antennae, Glow = GlowSource.Pods,
                Size = 0.95f, Head = 1.2f, BodyW = 0.9f, BodyH = 0.9f, Leg = 0.9f, Ear = 0.9f, Tusk = 0.7f, Eye = 1.45f, Count = 3,
                Skin = C(0.52f, 0.32f, 0.86f), Accent = C(0.78f, 0.66f, 1.0f), Bone = Ivory, EyeCol = C(0.85f, 1.0f, 0.95f), GlowCol = C(0.6f, 1.0f, 0.9f), Seed = 104 });
            // ---- nerve ----
            Add(new AnatomyRow { Type = "Neuron", Gait = Gait.Anchored, Parts = Orc | Parts.Tendrils, Glow = GlowSource.Tendrils,
                Size = 1.05f, Head = 1.15f, BodyW = 0.85f, BodyH = 0.95f, Ear = 0.6f, Tusk = 0.7f, Count = 4,
                Skin = C(0.66f, 0.58f, 0.92f), Accent = C(0.88f, 0.84f, 1.0f), Bone = Ivory, EyeCol = C(0.8f, 0.9f, 1.0f), GlowCol = C(0.55f, 0.75f, 1.0f), Seed = 105 });
            Add(new AnatomyRow { Type = "Glia", Gait = Gait.Walk, Parts = Orc | Parts.Tendrils, Glow = GlowSource.Core,
                Size = 0.82f, Head = 1.0f, BodyW = 1.2f, BodyH = 0.9f, Leg = 0.75f, Arm = 1.15f, Ear = 0.7f, Tusk = 0.8f, Count = 2,
                Skin = C(0.48f, 0.42f, 0.62f), Accent = C(0.70f, 0.64f, 0.80f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(0.7f, 0.6f, 1.0f), Seed = 106 });
            // ---- structure ----
            Add(new AnatomyRow { Type = "VesselLining", Gait = Gait.Cling, Parts = Orc | Parts.Flat, Glow = GlowSource.Core,
                Size = 1.0f, Head = 1.0f, BodyW = 1.5f, BodyH = 0.8f, Leg = 0.9f, Arm = 1.0f, Ear = 1.1f, Tusk = 0.6f,
                Skin = C(0.90f, 0.42f, 0.52f), Accent = C(1.0f, 0.70f, 0.75f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(1.0f, 0.5f, 0.6f), Seed = 107 });
            Add(new AnatomyRow { Type = "Skin", Gait = Gait.Walk, Parts = Orc | Parts.Knobs, Glow = GlowSource.Core,
                Size = 1.0f, Head = 1.0f, BodyW = 1.25f, BodyH = 0.95f, Leg = 0.85f, Arm = 1.1f, Ear = 1.0f, Tusk = 1.0f, Count = 9,
                Skin = C(0.80f, 0.60f, 0.46f), Accent = C(0.58f, 0.40f, 0.30f), Bone = C(0.70f, 0.55f, 0.40f), EyeCol = EyeWarm, GlowCol = C(1.0f, 0.7f, 0.4f), Seed = 108 });
            Add(new AnatomyRow { Type = "Fibroblast", Gait = Gait.Walk, Parts = Orc | Parts.Spinnerets, Glow = GlowSource.Core,
                Size = 1.0f, Head = 0.95f, BodyW = 0.85f, BodyH = 1.1f, Leg = 1.1f, Arm = 1.15f, Ear = 1.3f, Tusk = 0.9f,
                Skin = C(0.78f, 0.66f, 0.48f), Accent = C(0.97f, 0.94f, 0.85f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(1.0f, 0.95f, 0.8f), Seed = 109 });
            Add(new AnatomyRow { Type = "FatCell", Gait = Gait.Anchored, Parts = Orc | Parts.BellySac, Glow = GlowSource.Core,
                Size = 1.15f, Head = 0.9f, BodyW = 1.3f, BodyH = 1.0f, Leg = 0.6f, Arm = 0.75f, Ear = 1.2f, Tusk = 0.7f,
                Skin = C(0.98f, 0.80f, 0.36f), Accent = C(1.0f, 0.93f, 0.62f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(1.0f, 0.85f, 0.4f), Seed = 110 });
            Add(new AnatomyRow { Type = "GutLining", Gait = Gait.Anchored, Parts = Orc | Parts.Feelers, Glow = GlowSource.Feelers,
                Size = 1.0f, Head = 1.0f, BodyW = 1.0f, BodyH = 1.0f, Ear = 0.8f, Tusk = 0.9f, Count = 14,
                Skin = C(0.96f, 0.52f, 0.28f), Accent = C(1.0f, 0.78f, 0.52f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(1.0f, 0.85f, 0.3f), Seed = 111 });
            Add(new AnatomyRow { Type = "Alveolar", Gait = Gait.Anchored, Parts = Orc | Parts.Frills, Glow = GlowSource.Frills,
                Size = 0.95f, Head = 1.0f, BodyW = 0.9f, BodyH = 0.9f, Ear = 1.3f, Tusk = 0.7f, Count = 5,
                Skin = C(1.0f, 0.60f, 0.70f), Accent = C(1.0f, 0.82f, 0.88f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(0.45f, 0.7f, 1.0f), Seed = 112 });
            Add(new AnatomyRow { Type = "SkeletalMuscle", Gait = Gait.Walk, Parts = Orc | Parts.Brawn, Glow = GlowSource.Core,
                Size = 1.2f, Head = 0.95f, BodyW = 1.35f, BodyH = 1.05f, Leg = 1.0f, Arm = 1.6f, Ear = 0.9f, Tusk = 1.2f,
                Skin = C(0.72f, 0.16f, 0.20f), Accent = C(0.95f, 0.45f, 0.45f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(1.0f, 0.5f, 0.3f), Seed = 113 });
            Add(new AnatomyRow { Type = "HeartMuscle", Gait = Gait.Anchored, Parts = Orc | Parts.Brawn | Parts.ChestOrgan, Glow = GlowSource.Organ,
                Size = 1.25f, Head = 0.95f, BodyW = 1.3f, BodyH = 1.05f, Leg = 0.85f, Arm = 1.35f, Ear = 0.9f, Tusk = 1.1f,
                Skin = C(0.55f, 0.06f, 0.16f), Accent = C(0.85f, 0.25f, 0.35f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(1.0f, 0.25f, 0.3f), Seed = 114 });
            // ---- processing ----
            Add(new AnatomyRow { Type = "LiverCell", Gait = Gait.Walk, Parts = Orc | Parts.ChestOrgan, Glow = GlowSource.Organ,
                Size = 1.1f, Head = 1.0f, BodyW = 1.15f, BodyH = 1.0f, Leg = 0.85f, Ear = 0.9f, Tusk = 1.0f,
                Skin = C(0.56f, 0.24f, 0.16f), Accent = C(0.80f, 0.45f, 0.30f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(1.0f, 0.62f, 0.12f), Seed = 115 });
            Add(new AnatomyRow { Type = "KidneyTubule", Gait = Gait.Walk, Parts = Orc | Parts.Snout, Glow = GlowSource.Organ,
                Size = 1.0f, Head = 1.05f, BodyW = 0.95f, BodyH = 1.0f, Ear = 1.4f, Tusk = 0.8f,
                Skin = C(0.38f, 0.52f, 0.86f), Accent = C(0.65f, 0.78f, 1.0f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(0.95f, 0.9f, 0.35f), Seed = 116 });
            Add(new AnatomyRow { Type = "BetaCell", Gait = Gait.Walk, Parts = Orc | Parts.GlowPods, Glow = GlowSource.Pods,
                Size = 0.95f, Head = 1.05f, BodyW = 0.95f, BodyH = 0.95f, Ear = 1.0f, Tusk = 0.8f, Count = 5,
                Skin = C(0.30f, 0.66f, 0.40f), Accent = C(0.60f, 0.90f, 0.62f), Bone = Ivory, EyeCol = EyeWarm, GlowCol = C(0.6f, 1.0f, 0.45f), Seed = 117 });
            // ---- maintenance (stem): simple, undifferentiated ----
            Add(new AnatomyRow { Type = "BloodStem", Gait = Gait.Anchored, Parts = Parts.Arms | Parts.Legs | Parts.Plain | Parts.Ears, Glow = GlowSource.Core,
                Size = 0.95f, Head = 1.1f, BodyW = 1.05f, BodyH = 1.05f, Leg = 0.7f, Arm = 0.8f, Ear = 0.45f,
                Skin = C(0.96f, 0.90f, 0.96f), Accent = C(1.0f, 0.80f, 0.90f), Bone = C(1.0f, 0.9f, 0.95f), EyeCol = C(1f, 0.85f, 0.95f), GlowCol = C(1.0f, 0.7f, 0.9f), Seed = 118 });
            Add(new AnatomyRow { Type = "Progenitor", Gait = Gait.Walk, Parts = Parts.Arms | Parts.Legs | Parts.Plain | Parts.Ears | Parts.Tusks, Glow = GlowSource.Core,
                Size = 0.8f, Head = 1.1f, BodyW = 0.95f, BodyH = 0.95f, Leg = 0.8f, Arm = 0.85f, Ear = 0.65f, Tusk = 0.5f,
                Skin = C(0.94f, 0.70f, 0.86f), Accent = C(1.0f, 0.85f, 0.94f), Bone = Ivory, EyeCol = C(1f, 0.85f, 0.95f), GlowCol = C(1.0f, 0.6f, 0.85f), Seed = 119 });

            Fallback = rows["BloodStem"].Clone("(fallback)");

            // ---- embryo: simple stem-like seeds in their germ-layer colours ----
            Add(rows["BloodStem"].Clone("Blastomere")).Skin = C(0.98f, 0.92f, 0.82f);
            var tro = Add(rows["BloodStem"].Clone("Trophoblast")); tro.Skin = C(0.86f, 0.52f, 0.62f); tro.Parts |= Parts.Feelers; tro.Count = 8; tro.Glow = GlowSource.Feelers;
            Add(rows["Progenitor"].Clone("Ectoderm")).Skin = C(0.55f, 0.66f, 0.95f);
            Add(rows["Progenitor"].Clone("Mesoderm")).Skin = C(0.92f, 0.40f, 0.38f);
            Add(rows["Progenitor"].Clone("Endoderm")).Skin = C(0.95f, 0.78f, 0.35f);
            // ---- kernel placeholders (bench and health runs): plain grey seeds ----
            foreach (var p in new[] { "Generic", "PlaceholderPump", "PlaceholderBreather", "PlaceholderGut", "PlaceholderLight", "PlaceholderVessel", "PlaceholderAlveolar" })
                Add(rows["BloodStem"].Clone(p)).Skin = C(0.70f, 0.68f, 0.72f);
            rows["PlaceholderLight"].Gait = Gait.Swim;
        }
    }
}
