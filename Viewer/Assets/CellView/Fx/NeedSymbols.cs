using Cell.Sim;
using UnityEngine;

namespace CellView
{
    public enum NeedSym : byte { None = 0, Energy, Oxygen, Hunger, Damage, Plenty, Growth }

    /// <summary>What a creature's need symbol is chosen from: ratios of real kernel values (see <see cref="NeedSymbols.Read"/>).
    /// A negative ratio means the type has no such level (not checked).</summary>
    public struct NeedInputs
    {
        public float Atp;      // World.Inv[ATP] / the type's design ATP (TypeBudget.Start)
        public float O2;       // World.Inv[O2] / the type's design O2 (what its type needs)
        public float Body;     // World.BodyPermille / 1000 (1 = at design)
        public float Food;     // World.Inv[Glucose + AminoAcid + FattyAcid] / the type's design amounts
        public float Damage;   // (World.DamageOf - World.WearOf) / Budget.DamageMax: injury, not age
        public bool Juvenile;  // World.CMature == 0
    }

    /// <summary>Need symbols (V7): a small organic thought bubble above a creature for its most pressing need, from real state:
    /// low energy (an ember dimming), low oxygen (bubbles going dark), hunger (an empty ring of gold), damage (a crimson splinter),
    /// plenty (a full gold heap), growth (a green sprout, juveniles). Shown at close zoom for a bounded number of creatures, and
    /// always for the selected creature and the possessed creature. Read only.</summary>
    public static class NeedSymbols
    {
        public const float AtpLow = 0.45f, O2Low = 0.55f, BodyLow = 0.9f, FoodLow = 0.3f, FoodRich = 1.4f, DamageMin = 0.06f;
        public const float NearRange = 20f;      // camera distance for the ordinary (unselected) creatures
        public const int MaxShown = 40;          // ordinary creatures with a bubble at once (selected and possessed come on top)

        /// <summary>The symbol and its severity 0..1 (how strong the need is; plenty and growth are mild). Needs outrank growth and
        /// growth outranks plenty. None when the creature has nothing pressing.</summary>
        public static NeedSym Pick(in NeedInputs i, out float severity)
        {
            NeedSym best = NeedSym.None; float bs = 0f;
            void Try(NeedSym s, float sev) { if (sev > bs) { bs = sev; best = s; } }
            if (i.Damage >= DamageMin) Try(NeedSym.Damage, 0.4f + 0.6f * Mathf.Clamp01(i.Damage / 0.4f));
            if (i.Atp >= 0f && i.Atp < AtpLow) Try(NeedSym.Energy, 0.4f + 0.6f * (AtpLow - i.Atp) / AtpLow);
            if (i.O2 >= 0f && i.O2 < O2Low) Try(NeedSym.Oxygen, 0.4f + 0.6f * (O2Low - i.O2) / O2Low);
            if (!i.Juvenile && i.Body < BodyLow) Try(NeedSym.Hunger, 0.4f + 0.6f * Mathf.Clamp01((BodyLow - i.Body) / 0.4f));
            if (i.Food >= 0f && i.Food < FoodLow) Try(NeedSym.Hunger, 0.4f + 0.6f * (FoodLow - i.Food) / FoodLow);
            if (i.Juvenile) Try(NeedSym.Growth, 0.35f);
            if (i.Food >= FoodRich && (i.Atp < 0f || i.Atp >= 0.9f)) Try(NeedSym.Plenty, 0.3f);
            severity = bs;
            return best;
        }

        /// <summary>Reads the inputs from the kernel for one live cell.</summary>
        public static NeedInputs Read(World w, int s, in NeedLevels lv, TypeDef td)
        {
            var B = td != null ? td.B : null; int b = s * World.CS;
            var i = new NeedInputs { Atp = -1f, O2 = -1f, Body = 1f, Food = -1f };
            if (lv.AtpNorm > 0) i.Atp = w.Inv[b + S.ATP] / (float)lv.AtpNorm;
            if (lv.O2Norm > 0 && lv.O2Crit > 0) i.O2 = w.Inv[b + S.O2] / (float)lv.O2Norm;
            if (B != null && B.BodyAA > 0 && B.BodyFA > 0) i.Body = w.BodyPermille(s) / 1000f;
            if (B != null)
            {
                float f0 = NeedLevels.Start(B, S.Glucose) + NeedLevels.Start(B, S.AminoAcid) + NeedLevels.Start(B, S.FattyAcid);
                if (f0 > 0f) i.Food = (w.Inv[b + S.Glucose] + w.Inv[b + S.AminoAcid] + w.Inv[b + S.FattyAcid]) / f0;
            }
            i.Damage = Mathf.Max(0, w.DamageOf(s) - w.WearOf(s)) / (float)Budget.DamageMax;   // wear is never recoverable damage: it is old age (AgeLook)
            i.Juvenile = w.CMature[s] == 0;
            return i;
        }

        static readonly Vector4 Shell = new Vector4(0.85f, 0.92f, 1f, -0.5f);
        static readonly Vector4 Dark = new Vector4(0.08f, 0.05f, 0.1f, 0.25f);

