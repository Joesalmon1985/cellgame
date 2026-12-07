using System;
using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Small chart textures for the organism panel (D4), redrawn only when the chronicle takes a new hourly sample
    /// (one Texture2D each, a reused pixel buffer; IMGUI then draws a single texture per chart, no per-frame allocation).</summary>
    public sealed class Charts : IDisposable
    {
        public const int W = 360, H = 96;
        public readonly Texture2D Lineage, Populations, Blood;
        readonly Color32[] px = new Color32[W * H];
        int version = -1;
        static readonly Color32 Back = new Color32(28, 8, 16, 235), Grid = new Color32(70, 30, 45, 255);

        /// <summary>Population lines: kernel type names and colours.</summary>
        public static readonly (string Type, Color Col)[] PopTypes =
        {
            ("GutLining", new Color(0.95f, 0.75f, 0.25f)), ("HeartMuscle", new Color(1f, 0.3f, 0.35f)), ("Neuron", new Color(0.5f, 0.8f, 1f)),
            ("RedCell", new Color(0.9f, 0.2f, 0.2f)), ("FatCell", new Color(1f, 0.95f, 0.6f)), ("LiverCell", new Color(0.7f, 0.45f, 0.2f)),
        };
        public static readonly (string Name, Color Col)[] BloodSeries =
        {
            ("oxygen", new Color(0.4f, 0.6f, 1f)), ("glucose", new Color(1f, 0.85f, 0.3f)), ("amino acids", new Color(0.5f, 1f, 0.5f)),
            ("fatty acids", new Color(1f, 0.55f, 0.2f)), ("stored fat", new Color(1f, 1f, 0.85f)),
        };

        public Charts()
        {
            Lineage = Make("lineage chart"); Populations = Make("population chart"); Blood = Make("blood chart");
        }

        static Texture2D Make(string name) => new Texture2D(W, H, TextureFormat.RGBA32, false) { name = name, hideFlags = HideFlags.DontSave, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };

        /// <summary>Redraws if the chronicle has a new sample.</summary>
        public void Update(Chronicle ch)
        {
            if (ch.Version == version) return;
            version = ch.Version;
            int n = ch.SampleTicks.Count;
            // 1. lineage shares of the target tissue: stacked area, variant (purple) at the bottom, reference (green), other (grey)
            Clear();
            if (ch.Evo && ch.TargetType >= 0)
                for (int x = 0; x < W; x++)
                {
                    int k = Idx(x, n); if (k < 0) continue;
                    var l = ch.TargetLineage[k];
                    int tot = l[0] + l[1] + l[2] + l[3];
                    if (tot <= 0) { for (int y = 0; y < H; y++) px[y * W + x] = new Color32(10, 4, 6, 255); continue; }
                    int y2 = l[2] * H / tot, y1 = y2 + l[1] * H / tot;
                    for (int y = 0; y < H; y++)
                        px[y * W + x] = y < y2 ? (Color32)CreatureOverlay.VariantPurple : y < y1 ? (Color32)CreatureOverlay.ReferenceGreen : (Color32)(CreatureOverlay.Untracked * 0.8f);
                }
            Lineage.SetPixels32(px); Lineage.Apply(false);
            // 2. populations against their tick-0 counts (Ledger.Count0), 0..2x
            Clear();
            foreach (var (type, col) in PopTypes)
            {
                int t = EvoSetupType(ch.W, type); if (t < 0) continue;
                int c0 = ch.W.Ledger.Count0[t]; if (c0 <= 0) continue;
                PlotLine(n, k => ch.TypeCounts[k][t] / (float)c0 / 2f, col);
            }
            HLine(0.5f);
            Populations.SetPixels32(px); Populations.Apply(false);
            // 3. arterial levels and stored fat against their tick-0 values, 0..2x
            Clear();
            PlotLine(n, k => Ratio(ch.ArtO2[k], ch.O20), BloodSeries[0].Col);
            PlotLine(n, k => Ratio(ch.ArtGlucose[k], ch.Glucose0), BloodSeries[1].Col);
            PlotLine(n, k => Ratio(ch.ArtAmino[k], ch.Amino0), BloodSeries[2].Col);
            PlotLine(n, k => Ratio(ch.ArtFatty[k], ch.Fatty0), BloodSeries[3].Col);
            PlotLine(n, k => Ratio(ch.StoredFat[k], ch.Fat0), BloodSeries[4].Col);
            HLine(0.5f);
            Blood.SetPixels32(px); Blood.Apply(false);
        }

        static float Ratio(float v, float v0) => v0 > 0 ? v / v0 / 2f : 0f;

        static int EvoSetupType(World w, string name) => Cell.Sim.Scenarios.EvoSetup.TypeByName(w.Reg, name);

        /// <summary>Sample index for a pixel column: the whole run so far spans the chart width.</summary>
        static int Idx(int x, int n) => n <= 0 ? -1 : Mathf.Min(n - 1, x * n / W);

        void Clear()
        {
            for (int i = 0; i < px.Length; i++) px[i] = Back;
            for (int g = 1; g < 4; g++) { int y = g * H / 4; for (int x = 0; x < W; x++) px[y * W + x] = Grid; }
        }

        void HLine(float v) { int y = Mathf.Clamp((int)(v * (H - 1)), 0, H - 1); for (int x = 0; x < W; x += 3) px[y * W + x] = new Color32(160, 120, 130, 255); }

        void PlotLine(int n, Func<int, float> f, Color col)
        {
            if (n <= 0) return;
            Color32 c = col; int prev = -1;
            for (int x = 0; x < W; x++)
            {
                int k = Idx(x, n);
                int y = Mathf.Clamp((int)(Mathf.Clamp01(f(k)) * (H - 1)), 0, H - 1);
                int a = prev < 0 ? y : Mathf.Min(prev, y), b = prev < 0 ? y : Mathf.Max(prev, y);
                for (int yy = a; yy <= b; yy++) { px[yy * W + x] = c; if (yy + 1 < H) px[(yy + 1) * W + x] = c; }
                prev = y;
            }
        }

        public void Dispose() { Looks.Destroy(Lineage); Looks.Destroy(Populations); Looks.Destroy(Blood); }
    }
}
