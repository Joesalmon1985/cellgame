using System;
using System.Globalization;
using System.IO;
using Cell.Sim;

namespace Cell.Run
{
    /// <summary>Building a body and its scenario for the runner verbs. Read-only use of the registry.</summary>
    public static class Setup
    {
        /// <summary>"adult" if a fixture of that name is registered, else "placeholder".</summary>
        public static string DefaultFixture(Registry reg)
        {
            foreach (var kv in reg.Fixtures)
            {
                var f = (IFixture)Activator.CreateInstance(kv.Value);
                if (string.Equals(f.Name, "adult", StringComparison.OrdinalIgnoreCase)) return "adult";
            }
            return "placeholder";
        }

        public static bool HasFixture(Registry reg, string name)
        {
            try { reg.Fixture(name); return true; } catch (System.Collections.Generic.KeyNotFoundException) { return false; }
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
                if (noNeurons) Cell.Sim.Scenarios.S07Exertion.Define(sc, true); else reg.Scenario(scenarioId).Define(sc);
            }
            return sc;
        }

        /// <summary>Runner-only diagnostic world (not a registered fixture, not the adult body): every adult type (ids 1-19) that is
        /// registered in Cell.Sim placed from its budget on the adult graph, nothing else, no clamps. Used to exercise the report and
        /// removal-table code before agent I's adult fixture exists. Results on it are never acceptance evidence.</summary>
        public const string BudgetPartial = "budget-partial";

        public static World BuildWorld(Registry reg, string fixture, ulong seed)
        {
            if (fixture != BudgetPartial) return reg.Fixture(fixture).Build(seed, reg);
            var fb = new Cell.Sim.Fixtures.FixtureBuilder(reg, Graph.Adult, seed, 6000);
            foreach (var kv in reg.TypeBudgets)
                if (kv.Key >= 1 && kv.Key <= 19 && kv.Key < reg.TypeById.Length && reg.TypeById[kv.Key] != null) fb.PlaceFromBudget(kv.Value, kv.Key);
            return fb.Build();
        }

        public static Simulation Make(Registry reg, string fixture, string scenario, ulong seed, out ScenarioBuilder sc, out int scenarioId, bool noNeurons = false)
        {
            var w = BuildWorld(reg, fixture, seed);
            sc = Scenario(reg, scenario, out scenarioId, noNeurons);
            return new Simulation(w, sc);
        }
    }
}
