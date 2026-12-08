using Cell.Sim.Game;
using UnityEngine;

namespace CellView
{
    /// <summary>Divine effects (V7): bioluminescent bursts for the game's powers (Cell.Sim.Game.Power), each its own colour and
    /// motion, and the moment of possession. A small static API for the game UI:
    /// <code>MiracleFx.Cast((int)Power.Heal, worldPoint, radius);   MiracleFx.Possessed(worldPoint);</code>
    /// Particles live in one pooled ring (<see cref="Pool"/>, at most <see cref="Effects.Cap"/> alive; the oldest is reused), are
    /// drawn by <see cref="CreatureRenderer"/> (Fill) with the same shapes as the resource vocabulary, and are purely visual: no
    /// call here reads or writes the simulation. Time is the viewer's animation clock (CreaturePopulation.Time), which
    /// CreatureRenderer.Fill passes in each frame (<see cref="Tick"/>).</summary>
    public static class MiracleFx
    {
        public static readonly Effects Pool = new Effects();
        /// <summary>Animation clock in seconds (set by CreatureRenderer.Fill every frame).</summary>
        public static float Now { get; private set; }
        public static int Casts { get; private set; }
        public const int MaxPerCast = 150;
        /// <summary>Particles farther than this from the camera are not drawn.</summary>
        public const float DrawRange = 420f;

        public static int Alive => Pool.Alive(Now);

        public static void Tick(float now)
        {
            if (now < Now - 0.5f) Clear();        // the viewer restarted (animation clock back to 0)
            Now = now;
        }

        public static void Clear() { Pool.Clear(); Casts = 0; }

        /// <summary>The effect of one divine power at a world point; radius = size of the blessed area (world units, 1..30).
        /// Power ids are <see cref="Power"/> as ints. Possess, Order and Release have no burst of their own (see <see cref="Possessed"/>).</summary>
        public static void Cast(int power, Vector3 at, float radius)
        {
            radius = Mathf.Clamp(radius, 1f, 30f);
            int n = Mathf.Clamp(30 + Mathf.RoundToInt(radius * 6f), 30, MaxPerCast);
            uint seed = Noise.Hash((uint)Casts, (uint)power + 17u);
            switch ((Power)power)
            {
                case Power.Nourish: Rain(n, at, radius, seed, ParticleVocab.Globule, new Vector4(1f, 0.8f, 0.2f, 1.5f), 0.17f); Orb(at, radius * 0.5f, new Vector4(1f, 0.78f, 0.2f, -0.55f), 0f, 2.2f); break;
                case Power.Hydrate: Rain(n, at, radius, seed, ParticleVocab.Glow, new Vector4(0.5f, 0.76f, 1f, -0.9f), 0.2f); Orb(at, radius * 0.45f, new Vector4(0.45f, 0.7f, 1f, -0.4f), 0.2f, 2.2f); break;
                case Power.Oxygenate: Rise(n, at, radius, seed, ParticleVocab.Bubble, new Vector4(0.3f, 0.62f, 1f, 1.6f), 0.2f, 3.5f); break;
                case Power.Heal: Rise(n, at, radius, seed, ParticleVocab.Globule, new Vector4(0.35f, 1f, 0.45f, 1.6f), 0.13f, 3f); Orb(at, radius * 0.5f, new Vector4(0.3f, 1f, 0.4f, -0.5f), 0f, 2.4f); break;
                case Power.Cleanse: Draw(n, at, radius, seed); break;
                case Power.Energise: Energise(n, at, radius, seed); break;
                case Power.Inspire: Inspire(at, radius, seed); break;
                case Power.Smite: Shrivel(n, at, radius, seed); break;
                case Power.Bless: Rise(n, at, radius, seed, ParticleVocab.Iridescent, new Vector4(1f, 1f, 1f, 1.8f), 0.12f, 2.2f, true); Orb(at, radius * 0.5f, new Vector4(0.95f, 0.9f, 1f, -0.35f), 0.1f, 2.6f); break;
                case Power.Possess: Possessed(at); return;
                default: return;
            }
            Casts++;
        }

