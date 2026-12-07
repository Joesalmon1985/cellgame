using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Cell.Sim.Fixtures;

namespace Cell.Sim.Scenarios
{
    /// <summary>A somatic-evolution experiment on one tissue (viewer decision W4; formerly built inside cell-run evo).
    /// Two founder lineages among the target type's cells: lineage 1 = reference genes, lineage 2 = <see cref="VariantGenes"/>.
    /// Lineage 2 starts as <see cref="FracPermille"/> of the cells, or exactly <see cref="Mutants"/> cells when that is above 0.
    /// Mode M2 (mutation at division) when <see cref="MutPermille"/> is above 0, else M1.</summary>
    public sealed class EvoSpec
    {
        public string TypeName = "GutLining";
        public int FracPermille = 500;
        public int Mutants = 0;
        /// <summary>Gene values of lineage 2, length Gene.Count; null = reference genes (neutral marker).</summary>
        public int[] VariantGenes;
        public int MutPermille = 0, MutStep = 100;
        /// <summary>Gene ids that may mutate (M2).</summary>
        public List<int> MutGenes = new List<int> { Gene.Specialist, Gene.CrowdSense };
        /// <summary>Rule ids counted as specialist work.</summary>
        public SortedSet<int> SpecialistRules = new SortedSet<int> { 230, 231, 232, 233 };
    }

    /// <summary>What <see cref="EvoSetup.ApplyEvo"/> did: target type, founder cells of lineage 2 and all target cells at tick 0.</summary>
    public struct EvoApplied { public int Type, B0, N0; }

    /// <summary>A named, ready-to-build experiment: fixture, scenario, optional evolution spec, suggested length.</summary>
    public sealed class EvoPreset
    {
        public string Name, Description;
        public string Fixture = "adult", Scenario = "1";
        public int Days = 30;
        /// <summary>Null: no evolution configured (M0, the reference kernel).</summary>
        public EvoSpec Evo;
    }

    /// <summary>Shared set-up for every front end (cell-run and the Unity viewer): building the body and scenario by name,
    /// applying an evolution spec, and the named presets that mirror the commands in docs/cellular/EVOLUTION.md.</summary>
    public static class EvoSetup
    {
        /// <summary>Runner-only diagnostic world (not a registered fixture, not the adult body): every adult type (ids 1-19)
        /// placed from its budget on the adult graph, nothing else, no clamps. Results on it are never acceptance evidence.</summary>
        public const string BudgetPartial = "budget-partial";

        public static World BuildWorld(Registry reg, string fixture, ulong seed)
        {
            if (fixture != BudgetPartial) return reg.Fixture(fixture).Build(seed, reg);
            var fb = new FixtureBuilder(reg, Graph.Adult, seed, 6000);
            foreach (var kv in reg.TypeBudgets)
                if (kv.Key >= 1 && kv.Key <= 19 && kv.Key < reg.TypeById.Length && reg.TypeById[kv.Key] != null) fb.PlaceFromBudget(kv.Value, kv.Key);
            return fb.Build();
        }

        /// <summary>Scenario by numeric id or text file. scenarioId is -1 for a file.</summary>
        /// <param name="noNeurons">Scenario 7 only: the no-neuron control (S07Exertion.Define(b, true)).</param>
        public static ScenarioBuilder Scenario(Registry reg, string spec, out int scenarioId, bool noNeurons = false)
        {
            var sc = new ScenarioBuilder();
            if (File.Exists(spec)) { ScenarioText.Parse(File.ReadAllText(spec), sc); scenarioId = -1; }
            else
            {
                scenarioId = int.Parse(spec, CultureInfo.InvariantCulture);
                if (noNeurons && scenarioId != 7) throw new ArgumentException("--no-neurons is defined for scenario 7 only");
                if (noNeurons) S07Exertion.Define(sc, true); else reg.Scenario(scenarioId).Define(sc);
            }
            return sc;
        }

        public static Simulation Make(Registry reg, string fixture, string scenario, ulong seed, out ScenarioBuilder sc, out int scenarioId, bool noNeurons = false)
        {
            var w = BuildWorld(reg, fixture, seed);
            sc = Scenario(reg, scenario, out scenarioId, noNeurons);
            return new Simulation(w, sc);
        }

        /// <summary>Type id by name, or -1.</summary>
        public static int TypeByName(Registry reg, string name) => Array.FindIndex(reg.TypeById, t => t != null && t.Name == name);

        /// <summary>Configures evolution on a freshly built world (tick 0) exactly as cell-run evo does: EnableEvo, then a seeded
        /// shuffle of the target type's cells (its own generator, the world's is untouched); the first B0 get lineage 2.</summary>
        public static EvoApplied ApplyEvo(World w, EvoSpec spec, ulong seed)
        {
            int type = TypeByName(w.Reg, spec.TypeName);
            if (type < 0) throw new ArgumentException("no type " + spec.TypeName);
            var cfg = new EvoConfig { Mode = spec.MutPermille > 0 ? EvoMode.M2 : EvoMode.M1, SpecialistRules = new SortedSet<int>(spec.SpecialistRules), MutPermille = spec.MutPermille, MutStep = spec.MutStep, Seed = seed };
            cfg.MutableTypes.Add(type); foreach (var g in spec.MutGenes) cfg.MutableGenes.Add(g);
            w.EnableEvo(cfg);
            var cells = new List<int>(); for (int i = 0; i < w.High; i++) if (w.IsAlive(i) && w.CType[i] == type) cells.Add(i);
            var rng = Rng.Create(seed * 7919UL + 17UL);
            for (int i = cells.Count - 1; i > 0; i--) { int j = rng.NextInt(i + 1); (cells[i], cells[j]) = (cells[j], cells[i]); }
            int nb = spec.Mutants > 0 ? Math.Min(spec.Mutants, cells.Count) : cells.Count * spec.FracPermille / 1000;
            var refG = new int[Gene.Count]; for (int g = 0; g < Gene.Count; g++) refG[g] = 1000;
            var gB = spec.VariantGenes != null ? (int[])spec.VariantGenes.Clone() : (int[])refG.Clone();
            for (int c = 0; c < cells.Count; c++) w.SetCellStrategy(cells[c], c < nb ? 2 : 1, c < nb ? gB : refG);   // lineage 0 = untracked cells
            return new EvoApplied { Type = type, B0 = nb, N0 = cells.Count };
        }

