using System.Text;

namespace Cell.Sim.Game
{
    /// <summary>K2 (GAMEPLAY.md C6): a creature's name is a pure function of the campaign seed and the creature's uid
    /// (Observer.Uid, kept across save and load by the game save). Original orc-like names built from short syllables: two or
    /// three syllables, a hard onset, a broad vowel, an optional rough coda. Deterministic, integer only, no shared state.</summary>
    public static class CreatureNames
    {
        static readonly string[] Onset = { "gr", "kr", "br", "dr", "z", "g", "k", "b", "d", "m", "n", "r", "sk", "sn", "th", "v", "gl", "zr", "h", "t" };
        static readonly string[] Vowel = { "a", "o", "u", "u", "a", "o", "e", "i", "au", "oo" };
        static readonly string[] Coda = { "", "", "", "k", "g", "z", "rk", "sh", "nd", "b", "th", "rg", "m", "x", "l" };
        static readonly string[] Tail = { "ak", "og", "uk", "ash", "uz", "ok", "ug", "ar", "oth", "ub", "ez", "um" };

        static ulong Mix(ulong x)
        {
            x += 0x9E3779B97F4A7C15UL;
            x = (x ^ (x >> 30)) * 0xBF58476D1CE4E5B9UL;
            x = (x ^ (x >> 27)) * 0x94D049BB133111EBUL;
            return x ^ (x >> 31);
        }

        /// <summary>The name of the creature with this uid in the campaign with this seed.</summary>
        public static string Of(ulong seed, long uid)
        {
            ulong h = Mix(Mix(seed ^ 0x0C5EEDUL) ^ (ulong)uid);
            int Take(int n) { int r = (int)(h % (ulong)n); h /= (ulong)n; return r; }
            var sb = new StringBuilder();
            int syll = 1 + Take(2);   // one or two inner syllables, then a tail
            for (int k = 0; k < syll; k++) { sb.Append(Onset[Take(Onset.Length)]); sb.Append(Vowel[Take(Vowel.Length)]); sb.Append(Coda[Take(Coda.Length)]); }
            sb.Append(Onset[Take(Onset.Length)]);
            sb.Append(Tail[Take(Tail.Length)]);
            sb[0] = char.ToUpperInvariant(sb[0]);
            return sb.ToString();
        }
    }
}
