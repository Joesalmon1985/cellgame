using System;
using System.Collections.Generic;

namespace Cell.Sim
{
    /// <summary>Experimental modes (owner, Darwinian phase). M0: reference behaviour, nothing inherited varies, no extra
    /// randomness, state hash identical to the pre-evolution kernel. M1: heritable strategies set at tick 0, no mutation.
    /// M2: as M1 plus mutation at cell division.</summary>
    public enum EvoMode { M0 = 0, M1 = 1, M2 = 2 }

    /// <summary>Heritable behavioural parameters, permille of the reference behaviour (1000 = the reference cell).</summary>
    public static class Gene
    {
        /// <summary>Specialist productivity: chance (permille) that a cell carries out a rule marked specialist when it would
        /// otherwise take it. A skipped specialist action keeps the materials in the cell and frees its one action this tick.</summary>
        public const int Specialist = 0;
        /// <summary>Growth-inhibition sensitivity: gain (permille) on the local Crowding signal the cell perceives in its rule
        /// conditions. Below 1000 the cell grows and divides in a more crowded tissue than the reference cell.</summary>
        public const int CrowdSense = 1;
        public const int Count = 2;
        public static readonly string[] Names = { "specialist", "crowd_sense" };
        public static readonly int[] Min = { 0, 0 };
        public static readonly int[] Max = { 1000, 2000 };
    }

    /// <summary>One clone: a set of cells sharing a founder lineage and an exact gene vector. A new clone starts at every
    /// mutation, so the clone table is the family tree at mutation resolution.</summary>
    public struct Clone
    {
        public int Id, Parent, Lineage, BornTick, FounderType;
        public int[] Genes;
    }

    /// <summary>Evolution settings, data only. Set on the world after the fixture is built and before the first tick.</summary>
    public sealed class EvoConfig
    {
        public EvoMode Mode = EvoMode.M0;
        /// <summary>Rule ids whose actions count as specialist work (benefit other cells at a cost to this cell).</summary>
        public SortedSet<int> SpecialistRules = new SortedSet<int>();
        /// <summary>Cell types whose divisions mutate (M2). Variation in non-dividing descendants comes only from their ancestors.</summary>
        public SortedSet<int> MutableTypes = new SortedSet<int>();
        /// <summary>Genes that may mutate (M2).</summary>
        public SortedSet<int> MutableGenes = new SortedSet<int>();
        /// <summary>Chance per division (permille) that the daughter carries a mutation in one mutable gene.</summary>
        public int MutPermille = 0;
        /// <summary>Largest change (permille units) of one mutation; the step is uniform in [-MutStep, +MutStep], excluding 0.</summary>
        public int MutStep = 100;
        public ulong Seed = 1;
    }

    public sealed partial class World
    {
        public const int MaxLineages = 64;
        public EvoConfig Evo;
        public bool EvoOn;
        public int[] CLineage, CClone;
        public int[] CGene;                 // [cell * Gene.Count + g]
        public readonly List<Clone> Clones = new List<Clone>();
        Rng evoRng;

        // ---- per-lineage tallies (observer reads; only kept when EvoOn) ----
        public long[] LinBirths, LinSpecDone, LinSpecSkipped;
        public long[] LinDeaths;           // [lineage * CauseInfo.Count + cause]
        /// <summary>Divisions whose cell had the body and ATP to divide but found no free cell slot: the computational cap,
        /// counted apart from local biological limits (which simply leave the Divide rule unpaid or its condition false).</summary>
        public long[] CapBlocked;          // per type
        /// <summary>LC8 (Life world): buds refused because the daughter's home tissue was full (biological space limit), per parent type.</summary>
        public long[] SpaceBlocked;

