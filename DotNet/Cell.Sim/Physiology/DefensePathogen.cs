namespace Cell.Sim.Physiology
{
    /// <summary>Pathogen as a mechanism (owner D, physiology id 401). The load is a per-pool count (World.Pathogen) OUTSIDE the matter
    /// ledger (decision D1): microbes are not one of the 12 substances, so growth and killing neither create nor destroy accounted matter.
    /// Every tick, in pool order:
    /// 1. entry: Budget.PathogenEnvPerTick into the Skin tissue pool, scaled by how far the skin barrier (C's WaterSkin.BarrierPermille)
    ///    is below Budget.PathogenBarrierClosed (none with intact skin);
    /// 2. growth by Budget.PathogenGrowth1024 per tick up to Budget.PathogenCapPerPool;
    /// 3. lymph drainage: Budget.PathogenDrain1024 of each other tissue pool's load moves to the Lymph tissue pool and adds
    ///    drained / Budget.LymphAntigenDiv to the Lymph tissue Damage signal (antigen arriving at the nodes; it outlasts the load by its decay);
    /// 4. inflammation: an infected tissue pool and its capillary hold Damage of at least load / Budget.PathogenInflameDiv (capped);
    /// 5. harm: rule cells in a tissue pool with at least Budget.PathogenHarmMin load take damage; at 1,000 they die, cause Pathogen.</summary>
    [Physiology(401)]
    public sealed class DefensePathogen : IPhysiology
    {
        /// <summary>Pathogen entering the Skin tissue pool from the environment this tick for a given barrier (permille).</summary>
        public static long EntryThisTick(int barrierPermille)
        {
            int closed = Budget.PathogenBarrierClosed;
            return barrierPermille >= closed ? 0 : (long)Budget.PathogenEnvPerTick * (closed - barrierPermille) / closed;
        }

        public static long TotalLoad(World w) { long n = 0; for (int p = 0; p < w.NP; p++) n += w.Pathogen[p]; return n; }

        public void Step(World w)
        {
            int skin = w.LocalOfCompSafe(Budget.CSkin);
            if (skin >= 0)
            {
                long e = EntryThisTick(WaterSkin.BarrierPermille(w));
                if (e > 0) w.Pathogen[3 * skin + 1] += e;
            }
            int lymph = w.LocalOfCompSafe(Budget.CLymph);
            int lymphT = lymph >= 0 && w.PoolVol[3 * lymph + 1] > 0 ? 3 * lymph + 1 : -1;
            bool harm = false;
            for (int p = 0; p < w.NP; p++)
            {
                long load = w.Pathogen[p];
                if (load <= 0) continue;
                if (load < Budget.PathogenCapPerPool)
                {
                    long g = load * Budget.PathogenGrowth1024 / 1024;
                    if (g > Budget.PathogenCapPerPool - load) g = Budget.PathogenCapPerPool - load;
                    load += g;
                }
                if (p % 3 == 1 && lymphT >= 0 && p != lymphT)
                {
                    long dr = load * Budget.PathogenDrain1024 / 1024;
                    load -= dr; w.Pathogen[lymphT] += dr;
                    if (dr >= Budget.LymphAntigenDiv) w.AddSignal(lymphT, Sig.Damage, (int)(dr / Budget.LymphAntigenDiv));
                }
                w.Pathogen[p] = load;
                if (p % 3 != 1) continue;
                long lvl = load / Budget.PathogenInflameDiv;
                if (lvl > Budget.PathogenInflameCap) lvl = Budget.PathogenInflameCap;
                if (w.Signal(p, Sig.Damage) < lvl) w.SetSignal(p, Sig.Damage, (int)lvl);
                if (w.Signal(p - 1, Sig.Damage) < lvl) w.SetSignal(p - 1, Sig.Damage, (int)lvl);
                if (load >= Budget.PathogenHarmMin) harm = true;
            }
            if (!harm) return;
            var types = w.Reg.TypeById;
            int high = w.High;
            for (int i = 0; i < high; i++)
            {
                if (w.CAlive[i] == 0) continue;
                int p = w.CPool[i];
                long load = w.Pathogen[p];
                if (p % 3 != 1 || load < Budget.PathogenHarmMin || types[w.CType[i]].Light) continue;
                long dmg = load / Budget.PathogenHarmDiv;
                w.CDamage[i] += (int)(dmg > Budget.PathogenHarmMax ? Budget.PathogenHarmMax : dmg);
                if (w.CDamage[i] >= Budget.DamageMax) w.Kill(i, Cause.Pathogen);
            }
        }
    }

    /// <summary>Organism death by overwhelming infection (owner D, criterion id 40): the total pathogen load of all pools reaches
    /// Budget.SepsisLoad.</summary>
    [DeathCriterion(40)]
    public sealed class Sepsis : IDeathCriterion
    {
        public string Check(World w) => DefensePathogen.TotalLoad(w) >= Budget.SepsisLoad ? "overwhelming infection (sepsis)" : null;
    }
}
