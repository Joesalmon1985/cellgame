using System;

namespace Cell.Sim.Fixtures
{
    /// <summary>THE labelled fixture builder: the only place (besides Divide and Differentiate) where cells appear, and only
    /// at tick 0. Fills pools with their budgeted starting amounts, spawns cells, then Build() seals the world and fixes the
    /// starting stocks of the matter ledger.</summary>
    public sealed class FixtureBuilder
    {
        public readonly World W;
        bool built;

        public FixtureBuilder(Registry reg, Graph graph, ulong seed, int capacity)
        {
            W = new World(reg, graph, seed, capacity);
            for (int c = 0; c < W.NC; c++)
            {
                var b = W.Comps[c].B;
                Fill(3 * c, b.BloodStart); Fill(3 * c + 1, b.TissueStart); if (W.Comps[c].HasExteriorPool) Fill(3 * c + 2, b.ExteriorStart);
            }
        }

        void Fill(int pool, long[] pairs)
        {
            if (W.PoolVol[pool] <= 0) return;
            for (int k = 0; k + 1 < pairs.Length; k += 2) W.PoolAmt[pool * World.PS + (int)pairs[k]] += pairs[k + 1];
        }

        /// <summary>Set a starting pool amount (tick 0 only).</summary>
        public FixtureBuilder SetPool(int pool, int s, long amount) { Check(); W.PoolAmt[pool * World.PS + s] = amount; return this; }
        /// <summary>LC12: a pool's volume, before the first tick only (the Life fixture's uteroplacental pool).</summary>
        public FixtureBuilder SetVolume(int pool, long vol) { Check(); W.PoolVol[pool] = vol; return this; }

        void Check() { if (built || W.Tick != 0) throw new InvalidOperationException("fixture already built"); }

        /// <summary>Spawn one cell of a type in a compartment's tissue pool (or blood pool). Cells with a lifespan get a
        /// random starting age so deaths are spread (steady state).</summary>
        public int Spawn(int type, int compId, bool inBlood = false)
        {
            Check();
            int pool = inBlood ? W.BloodPool(compId) : W.TissuePool(compId);
            int life = W.Reg.Type(type).B.LifespanTicks;
            return W.SpawnAtFixture(type, pool, life > 0 ? W.Rng.NextInt(life) : 0);
        }

        public FixtureBuilder SpawnMany(int type, int compId, int count, bool inBlood = false)
        {
            for (int k = 0; k < count; k++) Spawn(type, compId, inBlood);
            return this;
        }

        /// <summary>Spread cells over every blood pool in proportion to its volume (remainder to the first pools in order).</summary>
        public FixtureBuilder SpawnAcrossBlood(int type, int count)
        {
            Check();
            long total = 0; for (int c = 0; c < W.NC; c++) total += W.PoolVol[3 * c];
            if (total <= 0) throw new InvalidOperationException("no blood pools");
            int placed = 0;
            var per = new int[W.NC];
            for (int c = 0; c < W.NC; c++) { per[c] = (int)(count * W.PoolVol[3 * c] / total); placed += per[c]; }
            for (int c = 0; placed < count; c = (c + 1) % W.NC) if (W.PoolVol[3 * c] > 0) { per[c]++; placed++; }
            for (int c = 0; c < W.NC; c++) for (int k = 0; k < per[c]; k++) Spawn(type, W.Comps[c].Id, true);
            return this;
        }

        /// <summary>Place a type by its budget placement (Place pairs; Budget.CAllBlood = across blood).</summary>
        public FixtureBuilder PlaceFromBudget(TypeBudget tb, int asType)
        {
            for (int k = 0; k + 1 < tb.Place.Length; k += 2)
            {
                if (tb.Place[k] == Budget.CAllBlood) SpawnAcrossBlood(asType, tb.Place[k + 1]);
                else SpawnMany(asType, tb.Place[k], tb.Place[k + 1]);
            }
            return this;
        }

        public World Build()
        {
            Check();
            built = true;
            // Blood cells start spread along their pool (flow progress from the seeded generator), as if already
            // circulating; otherwise every blood pool leaves on one tick and the first circuit is synchronised (R14, A12).
            for (int i = 0; i < W.High; i++)
                if (W.CAlive[i] != 0 && W.CPool[i] % 3 == 0 && W.PoolVol[W.CPool[i]] > 0)
                    W.CProgress[i] = (int)W.Rng.NextLong(W.PoolVol[W.CPool[i]]);
            W.SealFixture();
            return W;
        }
    }
}