        public static void Cast(Power power, Vector3 at, float radius) => Cast((int)power, at, radius);

        /// <summary>The moment a creature is possessed: motes of light gather from round it into its heart (the persistent halo
        /// round the possessed creature is drawn by the renderer from World.PossessedCell).</summary>
        public static void Possessed(Vector3 at)
        {
            uint seed = Noise.Hash((uint)Casts, 99u);
            for (int k = 0; k < 28; k++)
            {
                float an = Noise.U01(Noise.Hash((uint)k, seed)) * 6.2832f, d = 2.2f + 1.6f * Noise.U01(Noise.Hash((uint)k, seed + 1u));
                Emit(k * 0.025f, at + new Vector3(Mathf.Cos(an) * d, 0.2f + 1.2f * Noise.U01(Noise.Hash((uint)k, seed + 2u)), Mathf.Sin(an) * d), at + Vector3.up * 0.9f, new Vector4(1f, 0.92f, 0.65f, 1.8f), 0.9f, 0.1f, 0.3f, ParticleVocab.Globule);
            }
            Orb(at + Vector3.up * 0.8f, 1.1f, new Vector4(1f, 0.95f, 0.7f, -0.5f), 0.7f, 1.6f);
            Casts++;
        }

        // ---- shared helpers ----
        static float R(uint seed, int k, uint salt) => Noise.U01(Noise.Hash((uint)k, seed + salt));

        static void Emit(float delay, Vector3 a, Vector3 b, Vector4 col, float dur, float size, float arc, byte kind)
            => Pool.Emit(Now + delay, a, b, col, dur, kind == ParticleVocab.Glow ? size : size * 1.45f, arc, kind);

        static Vector3 InDisc(Vector3 at, float radius, uint seed, int k)
        {
            float an = R(seed, k, 1u) * 6.2832f, d = Mathf.Sqrt(R(seed, k, 2u)) * radius;
            return at + new Vector3(Mathf.Cos(an) * d, 0f, Mathf.Sin(an) * d);
        }

        static void Orb(Vector3 at, float size, Vector4 col, float delay, float dur) => Emit(delay, at + Vector3.up * 0.6f, at + Vector3.up * (0.6f + size * 0.3f), col, dur, size, 0f, ParticleVocab.Glow);

        /// <summary>Drops falling from above onto the area (nourish, hydrate).</summary>
        static void Rain(int n, Vector3 at, float radius, uint seed, byte kind, Vector4 col, float size)
        {
            for (int k = 0; k < n; k++)
            {
                var g = InDisc(at, radius, seed, k);
                float h = 3.5f + radius * 0.35f + 2f * R(seed, k, 3u);
                Emit(R(seed, k, 4u) * 1.1f, g + Vector3.up * h, g + Vector3.up * 0.3f, col, 0.9f + 0.7f * R(seed, k, 5u), size * (0.8f + 0.5f * R(seed, k, 6u)), 0f, kind);
            }
        }

        /// <summary>Particles rising from the ground over the area (oxygenate, heal, bless).</summary>
        static void Rise(int n, Vector3 at, float radius, uint seed, byte kind, Vector4 col, float size, float height, bool drift = false)
        {
            for (int k = 0; k < n; k++)
            {
                var g = InDisc(at, radius, seed, k) + Vector3.up * 0.2f;
                var top = g + Vector3.up * (height * (0.6f + 0.6f * R(seed, k, 3u))) + (drift ? new Vector3(R(seed, k, 7u) - 0.5f, 0f, R(seed, k, 8u) - 0.5f) * 2.5f : Vector3.zero);
                Emit(R(seed, k, 4u) * 1.3f, g, top, col, 1.4f + 1.2f * R(seed, k, 5u), size * (0.7f + 0.7f * R(seed, k, 6u)), drift ? 0.5f : 0f, kind);
            }
        }

