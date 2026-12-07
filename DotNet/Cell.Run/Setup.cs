using System;
using Cell.Sim;
using Cell.Sim.Scenarios;

namespace Cell.Run
{
    /// <summary>Building a body and its scenario for the runner verbs; the code is shared with other front ends in Cell.Sim EvoSetup.</summary>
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
        public static ScenarioBuilder Scenario(Registry reg, string spec, out int scenarioId, bool noNeurons = false) => EvoSetup.Scenario(reg, spec, out scenarioId, noNeurons);

        /// <summary>Runner-only diagnostic world (not a registered fixture, not the adult body): every adult type (ids 1-19) that is
        /// registered in Cell.Sim placed from its budget on the adult graph, nothing else, no clamps. Used to exercise the report and
        /// removal-table code before agent I's adult fixture exists. Results on it are never acceptance evidence.</summary>
        public const string BudgetPartial = EvoSetup.BudgetPartial;

        public static World BuildWorld(Registry reg, string fixture, ulong seed) => EvoSetup.BuildWorld(reg, fixture, seed);

        public static Simulation Make(Registry reg, string fixture, string scenario, ulong seed, out ScenarioBuilder sc, out int scenarioId, bool noNeurons = false)
            => EvoSetup.Make(reg, fixture, scenario, seed, out sc, out scenarioId, noNeurons);
    }
}
