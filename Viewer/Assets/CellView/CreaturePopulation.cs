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

    /// <summary>How a relocation is shown (V6 M5 hierarchy): walk for short local journeys, run for longer ones, fast travel
    /// through the connected channels for circulating agents, a migration for developmental relocation (a daughter settling,
    /// new blood cells leaving the marrow, a changed anchor after differentiation), and an organic dissolve-and-reform only
    /// where no route exists or the journey cannot finish in time.</summary>
    public enum RelocKind : byte { Walk = 0, Run = 1, Channel = 2, Migrate = 3, Dissolve = 4 }

    /// <summary>Causes of an instantaneous change of a creature's shown position, counted every frame (V6 M5 instrumentation).
    /// Spawn = a creature appears (birth without a visible mother, start); Reconcile = the view snapped to kernel state on
    /// purpose (start, restart, flat-out advance); Dissolve = the deliberate reform at the destination; Unexplained = a jump
    /// larger than the fastest presented motion with none of these causes (must stay 0).</summary>
    public enum SnapCause : byte { Spawn = 0, Reconcile = 1, Dissolve = 2, Unexplained = 3 }

    /// <summary>A body left behind after a death event; drawn for a few seconds after the kernel freed the slot (collapse, pale,
    /// sink into the tissue, dissolve: the kernel returned its matter to the pool).</summary>
    public struct Corpse
    {
        public short Type; public Vector3 Pos; public float Yaw, Start, Scale; public byte Cause; public long Uid; public bool Used;
    }

    /// <summary>Per-creature visual state in plain arrays indexed by kernel cell slot (one owner: this class). Identity is the
    /// observer uid: a slot whose uid changed (slot reused after a death) is reset. Positions are cosmetic (decision W7); the
    /// data-driven parts are which pool a cell is in (World.CPool), its type (World.CType), whether it lives (World.CAlive),
    /// its uid and mother (Observer.Uid, ParentUid), its last action (Observer.LastFn / LastTick / SkippedSpec), its birth tick
    /// (World.CBornTick) and the observer events. V6: kernel changes go through the <see cref="AnimQueue"/>; this class presents
    /// them (<see cref="IAnimPresenter"/>) and moves creatures along the shared <see cref="RouteGraph"/>. Reads the kernel only.</summary>
    public sealed class CreaturePopulation : IAnimPresenter
    {
        readonly WorldLayout L;
        readonly World W;
        readonly Observer O;
        public readonly RouteGraph Routes;
        public readonly AnimQueue Queue;
        public readonly int Cap;

        // ---- per slot (index = kernel slot) ----
        public readonly long[] SlotUid;       // Observer.Uid when spawned; -1 = no creature
        public readonly short[] SlotType;     // World.CType
        public readonly int[] SlotPool;       // World.CPool as last seen (kernel truth)
        public readonly int[] DispPool;       // pool whose area the creature is shown in (catches up with SlotPool through the queue)
        public readonly byte[] Active;        // 1 = drawn (World.CAlive at last sync)
        public readonly Vector3[] Pos;        // shown position (feet, or the body's submerged origin when swimming)
        public readonly Place[] At;           // place on the route network when not travelling (home drift continues from it)
        public readonly float[] Lateral, Phase;   // hash of uid (cosmetic)
        public readonly float[] Grow;         // 0..1 grow-in after a birth (cosmetic; the kernel-driven juvenile size is in CreatureLook)
        float[] growRate;
        public readonly float[] Yaw;          // facing, degrees: turns smoothly towards the travel direction
        public readonly float[] Pitch;        // body pitch on slopes, degrees (walkers)
        public readonly float[] Speed;        // smoothed ground speed, units per second (drives the gait amplitude)
        public readonly float[] GaitPhase;    // radians; advances with distance travelled (no foot sliding)
        public readonly byte[] Swimming;      // 1 = in fluid this frame (paddle / drift gait, partly submerged)
        // travel
        readonly Leg[][] legs;
        public readonly byte[] LegCount;
        readonly byte[] legIndex;
        readonly float[] legDist, moveSpeed;
        readonly Place[] arrive;
        readonly int[] arrivePool;
        public readonly RelocKind[] MoveKind;
        Vector2[] latOff;
        // dissolve and reform
        public readonly float[] DisStart;     // animation time the dissolve started, -1 none
        public readonly float[] DisDur;
        public readonly Vector3[] DisFrom, DisTo;
        // actions (Observer.LastFn at Observer.LastTick, Observer.SkippedSpec, observer events); latest action wins
        public readonly ActKind[] Act;
        public readonly float[] ActStart, ActDur;
        public readonly int[] SeenTick, SeenSkip;
        public readonly short[] MorphFrom;    // type before a Differentiation event (-1 = none)
        public readonly float[] MorphStart;
        readonly byte[] spawnFromParent;
        readonly Vector3[] spawnPos;
        readonly Vector3[] prevPos;
        readonly byte[] snapped;              // 1 + SnapCause when this frame's position change has a declared cause

        /// <summary>Body height and foot offset per type (set by ViewerApp from the creature meshes); defaults 1 and 0.</summary>
        public float[] BodyHeight, FootOffset;

        public readonly Corpse[] Corpses = new Corpse[384];
        int corpseHead;
        public float CorpseSeconds = 3.5f;

        public int ActiveCount { get; private set; }
        public int PoolChangesLastSync { get; private set; }
        /// <summary>Animation clock: real seconds, never scaled by the playback speed (V6 P1).</summary>
        public float Time { get; private set; }
        public float PlaybackTps { get; private set; } = 0.25f;
        public PlayTier Tier { get; private set; }

        // ---- instrumentation (V6 M5) ----
        public readonly long[] RelocCounts = new long[5];
        public readonly long[] SnapCounts = new long[4];
        public long PoolChanges, MergedMoves;
        public float MaxUnexplained;
        public int LastUnexplainedSlot = -1;
        public string LastUnexplainedInfo = "";
        float[] beganAt;
        public long UnfinishedAtNext, DissolveNoRoute, DissolveTooFar;

        public const float WalkSpeed = 2.0f, RunSpeed = 5.5f, MaxRunSpeed = 9f;

        public CreaturePopulation(WorldLayout layout, World w, Observer obs, RouteGraph routes = null)
        {
            L = layout; W = w; O = obs; Cap = w.Cap;
            Routes = routes ?? new RouteGraph(layout);
            Queue = new AnimQueue(Cap);
            SlotUid = new long[Cap]; SlotType = new short[Cap]; SlotPool = new int[Cap]; DispPool = new int[Cap]; Active = new byte[Cap];
            Pos = new Vector3[Cap]; At = new Place[Cap]; Lateral = new float[Cap]; Phase = new float[Cap];
            Grow = new float[Cap]; growRate = new float[Cap]; Yaw = new float[Cap]; Pitch = new float[Cap]; Speed = new float[Cap];
            GaitPhase = new float[Cap]; Swimming = new byte[Cap];
            legs = new Leg[Cap][]; LegCount = new byte[Cap]; legIndex = new byte[Cap]; legDist = new float[Cap]; moveSpeed = new float[Cap];
            arrive = new Place[Cap]; arrivePool = new int[Cap]; MoveKind = new RelocKind[Cap]; latOff = new Vector2[Cap];
            DisStart = new float[Cap]; DisDur = new float[Cap]; DisFrom = new Vector3[Cap]; DisTo = new Vector3[Cap];
            Act = new ActKind[Cap]; ActStart = new float[Cap]; ActDur = new float[Cap];
            SeenTick = new int[Cap]; SeenSkip = new int[Cap]; MorphFrom = new short[Cap]; MorphStart = new float[Cap];
            spawnFromParent = new byte[Cap]; spawnPos = new Vector3[Cap]; prevPos = new Vector3[Cap]; snapped = new byte[Cap];
            bornUid = new long[Cap]; bornPool = new int[Cap];
            for (int i = 0; i < Cap; i++) { SlotUid[i] = -1; MorphFrom[i] = -1; DisStart[i] = -1f; bornUid[i] = -1; }
        }

        float HeightOf(int t) => BodyHeight != null && t >= 0 && t < BodyHeight.Length ? BodyHeight[t] : 1f;
        float FootOf(int t) => FootOffset != null && t >= 0 && t < FootOffset.Length ? FootOffset[t] : 0f;

        /// <summary>Progress 0..1 of the slot's current action animation, or -1 if none is running.</summary>
        public float ActProgress(int s)
        {
            if (Act[s] == ActKind.None) return -1f;
            float p = (Time - ActStart[s]) / Mathf.Max(ActDur[s], 1e-3f);
            return p >= 1f ? -1f : Mathf.Max(0f, p);
        }

        /// <summary>Dissolve amount 0..1 of a creature in a dissolve-and-reform (contracting into motes, then reforming).</summary>
        public float DissolveAmount(int s)
        {
            if (DisStart[s] < 0f) return 0f;
            float f = (Time - DisStart[s]) / Mathf.Max(DisDur[s], 1e-3f);
            if (f < 0.35f) return Mathf.SmoothStep(0f, 1f, f / 0.35f);
            if (f < 0.65f) return 1f;
            return 1f - Mathf.SmoothStep(0f, 1f, (f - 0.65f) / 0.35f);
        }

        /// <summary>True while a relocation (travel or dissolve-and-reform) is being shown.</summary>
        public bool Travelling(int s) => LegCount[s] > 0 || DisStart[s] >= 0f;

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

        /// <summary>Starts an action animation lasting `seconds` (default: by the playback speed). Latest action wins, except
        /// that the same action keeps running (a cell that repeats it every tick at high speed loops smoothly instead of
        /// restarting) and a division, differentiation or defence is not cut short by routine work. Returns the duration.</summary>
        public float StartAction(int s, ActKind k, float seconds = -1f)
        {
            if (k == ActKind.None) return 0f;
            float p = ActProgress(s);
            if (p >= 0f && (Act[s] == k || (Major(Act[s]) && !Major(k)))) return Mathf.Max(0f, ActStart[s] + ActDur[s] - Time);
            Act[s] = k; ActStart[s] = Time;
            ActDur[s] = seconds > 0f ? seconds : Playback.ActionSeconds(BaseDuration(k), PlaybackTps);
            return ActDur[s];
        }

        static AnimKind GestureOf(ActKind k)
        {
            switch (k)
            {
                case ActKind.Absorb: return AnimKind.Acquire;
                case ActKind.Transport: return AnimKind.Release;
                case ActKind.Defend: case ActKind.Repair: return AnimKind.DamageRepair;
                default: return AnimKind.Specialist;
            }
        }

        // ---------------------------------------------------------------- kernel -> queue

        /// <summary>Uses observer events: births are prepared beside the mother (the Birth presentation plays the bud and the
        /// mother's division), deaths leave a corpse and retire the slot at once (the shown set always equals the kernel's),
        /// differentiation is queued. Call before <see cref="Sync"/>.</summary>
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
                        spawnFromParent[ev.Slot] = 0;
                        if (ev.OtherSlot >= 0 && ev.OtherSlot < Cap && Active[ev.OtherSlot] != 0 && SlotUid[ev.OtherSlot] == ev.OtherUid)
                        {
                            int m = ev.OtherSlot;
                            spawnFromParent[ev.Slot] = 1;
                            float a = Phase[m] + Noise.U01(ev.Uid, 31U) * 6.28f;   // the daughter buds off at her mother's side (cosmetic side)
                            spawnPos[ev.Slot] = Pos[m] + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (0.35f * HeightOf(SlotType[m]));
                        }
                        Queue.Push(ev.Slot, AnimKind.Birth, new PendingAnim { AtTick = ev.Tick, A = ev.OtherSlot, B = ev.Pool, Queued = Time });
                        bornUid[ev.Slot] = ev.Uid; bornPool[ev.Slot] = ev.Pool;
                        break;
                    case ObsKind.Death:
                        if (SlotUid[ev.Slot] == ev.Uid && Active[ev.Slot] != 0)
                        {
                            int s = ev.Slot;
                            Corpses[corpseHead] = new Corpse { Type = SlotType[s], Pos = Pos[s], Yaw = Yaw[s], Start = Time, Scale = Grow[s], Cause = (byte)ev.A, Uid = ev.Uid, Used = true };
                            corpseHead = (corpseHead + 1) % Corpses.Length;
                            Retire(s);
                            Queue.Started[(int)AnimKind.Death]++;
                        }
                        break;
                    case ObsKind.Differentiation:
                        if (SlotUid[ev.Slot] == ev.Uid && Active[ev.Slot] != 0)
                            Queue.Push(ev.Slot, AnimKind.Differentiation, new PendingAnim { AtTick = ev.Tick, A = ev.A, B = ev.B, Queued = Time });
                        break;
                }
            }
        }

        readonly long[] bornUid; readonly int[] bornPool;

        void Retire(int s)
        {
            Active[s] = 0; SlotUid[s] = -1; LegCount[s] = 0; DisStart[s] = -1f;
            Queue.ClearSlot(s);
        }

        /// <summary>Brings the shown set in line with the kernel (spawn, retire, retype) and queues pool changes and new actions.
        /// Reads World.High, CAlive, CType, CPool, CBornTick and Observer.Uid, LastTick, LastFn, SkippedSpec.</summary>
        public void Sync()
        {
            int high = W.High, n = 0, changes = 0;
            int now = W.Tick;
            for (int s = 0; s < Cap; s++)
            {
                if (s >= high || W.CAlive[s] == 0)
                {
                    if (Active[s] != 0) Retire(s);
                    spawnFromParent[s] = 0;
                    continue;
                }
                long uid = O.Uid[s];
                if (Active[s] == 0 || SlotUid[s] != uid) { if (Active[s] != 0) Retire(s); Spawn(s, uid); }
                else
                {
                    SlotType[s] = W.CType[s];
                    int pool = W.CPool[s];
                    if (pool != SlotPool[s])
                    {
                        changes++;
                        if (Queue.Has(s, AnimKind.Movement)) MergedMoves++;
                        SlotPool[s] = pool;
                        int born = W.CBornTick[s];
                        int dev = born >= 0 && now - born <= 2 ? 1 : 0;     // just born: leaving the birth place is developmental
                        Queue.Push(s, AnimKind.Movement, new PendingAnim { AtTick = now, A = pool, B = dev, Queued = Time });
                    }
                    int lt = O.LastTick[s], sk = O.SkippedSpec[s];
                    if (lt != SeenTick[s])
                    {
                        SeenTick[s] = lt;
                        var k = (ActKind)(byte)O.LastFn[s];
                        if (lt >= 0 && k != ActKind.None && k != ActKind.Divide && k != ActKind.Differentiate)
                            Queue.Push(s, GestureOf(k), new PendingAnim { AtTick = lt, A = (int)k, Queued = Time });
                    }
                    if (sk != SeenSkip[s]) { SeenSkip[s] = sk; if (sk >= 0 && sk >= lt) Queue.Push(s, AnimKind.Specialist, new PendingAnim { AtTick = sk, A = (int)ActKind.Shrug, Queued = Time }); }
                }
                n++;
            }
            ActiveCount = n;
            PoolChangesLastSync = changes;
            PoolChanges += changes;
        }

        void Spawn(int s, long uid)
        {
            Active[s] = 1; SlotUid[s] = uid; SlotType[s] = W.CType[s];
            Lateral[s] = Noise.U01(uid, 13U) * 2f - 1f; Phase[s] = Noise.U01(uid, 14U) * 6.2831853f;
            Yaw[s] = Noise.U01(uid, 15U) * 360f; Speed[s] = 0f; Pitch[s] = 0f; GaitPhase[s] = 0f;
            Act[s] = ActKind.None; MorphFrom[s] = -1;
            SeenTick[s] = O.LastTick[s]; SeenSkip[s] = O.SkippedSpec[s];
            LegCount[s] = 0; DisStart[s] = -1f; latOff[s] = Vector2.zero;
            int pool = W.CPool[s];
            SlotPool[s] = pool;
            bool born = bornUid[s] == uid;
            if (spawnFromParent[s] != 0 && born)
            {
                // a daughter: she starts at her mother's side in the birth pool; settling and any relocation follow as
                // queued transitions after the birth (P5)
                DispPool[s] = bornPool[s];
                At[s] = new Place { Kind = PlaceKind.Point, Point = new Vector2(spawnPos[s].x, spawnPos[s].z), Fluid = false };
                Pos[s] = spawnPos[s];
                Grow[s] = 0.2f; growRate[s] = 0f;
                if (pool != bornPool[s]) Queue.Push(s, AnimKind.Movement, new PendingAnim { AtTick = W.Tick, A = pool, B = 1, Queued = Time });
            }
            else
            {
                // no visible mother (start, or she was not shown): appears at her own place, growing in if newly born
                DispPool[s] = pool;
                Grow[s] = born ? 0.2f : 1f; growRate[s] = born ? 0.8f : 0f;
                SetAt(s, Routes.Home(uid, pool, SlotType[s]));
            }
            spawnFromParent[s] = 0;
            prevPos[s] = Pos[s];
            snapped[s] = 1 + (byte)SnapCause.Spawn;
            SnapCounts[(int)SnapCause.Spawn]++;
        }

        /// <summary>Snaps the shown state to the kernel's at once (start, restart, flat-out advance, timeline jump): empties the
        /// queue, ends every travel, and puts each creature at its home place in its kernel pool. No leftovers.</summary>
        public void Reconcile()
        {
            Queue.Reset();
            for (int s = 0; s < Cap; s++)
            {
                if (Active[s] == 0) continue;
                LegCount[s] = 0; DisStart[s] = -1f;
                DispPool[s] = SlotPool[s];
                var before = Pos[s];
                Grow[s] = 1f; growRate[s] = 0f;
                SetAt(s, Routes.Home(SlotUid[s], SlotPool[s], SlotType[s]));
                if ((Pos[s] - before).sqrMagnitude > 0.01f) SnapCounts[(int)SnapCause.Reconcile]++;
                prevPos[s] = Pos[s];
                snapped[s] = 1 + (byte)SnapCause.Reconcile;
            }
        }

        // ---------------------------------------------------------------- presentation (IAnimPresenter)

        public float Present(int s, AnimKind kind, in PendingAnim d, PlayTier tier, float tps)
        {
            if (Active[s] == 0) return 0f;
            switch (kind)
            {
                case AnimKind.Birth:
                {
                    float dur = tier == PlayTier.Slow ? 1.6f : tier == PlayTier.Medium ? 0.8f : 0.3f;
                    growRate[s] = 0.8f / dur;
                    int m = d.A;
                    if (m >= 0 && m < Cap && Active[m] != 0 && O.ParentUid[s] == SlotUid[m]) StartAction(m, ActKind.Divide, dur * 1.2f);
                    // then settle into her own place in the birth pool (or follow the queued relocation)
                    if (!Queue.Has(s, AnimKind.Movement)) Queue.Push(s, AnimKind.Movement, new PendingAnim { AtTick = d.AtTick, A = SlotPool[s], B = 1, Queued = Time });
                    return dur;
                }
                case AnimKind.Differentiation:
                {
                    MorphFrom[s] = (short)d.A; MorphStart[s] = Time;
                    Act[s] = ActKind.None;
                    float dur = StartAction(s, ActKind.Differentiate, Playback.ActionSeconds(2.0f, tps));
                    // a new type may have a different anchor (vessel lining clings to the capillary bank): migrate there after
                    if (LegCount[s] == 0 && At[s].Kind == PlaceKind.Point)
                    {
                        var home = Routes.Home(SlotUid[s], DispPool[s], (short)d.B);
                        if ((home.Point - At[s].Point).sqrMagnitude > 0.04f) Queue.Push(s, AnimKind.Movement, new PendingAnim { AtTick = d.AtTick, A = SlotPool[s], B = 1, Queued = Time });
                    }
                    return dur;
                }
                case AnimKind.Movement:
                    return BeginMove(s, d.B != 0, tier, tps);
                case AnimKind.Division:
                    return StartAction(s, ActKind.Divide);
                default:
                    return StartAction(s, (ActKind)(byte)d.A);
            }
        }

        Leg[] LegsOf(int s) => legs[s] ?? (legs[s] = new Leg[RouteGraph.MaxLegs]);

        /// <summary>Starts the relocation from where the creature is shown to its kernel pool (or its own place there).</summary>
        float BeginMove(int s, bool developmental, PlayTier tier, float tps)
        {
            // a relocation already running: carry on from its arrival (the queue only starts this when the last one ended)
            if (beganAt == null) beganAt = new float[Cap];
            beganAt[s] = Time;
            if (LegCount[s] > 0 || DisStart[s] >= 0f) { UnfinishedAtNext++; FinishMove(s); }
            int to = SlotPool[s], from = DispPool[s];
            var buf = LegsOf(s);
            var place = At[s];
            int k; float len;
            if (from == to) k = Routes.Settle(ref place, to, SlotUid[s], SlotType[s], buf, 0, out len);
            else k = Routes.Build(ref place, from, to, SlotUid[s], SlotType[s], buf, 0, out len);
            float budget = Playback.MoveBudget(tps);
            if (k == 0) { DispPool[s] = to; return 0f; }
            bool fluid = false;
            for (int i = 0; i < k; i++) fluid |= buf[i].Fluid;
            RelocKind kind; float speed;
            if (k < 0) { kind = RelocKind.Dissolve; speed = 0f; }
            else if (developmental) { kind = RelocKind.Migrate; speed = Mathf.Clamp(len / budget, WalkSpeed, fluid ? Playback.MaxChannelSpeed(tps) : MaxRunSpeed); }
            else if (fluid) { kind = RelocKind.Channel; speed = Mathf.Clamp(len / budget, 6f, Playback.MaxChannelSpeed(tps)); }
            else
            {
                kind = len <= 8f ? RelocKind.Walk : RelocKind.Run;
                speed = Mathf.Clamp(len / budget, kind == RelocKind.Walk ? WalkSpeed : RunSpeed, MaxRunSpeed);
            }
            // a journey on foot that cannot finish in time, or no route: the organic dissolve-and-reform
            if (k > 0 && !fluid && len / MaxRunSpeed > Playback.MaxMoveSeconds) { kind = RelocKind.Dissolve; DissolveTooFar++; }
            else if (k < 0) DissolveNoRoute++;
            RelocCounts[(int)kind]++;
            MoveKind[s] = kind;
            if (kind == RelocKind.Dissolve)
            {
                var dest = k > 0 ? place : Routes.Home(SlotUid[s], to, SlotType[s]);
                DisStart[s] = Time; DisDur[s] = Mathf.Clamp(budget, 0.9f, 1.8f);
                DisFrom[s] = Pos[s];
                arrive[s] = dest; arrivePool[s] = to;
                DisTo[s] = Place3(s, dest, Lateral[s]);
                LegCount[s] = 0;
                return DisDur[s];
            }
            LegCount[s] = (byte)k; legIndex[s] = 0; legDist[s] = 0f; moveSpeed[s] = speed;
            arrive[s] = place; arrivePool[s] = to;
            return len / speed;
        }

        void FinishMove(int s)
        {
            if (LegCount[s] == 0 && DisStart[s] < 0f) return;
            At[s] = arrive[s]; DispPool[s] = arrivePool[s];
            LegCount[s] = 0; DisStart[s] = -1f;
        }

        // ---------------------------------------------------------------- positions

        /// <summary>Puts a creature at rest on a place at once (spawn, reconcile, end of a reform), with its sideways offset.</summary>
        void SetAt(int s, in Place p)
        {
            At[s] = p;
            var c = Routes.PosOf(p, out var tan, out float half);
            latOff[s] = p.Kind == PlaceKind.Point ? Vector2.zero : new Vector2(-tan.y, tan.x) * (Lateral[s] * half);
            var q = c + latOff[s];
            Pos[s] = new Vector3(q.x, YAt(s, q, p.Fluid), q.y);
        }

        /// <summary>Shown 3D position of a place with a sideways offset (fraction of the channel half width) for this creature.</summary>
        Vector3 Place3(int s, in Place p, float lat)
        {
            var c = Routes.PosOf(p, out var tan, out float half);
            var q = c + new Vector2(-tan.y, tan.x) * (lat * half);
            return new Vector3(q.x, YAt(s, q, p.Fluid), q.y);
        }

        /// <summary>Feet on the terrain (minus the mesh's foot offset); in fluid partly submerged: the body's lower half under
        /// the surface, never below the channel floor.</summary>
        float YAt(int s, Vector2 q, bool fluid)
        {
            float ground = L.HeightAt(q.x, q.y);
            int t = SlotType[s];
            if (fluid)
            {
                float surf = L.FluidAt(q.x, q.y);
                if (surf - ground > 0.05f) { Swimming[s] = 1; return Mathf.Max(ground + 0.02f, surf - 0.55f * HeightOf(t) * Mathf.Max(Grow[s], 0.3f)); }
            }
            Swimming[s] = 0;
            return ground - FootOf(t) * Mathf.Max(Grow[s], 0.3f);
        }

        /// <summary>Visual motion for one rendered frame. dt is real time (the animation clock); ticksPerSecond is the playback
        /// speed (0 when paused). Presentations that are running continue under pause; no new kernel events arrive then.</summary>
        public void Animate(float dt, float ticksPerSecond)
        {
            Time += dt;
            float tps = Mathf.Max(ticksPerSecond, 0f);
            if (tps > 0f) PlaybackTps = tps;
            Tier = Playback.TierOf(tps);
            Queue.Dispatch(Time, this, Tier, PlaybackTps);
            float limit = Playback.MaxChannelSpeed(PlaybackTps) * dt * 1.3f + 0.35f;
            for (int s = 0; s < Cap; s++)
            {
                if (Active[s] == 0) continue;
                int t = SlotType[s];
                var old = Pos[s];
                Vector2 c, tan; float half, lat; bool fluid; Vector3 p;
                if (DisStart[s] >= 0f)
                {
                    // contract and dissolve into motes where it is, motes cross, reform at the destination (mid-point switch)
                    float f = (Time - DisStart[s]) / Mathf.Max(DisDur[s], 1e-3f);
                    if (f >= 0.5f)
                    {
                        if ((Pos[s] - DisTo[s]).sqrMagnitude > 0.01f) { snapped[s] = 1 + (byte)SnapCause.Dissolve; SnapCounts[(int)SnapCause.Dissolve]++; }
                        DispPool[s] = arrivePool[s];
                        Pos[s] = DisTo[s];
                    }
                    else Pos[s] = DisFrom[s];
                    if (f >= 1f) { DisStart[s] = -1f; SetAt(s, arrive[s]); }
                    Grow[s] = Mathf.Min(1f, Grow[s] + growRate[s] * dt);
                    Speed[s] = 0f;
                    Finish(s, old, limit);
                    continue;
                }
                if (LegCount[s] > 0)
                {
                    var buf = legs[s];
                    float d = legDist[s] + moveSpeed[s] * dt;
                    int li = legIndex[s];
                    while (li < LegCount[s] && d >= buf[li].Len) { d -= buf[li].Len; li++; }
                    if (li >= LegCount[s])
                    {
                        FinishMove(s);
                        c = Routes.PosOf(At[s], out tan, out half); lat = At[s].Kind == PlaceKind.Point ? 0f : 1f; fluid = At[s].Fluid;
                    }
                    else
                    {
                        legIndex[s] = (byte)li; legDist[s] = d;
                        c = buf[li].At(d, out tan);
                        lat = buf[li].Lat(d); fluid = buf[li].Fluid;
                        half = buf[li].Path != null && buf[li].Path.Closed ? 0.75f : 1.6f;
                    }
                }
                else
                {
                    HomeDrift(s, dt);
                    c = Routes.PosOf(At[s], out tan, out half); lat = At[s].Kind == PlaceKind.Point ? 0f : 1f; fluid = At[s].Fluid;
                }
                // sideways spread in the channel, smoothed so corners and leg changes do not jerk
                var target = new Vector2(-tan.y, tan.x) * (Lateral[s] * half * lat);
                latOff[s] = Vector2.MoveTowards(latOff[s], target, 3f * dt);
                var q = c + latOff[s];
                p = new Vector3(q.x, YAt(s, q, fluid), q.y);
                Pos[s] = p;
                // facing, pitch and gait from the shown motion
                float dx = p.x - old.x, dz = p.z - old.z, dist = Mathf.Sqrt(dx * dx + dz * dz);
                float sp = dt > 1e-5f ? dist / dt : 0f;
                Speed[s] = Mathf.Lerp(Speed[s], Mathf.Min(sp, 12f), Mathf.Clamp01(dt * 8f));
                if (sp > 0.15f) Yaw[s] = Mathf.MoveTowardsAngle(Yaw[s], Mathf.Atan2(dx, dz) * Mathf.Rad2Deg, 240f * dt);
                float size = HeightOf(t);
                GaitPhase[s] += dist / Mathf.Max(0.35f * size, 0.15f) * Mathf.PI;    // two steps per stride of ~0.7 body heights
                if (GaitPhase[s] > 1000f) GaitPhase[s] -= 6.2831853f * 128f;
                float pitch = 0f;
                if (Swimming[s] == 0 && sp > 0.1f)
                {
                    float yr = Yaw[s] * Mathf.Deg2Rad; float fx = Mathf.Sin(yr) * 0.4f * size, fz = Mathf.Cos(yr) * 0.4f * size;
                    float slope = (L.HeightAt(p.x + fx, p.z + fz) - L.HeightAt(p.x - fx, p.z - fz)) / (0.8f * size);
                    pitch = Mathf.Clamp(-Mathf.Atan(slope) * Mathf.Rad2Deg, -25f, 25f);
                }
                Pitch[s] = Mathf.MoveTowards(Pitch[s], pitch, 90f * dt);
                Grow[s] = Mathf.Min(1f, Grow[s] + growRate[s] * dt);
                Finish(s, old, limit);
            }
        }

        void Finish(int s, Vector3 old, float limit)
        {
            if (snapped[s] == 0)
            {
                float dx = Pos[s].x - old.x, dz = Pos[s].z - old.z;
                float jump = Mathf.Sqrt(dx * dx + dz * dz);
                // the frame a relocation follows on from the previous one carries the rest of that one's last step as well
                if (beganAt != null && beganAt[s] == Time) limit = 2f * limit;
                if (jump > limit)
                {
                    SnapCounts[(int)SnapCause.Unexplained]++;
                    if (jump > MaxUnexplained)
                    {
                        MaxUnexplained = jump; LastUnexplainedSlot = s;
                        LastUnexplainedInfo = "jump " + jump.ToString("0.00") + " limit " + limit.ToString("0.00") + " type " + SlotType[s] + " at " + At[s].Kind + " legs " + LegCount[s] + "/" + legIndex[s]
                            + " kind " + MoveKind[s] + " shown pool " + DispPool[s] + " kernel pool " + SlotPool[s] + " started " + (Time - beganAt[s]).ToString("0.000") + " s ago";
                    }
                }
            }
            snapped[s] = 0;
            prevPos[s] = Pos[s];
        }

        /// <summary>Movement at home (cosmetic flow, not a relocation): riders on a capillary loop drift from where they entered
        /// towards the loop's venous end; riders in the venous trunk drift towards the heart and wait there; riders in the
        /// arterial trunk drift out along the main line and wait before the first junction. Fixed tissue cells do not move.</summary>
        void HomeDrift(int s, float dt)
        {
            ref var a = ref At[s];
            const float drift = 1.1f;
            switch (a.Kind)
            {
                case PlaceKind.Loop:
                {
                    var loop = L.Regions[a.Region].CapLoop;
                    float du = Routes.VenPortU[a.Region] - a.Param; du -= Mathf.Round(du);
                    // riders spread over the bed between its arterial and venous ends (by uid), so they do not queue at the exit
                    float span = Routes.ArtPortU[a.Region] - Routes.VenPortU[a.Region]; span = Mathf.Abs(span - Mathf.Round(span));
                    float hold = (0.5f / loop.Length) + span * 0.9f * Noise.U01(SlotUid[s], 43U);
                    if (Mathf.Abs(du) > hold) a.Param += Mathf.Sign(du) * Mathf.Min(Mathf.Abs(du) - hold, drift * dt / loop.Length);
                    break;
                }
                case PlaceKind.Branch:
                {
                    var path = a.Region == 0 ? L.ArterialChannel.Branches[a.Branch] : L.VenousChannel.Branches[a.Branch];
                    float spread = Noise.U01(SlotUid[s], 44U);
                    if (a.Region == 0)
                    {
                        float holdT = Routes.HoldArc(a.Branch) * (0.1f + 0.9f * spread) / path.Length;
                        if (a.Param < holdT) a.Param = Mathf.Min(holdT, a.Param + drift * 1.5f * dt / path.Length);
                    }
                    else
                    {
                        float holdT = (1.5f + spread * 0.85f * Mathf.Max(0f, path.Length - 1.5f)) / path.Length;   // spread along the vein
                        if (a.Param > holdT) a.Param = Mathf.Max(holdT, a.Param - drift * 1.5f * dt / path.Length);
                    }
                    break;
                }
            }
        }
    }
}
