namespace Cell.Sim.Types
{
    /// <summary>Bench placeholder for vessel lining (id 95): generic genome; counted as vessel lining per compartment.</summary>
    [CellType(Budget.TPlaceholderVessel)]
    public sealed class PlaceholderVessel : ICellType
    {
        public void Define(TypeDef t) { t.Name = "PlaceholderVessel"; t.Roles = Role.Placeholder | Role.VesselLining; Generic.GenericGenome(t); }
    }
}
