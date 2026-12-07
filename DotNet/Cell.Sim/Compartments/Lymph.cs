namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 13: Lymph. Owner: agent D. Numbers: Budget.Lymph (CompBudget).</summary>
    [Compartment(Budget.CLymph)]
    public sealed class LymphCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Lymph"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
