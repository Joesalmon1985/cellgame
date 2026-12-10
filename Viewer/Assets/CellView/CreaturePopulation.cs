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
        /// <summary>How long the remains stay (real seconds), by cause and speed tier.</summary>
        public float Seconds;
        /// <summary>A platelet used up in the plug at a breached Skin capillary (Physiology/DefenseClot: cause Injury in the
        /// Skin blood pool): it flattens onto the vessel wall and stays longer.</summary>
        public bool Plug;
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
        /// <summary>Embryo growth size boost (EmbryoGrowth.Boost), applied to body height and foot offset.</summary>
        public float Boost = 1f;

        public readonly Corpse[] Corpses = new Corpse[1024];
        int corpseHead;
        public float CorpseSeconds = 3.5f;

        // ---- V6 phase 2: lifecycle and activity ----
        /// <summary>Particles of real resource movement and signalling (bounded ring).</summary>
        public readonly Effects Fx = new Effects();
        /// <summary>Camera position of the last renderer fill (effects thin out with distance).</summary>
        public Vector3 Eye;
        /// <summary>No particles beyond this camera distance; half as many beyond 60% of it.</summary>
        public float FxRange = 55f;     // F: particles only for creatures within the renderer's near detail (CreatureRenderer.LodDistance)
        int[] prevO2;                          // World.Inv[O2] at the last sync (light cells: passive exchange)
        readonly int[] litterTick, litterCount; readonly byte[] litterIdx;
        public readonly float[] BodyScale;        // ScaleOf at the last sync (kernel body material)
        public readonly float[] BudStart, BudDur;   // birth bud: animation time it starts (after the litter stagger), -1 none
        public readonly Vector3[] BudFrom;          // where the bud forms on the mother's flank
        public readonly Vector2[] BudDir;           // mother: local (x, z) direction of her latest bud (the flank that bulges)
        /// <summary>D: the creature's real recent record of specialist work: an average over its observed opportunities, 1 for each
        /// specialist rule it fired (Observer.LastRule in SpecRules at a new LastTick), 0 for each one it skipped (Observer.SkippedSpec).
        /// -1 until the first observation. Drives the open-handed / hunched posture.</summary>
        public readonly float[] Generous;
        /// <summary>Specialist rules of the running preset (EvoPreset.Evo.SpecialistRules); null outside evolution runs.</summary>
        public System.Collections.Generic.ICollection<int> SpecRules;
        public const float GenerousRate = 0.3f;     // weight of the newest opportunity in the running record
        public static float NextGenerous(float g, bool done) => g < 0f ? (done ? 1f : 0f) : g + ((done ? 1f : 0f) - g) * GenerousRate;
        public readonly byte[] BurstBorn;           // 1 = born in a burst (BurstBirth event: shed by a progenitor), 0 = division
        public long[] DeathsByCause = new long[CauseInfo.Count];
        public long Plugs;
        /// <summary>Placental cells shown withering after the birth (V7).</summary>
        public long Withered;
        int[] compLocal;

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
            bornUid = new long[Cap]; bornPool = new int[Cap]; bornMother = new int[Cap]; bornMotherUid = new long[Cap]; bornTick = new int[Cap];
            EmergeStart = new float[Cap]; EmergeDur = new float[Cap]; FirstPos = new Vector3[Cap]; FirstFrom = new byte[Cap]; FirstRevealed = new byte[Cap];
            LabourUntil = new float[Cap]; LabourWhat = new byte[Cap];
            for (int i = 0; i < Cap; i++) { EmergeStart[i] = -1f; bornMother[i] = -1; LabourUntil[i] = -1f; }
            prevO2 = new int[Cap]; litterTick = new int[Cap]; litterCount = new int[Cap]; litterIdx = new byte[Cap];
            BodyScale = new float[Cap]; BudStart = new float[Cap]; BudDur = new float[Cap]; BudFrom = new Vector3[Cap]; BudDir = new Vector2[Cap]; Generous = new float[Cap]; BurstBorn = new byte[Cap];
            for (int i = 0; i < Cap; i++) { SlotUid[i] = -1; MorphFrom[i] = -1; DisStart[i] = -1f; bornUid[i] = -1; BudStart[i] = -1f; litterTick[i] = -1; }
            int maxComp = 0; foreach (var r in layout.Regions) maxComp = Mathf.Max(maxComp, r.CompId);
            compLocal = new int[maxComp + 1];
            for (int i = 0; i < compLocal.Length; i++) compLocal[i] = -1;
            foreach (var r in layout.Regions) compLocal[r.CompId] = r.Local;
        }

        float HeightOf(int t) => (BodyHeight != null && t >= 0 && t < BodyHeight.Length ? BodyHeight[t] : 1f) * Boost;
        float FootOf(int t) => (FootOffset != null && t >= 0 && t < FootOffset.Length ? FootOffset[t] : 0f) * Boost;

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
                        spawnFromParent[ev.Slot] = 0; litterIdx[ev.Slot] = 0; BurstBorn[ev.Slot] = (byte)(ev.Kind == ObsKind.BurstBirth ? 1 : 0);
                        bornMother[ev.Slot] = ev.OtherSlot; bornMotherUid[ev.Slot] = ev.OtherUid;
                        int bp = ev.Pool;
                        bornTick[ev.Slot] = ev.Tick;
                        if (ev.OtherSlot >= 0 && ev.OtherSlot < Cap && Active[ev.OtherSlot] != 0 && SlotUid[ev.OtherSlot] == ev.OtherUid)
                            BudOn(ev.Slot, ev.OtherSlot, ev.Tick, ref bp);
                        Queue.Push(ev.Slot, AnimKind.Birth, new PendingAnim { AtTick = ev.Tick, A = ev.OtherSlot, B = bp, Queued = Time });
                        bornUid[ev.Slot] = ev.Uid; bornPool[ev.Slot] = bp;
                        break;
                    case ObsKind.Death:
                        if (SlotUid[ev.Slot] == ev.Uid && Active[ev.Slot] != 0)
                        {
                            int s = ev.Slot;
                            // platelets killed with cause Injury in the Skin capillary are the plug at a breach (DefenseClot)
                            bool plug = ev.A == (int)Cause.Injury && SlotType[s] == Budget.TPlatelet && ev.Pool % 3 == 0
                                && ev.Pool / 3 < W.Comps.Length && W.Comps[ev.Pool / 3].Id == Budget.CSkin;
                            if (plug) Plugs++;
                            if (ev.A >= 0 && ev.A < DeathsByCause.Length) DeathsByCause[ev.A]++;
                            // the placenta delivered at birth (Cause.Removed from the EmbryoOuter compartment): its cells wither slowly, each at
                            // its own pace (the ageing sequence: grey, pale, sinking), instead of collapsing at once
                            bool placental = ev.A == (int)Cause.Removed && ev.Pool >= 0 && ev.Pool / 3 < W.Comps.Length && W.Comps[ev.Pool / 3].Id == Budget.CEmbryoOuter;
                            float secs = (plug ? 9f : placental ? 7f + 7f * Noise.U01(ev.Uid, 77U) : CorpseBase(ev.A)) * (Tier == PlayTier.Slow ? 1f : Tier == PlayTier.Medium ? 0.5f : 0.3f);
                            if (placental) Withered++;
                            Corpses[corpseHead] = new Corpse { Type = SlotType[s], Pos = Pos[s], Yaw = Yaw[s], Start = Time, Scale = Grow[s] * BodyScale[s], Cause = (byte)(placental ? (int)Cause.Age : ev.A), Uid = ev.Uid, Used = true, Seconds = secs, Plug = plug };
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
        readonly int[] bornMother; readonly long[] bornMotherUid;

        // ---- U2: the world grows into existence ----
        /// <summary>Is a ground point inside the body grown so far (EmbryoGrowth's territory)? Null = everywhere (adult).</summary>
        public System.Func<float, float, bool> Revealed;
        /// <summary>Is a region being built by its residents right now (EmbryoGrowth: in the womb, organ stage below mature)?</summary>
        public System.Func<int, bool> Constructing;
        /// <summary>Emergence out of the ground (a newborn whose mother is not shown): animation time it started, -1 none.</summary>
        public readonly float[] EmergeStart, EmergeDur;
        /// <summary>Where a creature was first shown and how: 1 budding from her shown mother, 2 out of the ground, 3 placed at
        /// its home (start, reconciliation: no birth to show), 0 not yet.</summary>
        public readonly Vector3[] FirstPos; public readonly byte[] FirstFrom;
        /// <summary>1 when the first shown position lay on ground already grown (EmbryoGrowth's territory) at that moment.</summary>
        public readonly byte[] FirstRevealed;
        /// <summary>Cosmetic labour (organ under construction): animation time it ends and what it is (LabourTable index).</summary>
        public readonly float[] LabourUntil; public readonly byte[] LabourWhat;
        public long Emerged, EmergedAtMother, EmergedUnrevealed, Treks, LabourCosmetic, LabourReal;
        public const byte FromMother = 1, FromGround = 2, FromHome = 3;
        /// <summary>The slot of the latest journey started and the latest emergence (captures), -1 none.</summary>
        public int LastTrek = -1, LastEmerge = -1;

        /// <summary>Seconds the remains of a death by this kernel cause stay at slow speed (the sequence runs over them).</summary>
        public static float CorpseBase(int cause)
        {
            switch ((Cause)cause)
            {
                case Cause.Age: return 5.5f;
                case Cause.Nutrition: case Cause.Hydration: return 4.5f;
                case Cause.Energy: case Cause.Oxygen: case Cause.Waste: case Cause.Pathogen: return 4f;
                case Cause.Integrity: case Cause.Injury: return 3.5f;
                case Cause.Removed: return 2.5f;
                default: return 3.5f;
            }
        }

        int[] actRule;
        /// <summary>What the creature is shown doing (A3): "simulated: ..." when the animation presents a kernel event or rule,
        /// "idle (cosmetic)" otherwise (breathing, idle sway, home drift of riders).</summary>
        public string AnimLabel(int s)
        {
            if (s < 0 || s >= Cap || Active[s] == 0) return "-";
            if (BudStart[s] >= 0f) return "simulated: birth (budding from her mother, Birth event)";
            if (EmergeStart[s] >= 0f) return "simulated: birth (rising out of the ground: her mother is not shown, Birth event)";
            if (LabourUntil[s] > Time && ActProgress(s) >= 0f) return "building its organ: " + Labour.Of(LabourWhat[s]).Label + " (cosmetic: the organ is still forming)";
            if (DisStart[s] >= 0f) return "simulated: relocation to pool " + SlotPool[s] + " (dissolve and reform: no route)";
            if (LegCount[s] > 0) return "simulated: relocation (" + MoveKind[s] + ") to pool " + SlotPool[s];
            if (ActProgress(s) >= 0f)
            {
                var k = Act[s];
                if (k == ActKind.Divide) return "simulated: division (Birth event)";
                if (k == ActKind.Differentiate) return "simulated: differentiation (Differentiation event)";
                if (k == ActKind.Shrug) return "simulated: skipped specialist export (Observer.SkippedSpec)";
                int r = actRule != null ? actRule[s] : -1;
                if (r == ActivityTable.ExchangeO2) return "simulated: passive O2 exchange (World.Inv[O2] change)";
                if (r >= 0 && W.Reg.Rules.Has(r)) return "simulated: " + W.Reg.Rules.Get(r).Name + " (" + k + ")";
                return "simulated: " + k;
            }
            return "idle (cosmetic)";
        }

        /// <summary>Daughters this creature produced since observation began (Observer.Children).</summary>
        public int ChildrenOf(int s) => O.Children[s];

        int pumpMax;
        /// <summary>Strength of a creature's contraction work 0..1. Heart muscle: the body's pump work (World.PumpWorkPrev, mean
        /// over the work window) against the highest seen in this run, so the heart's beats weaken with its real work. Others 1.</summary>
        public float WorkStrength(int s)
        {
            if (SlotType[s] != Budget.THeartMuscle) return 1f;
            return pumpMax > 0 ? Mathf.Clamp01(W.PumpWorkPrev / (float)pumpMax) : 1f;
        }

        /// <summary>Juvenile size from real body material (L3): World.BodyPermille (min of BodyAA and BodyFA against the type's
        /// design body), 0.55 at nothing, 1 at the design body, up to 1.15 for a cell grown past it before dividing.</summary>
        public float ScaleOf(int s)
        {
            if (s < 0 || s >= W.High || W.CAlive[s] == 0) return 1f;
            var td = W.Reg.TypeById[W.CType[s]];
            if (td == null || td.Light) return 1f;
            return Mathf.Clamp(0.55f + 0.45f * W.BodyPermille(s) / 1000f, 0.55f, 1.15f);
        }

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
            if (W.PumpWorkPrev > pumpMax) pumpMax = W.PumpWorkPrev;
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
                        if (lt >= 0 && SpecRules != null && SpecRules.Contains(O.LastRule[s])) Generous[s] = NextGenerous(Generous[s], true);
                        if (lt >= 0 && k != ActKind.None && k != ActKind.Divide && k != ActKind.Differentiate)
                            Queue.Push(s, GestureOf(k), new PendingAnim { AtTick = lt, A = (int)k, B = O.LastRule[s], Queued = Time });
                    }
                    // light cells evaluate no rules: their passive O2 exchange shows as the change of World.Inv[O2] since the last sync
                    int o2 = W.Inv[s * World.CS + S.O2];
                    int d2 = o2 - prevO2[s];
                    prevO2[s] = o2;
                    if (d2 != 0 && IsExchanger(SlotType[s]) && Mathf.Abs(d2) * 12 >= O2Design(SlotType[s]))
                        Queue.Push(s, d2 > 0 ? AnimKind.Acquire : AnimKind.Release, new PendingAnim { AtTick = now, A = d2 > 0 ? (int)ActKind.Absorb : (int)ActKind.Transport, B = ActivityTable.ExchangeO2, C = d2, Queued = Time });
                    if (sk != SeenSkip[s] && sk >= 0) Generous[s] = NextGenerous(Generous[s], false);
                    if (sk != SeenSkip[s]) { SeenSkip[s] = sk; if (sk >= 0 && sk >= lt) Queue.Push(s, AnimKind.Specialist, new PendingAnim { AtTick = sk, A = (int)ActKind.Shrug, B = -1, Queued = Time }); }
                }
                BodyScale[s] = ScaleOf(s);
                n++;
            }
            ActiveCount = n;
            PoolChangesLastSync = changes;
            PoolChanges += changes;
        }

        int[] o2Design; byte[] exchanger;
        /// <summary>Light cells with an O2 volume (red cells) exchange O2 passively with their pool.</summary>
        bool IsExchanger(int t)
        {
            if (exchanger == null)
            {
                var types = W.Reg.TypeById; exchanger = new byte[types.Length]; o2Design = new int[types.Length];
                for (int i = 0; i < types.Length; i++)
                {
                    var td = types[i]; if (td == null || td.B == null) continue;
                    exchanger[i] = (byte)(td.Light && td.B.VolO2 > 0 ? 1 : 0);
                    int st = NeedLevels.Start(td.B, S.O2);
                    o2Design[i] = st > 0 ? st : Mathf.Max(1, td.B.VolO2 * 60);
                }
            }
            return t >= 0 && t < exchanger.Length && exchanger[t] != 0;
        }
        int O2Design(int t) { IsExchanger(t); return o2Design[t]; }

        readonly int[] bornTick;

        /// <summary>A daughter starts as a bud on her shown mother m: on the mother's flank (her local x axis, where the shader
        /// draws the waist), siblings of one litter spread round her. U2: she is born where her mother is shown (a germ-layer
        /// mother's daughter may belong to a distant organ: the journey there follows the birth as its own transition).</summary>
        void BudOn(int d, int m, int tick, ref int bp)
        {
            spawnFromParent[d] = 1;
            if (DispPool[m] >= 0) bp = DispPool[m];
            if (litterTick[m] == tick) litterCount[m]++; else { litterTick[m] = tick; litterCount[m] = 0; }
            int idx = litterCount[m];
            litterIdx[d] = (byte)Mathf.Min(idx, 255);
            float a = -Yaw[m] * Mathf.Deg2Rad + (BurstBorn[d] != 0 ? idx * 2.39996f : ((idx & 1) * Mathf.PI + (idx >> 1) * 0.5f));
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            float hm = HeightOf(SlotType[m]);
            BudFrom[d] = Pos[m] + dir * (0.22f * hm);
            float th = a + Yaw[m] * Mathf.Deg2Rad; BudDir[m] = new Vector2(Mathf.Cos(th), Mathf.Sin(th));
            spawnPos[d] = Pos[m] + dir * (0.62f * hm + 0.25f);
        }

        void Spawn(int s, long uid)
        {
            if (bornUid[s] == uid && spawnFromParent[s] == 0)
            {
                // U2: her mother was born in the same frame (not shown yet when the events came): show the mother first, then
                // the daughter buds from her like any other
                int m = bornMother[s];
                if (m >= 0 && m < Cap && m != s && m < W.High && W.CAlive[m] != 0 && O.Uid[m] == bornMotherUid[s])
                {
                    if (Active[m] == 0 || SlotUid[m] != O.Uid[m]) { if (Active[m] != 0) Retire(m); Spawn(m, O.Uid[m]); }
                    if (Active[m] != 0 && SlotUid[m] == bornMotherUid[s])
                    {
                        int bp = bornPool[s];
                        BudOn(s, m, bornTick[s], ref bp);
                        bornPool[s] = bp;
                    }
                }
            }
            Active[s] = 1; SlotUid[s] = uid; SlotType[s] = W.CType[s];
            Lateral[s] = Noise.U01(uid, 13U) * 2f - 1f; Phase[s] = Noise.U01(uid, 14U) * 6.2831853f;
            Yaw[s] = Noise.U01(uid, 15U) * 360f; Speed[s] = 0f; Pitch[s] = 0f; GaitPhase[s] = 0f;
            Act[s] = ActKind.None; MorphFrom[s] = -1;
            SeenTick[s] = O.LastTick[s]; SeenSkip[s] = O.SkippedSpec[s]; Generous[s] = -1f;
            LegCount[s] = 0; DisStart[s] = -1f; latOff[s] = Vector2.zero; BudStart[s] = -1f; EmergeStart[s] = -1f; LabourUntil[s] = -1f;
            prevO2[s] = W.Inv[s * World.CS + S.O2]; BodyScale[s] = ScaleOf(s);
            int pool = W.CPool[s];
            SlotPool[s] = pool;
            bool born = bornUid[s] == uid;
            FirstFrom[s] = born ? (spawnFromParent[s] != 0 ? FromMother : FromGround) : FromHome;
            if (spawnFromParent[s] != 0 && born)
            {
                // a daughter: she starts at her mother's side in the birth pool; settling and any relocation follow as
                // queued transitions after the birth (P5)
                DispPool[s] = bornPool[s];
                At[s] = new Place { Kind = PlaceKind.Point, Point = new Vector2(spawnPos[s].x, spawnPos[s].z), Fluid = false };
                Pos[s] = BudFrom[s];                 // hidden (size 0) on the mother's flank until her bud starts
                Grow[s] = 0f; growRate[s] = 0f;
                BudStart[s] = float.MaxValue; BudDur[s] = 1f;
                var away = spawnPos[s] - BudFrom[s];
                if (away.sqrMagnitude > 1e-6f) Yaw[s] = Mathf.Atan2(away.x, away.z) * Mathf.Rad2Deg;
                if (pool != bornPool[s]) Queue.Push(s, AnimKind.Movement, new PendingAnim { AtTick = W.Tick, A = pool, B = 1, Queued = Time });
            }
            else if (born)
            {
                // U2: a newborn whose mother is not shown (born and gone within one frame's ticks, or her slot not shown yet):
                // she rises out of the ground inside the body grown so far, at her own place if it is there, else where her
                // mother lives, and walks on to her own place from there
                var home = Routes.Home(uid, pool, SlotType[s]);
                var hp = Routes.PosOf(home, out _, out _);
                DispPool[s] = pool;
                if (Revealed != null && !Revealed(hp.x, hp.y))
                {
                    // her own place is not grown yet: where her mother lives, else beside a creature of her pool or her
                    // mother's (inhabited ground); she walks to her own place from there
                    int m = bornMother[s];
                    bool motherKnown = m >= 0 && m < Cap && m < W.High && W.CAlive[m] != 0 && O.Uid[m] == bornMotherUid[s];
                    bool found = false;
                    if (motherKnown)
                    {
                        int mp = W.CPool[m];
                        bool shown = Active[m] != 0 && SlotUid[m] == O.Uid[m];
                        var mh = shown ? At[m] : Routes.Home(O.Uid[m], mp, W.CType[m]);
                        var q = Routes.PosOf(mh, out _, out _);
                        if (Revealed(q.x, q.y)) { SetAt(s, mh); DispPool[s] = shown ? DispPool[m] : mp; found = true; EmergedAtMother++; }
                    }
                    for (int pass = 0; pass < 2 && !found; pass++)
                    {
                        int want = pass == 0 ? pool : motherKnown ? W.CPool[m] : -1;
                        if (want < 0) break;
                        for (int o = 0; o < Cap && !found; o++)
                        {
                            if (o == s || Active[o] == 0 || DispPool[o] != want || LegCount[o] != 0) continue;
                            if (!Revealed(Pos[o].x, Pos[o].z)) continue;
                            SetAt(s, At[o]); DispPool[s] = want; found = true;
                        }
                    }
                    if (!found)
                    {
                        // else the inhabited ground nearest her own place
                        int best = -1; float bd = float.MaxValue;
                        for (int o = 0; o < Cap; o++)
                        {
                            if (o == s || Active[o] == 0 || LegCount[o] != 0 || DispPool[o] < 0 || !Revealed(Pos[o].x, Pos[o].z)) continue;
                            float d2 = (new Vector2(Pos[o].x, Pos[o].z) - hp).sqrMagnitude;
                            if (d2 < bd) { bd = d2; best = o; }
                        }
                        if (best >= 0) { SetAt(s, At[best]); DispPool[s] = DispPool[best]; found = true; }
                    }
                    if (!found) { EmergedUnrevealed++; SetAt(s, home); }   // nobody anywhere: her own place (revealed by her arrival)
                    else if (DispPool[s] != pool || (Pos[s] - new Vector3(hp.x, Pos[s].y, hp.y)).sqrMagnitude > 0.04f)
                        Queue.Push(s, AnimKind.Movement, new PendingAnim { AtTick = W.Tick, A = pool, B = 1, Queued = Time });
                }
                else SetAt(s, home);
                Grow[s] = 0.35f; growRate[s] = 0.65f;
                EmergeStart[s] = Time; EmergeDur[s] = Tier == PlayTier.Slow ? 1.6f : Tier == PlayTier.Medium ? 0.9f : 0.45f;
                Emerged++; LastEmerge = s;
            }
            else
            {
                // no birth to show (start, restart, a loaded save): at her own place
                DispPool[s] = pool;
                Grow[s] = 1f; growRate[s] = 0f;
                SetAt(s, Routes.Home(uid, pool, SlotType[s]));
            }
            spawnFromParent[s] = 0;
            FirstPos[s] = FirstFrom[s] == FromMother ? BudFrom[s] : Pos[s];
            FirstRevealed[s] = (byte)(Revealed == null || Revealed(FirstPos[s].x, FirstPos[s].z) ? 1 : 0);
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
                LegCount[s] = 0; DisStart[s] = -1f; BudStart[s] = -1f; EmergeStart[s] = -1f;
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
                    // L1: the mother swells and forms a waist (Divide), the bud grows on her flank, pinches off and moves out;
                    // siblings of one litter follow one another (stagger); then the daughter settles at her own place
                    float dur = tier == PlayTier.Slow ? 2.0f : tier == PlayTier.Medium ? 0.8f : 0.3f;
                    float stagger = tier == PlayTier.Slow ? 0.55f : tier == PlayTier.Medium ? 0.15f : 0f;
                    float delay = litterIdx[s] * stagger;
                    int m = d.A;
                    if (m >= 0 && m < Cap && Active[m] != 0 && O.ParentUid[s] == SlotUid[m])
                    {
                        float need = delay + dur * 0.9f;
                        if (Act[m] == ActKind.Divide && ActProgress(m) >= 0f) ActDur[m] = Mathf.Max(ActDur[m], Time + need - ActStart[m]);
                        else { Act[m] = ActKind.None; StartAction(m, ActKind.Divide, need); }
                    }
                    if (BudStart[s] == float.MaxValue) { BudStart[s] = Time + delay; BudDur[s] = dur; }
                    else { BudStart[s] = -1f; Grow[s] = Mathf.Max(Grow[s], 0.2f); growRate[s] = 0.8f / dur; }
                    // then settle into her own place in the birth pool (or follow the queued relocation)
                    if (!Queue.Has(s, AnimKind.Movement)) Queue.Push(s, AnimKind.Movement, new PendingAnim { AtTick = d.AtTick, A = SlotPool[s], B = 1, Queued = Time });
                    return delay + dur;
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
                {
                    float dur = StartAction(s, (ActKind)(byte)d.A);
                    if (actRule == null) actRule = new int[Cap];
                    actRule[s] = d.B;
                    if (d.B != -1) EmitFor(s, d.B, d.C);
                    // U2: real work (synthesis, repair, storing, contraction, connection) by a resident of an organ still being
                    // built also shows as building material laid into it
                    var ak = (ActKind)(byte)d.A;
                    if (Constructing != null && Labour.Builds(ak) && Constructing(DispPool[s] / 3)) { EmitBuild(s, true); LabourReal++; }
                    return dur;
                }
            }
        }

        // ---------------------------------------------------------------- activity particles (V6 A2)

        /// <summary>Particles for what the fired rule really moves (ActivityTable: substance across the membrane, or a signal),
        /// from its real source to its real destination. Nothing for rules that only convert inside the cell.</summary>
        /// <summary>Effects code for pathogen motes (Defend removes pathogen load from the own pool, World.Pathogen).</summary>
        public const int PathogenWhat = 11;

        void EmitFor(int s, int rule, int amount)
        {
            if (!ActivityTable.TryGet(W.Reg, rule, out var row)) return;
            int what; Vector4 col; byte kind;
            if (row.Substance >= 0 && (row.P == Prim.Absorb || row.P == Prim.Release || row.P == Prim.Exchange)) { what = row.Substance; col = ParticleVocab.ColorOfSubstance(what); kind = ParticleVocab.KindOfSubstance(what); }
            else if (row.Signal >= 0) { what = 12 + row.Signal; col = ActivityTable.SignalColor(row.Signal); kind = ParticleVocab.Spark; }
            else if (row.P == Prim.Attack && W.Pathogen[DispPool[s]] > 0) { what = PathogenWhat; col = new Vector4(0.25f, 0.2f, 0.22f, 0.35f); kind = ParticleVocab.Pathogen; }
            else return;
            int t = SlotType[s];
            float h = HeightOf(t) * Mathf.Max(Grow[s], 0.3f);
            var c = Pos[s] + Vector3.up * (0.5f * h);
            float dist = Vector3.Distance(c, Eye);
            if (dist > FxRange) return;
            int n;
            if (row.P == Prim.Exchange) n = Mathf.Clamp(Mathf.RoundToInt(8f * Mathf.Abs(amount) / O2Design(t)), 1, 6);
            else if (kind == ParticleVocab.Spark) n = 4;
            else n = Mathf.Clamp(2 + Mathf.RoundToInt(Mathf.Log(Mathf.Max(1, W.Reg.Rules.Get(rule).Quantum), 4f)), 2, 7);
            if (Tier == PlayTier.Medium) n = (n + 1) / 2; else if (Tier == PlayTier.Fast) n = 1;
            if (dist > FxRange * 0.6f) n = Mathf.Max(1, n / 2);
            var other = OtherEnd(s, row, c);
            bool outward = row.Outward || (row.P == Prim.Exchange && amount < 0);
            var a = outward ? c : other; var b = outward ? other : c;
            float span = Vector3.Distance(a, b);
            float dur = kind == ParticleVocab.Spark ? Mathf.Clamp(span / 16f, 0.6f, 2.4f) : Mathf.Clamp(0.5f + span * 0.25f, 0.8f, 1.8f);
            if (Tier == PlayTier.Slow) dur *= 1.3f;
            float arc = kind == ParticleVocab.Spark ? Mathf.Min(7f, 0.6f + span * 0.18f) : Mathf.Min(1.2f, 0.2f + span * 0.15f);
            // size grows a little with camera distance so a pulse or droplet stays readable from afar
            float far = Mathf.Clamp(dist / 12f, 1f, 3f);
            float size = far * (kind == ParticleVocab.Spark ? 0.13f : what == S.O2 ? 0.12f : what == S.AminoAcid ? 0.08f : what == S.Water ? 0.14f : 0.11f);
            float gap = kind == ParticleVocab.Spark ? 0.12f : 0.16f;
            for (int k = 0; k < n; k++)
            {
                var j = new Vector3(Noise.U01(SlotUid[s] + k, 61U) - 0.5f, 0f, Noise.U01(SlotUid[s] + k, 62U) - 0.5f) * 0.5f;
                Fx.Emit(Time + k * gap, a + (outward ? Vector3.zero : j), b + (outward ? j : Vector3.zero), col, dur, size, arc, kind);
            }
            Fx.ByWhat[what] += n;
            Fx.Log?.Invoke(s, rule, what);
        }

        // ---------------------------------------------------------------- U2: organs built by their residents

        byte[] labourOfType;
        byte LabourIndex(int t)
        {
            if (labourOfType == null)
            {
                var types = W.Reg.TypeById; labourOfType = new byte[types.Length];
                for (int i = 0; i < types.Length; i++) labourOfType[i] = Labour.IndexOf(types[i] != null ? types[i].Name : null);
            }
            return t >= 0 && t < labourOfType.Length ? labourOfType[t] : (byte)0;
        }

        /// <summary>True when the creature can be shown building (resting at its place, nothing else playing).</summary>
        public bool Idle(int s) => Active[s] != 0 && LegCount[s] == 0 && DisStart[s] < 0f && BudStart[s] < 0f && EmergeStart[s] < 0f && ActProgress(s) < 0f;

        /// <summary>Cosmetic labour of a resident of an organ under construction (no kernel event: the organ grows with its
        /// head count and age): the gesture of its kind of work and building material carried into the organ. Returns false
        /// when it is busy with something real.</summary>
        public bool StartLabour(int s)
        {
            if (!Idle(s)) return false;
            byte li = LabourIndex(SlotType[s]);
            var row = Labour.Of(li);
            float dur = StartAction(s, row.Act, Playback.ActionSeconds(1.7f, PlaybackTps));
            LabourUntil[s] = Time + dur; LabourWhat[s] = li;
            EmitBuild(s, false);
            LabourCosmetic++;
            return true;
        }

        /// <summary>Building material from the creature into its organ: fibres, channel wall, muscle, stores, branches, sacs (by
        /// type, Labour table). real = the trigger was a kernel action of the creature (more material).</summary>
        void EmitBuild(int s, bool real)
        {
            int t = SlotType[s];
            float h = HeightOf(t) * Mathf.Max(Grow[s], 0.3f);
            var c = Pos[s] + Vector3.up * (0.5f * h);
            float dist = Vector3.Distance(c, Eye);
            if (dist > FxRange) return;
            var row = Labour.Of(LabourIndex(t));
            int pool = DispPool[s]; if (pool < 0) return;
            var r = L.Regions[Mathf.Clamp(pool / 3, 0, L.Regions.Length - 1)];
            var me = new Vector2(Pos[s].x, Pos[s].z);
            float ang = Noise.U01(SlotUid[s] * 17 + (long)(Time * 3f), 53U) * 6.2831853f;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Vector2 q;
            switch (row.Site)
            {
                case Labour.SiteChannel: q = r.CapLoop != null && !r.IsTrunk ? Nearest(r.CapLoop, me) + dir * 0.6f : me + dir * 2f; break;
                case Labour.SiteCentre: q = r.IsRim || r.IsTrunk ? me + dir * 1.5f : Vector2.Lerp(me, r.Center, 0.55f) + dir * 0.8f; break;
                case Labour.SiteBranch: q = me + dir * (3f + 3f * Noise.U01(SlotUid[s] + (long)(Time * 5f), 54U)); break;
                default: q = me + dir * (1.2f + 1.6f * Noise.U01(SlotUid[s] + (long)(Time * 5f), 55U)); break;
            }
            float y = L.HeightAt(q.x, q.y) + 0.15f;
            var b = new Vector3(q.x, y, q.y);
            int n = real ? 4 : 3;
            if (Tier == PlayTier.Medium) n = (n + 1) / 2; else if (Tier == PlayTier.Fast) n = 1;
            float far = Mathf.Clamp(dist / 12f, 1f, 3f);
            float span = Vector3.Distance(c, b);
            for (int k = 0; k < n; k++)
            {
                var j = new Vector3(Noise.U01(SlotUid[s] + k, 63U) - 0.5f, 0f, Noise.U01(SlotUid[s] + k, 64U) - 0.5f) * 0.8f;
                Fx.Emit(Time + k * 0.2f, c, b + j, row.Color, Mathf.Clamp(0.7f + span * 0.2f, 0.9f, 1.8f), far * row.Size, Mathf.Min(1.5f, 0.3f + span * 0.15f), row.Particle);
            }
        }

        /// <summary>The other end of a rule's movement, from its Target: own pool = the fluid round the creature; paired pool =
        /// the organ's capillary loop for a tissue cell, the tissue beside the loop for a blood cell; exterior = the exterior
        /// pocket (gut lumen, urine); another compartment = that region (nerves, hormones).</summary>
        Vector3 OtherEnd(int s, in ActRow row, Vector3 c)
        {
            int pool = DispPool[s];
            var r = L.Regions[Mathf.Clamp(pool / 3, 0, L.Regions.Length - 1)];
            var me = new Vector2(c.x, c.z);
            float ang = Noise.U01(SlotUid[s] * 31 + (long)(Time * 7f), 51U) * 6.2831853f;
            var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            Vector2 q;
            switch (row.Target)
            {
                case Target.Compartment:
                case Target.CompartmentBlood:
                {
                    int tl = row.TargetComp >= 0 && row.TargetComp < compLocal.Length ? compLocal[row.TargetComp] : -1;
                    if (tl < 0) { q = me + dir * 2f; break; }
                    var tr = L.Regions[tl];
                    q = row.Target == Target.CompartmentBlood && tr.CapLoop != null ? Nearest(tr.CapLoop, me) : tr.Center + dir * tr.Radius * 0.3f;
                    break;
                }
                case Target.Exterior:
                    q = r.ExtRadius > 0f ? r.ExtCenter + dir * r.ExtRadius * 0.35f : me + dir * 2f;
                    break;
                case Target.PairedPool:
                    if (pool % 3 == 1 && r.CapLoop != null) q = Nearest(r.CapLoop, me);
                    else if (pool % 3 == 0 && !r.IsTrunk) { var to = r.Center - me; q = me + (to.sqrMagnitude > 1e-4f ? to.normalized : dir) * 2.4f; }
                    else q = me + dir * 2f;
                    break;
                default:
                    q = me + dir * 1.6f;
                    break;
            }
            float y = (L.FluidKindAt(q.x, q.y) != 0 ? L.FluidAt(q.x, q.y) : L.HeightAt(q.x, q.y)) + 0.35f;
            return new Vector3(q.x, y, q.y);
        }

        static Vector2 Nearest(Path2 path, Vector2 p)
        {
            var P = path.P; Vector2 best = P[0]; float bd = float.MaxValue;
            for (int i = 1; i < P.Length; i++)
            {
                var a = P[i - 1]; var ab = P[i] - a;
                float f = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-6f));
                var x = a + ab * f; float d = (x - p).sqrMagnitude;
                if (d < bd) { bd = d; best = x; }
            }
            return best;
        }

        Leg[] LegsOf(int s) => legs[s] ?? (legs[s] = new Leg[RouteGraph.MaxLegs]);

        /// <summary>U3 (first person): the point `dist` further along a travelling creature's route (its end if nearer);
        /// false when it is not on a route.</summary>
        public bool AheadOnRoute(int s, float dist, out Vector2 point)
        {
            point = default;
            if (s < 0 || s >= Cap || LegCount[s] == 0 || legs[s] == null) return false;
            var buf = legs[s]; int li = legIndex[s]; float d = legDist[s] + dist;
            while (li < LegCount[s] - 1 && d >= buf[li].Len) { d -= buf[li].Len; li++; }
            if (li >= LegCount[s]) return false;
            point = buf[li].At(Mathf.Min(d, buf[li].Len), out _);
            return true;
        }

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
            bool trek = false;
            if (k < 0 && Revealed != null && to % 3 != 0 && from % 3 != 0)
            {
                // U2, in the womb: no kernel connection between the two places (a developing creature leaving its germ layer for
                // its organ): a journey on foot over the ground, laying the first trail (EmbryoGrowth reveals the ground it walks)
                place = At[s];
                k = Routes.Trek(ref place, to, SlotUid[s], SlotType[s], buf, 0, out len);
                trek = k > 0;
                if (trek) { Treks++; LastTrek = s; }
            }
            float budget = Playback.MoveBudget(tps);
            if (k == 0) { DispPool[s] = to; return 0f; }
            bool fluid = false;
            for (int i = 0; i < k; i++) fluid |= buf[i].Fluid;
            // U2: in the womb a long developmental walk is a journey too (no sinking away mid-ground)
            if (k > 0 && !fluid && !trek && developmental && Revealed != null && to % 3 != 0 && len / MaxRunSpeed > Playback.MaxMoveSeconds) { trek = true; Treks++; LastTrek = s; }
            RelocKind kind; float speed;
            if (k < 0) { kind = RelocKind.Dissolve; speed = 0f; }
            else if (trek)
            {
                // a journey takes its time (animation never holds the kernel): a steady walk or run, faster at high speeds
                kind = RelocKind.Migrate;
                float most = tier == PlayTier.Slow ? 6.5f : tier == PlayTier.Medium ? 10f : 16f;
                speed = Mathf.Clamp(len / Mathf.Max(budget, 4f), WalkSpeed * 1.5f, most);
            }
            else if (developmental) { kind = RelocKind.Migrate; speed = Mathf.Clamp(len / budget, WalkSpeed, fluid ? Playback.MaxChannelSpeed(tps) : MaxRunSpeed); }
            else if (fluid) { kind = RelocKind.Channel; speed = Mathf.Clamp(len / budget, 6f, Playback.MaxChannelSpeed(tps)); }
            else
            {
                kind = len <= 8f ? RelocKind.Walk : RelocKind.Run;
                speed = Mathf.Clamp(len / budget, kind == RelocKind.Walk ? WalkSpeed : RunSpeed, MaxRunSpeed);
            }
            // a journey on foot that cannot finish in time, or no route: the organic dissolve-and-reform
            if (k > 0 && !fluid && !trek && len / MaxRunSpeed > Playback.MaxMoveSeconds) { kind = RelocKind.Dissolve; DissolveTooFar++; }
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
            float ground = L.StandAt(q.x, q.y);
            int t = SlotType[s];
            if (fluid)
            {
                float surf = L.SwimAt(q.x, q.y);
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
                        // walkers keep a little sideways spacing of their own, so a litter leaving together is not one file
                        if (!fluid && lat < 0.5f) { lat = 0.5f; half = 0.9f; }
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
                bool budding = false;
                if (BudStart[s] >= 0f)
                {
                    // birth bud: hidden until her turn in the litter, then grows on the mother's flank and pinches off outwards
                    float f = BudStart[s] == float.MaxValue ? -1f : (Time - BudStart[s]) / Mathf.Max(BudDur[s], 1e-3f);
                    if (f >= 1f) { BudStart[s] = -1f; growRate[s] = 0.5f; }
                    else
                    {
                        budding = true;
                        float sep = f < 0f ? 0f : Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((f - 0.45f) / 0.55f));
                        Grow[s] = f < 0f ? 0f : Mathf.Lerp(0.08f, 0.45f, Mathf.Clamp01(f / 0.6f));
                        var from = new Vector2(BudFrom[s].x, BudFrom[s].z);
                        q = Vector2.Lerp(from, q, sep);
                    }
                }
                p = new Vector3(q.x, YAt(s, q, fluid), q.y);
                if (EmergeStart[s] >= 0f)
                {
                    // U2: rising out of the ground (newborn without a shown mother): starts sunk to the top of her head
                    float e = (Time - EmergeStart[s]) / Mathf.Max(EmergeDur[s], 1e-3f);
                    if (e >= 1f) EmergeStart[s] = -1f;
                    else p.y -= (1f - Mathf.SmoothStep(0f, 1f, e)) * HeightOf(t) * 0.95f;
                }
                Pos[s] = p;
                if (budding) { Speed[s] = 0f; Finish(s, old, limit); continue; }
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
                    float slope = (L.StandAt(p.x + fx, p.z + fz) - L.StandAt(p.x - fx, p.z - fz)) / (0.8f * size);
                    pitch = Mathf.Clamp(-Mathf.Atan(slope) * Mathf.Rad2Deg, -25f, 25f);
                }
                Pitch[s] = Mathf.MoveTowards(Pitch[s], pitch, 90f * dt);
                if (BudStart[s] < 0f) Grow[s] = Mathf.Min(1f, Grow[s] + growRate[s] * dt);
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
