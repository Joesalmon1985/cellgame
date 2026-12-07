using System.Collections.Generic;

namespace CellView
{
    /// <summary>Plain-word titles and descriptions of the kernel's experiment presets (EvoSetup.Presets), in both namings, and
    /// the default run. Results quoted are from docs/cellular/EVOLUTION.md and the viewer's own seed check (VIEWER.md).</summary>
    public static class Experiments
    {
        /// <summary>Default: one free-riding gut lining cell among 29 reference neighbours. In seed 6 its lineage takes over the gut
        /// lining (fixed about day 8.5) and the body starves (all neurons dead about day 22).</summary>
        public const string DefaultPreset = "E03-spec0-single";
        public const int DefaultSeed = 6;

        public struct Text { public string TitleBio, TitleAlien, Bio, Alien; }

        static readonly Dictionary<string, Text> text = new Dictionary<string, Text>
        {
            ["M0-reference"] = new Text
            {
                TitleBio = "Healthy body, no experiment", TitleAlien = "The world-body at rest",
                Bio = "The reference adult body with no lineages marked. All cells follow the reference rules. Use it to see what normal looks like.",
                Alien = "The world-body as it was made: no odd kin, every creature does its part.",
            },
            ["L1-life"] = new Text
            {
                TitleBio = "Life from one cell (development)", TitleAlien = "The first seed",
                Bio = "One founding cell in the womb. Watch it cleave, form the placenta and the three germ layers, then bud vessels, a beating heart, blood, brain, gut, skin and lungs into one growing body fed through the cord.",
                Alien = "A single First-seed in the Cradle. It splits, grasps the mother, folds into three, and buds every kind of creature until a whole world-body lives and feeds through its cord.",
            },
            ["E01-neutral"] = new Text
            {
                TitleBio = "Neutral drift in the gut", TitleAlien = "Two equal kin-lines in the Feasting Furrows",
                Bio = "Half the gut lining is marked purple, half green, with identical genes. Whichever lineage takes over does so by chance.",
                Alien = "Half the Fringefeeders are purple, half green, and they are alike in every way. Watch luck decide who remains.",
            },
            ["E02-spec500"] = new Text
            {
                TitleBio = "Half-hearted exporters (half the gut)", TitleAlien = "The half-sharers",
                Bio = "Half the gut lining (purple) does only half its export work for the body. In every seed it takes over the gut; the body copes.",
                Alien = "Half the Fringefeeders (purple) pass on only half of what they gather. They always take the Furrows; the world-body survives.",
            },
            ["E02-spec0"] = new Text
            {
                TitleBio = "Free riders (half the gut)", TitleAlien = "The hoarders",
                Bio = "Half the gut lining (purple) never exports nutrients. It takes over within days, food stops reaching the blood, and the body starves (about day 17-25).",
                Alien = "Half the Fringefeeders (purple) keep everything they gather. They take the Furrows, the rivers run empty and the world-body starves.",
            },
            ["E03-neutral-single"] = new Text
            {
                TitleBio = "One marked cell (neutral)", TitleAlien = "A single purple stranger, harmless",
                Bio = "One gut lining cell is marked purple but is otherwise normal. Almost always its line dies out by chance.",
                Alien = "One purple Fringefeeder, no different from the rest. Its kin almost always fade away.",
            },
            ["E03-spec500-single"] = new Text
            {
                TitleBio = "One half-hearted exporter", TitleAlien = "A single half-sharer",
                Bio = "One gut lining cell (purple) does half its export work. Its line takes over in about 1 run in 6.",
                Alien = "One purple Fringefeeder passes on half of what it gathers. Sometimes its kin take the Furrows.",
            },
            ["E03-spec0-single"] = new Text
            {
                TitleBio = "One free rider in the gut (recommended)", TitleAlien = "The purple hoarder (recommended)",
                Bio = "One gut lining cell (purple, striped) among 29 green neighbours never exports nutrients. If it is not lost early, its descendants fill the gut lining, nutrients stop leaving the gut, fat runs down and the body dies. Seed 6: takeover by day 9, death about day 22.",
                Alien = "One purple Fringefeeder among 29 green ones keeps all it gathers. Its children crowd out the others, the Bright River runs thin, and the world-body withers. Seed 6: the Furrows are purple by day 9; the world dies near day 22.",
            },
            ["E05-crowd500-single"] = new Text
            {
                TitleBio = "One cell that ignores crowding", TitleAlien = "A single crowd-deaf Fringefeeder",
                Bio = "One gut lining cell perceives only half the crowding signal. Its line usually takes over and the gut lining grows to more than twice its design size; the body lives.",
                Alien = "One purple Fringefeeder hardly notices its neighbours. Its kin swell the Furrows far past their size.",
            },
            ["E06-mut10"] = new Text
            {
                TitleBio = "Spontaneous mutation (low)", TitleAlien = "Changed children, now and then",
                Bio = "Every gut lining cell starts normal; one division in ten changes the export gene a little. New clones appear in new shades of green.",
                Alien = "All Fringefeeders begin alike; one child in ten is born a little different. Watch new shades appear.",
            },
            ["E06-high"] = new Text
            {
                TitleBio = "Spontaneous mutation (high, 120 days)", TitleAlien = "Many changed children",
                Bio = "Three divisions in ten change the export gene by up to 300. Export erodes; most bodies die between day 72 and 120 when the fat reserve runs out and the heart muscle starves.",
                Alien = "Three children in ten are born changed. Sharing wears away until the stores run dry and the Drumhearts fall silent.",
            },
            ["S05-bleeding"] = new Text
            {
                TitleBio = "A bleeding skin wound", TitleAlien = "The Hide is torn",
                Bio = "Healthy body; at tick 120 a skin wound loses a fifth of the blood. Platelets plug the breach, phagocytes enter the skin, fibroblasts repair.",
                Alien = "The Hide tears and the red tide leaks. Plug-drifters seal the breach and menders knit it.",
            },
            ["S06-infection"] = new Text
            {
                TitleBio = "An infected skin wound", TitleAlien = "Blight in the Hide",
                Bio = "Healthy body; at tick 120 a pathogen load enters the skin. Phagocytes and lymphocytes fight it, fibroblasts repair.",
                Alien = "A blight settles in the Hide. Hunters and sentinels gather to devour it.",
            },
            ["E06-high-control"] = new Text
            {
                TitleBio = "Mutation control (gene disconnected)", TitleAlien = "Changed children who change nothing",
                Bio = "The same mutation as E06-high, but the gene does nothing: drift only. The body lives.",
                Alien = "Children are born changed, but the change means nothing. The world-body endures.",
            },
        };

        public static Text Of(string preset) => text.TryGetValue(preset, out var t) ? t : new Text { TitleBio = preset, TitleAlien = preset, Bio = "", Alien = "" };
        public static string Title(string preset, bool alien) { var t = Of(preset); return alien ? t.TitleAlien : t.TitleBio; }
        public static string Describe(string preset, bool alien) { var t = Of(preset); return alien ? t.Alien : t.Bio; }
    }
}