        /// <summary>Builds a preset for a seed: world, scenario and (if any) evolution, ready for Simulation.StepTick().</summary>
        public static Simulation Build(EvoPreset p, ulong seed, Registry reg = null)
        {
            reg ??= Registry.Default;
            var sim = Make(reg, p.Fixture, p.Scenario, seed, out _, out _);
            if (p.Evo != null) ApplyEvo(sim.W, p.Evo, seed);
            return sim;
        }

        public static Simulation Build(string presetName, ulong seed) => Build(Preset(presetName), seed);

        /// <summary>Lineage-2 gene vector: reference genes with the given (gene, value) pairs.</summary>
        public static int[] Genes(params (int gene, int value)[] set)
        {
            var g = new int[Gene.Count]; for (int k = 0; k < g.Length; k++) g[k] = 1000;
            foreach (var (gene, value) in set) g[gene] = value;
            return g;
        }

        static readonly EvoPreset[] presets = MakePresets();
        /// <summary>All presets, in a fixed order.</summary>
        public static IReadOnlyList<EvoPreset> Presets => presets;

        public static EvoPreset Preset(string name)
        {
            foreach (var p in presets) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            throw new KeyNotFoundException("no preset " + name);
        }

        static EvoPreset[] MakePresets()
        {
            EvoSpec Half(int[] g) => new EvoSpec { FracPermille = 500, VariantGenes = g };
            EvoSpec One(int[] g) => new EvoSpec { Mutants = 1, VariantGenes = g };
            EvoSpec Mut(int rate, int step, bool connected) => new EvoSpec
            {
                FracPermille = 0, MutPermille = rate, MutStep = step, MutGenes = new List<int> { Gene.Specialist },
                SpecialistRules = connected ? new SortedSet<int> { 230, 231, 232, 233 } : new SortedSet<int> { 99999 },
            };
            return new[]
            {
                new EvoPreset { Name = "M0-reference", Description = "Healthy adult, scenario 1, no evolution configured: the reference kernel.", Days = 30 },
                new EvoPreset { Name = "E01-neutral", Description = "Gut lining split half and half into two lineages with identical reference genes: neutral drift of a marker.", Evo = Half(null) },
                new EvoPreset { Name = "E02-spec500", Description = "Gut lining half and half; lineage B does half the specialist export work (specialist 500).", Evo = Half(Genes((Gene.Specialist, 500))) },
                new EvoPreset { Name = "E02-spec0", Description = "Gut lining half and half; lineage B never exports (specialist 0): the free rider takes over and the body starves.", Evo = Half(Genes((Gene.Specialist, 0))) },
                new EvoPreset { Name = "E03-neutral-single", Description = "One marked gut lining cell with reference genes among all the others: the neutral baseline for invasion.", Evo = One(null) },
                new EvoPreset { Name = "E03-spec500-single", Description = "One gut lining cell with specialist 500 among reference neighbours: can a partial free rider invade?", Evo = One(Genes((Gene.Specialist, 500))) },
                new EvoPreset { Name = "E03-spec0-single", Description = "One gut lining free rider (specialist 0) among reference neighbours: rare-mutant invasion, often fatal to the body.", Evo = One(Genes((Gene.Specialist, 0))) },
                new EvoPreset { Name = "E05-crowd500-single", Description = "Probe: one gut lining cell with crowd_sense 500 (ignores half the crowding signal) among reference neighbours.", Evo = One(Genes((Gene.CrowdSense, 500))) },
                new EvoPreset { Name = "E06-mut10", Description = "Spontaneous mutation: whole gut lining starts reference; 10% of gut divisions mutate specialist by up to 100.", Evo = Mut(100, 100, true) },
                new EvoPreset { Name = "E06-high", Description = "Spontaneous mutation, high: 30% of gut divisions mutate specialist by up to 300 (EVOLUTION.md ran it 120 days).", Days = 120, Evo = Mut(300, 300, true) },
                new EvoPreset { Name = "E06-high-control", Description = "Control for E06-high: same mutation, specialist gene disconnected from behaviour (no specialist rules).", Days = 120, Evo = Mut(300, 300, false) },
                new EvoPreset { Name = "L1-life", Fixture = "life", Scenario = "8", Description = "Life (LIFECYCLE.md): one founding cell in the womb (S08 gestation); cleavage, placenta, germ layers, vessels, heart, blood and organs develop in one continuous body. No evolution configured.", Days = 30 },
            };
        }
    }
}
