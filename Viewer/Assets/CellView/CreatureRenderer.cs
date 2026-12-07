using System;
using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;
using UnityEngine.Rendering;

namespace CellView
{
    /// <summary>Instanced drawing of the population: one shared blob mesh and material, per-instance colour, batches of at most
    /// 1023, all buffers preallocated (no per-frame allocation). Drawing only; it never steps or changes the simulation.</summary>
    public sealed class CreatureRenderer : IDisposable
    {
        public const int BatchSize = 1023;
        public readonly Mesh BlobMesh;
        public readonly Material BlobMat;
        readonly Matrix4x4[][] mats;
        readonly Vector4[][] cols;
        readonly MaterialPropertyBlock[] mpbs;
        readonly int[] counts;
        readonly Vector4[] typeColor;   // by kernel type id; alpha = glow
        readonly Vector3[] typeScale;   // by kernel type id
        static readonly int ColorId = Shader.PropertyToID("_Color");

        public int InstancesDrawn { get; private set; }
        public int BatchesUsed { get; private set; }

        public CreatureRenderer(World w)
        {
            BlobMesh = MeshKit.Blob(2, 0.62f, 77U);
            BlobMat = Looks.MakeMaterial("CellView/Blob", "CellView blob");
            BlobMat.enableInstancing = true;
            int nb = (w.Cap + BatchSize - 1) / BatchSize;
            mats = new Matrix4x4[nb][]; cols = new Vector4[nb][]; mpbs = new MaterialPropertyBlock[nb]; counts = new int[nb];
            for (int b = 0; b < nb; b++) { mats[b] = new Matrix4x4[BatchSize]; cols[b] = new Vector4[BatchSize]; mpbs[b] = new MaterialPropertyBlock(); }
            var types = w.Reg.TypeById;
            typeColor = new Vector4[types.Length]; typeScale = new Vector3[types.Length];
            for (int t = 0; t < types.Length; t++)
            {
                string name = types[t] != null ? types[t].Name : null;
                Look(name, t, out var c, out var sc);
                typeColor[t] = c; typeScale[t] = sc;
            }
        }

        /// <summary>Colour (alpha = glow) and size per kernel type name (World.Reg.TypeById[t].Name). Agent C replaces this with the creature kit.</summary>
        static void Look(string name, int id, out Vector4 c, out Vector3 s)
        {
            float u = 1f; s = new Vector3(u, 0.8f, u);
            switch (name)
            {
                case "RedCell": c = new Vector4(0.90f, 0.07f, 0.05f, 0.30f); s = new Vector3(0.85f, 0.38f, 0.85f); return;
                case "Platelet": c = new Vector4(0.95f, 0.80f, 0.55f, 0.45f); s = new Vector3(0.45f, 0.3f, 0.45f); return;
                case "Phagocyte": c = new Vector4(0.92f, 0.90f, 0.82f, 0.25f); s = new Vector3(1.25f, 1.0f, 1.25f); return;
                case "Lymphocyte": c = new Vector4(0.62f, 0.36f, 0.98f, 0.50f); s = new Vector3(0.95f, 0.85f, 0.95f); return;
                case "FatCell": c = new Vector4(1.00f, 0.86f, 0.42f, 0.25f); s = new Vector3(1.7f, 1.2f, 1.7f); return;
                case "GutLining": c = new Vector4(0.98f, 0.56f, 0.32f, 0.30f); s = new Vector3(1.1f, 1.0f, 1.1f); return;
                case "SkeletalMuscle": c = new Vector4(0.78f, 0.12f, 0.16f, 0.20f); s = new Vector3(1.9f, 0.8f, 0.9f); return;
                case "LiverCell": c = new Vector4(0.62f, 0.18f, 0.10f, 0.25f); s = new Vector3(1.3f, 1.0f, 1.3f); return;
                case "BetaCell": c = new Vector4(0.40f, 0.95f, 0.60f, 0.70f); s = new Vector3(1.0f, 0.9f, 1.0f); return;
                case "Neuron": c = new Vector4(0.78f, 0.72f, 1.00f, 0.75f); s = new Vector3(1.1f, 1.0f, 1.1f); return;
                case "Glia": c = new Vector4(0.62f, 0.56f, 0.78f, 0.35f); s = new Vector3(0.85f, 0.75f, 0.85f); return;
                case "Alveolar": c = new Vector4(1.00f, 0.62f, 0.72f, 0.30f); s = new Vector3(1.1f, 0.8f, 1.1f); return;
                case "HeartMuscle": c = new Vector4(0.75f, 0.05f, 0.14f, 0.45f); s = new Vector3(1.6f, 1.1f, 1.2f); return;
                case "Skin": c = new Vector4(0.96f, 0.72f, 0.60f, 0.20f); s = new Vector3(1.1f, 0.7f, 1.1f); return;
                case "Fibroblast": c = new Vector4(0.86f, 0.76f, 0.60f, 0.20f); s = new Vector3(1.4f, 0.6f, 0.7f); return;
                case "KidneyTubule": c = new Vector4(0.45f, 0.62f, 0.95f, 0.45f); s = new Vector3(1.1f, 0.9f, 1.1f); return;
                case "BloodStem": c = new Vector4(1.00f, 0.95f, 1.00f, 0.65f); s = new Vector3(1.0f, 1.0f, 1.0f); return;
                case "Progenitor": c = new Vector4(0.96f, 0.74f, 0.90f, 0.45f); s = new Vector3(0.9f, 0.85f, 0.9f); return;
            }
            var col = Color.HSVToRGB(Noise.U01(Noise.Hash((uint)id, 999U)), 0.45f, 0.95f);   // other types: hue by id
            c = new Vector4(col.r, col.g, col.b, 0.35f);
        }

