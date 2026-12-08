using System;

namespace Cell.Sim
{
    /// <summary>G2/G3 (MVP.md): the only kernel operations a player command may perform. Each one is small, uses the kernel's
    /// own accounting (matter through Iface.Divine, ATP as Ledger.AtpDivine, deaths through Kill) and returns what it did.
    /// Validation (power, mode, targets) is done by <see cref="Game.GameSession"/>; these methods only refuse impossible input.</summary>
    public sealed partial class World
    {
        /// <summary>G3: the possessed cell slot (-1 none), its pending ordered rule id (-1 none) and the last order's outcome.</summary>
        public int PossessedCell = -1, PossessOrder = -1, PossessResult;
        public const int PossessNone = 0, PossessAccepted = 1, PossessRefused = 2, PossessNotOwnRule = 3;


        /// <summary>Rule ids the cell's type may take, in its own priority order (the legal primitive actions for possession).</summary>
        public int[] RuleIdsOf(int cell)
        {
            var rules = tRules[CType[cell]];
            var ids = new int[rules.Length];
            for (int k = 0; k < rules.Length; k++) ids[k] = rules[k].Id;
            return ids;
        }

        /// <summary>Matter created into a pool (Nourish, Hydrate, Oxygenate).</summary>
        public void DivineIn(int pool, int s, long amount) { if (amount > 0) ExternalIn(Iface.Divine, pool, s, amount); }

        /// <summary>Matter removed from a pool (Cleanse). Returns the amount removed.</summary>
        public long DivineOut(int pool, int s, long amount) => amount > 0 ? ExternalOut(Iface.Divine, pool, s, amount) : 0;

        /// <summary>Matter created inside one cell (a miracle aimed at a single creature).</summary>
        public void DivineIntoCell(int cell, int slot, int amount) { if (amount > 0) ExternalInToCell(Iface.Divine, cell, slot, amount); }

        /// <summary>Energise: ATP put into a cell, booked as AtpDivine.</summary>
        public void DivineAtp(int cell, int amount)
        {
            if (amount <= 0 || !IsAlive(cell)) return;
            Inv[cell * CS + S.ATP] += amount; Ledger.AtpDivine += amount;
        }

        /// <summary>The ATP a cell type spends on upkeep per tick (used to size Energise).</summary>
        public int UpkeepOf(int cell) => tUpkeep[CType[cell]];

        /// <summary>Heal: damage reduced by up to amount, never below the cell's irreversible wear (LC21). Returns the reduction.</summary>
        public int Heal(int cell, int amount)
        {
            if (!IsAlive(cell)) return 0;
            int floor = CWear != null ? CWear[cell] : 0;
            int before = CDamage[cell];
            CDamage[cell] = Math.Max(floor, before - amount);
            return before - CDamage[cell];
        }

        /// <summary>Smite one cell: it dies (Removed); its body and contents return to its pool as in any death.</summary>
        public bool Smite(int cell) { if (!IsAlive(cell)) return false; Kill(cell, Cause.Removed); return true; }

        /// <summary>Smite pathogens in a pool: removes up to amount of the load. Returns the load removed.</summary>
        public long SmitePathogen(int pool, long amount)
        {
            long have = Pathogen[pool]; if (amount > have) amount = have;
            Pathogen[pool] -= amount; return amount;
        }

        /// <summary>Inspire: raises an existing signal channel in a pool (signals are not conserved).</summary>
        public void Inspire(int pool, int channel, int level) { PoolSig[pool * NSig + channel] += level; }

        /// <summary>Bless: sets one heritable gene of a living cell (evolution must be on). Daughters inherit it as usual.</summary>
        public bool SetGene(int cell, int gene, int value)
        {
            if (!EvoOn || !IsAlive(cell) || gene < 0 || gene >= Gene.Count) return false;
            CGene[cell * Gene.Count + gene] = Math.Max(Gene.Min[gene], Math.Min(Gene.Max[gene], value));
            // the blessed cell founds a new clone of its lineage, so its descendants are tracked like a mutation's
            var genes = new int[Gene.Count]; Array.Copy(CGene, cell * Gene.Count, genes, 0, Gene.Count);
            int id = Clones.Count;
            Clones.Add(new Clone { Id = id, Parent = CClone[cell], Lineage = CLineage[cell], BornTick = Tick, FounderType = CType[cell], Genes = genes });
            CClone[cell] = id;
            return true;
        }

        public int DamageOf(int cell) => CDamage[cell];
        public int WearOf(int cell) => CWear != null ? CWear[cell] : 0;
        public int AgeOf(int cell) => CAge[cell];
        public int PoolOf(int cell) => CPool[cell];
        public int TypeIdOf(int cell) => CType[cell];
        public int BornTickOf(int cell) => CBornTick[cell];
        public int SlotOf(int cell, int slot) => Inv[cell * CS + slot];
        public int HighWater => High;
    }
}