        /// <summary>Switches evolution on. Every cell starts in lineage 0, clone 0, with reference genes; the experiment
        /// then sets lineages and genes with <see cref="SetCellStrategy"/>. M0 changes nothing.</summary>
        public void EnableEvo(EvoConfig cfg)
        {
            if (Tick != 0) throw new InvalidOperationException("evolution is configured before the first tick");
            Evo = cfg; EvoOn = cfg.Mode != EvoMode.M0;
            CapBlocked ??= new long[nTypes];
            if (!EvoOn) return;
            CLineage = new int[Cap]; CClone = new int[Cap]; CGene = new int[Cap * Gene.Count];
            for (int k = 0; k < CGene.Length; k++) CGene[k] = 1000;
            LinBirths = new long[MaxLineages]; LinSpecDone = new long[MaxLineages]; LinSpecSkipped = new long[MaxLineages];
            LinDeaths = new long[MaxLineages * CauseInfo.Count];
            evoRng = Rng.Create(cfg.Seed * 0x9E3779B97F4A7C15UL + 0x51A3UL);
            Clones.Add(new Clone { Id = 0, Parent = -1, Lineage = 0, BornTick = 0, FounderType = -1, Genes = Ref() });
            for (int t = 0; t < nTypes; t++)
                for (int r = 0; r < tRules[t].Length; r++) tRules[t][r].Spec = cfg.SpecialistRules.Contains(tRules[t][r].Id);
        }

        /// <summary>G2 (Life checkpoints): the evolution configuration and state, so a game with somatic evolution saves and loads.</summary>
        internal void WriteEvo(System.IO.BinaryWriter b)
        {
            b.Write(Evo != null);
            if (Evo == null) return;
            b.Write((int)Evo.Mode); b.Write(Evo.MutPermille); b.Write(Evo.MutStep); b.Write(Evo.Seed);
            void Set(SortedSet<int> x) { b.Write(x.Count); foreach (var v in x) b.Write(v); }
            Set(Evo.SpecialistRules); Set(Evo.MutableTypes); Set(Evo.MutableGenes);
            if (!EvoOn) return;
            b.Write(evoRng.S0); b.Write(evoRng.S1); b.Write(evoRng.S2); b.Write(evoRng.S3);
            W(b, CLineage); W(b, CClone); W(b, CGene); W(b, LinBirths); W(b, LinSpecDone); W(b, LinSpecSkipped); W(b, LinDeaths);
            b.Write(Clones.Count);
            foreach (var c in Clones) { b.Write(c.Id); b.Write(c.Parent); b.Write(c.Lineage); b.Write(c.BornTick); b.Write(c.FounderType); W(b, c.Genes); }
        }

        internal void ReadEvo(System.IO.BinaryReader b)
        {
            if (!b.ReadBoolean()) return;
            var cfg = new EvoConfig { Mode = (EvoMode)b.ReadInt32(), MutPermille = b.ReadInt32(), MutStep = b.ReadInt32(), Seed = b.ReadUInt64() };
            void Set(SortedSet<int> x) { int n = b.ReadInt32(); for (int k = 0; k < n; k++) x.Add(b.ReadInt32()); }
            Set(cfg.SpecialistRules); Set(cfg.MutableTypes); Set(cfg.MutableGenes);
            int tick = Tick; Tick = 0; EnableEvo(cfg); Tick = tick;
            if (!EvoOn) return;
            evoRng.S0 = b.ReadUInt64(); evoRng.S1 = b.ReadUInt64(); evoRng.S2 = b.ReadUInt64(); evoRng.S3 = b.ReadUInt64();
            R(b, CLineage); R(b, CClone); R(b, CGene); R(b, LinBirths); R(b, LinSpecDone); R(b, LinSpecSkipped); R(b, LinDeaths);
            Clones.Clear();
            int nc = b.ReadInt32();
            for (int k = 0; k < nc; k++)
            {
                var c = new Clone { Id = b.ReadInt32(), Parent = b.ReadInt32(), Lineage = b.ReadInt32(), BornTick = b.ReadInt32(), FounderType = b.ReadInt32(), Genes = new int[Gene.Count] };
                R(b, c.Genes); Clones.Add(c);
            }
        }

        static int Bound(int v, int lo, int hi) => v < lo ? lo : v > hi ? hi : v;
        static int[] Ref() { var g = new int[Gene.Count]; for (int k = 0; k < g.Length; k++) g[k] = 1000; return g; }

