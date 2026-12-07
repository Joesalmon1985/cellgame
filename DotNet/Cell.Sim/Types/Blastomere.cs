using R = Cell.Sim.Rules.EmbryoRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Blastomere (id 30, owner E): the founding cell (zygote, placed by the embryo fixture) and its cleavage
    /// daughters. Cleaves while it holds two bodies; when the outer compartment is full the older cells move inward and the
    /// younger ones that face the outer fluid become trophoblast; inner cells grow, divide while the inner compartment is
    /// roomy, and at CommitAge commit to a germ layer by the Morphogen level of their own pool.</summary>
    [CellType(Budget.TBlastomere)]
    public sealed class Blastomere : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Blastomere";
            t.Rule(R.Metabolise).Rule(R.AbsorbGlucose).Rule(R.AbsorbAmino).Rule(R.AbsorbFatty)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.Divide).Rule(R.HoldToDivide)
             .Rule(R.MoveInward).Rule(R.BecomeTrophoblast).Rule(R.HoldLowO2).Rule(R.HoldLowGlucose)
             .Rule(R.CommitEndoderm).Rule(R.CommitMesoderm).Rule(R.CommitEctoderm)
             .Rule(R.GrowAA).Rule(R.GrowFA);
        }
    }
}
