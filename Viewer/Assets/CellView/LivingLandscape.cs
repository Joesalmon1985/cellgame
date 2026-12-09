using System;
using Cell.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace CellView
{
    /// <summary>The landscape's response to the kernel (D5) and the organ and organism faces. Per region it shows the condition
    /// judged by <see cref="RegionCondition"/> from the chronicle's hourly sample (residents against design counts from
    /// TypeBudget.Place, mean resident wellbeing, tissue Sig.Damage and Sig.Crowding, recent actions from Observer.LastTick).
    /// The heart region beats with World.PumpWorkPrev and the lung breathes with World.BreathWorkPrev (rate and amplitude
    /// against their tick-0 values; the phase itself is cosmetic). Displayed values ease towards the sampled ones (cosmetic).</summary>
    public sealed class LivingLandscape : IDisposable
    {
        public const int MaxRegions = 32;
        public const int FaceCap = MaxRegions * 2;     // twin organs draw two faces
        readonly WorldLayout L;
        readonly Vector4[] regA = new Vector4[MaxRegions], regB = new Vector4[MaxRegions];
        readonly float[] vit, crowd, dmg, act;
        public readonly Mesh FaceMesh;
        public readonly Material FaceMat;
        readonly Matrix4x4[] fm = new Matrix4x4[FaceCap];
        readonly Vector4[][] fv = new Vector4[CreatureRenderer.PropCount][];
        readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        int faceCount;
        float beatPhase, breathPhase;
        public readonly int[] FaceRegion = new int[FaceCap];   // local comp per face, -1 = organism
        public bool ShowFaces = true;
        public float FaceScale = 1f;
        int heart = -1, lung = -1;
        /// <summary>Organ personalities (V6 O): per-region kernel-derived activity.</summary>
        public readonly OrganLife Organs;
        readonly Vector4[] regC = new Vector4[MaxRegions], regD = new Vector4[MaxRegions], regE = new Vector4[MaxRegions];
        readonly float[] orgPh = new float[MaxRegions];

        static readonly int RegAId = Shader.PropertyToID("_CV_RegA"), RegBId = Shader.PropertyToID("_CV_RegB"), LivingId = Shader.PropertyToID("_CV_Living");
        static readonly int RegCId = Shader.PropertyToID("_CV_RegC"), RegDId = Shader.PropertyToID("_CV_RegD"), RegEId = Shader.PropertyToID("_CV_RegE");
        static readonly int[] PropIds =
        {
            Shader.PropertyToID("_Overlay"), Shader.PropertyToID("_P0"), Shader.PropertyToID("_P1"), Shader.PropertyToID("_P2"),
            Shader.PropertyToID("_Face"), Shader.PropertyToID("_Need"), Shader.PropertyToID("_Glow"), Shader.PropertyToID("_P3"), Shader.PropertyToID("_P4"),
        };

        public LivingLandscape(WorldLayout layout)
        {
            L = layout;
            int n = L.Regions.Length;
            vit = new float[n]; crowd = new float[n]; dmg = new float[n]; act = new float[n];
            for (int i = 0; i < n; i++) { vit[i] = 1f; act[i] = 1f; if (L.Regions[i].Name == "Heart") heart = i; if (L.Regions[i].Name == "Lung") lung = i; }
            for (int k = 0; k < fv.Length; k++) fv[k] = new Vector4[FaceCap];
            Organs = new OrganLife(layout); Organs.SetDesign(layout);
            FaceMesh = CreatureKit.BuildTissueFace();
            FaceMat = Looks.MakeMaterial("CellView/Creature", "CellView tissue face");
            FaceMat.enableInstancing = true;
        }

        /// <summary>Where the face of a region sits (on the far side of its mound, looking at the default camera) and its size.</summary>
        public Vector3 FacePosition(int region, out float size)
        {
            if (region < 0)
            {
                // the organism's face: above the body outline, beyond the head end
                size = 22f;
                var top = L.OutlinePoint(Mathf.PI * 0.5f, 1.0f) + new Vector2(0f, 14f);
                return new Vector3(top.x, 4f, top.y);
            }
            var r = L.Regions[region];
            if (r.IsRim)
            {
                size = 12f;
                var pt = L.OutlinePoint(-Mathf.PI * 0.5f, 1.0f) + new Vector2(0f, -9f);
                return new Vector3(pt.x, 2.5f, pt.y);
            }
            size = Mathf.Clamp(r.Radius * 0.95f, 7f, 18f);
            var c = r.Center + new Vector2(0f, r.Radius * 0.78f);
            return new Vector3(c.x, L.HeightAt(c.x, c.y) + size * 0.1f, c.y);
        }

        /// <summary>Per-frame update: ease the displayed conditions towards the chronicle's, advance beat and breath, set the
        /// terrain shader globals and fill the face instances. dt = frame seconds; running = the simulation is advancing.</summary>
        public void Update(Chronicle ch, float dt, bool running)
        {
            int n = Mathf.Min(L.Regions.Length, MaxRegions);
            float k = 1f - Mathf.Exp(-dt * 1.5f);
            for (int i = 0; i < n; i++)
            {
                if (i >= ch.NC) break;
                var st = ch.Regions[i].State;
                bool has = ch.DesignTotal[i] > 0;
                float tv = has ? st.Vitality : 1f, tc = has ? st.Crowding : 0f, td = has ? st.Damage : 0f, ta = has ? st.Activity : 1f;
                vit[i] += (tv - vit[i]) * k; crowd[i] += (tc - crowd[i]) * k; dmg[i] += (td - dmg[i]) * k; act[i] += (ta - act[i]) * k;
                regA[i] = new Vector4(vit[i], crowd[i], dmg[i], act[i]);
                regB[i] = Vector4.zero;
            }
            // heart beat and lung breath: rate and amplitude follow the kernel's pump and breath work against tick 0
            float pulse = ch.W.OrganismDead ? 0f : Mathf.Clamp(ch.PulseRate, 0f, 3f);
            float breath = ch.W.OrganismDead ? 0f : Mathf.Clamp(ch.BreathRate, 0f, 3f);
            beatPhase = Mathf.Repeat(beatPhase + dt * 2f * Mathf.PI * 1.1f * Mathf.Max(pulse, 0.05f), 2f * Mathf.PI * 100f);
            breathPhase = Mathf.Repeat(breathPhase + dt * 2f * Mathf.PI * 0.28f * Mathf.Max(breath, 0.05f), 2f * Mathf.PI * 100f);
            if (heart >= 0 && heart < n) regB[heart] = new Vector4(0.9f * Mathf.Min(pulse, 1.5f), beatPhase, 0f, 0f);
            if (lung >= 0 && lung < n) regB[lung] = new Vector4(0f, 0f, 0.9f * Mathf.Min(breath, 1.5f), breathPhase);
            // organ personalities (V6 O): kernel-derived activity per organ (OrganLife), eased; cycle phases advance at rates from it
            if (ch.W != null) Organs.Update(ch.W, ch.W.Obs, dt);
            for (int i = 0; i < n; i++)
            {
                var kd = Organs.Kind[i]; var a = Organs.Shown[i];
                float rate = 0f;   // cycles per second of the organ's own motion (cosmetic phase; rate from its activity)
                switch (kd)
                {
                    case OrganKind.Heart: orgPh[i] = beatPhase; break;
                    case OrganKind.Lung: orgPh[i] = breathPhase; break;
                    case OrganKind.Gut: rate = 0.15f + 0.9f * Mathf.Clamp01(a.x); break;       // mouth works with food in the lumen
                    case OrganKind.Brain: rate = 0.2f + 1.2f * a.x; break;                     // pulses with Connect / Signal firing
                    case OrganKind.Kidney: rate = 0.1f + 0.8f * a.x; break;                    // filtering flow with transport
                    case OrganKind.Muscle: rate = 0.2f + 0.8f * Mathf.Clamp01(a.x); break;
                    case OrganKind.Placenta: rate = (0.12f + 0.9f * Mathf.Clamp01(a.x)) * (1f - a.z); break;   // nourishment flows with the cord; it stills as the placenta withers
                    case OrganKind.Nursery: rate = 0.12f + 0.5f * a.x; break;
                    default: rate = 0.15f; break;
                }
                if (kd != OrganKind.Heart && kd != OrganKind.Lung) orgPh[i] = Mathf.Repeat(orgPh[i] + dt * 2f * Mathf.PI * rate, 2f * Mathf.PI * 100f);
                // heart falter (share of heart muscle short of ATP): its displayed beat strength drops and stutters
                if (kd == OrganKind.Heart) a.x *= 1f - 0.7f * a.y * (Mathf.Sin(beatPhase * 0.37f) > 0.3f ? 1f : 0.2f);
                var r = L.Regions[i];
                if (kd == OrganKind.Placenta) { vit[i] = 1f - 0.85f * a.z; regA[i] = new Vector4(vit[i], crowd[i], dmg[i], act[i]); }   // withering: the mound goes barren and grey
                regC[i] = new Vector4((float)kd, a.x, a.y, a.z);
                regD[i] = new Vector4(r.Center.x, r.Center.y, r.IsRim ? 1000f : r.Radius, orgPh[i]);
            }
            // U2 embryo growth (EmbryoGrowth): how unformed, how busily being built, how immature (all 0 for the adult)
            for (int i = 0; i < n; i++) regE[i] = new Vector4(1f - L.Formed[i], L.Build[i], L.Immature[i], 0f);
            Shader.SetGlobalVectorArray(RegEId, regE);
            Shader.SetGlobalVectorArray(RegCId, regC);
            Shader.SetGlobalVectorArray(RegDId, regD);
            Shader.SetGlobalVectorArray(RegAId, regA);
            Shader.SetGlobalVectorArray(RegBId, regB);
            Shader.SetGlobalFloat(LivingId, 1f);
            FillFaces(ch, pulse, breath);
        }

        void FillFaces(Chronicle ch, float pulse, float breath)
        {
            faceCount = 0;
            if (!ShowFaces) return;
            var faceRot = Quaternion.LookRotation(new Vector3(0f, 0.9f, -0.44f), new Vector3(0f, 0.44f, 0.9f));   // lying back into the ground, looking up at the default camera
            int n = Mathf.Min(L.Regions.Length, Mathf.Min(MaxRegions, ch.NC));
            for (int i = -1; i < n; i++)
            {
                WellbeingResult wb; float v, d; Color tint;
                if (i < 0) { wb = ch.OrganismFace; v = ch.W.OrganismDead ? 0f : Mathf.Clamp01(0.5f + 0.5f * wb.Wellbeing); d = ch.W.OrganismDead ? 1f : 0f; tint = new Color(0.85f, 0.45f, 0.5f); }
                else
                {
                    var r = L.Regions[i];
                    if (r.IsTrunk) continue;
                    var ok = Organs.Kind[i];
                    // regions with no design count (embryo): the placenta shows its face until it has withered away, a germ layer while it has residents
                    if (ch.DesignTotal[i] <= 0 && !(ok == OrganKind.Placenta ? Organs.Shown[i].z < 0.98f || Organs.Last[i].Cells > 0 : ok == OrganKind.Nursery && Organs.Last[i].Cells > 0)) continue;
                    wb = ch.Regions[i].State.Face; v = vit[i]; d = dmg[i]; tint = r.Tint;
                }
                // U2 embryo growth: an organ's face appears when it becomes recognisable (stage 4) and grows to full size as it
                // matures (stage 5); nothing is shown on ground the body has not grown yet
                float formedK = i >= 0 ? Mathf.Clamp01((L.Stage[i] - (EmbryoGrowth.Recognisable - 0.2f)) / 1.2f) : 1f;
                if (formedK <= 0f) continue;
                formedK = 0.35f + 0.65f * formedK;
                var pos = FacePosition(i, out float size);
                if (L.HiddenAt(pos.x, pos.z) > 0.5f) continue;   // not grown yet
                size *= formedK;
                size *= FaceScale * (0.8f + 0.2f * v);                                   // withered faces shrink a little
                float beat = 0f;
                if (i == heart) beat = 0.07f * Mathf.Min(pulse, 1.5f) * Mathf.Pow(Mathf.Max(0f, Mathf.Sin(beatPhase)), 3f);
                if (i == lung) beat = 0.05f * Mathf.Min(breath, 1.5f) * Mathf.Sin(breathPhase);
                var look = new CreatureLook();
                float energy = Mathf.Clamp01(v);
                CreatureLook.SetMood(ref look, wb, (int)(d * Budget.DamageMax * 0.3f), energy, 0.2f + 0.6f * energy, new Color(1f, 0.6f, 0.4f));
                if (i < 0 && ch.W.OrganismDead) look.Glow.w = 0f;                         // dead: the eyes go out
                // region tint on the face's skin, paler as it withers (pallor also comes from SetMood)
                var col = Color.Lerp(new Color(0.55f, 0.48f, 0.44f), tint * 1.25f, Mathf.Clamp01(v * 1.2f));
                look.Overlay = new Vector4(col.r, col.g, col.b, 0.8f);
                look.P0 = new Vector4(0.45f, 0f, look.P0.z, i * 1.7f);
                look.P1 = new Vector4(0f, -1f, 0f, 0f);
                look.P2 = new Vector4((float)Gait.Anchored, 0f, 0f, 0f);
                // organ character (V6 O): a resting expression of its own on top of the measured mood, and its activity on the face
                int twins = 1; float twinGap = 0f;
                if (i >= 0)
                {
                    var a = Organs.Shown[i];
                    Character(Organs.Kind[i], a, orgPh[i], ref look, ref size, out twins, out twinGap);
                    AgeLook.Organ(Organs.MeanWear[i], ref look, ref size);     // V7: the face ages with the mean wear of its residents
                }
                for (int tw = 0; tw < twins && faceCount < fm.Length; tw++)
                {
                    int f = faceCount++;
                    FaceRegion[f] = i;
                    var at = pos + new Vector3((tw - (twins - 1) * 0.5f) * twinGap * size, 0f, 0f);
                    fm[f] = Matrix4x4.TRS(at, faceRot, Vector3.one * size * (1f + beat));
                    fv[0][f] = look.Overlay; fv[1][f] = look.P0; fv[2][f] = look.P1; fv[3][f] = look.P2;
                    fv[4][f] = look.Face; fv[5][f] = look.NeedP; fv[6][f] = look.Glow;
                }
            }
            for (int p = 0; p < fv.Length; p++) mpb.SetVectorArray(PropIds[p], fv[p]);
        }

        public int FaceCount => faceCount;

        /// <summary>Organ character on the face: a resting expression per organ added to the measured mood (Face: brow lift,
        /// inner brow (+ worry, - furrow), lids, mouth corners), and the organ's activity (OrganLife.Shown) on the face: the heart grits
        /// and falters, the gut's mouth works with food in the lumen, the fat mound is sleepy when full and gaunt when empty, the brain
        /// is heavy-lidded with eyes that pulse with firing, lungs and kidneys are twins.</summary>
        public static void Character(OrganKind k, Vector3 a, float ph, ref CreatureLook look, ref float size, out int twins, out float gap)
        {
            twins = 1; gap = 0f;
            var F = look.Face;
            switch (k)
            {
                case OrganKind.Heart:   // determined: clenched brow, narrowed eyes; tired lids when its muscle is short of energy
                    F.y -= 0.7f; F.z += 0.2f + 0.5f * a.y; F.w -= 0.2f; look.Glow.w *= 0.7f + 0.3f * Mathf.Clamp01(a.x); break;
                case OrganKind.Lung:    // gentle twins: soft lids, a slight smile, the breath in the cheeks
                    twins = 2; gap = 0.75f; size *= 0.8f; F.z += 0.25f; F.w += 0.25f; F.x += 0.15f * Mathf.Clamp01(a.x) * Mathf.Sin(ph); break;
                case OrganKind.Gut:     // hungry: wide mouth that works while food is in the lumen (Absorb gesture, opening with the feed)
                    F.x += 0.2f; look.P1 = new Vector4((float)ActKind.Absorb, 0.5f * Mathf.Clamp01(a.x + 0.1f) * (0.5f + 0.5f * Mathf.Sin(ph * 2f)), 0f, 0f); break;
                case OrganKind.Brain:   // ancient and observant: heavy lids, eyes that brighten with firing
                    F.z += 0.45f; F.x += 0.1f; look.Glow.w = Mathf.Clamp01(look.Glow.w * 0.6f + 0.6f * a.x); break;
                case OrganKind.Liver:   // busy: lifted brows, eyes bright with metabolic work
                    F.x += 0.3f; look.Glow.w = Mathf.Clamp01(look.Glow.w * 0.7f + 0.4f * (a.x + a.y + a.z)); break;
                case OrganKind.Kidney:  // meticulous twins: focused brow, narrowed eyes
                    twins = 2; gap = 0.7f; size *= 0.75f; F.y += 0.35f; F.z += 0.35f; break;
                case OrganKind.Fat:     // comfortable: sleepy and smiling when full, gaunt (smaller, worried) when empty
                    float fill = Mathf.Clamp01(a.x);
                    F.z += 0.55f * fill; F.w += 0.35f * fill - 0.3f * (1f - fill); F.y += 0.4f * (1f - fill); size *= 0.75f + 0.3f * fill; break;
                case OrganKind.Marrow:  // protective and nurturing: warm smile, glowing eyes on births
                    F.w += 0.3f; look.Glow.w = Mathf.Clamp01(look.Glow.w + 0.6f * a.x); break;
                case OrganKind.Skin:    // tough: set brow; worried when damaged
                    F.y -= 0.3f + -0.9f * Mathf.Clamp01(a.x); break;
                case OrganKind.Pancreas: F.w += 0.15f; look.Glow.w = Mathf.Clamp01(look.Glow.w + 0.5f * Mathf.Clamp01(a.x)); break;   // insulin brightens the eyes
                case OrganKind.Muscle:  F.y -= 0.35f * Mathf.Clamp01(a.x); F.z += 0.1f; break;                                     // strains with Move work
                case OrganKind.Lymph:   F.x += 0.25f; F.z -= 0.1f; break;                                                          // watchful
                case OrganKind.Placenta:   // nurturing: a warm smile and bright eyes while the cord carries; sleepy, slack and fading as it withers
                    F.w += 0.35f * (1f - a.z) - 0.5f * a.z; F.z += 0.15f + 0.7f * a.z; F.x += 0.1f - 0.4f * a.z; look.Glow.w = Mathf.Clamp01(look.Glow.w * (0.5f + 0.5f * a.y) * (1f - 0.8f * a.z) + 0.3f * a.x * (1f - a.z)); size *= 1f - 0.35f * a.z; break;
                case OrganKind.Nursery:    // primordial: wide-eyed and curious, brows up, eyes flare with births
                    F.x += 0.45f; F.z -= 0.2f; F.w += 0.2f; look.Glow.w = Mathf.Clamp01(look.Glow.w * 0.7f + 0.5f * a.x); size *= 0.8f; break;
            }
            F.x = Mathf.Clamp(F.x, -1f, 1f); F.y = Mathf.Clamp(F.y, -1f, 1f); F.z = Mathf.Clamp01(F.z); F.w = Mathf.Clamp(F.w, -1f, 1f);
            look.Face = F;
        }

        /// <summary>Displayed condition of a region (after easing): vitality, crowding, damage, activity.</summary>
        public Vector4 Displayed(int region) => region >= 0 && region < MaxRegions ? regA[region] : Vector4.zero;

        /// <summary>Snaps the displayed values to the sampled ones (captures and restarts).</summary>
        public void Snap(Chronicle ch)
        {
            for (int i = 0; i < Mathf.Min(vit.Length, ch.NC); i++)
            {
                var st = ch.Regions[i].State; bool has = ch.DesignTotal[i] > 0;
                vit[i] = has ? st.Vitality : 1f; crowd[i] = has ? st.Crowding : 0f; dmg[i] = has ? st.Damage : 0f; act[i] = has ? st.Activity : 1f;
            }
            if (ch.W != null) { Organs.Update(ch.W, ch.W.Obs, 0f); Organs.Snap(); }
        }

        public void Draw(CommandBuffer cb)
        {
            if (faceCount > 0) cb.DrawMeshInstanced(FaceMesh, 0, FaceMat, 0, fm, faceCount, mpb);
        }

        public static void Neutral() { Shader.SetGlobalFloat(LivingId, 0f); }

        public void Dispose() { Looks.Destroy(FaceMesh); Looks.Destroy(FaceMat); }
    }
}
