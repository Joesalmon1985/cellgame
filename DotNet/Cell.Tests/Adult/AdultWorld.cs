using Cell.Sim;

namespace Cell.Tests.Adult
{
    /// <summary>Helpers for the integrated adult tests (no clamps: the world is AdultFixture as registered).</summary>
    public static class AdultWorld
    {
        public static ScenarioBuilder Scenario(int id)
        {
            var b = new ScenarioBuilder();
            Registry.Default.Scenario(id).Define(b);
            return b;
        }

        public static long ArterialO2(World w)
        {
            int pa = w.BloodPool(Budget.CArterial);
            long o2 = w.Amount(pa, S.O2);
            for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == pa && w.CType[i] == Budget.TRedCell) o2 += w.Inv[i * World.CS + S.O2];
            return o2;
        }

        public static long NeedDeaths(World w, int type)
        {
            long n = 0;
            for (int c = (int)Cause.Energy; c <= (int)Cause.Integrity; c++) n += w.Ledger.Deaths[type * CauseInfo.Count + c];
            return n;
        }

        public static long NeedDeathsAll(World w) { long n = 0; for (int t = 1; t <= 19; t++) n += NeedDeaths(w, t); return n; }

        public static long BodyWater(World w)
        {
            long s = 0;
            for (int p = 0; p < w.PoolVol.Length; p++) if (w.PoolVol[p] > 0 && !IsExterior(w, p)) s += w.PoolAmt[p * World.PS + S.Water];
            for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0) s += w.Inv[i * World.CS + S.Water];
            return s;
        }

        static bool IsExterior(World w, int p) => p % 3 == 2;

        public static long Conc(World w, int pool, int s) => w.PoolVol[pool] > 0 ? w.Amount(pool, s) * 1000 / w.PoolVol[pool] : 0;
    }
}
