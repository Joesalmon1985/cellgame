using System.Collections.Generic;
using UnityEngine;

namespace CellView
{
    /// <summary>One instanced draw list of sphere particles: a matrix and a colour per instance, in batches of 1023.
    /// Cleared and refilled every frame; bounded by the owner's cap.</summary>
    public sealed class FxSet
    {
        public const int Batch = 1023;
        public readonly List<Matrix4x4[]> M = new List<Matrix4x4[]>();
        public readonly List<Vector4[]> C = new List<Vector4[]>();
        public readonly List<MaterialPropertyBlock> Mpb = new List<MaterialPropertyBlock>();
        public int Count;

        public void Add(in Vector3 pos, in Quaternion rot, in Vector3 scale, in Vector4 col)
        {
            int bi = Count / Batch, k = Count % Batch;
            if (bi == M.Count) { M.Add(new Matrix4x4[Batch]); C.Add(new Vector4[Batch]); Mpb.Add(new MaterialPropertyBlock()); }
            M[bi][k] = Matrix4x4.TRS(pos, rot, scale);
            C[bi][k] = col;
            Count++;
        }
    }

    /// <summary>The frame's particle instances (V7): a solid set (drawn before the creatures, depth-writing) and a glass set
    /// (translucent: drawn after the creatures, no depth write) sharing one cap, so effects never build up. Spheres only:
    /// every shape of the particle vocabulary is a scaled, rotated sphere (see <see cref="ParticleVocab"/>).</summary>
    public sealed class FxBuffer
    {
        public readonly FxSet Solid = new FxSet(), Glass = new FxSet();
        public int Cap = 3 * FxSet.Batch;
        public int Count => Solid.Count + Glass.Count;
        public int Dropped;
        public void Reset() { Solid.Count = 0; Glass.Count = 0; Dropped = 0; }
        public bool Full => Count >= Cap;

        /// <summary>Adds one instance; a negative colour alpha means translucent (drawn in the glass set, |alpha| = strength).
        /// False when the cap is reached (the instance is dropped).</summary>
        public bool Add(in Vector3 pos, in Quaternion rot, in Vector3 scale, in Vector4 col)
        {
            if (Count >= Cap) { Dropped++; return false; }
            if (col.w < 0f) Glass.Add(pos, rot, scale, col); else Solid.Add(pos, rot, scale, col);
            return true;
        }
    }
}
