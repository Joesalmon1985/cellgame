using R = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Bench placeholder for the breathing muscle (id 92): contracts in the Lung compartment to drive Air exchange.</summary>
    [CellType(Budget.TPlaceholderBreather)]
    public sealed class PlaceholderBreather : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "PlaceholderBreather"; t.Roles = Role.Placeholder;
            t.Rule(R.MetaboliseGlucose).Rule(R.AbsorbGlucose).Rule(R.AbsorbAmino).Rule(R.AbsorbFatty).Rule(R.MaintainBodyAA).Rule(R.MaintainBodyFA).Rule(R.Contract);
        }
    }
}
