using System;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Old moss and vines grown over the Wizard Spire models. Visual only: nothing here has a collider.
    // Like SpireGeometry it only uses managed math, and the same variation always grows the same way.
    internal static class SpireGrowth
    {
        internal sealed class Growth
        {
            internal readonly SpireGeometry.Solid Moss = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid Vines = new SpireGeometry.Solid();
            internal readonly SpireGeometry.Solid Leaves = new SpireGeometry.Solid();
        }

        private const float Tau = 6.2831853f;

        internal static Growth Build(SpireGeometry.Design design, int variation)
        {
            Growth g = new Growth();
            System.Random random = new System.Random(7919 * variation);

            for (int r = 0; r < design.Ribs.Count; r++)
            {
                SpireGeometry.Rib rib = design.Ribs[r];
                bool main = rib.Runes;

                // Climbing vines wind up from the foot.
                int climbers = main ? 2 : 1;
                for (int k = 0; k < climbers; k++)
                {
                    float start = Range(random, 0f, Tau);
                    float turns = Range(random, 1.2f, 2.6f) * (random.Next(2) == 0 ? -1f : 1f);
                    float top = k == 0 ? Range(random, 0.55f, 0.82f) : Range(random, 0.25f, 0.5f);
                    float phase = Range(random, 0f, Tau);
                    Stem(g, random, 56, k == 0 ? 0.06f : 0.04f, delegate (float s, out Vector3 at, out Vector3 outward)
                    {
                        float t = s * top;
                        float angle = start + (turns * Tau * t) + (0.35f * (float)Math.Sin((t * 23f) + phase));
                        at = Surface(rib, t, angle, 0.035f, out outward);
                    });
                }

                // Loose strands hang from the underside.
                int strands = main ? 2 : 1;
                for (int k = 0; k < strands; k++)
                {
                    float t = Range(random, 0.25f, 0.6f);
                    Vector3 outward;
                    Vector3 from = Surface(rib, t, (float)Math.PI + Range(random, -0.6f, 0.6f), 0.02f, out outward);
                    float drop = Mathf.Min(Range(random, 0.7f, 2.2f), from.y - 0.4f);
                    float phase = Range(random, 0f, Tau);
                    Vector3 face = outward;
                    Stem(g, random, 18, 0.022f, delegate (float s, out Vector3 at, out Vector3 o)
                    {
                        at = from + new Vector3(0.07f * s * (float)Math.Sin((s * 7f) + phase), -drop * s, 0.07f * s * (float)Math.Cos((s * 5f) + phase));
                        o = face;
                    });
                }

                // Moss is thick near the ground and thins out higher up. The rune faces stay mostly clear.
                for (int k = 0; k < 16; k++)
                {
                    float spread = (float)random.NextDouble();
                    float t = 0.01f + (spread * spread * 0.85f);
                    float angle = (random.Next(2) == 0 ? 0f : (float)Math.PI) + Range(random, -0.75f, 0.75f);
                    Patch(g.Moss, random, rib, t, angle, Range(random, 0.18f, 0.5f) * (1f - (t * 0.5f)));
                }
            }

            for (int i = 0; i < design.Pillars.Count; i++)
            {
                Vector3 pillar = design.Pillars[i];
                float start = Range(random, 0f, Tau);
                Vector3 foot = new Vector3(pillar.x, 0f, pillar.z);
                Stem(g, random, 48, 0.055f, delegate (float s, out Vector3 at, out Vector3 outward)
                {
                    float angle = start + (s * Tau * 2f);
                    outward = new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle));
                    float radius = s < 0.15f ? 0.88f : 0.62f;
                    at = foot + (outward * radius) + (Vector3.up * (0.2f + (s * 4.4f)));
                });
            }

            if (design.RingRadius > 0f)
            {
                for (int i = 0; i < 18; i++)
                {
                    float a = Range(random, 0f, Tau);
                    Vector3 at = new Vector3((float)Math.Cos(a) * design.RingRadius, SpireGeometry.OrbHeight + design.RingTube + 0.02f, (float)Math.Sin(a) * design.RingRadius);
                    Disc(g.Moss, random, at, Range(random, 0.15f, 0.32f), 0.02f);
                }
            }

            float outer = Outer(design.Floor);

            // Moss over the floor, mostly toward the rim.
            for (int i = 0; i < 70; i++)
            {
                float a = Range(random, 0f, Tau);
                float radius = outer * (0.35f + (0.55f * (float)Math.Sqrt(random.NextDouble())));
                Vector3 at = new Vector3((float)Math.Cos(a) * radius, 0f, (float)Math.Sin(a) * radius);
                float size = Range(random, 0.2f, 0.75f) * (radius / outer);
                at.y = Top(variation, radius + size) + 0.012f + (0.0001f * i);
                Disc(g.Moss, random, at, size, 0f);
            }

            // Vines spill over the rim and down the sunken base, so ground that falls away shows old growth.
            for (int i = 0; i < 28; i++)
            {
                float a = ((i + Range(random, -0.35f, 0.35f)) / 28f) * Tau;
                float depth = Range(random, 0.8f, 3.2f);
                float phase = Range(random, 0f, Tau);
                float top = Top(variation, outer);
                Stem(g, random, 22, 0.04f, delegate (float s, out Vector3 at, out Vector3 outward)
                {
                    float angle = a + (0.035f * (float)Math.Sin((s * 9f) + phase));
                    outward = new Vector3((float)Math.Cos(angle), 0f, (float)Math.Sin(angle));
                    float inward = s < 0.15f ? Mathf.Lerp(0.8f, 0f, s / 0.15f) : 0f;
                    float y = s < 0.15f ? top + 0.04f : Mathf.Lerp(top, -depth, (s - 0.15f) / 0.85f);
                    at = (outward * (Side(design.Floor, angle) + 0.04f - inward)) + (Vector3.up * y);
                });
            }

            return g;
        }

        private delegate void Path(float s, out Vector3 at, out Vector3 outward);

        // A tapering round stem with leaves along it.
        private static void Stem(Growth g, System.Random random, int steps, float radius, Path path)
        {
            const int sides = 5;
            SpireGeometry.Solid solid = g.Vines;
            int[] last = null;
            Vector3 before = Vector3.zero;
            for (int i = 0; i <= steps; i++)
            {
                float s = i / (float)steps;
                Vector3 at;
                Vector3 outward;
                path(s, out at, out outward);
                Vector3 other;
                Vector3 unused;
                path(i == steps ? s - (1f / steps) : s + (1f / steps), out other, out unused);
                Vector3 along = (i == steps ? at - other : other - at).normalized;
                Vector3 x = Vector3.Cross(along, outward).normalized;
                if (x.sqrMagnitude < 0.5f)
                {
                    x = Vector3.Cross(along, Vector3.right).normalized;
                }

                Vector3 y = Vector3.Cross(along, x).normalized;
                float thick = radius * (1f - (0.7f * s));
                int[] ring = new int[sides];
                for (int k = 0; k < sides; k++)
                {
                    float a = k * Tau / sides;
                    Vector3 p = at + (x * ((float)Math.Cos(a) * thick)) + (y * ((float)Math.Sin(a) * thick));
                    ring[k] = solid.Point(p, k / (float)sides, s * steps * 0.2f);
                }

                if (last != null)
                {
                    Vector3 center = (before + at) * 0.5f;
                    for (int k = 0; k < sides; k++)
                    {
                        int n = (k + 1) % sides;
                        Out(solid, last[k], last[n], ring[k], solid.Verts[last[k]] - center);
                        Out(solid, ring[k], last[n], ring[n], solid.Verts[ring[n]] - center);
                    }
                }

                last = ring;
                before = at;

                int leaves = random.Next(0, 3);
                for (int k = 0; k < leaves; k++)
                {
                    Vector3 side = (x * Range(random, -1f, 1f)) + (along * Range(random, -1f, 1f));
                    Leaf(g.Leaves, at + (outward * (thick + 0.02f)), side.normalized, (outward + (Vector3.up * 0.3f)).normalized, Range(random, 0.11f, 0.24f));
                }
            }
        }

        // A two sided diamond leaf.
        private static void Leaf(SpireGeometry.Solid solid, Vector3 at, Vector3 along, Vector3 normal, float size)
        {
            Vector3 across = Vector3.Cross(normal, along).normalized * (size * 0.42f);
            Vector3 tip = at + (along * size);
            Vector3 mid = at + (along * (size * 0.45f)) + (normal * (size * 0.12f));
            for (int face = -1; face <= 1; face += 2)
            {
                int a = solid.Point(at, 0.5f, 0f);
                int b = solid.Point(mid + across, 1f, 0.5f);
                int c = solid.Point(tip, 0.5f, 1f);
                int d = solid.Point(mid - across, 0f, 0.5f);
                Out(solid, a, b, c, normal * face);
                Out(solid, a, c, d, normal * face);
            }
        }

        // A point just outside the rounded section of a rib.
        private static Vector3 Surface(SpireGeometry.Rib rib, float t, float angle, float lift, out Vector3 outward)
        {
            Vector3 tangent = rib.Tangent(t);
            Vector3 normal = Vector3.Cross(Vector3.forward, tangent).normalized;
            // Angle 0 is the outer face of the arch.
            Vector3 center = rib.Center(t);
            if (Vector3.Dot(normal, new Vector3(center.x, center.y - 4f, 0f)) < 0f)
            {
                normal = -normal;
            }

            float c = (float)Math.Cos(angle);
            float s = (float)Math.Sin(angle);
            float x = Math.Sign(c) * (float)Math.Pow(Math.Abs(c), 0.42);
            float z = Math.Sign(s) * (float)Math.Pow(Math.Abs(s), 0.42);
            Vector3 face = ((normal * c) + (Vector3.forward * s)).normalized;
            Vector3 p = center + (normal * (x * rib.Thick(t))) + (Vector3.forward * (z * rib.Wide(t))) + (face * lift);
            outward = rib.Turn(face);
            return rib.Turn(p);
        }

        // An irregular clump of moss that follows the surface of a rib.
        private static void Patch(SpireGeometry.Solid solid, System.Random random, SpireGeometry.Rib rib, float t, float angle, float size)
        {
            const int points = 10;
            const int rings = 3;
            float length = Mathf.Max(1f, (rib.P3 - rib.P0).magnitude);
            float around = Mathf.Max(0.1f, (rib.Thick(t) + rib.Wide(t)) * 0.5f);
            float[] ragged = new float[points];
            for (int i = 0; i < points; i++)
            {
                ragged[i] = Range(random, 0.55f, 1.25f);
            }

            int[] last = null;
            Vector3 outward;
            Vector3 middle = Surface(rib, t, angle, 0.06f, out outward);
            int center = solid.Point(middle, 0.5f, 0.5f);
            for (int ring = 1; ring <= rings; ring++)
            {
                float f = ring / (float)rings;
                int[] now = new int[points];
                for (int i = 0; i < points; i++)
                {
                    float a = i * Tau / points;
                    float reach = size * f * ragged[i];
                    Vector3 o;
                    float at = Mathf.Clamp01(t + ((float)Math.Cos(a) * reach / length));
                    Vector3 p = Surface(rib, at, angle + ((float)Math.Sin(a) * reach / around), Mathf.Lerp(0.06f, 0.012f, f), out o);
                    now[i] = solid.Point(p, p.x + p.z, p.y);
                }

                for (int i = 0; i < points; i++)
                {
                    int n = (i + 1) % points;
                    if (last == null)
                    {
                        Out(solid, center, now[i], now[n], outward);
                    }
                    else
                    {
                        Out(solid, last[i], now[i], now[n], outward);
                        Out(solid, last[i], now[n], last[n], outward);
                    }
                }

                last = now;
            }
        }

        private static void Disc(SpireGeometry.Solid solid, System.Random random, Vector3 at, float size, float droop)
        {
            const int points = 11;
            int center = solid.Point(at + (Vector3.up * 0.035f), at.x, at.z);
            int[] edge = new int[points];
            for (int i = 0; i < points; i++)
            {
                float a = i * Tau / points;
                float reach = size * Range(random, 0.55f, 1.2f);
                Vector3 p = at + new Vector3((float)Math.Cos(a) * reach, -droop, (float)Math.Sin(a) * reach);
                edge[i] = solid.Point(p, p.x, p.z);
            }

            for (int i = 0; i < points; i++)
            {
                Out(solid, center, edge[i], edge[(i + 1) % points], Vector3.up);
            }
        }

        // Unity shows the side that cross(b - a, c - a) points to.
        private static void Out(SpireGeometry.Solid solid, int a, int b, int c, Vector3 outward)
        {
            Vector3 cross = Vector3.Cross(solid.Verts[b] - solid.Verts[a], solid.Verts[c] - solid.Verts[a]);
            if (Vector3.Dot(cross, outward) >= 0f)
            {
                solid.Tri(a, b, c);
            }
            else
            {
                solid.Tri(a, c, b);
            }
        }

        private static float Outer(SpireGeometry.Solid floor)
        {
            float best = 0f;
            for (int i = 0; i < floor.Verts.Count; i++)
            {
                Vector3 v = floor.Verts[i];
                best = Mathf.Max(best, (float)Math.Sqrt((v.x * v.x) + (v.z * v.z)));
            }

            return best;
        }

        // Distance from the middle to the side of the base in one direction.
        private static float Side(SpireGeometry.Solid floor, float angle)
        {
            float dx = (float)Math.Cos(angle);
            float dz = (float)Math.Sin(angle);
            float outer = Outer(floor);
            float best = outer;
            for (int i = 0; i + 2 < floor.Tris.Count; i += 3)
            {
                Vector3 a = floor.Verts[floor.Tris[i]];
                Vector3 b = floor.Verts[floor.Tris[i + 1]];
                Vector3 c = floor.Verts[floor.Tris[i + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a);
                float facing = (n.x * dx) + (n.z * dz);
                if (Math.Abs(n.y) > 0.01f * n.magnitude || facing <= 0.5f * n.magnitude)
                {
                    continue;
                }

                best = Mathf.Min(best, ((n.x * a.x) + (n.z * a.z)) / facing);
            }

            return best;
        }

        // Height of the floor surface at a distance from the middle.
        private static float Top(int variation, float radius)
        {
            switch (variation)
            {
                case 2: return 0.15f;
                case 3: return radius < 3.9f ? 0.36f : radius < 5.6f ? 0.25f : 0.14f;
                case 4: return 0.17f;
                default: return 0.16f;
            }
        }

        private static float Range(System.Random random, float low, float high)
        {
            return low + ((float)random.NextDouble() * (high - low));
        }
    }
}
