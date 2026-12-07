namespace Cell.Sim.Types
{
    /// <summary>Bench placeholder for alveolar cells (id 96): generic genome; counted as gas-exchange surface.</summary>
    [CellType(Budget.TPlaceholderAlveolar)]
    public sealed class PlaceholderAlveolar : ICellType
    {
        public void Define(TypeDef t) { t.Name = "PlaceholderAlveolar"; t.Roles = Role.Placeholder | Role.GasSurface; Generic.GenericGenome(t); }
    }
}
