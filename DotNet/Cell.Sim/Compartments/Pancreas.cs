namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 12: Pancreas. Owner: agent B. Numbers: Budget.Pancreas (CompBudget).</summary>
    [Compartment(Budget.CPancreas)]
    public sealed class PancreasCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Pancreas"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
