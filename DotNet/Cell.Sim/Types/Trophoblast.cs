using R = Cell.Sim.Rules.EmbryoRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Trophoblast (id 31, owner E): the outer cells. Absorbs glucose, amino acids and fatty acids from the Maternal
    /// exterior pool and releases them into the outer tissue fluid (from there they diffuse inward along the links); is the
    /// placental exchange surface for gases, water and waste (Physiology/EmbryoPlacenta.cs scales with the trophoblast count);
    /// grows and divides while its compartment is below TrophoCrowding; and, while young (Age below TrophoEmitAge), keeps Morphogen in its own pool up to TrophoMorphCap.</summary>
    [CellType(Budget.TTrophoblast)]
    public sealed class Trophoblast : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Trophoblast";
            t.Rule(R.Metabolise).Rule(R.AbsorbGlucose).Rule(R.EmitMorphogen).Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.MaternalGlucose).Rule(R.MaternalAmino).Rule(R.MaternalFatty)
             .Rule(R.ReleaseGlucose).Rule(R.ReleaseAmino).Rule(R.ReleaseFatty)
             .Rule(R.TrophoDivide).Rule(R.TrophoGrowAA).Rule(R.TrophoGrowFA);
        }
    }
}
