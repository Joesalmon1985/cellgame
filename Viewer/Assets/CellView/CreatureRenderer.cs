using System;
using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace CellView
{
    public partial struct CreatureLook
    {
        /// <summary>Mood face, posture, need gesture, pallor and eye glow from a wellbeing judgement (Wellbeing.Judge over kernel
        /// values) and the cell's damage (World.CDamage). energy = ATP reserve 0..1 (World.Inv[ATP]), glowI = organ glow level.</summary>
        public static void SetMood(ref CreatureLook L, in WellbeingResult wb, int damage, float energy, float glowI, Color gc)
        {
            L.Wb = wb;
            // pallor: CDamage against Budget.DamageMax, plus paling when a need is past critical (wellbeing below 0)
            float dmg = damage / (float)Budget.DamageMax;
            L.P0.z = Mathf.Clamp01(dmg * 2.5f + Mathf.Max(0f, -wb.Wellbeing) * 0.6f);
            Need worst = wb.Worst; float sev = Mathf.Clamp01((0.5f - wb.WorstComfort) / 1.2f);
            float dmgSev = Mathf.Clamp01(damage / 400f);
            if (dmgSev > sev) { worst = Need.Integrity; sev = dmgSev; }     // damage shows as wincing and limping
            if (sev <= 0f) worst = Need.None;
            float m = wb.Wellbeing, U = Wellbeing.UneasyBelow;
            float slump = Mathf.Clamp01(-m * 0.8f + (m < U ? (U - Mathf.Max(m, 0f)) * 0.8f : 0f) + dmg * 1.5f + (worst == Need.Energy ? sev * 0.5f : 0f));
            L.NeedP = new Vector4((float)worst, sev, slump, 0f);
            float corner = m >= U ? 0.2f + 0.6f * (m - U) / (1f - U) : -Mathf.Clamp01((U - m) / 1.0f);
            float browLift = m >= U ? 0.4f : -0.2f;
            float browInner = m >= U ? 0f : Mathf.Clamp01((U - m) * 1.5f);
            if (worst == Need.Integrity || worst == Need.Waste) browInner = -sev;               // wince / queasy furrow
            float lid = m >= U ? -0.2f : Mathf.Clamp01((U - m) * 0.9f);
            if (worst == Need.Energy) lid = Mathf.Max(lid, 0.3f + 0.6f * sev);                   // heavy, drooping lids
            if (worst == Need.Integrity) lid = Mathf.Max(lid, 0.45f * sev);                      // squint
            L.Face = new Vector4(browLift, browInner, lid, corner);
            // eyes glow with the ATP reserve, dimmer when the energy need is the worst
            float eyes = 0.25f + 0.75f * energy - (worst == Need.Energy ? 0.3f * sev : 0f);
            if (worst == Need.Energy) glowI *= 1f - 0.6f * sev;
            L.Glow = new Vector4(gc.r * glowI, gc.g * glowI, gc.b * glowI, Mathf.Max(0.08f, eyes));
        }
    }

    /// <summary>Overlay colour mode hook (for Agent D's lineage, gene, age ... overlays). When set and Enabled, the renderer asks
    /// it for every living creature's colour: rgb = colour, a = strength (0 = natural skin, 1 = fully overlaid skin).
    /// Must not allocate; it is called once per creature per frame.</summary>
    public interface ICreatureOverlay
    {
        bool Enabled { get; }
        Vector4 ColorFor(World w, int slot);
    }

    /// <summary>Per-instance shader parameters of one creature (see CellViewCreature.shader).</summary>
    public partial struct CreatureLook
    {
        public Vector4 Overlay, P0, P1, P2, Face, NeedP, Glow, P3, P4;
        public float Scale;        // juvenile size x grow-in x morph (multiplies the type's size)
        public WellbeingResult Wb;

        /// <summary>Sac inflation 0..1 from a cell's O2 (World.Inv[O2]) against its O2 volume (TypeBudget.VolO2) at the design fill:
        /// full (1) at 1.2 x and flat below 0.45 x the designed starting O2 (TypeBudget.Start O2), or 60 x VolO2 when no start amount is given.</summary>
        public static float SacInflation(int o2, int o2Design, int volO2)
        {
            float full = o2Design > 0 ? o2Design : (volO2 > 0 ? volO2 * 60f : 360f);
            return Mathf.Clamp01((o2 / full - 0.45f) / 0.75f);   // empty below 45% of the design fill, full at 120%
        }

        /// <summary>Kernel state to anatomy (C3) and mood (owner tweak). Each mapping names the kernel field it reads.</summary>
        public static CreatureLook FromKernel(World w, int s, AnatomyRow row, in NeedLevels lv, TypeDef td)
        {
            var L = new CreatureLook();
            int b = s * World.CS;
            var B = td != null ? td.B : null;
            // World.Inv, BodyPermille, PoolSig[Damage], CDamage (see Wellbeing.Read); the irreversible wear (World.WearOf) is old age,
            // not injury, so it is taken out of the damage here and shown by AgeLook instead
            Wellbeing.Read(w, s, out var nv);
            int wear = w.WearOf(s), injury = Mathf.Max(0, nv.Damage - wear);
            nv.Damage = injury;
            var wb = Wellbeing.Judge(nv, lv);
            L.Wb = wb;

            // energy reserve 0..1: World.Inv[ATP] against the type's design ATP (TypeBudget.Start); light cells carry none (cosmetic 0.6)
            float energy = lv.AtpNorm > 0 ? Mathf.Clamp01(w.Inv[b + S.ATP] / (float)lv.AtpNorm) : 0.6f;
            float inflate = 0.45f, swell = 0f, glowI = 0.35f * energy;
            switch (row.Glow)
            {
                case GlowSource.Sacs:
                case GlowSource.Frills:
                    // sacs / frills: World.Inv[O2] against the type's O2 volume (TypeBudget.VolO2) at the design fill (Start O2 / VolO2)
                    inflate = SacInflation(w.Inv[b + S.O2], lv.O2Norm, B != null ? B.VolO2 : 0);
                    glowI = 0.05f + 0.85f * inflate * inflate;
                    break;
                case GlowSource.Organ:
                    if (row.Type == "LiverCell")
                    {
                        // liver organ: World.Inv[Glycogen] against the design store (TypeBudget.Start Glycogen)
                        float g0 = Mathf.Max(1, NeedLevels.Start(B, S.Glycogen));
                        float g = w.Inv[b + S.Glycogen] / g0;
                        glowI = 0.15f + 1.0f * Mathf.Clamp01(g); swell = Mathf.Clamp(g - 1f, -0.6f, 0.6f);
                    }
                    else if (row.Type == "KidneyTubule")
                    {
                        // sifting bladder: World.Inv[Urea] against the type's urea critical level (TypeBudget.UreaCrit)
                        float u = lv.UreaCrit > 0 ? w.Inv[b + S.Urea] / (float)lv.UreaCrit : 0f;
                        inflate = Mathf.Clamp01(0.3f + u); glowI = 0.2f + 0.9f * Mathf.Clamp01(u);
                    }
                    else glowI = 0.2f + 0.8f * energy;   // heart drum, phagocyte: World.Inv[ATP]
                    break;
                case GlowSource.Tendrils: glowI = 0.2f + 0.9f * energy; break;              // World.Inv[ATP]
                case GlowSource.Pods: glowI = 0.15f + 0.8f * energy; break;                 // World.Inv[ATP]
                case GlowSource.Feelers:
                    // feelers: World.Inv[Glucose] + Inv[AminoAcid] held after absorbing, against the design amounts (Start), else ATP
                    float f0 = NeedLevels.Start(B, S.Glucose) + NeedLevels.Start(B, S.AminoAcid);
                    float f = f0 > 0 ? (w.Inv[b + S.Glucose] + w.Inv[b + S.AminoAcid]) / f0 : energy;
                    glowI = 0.15f + 0.8f * Mathf.Clamp01(f);
                    break;
            }
            if (row.Type == "FatCell")
            {
                // fat cell swells with World.Inv[StoredFat] against its design store (TypeBudget.Start StoredFat)
                float f0 = Mathf.Max(1, NeedLevels.Start(B, S.StoredFat));
                swell = Mathf.Clamp(w.Inv[b + S.StoredFat] / f0 - 1f, -0.7f, 0.8f);
            }
            if (row.Type == "GutLining")
            {
                // D: a gut cell that keeps what it absorbs grows plump: World.Inv[Glucose + AminoAcid + FattyAcid] against the design
                // amounts (TypeBudget.Start); a generous exporter stays lean
                float k0 = NeedLevels.Start(B, S.Glucose) + NeedLevels.Start(B, S.AminoAcid) + NeedLevels.Start(B, S.FattyAcid);
                if (k0 > 0f) swell = Mathf.Clamp((w.Inv[b + S.Glucose] + w.Inv[b + S.AminoAcid] + w.Inv[b + S.FattyAcid]) / k0 - 1f, -0.5f, 0.9f);
            }
            L.P0 = new Vector4(inflate, swell, 0f, 0f);
            SetMood(ref L, wb, injury, energy, glowI, row.GlowCol);   // World.CDamage less wear; wb from Wellbeing.Read
            // size (L3) is set by the renderer from World.BodyPermille (CreaturePopulation.BodyScale), not from age
            L.Scale = 1f;
            return L;
        }
    }

    /// <summary>Instanced drawing of the creatures: one baked mesh per cell type and level of detail (CreatureKit), one shared
    /// material, per-instance parameter vectors, batches of at most 1023 per (type, LOD). Buffers grow only when a group needs
    /// more batches than ever before; a steady frame does not allocate. Drawing only; it never steps or changes the simulation.</summary>
    public sealed class CreatureRenderer : IDisposable
    {
        public const int BatchSize = 1023;
        public const int PropCount = 9;
        static readonly int[] PropIds =
        {
            Shader.PropertyToID("_Overlay"), Shader.PropertyToID("_P0"), Shader.PropertyToID("_P1"), Shader.PropertyToID("_P2"),
            Shader.PropertyToID("_Face"), Shader.PropertyToID("_Need"), Shader.PropertyToID("_Glow"), Shader.PropertyToID("_P3"), Shader.PropertyToID("_P4"),
        };
        static readonly int MoteColorId = Shader.PropertyToID("_MoteColor");

        sealed class Batch
        {
            public readonly Matrix4x4[] M = new Matrix4x4[BatchSize];
            public readonly Vector4[][] V = new Vector4[PropCount][];
            public readonly MaterialPropertyBlock Mpb = new MaterialPropertyBlock();
            public int Count;
            public Batch() { for (int k = 0; k < PropCount; k++) V[k] = new Vector4[BatchSize]; }
        }

        World W;
        public readonly Material Mat;
        public readonly Mesh[] Meshes;              // [type * 2 + lod], lod 0 near, 1 far
        public readonly AnatomyRow[] Rows;          // by type id
        public readonly CreatureKit.Info[] Infos;   // by type id (unit size)
        readonly NeedLevels[] levels;               // by type id
        readonly List<Batch>[] groups;
        readonly int[] used;

        /// <summary>Camera distance beyond which the cheap far mesh is drawn.</summary>
        public float LodDistance = 55f;
        /// <summary>F: skip creatures outside the view (Fill with a view direction). Counts of the last fill: culled, far-detail (no face).</summary>
        public bool CullOffscreen = true;
        /// <summary>V7: draw need symbols (thought bubbles) at all (a view option; the game UI may turn them off).</summary>
        public bool ShowNeedSymbols = true;
        public int Culled, FaceSkipped;
        /// <summary>World size of a Size-1 creature relative to the kit's unit (cosmetic: readable against the landscape).</summary>
        public float CreatureScale = 1.4f;
        /// <summary>Embryo growth size boost (EmbryoGrowth.Boost: 1 / body size during gestation, else 1).</summary>
        public float Boost = 1f;
        public int SelectedSlot = -1;
        /// <summary>U3 first person: the creature whose eyes the camera uses (not drawn), and the uid of its remains (not drawn).</summary>
        public int HiddenSlot = -1; public long HiddenUid = -1;
        /// <summary>U3: creatures with their centre within this distance of the eye are not drawn (0 = off; first person only).</summary>
        public float ClearRadius;
        public ICreatureOverlay Overlay;

        public int InstancesDrawn { get; private set; }     // living creatures (equals World.Live)
        public int CorpsesDrawn { get; private set; }
        public int BatchesUsed { get; private set; }
        public int FarDrawn { get; private set; }
        public int MorphDrawn { get; private set; }     // differentiation cross-blends drawn at the last fill
        public int EffectsDrawn { get; private set; }   // activity particles drawn at the last fill
        public readonly int[] MoodCounts = new int[3];
        public readonly int[] WorstNeedCounts = new int[7];
        public readonly int[] ActCounts = new int[16];   // running action animations by ActKind at the last fill

        public CreatureRenderer(World w)
        {
            W = w;
            Mat = Looks.MakeMaterial("CellView/Creature", "CellView creature");
            Mat.enableInstancing = true;
            var types = w.Reg.TypeById;
            int nt = types.Length;
            Meshes = new Mesh[nt * 2]; Rows = new AnatomyRow[nt]; Infos = new CreatureKit.Info[nt]; levels = new NeedLevels[nt];
            groups = new List<Batch>[nt * 2]; used = new int[nt * 2];
            for (int t = 0; t < nt; t++)
            {
                var row = AnatomyTable.Get(types[t] != null ? types[t].Name : null);
                Rows[t] = row;
                if (types[t] == null) continue;
                Meshes[t * 2] = CreatureKit.Build(row, false, out Infos[t]);
                Meshes[t * 2 + 1] = CreatureKit.Build(row, true, out _);
                levels[t] = types[t].B != null ? NeedLevels.Of(types[t].B) : default;
            }
            for (int g = 0; g < groups.Length; g++) groups[g] = new List<Batch>();
        }

        /// <summary>Points the renderer at a rebuilt world of the same registry (restart): meshes and levels depend only on the types.</summary>
        public void Rebind(World w) { W = w; SelectedSlot = -1; HiddenSlot = -1; HiddenUid = -1; }

        public NeedLevels LevelsOf(int type) => type >= 0 && type < levels.Length ? levels[type] : default;
        public float HeightOf(int type) => (type >= 0 && type < Rows.Length ? Infos[type].Height * Rows[type].Size : 1f) * CreatureScale * Boost;

        // ---- frame assembly ----
        public void BeginFrame()
        {
            for (int g = 0; g < groups.Length; g++) { used[g] = 0; var l = groups[g]; for (int i = 0; i < l.Count; i++) l[i].Count = 0; }
            InstancesDrawn = 0; CorpsesDrawn = 0; FarDrawn = 0; MotesDrawn = 0; MorphDrawn = 0; EffectsDrawn = 0; Fx.Reset(); Array.Clear(SymbolCounts, 0, SymbolCounts.Length);
            Array.Clear(MoodCounts, 0, 3); Array.Clear(WorstNeedCounts, 0, 7); Array.Clear(ActCounts, 0, ActCounts.Length);
        }

        /// <summary>Adds one instance (also used by the capture line-up sheets).</summary>
        public void Add(int type, int lod, in Matrix4x4 m, in CreatureLook look)
        {
            if (type < 0 || type >= Rows.Length || Meshes[type * 2] == null) return;
            int g = type * 2 + lod;
            var list = groups[g];
            Batch bt;
            if (used[g] == 0 || list[used[g] - 1].Count == BatchSize)
            {
                if (used[g] == list.Count) list.Add(new Batch());   // grows only past the largest frame so far
                bt = list[used[g]++];
            }
            else bt = list[used[g] - 1];
            int k = bt.Count++;
            bt.M[k] = m;
            bt.V[0][k] = look.Overlay; bt.V[1][k] = look.P0; bt.V[2][k] = look.P1; bt.V[3][k] = look.P2;
            bt.V[4][k] = look.Face; bt.V[5][k] = look.NeedP; bt.V[6][k] = look.Glow; bt.V[7][k] = look.P3; bt.V[8][k] = look.P4;
            if (lod == 1) FarDrawn++;
        }

        public void EndFrame()
        {
            int n = 0;
            for (int g = 0; g < groups.Length; g++)
                for (int i = 0; i < used[g]; i++)
                {
                    var bt = groups[g][i];
                    for (int k = 0; k < PropCount; k++) bt.Mpb.SetVectorArray(PropIds[k], bt.V[k]);
                    n++;
                }
            BatchesUsed = n;
        }

        /// <summary>Fills the instance buffers from the population (one instance per living creature, plus fading corpses).
        /// eye = camera position for the level of detail.</summary>
        public void Fill(CreaturePopulation p, Vector3 eye) => Fill(p, eye, Vector3.zero, 0f);

        /// <summary>As <see cref="Fill(CreaturePopulation, Vector3)"/>, culling creatures outside the view cone round `forward`
        /// (unit vector) with half-angle `fovDeg` x 1.25 widened for a 16:9 screen; fovDeg 0 = no culling.</summary>
        public void Fill(CreaturePopulation p, Vector3 eye, Vector3 forward, float fovDeg)
        {
            BeginFrame();
            Culled = 0; FaceSkipped = 0;
            bool cull = CullOffscreen && fovDeg > 0f && forward.sqrMagnitude > 0.5f;
            var fwd = forward;
            // horizontal half-angle of a 16:9 view is about atan(tan(v/2) x 1.78); use the diagonal plus a margin for body size
            float half = Mathf.Atan(Mathf.Tan(fovDeg * 0.5f * Mathf.Deg2Rad) * 2.1f) + 0.12f;
            float cosCone = Mathf.Cos(Mathf.Min(half, 1.5f));
            p.Eye = eye;
            var w = W; var types = w.Reg.TypeById;
            float lod2 = LodDistance * LodDistance;
            bool overlay = Overlay != null && Overlay.Enabled;
            var pattern = overlay ? Overlay as ICreaturePattern : null;
            int living = 0;
            symCount = 0;
            int possessed = w.PossessedCell;
            for (int s = 0; s < p.Cap; s++)
            {
                if (p.Active[s] == 0) continue;
                if (s == HiddenSlot) { living++; continue; }   // U3: the first-person creature's own body
                int t = p.SlotType[s];
                if (t < 0 || t >= Rows.Length || types[t] == null) continue;
                var row = Rows[t];
                // F: off-screen creatures (outside a generous view cone, beyond a few units) skip all look, matrix and parameter work
                var pos0 = p.Pos[s];
                float ex = pos0.x - eye.x, ey = pos0.y - eye.y, ez = pos0.z - eye.z, ed2 = ex * ex + ey * ey + ez * ez;
                if (ed2 < ClearRadius * ClearRadius) { living++; continue; }   // U3: bodies round the first-person eye
                if (cull && ed2 > 100f &&(ex * fwd.x + ey * fwd.y + ez * fwd.z) < cosCone * Mathf.Sqrt(ed2)) { living++; Culled++; continue; }
                bool far = ed2 > lod2;
                var look = CreatureLook.FromKernel(w, s, row, levels[t], types[t]);
                int wear = w.WearOf(s);
                AgeLook.Apply(wear, ref look);      // V7: old age (World.WearOf): greyer, stooped, slower, dimmer
                if (ShowNeedSymbols && symCount < NeedSymbols.MaxShown && ed2 <= NeedSymbols.NearRange * NeedSymbols.NearRange && s != SelectedSlot && s != possessed) AddNeedSymbol(p, s, t, ed2, levels[t], types[t]);
                MoodCounts[(int)look.Wb.Mood]++; WorstNeedCounts[look.Wb.WorstComfort < 1f ? (int)look.Wb.Worst : 0]++;
                // action and gait (Observer.LastFn / events via CreaturePopulation)
                float prog = p.ActProgress(s);
                ActKind act = prog >= 0f ? p.Act[s] : ActKind.None;
                ActCounts[(int)act]++;
                float moving = Mathf.Clamp01(p.Speed[s] / 2.5f);
                look.P0.w = p.Phase[s];
                look.P1 = new Vector4((float)act, prog, moving, s == SelectedSlot ? 1f : 0f);
                float flash = 0f;
                if (act == ActKind.Signal || act == ActKind.Connect) flash = Mathf.Sin(prog * Mathf.PI) * 0.9f;
                if (act == ActKind.Shrug) { look.Glow.x *= 0.4f; look.Glow.y *= 0.4f; look.Glow.z *= 0.4f; look.Glow.w *= 0.6f; }   // skipped specialist work: dim
                // satisfied: a creature that has just absorbed and is content shows a brief pleased face (Observer.LastFn = Absorb)
                if (far) { look.Face = Vector4.zero; FaceSkipped++; }   // F: far detail: no face animation (the far mesh has no face)
                else if (act == ActKind.Absorb && prog > 0.5f && look.Wb.Mood == Mood.Content)
                {
                    float sat = Mathf.Sin((prog - 0.5f) * 2f * Mathf.PI * 0.5f);
                    look.NeedP.w = sat; look.Face.w = Mathf.Max(look.Face.w, sat); look.Face.z = Mathf.Lerp(look.Face.z, 0.55f, sat);
                }
                // L3: size from real body material (World.BodyPermille via CreaturePopulation.BodyScale) x the birth bud / grow-in
                float scale = p.BodyScale[s] * p.Grow[s];
                if (scale <= 0.001f) { living++; continue; }      // a daughter waiting for her turn in the litter (not yet budded)
                int drawType = t;
                float newDissolve = 0f; int oldType = -1; float oldDissolve = 0f;
                if (act == ActKind.Differentiate && p.MorphFrom[s] >= 0 && p.MorphFrom[s] < Rows.Length && types[p.MorphFrom[s]] != null)
                {
                    // L2 morph keeping identity: the old body dissolves away while the new one forms through it (cross-blend of the
                    // two meshes, same position, facing, face and colour inputs), with a flash at the middle (Differentiation event)
                    float u = Mathf.SmoothStep(0f, 1f, prog);
                    oldType = p.MorphFrom[s]; oldDissolve = u; newDissolve = 1f - u;
                    flash = Mathf.Max(flash, 1f - Mathf.Abs(prog - 0.5f) * 2f);
                    MorphDrawn++;
                }
                // gait by medium: in fluid every creature paddles or drifts; a swimmer out of the fluid crawls; fixed ones stay fixed
                var gait = row.Gait;
                if (p.Swimming[s] != 0) { if (gait != Gait.Anchored && gait != Gait.Cling) gait = Gait.Swim; }
                else if (gait == Gait.Swim) gait = Gait.Crawl;
                look.P2 = new Vector4((float)gait, newDissolve, flash, 0f);
                // brood (D): daughters produced since observation began (Observer.Children), shown as a warm belly glow
                float brood = Mathf.Clamp01(p.ChildrenOf(s) / 6f);
                look.P3 = new Vector4(p.GaitPhase[s], p.DissolveAmount(s), 0f, brood);
                look.P4 = new Vector4(p.WorkStrength(s), p.BudDir[s].x, p.BudDir[s].y, p.Generous[s]);   // w: CreaturePopulation.Generous (-1 none)
                if (overlay) look.Overlay = Overlay.ColorFor(w, s);
                if (pattern != null) look.P2.w = pattern.PatternFor(w, s);   // lineage skin pattern (World.CLineage)
                float sz = Rows[drawType].Size * scale * CreatureScale * Boost;
                var pos = p.Pos[s];
                var rot = Quaternion.Euler(p.Pitch[s], p.Yaw[s], 0f);
                var m = Matrix4x4.TRS(pos, rot, new Vector3(sz, sz, sz));
                if (p.DisStart[s] >= 0f) AddMotes(p, s, row);
                int lod = far ? 1 : 0;
                Add(drawType, lod, m, look);
                if (oldType >= 0)
                {
                    var ol = look; ol.P2.y = oldDissolve;
                    float so = Rows[oldType].Size * scale * CreatureScale * Boost;
                    Add(oldType, lod, Matrix4x4.TRS(pos, rot, new Vector3(so, so, so)), ol);
                }
                living++;
            }
            InstancesDrawn = living;
            // corpses: collapse, pale, sink into the tissue and dissolve
            var dead = new CreatureLook();
            for (int i = 0; i < p.Corpses.Length; i++)
            {
                ref var c = ref p.Corpses[i];
                if (!c.Used) continue;
                float secs = c.Seconds > 0f ? c.Seconds : p.CorpseSeconds;
                float age = (p.Time - c.Start) / secs;
                if (age >= 1f || age < 0f) { c.Used = false; continue; }
                if (c.Type < 0 || c.Type >= Rows.Length || types[c.Type] == null || (HiddenUid >= 0 && c.Uid == HiddenUid)) continue;
                var row = Rows[c.Type];
                DeathLook(c.Cause, c.Plug, age, (float)row.Gait, ref dead, out float sink, out float roll);
                float sz = row.Size * Mathf.Max(0.3f, c.Scale) * CreatureScale * Boost;
                var pos = c.Pos; pos.y -= sink * sz;
                var sc = c.Plug ? new Vector3(sz * 1.25f, sz * 0.4f, sz * 1.25f) : new Vector3(sz, sz, sz);
                Add(c.Type, 0, Matrix4x4.TRS(pos, Quaternion.Euler(0f, c.Yaw, roll), sc), dead);
                CorpsesDrawn++;
            }
            // V7 effects, in priority order (all share one cap): possession halo, need symbols of the selected and possessed creature,
            // the ordinary near bubbles, divine bursts, then the creatures' activity particles
            Fx.Cap = FxCap;
            MiracleFx.Tick(p.Time);
            if (possessed >= 0 && possessed < p.Cap && p.Active[possessed] != 0) { DrawHalo(p, possessed, eye); if (ShowNeedSymbols) AddNeedSymbol(p, possessed, p.SlotType[possessed], (p.Pos[possessed] - eye).sqrMagnitude, LevelsOf(p.SlotType[possessed]), types[p.SlotType[possessed]], true); }
            if (ShowNeedSymbols && SelectedSlot >= 0 && SelectedSlot < p.Cap && p.Active[SelectedSlot] != 0 && SelectedSlot != possessed) { int st = p.SlotType[SelectedSlot]; AddNeedSymbol(p, SelectedSlot, st, (p.Pos[SelectedSlot] - eye).sqrMagnitude, LevelsOf(st), types[st], true); }
            FlushSymbols(p, eye);
            AddEffects(MiracleFx.Pool, p.Time, Fx, eye, MiracleFx.DrawRange);
            AddEffects(p.Fx, p.Time, Fx, eye, p.FxRange);
            EffectsDrawn = Fx.Count;
            EndFrame();
        }

        /// <summary>Death sequence by the kernel's cause (Death event A = Cause; L4). Remains are lifeless: no face animation (the
        /// shader freezes idle motion for kind Death), desaturated, then they sink and dissolve into the tissue. age 0..1 over
        /// the remains' time. Returns the shader parameters, how far the body sinks (body heights) and a roll (degrees).</summary>
        public static void DeathLook(int cause, bool plug, float age, float gait, ref CreatureLook dead, out float sink, out float roll)
        {
            // collapse speed by cause: ageing sits down slowly, injury and removal are abrupt
            float speed;
            switch ((Cause)cause)
            {
                case Cause.Age: speed = 1.4f; break;
                case Cause.Nutrition: case Cause.Hydration: speed = 1.8f; break;
                case Cause.Integrity: case Cause.Injury: case Cause.Removed: speed = 4f; break;
                default: speed = 2.5f; break;
            }
            float collapse = Mathf.Clamp01(age * speed);
            float pallor = (Cause)cause == Cause.Age ? Mathf.Clamp01(0.55f + age) : Mathf.Clamp01(0.35f + age * 0.9f);
            dead.P0 = new Vector4(0f, 0f, pallor, 0f);
            dead.P1 = new Vector4((float)ActKind.Death, collapse, 0f, 0f);
            float dissolveFrom = plug ? 0.8f : 0.45f;
            dead.P2 = new Vector4(gait, Mathf.Clamp01((age - dissolveFrom) / (1f - dissolveFrom)), 0f, 0f);
            dead.P3 = new Vector4(0f, 0f, cause, plug ? 1f : 0f);
            dead.Face = new Vector4(-0.3f, 0f, 1f, -0.6f);
            dead.NeedP = new Vector4(0f, 0f, 1f, 0f);
            dead.Glow = Vector4.zero;
            dead.P4 = Vector4.zero;
            sink = plug ? 0f : Mathf.Clamp01((age - 0.35f) / 0.65f) * 0.35f;
            roll = (Cause)cause == Cause.Oxygen ? -80f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age * 3f)) : 0f;   // falls over
        }

        // ---- activity particles (V6 A2, V7 vocabulary) ----
        /// <summary>The frame's particle instances (activity, divine bursts, halo, need symbols).</summary>
        public readonly FxBuffer Fx = new FxBuffer();

        static void AddEffects(Effects fx, float now, FxBuffer buf, Vector3 eye, float range)
        {
            float r2 = range * range;
            for (int i = 0; i < Effects.Cap && !buf.Full; i++)
            {
                float d = fx.Dur[i];
                if (d <= 0f) continue;
                float u = (now - fx.Start[i]) / d;
                if (u < 0f) continue;
                if (u >= 1f) { fx.Dur[i] = 0f; continue; }
                float e = Mathf.SmoothStep(0f, 1f, u);
                var a = fx.From[i]; var b = fx.To[i];
                var pos = Vector3.Lerp(a, b, e) + Vector3.up * (fx.Arc[i] * Mathf.Sin(u * Mathf.PI));
                byte kind = fx.Kind[i];
                if (kind == ParticleVocab.Droplet) pos += new Vector3(Mathf.Sin(now * 5f + i), 0f, Mathf.Cos(now * 4.3f + i)) * 0.06f;   // droplets wobble
                if ((pos - eye).sqrMagnitude > r2) continue;
                float fade = Mathf.Min(1f, Mathf.Min(u * 6f, (1f - u) * 5f));
                float sz = fx.Size[i] * (0.6f + 0.4f * fade);
                var c = fx.Col[i]; c.w *= fade;
                var dir = b - a;
                ParticleVocab.Shape(kind, i, now, u, sz, dir, ref pos, out var rot, out var scale, ref c);
                if (kind == ParticleVocab.Beads)
                {
                    // amino acids: three beads linked along the flight
                    var along = dir.sqrMagnitude > 1e-6f ? dir.normalized : Vector3.forward;
                    for (int m = -1; m <= 1; m++)
                        buf.Add(pos + along * (m * sz * 1.7f) + Vector3.up * (m * m * -0.03f), rot, scale * 0.72f, c);
                }
                else buf.Add(pos, rot, scale, c);
            }
        }

        // ---- need symbols and the possession halo (V7) ----
        int symCount;
        readonly int[] symSlot = new int[NeedSymbols.MaxShown + 4];
        readonly NeedSym[] symKind = new NeedSym[NeedSymbols.MaxShown + 4];
        readonly float[] symSev = new float[NeedSymbols.MaxShown + 4];
        readonly float[] symDist = new float[NeedSymbols.MaxShown + 4];
        public int NeedSymbolsShown => symCount;
        public readonly int[] SymbolCounts = new int[7];

        /// <summary>Picks the need symbol of one creature from its kernel state and queues it for drawing (bounded: forced = the
        /// selected and the possessed creature, which always show theirs).</summary>
        void AddNeedSymbol(CreaturePopulation p, int s, int t, float dist2, in NeedLevels lv, TypeDef td, bool forced = false)
        {
            if (symCount >= symSlot.Length) return;
            var inp = NeedSymbols.Read(W, s, lv, td);
            var sym = NeedSymbols.Pick(inp, out float sev);
            if (sym == NeedSym.None) return;
            symSlot[symCount] = s; symKind[symCount] = sym; symSev[symCount] = sev; symDist[symCount] = Mathf.Sqrt(dist2); symCount++;
            SymbolCounts[(int)sym]++;
        }

        void FlushSymbols(CreaturePopulation p, Vector3 eye)
        {
            for (int k = 0; k < symCount; k++)
            {
                int s = symSlot[k];
                var pos = p.Pos[s];
                float h = HeightOf(p.SlotType[s]) * Mathf.Max(p.Grow[s], 0.4f);
                float u = 0.3f * Mathf.Clamp(symDist[k] / 9f, 1f, 3f);
                float bob = 0.12f * Mathf.Sin(p.Time * 2f + s);
                var at = pos + Vector3.up * (h + 1.05f * u + bob);
                var toEye = eye - at; toEye = toEye.sqrMagnitude > 1e-6f ? toEye.normalized : Vector3.back;
                var right = Vector3.Cross(Vector3.up, toEye); right = right.sqrMagnitude > 1e-6f ? right.normalized : Vector3.right;
                var up = Vector3.Cross(toEye, right);
                // the bubble's tail: two small bubbles rising from the head
                Fx.Add(pos + Vector3.up * (h * 1.02f + 0.22f * u), Quaternion.identity, Vector3.one * (0.2f * u), new Vector4(0.85f, 0.92f, 1f, -0.5f));
                Fx.Add(pos + Vector3.up * (h * 1.02f + 0.55f * u), Quaternion.identity, Vector3.one * (0.34f * u), new Vector4(0.85f, 0.92f, 1f, -0.5f));
                NeedSymbols.Draw(Fx, symKind[k], symSev[k], at, right, up, toEye, u, p.Time);
            }
        }

        /// <summary>A soft halo round the possessed creature (World.PossessedCell): a faint translucent ring on the ground and a
        /// ring of gold-white motes turning slowly round it, breathing in and out.</summary>
        void DrawHalo(CreaturePopulation p, int s, Vector3 eye)
        {
            var c = p.Pos[s];
            float h = HeightOf(p.SlotType[s]) * Mathf.Max(p.Grow[s], 0.4f);
            float far = Mathf.Clamp((c - eye).magnitude / 14f, 1f, 4f);
            float r = (0.55f * h + 0.4f) * (1f + 0.06f * Mathf.Sin(p.Time * 2.2f));
            float t = p.Time;
            Fx.Add(c + Vector3.up * 0.08f, Quaternion.identity, new Vector3(r * 2.1f, 0.04f * far, r * 2.1f), new Vector4(1f, 0.92f, 0.6f, -0.5f));
            for (int k = 0; k < 18; k++)
            {
                float an = k / 18f * 6.2832f + t * 0.7f;
                float lift = 0.12f + 0.07f * Mathf.Sin(t * 2.5f + k * 1.3f);
                Fx.Add(c + new Vector3(Mathf.Cos(an) * r, lift, Mathf.Sin(an) * r), Quaternion.identity, Vector3.one * (0.1f * far), new Vector4(1f, 0.93f, 0.65f, 1.9f));
            }
        }

        // ---- motes (V6 dissolve-and-reform) ----
        public const int MotesPerCreature = 9;
        Mesh moteMesh; Material moteMat;
        readonly Matrix4x4[] moteM = new Matrix4x4[BatchSize];
        readonly Vector4[] moteC = new Vector4[BatchSize];
        readonly MaterialPropertyBlock moteMpb = new MaterialPropertyBlock();
        Material glassMat;
        /// <summary>Most particle instances drawn in one frame (activity, divine bursts, halo and need symbols share it).</summary>
        public int FxCap = 3 * BatchSize;
        public int MotesDrawn { get; private set; }

        /// <summary>Bioluminescent motes streaming from where a creature dissolved to where it reforms (cosmetic; the motion is
        /// the relocation the kernel made in one tick, shown where no route or no time exists).</summary>
        void AddMotes(CreaturePopulation p, int s, AnatomyRow row)
        {
            float f = (p.Time - p.DisStart[s]) / Mathf.Max(p.DisDur[s], 1e-3f);
            if (f < 0.2f || f > 0.85f || MotesDrawn + MotesPerCreature > BatchSize) return;
            float u = Mathf.SmoothStep(0f, 1f, (f - 0.2f) / 0.65f);
            var a = p.DisFrom[s]; var b = p.DisTo[s];
            float span = Vector3.Distance(a, b);
            var gc = row.GlowCol;
            for (int k = 0; k < MotesPerCreature; k++)
            {
                float lag = k * 0.06f, uk = Mathf.Clamp01(u * 1.4f - lag);
                float sw = Mathf.Sin(uk * Mathf.PI);
                var off = new Vector3(Mathf.Sin(k * 2.4f + p.Time * 3f), 0f, Mathf.Cos(k * 1.7f + p.Time * 2.6f)) * (0.35f * sw);
                var pos = Vector3.Lerp(a, b, uk) + Vector3.up * (0.6f + sw * Mathf.Min(6f, 0.12f * span + 1.2f)) + off;
                float r = 0.09f + 0.05f * Mathf.Sin(k * 1.3f + p.Time * 9f);
                moteM[MotesDrawn] = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(r, r, r));
                moteC[MotesDrawn] = new Vector4(Mathf.Lerp(gc.r, 0.6f, 0.5f), Mathf.Lerp(gc.g, 1f, 0.5f), Mathf.Lerp(gc.b, 0.85f, 0.5f), 1.6f * sw + 0.3f);
                MotesDrawn++;
            }
        }

        /// <summary>A small round particle: an octahedron split twice and pushed out to a sphere (162 vertices).</summary>
        static Mesh MakeMote()
        {
            var verts = new List<Vector3> { Vector3.up, Vector3.down, Vector3.left, Vector3.right, Vector3.forward, Vector3.back };
            var tris = new List<int> { 0, 4, 3, 0, 3, 5, 0, 5, 2, 0, 2, 4, 1, 3, 4, 1, 5, 3, 1, 2, 5, 1, 4, 2 };
            var mid = new Dictionary<long, int>();
            int Mid(int a, int b)
            {
                long key = a < b ? (long)a * 100000 + b : (long)b * 100000 + a;
                if (mid.TryGetValue(key, out int m)) return m;
                verts.Add(((verts[a] + verts[b]) * 0.5f).normalized); mid[key] = verts.Count - 1; return verts.Count - 1;
            }
            var t2 = tris;
            for (int pass = 0; pass < 2; pass++)
            {
                var nt = new List<int>();
                for (int i = 0; i < t2.Count; i += 3)
                {
                    int a = t2[i], b = t2[i + 1], c = t2[i + 2], ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                t2 = nt;
            }
            return new Mesh { name = "CellView mote", hideFlags = HideFlags.DontSave, vertices = verts.ToArray(), triangles = t2.ToArray(), normals = verts.ToArray() };
        }

        public void Draw(CommandBuffer cb)
        {
            if ((MotesDrawn > 0 || EffectsDrawn > 0) && moteMesh == null) { moteMesh = MakeMote(); moteMat = Looks.MakeMaterial("CellView/Mote", "CellView mote"); moteMat.enableInstancing = true; }
            var solid = Fx.Solid;
            for (int bi = 0; bi * BatchSize < solid.Count; bi++)
            {
                solid.Mpb[bi].SetVectorArray(MoteColorId, solid.C[bi]);
                cb.DrawMeshInstanced(moteMesh, 0, moteMat, 0, solid.M[bi], Mathf.Min(BatchSize, solid.Count - bi * BatchSize), solid.Mpb[bi]);
            }
            if (MotesDrawn > 0)
            {
                moteMpb.SetVectorArray(MoteColorId, moteC);
                cb.DrawMeshInstanced(moteMesh, 0, moteMat, 0, moteM, MotesDrawn, moteMpb);
            }
            for (int g = 0; g < groups.Length; g++)
            {
                var mesh = Meshes[g];
                if (mesh == null) continue;
                for (int i = 0; i < used[g]; i++)
                {
                    var bt = groups[g][i];
                    if (bt.Count > 0) cb.DrawMeshInstanced(mesh, 0, Mat, 0, bt.M, bt.Count, bt.Mpb);
                }
            }
            // translucent particles (water, glows, bubbles of thought) after everything solid; no depth write
            var glass = Fx.Glass;
            if (glass.Count > 0)
            {
                if (glassMat == null) { glassMat = Looks.MakeMaterial("CellView/Glass", "CellView glass"); glassMat.enableInstancing = true; }
                for (int bi = 0; bi * BatchSize < glass.Count; bi++)
                {
                    glass.Mpb[bi].SetVectorArray(MoteColorId, glass.C[bi]);
                    cb.DrawMeshInstanced(moteMesh, 0, glassMat, 0, glass.M[bi], Mathf.Min(BatchSize, glass.Count - bi * BatchSize), glass.Mpb[bi]);
                }
            }
        }

        /// <summary>Selection pick: the living creature whose body centre is nearest the cursor in screen space (angle from the
        /// ray), within its body radius or a small fixed cone; nearest to the camera on (near) ties. -1 if none.</summary>
        public int Pick(Ray ray, CreaturePopulation p)
        {
            int best = -1; float bestA = float.MaxValue, bestAlong = float.MaxValue;
            for (int s = 0; s < p.Cap; s++)
            {
                if (p.Active[s] == 0 || s == HiddenSlot) continue;
                int t = p.SlotType[s];
                float h = HeightOf(t) * p.Grow[s];
                var c = p.Pos[s] + Vector3.up * h * 0.5f;
                var oc = c - ray.origin;
                float along = Vector3.Dot(oc, ray.direction);
                if (along <= 0.05f) continue;
                float d = (oc - ray.direction * along).magnitude;
                float r = Mathf.Max(0.35f, h * 0.6f);
                float ang = d / along;                                   // screen-space distance (tangent of the angle)
                if (d > r * 1.3f && ang > 0.02f) continue;               // outside the body and outside ~25 px
                bool better = ang < bestA - 0.002f || (ang < bestA + 0.002f && along < bestAlong);
                if (better) { bestA = ang; bestAlong = along; best = s; }
            }
            return best;
        }

        public void Dispose()
        {
            foreach (var m in Meshes) Looks.Destroy(m);
            Looks.Destroy(Mat);
            if (moteMesh != null) { Looks.Destroy(moteMesh); Looks.Destroy(moteMat); }
            if (glassMat != null) Looks.Destroy(glassMat);
        }

        /// <summary>Shown body height and foot offset (lowest mesh point, so feet rest on the ground) per type, world units.</summary>
        public void BodyMetrics(out float[] height, out float[] foot)
        {
            height = new float[Rows.Length]; foot = new float[Rows.Length];
            for (int t = 0; t < Rows.Length; t++)
            {
                if (Meshes[t * 2] == null) { height[t] = 1f; continue; }
                float k = Rows[t].Size * CreatureScale;
                height[t] = Infos[t].Height * k;
                foot[t] = Infos[t].MinY * k;
            }
        }
    }
}
