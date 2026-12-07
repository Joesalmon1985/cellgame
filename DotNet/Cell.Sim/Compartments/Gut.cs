namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 5: Gut. Owner: agent B. Numbers: Budget.Gut (CompBudget).</summary>
    [Compartment(Budget.CGut)]
    public sealed class GutCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Gut"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.GutLumen; }
    }
}
