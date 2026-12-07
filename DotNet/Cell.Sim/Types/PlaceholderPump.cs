using R = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Bench placeholder for heart muscle (id 91): generic upkeep, contracts (Move work) to drive cardiac output.</summary>
    [CellType(Budget.TPlaceholderPump)]
    public sealed class PlaceholderPump : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "PlaceholderPump"; t.Roles = Role.Placeholder | Role.Pump;
            t.Rule(R.MetaboliseGlucose).Rule(R.AbsorbGlucose).Rule(R.AbsorbAmino).Rule(R.AbsorbFatty).Rule(R.MaintainBodyAA).Rule(R.MaintainBodyFA).Rule(R.Contract);
        }
    }
}
