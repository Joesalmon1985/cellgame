using System.Collections.Generic;
using Cell.Sim;

namespace CellView
{
    /// <summary>Terminology toggle (C6): biological names, or the names the inhabitants of the living world would use. One table
    /// for cell types, regions (compartments), substances, needs, actions (functions) and death causes.</summary>
    public sealed class Terms
    {
        public bool Alien;

        static readonly Dictionary<string, (string Bio, string Alien)> types = new Dictionary<string, (string, string)>
        {
            ["RedCell"] = ("red blood cell", "Breathbearer"),
            ["Platelet"] = ("platelet", "Patchling"),
            ["Phagocyte"] = ("phagocyte", "Devourer"),
            ["Lymphocyte"] = ("lymphocyte", "Watchling"),
            ["Neuron"] = ("neuron", "Whisperroot"),
            ["Glia"] = ("glial cell", "Rootminder"),
            ["VesselLining"] = ("vessel lining cell", "Banksleeper"),
            ["Skin"] = ("skin cell", "Hidewarden"),
            ["Fibroblast"] = ("fibroblast", "Threadspinner"),
            ["FatCell"] = ("fat cell", "Larderbelly"),
            ["GutLining"] = ("gut lining cell", "Fringefeeder"),
            ["Alveolar"] = ("alveolar cell", "Gillfan"),
            ["SkeletalMuscle"] = ("skeletal muscle cell", "Haulback"),
            ["HeartMuscle"] = ("heart muscle cell", "Drumheart"),
            ["LiverCell"] = ("liver cell", "Brewgut"),
            ["KidneyTubule"] = ("kidney tubule cell", "Siftsnout"),
            ["BetaCell"] = ("beta cell", "Sweetcaller"),
            ["BloodStem"] = ("blood stem cell", "Wellmother"),
            ["Progenitor"] = ("progenitor cell", "Budling"),
            ["Blastomere"] = ("blastomere", "First-seed"),
            ["Trophoblast"] = ("trophoblast", "Cradle-grasper"),
            ["Ectoderm"] = ("ectoderm cell", "Outer-seed"),
            ["Mesoderm"] = ("mesoderm cell", "Middle-seed"),
            ["Endoderm"] = ("endoderm cell", "Inner-seed"),
            ["Generic"] = ("generic cell (placeholder)", "Plainling"),
            ["PlaceholderPump"] = ("placeholder pump cell", "Hollow drummer"),
            ["PlaceholderBreather"] = ("placeholder breather cell", "Hollow breather"),
            ["PlaceholderGut"] = ("placeholder gut cell", "Hollow feeder"),
            ["PlaceholderLight"] = ("placeholder carrier cell", "Hollow drifter"),
            ["PlaceholderVessel"] = ("placeholder vessel cell", "Hollow banksleeper"),
            ["PlaceholderAlveolar"] = ("placeholder alveolar cell", "Hollow gillfan"),
        };

        static readonly Dictionary<string, (string Bio, string Alien)> regions = new Dictionary<string, (string, string)>
        {
            ["Arterial"] = ("arterial trunk", "the Bright River"),
            ["Venous"] = ("venous trunk", "the Dusk River"),
            ["Lung"] = ("lung", "the Windhollows"),
            ["Brain"] = ("brain", "the Whispering Crown"),
            ["Heart"] = ("heart", "the Drumhall"),
            ["Gut"] = ("gut", "the Feasting Furrows"),
            ["Liver"] = ("liver", "the Brewmarsh"),
            ["Kidney"] = ("kidney", "the Siftfens"),
            ["Muscle"] = ("muscle", "the Haulridge"),
            ["Fat"] = ("fat tissue", "the Larder Mounds"),
            ["Skin"] = ("skin", "the Hidewall"),
            ["Marrow"] = ("bone marrow", "the Wellspring Caves"),
            ["Pancreas"] = ("pancreas", "the Sweetwells"),
            ["Lymph"] = ("lymph node", "the Watchnest"),
            ["EmbryoOuter"] = ("embryo outer layer", "the Outer Cradle"),
            ["EmbryoInner"] = ("embryo inner mass", "the Inner Cradle"),
            ["EmbryoEctoderm"] = ("embryo ectoderm", "the Outer Fold"),
            ["EmbryoMesoderm"] = ("embryo mesoderm", "the Middle Fold"),
            ["EmbryoEndoderm"] = ("embryo endoderm", "the Inner Fold"),
        };

