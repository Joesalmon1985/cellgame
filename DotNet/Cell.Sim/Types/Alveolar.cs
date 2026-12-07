using R = Cell.Sim.Rules.GasRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Alveolar cell (id 12, owner A): the gas-exchange surface. Counted in the Pulmonary compartment; Air exchange
    /// is breathing work x alveolar count x Budget.AirConductance. Keeps itself alive on glucose or fat.</summary>
    [CellType(Budget.TAlveolar)]
    public sealed class Alveolar : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Alveolar"; t.Roles = Role.GasSurface;
            t.Rule(R.SmallMetabGlucose).Rule(R.SmallMetabFat).Rule(R.SmallAbsorbGlucose).Rule(R.SmallAbsorbFatty).Rule(R.SmallAbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA);
        }
    }
}
