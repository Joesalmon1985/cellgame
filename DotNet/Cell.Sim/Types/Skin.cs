using R = Cell.Sim.Rules.WaterRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Skin cell (id 8, owner C). Lives in the Skin tissue pool; its count sets the surface barrier
    /// (Physiology/WaterSkin.cs: water loss, and the pathogen-entry hook for agent D). Lifespan 3 days: a young cell gathers a
    /// second body, a mature cell divides once and its daughter replaces it.</summary>
    [CellType(Budget.TSkin)]
    public sealed class Skin : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Skin";
            t.Rule(R.FatOxLow).Rule(R.GlucoseOxLow).Rule(C.AbsorbGlucose).Rule(C.AbsorbFatty).Rule(R.ProgAbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.SkinRenew).Rule(R.SkinGrowAA).Rule(R.SkinGrowFA).Rule(R.SkinGrowGapAA).Rule(R.SkinGrowGapFA);
        }
    }
}
