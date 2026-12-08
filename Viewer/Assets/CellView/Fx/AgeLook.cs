using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Visible old age (V7): the irreversible wear of a cell (World.WearOf, 0..Budget.DamageMax; senescent from
    /// Budget.LifeSenescentWear, when it stops dividing) shown subtly: greyer, paler skin, a slower and more stooped posture,
    /// a dimmer glow. Every output is a smooth, monotonic function of wear alone (tests assert it). Organ faces read the
    /// mean wear of their residents the same way. Cosmetic: read only.</summary>
    public static class AgeLook
    {
        /// <summary>Wear as 0..1 of the lethal level.</summary>
        public static float Of(int wear) => Mathf.Clamp01(wear / (float)Budget.DamageMax);

        /// <summary>Share added to pallor (greying of the skin): up to 0.65 at lethal wear.</summary>
        public static float Pallor(int wear) { float a = Of(wear); return 0.65f * a * (0.5f + 0.5f * a); }
        /// <summary>Added to the posture slump: stoop and slower animation (the shader's lively = 1 - 0.6 slump).</summary>
        public static float Stoop(int wear) { float a = Of(wear); return 0.5f * a; }
        /// <summary>Multiplier of the glow (organ glow and eyes).</summary>
        public static float Glow(int wear) => 1f - 0.5f * Of(wear);
        /// <summary>Multiplier of the walking and swimming motion amplitude (an old creature moves less).</summary>
        public static float Gait(int wear) => 1f - 0.35f * Of(wear);
        /// <summary>True from the wear at which cells no longer divide.</summary>
        public static bool Senescent(int wear) => wear >= Budget.LifeSenescentWear;

        /// <summary>Applies the ageing to a creature's look (after CreatureLook.FromKernel).</summary>
        public static void Apply(int wear, ref CreatureLook look)
        {
            if (wear <= 0) return;
            look.P0.z = Mathf.Clamp01(look.P0.z + Pallor(wear));
            look.NeedP.z = Mathf.Clamp01(look.NeedP.z + Stoop(wear));
            float g = Glow(wear);
            look.Glow = new Vector4(look.Glow.x * g, look.Glow.y * g, look.Glow.z * g, look.Glow.w * (0.5f + 0.5f * g));
            look.P1.z *= Gait(wear);
        }

        /// <summary>Organ face from the mean wear of the region's residents (0 when none): heavier lids, a downturned mouth, lower
        /// brows, paler skin, dimmer eyes, a slightly smaller face.</summary>
        public static void Organ(float meanWear, ref CreatureLook look, ref float size)
        {
            float a = Of(Mathf.RoundToInt(meanWear));
            if (a <= 0f) return;
            var F = look.Face;
            F.z = Mathf.Clamp01(F.z + 0.4f * a); F.w = Mathf.Clamp(F.w - 0.35f * a, -1f, 1f); F.x = Mathf.Clamp(F.x - 0.25f * a, -1f, 1f); F.y = Mathf.Clamp(F.y + 0.15f * a, -1f, 1f);
            look.Face = F;
            look.P0.z = Mathf.Clamp01(look.P0.z + Pallor(Mathf.RoundToInt(meanWear)) * 1.2f);
            look.Glow.w *= 1f - 0.4f * a;
            size *= 1f - 0.08f * a;
        }
    }
}
