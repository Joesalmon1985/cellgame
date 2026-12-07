namespace Cell.Sim
{
    /// <summary>Own copy of xoshiro256** seeded through splitmix64. Deterministic across platforms; no System.Random.</summary>
    public struct Rng
    {
        public ulong S0, S1, S2, S3;

        public static Rng Create(ulong seed)
        {
            var r = new Rng();
            ulong x = seed;
            r.S0 = SplitMix(ref x); r.S1 = SplitMix(ref x); r.S2 = SplitMix(ref x); r.S3 = SplitMix(ref x);
            if ((r.S0 | r.S1 | r.S2 | r.S3) == 0) r.S0 = 1;
            return r;
        }

        static ulong SplitMix(ref ulong x)
        {
            ulong z = (x += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        static ulong Rotl(ulong x, int k) => (x << k) | (x >> (64 - k));

        public ulong NextU64()
        {
            ulong result = Rotl(S1 * 5, 7) * 9;
            ulong t = S1 << 17;
            S2 ^= S0; S3 ^= S1; S1 ^= S2; S0 ^= S3; S2 ^= t; S3 = Rotl(S3, 45);
            return result;
        }

        /// <summary>Uniform in [0, n) for n &gt; 0 (multiply-shift; bias negligible for n &lt; 2^32).</summary>
        public int NextInt(int n) => n <= 1 ? 0 : (int)(((NextU64() >> 32) * (ulong)n) >> 32);
        public long NextLong(long n) => n <= 1 ? 0 : (long)(NextU64() % (ulong)n);
    }
}