        public Color TypeColor(int type) => type >= 0 && type < typeColor.Length ? (Color)typeColor[type] : Color.white;

        /// <summary>Fills the instance buffers from the population (one instance per active slot).</summary>
        public void Fill(CreaturePopulation p)
        {
            int b = 0, k = 0, total = 0;
            float time = p.Time;
            for (int s = 0; s < p.Cap; s++)
            {
                if (p.Active[s] == 0) continue;
                int t = p.SlotType[s];
                Vector3 sc = (t >= 0 && t < typeScale.Length ? typeScale[t] : Vector3.one) * p.Grow[s];
                float yaw = p.Phase[s] * 57.29578f + time * 6f;                       // cosmetic slow spin
                mats[b][k] = Matrix4x4.TRS(p.Pos[s], Quaternion.Euler(0f, yaw, 0f), sc);
                cols[b][k] = t >= 0 && t < typeColor.Length ? typeColor[t] : new Vector4(1, 1, 1, 0);
                k++; total++;
                if (k == BatchSize) { counts[b] = k; b++; k = 0; }
            }
            if (k > 0) { counts[b] = k; b++; }
            for (int i = 0; i < b; i++) mpbs[i].SetVectorArray(ColorId, cols[i]);
            BatchesUsed = b;
            InstancesDrawn = total;
        }

        public void Draw(CommandBuffer cb)
        {
            for (int i = 0; i < BatchesUsed; i++)
                cb.DrawMeshInstanced(BlobMesh, 0, BlobMat, 0, mats[i], counts[i], mpbs[i]);
        }

        public void Dispose() { Looks.Destroy(BlobMesh); Looks.Destroy(BlobMat); }
    }

    /// <summary>Procedural meshes.</summary>
    public static class MeshKit
    {
        /// <summary>Noise-displaced icosphere ("blob"), radius about r.</summary>
        public static Mesh Blob(int subdiv, float r, uint seed)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float t = (1f + Mathf.Sqrt(5f)) / 2f;
            foreach (var v in new[] { new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0), new Vector3(0, -1, t), new Vector3(0, 1, t),
                                      new Vector3(0, -1, -t), new Vector3(0, 1, -t), new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1) })
                verts.Add(v.normalized);
            tris.AddRange(new[] { 0,11,5, 0,5,1, 0,1,7, 0,7,10, 0,10,11, 1,5,9, 5,11,4, 11,10,2, 10,7,6, 7,1,8, 3,9,4, 3,4,2, 3,2,6, 3,6,8, 3,8,9, 4,9,5, 2,4,11, 6,2,10, 8,6,7, 9,8,1 });
            for (int s = 0; s < subdiv; s++)
            {
                var cache = new Dictionary<long, int>();
                var nt = new List<int>(tris.Count * 4);
                int Mid(int a, int b)
                {
                    long key = a < b ? ((long)a << 32) | (uint)b : ((long)b << 32) | (uint)a;
                    if (cache.TryGetValue(key, out int m)) return m;
                    verts.Add(((verts[a] + verts[b]) * 0.5f).normalized);
                    cache[key] = verts.Count - 1; return verts.Count - 1;
                }
                for (int i = 0; i < tris.Count; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    int ab = Mid(a, b), bc = Mid(b, c), ca = Mid(c, a);
                    nt.AddRange(new[] { a, ab, ca, b, bc, ab, c, ca, bc, ab, bc, ca });
                }
                tris = nt;
            }
            for (int i = 0; i < verts.Count; i++)
            {
                var v = verts[i];
                float n = Noise.Fbm(v.x * 1.3f + v.z * 0.7f + 3f, v.y * 1.3f - v.z * 0.5f + 5f, seed, 2);
                verts[i] = v * (r * (1f + 0.14f * n));
            }
            var mesh = new Mesh { name = "CellView blob", hideFlags = HideFlags.DontSave };
            mesh.SetVertices(verts); mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }
    }
}
