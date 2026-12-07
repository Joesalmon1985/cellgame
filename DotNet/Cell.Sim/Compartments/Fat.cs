namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 9: Fat. Owner: agent B. Numbers: Budget.Fat (CompBudget).</summary>
    [Compartment(Budget.CFat)]
    public sealed class FatCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Fat"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
