using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The shapes of the Creeping Vines and Entangle growth: tubes that lengthen out of the ground, sway, and draw back.
    /// It only does math, so it never touches the scene.
    /// </summary>
    internal static class GroveGeometry
    {
        /// <summary>One vine or root.</summary>
        internal sealed class Strand
        {
            /// <summary>The path from the ground end to the tip.</summary>
            internal Vector3[] Path;

            /// <summary>Thickness at the ground end.</summary>
            internal float Girth;

            /// <summary>Seconds before this strand starts to grow.</summary>
            internal float Delay;

            /// <summary>How far the tip sways.</summary>
            internal float Sway;

            /// <summary>Offset into the sway.</summary>
            internal float Phase;

            /// <summary>Spacing of thorns along the strand, or 0 for none.</summary>
            internal float Thorns;

            /// <summary>Spacing of leaves or moss tufts along the strand, or 0 for none.</summary>
            internal float Leaves;

            /// <summary>The most segments along the stem.</summary>
            internal int Smooth = 16;
        }

        /// <summary>Vertex lists for one material.</summary>
        internal sealed class Sheet
        {
            /// <summary>Positions.</summary>
            internal readonly List<Vector3> Points = new List<Vector3>();

            /// <summary>Normals.</summary>
            internal readonly List<Vector3> Normals = new List<Vector3>();

            /// <summary>Texture coordinates.</summary>
            internal readonly List<Vector2> Uv = new List<Vector2>();

            /// <summary>Triangles.</summary>
            internal readonly List<int> Triangles = new List<int>();

            /// <summary>Empties the lists for the next frame.</summary>
            internal void Clear()
            {
                Points.Clear();
                Normals.Clear();
                Uv.Clear();
                Triangles.Clear();
            }

            /// <summary>Adds one vertex.</summary>
            /// <param name="point">Position.</param>
            /// <param name="normal">Normal.</param>
            /// <param name="u">Texture u.</param>
            /// <param name="v">Texture v.</param>
            internal void Add(Vector3 point, Vector3 normal, float u, float v)
            {
                Points.Add(point);
                Normals.Add(normal);
                Uv.Add(new Vector2(u, v));
            }

            /// <summary>Adds one triangle.</summary>
            /// <param name="a">First vertex.</param>
            /// <param name="b">Second vertex.</param>
            /// <param name="c">Third vertex.</param>
            internal void Face(int a, int b, int c)
            {
                Triangles.Add(a);
                Triangles.Add(b);
                Triangles.Add(c);
            }
        }

        private const int Knots = 40;
        private const int Sides = 6;
        private const float GrowSeconds = 0.45f;

        private static float Next(System.Random random, float low, float high)
        {
            return low + ((float)random.NextDouble() * (high - low));
        }

        private static Vector3 Flat(float angle)
        {
            return new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        }

        private static Strand Make(System.Random random, float girth, float delay, float sway, Func<float, Vector3> at)
        {
            Strand strand = new Strand { Girth = girth, Delay = delay, Sway = sway, Phase = Next(random, 0f, 6.28f), Path = new Vector3[Knots] };
            for (int i = 0; i < Knots; i++)
            {
                strand.Path[i] = at(i / (float)(Knots - 1));
            }

            return strand;
        }

        // An upright vine that corkscrews as it rises and hooks over at the top.
        private static Strand Coil(System.Random random, Vector3 foot, float delay, Func<float, float, float> ground)
        {
            float height = Next(random, 0.8f, 1.8f);
            float wide = Next(random, 0.16f, 0.34f);
            float turns = Next(random, 1.1f, 2.1f) * (random.NextDouble() < 0.5 ? -1f : 1f);
            float start = Next(random, 0f, 6.28f);
            Vector3 lean = Flat(Next(random, 0f, 6.28f)) * Next(random, 0.1f, 0.5f);
            foot.y = ground(foot.x, foot.z) - 0.1f;
            Strand strand = Make(random, Next(random, 0.06f, 0.095f), delay, 0.16f, delegate (float s)
            {
                float angle = start + (s * turns * 6.283f);
                float hook = Mathf.Max(0f, s - 0.72f) / 0.28f;
                Vector3 point = foot + (lean * s) + ((Flat(angle) - Flat(start)) * wide * Mathf.Sqrt(s));
                point.y += (height * s) - (height * 0.22f * hook * hook);
                return point;
            });
            strand.Thorns = 0.13f;
            strand.Leaves = 0.42f;
            return strand;
        }

        // A vine or root that snakes along the ground, humping up out of it here and there.
        private static Strand Creeper(System.Random random, Vector3 from, Vector3 to, float girth, float hump, float delay, Func<float, float, float> ground)
        {
            Vector3 along = to - from;
            Vector3 side = Vector3.Cross(Vector3.up, along).normalized;
            float waves = Mathf.Max(1f, along.magnitude * Next(random, 0.45f, 0.7f));
            float width = Next(random, 0.15f, 0.38f);
            float shift = Next(random, 0f, 6.28f);
            return Make(random, girth, delay, 0.03f, delegate (float s)
            {
                Vector3 point = from + (along * s) + (side * Mathf.Sin((s * waves * 6.283f) + shift) * width);
                point.y = ground(point.x, point.z) + (girth * 0.55f) + (Mathf.Max(0f, Mathf.Sin((s * waves * 4.4f) + shift)) * hump);
                return point;
            });
        }

        /// <summary>
        /// Poison vines over the whole circle: a creeping border on the exact edge, crawlers from the middle, and thorny coils standing up everywhere.
        /// </summary>
        /// <param name="radius">The spell radius in meters.</param>
        /// <param name="seed">The same seed draws the same vines on every client.</param>
        /// <param name="ground">Ground height at x and z, both measured from the middle.</param>
        /// <returns>The vines.</returns>
        internal static List<Strand> Vines(float radius, int seed, Func<float, float, float> ground)
        {
            System.Random random = new System.Random(seed);
            List<Strand> strands = new List<Strand>();
            int arcs = Mathf.CeilToInt(radius * 6.283f / 2.1f);
            float step = 6.283f / arcs;
            for (int i = 0; i < arcs; i++)
            {
                Strand edge = Creeper(random, Flat(i * step) * (radius - 0.15f), Flat((i + 1.15f) * step) * (radius - 0.15f), 0.085f, 0.14f, 0.18f, ground);
                edge.Thorns = 0.16f;
                edge.Leaves = 0.5f;
                strands.Add(edge);
                Vector3 foot = Flat((i + Next(random, 0f, 0.6f)) * step) * (radius - 0.3f);
                strands.Add(Coil(random, foot, Next(random, 0.18f, 0.28f), ground));
            }

            int crawlers = Mathf.RoundToInt(radius * 2.2f);
            for (int i = 0; i < crawlers; i++)
            {
                float angle = (i + Next(random, 0f, 0.7f)) * 6.283f / crawlers;
                Strand crawl = Creeper(random, Flat(angle) * radius * Next(random, 0f, 0.3f), Flat(angle + Next(random, -0.5f, 0.5f)) * radius * Next(random, 0.75f, 0.95f), 0.07f, 0.1f, 0f, ground);
                crawl.Thorns = 0.19f;
                crawl.Leaves = 0.55f;
                strands.Add(crawl);
            }

            int coils = 9 + Mathf.RoundToInt(radius * radius * 0.8f);
            for (int i = 0; i < coils; i++)
            {
                float out01 = Mathf.Sqrt((i + 0.5f) / coils);
                Vector3 foot = Flat((i * 2.39996f) + Next(random, -0.25f, 0.25f)) * out01 * (radius - 0.55f);
                strands.Add(Coil(random, foot, out01 * 0.2f, ground));
            }

            return strands;
        }

        // A thick crooked root that twists up and claws over toward a point.
        private static Strand Claw(System.Random random, Vector3 foot, Vector3 toward, float height, float reach, float girth, float delay, Func<float, float, float> ground)
        {
            Vector3 side = Vector3.Cross(Vector3.up, toward).normalized;
            float twist = Next(random, 0.14f, 0.3f);
            float turns = Next(random, 1f, 1.8f);
            float shift = Next(random, 0f, 6.28f);
            float kink = Next(random, 0.05f, 0.11f);
            foot.y = ground(foot.x, foot.z) - 0.2f;
            return Make(random, girth, delay, 0.035f, delegate (float s)
            {
                float angle = shift + (s * turns * 6.283f);
                Vector3 point = foot + (toward * reach * s * s);
                point += side * (Mathf.Cos(angle) - Mathf.Cos(shift)) * twist;
                point += toward * (Mathf.Sin(angle) - Mathf.Sin(shift)) * twist;
                point += side * Mathf.Sin((s * 21f) + shift) * kink * s;
                point.y += height * Mathf.Sin(s * 2.25f) / Mathf.Sin(Mathf.PI * 0.5f);
                return point;
            });
        }

        /// <summary>
        /// Gnarled roots over the whole circle: claws arching in from the exact edge, twisted roots bursting up inside, and humped roots along the ground.
        /// </summary>
        /// <param name="radius">The spell radius in meters.</param>
        /// <param name="seed">The same seed draws the same roots on every client.</param>
        /// <param name="ground">Ground height at x and z, both measured from the middle.</param>
        /// <returns>The roots.</returns>
        internal static List<Strand> Roots(float radius, int seed, Func<float, float, float> ground)
        {
            System.Random random = new System.Random(seed);
            List<Strand> strands = new List<Strand>();
            int rim = Mathf.CeilToInt(radius * 6.283f / 1.55f);
            float step = 6.283f / rim;
            for (int i = 0; i < rim; i++)
            {
                float angle = (i + Next(random, -0.2f, 0.2f)) * step;
                Vector3 foot = Flat(angle) * radius;
                Strand claw = Claw(random, foot, -Flat(angle + Next(random, -0.35f, 0.35f)), Next(random, 1f, 1.75f), Next(random, 0.9f, 1.6f), Next(random, 0.16f, 0.23f), Next(random, 0.18f, 0.26f), ground);
                claw.Leaves = 0.4f;
                strands.Add(claw);
                Strand edge = Creeper(random, Flat(i * step) * radius, Flat((i + 1.2f) * step) * radius, 0.12f, 0.12f, 0.2f, ground);
                edge.Leaves = 0.55f;
                strands.Add(edge);
            }

            int inner = 6 + Mathf.RoundToInt(radius * radius * 0.45f);
            for (int i = 0; i < inner; i++)
            {
                float out01 = Mathf.Sqrt((i + 0.5f) / inner);
                Vector3 foot = Flat((i * 2.39996f) + Next(random, -0.25f, 0.25f)) * out01 * (radius - 0.9f);
                Strand claw = Claw(random, foot, Flat(Next(random, 0f, 6.28f)), Next(random, 0.7f, 1.45f), Next(random, 0.35f, 0.9f), Next(random, 0.13f, 0.2f), out01 * 0.2f, ground);
                claw.Leaves = 0.5f;
                strands.Add(claw);
            }

            int snakes = Mathf.RoundToInt(radius * 1.8f);
            for (int i = 0; i < snakes; i++)
            {
                float angle = (i + Next(random, 0f, 0.7f)) * 6.283f / snakes;
                Strand snake = Creeper(random, Flat(angle) * radius * Next(random, 0f, 0.2f), Flat(angle + Next(random, -0.45f, 0.45f)) * radius * Next(random, 0.8f, 0.98f), Next(random, 0.11f, 0.17f), 0.22f, 0f, ground);
                snake.Leaves = 0.7f;
                strands.Add(snake);
            }

            return strands;
        }

        /// <summary>
        /// A few strands spiralling up around one caught foe, measured from its feet.
        /// </summary>
        /// <param name="body">The foe's body radius.</param>
        /// <param name="height">The foe's height.</param>
        /// <param name="roots">True for woody roots, false for thorny vines.</param>
        /// <param name="seed">Varies the spiral.</param>
        /// <returns>The strands.</returns>
        internal static List<Strand> Wrap(float body, float height, bool roots, int seed)
        {
            System.Random random = new System.Random(seed);
            List<Strand> strands = new List<Strand>();
            float top = Mathf.Clamp(height * 0.65f, 0.5f, 3.5f);
            float thick = Mathf.Clamp(body * 0.2f, 0.7f, 2f);
            for (int i = 0; i < 3; i++)
            {
                float start = i * 2.094f;
                float turns = Next(random, 0.9f, 1.4f);
                Strand strand = Make(random, (roots ? 0.13f : 0.07f) * thick, i * 0.06f, 0.02f, delegate (float s)
                {
                    float angle = start + (s * turns * 6.283f);
                    float wide = (body * 1.15f) + 0.06f + ((1f - s) * (1f - s) * 0.55f);
                    Vector3 point = Flat(angle) * wide;
                    point.y = -0.1f + (top * s);
                    return point;
                });
                strand.Thorns = roots ? 0f : 0.13f;
                strand.Leaves = 0.4f;
                strand.Smooth = 40;
                strands.Add(strand);
            }

            return strands;
        }

        private static Vector3 Along(Strand strand, float u)
        {
            float at = Mathf.Clamp01(u) * (Knots - 1);
            int i = Mathf.Min((int)at, Knots - 2);
            return Vector3.Lerp(strand.Path[i], strand.Path[i + 1], at - i);
        }

        private static Vector3 Swayed(Strand strand, float u, float time)
        {
            Vector3 point = Along(strand, u);
            float wave = strand.Sway * u * u;
            point.x += Mathf.Sin((time * 2.3f) + strand.Phase + (u * 3f)) * wave;
            point.z += Mathf.Cos((time * 1.9f) + strand.Phase + (u * 2.4f)) * wave;
            return point;
        }

        /// <summary>
        /// Draws the strands as far as they have grown.
        /// </summary>
        /// <param name="strands">The strands.</param>
        /// <param name="time">Seconds since the spell landed.</param>
        /// <param name="wither">0 while alive, rising to 1 as the growth draws back into the ground.</param>
        /// <param name="wood">Receives stems and roots.</param>
        /// <param name="thorns">Receives thorns.</param>
        /// <param name="leaves">Receives leaves and moss.</param>
        internal static void Build(List<Strand> strands, float time, float wither, Sheet wood, Sheet thorns, Sheet leaves)
        {
            wood.Clear();
            thorns.Clear();
            leaves.Clear();
            for (int n = 0; n < strands.Count; n++)
            {
                Strand strand = strands[n];
                float grow = Mathf.Clamp01((time - strand.Delay) / GrowSeconds);
                grow = 1f - ((1f - grow) * (1f - grow));
                grow *= 1f - Mathf.Clamp01(wither);
                if (grow <= 0.02f)
                {
                    continue;
                }

                float length = 0f;
                for (int i = 1; i < Knots; i++)
                {
                    length += Vector3.Distance(strand.Path[i - 1], strand.Path[i]);
                }

                Vector3 sink = Vector3.down * wither * wither * 0.5f;
                int rings = Mathf.Clamp(Mathf.CeilToInt(length * 6f), 8, strand.Smooth);
                int first = wood.Points.Count;
                Vector3 normal = Vector3.zero;
                for (int r = 0; r <= rings; r++)
                {
                    float along = r / (float)rings;
                    float u = along * grow;
                    Vector3 point = Swayed(strand, u, time) + sink;
                    Vector3 tangent = (Swayed(strand, u + 0.02f, time) - Swayed(strand, u - 0.02f, time)).normalized;
                    if (r == 0)
                    {
                        normal = Vector3.Cross(tangent, Mathf.Abs(tangent.y) > 0.9f ? Vector3.right : Vector3.up);
                    }

                    normal = (normal - (tangent * Vector3.Dot(normal, tangent))).normalized;
                    Vector3 across = Vector3.Cross(tangent, normal);
                    float girth = strand.Girth * (1f - (0.88f * Mathf.Pow(along, 1.4f))) * (1f + (0.13f * Mathf.Sin((u * length * 11f) + strand.Phase)));
                    for (int s = 0; s <= Sides; s++)
                    {
                        float angle = s * 6.283185f / Sides;
                        Vector3 out1 = (normal * Mathf.Cos(angle)) + (across * Mathf.Sin(angle));
                        wood.Add(point + (out1 * girth), out1, s / (float)Sides, u * length * 0.7f);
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

                if (strand.Thorns > 0f)
                {
                    int i = 0;
                    for (float d = strand.Thorns; d < length * grow * 0.96f; d += strand.Thorns, i++)
                    {
                        Thorn(thorns, strand, d / length, grow, time, sink, strand.Phase + (i * 2.4f));
                    }

                    // The growing tip is a long glowing barb.
                    Vector3 tip = Swayed(strand, grow, time) + sink;
                    Vector3 way = (tip - (Swayed(strand, grow - 0.04f, time) + sink)).normalized;
                    Cone(thorns, tip - (way * 0.03f), way, strand.Girth * 0.45f, 0.17f);
                }

                if (strand.Leaves > 0f)
                {
                    int i = 0;
                    for (float d = strand.Leaves * 0.6f; d < length * grow; d += strand.Leaves, i++)
                    {
                        float u = d / length;
                        float open = Mathf.Clamp01((grow - u) * 4f);
                        Vector3 point = Swayed(strand, u, time) + sink;
                        Vector3 way = (Flat(strand.Phase + (i * 2.1f)) + (Vector3.up * 0.55f)).normalized;
                        float along = d / length;
                        float girth = strand.Girth * (1f - (0.88f * Mathf.Pow(Mathf.Clamp01(along / Mathf.Max(grow, 0.01f)), 1.4f)));
                        Leaf(leaves, point + (way * girth), way, 0.17f * open);
                    }
                }
            }
        }

        private static void Thorn(Sheet sheet, Strand strand, float u, float grow, float time, Vector3 sink, float turn)
        {
            Vector3 point = Swayed(strand, u, time) + sink;
            Vector3 tangent = (Swayed(strand, u + 0.02f, time) - Swayed(strand, u - 0.02f, time)).normalized;
            Vector3 one = Vector3.Cross(tangent, Mathf.Abs(tangent.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 two = Vector3.Cross(tangent, one);
            Vector3 way = (one * Mathf.Cos(turn)) + (two * Mathf.Sin(turn));
            float girth = strand.Girth * (1f - (0.88f * Mathf.Pow(Mathf.Clamp01(u / grow), 1.4f)));
            Cone(sheet, point + (way * girth * 0.7f), (way + (tangent * 0.45f)).normalized, 0.022f, 0.055f + (girth * 0.6f));
        }

        private static void Cone(Sheet sheet, Vector3 foot, Vector3 way, float wide, float length)
        {
            Vector3 one = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
            Vector3 two = Vector3.Cross(way, one);
            int first = sheet.Points.Count;
            for (int i = 0; i < 4; i++)
            {
                float angle = i * 1.5708f;
                Vector3 out1 = (one * Mathf.Cos(angle)) + (two * Mathf.Sin(angle));
                sheet.Add(foot + (out1 * wide), out1, i * 0.25f, 0f);
            }

            sheet.Add(foot + (way * length), way, 0.5f, 1f);
            for (int i = 0; i < 4; i++)
            {
                sheet.Face(first + i, first + ((i + 1) % 4), first + 4);
            }
        }

        private static void Leaf(Sheet sheet, Vector3 foot, Vector3 way, float size)
        {
            Vector3 side = Vector3.Cross(way, Vector3.up).normalized * size * 0.36f;
            Vector3 up = Vector3.Cross(side, way).normalized;
            Vector3 middle = foot + (way * size * 0.45f) + (up * size * 0.1f);
            Vector3 tip = foot + (way * size);
            for (int face = 0; face < 2; face++)
            {
                Vector3 normal = face == 0 ? up : -up;
                int first = sheet.Points.Count;
                sheet.Add(foot, normal, 0.5f, 0f);
                sheet.Add(middle - side, normal, 0f, 0.45f);
                sheet.Add(tip, normal, 0.5f, 1f);
                sheet.Add(middle + side, normal, 1f, 0.45f);
                if (face == 0)
                {
                    sheet.Face(first, first + 1, first + 2);
                    sheet.Face(first, first + 2, first + 3);
                }
                else
                {
                    sheet.Face(first, first + 2, first + 1);
                    sheet.Face(first, first + 3, first + 2);
                }
            }
        }

        /// <summary>
        /// The painted surface of a stem, leaf, or thorn, as red, green, and blue from 0 to 1.
        /// </summary>
        /// <param name="roots">True for woody roots, false for vines.</param>
        /// <param name="part">0 is the stem, 1 is the thorn, 2 is the leaf or moss.</param>
        /// <param name="u">Around the stem or across the leaf.</param>
        /// <param name="v">Along it, from 0 to 1.</param>
        /// <returns>The color.</returns>
        internal static Vector3 Paint(bool roots, int part, float u, float v)
        {
            float grain = Mathf.Sin((u * 6.283f * 5f) + (Mathf.Sin(v * 6.283f * 2f) * 2.2f));
            float fine = Mathf.Sin((u * 6.283f * 13f) + (v * 6.283f * 3f));
            float patch = Mathf.Sin((u * 6.283f * 2f) + (v * 6.283f * 1f)) * Mathf.Sin((v * 6.283f * 3f) - (u * 6.283f));
            if (part == 1)
            {
                return Vector3.Lerp(new Vector3(0.22f, 0.42f, 0.08f), new Vector3(0.7f, 1f, 0.25f), v);
            }

            if (part == 2)
            {
                float vein = Mathf.Abs(u - 0.5f) < 0.05f ? 0.09f : 0f;
                Vector3 green = roots ? new Vector3(0.27f, 0.38f, 0.12f) : new Vector3(0.11f, 0.3f, 0.09f);
                return green + (Vector3.one * (vein + (v * 0.06f)));
            }

            if (roots)
            {
                Vector3 bark = new Vector3(0.34f, 0.23f, 0.13f) * (1f + (grain * 0.28f) + (fine * 0.14f));
                return Vector3.Lerp(bark, new Vector3(0.24f, 0.36f, 0.1f) * (1f + (fine * 0.2f)), Mathf.Clamp01((patch - 0.25f) * 2.2f));
            }

            Vector3 skin = new Vector3(0.09f, 0.23f, 0.08f) * (1f + (grain * 0.25f) + (fine * 0.1f));
            return Vector3.Lerp(skin, new Vector3(0.38f, 0.66f, 0.12f), Mathf.Clamp01((grain - 0.82f) * 3f));
        }
    }
}
