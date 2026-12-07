namespace Cell.Sim.Compartments
{
    /// <summary>Embryo graph (owner E, Graph.Embryo, compartments 20-24). No blood flow: Standalone pools joined by Links
    /// (tissue-to-tissue exchange of substances and Morphogen at LinkRate). Outer is the surface: its exterior pool is the
    /// Maternal interface, and its "blood" pool is the outer fluid the surface cells face (the only paired pool in the
    /// embryo, so a cell there reads "I have a free outer surface"). Inner holds the inner cell mass; the three layer
    /// compartments hold the germ layers and the adult cells they make. Links: Outer-Inner, Inner-each layer.</summary>
    [Compartment(Budget.CEmbryoOuter)]
    public sealed class EmbryoOuter : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "EmbryoOuter"; c.Graph = Graph.Embryo; c.Kind = CompKind.Standalone; c.Exterior = Iface.Maternal; c.Links.Add(Budget.CEmbryoInner); }
    }

    [Compartment(Budget.CEmbryoInner)]
    public sealed class EmbryoInner : ICompartment
    {
        public void Define(CompartmentDef c)
        {
            c.Name = "EmbryoInner"; c.Graph = Graph.Embryo; c.Kind = CompKind.Standalone; c.Exterior = Iface.None;
            c.Links.Add(Budget.CEmbryoEctoderm); c.Links.Add(Budget.CEmbryoMesoderm); c.Links.Add(Budget.CEmbryoEndoderm);
        }
    }

    [Compartment(Budget.CEmbryoEctoderm)]
    public sealed class EmbryoEctoderm : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "EmbryoEctoderm"; c.Graph = Graph.Embryo; c.Kind = CompKind.Standalone; c.Exterior = Iface.None; }
    }

    [Compartment(Budget.CEmbryoMesoderm)]
    public sealed class EmbryoMesoderm : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "EmbryoMesoderm"; c.Graph = Graph.Embryo; c.Kind = CompKind.Standalone; c.Exterior = Iface.None; }
    }

    [Compartment(Budget.CEmbryoEndoderm)]
    public sealed class EmbryoEndoderm : ICompartment
    {
        public void Define(CompartmentDef c) { c.Name = "EmbryoEndoderm"; c.Graph = Graph.Embryo; c.Kind = CompKind.Standalone; c.Exterior = Iface.None; }
    }
}
