namespace Cell.Sim.Physiology
{
    /// <summary>Passive water loss through the BodySurface interface from the Skin tissue pool (owner C, physiology id 300).
    /// Loss per tick = the designed daily surface loss (Budget.DailySurfaceWater, spread exactly over the day) when the skin
    /// has its designed cell count; with fewer skin cells the barrier falls and the loss rises linearly to
    /// Budget.SkinOpenLossFactor times the designed loss with none. Scaled by the skin tissue's water concentration
    /// (dry skin loses less). Active only in a world with a Skin compartment whose fixture had skin cells at tick 0.</summary>
    [Physiology(300)]
    public sealed class WaterSkin : IPhysiology
    {
        /// <summary>Surface barrier, permille: living skin cells against the designed count (capped at 1000). 1000 when the world
        /// has no skin compartment or started without skin cells. Hook for agent D: scale pathogen entry at the body
        /// surface by (1000 - BarrierPermille).</summary>
        public static int BarrierPermille(World w)
        {
            if (w.LocalOfCompSafe(Budget.CSkin) < 0 || Budget.TSkin >= w.Ledger.Count0.Length || w.Ledger.Count0[Budget.TSkin] == 0) return 1000;
            int design = Budget.Skin_.Count;
            int n = w.CountByType[Budget.TSkin];
            return n >= design ? 1000 : n * 1000 / design;
        }

        /// <summary>Designed loss this tick (before hydration scaling) for a given barrier.</summary>
        public static long LossThisTick(int tick, int barrierPermille)
        {
            long d = Budget.DailySurfaceWater, k = tick % Budget.TicksPerDay;
            long full = d * (k + 1) / Budget.TicksPerDay - d * k / Budget.TicksPerDay;
            long open = full * Budget.SkinOpenLossFactor;
            return open - (open - full) * barrierPermille / 1000;
        }

        public void Step(World w)
        {
            int local = w.LocalOfCompSafe(Budget.CSkin);
            if (local < 0 || Budget.TSkin >= w.Ledger.Count0.Length || w.Ledger.Count0[Budget.TSkin] == 0) return;
            int pt = 3 * local + 1;
            long vol = w.PoolVol[pt];
            if (vol <= 0) return;
            long loss = LossThisTick(w.Tick, BarrierPermille(w));
            long conc = w.PoolAmt[pt * World.PS + S.Water] / vol;            // per volume unit
            loss = loss * conc / Budget.PlasmaWaterPerVolume;
            if (loss > 0) w.ExternalOut(Iface.BodySurface, pt, S.Water, loss);
        }
    }
}
