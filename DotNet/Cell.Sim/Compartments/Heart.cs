namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 4: Heart. Owner: agent A. Numbers: Budget.Heart (CompBudget).</summary>
    [Compartment(Budget.CHeart)]
    public sealed class HeartCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Heart"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
