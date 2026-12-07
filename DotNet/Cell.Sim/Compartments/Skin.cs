namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 10: Skin. Owner: agent C. Numbers: Budget.Skin (CompBudget).</summary>
    [Compartment(Budget.CSkin)]
    public sealed class SkinCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Skin"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.BodySurface; }
    }
}
