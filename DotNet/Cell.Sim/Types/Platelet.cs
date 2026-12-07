namespace Cell.Sim.Types
{
    /// <summary>Platelet (id 2, owner D). A light cell (D14): no rules, no upkeep; rides blood and dies of age after about a day.
    /// Plugging is passive (Physiology/DefenseClot.cs): a platelet that reaches the breached Skin capillary is used up in the plug and
    /// lowers the breach's Damage signal. Made by progenitor bursts (owner C).</summary>
    [CellType(Budget.TPlatelet)]
    public sealed class Platelet : ICellType
    {
        public void Define(TypeDef t) { t.Name = "Platelet"; t.Roles = Role.Light; }
    }
}
