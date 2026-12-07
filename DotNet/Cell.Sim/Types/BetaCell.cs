using C = Cell.Sim.Rules.CoreRules;
using R = Cell.Sim.Rules.FuelRules;

namespace Cell.Sim.Types
{
    /// <summary>Beta cell (id 17, Pancreas tissue pool; owner B). Senses its own pool's glucose and, when it is high, secretes
    /// Insulin into the pancreas capillary; blood carries it to every organ (blood-borne signal).</summary>
    [CellType(Budget.TBetaCell)]
    public sealed class BetaCell : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "BetaCell"; t.Roles = Role.None;
            t.Rule(R.BetaBurnGlucose).Rule(R.BetaTakeGlucose)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA).Rule(C.AbsorbAmino)
             .Rule(R.BetaSecreteInsulin).Rule(R.BetaSecreteBasal)
             .Rule(R.BetaTopUp)
             .Rule(Cell.Sim.Rules.IntegrationRules.GliaMetabLactate).Rule(Cell.Sim.Rules.IntegrationRules.GliaAbsorbLactate);   // I10: lactate fallback
        }
    }
}
