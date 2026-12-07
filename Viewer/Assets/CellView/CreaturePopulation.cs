using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Action animation kinds. 1..12 equal the kernel's <see cref="Fn"/> (Observer.LastFn); the rest come from events.</summary>
    public enum ActKind : byte
    {
        None = 0, Absorb = 1, Transport = 2, Metabolise = 3, Synthesise = 4, Store = 5, Move = 6, Signal = 7, Connect = 8,
        Defend = 9, Repair = 10, Divide = 11, Differentiate = 12, Shrug = 13, Death = 14,
    }

    /// <summary>A body left behind after a death event; drawn for a few seconds after the kernel freed the slot (collapse, pale,
    /// sink into the tissue, dissolve: the kernel returned its matter to the pool).</summary>
    public struct Corpse
    {
        public short Type; public Vector3 Pos; public float Yaw, Start, Scale; public byte Cause; public long Uid; public bool Used;
    }

    /// <summary>Per-creature visual state in plain arrays indexed by kernel cell slot (one owner: this class). Identity is the
    /// observer uid: a slot whose uid changed (slot reused after a death) is reset. All positions are cosmetic (decision W7);
    /// the data-driven parts are which pool a cell is in (World.CPool), its type (World.CType), whether it lives (World.CAlive),
    /// its uid (Observer.Uid), its last action (Observer.LastFn / LastTick / SkippedSpec) and the observer events. Reads the kernel only.</summary>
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
        public readonly Vector3[] Pos;        // cosmetic current position (feet)
        public readonly Vector3[] Goal;       // cosmetic place in the pool's area this frame
        public readonly int[] Branch;         // trunk branch while in a trunk pool (cosmetic)
        public readonly float[] PathT;        // trunk branch parameter or capillary loop parameter (cosmetic)
        public readonly float[] HomeA, HomeB, Lateral, Phase;   // hash of uid (cosmetic)
        public readonly float[] Travel;       // seconds since the pool changed
        public readonly float[] Grow;         // 0..1 spawn grow-in (cosmetic; the kernel-driven juvenile size is in CreatureLook)
        public readonly float[] Yaw;          // facing, degrees: along the motion, slow cosmetic turning when still
        public readonly float[] Speed;        // smoothed ground speed, units per second (cosmetic motion)
        // action animation (Observer.LastFn at Observer.LastTick, Observer.SkippedSpec, observer events); latest action wins
        public readonly ActKind[] Act;
        public readonly float[] ActStart, ActDur;
        public readonly int[] SeenTick, SeenSkip;
        public readonly short[] MorphFrom;    // type before a Differentiation event (-1 = none)
        public readonly float[] MorphStart;
        readonly int[] entries;               // pool entries since spawn (varies the hashed choices)
        readonly byte[] spawnFromParent;
        readonly Vector3[] spawnPos;
        readonly short vesselType;

        public readonly Corpse[] Corpses = new Corpse[384];
        int corpseHead;
        public float CorpseSeconds = 3.5f;

        public int ActiveCount { get; private set; }
        public int PoolChangesLastSync { get; private set; }
        public float Time { get; private set; }
        public float PlaybackTps { get; private set; } = 15f;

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
            Yaw = new float[Cap]; Speed = new float[Cap]; Act = new ActKind[Cap]; ActStart = new float[Cap]; ActDur = new float[Cap];
            SeenTick = new int[Cap]; SeenSkip = new int[Cap]; MorphFrom = new short[Cap]; MorphStart = new float[Cap];
            for (int i = 0; i < Cap; i++) { SlotUid[i] = -1; MorphFrom[i] = -1; }
            vesselType = (short)Budget.TVesselLining;
        }

        /// <summary>Progress 0..1 of the slot's current action animation, or -1 if none is running.</summary>
        public float ActProgress(int s)
        {
            if (Act[s] == ActKind.None) return -1f;
            float p = (Time - ActStart[s]) / Mathf.Max(ActDur[s], 1e-3f);
            return p >= 1f ? -1f : Mathf.Max(0f, p);
        }

        static float BaseDuration(ActKind k)
        {
            switch (k)
            {
                case ActKind.Divide: return 2.2f;
                case ActKind.Differentiate: return 2.0f;
                case ActKind.Metabolise: case ActKind.Synthesise: return 1.4f;
                case ActKind.Repair: return 1.3f;
                case ActKind.Move: return 0.8f;
                default: return 1.1f;
            }
        }

        static bool Major(ActKind k) => k == ActKind.Divide || k == ActKind.Differentiate || k == ActKind.Defend;

        /// <summary>Starts an action animation. Latest action wins, except that the same action keeps running (so a cell that
        /// repeats it every tick at high speed loops smoothly instead of restarting) and a division, differentiation or defence
        /// is not cut short by routine work.</summary>
        public void StartAction(int s, ActKind k)
        {
            if (k == ActKind.None) return;
            float p = ActProgress(s);
            if (p >= 0f && (Act[s] == k || (Major(Act[s]) && !Major(k)))) return;
            Act[s] = k; ActStart[s] = Time;
            // shorter at high playback speed so a 60 or 240 ticks/s stream of actions stays readable (cosmetic timing)
            ActDur[s] = BaseDuration(k) * Mathf.Clamp(2f / Mathf.Sqrt(Mathf.Max(PlaybackTps, 1f)), 0.4f, 1f);
        }

        /// <summary>Uses observer events: births spawn beside the mother (who plays the division), deaths leave a corpse and
        /// retire the slot, differentiation starts a morph. Call before <see cref="Sync"/>.</summary>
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
                        {
                            int m = ev.OtherSlot;
                            spawnFromParent[ev.Slot] = 1;
                            float a = Phase[m] + Noise.U01(ev.Uid, 31U) * 6.28f;   // daughter buds off beside her (cosmetic side)
                            spawnPos[ev.Slot] = Pos[m] + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * 0.45f;
                            StartAction(m, ActKind.Divide);
                        }
                        break;
                    case ObsKind.Death:
                        if (SlotUid[ev.Slot] == ev.Uid && Active[ev.Slot] != 0)
                        {
                            int s = ev.Slot;
                            Corpses[corpseHead] = new Corpse { Type = SlotType[s], Pos = Pos[s], Yaw = Yaw[s], Start = Time, Scale = Grow[s], Cause = (byte)ev.A, Uid = ev.Uid, Used = true };
                            corpseHead = (corpseHead + 1) % Corpses.Length;
                            Active[s] = 0; SlotUid[s] = -1;
                        }
                        break;
                    case ObsKind.Differentiation:
                        if (SlotUid[ev.Slot] == ev.Uid && Active[ev.Slot] != 0)
                        {
                            MorphFrom[ev.Slot] = (short)ev.A; MorphStart[ev.Slot] = Time;
                            Act[ev.Slot] = ActKind.None; StartAction(ev.Slot, ActKind.Differentiate);
                        }
                        break;
                }
            }
        }

        /// <summary>Brings the visual state in line with the kernel: spawn, retire, retype, re-pool, and picks up new actions.
        /// Reads World.High, CAlive, CType, CPool and Observer.Uid, LastTick, LastFn, SkippedSpec.</summary>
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
                    int lt = O.LastTick[s], sk = O.SkippedSpec[s];
                    if (lt != SeenTick[s]) { SeenTick[s] = lt; if (lt >= 0) StartAction(s, (ActKind)(byte)O.LastFn[s]); }
                    if (sk != SeenSkip[s]) { SeenSkip[s] = sk; if (sk >= 0 && sk >= lt) StartAction(s, ActKind.Shrug); }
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
            Yaw[s] = Noise.U01(uid, 15U) * 360f; Speed[s] = 0f;
            Act[s] = ActKind.None; MorphFrom[s] = -1;
            SeenTick[s] = O.LastTick[s]; SeenSkip[s] = O.SkippedSpec[s];
            entries[s] = 0;
            EnterPool(s, W.CPool[s], -1);
            Goal[s] = ComputeGoal(s);
            if (spawnFromParent[s] != 0) { Pos[s] = spawnPos[s]; Grow[s] = 0.25f; }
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
                // spread across the channel width (groove half-width 3.6 at the trunk end, 2.4 at the organ end) with a slow
                // cosmetic drift, so blood riders do not queue in single file
                float half = Mathf.Lerp(3.6f, 2.4f, PathT[s]) * 0.78f;
                float lat = Mathf.Clamp(Lateral[s] * 2f + 0.22f * Mathf.Sin(Time * 0.31f + Phase[s] * 3.1f), -1f, 1f);
                p = L.SampleBranch(ch, Branch[s], PathT[s], lat * half); fluid = true;
            }
            else
            {
                float t = Time;
                var idle = new Vector2(Mathf.Sin(t * 0.37f + Phase[s]), Mathf.Cos(t * 0.29f + Phase[s] * 1.3f)) * 0.45f;   // cosmetic
                switch ((AreaKind)(pool % 3))
                {
                    case AreaKind.Blood: p = L.SampleLoop(r, PathT[s], Lateral[s] * 1.5f); fluid = true; break;
                    case AreaKind.Tissue:
                        if (SlotType[s] == vesselType && r.CapLoop != null)
                            p = L.SampleLoop(r, HomeA[s], (HomeB[s] < 0.5f ? -1f : 1f) * 2.55f);   // vessel lining clings to the capillary bank (World.CType)
                        else p = L.SampleTissue(r, HomeA[s], HomeB[s]) + idle;
                        fluid = false; break;
                    default: p = L.SampleExterior(r, HomeA[s], HomeB[s]) + idle; fluid = true; break;
                }
            }
            float y = fluid ? L.FluidAt(p.x, p.y) - 0.03f : L.HeightAt(p.x, p.y);   // swimmers paddle at the surface
            return new Vector3(p.x, y, p.y);
        }

        /// <summary>Cosmetic motion for one rendered frame. ticksPerSecond is the current playback speed (0 when paused).</summary>
        public void Animate(float dt, float ticksPerSecond)
        {
            Time += dt;
            float tps = Mathf.Max(ticksPerSecond, 0f);
            if (tps > 0f) PlaybackTps = tps;
            float flow = Mathf.Clamp(1.2f + 0.8f * tps, 1.2f, 80f);                 // units per second along channels (cosmetic)
            float maxSpeed = BaseTravelSpeed * Mathf.Max(1f, Mathf.Sqrt(Mathf.Max(tps, 1f)));
            float idt = 1f / Mathf.Max(dt, 1e-4f);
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
                var old = p;
                var d = g - p;
                float dist = d.magnitude;
                Travel[s] += dt;
                bool jumped = false;
                if (wrapped || dist > SnapDistance || (Travel[s] > SnapSeconds && dist > 1f)) { p = g; jumped = true; }
                else if (dist > 1e-4f)
                {
                    float step = maxSpeed * dt;
                    if (dist <= step || dist < 0.6f) p = Vector3.Lerp(p, g, Mathf.Clamp01(dt * 8f + step / Mathf.Max(dist, 1e-3f)));
                    else
                    {
                        p += d * (step / dist);
                        float ground = L.HeightAt(p.x, p.z);       // do not travel through flesh
                        if (p.y < ground) p.y = ground;
                    }
                }
                Pos[s] = p;
                // facing and gait speed from the cosmetic motion
                if (!jumped)
                {
                    float vx = (p.x - old.x) * idt, vz = (p.z - old.z) * idt;
                    float sp = Mathf.Sqrt(vx * vx + vz * vz);
                    Speed[s] = Mathf.Lerp(Speed[s], Mathf.Min(sp, 12f), Mathf.Clamp01(dt * 6f));
                    if (sp > 0.08f) Yaw[s] = Mathf.MoveTowardsAngle(Yaw[s], Mathf.Atan2(vx, vz) * Mathf.Rad2Deg, 300f * dt);
                    else Yaw[s] += Mathf.Sin(Time * 0.31f + Phase[s] * 3f) * 14f * dt;   // cosmetic: looks around when still
                }
                if (Grow[s] < 1f) Grow[s] = Mathf.Min(1f, Grow[s] + dt * 0.6f);
            }
        }
    }
}
