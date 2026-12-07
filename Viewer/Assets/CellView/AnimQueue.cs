using System.Collections.Generic;

namespace CellView
{
    /// <summary>Kinds of presented kernel events, in presentation priority order (V6 P4): lower first. Birth .. Movement form
    /// the transition channel of a creature (sequenced: one at a time, in this order); Acquire .. DamageRepair the gesture
    /// channel (routine work; the latest of a kind replaces an older one).</summary>
    public enum AnimKind : byte
    {
        Birth = 0, Division = 1, Differentiation = 2, Death = 3, Movement = 4,
        Acquire = 5, Release = 6, Specialist = 7, DamageRepair = 8,
    }

    /// <summary>Data of one pending event. AtTick = kernel tick it happened; A, B by kind: Birth A = mother slot, B = birth pool;
    /// Division A = daughter slot; Differentiation A = from type, B = to type; Movement A = target pool (kernel), B = flags
    /// (1 = developmental); gesture kinds A = ActKind, B = kernel rule id (Observer.LastRule) or an <see cref="ActivityTable"/>
    /// pseudo-rule (passive exchange), C = amount for passive exchange (World.Inv difference).</summary>
    public struct PendingAnim
    {
        public int AtTick, A, B, C;
        public float Queued;
    }

    /// <summary>Presents queued events. Returns how long the presentation runs, real seconds (0 = finished at once).</summary>
    public interface IAnimPresenter
    {
        float Present(int slot, AnimKind kind, in PendingAnim data, PlayTier tier, float tps);
    }

    /// <summary>The animation-event queue between kernel events and their presentation (V6 P4, P5). Bounded by construction:
    /// per creature slot at most one pending entry per kind (a newer one of the same kind replaces it: counted as merged), so
    /// the queue never holds more than 9 x slots and never builds a backlog. Per creature, transitions run one at a time in
    /// priority order (a daughter's birth plays before her relocation); gestures run beside them. Policy by tier: Slow =
    /// everything plays completely; Medium = durations shortened by the presenter, gestures that cannot start at once are
    /// dropped; Fast = gestures and births/deaths short, relocations merged to the newest kernel pool (positions stream and
    /// reconcile). Reset() empties it (restart, seek, flat-out advance), after which the caller snaps to kernel state.</summary>
    public sealed class AnimQueue
    {
        public const int KindCount = 9;
        public const uint TransitionMask = 0x1F, GestureMask = 0x1E0;
        public readonly int Slots;
        readonly uint[] mask;
        readonly PendingAnim[] data;
        readonly float[] busyT, busyG;
        readonly List<int> dirty = new List<int>(1024);
        readonly byte[] inDirty;

        public int Pending { get; private set; }
        public int HighWater { get; private set; }
        public long Merged, Dropped, Pushed;
        public readonly long[] Started = new long[KindCount];
        /// <summary>Latest real time at which a started transition (Birth .. Movement) ends.</summary>
        public float TransitionsEnd { get; private set; }
        public int PendingTransitions { get; private set; }

        public AnimQueue(int slots)
        {
            Slots = slots;
            mask = new uint[slots]; data = new PendingAnim[slots * KindCount];
            busyT = new float[slots]; busyG = new float[slots]; inDirty = new byte[slots];
        }

        public void Push(int slot, AnimKind kind, in PendingAnim d)
        {
            if (slot < 0 || slot >= Slots) return;
            uint bit = 1u << (int)kind;
            Pushed++;
            if ((mask[slot] & bit) != 0) Merged++;
            else
            {
                Pending++;
                if (bit <= TransitionMask) PendingTransitions++;
                if (Pending > HighWater) HighWater = Pending;
            }
            mask[slot] |= bit;
            data[slot * KindCount + (int)kind] = d;
            if (inDirty[slot] == 0) { inDirty[slot] = 1; dirty.Add(slot); }
        }

        public bool Has(int slot, AnimKind kind) => (mask[slot] & (1u << (int)kind)) != 0;
        public bool TransitionRunning(int slot, float now) => busyT[slot] > now;

        /// <summary>Forgets everything about a slot (death, slot reuse).</summary>
        public void ClearSlot(int slot)
        {
            uint m = mask[slot];
            if (m != 0)
            {
                for (int k = 0; k < KindCount; k++) if ((m & (1u << k)) != 0) { Pending--; if (k <= (int)AnimKind.Movement) PendingTransitions--; }
                mask[slot] = 0;
            }
            busyT[slot] = 0f; busyG[slot] = 0f;
        }

        /// <summary>Empties the queue (the caller reconciles the visual state with the kernel directly).</summary>
        public void Reset()
        {
            for (int i = 0; i < dirty.Count; i++) { mask[dirty[i]] = 0; inDirty[dirty[i]] = 0; }
            dirty.Clear();
            System.Array.Clear(busyT, 0, Slots); System.Array.Clear(busyG, 0, Slots);
            Pending = 0; PendingTransitions = 0; TransitionsEnd = 0f;
        }

        /// <summary>True while a transition is pending or still playing (single step waits for this, V6 P3).</summary>
        public bool TransitionsBusy(float now) => PendingTransitions > 0 || TransitionsEnd > now;

        /// <summary>Starts what can start now. Transitions: the lowest pending kind of a slot whose previous transition has
        /// finished. Gestures: the lowest pending gesture of a slot whose previous gesture has finished; at Medium and Fast a
        /// gesture that cannot start at once is dropped (it is routine and will recur).</summary>
        public void Dispatch(float now, IAnimPresenter p, PlayTier tier, float tps)
        {
            int w = 0;
            for (int i = 0; i < dirty.Count; i++)
            {
                int s = dirty[i];
                uint m = mask[s];
                if ((m & TransitionMask) != 0 && busyT[s] <= now)
                {
                    int k = Lowest(m & TransitionMask);
                    m &= ~(1u << k); Pending--; PendingTransitions--;
                    mask[s] = m;
                    float dur = p.Present(s, (AnimKind)k, data[s * KindCount + k], tier, tps);
                    Started[k]++;
                    busyT[s] = now + dur;
                    if (busyT[s] > TransitionsEnd) TransitionsEnd = busyT[s];
                    m = mask[s];   // the presenter may have queued a follow-up (settling after a birth)
                }
                if ((m & GestureMask) != 0)
                {
                    if (busyG[s] <= now)
                    {
                        int k = Lowest(m & GestureMask);
                        m &= ~(1u << k); Pending--;
                        float dur = p.Present(s, (AnimKind)k, data[s * KindCount + k], tier, tps);
                        Started[k]++;
                        busyG[s] = now + dur;
                        if (tier != PlayTier.Slow) { int c = Count(m & GestureMask); Dropped += c; Pending -= c; m &= ~GestureMask; }
                    }
                    else if (tier != PlayTier.Slow) { int c = Count(m & GestureMask); Dropped += c; Pending -= c; m &= ~GestureMask; }
                    mask[s] = m;
                }
                if (mask[s] != 0) dirty[w++] = s; else inDirty[s] = 0;
            }
            dirty.RemoveRange(w, dirty.Count - w);
        }

        static int Lowest(uint m) { int k = 0; while ((m & 1u) == 0) { m >>= 1; k++; } return k; }
        static int Count(uint m) { int c = 0; while (m != 0) { c += (int)(m & 1u); m >>= 1; } return c; }
    }
}