        /// <summary>Number of particle instances a symbol uses at most (for cap planning).</summary>
        public const int MaxInstances = 14;

        /// <summary>Draws one bubble centred at `at`: x along `right`, y along `up`; u = unit size in world units; t = time.</summary>
        public static void Draw(FxBuffer fx, NeedSym sym, float sev, Vector3 at, Vector3 right, Vector3 up, Vector3 toEye, float u, float t)
        {
            if (sym == NeedSym.None) return;
            var id = Quaternion.identity;
            Vector3 P(float x, float y, float z = 0f) => at + right * (x * u) + up * (y * u) + toEye * (z * u);
            Vector3 S3(float x, float y, float z) => new Vector3(x, y, z) * u;
            fx.Add(at, id, Vector3.one * (u * 1.9f), Shell);                                   // the thought bubble
            float pulse = 0.5f + 0.5f * Mathf.Sin(t * 5f);
            switch (sym)
            {
                case NeedSym.Energy:   // an ember that is going out: smaller and dimmer the lower the ATP
                {
                    float k = 1f - 0.6f * sev;
                    fx.Add(P(0f, 0f, 0.2f), id, S3(0.55f * k, 0.55f * k, 0.55f * k), new Vector4(1f, 0.55f, 0.15f, (0.5f + 1.1f * k) * (0.7f + 0.3f * pulse)));
                    for (int a = 0; a < 3; a++) { float an = a * 2.094f + 0.5f; fx.Add(P(Mathf.Cos(an) * 0.75f, Mathf.Sin(an) * 0.75f, 0.2f), id, S3(0.13f, 0.13f, 0.13f), Dark); }
                    break;
                }
                case NeedSym.Oxygen:   // three bubbles; the lower the O2 the fewer are lit
                {
                    int lit = Mathf.Clamp(Mathf.CeilToInt(3f * (1f - sev)), 1, 3);
                    var pos = new[] { new Vector2(-0.45f, -0.3f), new Vector2(0.45f, -0.3f), new Vector2(0f, 0.45f) };
                    for (int b = 0; b < 3; b++)
                        fx.Add(P(pos[b].x, pos[b].y + (b < lit ? 0.05f * Mathf.Sin(t * 3f + b) : 0f), 0.2f), id, S3(0.36f, 0.36f, 0.36f),
                            b < lit ? new Vector4(0.3f, 0.62f, 1f, 1.5f) : new Vector4(0.12f, 0.2f, 0.35f, 0.3f));
                    break;
                }
                case NeedSym.Hunger:   // an empty ring of gold: nothing in the middle
                {
                    for (int a = 0; a < 6; a++) { float an = a * 1.0472f + t * 0.4f; fx.Add(P(Mathf.Cos(an) * 0.68f, Mathf.Sin(an) * 0.68f, 0.2f), id, S3(0.2f, 0.2f, 0.2f), new Vector4(1f, 0.78f, 0.2f, 0.5f + 0.5f * (1f - sev) + 0.3f * pulse)); }
                    break;
                }
                case NeedSym.Plenty:   // the ring and a full gold globule at its heart
                {
                    for (int a = 0; a < 6; a++) { float an = a * 1.0472f + t * 0.4f; fx.Add(P(Mathf.Cos(an) * 0.7f, Mathf.Sin(an) * 0.7f, 0.2f), id, S3(0.19f, 0.19f, 0.19f), new Vector4(1f, 0.8f, 0.2f, 1.3f)); }
                    fx.Add(P(0f, 0f, 0.2f), id, S3(0.5f, 0.5f, 0.5f), new Vector4(1f, 0.82f, 0.22f, 1.6f + 0.3f * pulse));
                    break;
                }
                case NeedSym.Damage:   // a crimson splinter: two crossing shards and a dark wound at the crossing
                {
                    fx.Add(P(0f, 0f, 0.2f), Quaternion.Euler(0f, 0f, 35f), S3(0.2f, 0.95f, 0.2f), new Vector4(1f, 0.2f, 0.18f, 1.2f + 0.5f * pulse));
                    fx.Add(P(0f, 0f, 0.25f), Quaternion.Euler(0f, 0f, -50f), S3(0.18f, 0.8f, 0.18f), new Vector4(1f, 0.3f, 0.2f, 1.2f));
                    fx.Add(P(0f, 0f, 0.4f), id, S3(0.2f, 0.2f, 0.2f), Dark);
                    break;
                }
                case NeedSym.Growth:   // a green sprout: a stem and two leaves
                {
                    fx.Add(P(0f, -0.1f, 0.2f), id, S3(0.12f, 0.6f, 0.12f), new Vector4(0.4f, 0.85f, 0.3f, 1.2f));
                    fx.Add(P(-0.3f, 0.3f, 0.2f), Quaternion.Euler(0f, 0f, 50f), S3(0.45f, 0.17f, 0.15f), new Vector4(0.45f, 1f, 0.4f, 1.4f));
                    fx.Add(P(0.3f, 0.45f, 0.2f), Quaternion.Euler(0f, 0f, -50f), S3(0.45f, 0.17f, 0.15f), new Vector4(0.5f, 1f, 0.45f, 1.4f));
                    break;
                }
            }
        }
    }
}