        /// <summary>Experiment setup at tick 0: gives a living cell a lineage label and a gene vector (a new founder clone
        /// per distinct lineage and gene vector).</summary>
        public void SetCellStrategy(int cell, int lineage, int[] genes)
        {
            if (!EvoOn || Tick != 0) throw new InvalidOperationException("strategies are set at tick 0 with evolution on");
            if (lineage < 0 || lineage >= MaxLineages) throw new ArgumentOutOfRangeException(nameof(lineage));
            int clone = -1;
            for (int k = 0; k < Clones.Count; k++)
                if (Clones[k].Parent == -1 && Clones[k].Lineage == lineage && Same(Clones[k].Genes, genes)) { clone = k; break; }
            if (clone < 0)
            {
                clone = Clones.Count;
                Clones.Add(new Clone { Id = clone, Parent = -1, Lineage = lineage, BornTick = 0, FounderType = CType[cell], Genes = (int[])genes.Clone() });
            }
            CLineage[cell] = lineage; CClone[cell] = clone;
            for (int g = 0; g < Gene.Count; g++) CGene[cell * Gene.Count + g] = Bound(genes[g], Gene.Min[g], Gene.Max[g]);
        }

        static bool Same(int[] a, int[] b) { for (int k = 0; k < a.Length; k++) if (a[k] != b[k]) return false; return true; }

        /// <summary>A daughter takes its mother's lineage, clone and genes; in M2 a division of a mutable type may mutate one gene.</summary>
        void Inherit(int mother, int daughter, bool division)
        {
            int l = CLineage[mother];
            CLineage[daughter] = l; CClone[daughter] = CClone[mother];
            Array.Copy(CGene, mother * Gene.Count, CGene, daughter * Gene.Count, Gene.Count);
            LinBirths[l]++;
            if (!division || Evo.Mode != EvoMode.M2 || Evo.MutPermille <= 0 || !Evo.MutableTypes.Contains(CType[daughter]) || Evo.MutableGenes.Count == 0) return;
            if (evoRng.NextInt(1000) >= Evo.MutPermille) return;
            int pick = evoRng.NextInt(Evo.MutableGenes.Count), g = -1;
            foreach (var x in Evo.MutableGenes) { if (pick-- == 0) { g = x; break; } }
            int step = 1 + evoRng.NextInt(Evo.MutStep);
            if (evoRng.NextInt(2) == 0) step = -step;
            int k = daughter * Gene.Count + g;
            int nv = Bound(CGene[k] + step, Gene.Min[g], Gene.Max[g]);
            if (nv == CGene[k]) return;
            CGene[k] = nv;
            var genes = new int[Gene.Count]; Array.Copy(CGene, daughter * Gene.Count, genes, 0, Gene.Count);
            int id = Clones.Count;
            Clones.Add(new Clone { Id = id, Parent = CClone[mother], Lineage = l, BornTick = Tick, FounderType = CType[daughter], Genes = genes });
            CClone[daughter] = id;
            if (Obs != null) Obs.Mutated(mother, daughter, id, CClone[mother]);
        }

        /// <summary>True when this cell skips a specialist action it would otherwise take (its Specialist gene below 1000).</summary>
        bool SkipSpecialist(int i)
        {
            int g = CGene[i * Gene.Count + Gene.Specialist];
            if (g >= 1000) { LinSpecDone[CLineage[i]]++; return false; }
            if (evoRng.NextInt(1000) < g) { LinSpecDone[CLineage[i]]++; return false; }
            LinSpecSkipped[CLineage[i]]++; return true;
        }

        void MixEvo(Action<ulong> mix)
        {
            mix(evoRng.S0); mix(evoRng.S1); mix(evoRng.S2); mix(evoRng.S3); mix((ulong)Clones.Count);
            for (int i = 0; i < High; i++)
            {
                if (CAlive[i] == 0) continue;
                mix((ulong)CLineage[i]); mix((ulong)CClone[i]);
                for (int g = 0; g < Gene.Count; g++) mix((ulong)CGene[i * Gene.Count + g]);
            }
        }
    }
}
