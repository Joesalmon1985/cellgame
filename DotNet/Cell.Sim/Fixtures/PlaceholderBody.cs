namespace Cell.Sim.Fixtures
{
    /// <summary>Kernel placeholder body (bench and health run ONLY; not the adult fixture): the 3,000-cell adult placement from
    /// the budget, every type replaced by a placeholder role (light carrier, pump, breather, gut absorber, vessel, alveolar,
    /// generic). Fed by S01 through the GutLumen interface; breathes through Air. Labelled throughput fixture, not biology.</summary>
    public static class PlaceholderBody
    {
        public static int PlaceholderFor(int adultType, int compId)
        {
            switch (adultType)
            {
                case Budget.TRedCell: case Budget.TPlatelet: return Budget.TPlaceholderLight;
                case Budget.THeartMuscle: return Budget.TPlaceholderPump;
                case Budget.TSkeletalMuscle: return compId == Budget.CLung ? Budget.TPlaceholderBreather : Budget.TGeneric;
                case Budget.TAlveolar: return Budget.TPlaceholderAlveolar;
                case Budget.TVesselLining: return Budget.TPlaceholderVessel;
                case Budget.TGutLining: return Budget.TPlaceholderGut;
                default: return Budget.TGeneric;
            }
        }

        public static World Build(ulong seed, Registry reg = null, int capacity = 6000)
        {
            reg = reg ?? Registry.Default;
            var fb = new FixtureBuilder(reg, Graph.Adult, seed, capacity);
            foreach (var kv in reg.TypeBudgets)
            {
                var tb = kv.Value;
                if (tb.Id < 1 || tb.Id > 19) continue;
                for (int k = 0; k + 1 < tb.Place.Length; k += 2)
                {
                    int comp = tb.Place[k], n = tb.Place[k + 1], pt = PlaceholderFor(tb.Id, comp);
                    if (comp == Budget.CAllBlood) fb.SpawnAcrossBlood(pt, n);
                    else fb.SpawnMany(pt, comp, n);
                }
            }
            return fb.Build();
        }
    }
}

namespace Cell.Sim.Fixtures
{
    [Fixture(90)]
    public sealed class PlaceholderFixture : IFixture
    {
        public string Name => "placeholder";
        public World Build(ulong seed, Registry reg) => PlaceholderBody.Build(seed, reg);
    }
}
