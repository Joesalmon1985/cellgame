namespace Cell.Sim.Physiology
{
    /// <summary>Placenta (owner E, physiology id 500), passive, embryo graph only. (1) O2, CO2, water, urea and lactate move by
    /// gradient between the Maternal exterior pool and the outer tissue pool, at PlacentaConductance per trophoblast per tick
    /// (capped at 1024): the trophoblast layer is the exchange surface, so before any trophoblast exists there is no exchange.
    /// (2) Washout: the mother's circulation carries away Budget.MaternalWashout1024[s] per 1024 of each substance left in the
    /// Maternal pool each tick, through the Maternal interface (all of the embryo's CO2, urea and lactate; part of the unused supply). Nutrients (glucose, amino acids, fatty acids) cross only by trophoblast Absorb rules.</summary>
    [Physiology(500)]
    public sealed class EmbryoPlacenta : IPhysiology
    {
        static readonly int[] Passive = { S.O2, S.CO2, S.Water, S.Urea, S.Lactate };


        public void Step(World w)
        {
            int local = w.LocalOfCompSafe(Budget.CEmbryoOuter);
            if (local < 0 || w.Comps[local].Exterior != Iface.Maternal) return;
            int pt = 3 * local + 1, pe = 3 * local + 2;
            long vt = w.PoolVol[pt], ve = w.PoolVol[pe];
            if (vt <= 0 || ve <= 0) return;
            int n = Budget.TTrophoblast < w.CountByType.Length ? w.CountByType[Budget.TTrophoblast] : 0;
            long rate = (long)n * Budget.PlacentaConductance;
            if (rate > 1024) rate = 1024;
            if (rate > 0)
                for (int k = 0; k < Passive.Length; k++)
                {
                    int s = Passive[k];
                    long a = w.PoolAmt[pt * World.PS + s], b = w.PoolAmt[pe * World.PS + s];
                    long f = ((a + b) * vt / (vt + ve) - a) * rate / 1024;   // into the tissue pool, toward equal concentration
                    w.PoolAmt[pt * World.PS + s] += f; w.PoolAmt[pe * World.PS + s] -= f;
                }
            var wash = Budget.MaternalWashout1024;
            for (int s = 0; s < World.PS; s++)
            {
                long out_ = w.PoolAmt[pe * World.PS + s] * wash[s] / 1024;
                if (out_ > 0) w.ExternalOut(Iface.Maternal, pe, s, out_);
            }
        }
    }
}
