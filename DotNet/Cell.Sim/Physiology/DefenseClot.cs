namespace Cell.Sim.Physiology
{
    /// <summary>Bleeding and the platelet plug (owner D, physiology id 400). The Skin capillary is breached while its Damage signal is
    /// at or above Budget.BreachDamageLevel (an injury event adds its damage there). While breached:
    /// 1. every platelet in the Skin capillary is used up in the plug (it dies, cause Injury; its body stays in the pool) and lowers the
    ///    breach's Damage by Budget.PlugPerPlatelet;
    /// 2. if still breached, Budget.BleedPermillePerTick of the Skin capillary's contents and of the blood cells in it leave through
    ///    BodySurface (the cells chosen with the world RNG), and the Damage level is topped up by exactly what signal decay will remove
    ///    this tick, so a breach does not close by itself (as C2 does for wounds) and only platelets close it.
    /// Below the breach level the signal decays normally. Passive: no cell is created and nothing is counted here.</summary>
    [Physiology(400)]
    public sealed class DefenseClot : IPhysiology
    {
        public void Step(World w)
        {
            int local = w.LocalOfCompSafe(Budget.CSkin);
            if (local < 0) return;
            int pb = 3 * local;
            if (w.PoolVol[pb] <= 0) return;
            int d = w.Signal(pb, Sig.Damage);
            if (d < Budget.BreachDamageLevel) return;

            int high = w.High;
            for (int i = 0; i < high && d >= Budget.BreachDamageLevel; i++)
            {
                if (w.CAlive[i] == 0 || w.CPool[i] != pb || w.CType[i] != Budget.TPlatelet) continue;
                w.Kill(i, Cause.Injury);
                d -= Budget.PlugPerPlatelet;
            }
            if (d < 0) d = 0;
            w.SetSignal(pb, Sig.Damage, d);
            if (d < Budget.BreachDamageLevel) return;

            for (int s = 0; s < World.PS; s++)
            {
                long m = w.PoolAmt[pb * World.PS + s] * Budget.BleedPermillePerTick / 1000;
                if (m > 0) w.ExternalOut(Iface.BodySurface, pb, s, m);
            }
            for (int i = 0; i < high; i++)
                if (w.CAlive[i] != 0 && w.CPool[i] == pb && w.Rng.NextInt(1000) < Budget.BleedPermillePerTick) w.KillOutside(i, Cause.Injury, Iface.BodySurface);

            w.AddSignal(pb, Sig.Damage, HoldTopUp(d, Budget.SignalDecay1024[Sig.Damage]));
        }

        /// <summary>Smallest x with (v + x) - ceil((v + x) * decay / 1024) >= v (the kernel's rounded-up decay, R11).</summary>
        public static int HoldTopUp(int v, int decay)
        {
            if (v <= 0 || decay <= 0 || decay >= 1024) return 0;
            long x = (long)v * decay / (1024 - decay);
            while (x > 0 && After(v + x - 1, decay) >= v) x--;
            while (After(v + x, decay) < v) x++;
            return (int)x;
        }

        static long After(long v, int decay) => v - (v * decay + 1023) / 1024;
    }
}
