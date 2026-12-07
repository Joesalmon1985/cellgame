namespace Cell.Sim.Types
{
    /// <summary>Bench placeholder for red cells and platelets in transit (id 94): light agent, evaluates no rules (D14).</summary>
    [CellType(Budget.TPlaceholderLight)]
    public sealed class PlaceholderLight : ICellType
    {
        public void Define(TypeDef t) { t.Name = "PlaceholderLight"; t.Roles = Role.Placeholder | Role.Light; }
    }
}
