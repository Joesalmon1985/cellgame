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
        readonly WorldLayout L;
        readonly Vector4[] regA = new Vector4[MaxRegions], regB = new Vector4[MaxRegions];
        readonly float[] vit, crowd, dmg, act;
        public readonly Mesh FaceMesh;
        public readonly Material FaceMat;
        readonly Matrix4x4[] fm = new Matrix4x4[MaxRegions + 1];
        readonly Vector4[][] fv = new Vector4[CreatureRenderer.PropCount][];
        readonly MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        int faceCount;
        float beatPhase, breathPhase;
        public readonly int[] FaceRegion = new int[MaxRegions + 1];   // local comp per face, -1 = organism
        public bool ShowFaces = true;
        public float FaceScale = 1f;
        int heart = -1, lung = -1;

        static readonly int RegAId = Shader.PropertyToID("_CV_RegA"), RegBId = Shader.PropertyToID("_CV_RegB"), LivingId = Shader.PropertyToID("_CV_Living");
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
            for (int k = 0; k < fv.Length; k++) fv[k] = new Vector4[MaxRegions + 1];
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
                    if (r.IsTrunk || ch.DesignTotal[i] <= 0) continue;
                    wb = ch.Regions[i].State.Face; v = vit[i]; d = dmg[i]; tint = r.Tint;
                }
                var pos = FacePosition(i, out float size);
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
                int f = faceCount++;
                FaceRegion[f] = i;
                fm[f] = Matrix4x4.TRS(pos, faceRot, Vector3.one * size * (1f + beat));
                fv[0][f] = look.Overlay; fv[1][f] = look.P0; fv[2][f] = look.P1; fv[3][f] = look.P2;
                fv[4][f] = look.Face; fv[5][f] = look.NeedP; fv[6][f] = look.Glow;
            }
            for (int p = 0; p < fv.Length; p++) mpb.SetVectorArray(PropIds[p], fv[p]);
        }

        public int FaceCount => faceCount;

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
        }

        public void Draw(CommandBuffer cb)
        {
            if (faceCount > 0) cb.DrawMeshInstanced(FaceMesh, 0, FaceMat, 0, fm, faceCount, mpb);
        }

        public static void Neutral() { Shader.SetGlobalFloat(LivingId, 0f); }

        public void Dispose() { Looks.Destroy(FaceMesh); Looks.Destroy(FaceMat); }
    }
}
