using C = Cell.Sim.Rules.CoreRules;
using R = Cell.Sim.Rules.FuelRules;

namespace Cell.Sim.Types
{
    /// <summary>Gut lining (id 11, Gut tissue pool; owner B). Absorbs food and water from the GutLumen pool and passes them to
    /// the gut capillary (its paired pool). Burns mostly amino acids. Lives half a day and is replaced by division of its
    /// neighbours while the gut is not crowded (Budget.Gut.Capacity); from half its lifespan on it grows a dividing body even when
    /// crowded (J1), so a death is replaced at once. In fasting it feeds from its own pool.</summary>
    [CellType(Budget.TGutLining)]
    public sealed class GutLining : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "GutLining"; t.Roles = Role.None;
            t.Rule(R.GutBurnAmino).Rule(R.GutBurnGlucose).Rule(R.GutBurnFat).Rule(R.GutFeedLumen).Rule(R.GutFeedFat).Rule(R.GutFeedPool)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.GutLumenAminoGrow).Rule(R.GutLumenFattyGrow).Rule(C.GrowBodyAA).Rule(C.GrowBodyFA).Rule(R.GutPrimeAA).Rule(R.GutPrimeFA).Rule(C.DivideWhenRoomy)
             .Rule(R.GutExportWater).Rule(R.GutExportGlucose).Rule(R.GutExportAmino).Rule(R.GutExportFatty).Rule(C.ExportMineral)
             .Rule(R.GutLumenWater).Rule(R.GutLumenGlucose).Rule(R.GutLumenAmino).Rule(R.GutLumenFatty).Rule(C.LumenMineral)
             .Rule(R.GutPoolAmino).Rule(R.GutPoolFatty).Rule(R.GutPoolGlucose)
             .Rule(R.GutTopUp);
        }
    }
}
