using R = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Generic cell (id 90): single-cell life in a dish and the bench stand-in for rule-evaluating adult types.
    /// Metabolises glucose, keeps its body, grows and divides when its pool is not crowded.</summary>
    [CellType(Budget.TGeneric)]
    public sealed class Generic : ICellType
    {
        public static void GenericGenome(TypeDef t)
        {
            t.Rule(R.MetaboliseGlucose).Rule(R.AbsorbGlucose).Rule(R.AbsorbAmino).Rule(R.MaintainBodyAA).Rule(R.MaintainBodyFA)
             .Rule(R.AbsorbFatty).Rule(R.GrowBodyAA).Rule(R.GrowBodyFA).Rule(R.DivideWhenRoomy);
        }
        public void Define(TypeDef t) { t.Name = "Generic"; t.Roles = Role.Placeholder; GenericGenome(t); }
    }
}
