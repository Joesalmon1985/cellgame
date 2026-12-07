using R = Cell.Sim.Rules.DefenseRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Lymphocyte (id 4, owner D). Lives in the Lymph tissue pool, where lymph drains pathogen from infected tissue
    /// (Physiology/DefensePathogen.cs). While pathogen is present it multiplies (clonal expansion) and kills the drained load; at rest it
    /// renews only when the Lymph is below its designed crowding.</summary>
    [CellType(Budget.TLymphocyte)]
    public sealed class Lymphocyte : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Lymphocyte";
            t.Rule(R.ImmuneGlucoseOx).Rule(R.ImmuneFatOx).Rule(R.ImmuneLactateOx).Rule(R.ImmuneAbsorbLactate).Rule(C.AbsorbGlucose).Rule(C.AbsorbAmino).Rule(C.AbsorbFatty)
             .Rule(R.LymphKillPathogen).Rule(R.LymphHelp).Rule(R.LymphDivideActive)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.LymphGrowAAActive).Rule(R.LymphGrowFAActive)
             .Rule(R.LymphDivideHomeo).Rule(R.LymphGrowAAHomeo).Rule(R.LymphGrowFAHomeo);
        }
    }
}
