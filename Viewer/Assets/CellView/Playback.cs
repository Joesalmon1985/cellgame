using UnityEngine;

namespace CellView
{
    /// <summary>Presentation tier of a playback speed (V6 P4): how kernel events are presented.
    /// Slow: every transition plays completely. Medium: shortened. Fast: aggregated or dropped, positions reconciled.</summary>
    public enum PlayTier : byte { Slow = 0, Medium = 1, Fast = 2 }

    /// <summary>The playback speed table and the timing rules that depend on it (V6 P1 to P3). Simulation clock: kernel ticks per
    /// real second, set by the speed. Animation clock: real time, never scaled by the speed (breathing, faces, gait and every
    /// transition run in real seconds). A tick's transitions are presented across the interval until the next tick, capped
    /// per action so a creature finishes its gesture and then idles.</summary>
    public static class Playback
    {
        /// <summary>Kernel ticks per real second for each speed index; the last entry (-1) is "max": step until the time box is
        /// used. One tick is one simulated minute. Configurable: edit this table (labels and keys follow it).</summary>
        public static readonly float[] Speeds = { 0.05f, 0.1f, 0.25f, 0.5f, 1f, 4f, 15f, 60f, 240f, -1f };
        /// <summary>Start speed: x0.25, one tick every 4 real seconds; x1 and faster are one key away.</summary>
        public const int DefaultIndex = 2;
        /// <summary>Speeds up to this are Slow (complete transitions); up to MediumMax Medium (shortened); above Fast.</summary>
        public const float SlowMax = 1f, MediumMax = 15f;
        /// <summary>Longest presentation of one routine action (gesture), real seconds.</summary>
        public const float MaxActionSeconds = 2.5f;
        /// <summary>Longest presentation of one relocation, real seconds (slow tier).</summary>
        public const float MaxMoveSeconds = 3.5f;

        public static string Label(int i)
        {
            float s = Speeds[i];
            if (s < 0f) return "max";
            return "x" + (s < 1f ? s.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture) : s.ToString("0", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>Real seconds between ticks at a speed (0 for max).</summary>
        public static float Interval(float tps) => tps > 0f ? 1f / tps : 0f;

        public static PlayTier TierOf(float tps)
        {
            if (tps <= 0f) return PlayTier.Slow;            // paused: drain what is queued, completely
            if (tps <= SlowMax) return PlayTier.Slow;
            return tps <= MediumMax ? PlayTier.Medium : PlayTier.Fast;
        }

        /// <summary>Presentation time for one routine action: across the tick interval at slow speeds (at least half the
        /// action's base time, at most MaxActionSeconds), shortened at higher speeds.</summary>
        public static float ActionSeconds(float baseSeconds, float tps)
        {
            if (tps <= 0f) return baseSeconds;
            if (tps <= SlowMax) return Mathf.Clamp(Interval(tps) * 0.8f, baseSeconds * 0.5f, Mathf.Max(baseSeconds, MaxActionSeconds));
            return baseSeconds * Mathf.Clamp(2f / Mathf.Sqrt(tps), 0.4f, 1f);
        }

        /// <summary>Time budget for one relocation: most of the interval at slow speeds (capped), a fraction of it above.</summary>
        public static float MoveBudget(float tps)
        {
            if (tps <= 0f) return 1.5f;
            return Mathf.Clamp(Interval(tps) * 0.85f, 0.05f, MaxMoveSeconds);
        }

        /// <summary>Fastest channel travel the viewer shows, units per real second (blood riders and other circulating agents).</summary>
        public static float MaxChannelSpeed(float tps)
        {
            if (tps <= 0.5f) return 60f;
            if (tps <= SlowMax) return 90f;
            return tps <= MediumMax ? 120f : 160f;
        }
    }
}
