using System.Collections.Generic;

namespace Cell.Sim
{
    public enum ObsKind : byte { Birth = 1, BurstBirth = 2, Death = 3, Differentiation = 4, Mutation = 5 }

    /// <summary>One kernel event seen by the observer. Field use by kind:
    /// Birth (division): Slot/Uid = daughter, Other = mother, Type = type, Pool = pool, A = mother's lineage, B = mother's clone (-1 without evolution).
    /// BurstBirth: as Birth; Type is the daughter's type (the mother keeps her own).
    /// Death: Slot/Uid = the cell, Type, Pool, A = cause (Cause), B = lineage (-1 without evolution); Other = -1.
    /// Differentiation: Slot/Uid = the cell, A = from type, B = to type, Type = to type; Other = -1.
    /// Mutation: Slot/Uid = the daughter, Other = mother, A = new clone id, B = parent clone id.
    /// Within one division a Mutation event follows its Birth event.</summary>
    public struct ObsEvent
    {
        public ObsKind Kind;
        public int Tick, Slot, OtherSlot, Type, Pool, A, B;
        public long Uid, OtherUid;
    }

    /// <summary>Optional read-only tap on the kernel (viewer decision W3). The kernel writes it when <see cref="World.Obs"/> is
    /// non-null and never reads it; it is not part of <see cref="World.Hash"/> or checkpoints and draws no randomness.
    /// Per cell slot: identity and last action. Slots are reused, so use <see cref="Uid"/> as the identity.
    /// Events accumulate until the reader calls <see cref="ClearEvents"/> (for example after each tick).</summary>
    public sealed class Observer
    {
        public World W { get; private set; }
        /// <summary>Birth counter of the cell now (or last) in the slot; -1 for a slot never used since attach.</summary>
        public long[] Uid;
        /// <summary>Uid of the mother; -1 for fixture cells and cells already alive when the observer attached.</summary>
        public long[] ParentUid;
        /// <summary>Daughters produced (division and burst) since the cell was born or the observer attached.</summary>
        public int[] Children;
        /// <summary>Rule id, function and tick of the last action the cell carried out (-1 / Fn.None / -1 if none yet).</summary>
        public int[] LastRule, LastTick;
        public Fn[] LastFn;
        /// <summary>Tick at which the cell last skipped a specialist action (evolution on), or -1.</summary>
        public int[] SkippedSpec;
        public readonly List<ObsEvent> Events = new List<ObsEvent>(256);
        /// <summary>The next uid to be assigned (number of cells ever seen).</summary>
        public long NextUid;

        /// <summary>Attaches to a world at any tick: uids are given to the cells alive now, in slot order.</summary>
        public static Observer Attach(World w)
        {
            var o = new Observer { W = w };
            int cap = w.Cap;
            o.Uid = new long[cap]; o.ParentUid = new long[cap]; o.Children = new int[cap];
            o.LastRule = new int[cap]; o.LastTick = new int[cap]; o.LastFn = new Fn[cap]; o.SkippedSpec = new int[cap];
            for (int i = 0; i < cap; i++) { o.Uid[i] = -1; o.ParentUid[i] = -1; o.LastRule[i] = -1; o.LastTick[i] = -1; o.SkippedSpec[i] = -1; }
            var keep = w.ObsRestore;
            if (keep != null && keep.Uid.Length == cap)
            {
                // K2: a game save restored the creature identities (names are a function of seed and uid)
                System.Array.Copy(keep.Uid, o.Uid, cap); System.Array.Copy(keep.ParentUid, o.ParentUid, cap); System.Array.Copy(keep.Children, o.Children, cap);
                o.NextUid = keep.NextUid;
            }
            else for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0) o.Uid[i] = o.NextUid++;
            w.ObsRestore = null;
            w.Obs = o;
            return o;
        }

        /// <summary>Stops observing (the world's Obs becomes null).</summary>
        public void Detach() { if (W != null && W.Obs == this) W.Obs = null; }

        public void ClearEvents() => Events.Clear();

