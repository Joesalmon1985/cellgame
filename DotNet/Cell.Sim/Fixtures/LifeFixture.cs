
namespace Cell.Sim.Fixtures
{
    /// <summary>Life fixture (LC1, id 4, "life"): the continuous organism. One world holds the embryo compartments and every
    /// adult compartment; exactly ONE cell, the founding Blastomere, in the embryo's outer compartment. The embryo compartments
    /// start with the embryo fluid (as the embryo fixture). The adult compartments are organ primordia: their pools hold only
    /// water and mineral at the embryo fluid's concentration, no O2, fuel or building blocks; everything else must arrive by
    /// diffusion, transport or circulation. Every other cell appears by Divide or Differentiate. Capacity 3,000 cell agents.</summary>
    [Fixture(4)]
    public sealed class LifeFixture : IFixture
    {
        public string Name => "life";
        public const int Capacity = 3000;
        public World Build(ulong seed, Registry reg)
        {
            var fb = new FixtureBuilder(reg, Graph.Life, seed, Capacity);
            var w = fb.W;
            var fluid = Budget.EmbryoFluid(1000);
            long waterPer1000 = 0, mineralPer1000 = 0;
            for (int k = 0; k + 1 < fluid.Length; k += 2) { if (fluid[k] == S.Water) waterPer1000 = fluid[k + 1]; if (fluid[k] == S.Mineral) mineralPer1000 = fluid[k + 1]; }
            for (int c = 0; c < w.NC; c++)
            {
                if (w.Comps[c].Graph != Graph.Adult) continue;
                for (int r = 0; r < 3; r++)
                {
                    int p = 3 * c + r;
                    for (int s = 0; s < World.PS; s++) fb.SetPool(p, s, 0);
                    if (r == 2 || w.PoolVol[p] <= 0) continue;   // exterior pools (gut lumen) start empty
                    fb.SetPool(p, S.Water, waterPer1000 * w.PoolVol[p] / 1000);
                    fb.SetPool(p, S.Mineral, mineralPer1000 * w.PoolVol[p] / 1000);
                }
            }
            // LC12: the Maternal pool at the placenta is the mother's blood flowing past it each tick: Budget.UteroplacentalVol
            // (S08 holds it at the mother's blood composition, so its volume is how much maternal blood the placenta meets per tick).
            fb.SetVolume(w.ExteriorPool(Budget.CEmbryoOuter), Budget.UteroplacentalVol);
            // LC15: the placental branch holds a share of the fetoplacental blood (the outer "blood" pool; water at fluid concentration)
            int pb = w.BloodPool(Budget.CEmbryoOuter);
            long ratio = Budget.PlacentaBloodVol * 1000 / w.PoolVol[pb];
            for (int s = 0; s < World.PS; s++) fb.SetPool(pb, s, w.PoolAmt[pb * World.PS + s] * ratio / 1000);
            fb.SetVolume(pb, Budget.PlacentaBloodVol);
            fb.Spawn(Budget.TBlastomere, Budget.CEmbryoOuter);
            return fb.Build();
        }
    }
}
