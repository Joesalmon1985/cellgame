using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Per-creature visual state in plain arrays indexed by kernel cell slot (one owner: this class). Identity is the
    /// observer uid: a slot whose uid changed (slot reused after a death) is reset. All positions are cosmetic (decision W7);
    /// the data-driven parts are which pool a cell is in (World.CPool), its type (World.CType), whether it lives (World.CAlive)
    /// and its uid (Observer.Uid). Reads the kernel only.</summary>
    public sealed class CreaturePopulation
    {
        readonly WorldLayout L;
        readonly World W;
        readonly Observer O;
        public readonly int Cap;

        // ---- per slot (index = kernel slot) ----
        public readonly long[] SlotUid;       // Observer.Uid when spawned; -1 = no creature
        public readonly short[] SlotType;     // World.CType
        public readonly int[] SlotPool;       // World.CPool as last seen
        public readonly byte[] Active;        // 1 = drawn (World.CAlive at last sync)
        public readonly Vector3[] Pos;        // cosmetic current position
        public readonly Vector3[] Goal;       // cosmetic place in the pool's area this frame
        public readonly int[] Branch;         // trunk branch while in a trunk pool (cosmetic)
        public readonly float[] PathT;        // trunk branch parameter or capillary loop parameter (cosmetic)
        public readonly float[] HomeA, HomeB, Lateral, Phase;   // hash of uid (cosmetic)
        public readonly float[] Travel;       // seconds since the pool changed
        public readonly float[] Grow;         // 0..1 spawn grow-in (cosmetic)
        readonly int[] entries;               // pool entries since spawn (varies the hashed choices)
        readonly byte[] spawnFromParent;
        readonly Vector3[] spawnPos;

        public int ActiveCount { get; private set; }
        public int PoolChangesLastSync { get; private set; }
        public float Time { get; private set; }

        /// <summary>Maximum travel speed between areas, units per second, at 1 tick/s; scales up with the playback speed.</summary>
        public float BaseTravelSpeed = 18f;
        /// <summary>A creature further than this from its goal (or travelling longer than SnapSeconds) jumps there.</summary>
        public float SnapDistance = 70f, SnapSeconds = 2.5f;

        public CreaturePopulation(WorldLayout layout, World w, Observer obs)
        {
            L = layout; W = w; O = obs; Cap = w.Cap;
            SlotUid = new long[Cap]; SlotType = new short[Cap]; SlotPool = new int[Cap]; Active = new byte[Cap];
            Pos = new Vector3[Cap]; Goal = new Vector3[Cap]; Branch = new int[Cap]; PathT = new float[Cap];
            HomeA = new float[Cap]; HomeB = new float[Cap]; Lateral = new float[Cap]; Phase = new float[Cap];
            Travel = new float[Cap]; Grow = new float[Cap]; entries = new int[Cap]; spawnFromParent = new byte[Cap]; spawnPos = new Vector3[Cap];
            for (int i = 0; i < Cap; i++) SlotUid[i] = -1;
        }

        /// <summary>Uses observer events (births spawn at the mother; deaths retire the slot). Call before <see cref="Sync"/>.</summary>
        public void ApplyEvents(List<ObsEvent> events)
        {
            for (int e = 0; e < events.Count; e++)
            {
                var ev = events[e];
                if (ev.Slot < 0 || ev.Slot >= Cap) continue;
                switch (ev.Kind)
                {
                    case ObsKind.Birth:
                    case ObsKind.BurstBirth:
                        if (ev.OtherSlot >= 0 && ev.OtherSlot < Cap && Active[ev.OtherSlot] != 0)
                        { spawnFromParent[ev.Slot] = 1; spawnPos[ev.Slot] = Pos[ev.OtherSlot]; }
                        break;
                    case ObsKind.Death:
                        if (SlotUid[ev.Slot] == ev.Uid) { Active[ev.Slot] = 0; SlotUid[ev.Slot] = -1; }
                        break;
                }
            }
        }

        /// <summary>Brings the visual state in line with the kernel: spawn, retire, retype, re-pool. Reads World.High, CAlive,
        /// CType, CPool and Observer.Uid.</summary>
        public void Sync()
        {
            int high = W.High, n = 0, changes = 0;
            for (int s = 0; s < Cap; s++)
            {
                if (s >= high || W.CAlive[s] == 0) { Active[s] = 0; SlotUid[s] = -1; spawnFromParent[s] = 0; continue; }
                long uid = O.Uid[s];
                if (Active[s] == 0 || SlotUid[s] != uid) Spawn(s, uid);
                else
                {
                    SlotType[s] = W.CType[s];
                    int pool = W.CPool[s];
                    if (pool != SlotPool[s]) { EnterPool(s, pool, SlotPool[s]); changes++; }
                }
                n++;
            }
            ActiveCount = n;
            PoolChangesLastSync = changes;
        }

        void Spawn(int s, long uid)
        {
            Active[s] = 1; SlotUid[s] = uid; SlotType[s] = W.CType[s];
            HomeA[s] = Noise.U01(uid, 11U); HomeB[s] = Noise.U01(uid, 12U);
            Lateral[s] = Noise.U01(uid, 13U) - 0.5f; Phase[s] = Noise.U01(uid, 14U) * 6.2831853f;
            entries[s] = 0;
            EnterPool(s, W.CPool[s], -1);
            Goal[s] = ComputeGoal(s);
            if (spawnFromParent[s] != 0) { Pos[s] = spawnPos[s]; Grow[s] = 0.2f; }
            else { Pos[s] = Goal[s]; Grow[s] = 1f; }
            spawnFromParent[s] = 0;
        }

        void EnterPool(int s, int pool, int fromPool)
        {
            SlotPool[s] = pool; Travel[s] = 0f;
            int e = ++entries[s];
            uint h = Noise.Hash((uint)SlotUid[s], (uint)e);
            if (pool < 0 || pool >= L.PoolCount) return;
            var r = L.Regions[pool / 3];
            var ch = L.ChannelOf(r);
            if (ch != null && ch.Branches.Count > 0)
            {
                Region from = fromPool >= 0 && fromPool < L.PoolCount ? L.Regions[fromPool / 3] : null;
                bool fromOrgan = from != null && !from.IsTrunk && from.Branch >= 0 && from.Branch < ch.Branches.Count;
                Branch[s] = fromOrgan && !ch.Arterial ? from.Branch : (int)(h % (uint)ch.Branches.Count);
                if (fromPool < 0) PathT[s] = Noise.U01(Noise.Hash(h, 5U));
                else PathT[s] = ch.Arterial ? 0.02f : (fromOrgan ? 0.98f : Noise.U01(Noise.Hash(h, 5U)));
            }
            else PathT[s] = Noise.U01(Noise.Hash(h, 7U));
        }

        Vector3 ComputeGoal(int s)
        {
            int pool = SlotPool[s];
            if (pool < 0 || pool >= L.PoolCount) return Pos[s];
            var r = L.Regions[pool / 3];
            var ch = L.ChannelOf(r);
            Vector2 p;
            bool fluid;
            if (ch != null && ch.Branches.Count > 0)
            {
                p = L.SampleBranch(ch, Branch[s], PathT[s], Lateral[s] * 2.2f); fluid = true;
            }
            else
            {
                float t = Time;
                var idle = new Vector2(Mathf.Sin(t * 0.37f + Phase[s]), Mathf.Cos(t * 0.29f + Phase[s] * 1.3f)) * 0.45f;   // cosmetic
                switch ((AreaKind)(pool % 3))
                {
                    case AreaKind.Blood: p = L.SampleLoop(r, PathT[s], Lateral[s] * 1.5f); fluid = true; break;
                    case AreaKind.Tissue: p = L.SampleTissue(r, HomeA[s], HomeB[s]) + idle; fluid = false; break;
                    default: p = L.SampleExterior(r, HomeA[s], HomeB[s]) + idle; fluid = true; break;
                }
            }
            float y = fluid ? L.FluidAt(p.x, p.y) + 0.05f : L.HeightAt(p.x, p.y) + 0.35f;
            return new Vector3(p.x, y, p.y);
        }

        /// <summary>Cosmetic motion for one rendered frame. ticksPerSecond is the current playback speed (0 when paused).</summary>
        public void Animate(float dt, float ticksPerSecond)
        {
            Time += dt;
            float tps = Mathf.Max(ticksPerSecond, 0f);
            float flow = Mathf.Clamp(1.2f + 0.8f * tps, 1.2f, 80f);                 // units per second along channels (cosmetic)
            float maxSpeed = BaseTravelSpeed * Mathf.Max(1f, Mathf.Sqrt(Mathf.Max(tps, 1f)));
            for (int s = 0; s < Cap; s++)
            {
                if (Active[s] == 0) continue;
                int pool = SlotPool[s];
                bool wrapped = false;
                if (pool >= 0 && pool < L.PoolCount)
                {
                    var r = L.Regions[pool / 3];
                    var ch = L.ChannelOf(r);
                    if (ch != null && ch.Branches.Count > 0)
                    {
                        float len = ch.Branches[Branch[s]].Length;
                        float t = PathT[s] + (ch.Arterial ? 1f : -1f) * flow * dt / len;
                        if (t > 1f || t < 0f)
                        {
                            // end of a branch while the kernel still has the cell in the trunk: carry on along another
                            // branch so the trunk keeps flowing instead of piling up at the ends (cosmetic)
                            Branch[s] = (int)(Noise.Hash((uint)SlotUid[s], (uint)(++entries[s] + 1000)) % (uint)ch.Branches.Count);
                            t = t > 1f ? t - 1f : t + 1f;
                            wrapped = true;
                        }
                        PathT[s] = t;
                    }
                    else if (pool % 3 == (int)AreaKind.Blood)
                        PathT[s] += 0.5f * flow * dt / r.CapLoop.Length;
                }
                var g = ComputeGoal(s);
                Goal[s] = g;
                var p = Pos[s];
                var d = g - p;
                float dist = d.magnitude;
                Travel[s] += dt;
                if (wrapped || dist > SnapDistance || (Travel[s] > SnapSeconds && dist > 1f)) p = g;
                else if (dist > 1e-4f)
                {
                    float step = maxSpeed * dt;
                    if (dist <= step || dist < 0.6f) p = Vector3.Lerp(p, g, Mathf.Clamp01(dt * 8f + step / Mathf.Max(dist, 1e-3f)));
                    else
                    {
                        p += d * (step / dist);
                        float ground = L.HeightAt(p.x, p.z) + 0.4f;       // do not travel through flesh
                        if (p.y < ground) p.y = ground;
                    }
                }
                Pos[s] = p;
                if (Grow[s] < 1f) Grow[s] = Mathf.Min(1f, Grow[s] + dt * 1.5f);
            }
        }
    }
}
