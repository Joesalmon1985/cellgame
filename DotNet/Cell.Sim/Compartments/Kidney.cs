namespace Cell.Sim.Compartments
{
    /// <summary>Adult compartment 7: Kidney. Owner: agent C. Numbers: Budget.Kidney (CompBudget).</summary>
    [Compartment(Budget.CKidney)]
    public sealed class KidneyCompartment : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "Kidney"; c.Graph = Graph.Adult; c.Kind = CompKind.Systemic; c.Exterior = Iface.Urine; }
    }
}
