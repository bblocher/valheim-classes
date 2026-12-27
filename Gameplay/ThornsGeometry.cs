using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The shape of the briars that wrap a character carrying Druid Thorns: three interwoven woody vines
    /// spiralling around the body, with sharp thorns standing out from them.
    /// It only does math in the character's own space, so it never touches the scene.
    /// </summary>
    internal static class ThornsGeometry
    {
        /// <summary>Number of vines.</summary>
        internal const int Vines = 3;

        private const int Sides = 6;
        private const int Knots = 72;

        /// <summary>One briar vine.</summary>
        internal sealed class Vine
        {
            /// <summary>The path from the lower end to the upper tip, in character space.</summary>
            internal Vector3[] Path;

            /// <summary>Outward direction at each knot, away from the body axis.</summary>
            internal Vector3[] Out;

            /// <summary>Thickness at the lower end.</summary>
            internal float Girth;

            /// <summary>Seconds before this vine starts to grow.</summary>
            internal float Delay;

            /// <summary>Offset for the thorn directions and the breathing.</summary>
            internal float Phase;
        }

        private static Vector3 Axis(int direction)
        {
            return direction == 0 ? Vector3.right : direction == 2 ? Vector3.forward : Vector3.up;
        }

        /// <summary>
        /// Lays out the briars around a capsule that stands for the body.
        /// </summary>
        /// <param name="center">Capsule center, in character space.</param>
        /// <param name="direction">Capsule axis: 0 is x, 1 is y, 2 is z.</param>
        /// <param name="radius">Capsule radius.</param>
        /// <param name="height">Capsule height, including its rounded ends.</param>
        /// <param name="upright">True for a standing body such as a player, where the wrap stays below the shoulders and head.</param>
        /// <param name="seed">Varies the spiral.</param>
        /// <returns>The vines.</returns>
        internal static List<Vine> Briars(Vector3 center, int direction, float radius, float height, bool upright, int seed)
        {
            return Briars(center, direction, radius, radius, height, upright, seed);
        }

        /// <summary>
        /// Lays out the briars around a body whose cross-section may be wider one way than the other, such as a torso.
        /// </summary>
        /// <param name="center">Body center, in the space the briars are drawn in.</param>
        /// <param name="direction">Body axis: 0 is x, 1 is y, 2 is z.</param>
        /// <param name="radius">Half-width across the body, along the first cross axis.</param>
        /// <param name="depth">Half-width front to back, along the second cross axis.</param>
        /// <param name="height">Body height along its axis.</param>
        /// <param name="upright">True for a standing body such as a player, where the wrap stays below the shoulders and head.</param>
        /// <param name="seed">Varies the spiral.</param>
        /// <returns>The vines.</returns>
        internal static List<Vine> Briars(Vector3 center, int direction, float radius, float depth, float height, bool upright, int seed)
        {
            return Briars(center, direction, radius, depth, height, upright, seed, 0f);
        }

        /// <summary>
        /// Lays out the briars around a body whose cross-section may be wider one way than the other, with the vine thickness taken from a separate size.
        /// </summary>
        /// <param name="center">Body center, in the space the briars are drawn in.</param>
        /// <param name="direction">Body axis: 0 is x, 1 is y, 2 is z.</param>
        /// <param name="radius">Half-width across the body, along the first cross axis.</param>
        /// <param name="depth">Half-width front to back, along the second cross axis.</param>
        /// <param name="height">Body height along its axis.</param>
        /// <param name="upright">True for a standing body such as a player, where the wrap stays below the shoulders and head.</param>
        /// <param name="seed">Varies the spiral.</param>
        /// <param name="girthBasis">Half-size the vine thickness is scaled from, so a tighter wrap keeps its vine thickness. Zero uses the smaller of radius and depth.</param>
        /// <returns>The vines.</returns>
        internal static List<Vine> Briars(Vector3 center, int direction, float radius, float depth, float height, bool upright, int seed, float girthBasis)
        {
            System.Random random = new System.Random(seed);
            List<Vine> vines = new List<Vine>();
            Vector3 axis = Axis(direction);
            radius = Mathf.Max(0.08f, radius);
            depth = Mathf.Max(0.08f, depth);
            float slim = Mathf.Min(radius, depth);
            height = Mathf.Max(height, slim * 2f);

            // Standing bodies: hips to just under the shoulders. Other bodies: most of the capsule, clear of both ends.
            // A standing player without a usable spine: waist to chest.
            float low = upright ? 0.0f : -0.36f;
            float high = upright ? 0.22f : 0.34f;
            float from = height * low;
            float to = height * high;
            float span = Mathf.Max(0.2f, to - from);
            float turns = Mathf.Clamp(span / (slim * 0.8f), 2.2f, 4f);
            // Fine briar tendrils: under a centimeter in radius on a person, a little heavier on big beasts.
            float girth = Mathf.Clamp((girthBasis > 0f ? girthBasis : slim) * 0.044f, 0.008f, 0.028f);
            float gap = girth * 0.9f;

            Vector3 side = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 other = Vector3.Cross(axis, side).normalized;
            float start = (float)random.NextDouble() * 6.283f;

            for (int v = 0; v < Vines; v++)
            {
                Vine vine = new Vine
                {
                    Path = new Vector3[Knots],
                    Out = new Vector3[Knots],
                    Girth = girth * (v == 1 ? 0.88f : 1f),
                    Delay = v * 0.05f,
                    Phase = start + (v * 2.1f)
                };

                // Two vines climb one way and the third crosses them the other way, so they weave over and under.
                float sense = v == 1 ? -1f : 1f;
                float offset = start + (v * 6.283f / Vines);
                for (int k = 0; k < Knots; k++)
                {
                    float s = k / (float)(Knots - 1);
                    float angle = offset + (sense * s * turns * 6.283f);
                    Vector3 outward = (side * Mathf.Cos(angle)) + (other * Mathf.Sin(angle));
                    // Ends tuck in a little so the wrap looks tied off.
                    float tuck = 1f - (0.1f * Mathf.Pow(Mathf.Abs((s * 2f) - 1f), 3f));
                    float weave = 1f + (0.55f * Mathf.Sin((s * turns * 6.283f * Vines) + (v * 2.094f)));
                    // An oval cross-section: radius side to side, depth front to back.
                    Vector3 surface = (side * (Mathf.Cos(angle) * radius)) + (other * (Mathf.Sin(angle) * depth));
                    vine.Path[k] = center + (axis * Mathf.Lerp(from, to, s)) + (surface * tuck) + (outward * (gap + (girth * weave)));
                    vine.Out[k] = outward;
                }

                vines.Add(vine);
            }

            return vines;
        }

        private static Vector3 Sample(Vector3[] list, float u)
        {
            float at = Mathf.Clamp01(u) * (Knots - 1);
            int i = Mathf.Min((int)at, Knots - 2);
            return Vector3.Lerp(list[i], list[i + 1], at - i);
        }

        private static float Length(Vector3[] path)
        {
            float length = 0f;
            for (int i = 1; i < path.Length; i++)
            {
                length += Vector3.Distance(path[i - 1], path[i]);
            }

            return length;
        }

        /// <summary>
        /// Draws the briars as far as they have grown or unwound.
        /// </summary>
        /// <param name="vines">The vines.</param>
        /// <param name="time">Seconds since the wrap appeared.</param>
        /// <param name="unwind">0 while wrapped, rising to 1 as the briars unwind and thin away.</param>
        /// <param name="flash">0 normally, rising to 1 just after Thorns returns damage.</param>
        /// <param name="wood">Receives the vines.</param>
        /// <param name="thorns">Receives the thorns.</param>
        internal static void Build(List<Vine> vines, float time, float unwind, float flash, GroveGeometry.Sheet wood, GroveGeometry.Sheet thorns)
        {
            wood.Clear();
            thorns.Clear();
            float fade = 1f - Mathf.Clamp01(unwind);
            for (int n = 0; n < vines.Count; n++)
            {
                Vine vine = vines[n];
                float grow = Mathf.Clamp01((time - vine.Delay) / 0.35f);
                grow = 1f - ((1f - grow) * (1f - grow) * (1f - grow));
                // Unwinding draws each vine back toward its lower end.
                grow *= 1f - (Mathf.Clamp01(unwind) * Mathf.Clamp01(unwind));
                if (grow <= 0.02f || fade <= 0.02f)
                {
                    continue;
                }

                float breathe = 1f + (0.035f * Mathf.Sin((time * 1.7f) + vine.Phase));
                float length = Length(vine.Path);
                int rings = Mathf.Clamp(Mathf.CeilToInt(length * 14f), 12, 160);
                int first = wood.Points.Count;
                Vector3 normal = Vector3.zero;
                for (int r = 0; r <= rings; r++)
                {
                    float along = r / (float)rings;
                    float u = along * grow;
                    Vector3 point = Breathed(vine, u, breathe);
                    Vector3 tangent = (Breathed(vine, u + 0.015f, breathe) - Breathed(vine, u - 0.015f, breathe)).normalized;
                    if (r == 0)
                    {
                        normal = Sample(vine.Out, u);
                    }

                    normal = (normal - (tangent * Vector3.Dot(normal, tangent))).normalized;
                    Vector3 across = Vector3.Cross(tangent, normal);
                    float taper = 1f - (0.55f * Mathf.Pow(along, 2.2f));
                    float knots = 1f + (0.16f * Mathf.Sin((u * length * 38f) + vine.Phase));
                    float girth = vine.Girth * taper * knots * fade;
                    for (int s = 0; s <= Sides; s++)
                    {
                        float angle = s * 6.283185f / Sides;
                        Vector3 out1 = (normal * Mathf.Cos(angle)) + (across * Mathf.Sin(angle));
                        wood.Add(point + (out1 * girth), out1, s / (float)Sides, u * length * 1.4f);
                    }
                }

                for (int r = 0; r < rings; r++)
                {
                    for (int s = 0; s < Sides; s++)
                    {
                        int a = first + (r * (Sides + 1)) + s;
                        int b = a + Sides + 1;
                        wood.Face(a, a + 1, b);
                        wood.Face(a + 1, b + 1, b);
                    }
                }

                float spacing = Mathf.Max(0.045f, vine.Girth * 4f);
                int i = 0;
                for (float d = spacing * 0.5f; d < length * grow * 0.97f; d += spacing, i++)
                {
                    float u = d / length;
                    float open = Mathf.Clamp01(((grow * length) - d) / spacing) * fade;
                    Thorn(thorns, vine, u, breathe, open, flash, vine.Phase + (i * 2.399f), i);
                }
            }
        }

        private static Vector3 Breathed(Vine vine, float u, float breathe)
        {
            Vector3 point = Sample(vine.Path, u);
            Vector3 outward = Sample(vine.Out, u).normalized;
            return point + (outward * vine.Girth * (breathe - 1f) * 2f);
        }

        // A curved, sharp thorn standing out from the vine, mostly outward and a little along the vine.
        private static void Thorn(GroveGeometry.Sheet sheet, Vine vine, float u, float breathe, float open, float flash, float turn, int index)
        {
            if (open <= 0.02f)
            {
                return;
            }

            Vector3 point = Breathed(vine, u, breathe);
            Vector3 tangent = (Breathed(vine, u + 0.015f, breathe) - Breathed(vine, u - 0.015f, breathe)).normalized;
            Vector3 outward = Sample(vine.Out, u).normalized;
            Vector3 around = Vector3.Cross(tangent, outward).normalized;
            // Spread around the outer half of the vine so thorns face away from the body.
            float lean = Mathf.Sin(turn) * 1.05f;
            Vector3 way = ((outward * Mathf.Cos(lean)) + (around * Mathf.Sin(lean)) + (tangent * ((index % 2 == 0) ? 0.45f : -0.3f))).normalized;
            float size = vine.Girth * (index % 3 == 0 ? 4.6f : 3.4f) * open * (1f + (0.25f * flash));
            float wide = vine.Girth * 0.62f * open;
            Vector3 root = point + (way * vine.Girth * 0.5f);
            Vector3 bend = root + (way * size * 0.55f) - (tangent * size * 0.08f);
            Vector3 tip = root + (way * size) - (tangent * size * 0.3f);

            Vector3 one = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 two = Vector3.Cross(way, one).normalized;
            int first = sheet.Points.Count;
            const int corners = 4;
            for (int ring = 0; ring < 2; ring++)
            {
                Vector3 at = ring == 0 ? root : bend;
                float w = ring == 0 ? wide : wide * 0.5f;
                for (int c = 0; c < corners; c++)
                {
                    float angle = c * 6.283185f / corners;
                    Vector3 out1 = (one * Mathf.Cos(angle)) + (two * Mathf.Sin(angle));
                    sheet.Add(at + (out1 * w), out1, c * 0.25f, ring * 0.5f);
                }
            }

            sheet.Add(tip, way, 0.5f, 1f);
            for (int c = 0; c < corners; c++)
            {
                int next = (c + 1) % corners;
                sheet.Face(first + c, first + next, first + corners + c);
                sheet.Face(first + next, first + corners + next, first + corners + c);
                sheet.Face(first + corners + c, first + corners + next, first + (corners * 2));
            }
        }

        /// <summary>
        /// The painted surface of a briar vine or thorn, as red, green, and blue from 0 to 1.
        /// </summary>
        /// <param name="thorn">True for a thorn, false for the woody vine.</param>
        /// <param name="u">Around the vine or thorn.</param>
        /// <param name="v">Along it, from the base at 0 to the tip at 1.</param>
        /// <returns>The color.</returns>
        internal static Vector3 Paint(bool thorn, float u, float v)
        {
            float grain = Mathf.Sin((u * 6.283f * 4f) + (Mathf.Sin(v * 6.283f * 3f) * 1.8f));
            float fine = Mathf.Sin((u * 6.283f * 11f) + (v * 6.283f * 5f));
            if (thorn)
            {
                // Dark green base rising to a pale, sharp tip.
                return Vector3.Lerp(new Vector3(0.2f, 0.3f, 0.08f), new Vector3(0.78f, 0.74f, 0.42f), Mathf.Pow(Mathf.Clamp01(v), 1.3f));
            }

            Vector3 bark = new Vector3(0.2f, 0.27f, 0.09f) * (1f + (grain * 0.22f) + (fine * 0.1f));
            return Vector3.Lerp(bark, new Vector3(0.33f, 0.25f, 0.12f), Mathf.Clamp01((grain - 0.55f) * 1.8f));
        }
    }
}
