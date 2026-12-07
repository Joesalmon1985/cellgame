namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 1: Venous. Owner: agent A. Numbers: Budget.Venous (CompBudget).</summary>
    [Compartment(Budget.CVenous)]
    public sealed class VenousCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Venous"; c.Graph = Graph.Adult; c.Kind = CompKind.VenousTrunk; c.Exterior = Iface.None; }
    }
}
