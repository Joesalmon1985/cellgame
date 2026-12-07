namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 3: Brain. Owner: agent A. Numbers: Budget.Brain (CompBudget).</summary>
    [Compartment(Budget.CBrain)]
    public sealed class BrainCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Brain"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
