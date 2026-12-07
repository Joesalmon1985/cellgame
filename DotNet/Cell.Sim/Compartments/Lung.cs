namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 2: Lung. Owner: agent A. Numbers: Budget.Lung (CompBudget).</summary>
    [Compartment(Budget.CLung)]
    public sealed class LungCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Lung"; c.Graph = Graph.Adult; c.Kind = CompKind.Pulmonary; c.Exterior = Iface.Air; }
    }
}
