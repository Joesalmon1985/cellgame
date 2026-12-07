namespace CellView
{
    /// <summary>Deterministic hash and value noise for the cosmetic landscape and idles (no UnityEngine.Random, no wall clock).</summary>
    public static class Noise
    {
        public static uint Hash(uint x)
        {
            x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16;
            return x;
        }

        public static uint Hash(uint a, uint b) => Hash(a * 0x9E3779B1U ^ Hash(b + 0x632BE5ABU));
        public static uint Hash(uint a, uint b, uint c) => Hash(Hash(a, b) ^ (c * 0x85EBCA77U));

        /// <summary>[0, 1).</summary>
        public static float U01(uint h) => (h >> 8) * (1f / 16777216f);

        public static float U01(long uid, uint salt) => U01(Hash((uint)uid ^ (uint)(uid >> 32) * 0x27D4EB2FU, salt));

        static float Lattice(int x, int y, uint seed) => U01(Hash((uint)x, (uint)y, seed)) * 2f - 1f;

        /// <summary>Smooth 2D value noise in [-1, 1].</summary>
        public static float Value(float x, float y, uint seed)
        {
            int ix = FloorToInt(x), iy = FloorToInt(y);
            float fx = x - ix, fy = y - iy;
            float ux = fx * fx * (3f - 2f * fx), uy = fy * fy * (3f - 2f * fy);
            float a = Lattice(ix, iy, seed), b = Lattice(ix + 1, iy, seed), c = Lattice(ix, iy + 1, seed), d = Lattice(ix + 1, iy + 1, seed);
            return (a + (b - a) * ux) + ((c + (d - c) * ux) - (a + (b - a) * ux)) * uy;
        }

        /// <summary>Fractal value noise, roughly [-1, 1].</summary>
        public static float Fbm(float x, float y, uint seed, int octaves)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            for (int o = 0; o < octaves; o++)
            {
                sum += Value(x, y, seed + (uint)o * 1013U) * amp; norm += amp;
                x = x * 2.03f + 17.1f; y = y * 2.03f - 9.7f; amp *= 0.5f;
            }
            return sum / norm;
        }

        /// <summary>Periodic 1D noise on a circle (angle in radians), [-1, 1].</summary>
        public static float Ring(float angle, float freq, uint seed)
        {
            float x = (float)System.Math.Cos(angle) * freq, y = (float)System.Math.Sin(angle) * freq;
            return Fbm(x + 50f, y + 50f, seed, 3);
        }

        static int FloorToInt(float v) { int i = (int)v; return v < i ? i - 1 : i; }
    }
}
