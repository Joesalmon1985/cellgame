using R = Cell.Sim.Rules.GasRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Neuron (id 5, owner A): Brain 10 (sensing and integration), Lung 2 (motor ends; N2: the Heart motor neuron moved to the Lung). Burns lactate
    /// supplied by glia. Reflex (D16): a neuron whose own pool carries Neural drive relays it to the Heart; a neuron that
    /// senses low O2 or high CO2 in the blood across its own wall sends drive to the Lung (breathing muscle). No cognition.</summary>
    [CellType(Budget.TNeuron)]
    public sealed class Neuron : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Neuron"; t.Roles = Role.Neuron;
            t.Rule(R.NeuronMetabLactate).Rule(R.NeuronAbsorbLactate).Rule(R.NeuronAbsorbAmino).Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.NeuronRelayToHeart).Rule(R.NeuronRelayToLung).Rule(R.NeuronSenseLowO2).Rule(R.NeuronSenseHighCO2)
             .Rule(Cell.Sim.Rules.IntegrationRules.NeuronBreathTone);
            // LC18 (Life world): fatty acid for the body before building it
            foreach (var r in t.Rules) { if (r.RuleId == C.MaintainBodyFA) t.LifeRule(Cell.Sim.Rules.EmbryoRules.LifeBodyFatty); t.LifeRules.Add(r); }
        }
    }
}
