using R = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Bench placeholder for gut lining (id 93): absorbs food and water from the GutLumen pool and exports it to the gut capillary.</summary>
    [CellType(Budget.TPlaceholderGut)]
    public sealed class PlaceholderGut : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "PlaceholderGut"; t.Roles = Role.Placeholder;
            t.Rule(R.MetaboliseGlucose).Rule(R.AbsorbGlucose).Rule(R.ExportWater).Rule(R.LumenWater).Rule(R.ExportGlucose).Rule(R.ExportAmino).Rule(R.ExportFatty).Rule(R.ExportMineral)
             .Rule(R.LumenGlucose).Rule(R.LumenAmino).Rule(R.LumenFatty).Rule(R.LumenMineral)
             .Rule(R.AbsorbAmino).Rule(R.MaintainBodyAA).Rule(R.MaintainBodyFA);
        }
    }
}
