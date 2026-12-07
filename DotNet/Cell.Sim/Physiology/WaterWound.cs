namespace Cell.Sim.Physiology
{
    /// <summary>An open wound does not close by itself (owner C, physiology id 302): in the tissue pools of the organs where
    /// fibroblasts are designed to live (Budget.Fibroblast.Place), the Damage signal is topped up by exactly what signal decay
    /// will remove this tick, so only Repair actions (fibroblasts) lower it. Active only if the world had fibroblasts at tick 0.</summary>
    [Physiology(302)]
    public sealed class WaterWound : IPhysiology
    {
        public void Step(World w)
        {
            if (Budget.TFibroblast >= w.Ledger.Count0.Length || w.Ledger.Count0[Budget.TFibroblast] == 0) return;
            long decay = Budget.SignalDecay1024[Sig.Damage];
            if (decay <= 0 || decay >= 1024) return;
            var place = Budget.Fibroblast.Place;
            for (int k = 0; k + 1 < place.Length; k += 2)
            {
                int local = w.LocalOfCompSafe(place[k]);
                if (local < 0) continue;
                int pt = 3 * local + 1;
                int v = w.Signal(pt, Sig.Damage);
                if (v <= 0) continue;
                // smallest top-up d with (v + d) - (v + d) * decay / 1024 >= v
                long d = ((long)v * decay + (1024 - decay) - 1) / (1024 - decay);
                while ((v + d) - (v + d) * decay / 1024 > v && d > 0) d--;
                while ((v + d) - (v + d) * decay / 1024 < v) d++;
                w.AddSignal(pt, Sig.Damage, (int)d);
            }
        }
    }
}
