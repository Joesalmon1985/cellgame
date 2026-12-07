namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 6: Liver. Owner: agent B. Numbers: Budget.Liver (CompBudget).</summary>
    [Compartment(Budget.CLiver)]
    public sealed class LiverCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Liver"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