        /// <summary>Cleanse: dark particles lifted out of the area and drawn away into the air.</summary>
        static void Draw(int n, Vector3 at, float radius, uint seed)
        {
            var away = at + new Vector3(0.6f, radius * 0.8f + 4.5f, -0.4f);
            for (int k = 0; k < n; k++)
            {
                var g = InDisc(at, radius, seed, k) + Vector3.up * (0.3f + 1.2f * R(seed, k, 3u));
                Emit(R(seed, k, 4u) * 1.0f, g, away + new Vector3(R(seed, k, 7u) - 0.5f, 0f, R(seed, k, 8u) - 0.5f) * 1.2f, new Vector4(0.34f, 0.16f, 0.4f, 0.8f), 1.5f + 1f * R(seed, k, 5u), 0.14f * (0.7f + 0.8f * R(seed, k, 6u)), 1.0f, ParticleVocab.Speck);
            }
            Orb(at, radius * 0.45f, new Vector4(0.5f, 0.9f, 0.85f, -0.3f), 0.6f, 2.2f);   // the cleared ground glows faintly
        }

        static Vector4 Dim(Vector4 c, float k) => new Vector4(c.x, c.y, c.z, c.w * k);

        static void Energise(int n, Vector3 at, float radius, uint seed)
        {
            var warm = new Vector4(1f, 0.88f, 0.45f, -0.9f);
            Orb(at, radius * 0.55f, warm, 0f, 1.2f); Orb(at, radius * 0.8f, Dim(warm, 0.7f), 0.35f, 1.4f); Orb(at, radius * 1.05f, Dim(warm, 0.45f), 0.7f, 1.5f);
            for (int k = 0; k < n; k++)    // light flows inwards to the inner glow
            {
                float an = R(seed, k, 1u) * 6.2832f, d = radius * (0.9f + 0.6f * R(seed, k, 2u));
                Emit(R(seed, k, 4u) * 0.9f, at + new Vector3(Mathf.Cos(an) * d, 0.3f + R(seed, k, 3u), Mathf.Sin(an) * d), at + Vector3.up * 0.7f, new Vector4(1f, 0.93f, 0.6f, 2f), 0.8f, 0.12f, 0.2f, ParticleVocab.Spark);
            }
        }

        static void Inspire(Vector3 at, float radius, uint seed)
        {
            var cols = new[] { new Vector4(1f, 0.3f, 0.75f, 2f), new Vector4(0.3f, 0.9f, 1f, 2f), new Vector4(1f, 0.85f, 0.3f, 2f) };
            for (int ring = 0; ring < 3; ring++)
                for (int k = 0; k < 28; k++)
                {
                    float an = k / 28f * 6.2832f, c = Mathf.Cos(an), s = Mathf.Sin(an);
                    Emit(ring * 0.4f, at + new Vector3(c * 0.3f, 0.5f, s * 0.3f), at + new Vector3(c * radius * (1f + 0.15f * ring), 0.5f, s * radius * (1f + 0.15f * ring)), cols[ring], 1.3f, 0.12f, 0f, ParticleVocab.Spark);
                }
        }

        static void Shrivel(int n, Vector3 at, float radius, uint seed)
        {
            for (int k = 0; k < n; k++)    // dark specks pull in and sink; a few dying embers
            {
                var g = InDisc(at, radius, seed, k) + Vector3.up * (0.2f + R(seed, k, 3u));
                bool ember = k % 6 == 0;
                Emit(R(seed, k, 4u) * 0.8f, g, at + new Vector3(0f, -0.15f, 0f), ember ? new Vector4(0.8f, 0.12f, 0.05f, 1.2f) : new Vector4(0.14f, 0.05f, 0.08f, 0.35f),
                    1.1f + 0.8f * R(seed, k, 5u), 0.15f * (0.7f + 0.8f * R(seed, k, 6u)), -0.3f, ember ? ParticleVocab.Globule : ParticleVocab.Speck);
            }
        }
    }
}
