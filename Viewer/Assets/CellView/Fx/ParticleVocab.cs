using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>The viewer's resource vocabulary (V7): what each kind of moving matter looks like, one shape and colour each.
    /// O2 blue bubbles; glucose gold globules; amino acids linked beads; fatty acids amber droplets; water translucent blue;
    /// signals coloured pulses (sparks); waste (urea, CO2, lactate) dark irregular specks; ATP is not a thing that crosses
    /// membranes: it shows as the inner glow of the creature (CreatureLook.Glow, from World.Inv[ATP]). All shapes are spheres
    /// scaled and rotated by <see cref="Shape"/>, so one mesh and one material draw the lot.</summary>
    public static class ParticleVocab
    {
        public const byte Droplet = 0, Spark = 1, Pathogen = 2, Bubble = 3, Globule = 4, Beads = 5, Amber = 6, Speck = 7, Glow = 8, Iridescent = 9;

        public static byte KindOfSubstance(int s)
        {
            switch (s)
            {
                case S.O2: return Bubble;
                case S.Glucose: return Globule;
                case S.AminoAcid: return Beads;
                case S.FattyAcid: return Amber;
                case S.Water: return Glow;
                case S.Urea: case S.CO2: case S.Lactate: return Speck;
                default: return Droplet;
            }
        }

        public static string NameOfKind(byte k)
        {
            switch (k)
            {
                case Spark: return "coloured pulse"; case Pathogen: return "dark speck"; case Bubble: return "blue bubble"; case Globule: return "gold globule";
                case Beads: return "linked beads"; case Amber: return "amber droplet"; case Speck: return "dark irregular speck"; case Glow: return "translucent drop";
                case Iridescent: return "iridescent shimmer"; default: return "mote";
            }
        }

        /// <summary>Colour (rgb) and strength (a; negative = translucent) of a pool substance.</summary>
        public static Vector4 ColorOfSubstance(int s)
        {
            switch (s)
            {
                case S.O2: return new Vector4(0.3f, 0.62f, 1.0f, 1.3f);            // luminous blue bubbles
                case S.Glucose: return new Vector4(1.0f, 0.8f, 0.18f, 1.2f);       // gold globules
                case S.AminoAcid: return new Vector4(0.55f, 0.85f, 0.4f, 0.9f);    // green-white beads on a thread
                case S.FattyAcid: return new Vector4(1.0f, 0.5f, 0.08f, 1.0f);     // amber droplets
                case S.Water: return new Vector4(0.5f, 0.75f, 1.0f, -0.8f);        // translucent blue
                case S.Urea: return new Vector4(0.2f, 0.15f, 0.08f, 0.35f);        // dark, discoloured specks
                case S.CO2: return new Vector4(0.16f, 0.16f, 0.2f, 0.3f);
                case S.Lactate: return new Vector4(0.28f, 0.1f, 0.14f, 0.4f);      // dark red-brown specks
                case S.Mineral: return new Vector4(0.75f, 0.75f, 0.7f, 0.45f);
                default: return new Vector4(0.8f, 0.8f, 0.8f, 0.6f);
            }
        }

        public static Vector3 Hsv(float h, float s, float v) { var c = Color.HSVToRGB(Mathf.Repeat(h, 1f), s, v); return new Vector3(c.r, c.g, c.b); }

        /// <summary>Scale, rotation and colour of one particle at time u (0..1 of its flight) from its kind and index.</summary>
        public static void Shape(byte kind, int i, float now, float u, float sz, Vector3 dir, ref Vector3 pos, out Quaternion rot, out Vector3 scale, ref Vector4 col)
        {
            rot = Quaternion.identity;
            switch (kind)
            {
                case Spark:   // coloured pulse: a streak along its flight
                    rot = dir.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(dir) : Quaternion.identity; scale = new Vector3(sz, sz, sz * 2.6f); break;
                case Bubble:  // round and bright, rising a little on a wobble
                    pos += new Vector3(Mathf.Sin(now * 4f + i) * 0.05f, 0.18f * u, Mathf.Cos(now * 3.3f + i) * 0.05f); scale = Vector3.one * (sz * 1.3f); break;
                case Globule: scale = Vector3.one * (sz * 1.15f); break;
                case Amber: scale = new Vector3(sz * 0.8f, sz * 1.4f, sz * 0.8f); break;     // a teardrop
                case Glow: scale = Vector3.one * (sz * 1.1f); break;
                case Speck:
                case Pathogen:  // dark and irregular: a different squashed, tumbling ellipsoid per particle
                {
                    float a = Noise.U01(Noise.Hash((uint)i, 11u)), b = Noise.U01(Noise.Hash((uint)i, 12u)), c = Noise.U01(Noise.Hash((uint)i, 13u));
                    rot = Quaternion.Euler(a * 360f + now * 40f * b, b * 360f, c * 360f);
                    scale = new Vector3(sz * (0.6f + 0.9f * a), sz * (0.35f + 0.5f * b), sz * (0.5f + 0.8f * c));
                    break;
                }
                case Iridescent:
                {
                    var rgb = Hsv(i * 0.137f + now * 0.45f + u * 0.5f, 0.55f, 1f);
                    col = new Vector4(rgb.x, rgb.y, rgb.z, col.w); scale = Vector3.one * sz; break;
                }
                default: scale = new Vector3(sz, sz * 0.8f, sz); break;
            }
        }
    }
}
