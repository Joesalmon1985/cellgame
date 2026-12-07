namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 11: Marrow. Owner: agent C. Numbers: Budget.Marrow (CompBudget).</summary>
    [Compartment(Budget.CMarrow)]
    public sealed class MarrowCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Marrow"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
