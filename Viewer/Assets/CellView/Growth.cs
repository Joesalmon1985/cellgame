using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Embryo growth (cosmetic, read-only on the kernel): during gestation the body is drawn as a speck that grows with
    /// its real cell count, and each organ forms as its own residents arrive.
    ///
    /// - Body size: s = sqrt(World.Live / adult design count), clamped to [MinSize, 1], never shrinking during gestation.
    ///   Only a disc of Reach around the cells' centre exists yet (it holds most cells and widens with s past the whole
    ///   outline); beyond it the flesh melts into the background. The drawn world is scaled about the cells' centre by View
    ///   (through the camera's view matrix, so picking and screen positions stay exact) so the disc is drawn with radius
    ///   BodyExtent x (0.4 + 0.6 s): the camera starts close on the speck and widens as it grows. Creatures are drawn
    ///   1 / s larger, so a few cells fill the speck and the adult body is reached as the cells multiply.
    /// - Organs: Formed[r] = residents / (FormFill x design count), never falling during gestation. An unformed organ is flat
    ///   plain tissue with no face (WorldLayout.FlatAt, the flesh shader, LivingLandscape).
    /// - Trunk vessels (their channels and their regions): formed as red cells reach VesselBlood (WorldLayout.VesselUnformed).
    /// - Embryo regions (no design count: placenta, germ layers) are formed from the start; after birth, or in a world without
    ///   a womb, everything is formed and the scale is 1.
    /// Displayed values ease towards their targets (cosmetic).</summary>
    public sealed class EmbryoGrowth
    {
        public const float MinSize = 0.05f, FormFill = 0.6f, VesselBlood = 80f;
        /// <summary>Room around the outermost cell, per unit of Boost (a drawn cell's radius is about this times Boost).</summary>
        public const float ReachPad = 0.9f;
        /// <summary>Share of the cells the growth disc must hold (nearest first).</summary>
        public const float CellShare = 0.75f;
        /// <summary>Limits of the drawn world scale while growing.</summary>
        public const float MinView = 0.3f, MaxView = 4f;
        /// <summary>The body so far: a disc of this radius around Pivot (unscaled world); unbounded at full size.</summary>
        public float Reach => reach;
        readonly WorldLayout L;
        readonly bool womb;
        float size = 1f, view = 1f;
        Vector2 pivot;
        bool first = true;
        float reach = float.MaxValue;
        float[] dist = new float[0];
        Vector2 seed; bool hasSeed;

        /// <summary>Body size against the adult (s), the drawn world scale and the creature size boost (1 / s).</summary>
        public float Size => size;
        public float View => view;
        public float Boost => 1f / Mathf.Max(size, MinSize);
        /// <summary>True while the drawn world is scaled (the camera view matrix is overridden).</summary>
        public bool Active => view != 1f;
        /// <summary>The point of the unscaled world drawn at the body centre (the cells' centre early on).</summary>
        public Vector2 Pivot => pivot;

        public EmbryoGrowth(WorldLayout layout)
        {
            L = layout;
            foreach (var r in L.Regions) if (OrganLife.KindOf(r.Name) == OrganKind.Placenta) womb = true;
            pivot = L.BodyCenter;
        }

        /// <summary>Restart (new game, loaded save): the next update snaps instead of easing.</summary>
        public void Reset() { first = true; hasSeed = false; size = 1f; view = 1f; pivot = L.BodyCenter; reach = float.MaxValue; L.GrowCenter = L.BodyCenter; L.GrowReach = float.MaxValue; for (int r = 0; r < L.Formed.Length; r++) L.Formed[r] = 1f; L.VesselUnformed = 0f; L.Growing = false; }

        /// <summary>Per frame: targets from the kernel (World.Live, CordOpen, residents per region via OrganLife) and the
        /// creatures' centre, eased by dt (snapped on the first call after a reset).</summary>
        public void Update(World w, Chronicle ch, OrganLife organs, CreaturePopulation pop, float dt)
        {
            bool gest = womb && w.Graph == Graph.Life && w.CordOpen && !w.OrganismDead;
            float k = first ? 1f : 1f - Mathf.Exp(-dt * 1.2f);
            int designAll = 0;
            for (int r = 0; r < ch.NC && r < ch.DesignTotal.Length; r++) designAll += ch.DesignTotal[r];
            float sTarget = gest && designAll > 0 ? Mathf.Clamp(Mathf.Sqrt(w.Live / (float)designAll), MinSize, 1f) : 1f;
            if (first) size = sTarget;
            else if (!gest) size += (1f - size) * k;
            else if (sTarget > size) size += (sTarget - size) * k;            // never shrinks while growing in the womb
            if (size > 0.995f) size = 1f;

            // the cells' centre (unscaled world) is drawn at the body centre early on; it slides to the body centre as it grows
            // (the founding cells' centre, taken when the growth starts: later wanderers do not drag the speck off them)
            Vector2 c = L.BodyCenter;
            if (gest && size < 1f)
            {
                if (!hasSeed)
                {
                    int n = 0; Vector2 sum = Vector2.zero;
                    for (int i = 0; i < pop.Cap; i++) { if (pop.Active[i] == 0) continue; sum += new Vector2(pop.Pos[i].x, pop.Pos[i].z); n++; }
                    if (n > 0) { seed = sum / n; hasSeed = true; }
                }
                if (hasSeed) c = Vector2.Lerp(seed, L.BodyCenter, Mathf.Clamp01((size - MinSize) / (1f - MinSize)));
            }
            pivot = first ? c : Vector2.Lerp(pivot, c, k);

            // the body so far: a disc around the pivot that holds every cell (drawn Boost times larger) and widens with the size,
            // reaching past the whole outline at full size; it never shrinks in the womb
            float rTarget = float.MaxValue;
            if (gest && size < 1f)
            {
                // the disc follows where most cells are (CellShare of them): a few early wanderers may lie beyond it
                if (dist.Length < pop.Cap) dist = new float[pop.Cap];
                int m = 0;
                for (int i = 0; i < pop.Cap; i++) { if (pop.Active[i] == 0) continue; dist[m++] = (new Vector2(pop.Pos[i].x, pop.Pos[i].z) - pivot).magnitude; }
                float far = 0f;
                if (m > 0) { System.Array.Sort(dist, 0, m); far = dist[Mathf.Min(m - 1, (int)(CellShare * (m - 1)))]; }
                float ext = L.BodyExtent;
                rTarget = Mathf.Max(far + ReachPad * Boost, ext * 1.35f * Mathf.InverseLerp(MinSize, 1f, size), 1f);
                if (size >= 0.98f) rTarget = float.MaxValue;
            }
            if (first || rTarget == float.MaxValue && !gest) reach = rTarget;
            else if (reach == float.MaxValue) reach = rTarget;
            else if (rTarget == float.MaxValue) reach += (L.BodyExtent * 3f - reach) * k;
            else if (rTarget > reach) reach += (rTarget - reach) * k;
            if (reach > L.BodyExtent * 2.5f) reach = float.MaxValue;
            L.GrowCenter = pivot; L.GrowReach = reach;

            // the camera starts close on the speck and widens with it: the disc is drawn with radius ext x (0.4 + 0.6 s)
            float ext0 = L.BodyExtent;
            float vTarget = reach == float.MaxValue ? 1f : Mathf.Clamp(ext0 * (0.4f + 0.6f * size) / Mathf.Min(reach, ext0), MinView, MaxView);
            view = first ? vTarget : view + (vTarget - view) * k;
            if (Mathf.Abs(view - 1f) < 0.001f) view = 1f;

            // the trunk vessels form as the first blood appears: gestation blood levels off at about 90 red cells (Life census,
            // cell-run life), far below the adult design of 2,100, so the vessels are formed at VesselBlood red cells
            float vt = gest ? Mathf.Clamp01(w.CountByType[Budget.TRedCell] / VesselBlood) : 1f;
            float vf = 1f - L.VesselUnformed;
            if (first) vf = vt; else if (!gest) vf += (1f - vf) * k; else if (vt > vf) vf += (vt - vf) * k;
            if (vf > 0.995f) vf = 1f;
            L.VesselUnformed = 1f - vf;
            bool growing = vf < 1f;
            for (int r = 0; r < L.Formed.Length; r++)
            {
                float t = 1f;
                if (gest && L.Regions[r].IsTrunk) t = vt;                     // the vessel trunks form with the blood
                else if (gest && r < ch.DesignTotal.Length && ch.DesignTotal[r] > 0)
                    t = Mathf.Clamp01(organs.Last[r].Cells / (FormFill * ch.DesignTotal[r]));
                float f = L.Formed[r];
                if (first) f = t;
                else if (!gest) f += (1f - f) * k;
                else if (t > f) f += (t - f) * k;                              // organs do not un-form in the womb
                if (f > 0.995f) f = 1f;
                L.Formed[r] = f;
                if (f < 1f) growing = true;
            }
            L.Growing = growing;
            first = false;
        }

        /// <summary>The drawn world transform: the unscaled world scaled by View about Pivot, placed at the body centre.</summary>
        public Matrix4x4 WorldScale()
        {
            var c = new Vector3(L.BodyCenter.x, 0f, L.BodyCenter.y);
            var p = new Vector3(pivot.x, 0f, pivot.y);
            return Matrix4x4.Translate(c) * Matrix4x4.Scale(new Vector3(view, view, view)) * Matrix4x4.Translate(-p);
        }

        /// <summary>Shader global _CV_Grow: (centre x, centre z, reach, 1 while bounded).</summary>
        public Vector4 ShaderGrow => reach == float.MaxValue ? Vector4.zero : new Vector4(pivot.x, pivot.y, reach, 1f);

        /// <summary>Sets the camera's view matrix for the growth scale (or resets it when the body is full size).</summary>
        public void ApplyTo(Camera cam)
        {
            if (!Active) { cam.ResetWorldToCameraMatrix(); return; }
            var v = Matrix4x4.Scale(new Vector3(1f, 1f, -1f)) * cam.transform.worldToLocalMatrix;
            cam.worldToCameraMatrix = v * WorldScale();
        }
    }
}
