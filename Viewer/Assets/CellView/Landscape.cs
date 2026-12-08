using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CellView
{
    /// <summary>Procedural fleshy terrain built from a <see cref="WorldLayout"/>: one noise-displaced tissue mesh (organ mounds,
    /// rim ridge, sunken channels) and one fluid mesh filling the channels, capillary beds and pockets. All cosmetic.</summary>
    public sealed class Landscape : IDisposable
    {
        public readonly Mesh Terrain, Fluid;
        public readonly Material FleshMat, FluidMat;
        public int TerrainVertices => Terrain.vertexCount;
        public int FluidVertices => Fluid.vertexCount;

        static readonly Color BodyBase = new Color(0.30f, 0.07f, 0.12f);
        static readonly Color Void = new Color(0.035f, 0.008f, 0.025f);   // = Looks.Background, so the grid edge disappears

        public Landscape(WorldLayout L)
        {
            FleshMat = Looks.MakeMaterial("CellView/Flesh", "CellView flesh");
            FleshMat.SetFloat("_Wet", 0.55f); FleshMat.SetFloat("_Emit", 0.9f); FleshMat.SetFloat("_Wave", 0f); FleshMat.SetFloat("_Veins", 1f);
            FluidMat = Looks.MakeMaterial("CellView/Flesh", "CellView fluid");
            FluidMat.SetFloat("_Wet", 1.2f); FluidMat.SetFloat("_Emit", 0.8f); FluidMat.SetFloat("_Wave", 0.12f); FluidMat.SetFloat("_Veins", 0f);
            FluidMat.SetFloat("_FlatOnly", 1f);   // the fluid only follows embryo flattening, not the living-landscape conditions
            Terrain = BuildTerrain(L);
            Fluid = BuildFluid(L);
        }

        static Mesh BuildTerrain(WorldLayout L)
        {
            int w = L.GridW, h = L.GridH, n = w * h;
            var verts = new Vector3[n]; var cols = new Color[n];
            var reg1 = new Vector2[n]; var reg2 = new Vector2[n];   // (region local index, weight) of the two strongest regions: living-landscape condition
            var reg5 = new Vector2[n];                              // (plain tissue height, uncut ground height): what embryo flattening sinks / fills to
            var reg4 = new Vector2[n];                              // (capillary loop organ, its strength): the loop forms with that organ
            var reg3 = new Vector2[n];                              // (trunk channel strength, outside the body 0..1): embryo growth and background blend
            var weights = new float[L.Regions.Length];
            for (int j = 0; j < h; j++)
                for (int i = 0; i < w; i++)
                {
                    int k = j * w + i;
                    var p = L.GridMin + new Vector2(i, j) * L.GridStep;
                    verts[k] = new Vector3(p.x, L.Height[k], p.y);
                    float sum = L.RegionWeights(p, weights);
                    int i1 = -1, i2 = -1;
                    for (int l = 0; l < weights.Length; l++)
                    {
                        if (weights[l] <= 0f) continue;
                        if (i1 < 0 || weights[l] > weights[i1]) { i2 = i1; i1 = l; }
                        else if (i2 < 0 || weights[l] > weights[i2]) i2 = l;
                    }
                    float infl = Mathf.Clamp01(sum * 1.6f) / Mathf.Max(sum, 1e-4f);
                    reg1[k] = i1 >= 0 ? new Vector2(i1, weights[i1] * infl) : Vector2.zero;
                    reg2[k] = i2 >= 0 ? new Vector2(i2, weights[i2] * infl) : Vector2.zero;
                    Color c = BodyBase * (0.85f + 0.3f * Noise.Fbm(p.x * 0.08f, p.y * 0.08f, L.Seed + 31U, 2));
                    if (sum > 0f)
                    {
                        Color t = Color.black;
                        for (int l = 0; l < weights.Length; l++) if (weights[l] > 0f) t += L.Regions[l].Tint * (weights[l] / sum);
                        c = Color.Lerp(c, t, Mathf.Clamp01(sum * 1.6f));
                    }
                    float q = L.BodyQ(p, out _);
                    c = Color.Lerp(c, Void, Mathf.SmoothStep(0f, 1f, (q - 1.02f) / 0.2f));
                    float edge = Mathf.Min(Mathf.Min(i, w - 1 - i), Mathf.Min(j, h - 1 - j)) / 12f;
                    reg4[k] = new Vector2(L.CapRegion[k], L.CapGroove[k]);
                    reg5[k] = new Vector2(L.Plain[k], L.Uncut[k]);
                    reg3[k] = new Vector2(L.TrunkGroove[k], Mathf.Max(Mathf.SmoothStep(0f, 1f, (q - 1.02f) / 0.2f), 1f - Mathf.Clamp01(edge)));
                    if (edge < 1f) { c = Color.Lerp(Void, c, edge); verts[k].y -= (1f - edge) * 6f; reg1[k].y *= edge; reg2[k].y *= edge; }
                    // groove walls darker and redder
                    float g = L.Groove[k];
                    c = Color.Lerp(c, new Color(0.22f, 0.02f, 0.06f), g * 0.7f);
                    // mottling
                    float mott = Noise.Fbm(p.x * 0.12f, p.y * 0.12f, L.Seed + 33U, 2);
                    c *= 0.9f + 0.2f * mott;
                    // emissive accents: faint glowing spots inside organs, and the rim crest
                    float glow = 0.5f * Mathf.Clamp01(Noise.Fbm(p.x * 0.09f, p.y * 0.09f, L.Seed + 35U, 2) * 2.5f - 1.0f) * Mathf.Clamp01(sum);
                    float rq = (q - 0.975f) / 0.03f;
                    glow += 0.15f * Mathf.Exp(-rq * rq);
                    c.a = Mathf.Clamp01(glow * 0.6f);
                    cols[k] = c;
                }
            var idx = new int[(w - 1) * (h - 1) * 6];
            int m = 0;
            for (int j = 0; j < h - 1; j++)
                for (int i = 0; i < w - 1; i++)
                {
                    int a = j * w + i, b = a + 1, c = a + w, d = c + 1;
                    idx[m++] = a; idx[m++] = c; idx[m++] = b;
                    idx[m++] = b; idx[m++] = c; idx[m++] = d;
                }
            var mesh = new Mesh { name = "CellView terrain", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            mesh.vertices = verts; mesh.colors = cols; mesh.triangles = idx;
            mesh.SetUVs(0, reg1); mesh.SetUVs(1, reg2); mesh.SetUVs(2, reg3); mesh.SetUVs(3, reg4); mesh.SetUVs(4, reg5);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        static Color FluidColor(byte kind)
        {
            switch (kind)
            {
                case WorldLayout.FluidArterial: return new Color(0.95f, 0.10f, 0.08f, 0.75f);
                case WorldLayout.FluidVenous: return new Color(0.42f, 0.05f, 0.24f, 0.55f);
                case WorldLayout.FluidCapillary: return new Color(0.78f, 0.08f, 0.16f, 0.6f);
                case WorldLayout.FluidLumen: return new Color(0.72f, 0.52f, 0.14f, 0.55f);
                case WorldLayout.FluidPocket: return new Color(0.30f, 0.26f, 0.50f, 0.35f);
                default: return new Color(0.5f, 0.05f, 0.1f, 0.3f);
            }
        }

        static Mesh BuildFluid(WorldLayout L)
        {
            int w = L.GridW, h = L.GridH;
            var map = new int[w * h];
            for (int k = 0; k < map.Length; k++) map[k] = -1;
            var verts = new List<Vector3>(); var cols = new List<Color>(); var idx = new List<int>();
            var uv1 = new List<Vector2>(); var uv2 = new List<Vector2>(); var uv3 = new List<Vector2>(); var uv4 = new List<Vector2>(); var uv5 = new List<Vector2>();   // the organ regions under the fluid: it sinks with them while they are unformed
            int V(int i, int j, byte kindHint)
            {
                int k = j * w + i;
                if (map[k] >= 0) return map[k];
                map[k] = verts.Count;
                var p = L.GridMin + new Vector2(i, j) * L.GridStep;
                byte kind = L.FluidKind[k] != 0 ? L.FluidKind[k] : kindHint;
                float y = L.FluidKind[k] != 0 ? L.FluidLevel[k] : L.Height[k] - 0.4f;
                verts.Add(new Vector3(p.x, y, p.y));
                var c = FluidColor(kind);
                float f = 0.85f + 0.3f * Noise.Fbm(p.x * 0.12f, p.y * 0.12f, L.Seed + 41U, 2);
                cols.Add(new Color(c.r * f, c.g * f, c.b * f, c.a));
                uv1.Add(L.Reg1[k]); uv2.Add(L.Reg2[k]); uv3.Add(new Vector2(L.TrunkGroove[k], 0f)); uv4.Add(new Vector2(L.CapRegion[k], L.CapGroove[k])); uv5.Add(new Vector2(L.Plain[k] - WorldLayout.FlatFluidBelow, L.Uncut[k] - WorldLayout.FlatFluidBelow));
                return map[k];
            }
            for (int j = 0; j < h - 1; j++)
                for (int i = 0; i < w - 1; i++)
                {
                    int a = j * w + i;
                    byte kind = L.FluidKind[a]; if (kind == 0) kind = L.FluidKind[a + 1]; if (kind == 0) kind = L.FluidKind[a + w]; if (kind == 0) kind = L.FluidKind[a + w + 1];
                    if (kind == 0) continue;
                    int va = V(i, j, kind), vb = V(i + 1, j, kind), vc = V(i, j + 1, kind), vd = V(i + 1, j + 1, kind);
                    idx.Add(va); idx.Add(vc); idx.Add(vb);
                    idx.Add(vb); idx.Add(vc); idx.Add(vd);
                }
            var mesh = new Mesh { name = "CellView fluid", indexFormat = IndexFormat.UInt32, hideFlags = HideFlags.DontSave };
            mesh.SetVertices(verts); mesh.SetColors(cols); mesh.SetTriangles(idx, 0);
            mesh.SetUVs(0, uv1); mesh.SetUVs(1, uv2); mesh.SetUVs(2, uv3); mesh.SetUVs(3, uv4); mesh.SetUVs(4, uv5);
            mesh.RecalculateNormals(); mesh.RecalculateBounds();
            return mesh;
        }

        public void Draw(CommandBuffer cb)
        {
            cb.DrawMesh(Terrain, Matrix4x4.identity, FleshMat, 0, 0);
            cb.DrawMesh(Fluid, Matrix4x4.identity, FluidMat, 0, 0);
        }

        public void Dispose()
        {
            Looks.Destroy(Terrain); Looks.Destroy(Fluid); Looks.Destroy(FleshMat); Looks.Destroy(FluidMat);
        }
    }

    /// <summary>Shared look helpers: materials from the hand-written shaders in Resources, global light and fog.</summary>
    public static class Looks
    {
        public static Material MakeMaterial(string shaderName, string name)
        {
            var sh = Shader.Find(shaderName);
            if (sh == null) throw new InvalidOperationException("shader not found: " + shaderName + " (expected under Assets/CellView/Resources)");
            return new Material(sh) { name = name, hideFlags = HideFlags.DontSave };
        }

        public static void Destroy(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o); else UnityEngine.Object.DestroyImmediate(o);
        }

        public static readonly Color Background = new Color(0.035f, 0.008f, 0.025f);

        /// <summary>Sets the shader globals our shaders light themselves with (they do not use Unity lights).</summary>
        public static void SetGlobals(float fogStart, float fogEnd)
        {
            Shader.SetGlobalVector("_CV_LightDir", new Vector4(-0.35f, 0.82f, 0.45f, 0f).normalized);
            Shader.SetGlobalColor("_CV_LightColor", new Color(1.0f, 0.86f, 0.82f));
            Shader.SetGlobalColor("_CV_Ambient", new Color(0.30f, 0.16f, 0.24f));
            Shader.SetGlobalColor("_CV_RimColor", new Color(1.0f, 0.45f, 0.55f));
            Shader.SetGlobalColor("_CV_FogColor", Background);
            Shader.SetGlobalVector("_CV_Fog", new Vector4(fogStart, fogEnd, 0.85f, 0f));
        }
    }
}
