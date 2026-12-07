namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 0: Arterial. Owner: agent A. Numbers: Budget.Arterial (CompBudget).</summary>
    [Compartment(Budget.CArterial)]
    public sealed class ArterialCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Arterial"; c.Graph = Graph.Adult; c.Kind = CompKind.ArterialTrunk; c.Exterior = Iface.None; }
    }
}