        // index = cell slot (S.O2 .. S.BodyFA)
        static readonly (string Bio, string Alien)[] substances =
        {
            ("oxygen", "breath"), ("carbon dioxide", "stale breath"), ("water", "dew"), ("glucose", "sweetsap"),
            ("amino acids", "buildgrain"), ("fatty acids", "oilmeal"), ("glycogen", "sapstore"), ("stored fat", "tallow"),
            ("urea", "bitterwaste"), ("lactate", "sourbrine"), ("minerals", "grit"), ("ATP", "spark"),
            ("body protein", "flesh-grain"), ("body lipids", "flesh-oil"),
        };

        // index = Need / Cause (0 = none)
        static readonly (string Bio, string Alien)[] needs =
        {
            ("none", "none"), ("energy", "vigour"), ("oxygen", "breath"), ("nutrition", "fullness"), ("hydration", "dewiness"),
            ("waste", "foulness"), ("integrity", "wholeness"),
        };

        /// <summary>The six needs the kernel holds fixed (DESIGN.md, D8: not live).</summary>
        public static readonly (string Bio, string Alien)[] NotSimulated =
        {
            ("temperature", "warmth"), ("acidity", "sourness of the waters"), ("minerals", "grit"),
            ("construction materials", "building stuff"), ("attachment", "grip"), ("regulatory signalling", "the old voices"),
        };

        // index = (int)Cause
        static readonly (string Bio, string Alien)[] causes =
        {
            ("none", "none"), ("energy", "lost its vigour"), ("oxygen", "lost its breath"), ("nutrition", "starved"), ("hydration", "dried out"),
            ("waste", "choked on foulness"), ("integrity", "came apart"), ("old age", "the long sleep"), ("injury", "wounded"),
            ("removed", "taken away"), ("pathogen", "blighted"),
        };

        // index = (int)Fn
        static readonly (string Bio, string Alien)[] fns =
        {
            ("none", "rest"), ("absorb", "gulp"), ("transport", "carry out"), ("metabolise", "churn"), ("synthesise", "brew"), ("store", "hoard"),
            ("move", "stride"), ("signal", "glimmer"), ("connect", "link"), ("defend", "ward"), ("repair", "mend"), ("divide", "bud"),
            ("differentiate", "become"),
        };

        static readonly (string Bio, string Alien)[] moods = { ("content", "at ease"), ("uneasy", "fretful"), ("distressed", "anguished") };

        public static bool HasType(string name) => name != null && types.ContainsKey(name);
        public static bool HasRegion(string name) => name != null && regions.ContainsKey(name);
        public static int SubstanceCount => substances.Length;

        public static string BioType(string name) => name != null && types.TryGetValue(name, out var t) ? t.Bio : name ?? "?";
        public static string AlienType(string name) => name != null && types.TryGetValue(name, out var t) ? t.Alien : name ?? "?";

        public string Type(string name) => Alien ? AlienType(name) : BioType(name);
        public string Region(string name) => name != null && regions.TryGetValue(name, out var r) ? (Alien ? r.Alien : r.Bio) : name ?? "?";
        public string Substance(int slot) => slot >= 0 && slot < substances.Length ? (Alien ? substances[slot].Alien : substances[slot].Bio) : "?";
        public string NeedName(Need n) => (int)n < needs.Length ? (Alien ? needs[(int)n].Alien : needs[(int)n].Bio) : "?";
        public string CauseName(int c) => c >= 0 && c < causes.Length ? (Alien ? causes[c].Alien : causes[c].Bio) : "?";
        public string FnName(Fn f) => (int)f < fns.Length ? (Alien ? fns[(int)f].Alien : fns[(int)f].Bio) : "?";
        public string MoodName(Mood m) => Alien ? moods[(int)m].Alien : moods[(int)m].Bio;
        public string NotSimulatedName(int k) => Alien ? NotSimulated[k].Alien : NotSimulated[k].Bio;

        /// <summary>Both names of a substance slot (for tests).</summary>
        public static (string Bio, string Alien) SubstanceNames(int slot) => substances[slot];
        public static (string Bio, string Alien) NeedNames(Need n) => needs[(int)n];
        public static (string Bio, string Alien) RegionNames(string name) => regions[name];
        public static (string Bio, string Alien) TypeNames(string name) => types[name];
    }
}
