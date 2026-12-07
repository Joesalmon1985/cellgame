namespace Cell.Sim.Physiology
{
    /// <summary>Release of new blood cells from the marrow (owner C, physiology id 301): every light or circulating cell in
    /// the Marrow tissue pool (the daughters of a progenitor burst) passes into the Marrow capillary pool, where blood flow
    /// carries it. Passive: moves cells between the two pools of one compartment; creates nothing, counts nothing.</summary>
    [Physiology(301)]
    public sealed class WaterMarrow : IPhysiology
    {
        public void Step(World w)
        {
            int local = w.LocalOfCompSafe(Budget.CMarrow);
            if (local < 0) return;
            int pt = 3 * local + 1, pb = 3 * local;
            if (w.PoolVol[pb] <= 0) return;
            var types = w.Reg.TypeById;
            int high = w.High;
            for (int i = 0; i < high; i++)
            {
                if (w.CAlive[i] == 0 || w.CPool[i] != pt) continue;
                var d = types[w.CType[i]];
                if ((d.Roles & (Role.Light | Role.Circulating)) == 0) continue;
                w.CPool[i] = pb; w.CProgress[i] = 0;
            }
        }
    }
}
