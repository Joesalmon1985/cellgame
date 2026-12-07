namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 8: Muscle. Owner: agent B. Numbers: Budget.Muscle (CompBudget).</summary>
    [Compartment(Budget.CMuscle)]
    public sealed class MuscleCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Muscle"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.None; }
    }
}
