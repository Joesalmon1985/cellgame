using R = Cell.Sim.Rules.WaterRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Fibroblast (id 9, owner C). Connective cell in Skin, Muscle, Gut and Heart; repairs wounds by lowering the
    /// Damage signal of its pool (an open wound does not close by itself: Physiology/WaterWound.cs). Never dies of age.</summary>
    [CellType(Budget.TFibroblast)]
    public sealed class Fibroblast : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Fibroblast";
            t.Rule(R.FatOxLow).Rule(R.GlucoseOxLow).Rule(C.AbsorbGlucose).Rule(C.AbsorbFatty).Rule(C.AbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.RepairWound);
        }
    }
}
