using R = Cell.Sim.Rules.WaterRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Blood stem cell (id 18, owner C). Lives in Marrow; when the marrow has a gap (Crowding below 1000: a
    /// progenitor died) it gathers a second body and divides asymmetrically into one progenitor, keeping its own type
    /// (self-renewal). Never dies of age.</summary>
    [CellType(Budget.TBloodStem)]
    public sealed class BloodStem : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "BloodStem";
            t.Rule(R.GlucoseOxLow, 20).Rule(R.FatOxLow).Rule(C.AbsorbGlucose).Rule(C.AbsorbFatty).Rule(R.StemAbsorbAmino).Rule(R.LactateOxLow).Rule(R.SmallAbsorbLactate)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.StemMakeProgenitor).Rule(R.StemGrowFA).Rule(R.StemGrowAA);
        }
    }
}
