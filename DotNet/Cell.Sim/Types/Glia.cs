using R = Cell.Sim.Rules.GasRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Glia (id 6, owner A): Brain 5, and one satellite glia beside each motor neuron (Heart, Lung). They fuel the neurons: they take glucose from their tissue pool, burn some for their own
    /// upkeep and ferment the rest to lactate while the pool's lactate is below Budget.GliaLactateTarget, then export the
    /// lactate to the pool, where neurons take it up. Brain net use stays glucose + 6 O2 -> 6 CO2 + 6 water.</summary>
    [CellType(Budget.TGlia)]
    public sealed class Glia : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Glia"; t.Roles = Role.None;
            t.Rule(R.GliaMetabGlucose).Rule(Cell.Sim.Rules.IntegrationRules.GliaMetabLactate).Rule(R.GliaAbsorbGlucose).Rule(Cell.Sim.Rules.IntegrationRules.GliaAbsorbLactate).Rule(R.GliaExportLactate).Rule(R.GliaGlycolysis).Rule(R.GliaAbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA);
        }
    }
}
