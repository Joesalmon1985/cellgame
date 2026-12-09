using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>U2 (GAMEPLAY.md 3-A): the world grows into existence during gestation, built by its inhabitants. Cosmetic and
    /// read-only on the kernel; after birth, and in worlds without a womb, everything is shown and the adult game is unchanged.
    ///
    /// What drives what:
    /// - Territory (<see cref="Territory"/>): the ground exists only where creatures are shown, where they have walked or
    ///   ridden (journeys lay trails, blood riders and vessel lining cells lay channels), round organ residents as their organ
    ///   grows, and where connective tissue spreads from it at a pace set by the kernel's fibroblast count against their
    ///   design count. It never shrinks in the womb; established ground never moves. After birth the rest fills in from it.
    /// - Organ stage (0..5, <see cref="StageTarget"/>): a pure function of the region's kernel residents (tissue head count
    ///   against its design count) and its age (World.Tick minus the earliest World.CBornTick of its tissue residents), shown
    ///   eased by elapsed animation time and never falling in the womb. Relief and pattern form from stage 1.3 to 4; the face
    ///   appears at 4 (recognisable) and matures by 5, when the activity glow and motion reach full strength.
    /// - Labour: while an organ is under construction its idle residents are shown working at it (cosmetic gestures by type and
    ///   material carried into it, CreaturePopulation.StartLabour); their real synthesis, repair, storing, contraction and
    ///   connection rules add building material too (CreaturePopulation.Present). No kernel transaction is invented.
    /// - Camera: while the territory is on, the overview frames the ground grown so far (ObserverCamera.Area / Framing).</summary>
    public sealed class EmbryoGrowth
    {
        /// <summary>Kernel days an organ takes to mature after its first resident arrives (embryo regions: EmbryoBuildDays).</summary>
        public const float BuildDays = 12f, EmbryoBuildDays = 3f;
        /// <summary>Share of the design head count at which an organ counts as fully populated.</summary>
        public const float FillShare = 0.8f;
        /// <summary>Stage rises on screen at most this fast (per real second); after birth everything matures at BirthRate.</summary>
        public const float StageRate = 0.35f, BirthRate = 1.2f;
        /// <summary>Stage at which an organ is recognisable (its face appears; Change View offers it) and mature.</summary>
        public const float Recognisable = 4f, Mature = 5f;
        /// <summary>Kernel ticks of full fibroblast work per step of connective tissue spreading from the ground already there.</summary>
        public const float SpreadTicks = 900f;
        /// <summary>Stamp radii (world units): a resting tissue cell, a walker's trail, a blood rider (ground and vessel), a vessel lining cell.</summary>
        public const float RestRadius = 2.4f, TrailRadius = 1.3f, RideRadius = 2.5f, LiningRadius = 4f;
        /// <summary>Cosmetic labour: creatures started per frame at most, and seconds between one creature's turns.</summary>
        public const int LabourPerFrame = 10;

        readonly WorldLayout L;
        readonly bool womb;
        public readonly Territory Terr;
        bool first = true, resync, gest, filling;
        int lastTick = -1;
        float spreadAcc, labourClock;
        int labourCursor;
        int fibroDesign;
        public int SpreadSteps { get; private set; }
        /// <summary>Time of the last update's organ sample (OrganLife; done later in the frame by LivingLandscape before U2).</summary>
        public double SampleMs { get; private set; }
        /// <summary>After a jump (AdvanceTicks, the end of a fast-forward: creatures snapped home, no journeys shown): stages
        /// catch up with the kernel at once, every creature reveals its ground again, and organs with blood get their channels.</summary>
        public void Resync() { resync = true; }

        /// <summary>Kernel stage targets of the last update (for tests and the capture log).</summary>
        public readonly float[] Target;
        Vector2[] stampAt; float[] stampR;
        float[] labourNext;
        readonly float[] revealed;   // per region: the shape extent revealed so far (RevealShape / RevealRim only when it grows)

        public EmbryoGrowth(WorldLayout layout)
        {
            L = layout;
            foreach (var r in L.Regions) if (OrganLife.KindOf(r.Name) == OrganKind.Placenta) womb = true;
            Terr = new Territory(L);
            L.Terr = Terr;
            Target = new float[L.Regions.Length];
            revealed = new float[L.Regions.Length];
        }

        /// <summary>True while the body is growing in the womb (the territory and organ stages limit what is shown).</summary>
        public bool Gestating => gest;
        /// <summary>True while anything is not yet fully grown (also the fill after birth).</summary>
        public bool Growing => Terr.On || L.Growing;

        /// <summary>Restart (new game, loaded save): the next update rebuilds the state from the kernel and snaps.</summary>
        public void Reset()
        {
            first = true; filling = false; lastTick = -1; spreadAcc = 0f; SpreadSteps = 0;
            for (int r = 0; r < L.Formed.Length; r++) { L.Formed[r] = 1f; L.Stage[r] = Mature; L.Build[r] = 0f; L.Immature[r] = 0f; }
            Terr.End(); L.Growing = false;
            if (stampR != null) for (int i = 0; i < stampR.Length; i++) stampR[i] = -1f;
            System.Array.Clear(revealed, 0, revealed.Length);
        }

        /// <summary>Kernel stage target of a region: 0 with no tissue residents; else 1 + 4 x min(head count / (FillShare x design),
        /// age / build time). Embryo regions (no design count) build on age alone. Pure.</summary>
        public static float StageTarget(int tissue, int design, int ageTicks, bool embryoRegion)
        {
            if (tissue <= 0) return 0f;
            float build = (embryoRegion ? EmbryoBuildDays : BuildDays) * Budget.TicksPerDay;
            float age = Mathf.Clamp01(Mathf.Max(0, ageTicks) / build);
            float fill = design > 0 ? Mathf.Clamp01(tissue / (FillShare * design)) : 1f;
            return 1f + 4f * Mathf.Min(fill, age);
        }

        /// <summary>Relief and pattern formed (0..1) at a stage: from 1.3 (small growth) to 4 (recognisable).</summary>
        public static float FormedOf(float stage) { float t = Mathf.Clamp01((stage - 1.3f) / 2.7f); return t * t * (3f - 2f * t); }

        /// <summary>The shown stage one frame on: towards the target by at most `rate` x dt, never down in the womb.</summary>
        public static float NextStage(float shown, float target, float dt, bool womb, float rate)
        {
            if (!womb) target = Mature;
            if (target <= shown) return womb ? shown : target;
            return Mathf.Min(target, shown + rate * dt);
        }

        bool IsEmbryoRegion(int r) { var k = OrganLife.KindOf(L.Regions[r].Name); return k == OrganKind.Placenta || k == OrganKind.Nursery; }

        /// <summary>Per frame, before the creatures move: organ stages from the kernel (OrganLife's per-tick sample of residents),
        /// relief, labour; the fill after birth.</summary>
        public void Update(World w, Chronicle ch, OrganLife organs, CreaturePopulation pop, float dt)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (w.Obs != null) organs.SampleIfStale(w, w.Obs);   // this tick's residents (LivingLandscape eases its own values later)
            SampleMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            bool wasGest = gest;
            gest = womb && w.Graph == Graph.Life && w.CordOpen && !w.OrganismDead;
            if (stampAt == null || stampAt.Length < pop.Cap) { stampAt = new Vector2[pop.Cap]; stampR = new float[pop.Cap]; labourNext = new float[pop.Cap]; for (int i = 0; i < pop.Cap; i++) stampR[i] = -1f; }
            if (fibroDesign == 0) fibroDesign = DesignOf(w, Budget.TFibroblast);
            pop.Revealed = gest ? (System.Func<float, float, bool>)RevealedAt : null;
            pop.Constructing = gest ? (System.Func<int, bool>)Constructing : null;

            if (first)
            {
                if (gest) { Terr.Begin(); for (int i = 0; i < stampR.Length; i++) stampR[i] = -1f; System.Array.Clear(revealed, 0, revealed.Length); }
                else Terr.End();
            }
            else if (wasGest && !gest) filling = true;                 // birth: the rest of the body fills in

            bool any = false;
            var last = organs.Last;
            for (int r = 0; r < L.Regions.Length; r++)
            {
                var reg = L.Regions[r];
                float target = Mature;
                if (gest && !reg.IsTrunk && r < last.Length)
                {
                    var i = last[r];
                    int age = i.FirstBorn == int.MaxValue ? 0 : w.Tick - i.FirstBorn;
                    target = StageTarget(i.Tissue, reg.DesignCells, age, IsEmbryoRegion(r));
                }
                Target[r] = target;
                float st = first ? (gest ? target : Mature)
                    : resync && gest ? Mathf.Max(L.Stage[r], target)
                    : NextStage(L.Stage[r], target, dt, gest, gest ? StageRate : BirthRate);
                L.Stage[r] = st;
                L.Formed[r] = reg.IsTrunk ? 1f : FormedOf(st);
                L.Immature[r] = reg.IsTrunk ? 0f : 1f - Mathf.Clamp01(st - Recognisable);
                float building = gest && !reg.IsTrunk && st >= 1f && st < Mature ? (target > st + 0.01f ? 1f : 0.6f) * (0.4f + 0.6f * Mathf.Clamp01((st - 1f) / 2f)) : 0f;
                L.Build[r] = first ? building : Mathf.MoveTowards(L.Build[r], building, dt * 0.8f);
                if (st < Mature || L.Formed[r] < 1f) any = true;
            }
            L.Growing = any || Terr.On;

            // connective tissue: spreads from the ground already there as the fibroblasts work (kernel count against design)
            if (gest && lastTick >= 0 && w.Tick > lastTick && fibroDesign > 0)
            {
                float f = Mathf.Clamp01(w.CountByType[Budget.TFibroblast] / (float)fibroDesign);
                spreadAcc += (w.Tick - lastTick) * f;
                for (int n = 0; n < 2 && spreadAcc >= SpreadTicks; n++) { spreadAcc -= SpreadTicks; Terr.Spread(0.45f); SpreadSteps++; }
                if (spreadAcc > SpreadTicks * 4f) spreadAcc = SpreadTicks * 4f;
            }
            if (resync && gest && !first) for (int i = 0; i < stampR.Length; i++) stampR[i] = -1f;
            if ((first || resync) && gest)
            {
                // a world joined mid-gestation (a loaded save): the connective tissue its fibroblasts have spread so far, and the
                // channels to every organ that has blood
                RevealConnections(organs);
            }
            lastTick = w.Tick;

            // labour: idle residents of organs under construction, a few each frame, each at its own pace
            if (gest)
            {
                labourClock += dt;
                int started = 0, cap = pop.Cap;
                for (int scan = 0; scan < 256 && started < LabourPerFrame; scan++)
                {
                    int s = labourCursor; labourCursor = (labourCursor + 1) % cap;
                    if (pop.Active[s] == 0 || labourNext[s] > labourClock) continue;
                    int pool = pop.DispPool[s];
                    if (pool < 0 || pool % 3 == 0) continue;            // riders do not build
                    if (!Constructing(pool / 3)) continue;
                    if (pop.StartLabour(s)) { started++; labourNext[s] = labourClock + 2.5f + 3f * Noise.U01(pop.SlotUid[s], 81U); }
                }
            }
            first = false; resync = false;
        }

        /// <summary>Per frame, after the creatures moved: every shown creature reveals the ground round it (and the channel it
        /// rides or lines); organs reveal their own shape as they mature; after birth the rest fills in. Then the shader globals.</summary>
        public void AfterAnimate(CreaturePopulation pop, float dt)
        {
            if (Terr.On)
            {
                if (gest)
                {
                    for (int s = 0; s < pop.Cap; s++)
                    {
                        if (pop.Active[s] == 0) continue;
                        if (pop.BudStart[s] == float.MaxValue) continue;            // a daughter not budded yet
                        int pool = pop.DispPool[s];
                        if (pool < 0) continue;
                        var p = new Vector2(pop.Pos[s].x, pop.Pos[s].z);
                        bool riding = pop.Swimming[s] != 0 || pool % 3 == 0 && !L.Regions[pool / 3].IsTrunk && pop.LegCount[s] == 0 || pool % 3 == 0 && pop.LegCount[s] > 0;
                        float r, v;
                        if (pop.LegCount[s] > 0 && !riding) { r = TrailRadius; v = 0f; }
                        else if (riding || pool % 3 == 0) { r = RideRadius; v = RideRadius; }
                        else
                        {
                            r = RestRadius + RestGrowth(pool / 3);
                            v = pop.SlotType[s] == Budget.TVesselLining ? LiningRadius : 0f;
                        }
                        // restamp only after moving a fair part of the radius, or when the radius grew (a big stamp is costly)
                        float moved = Mathf.Max(0.6f, 0.3f * r);
                        if ((p - stampAt[s]).sqrMagnitude < moved * moved && r <= stampR[s] + 0.25f) continue;
                        // a traveller or rider on ground (and channel) already grown, or a resident of a mature organ, leaves nothing new
                        if ((pop.LegCount[s] > 0 || pool % 3 == 0 || L.Stage[pool / 3] >= Mature) && Terr.Full(p, v > 0f)) { stampAt[s] = p; stampR[s] = r; continue; }
                        Terr.Stamp(p, r, v);
                        stampAt[s] = p; stampR[s] = r;
                    }
                    for (int reg = 0; reg < L.Regions.Length; reg++)
                    {
                        var rg = L.Regions[reg];
                        if (rg.IsTrunk) continue;
                        float e = Mathf.Clamp01((L.Stage[reg] - 3.5f) / 1.5f);
                        if (e <= revealed[reg] + 0.02f && !(e >= 1f && revealed[reg] < 1f)) continue;
                        revealed[reg] = e;
                        if (rg.IsRim) Terr.RevealRim(e); else Terr.RevealShape(L, rg, 0.25f + 0.9f * e);
                    }
                }
                else if (filling)
                {
                    if (Terr.FillStep(Mathf.Min(0.5f, dt * 0.5f + 0.02f))) filling = false;
                    if (!Terr.On) L.Growing = false;
                }
                else Terr.End();
            }
            Terr.Apply();
        }

        /// <summary>Extra reach of a resting resident's ground as its organ grows (world units).</summary>
        float RestGrowth(int region)
        {
            var r = L.Regions[region];
            float rad = r.IsRim ? 12f : Mathf.Min(r.Radius, 24f);
            return 0.3f * rad * Mathf.Clamp01((L.Stage[region] - 1f) / 3f);
        }

        void RevealConnections(OrganLife organs)
        {
            var last = organs.Last;
            var art = L.ArterialChannel; var ven = L.VenousChannel;
            for (int r = 0; r < L.Regions.Length && r < last.Length; r++)
            {
                var reg = L.Regions[r];
                if (reg.IsTrunk || last[r].Blood <= 0) continue;
                if (reg.CapLoop != null) Terr.RevealPath(reg.CapLoop, 0f, 1f, RideRadius);
                if (reg.Branch >= 0 && art != null && ven != null && reg.Branch < art.Branches.Count)
                {
                    Terr.RevealPath(art.Branches[reg.Branch], 0f, 1f, RideRadius);
                    Terr.RevealPath(ven.Branches[reg.Branch], 0f, 1f, RideRadius);
                }
            }
        }

        /// <summary>Is a ground point inside the body grown so far?</summary>
        public bool RevealedAt(float x, float z) => !Terr.On || Terr.GroundAt(x, z) >= Territory.Hi;

        /// <summary>Is the region being built by its residents now (in the womb, inhabited, not yet mature)?</summary>
        public bool Constructing(int region) => gest && region >= 0 && region < L.Stage.Length && !L.Regions[region].IsTrunk && L.Stage[region] >= 1f && L.Stage[region] < Mature;

        static int DesignOf(World w, int type)
        {
            var b = w.Reg.TypeBudgets;
            if (!b.TryGetValue(type, out var tb)) return 0;
            int n = 0; var pl = tb.Place;
            for (int i = 0; i + 1 < pl.Length; i += 2) n += pl[i + 1];
            return n;
        }

        /// <summary>The overview's frame while the body grows: the ground grown so far with a margin, never smaller than a small
        /// patch round its centre. Null once the territory is off.</summary>
        public Rect? Frame()
        {
            if (!Terr.On) return null;
            var b = Terr.ShownBounds;
            if (b.width <= 0f && b.height <= 0f) return null;
            const float minHalf = 10f, margin = 7f;
            float hw = Mathf.Max(b.width * 0.5f + margin, minHalf), hh = Mathf.Max(b.height * 0.5f + margin, minHalf);
            return new Rect(b.center.x - hw, b.center.y - hh, 2f * hw, 2f * hh);
        }
    }

    /// <summary>U2: what each kind of creature is shown doing while its organ is being built (cosmetic labour), and the material
    /// it carries into it. Gesture = the creature's own action animation (ActKind), material = a particle of the V7 vocabulary.</summary>
    public static class Labour
    {
        public const byte SiteNear = 0, SiteChannel = 1, SiteCentre = 2, SiteBranch = 3;
        public struct Row
        {
            public string Type, Label; public ActKind Act; public byte Particle, Site; public Vector4 Color; public float Size;
        }
        static Row R(string type, string label, ActKind act, byte particle, byte site, float r, float g, float b, float a = 1f, float size = 0.1f) =>
            new Row { Type = type, Label = label, Act = act, Particle = particle, Site = site, Color = new Vector4(r, g, b, a), Size = size };

        public static readonly Row[] Rows =
        {
            R(null, "shaping new tissue", ActKind.Synthesise, ParticleVocab.Droplet, SiteNear, 1f, 0.82f, 0.78f, 0.9f),
            R("Fibroblast", "weaving and secreting fibres", ActKind.Synthesise, ParticleVocab.Beads, SiteNear, 1f, 0.93f, 0.8f, 1.1f, 0.09f),
            R("VesselLining", "laying a living channel wall", ActKind.Synthesise, ParticleVocab.Droplet, SiteChannel, 1f, 0.25f, 0.25f, 1.1f),
            R("HeartMuscle", "gathering into the contracting knot", ActKind.Move, ParticleVocab.Droplet, SiteCentre, 0.95f, 0.12f, 0.15f, 1.2f, 0.12f),
            R("Neuron", "putting out branching connections", ActKind.Connect, ParticleVocab.Spark, SiteBranch, 0.75f, 0.55f, 1f, 1.3f, 0.11f),
            R("Glia", "wrapping the young connections", ActKind.Synthesise, ParticleVocab.Beads, SiteNear, 0.85f, 0.75f, 1f, 1f, 0.08f),
            R("FatCell", "piling up stores", ActKind.Store, ParticleVocab.Amber, SiteCentre, 1f, 0.72f, 0.25f, 1f, 0.12f),
            R("Alveolar", "opening porous breathing sacs", ActKind.Transport, ParticleVocab.Bubble, SiteNear, 0.55f, 0.75f, 1f, 1.2f, 0.12f),
            R("GutLining", "folding the gut wall", ActKind.Synthesise, ParticleVocab.Globule, SiteCentre, 0.95f, 0.72f, 0.35f, 1f),
            R("LiverCell", "raising nodules", ActKind.Synthesise, ParticleVocab.Globule, SiteNear, 0.8f, 0.5f, 0.25f, 1f),
            R("KidneyTubule", "coiling filter tubules", ActKind.Transport, ParticleVocab.Glow, SiteNear, 0.6f, 0.75f, 1f, -0.8f, 0.12f),
            R("Skin", "layering the skin", ActKind.Synthesise, ParticleVocab.Beads, SiteNear, 1f, 0.75f, 0.7f, 1f, 0.09f),
            R("BetaCell", "budding lobules", ActKind.Synthesise, ParticleVocab.Globule, SiteNear, 1f, 0.9f, 0.45f, 1f),
            R("SkeletalMuscle", "spinning muscle bundles", ActKind.Move, ParticleVocab.Beads, SiteNear, 0.95f, 0.3f, 0.3f, 1f, 0.1f),
            R("Lymphocyte", "knotting a node", ActKind.Synthesise, ParticleVocab.Droplet, SiteCentre, 0.55f, 0.7f, 1f, 1f),
            R("BloodStem", "raising the marrow nest", ActKind.Synthesise, ParticleVocab.Droplet, SiteCentre, 1f, 0.92f, 0.82f, 1f),
            R("Progenitor", "raising the marrow nest", ActKind.Synthesise, ParticleVocab.Droplet, SiteCentre, 1f, 0.92f, 0.82f, 1f),
            R("Trophoblast", "spreading the nourishing villi", ActKind.Absorb, ParticleVocab.Droplet, SiteNear, 1f, 0.6f, 0.45f, 1.1f),
        };

        public static Row Of(byte i) => Rows[i < Rows.Length ? i : 0];

        public static byte IndexOf(string typeName)
        {
            if (typeName != null) for (int i = 1; i < Rows.Length; i++) if (Rows[i].Type == typeName) return (byte)i;
            return 0;
        }

        /// <summary>Kernel actions that also lay building material while the creature's organ is under construction.</summary>
        public static bool Builds(ActKind k) => k == ActKind.Synthesise || k == ActKind.Repair || k == ActKind.Store || k == ActKind.Connect || k == ActKind.Move || k == ActKind.Divide;
    }
}