        // ---- kernel hooks (called only by World when Obs != null) ----
        internal void Alloc(int i)
        {
            Uid[i] = NextUid++; ParentUid[i] = -1; Children[i] = 0;
            LastRule[i] = -1; LastTick[i] = -1; LastFn[i] = Fn.None; SkippedSpec[i] = -1;
        }

        internal void Born(int mother, int daughter, bool burst)
        {
            var w = W;
            ParentUid[daughter] = Uid[mother]; Children[mother]++;
            Events.Add(new ObsEvent
            {
                Kind = burst ? ObsKind.BurstBirth : ObsKind.Birth, Tick = w.Tick, Slot = daughter, Uid = Uid[daughter], OtherSlot = mother, OtherUid = Uid[mother],
                Type = w.CType[daughter], Pool = w.CPool[daughter], A = w.EvoOn ? w.CLineage[mother] : -1, B = w.EvoOn ? w.CClone[mother] : -1,
            });
        }

        internal void Died(int i, Cause cause)
        {
            var w = W;
            Events.Add(new ObsEvent
            {
                Kind = ObsKind.Death, Tick = w.Tick, Slot = i, Uid = Uid[i], OtherSlot = -1, OtherUid = -1,
                Type = w.CType[i], Pool = w.CPool[i], A = (int)cause, B = w.EvoOn ? w.CLineage[i] : -1,
            });
        }

        internal void Differentiated(int i, int from, int to)
        {
            var w = W;
            Events.Add(new ObsEvent { Kind = ObsKind.Differentiation, Tick = w.Tick, Slot = i, Uid = Uid[i], OtherSlot = -1, OtherUid = -1, Type = to, Pool = w.CPool[i], A = from, B = to });
        }

        internal void Mutated(int mother, int daughter, int clone, int parentClone)
        {
            var w = W;
            Events.Add(new ObsEvent
            {
                Kind = ObsKind.Mutation, Tick = w.Tick, Slot = daughter, Uid = Uid[daughter], OtherSlot = mother, OtherUid = Uid[mother],
                Type = w.CType[daughter], Pool = w.CPool[daughter], A = clone, B = parentClone,
            });
        }

        internal void Acted(int i, int rule, Fn fn, int tick) { LastRule[i] = rule; LastFn[i] = fn; LastTick[i] = tick; }

        internal void SkippedSpecialist(int i, int tick) { SkippedSpec[i] = tick; }
    }

    public sealed partial class World
    {
        /// <summary>Optional observer (viewer). Written by the kernel when non-null, never read; not hashed, not checkpointed.</summary>
        public Observer Obs;
        /// <summary>K2: creature identities restored from a game save (GameSession.Load), taken over by the next
        /// <see cref="Observer.Attach"/>. Not hashed, not checkpointed.</summary>
        public ObserverIds ObsRestore;
    }

    /// <summary>K2: the observer's identity arrays as a game save keeps them (GAMEPLAY.md C6).</summary>
    public sealed class ObserverIds
    {
        public long[] Uid, ParentUid; public int[] Children; public long NextUid;

        public static ObserverIds Of(Observer o) => o == null ? null : new ObserverIds { Uid = (long[])o.Uid.Clone(), ParentUid = (long[])o.ParentUid.Clone(), Children = (int[])o.Children.Clone(), NextUid = o.NextUid };

        public void Write(System.IO.BinaryWriter b)
        {
            b.Write(Uid.Length); b.Write(NextUid);
            for (int i = 0; i < Uid.Length; i++) { b.Write(Uid[i]); b.Write(ParentUid[i]); b.Write(Children[i]); }
        }
        public static ObserverIds Read(System.IO.BinaryReader b)
        {
            int n = b.ReadInt32();
            var o = new ObserverIds { NextUid = b.ReadInt64(), Uid = new long[n], ParentUid = new long[n], Children = new int[n] };
            for (int i = 0; i < n; i++) { o.Uid[i] = b.ReadInt64(); o.ParentUid[i] = b.ReadInt64(); o.Children[i] = b.ReadInt32(); }
            return o;
        }
    }
}
