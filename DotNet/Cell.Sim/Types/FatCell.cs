using C = Cell.Sim.Rules.CoreRules;
using R = Cell.Sim.Rules.FuelRules;

namespace Cell.Sim.Types
{
    /// <summary>Fat cell (id 10, Fat tissue pool; owner B). Fed (Insulin): takes fatty acids and stores them as stored fat.
    /// Unfed, while its pool is short of fatty acid: releases stored fat and exports it. Burns its own fat.</summary>
    [CellType(Budget.TFatCell)]
    public sealed class FatCell : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "FatCell"; t.Roles = Role.None;
            t.Rule(R.FatOwnLipolysis).Rule(R.FatBurnFat).Rule(R.FatBurnGlucose).Rule(R.FatLipolysis)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA).Rule(C.AbsorbAmino)
             .Rule(R.FatExportFattyFast).Rule(R.FatExportFatty)   // G17
             .Rule(R.FatStore).Rule(R.FatTakeFatty).Rule(R.FatTakeGlucose);
        }
    }
}
