using R = Cell.Sim.Rules.WaterRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Progenitor (id 19, owner C). Lives 2 days in Marrow, gathers body and bursts into 8 blood cells of one
    /// line (Differentiate with Burst; abstraction of amplifying divisions): red cells while blood Epo is high, otherwise
    /// by maturation stage (phagocytes, then red cells, then platelets). Targets are the type ids Budget.TRedCell,
    /// TPlatelet, TPhagocyte (owned by agents A and D). Daughters are released into marrow blood by Physiology/WaterMarrow.cs.</summary>
    [CellType(Budget.TProgenitor)]
    public sealed class Progenitor : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Progenitor";
            t.Rule(R.GlucoseOxLow, 40).Rule(R.FatOxLow, 5).Rule(R.ProgAbsorbGlucose).Rule(R.ProgAbsorbFatty).Rule(R.ProgAbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.ProgRedOnEpo).Rule(R.ProgPhagocyteYoung).Rule(R.ProgRedMid).Rule(R.ProgPlateletOld)
             .Rule(R.ProgGrowFA).Rule(R.ProgGrowAAEpo).Rule(R.ProgGrowAA);
        }
    }
}
