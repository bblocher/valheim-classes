using System;
using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Pure geometry for the Wizard Spire variations. It only uses managed vector math, so every solid can be checked
    // outside the game. Unity treats cross(b - a, c - a) as the front of triangle abc; every solid here is closed
    // and wound so that this points out of the stone.
    internal static class SpireGeometry
    {
        internal const int Variations = 4;
        internal const float StoneTile = 2f;
        internal const float Proud = 0.01f;
        internal const float GlowProud = 0.015f;
        internal const float OrbHeight = 8.85f;
        // How far the base reaches under the ground, so sloped or broken terrain never shows its underside.
        internal const float BaseDepth = 8f;

        internal sealed class Solid
        {
            internal readonly List<Vector3> Verts = new List<Vector3>();
            internal readonly List<Vector2> Uvs = new List<Vector2>();
            internal readonly List<int> Tris = new List<int>();

            internal void Add(Solid other)
            {
                int start = Verts.Count;
                Verts.AddRange(other.Verts);
                Uvs.AddRange(other.Uvs);
                for (int i = 0; i < other.Tris.Count; i++)
                {
                    Tris.Add(start + other.Tris[i]);
                }
            }

            private int Vertex(Vector3 p, Vector2 uv)
            {
                Verts.Add(p);
                Uvs.Add(uv);
                return Verts.Count - 1;
            }

            internal void Tri(int a, int b, int c)
            {
                Tris.Add(a);
                Tris.Add(b);
                Tris.Add(c);
            }

            internal int Point(Vector3 p, float u, float v)
            {
                return Vertex(p, new Vector2(u, v));
            }
        }

        // A stone member swept along a cubic curve in a vertical plane.
        internal sealed class Rib
        {
            internal float Yaw;
            internal float Offset;
            internal Vector3 P0;
            internal Vector3 P1;
            internal Vector3 P2;
            internal Vector3 P3;
            internal float Thick0;
            internal float Thick1;
            internal float Wide0;
            internal float Wide1;
            internal float Curve = 1f;

            // Which side faces carry runes: 1, -1, or 0 for both. Null runes leaves the member plain.
            internal bool Runes = true;
            internal int RuneSide;
            internal float RuneFrom = 0.07f;
            internal float RuneTo = 0.86f;

            internal Vector3 Center(float t)
            {
                float u = 1f - t;
                Vector3 p = (u * u * u * P0) + (3f * u * u * t * P1) + (3f * u * t * t * P2) + (t * t * t * P3);
                return p + (Vector3.forward * Offset);
            }

            internal Vector3 Tangent(float t)
            {
                float u = 1f - t;
                return ((3f * u * u * (P1 - P0)) + (6f * u * t * (P2 - P1)) + (3f * t * t * (P3 - P2))).normalized;
            }

            // Half depth in the plane of the curve.
            internal float Thick(float t)
            {
                return Mathf.Lerp(Thick0, Thick1, (float)Math.Pow(t, Curve));
            }

            // Half width across the plane of the curve.
            internal float Wide(float t)
            {
                return Mathf.Lerp(Wide0, Wide1, (float)Math.Pow(t, Curve));
            }

            internal float Corner(float t)
            {
                return 0.42f * Mathf.Min(Thick(t), Wide(t));
            }

            internal Vector3 Turn(Vector3 p)
            {
                return Spin(p, Yaw);
            }
        }

        internal sealed class Design
        {
            internal readonly List<Rib> Ribs = new List<Rib>();
            internal readonly List<Vector3> Tips = new List<Vector3>();
            internal Solid Floor;
            internal Solid FloorHit;
            internal Solid Extras = new Solid();
            // Pillar centers as (x, height, z) with a half width.
            internal readonly List<Vector3> Pillars = new List<Vector3>();
            internal float PillarRadius;
            internal float RingRadius;
            internal float RingTube;
        }

        internal static Vector3 Spin(Vector3 p, float degrees)
        {
            double a = degrees * Math.PI / 180.0;
            float c = (float)Math.Cos(a);
            float s = (float)Math.Sin(a);
            // Same handedness as Quaternion.Euler(0, degrees, 0).
            return new Vector3((p.x * c) + (p.z * s), p.y, (p.z * c) - (p.x * s));
        }

        internal static Design Build(int variation)
        {
            switch (variation)
            {
                case 2: return Cathedral();
                case 3: return Blades();
                case 4: return Crown();
                default: return Gothic();
            }
        }

        // I: a 14.4 m octagonal floor and four thick Gothic arches.
        private static Design Gothic()
        {
            Design d = new Design();
            d.Floor = Lathe(8, 22.5f, new float[] { 0f, -BaseDepth, 7.55f, -BaseDepth, 7.55f, -0.08f, 7.2f, 0.16f, 0f, 0.16f }, false);
            d.FloorHit = d.Floor;
            for (int i = 0; i < 4; i++)
            {
                Rib rib = new Rib { Yaw = i * 90f, P0 = V(6.2f, 0.05f), P1 = V(7.3f, 4.6f), P2 = V(5.0f, 11.0f), P3 = V(1.45f, 9.75f), Thick0 = 0.65f, Thick1 = 0.43f, Wide0 = 0.6f, Wide1 = 0.43f };
                d.Ribs.Add(rib);
                d.Tips.Add(rib.Turn(rib.P3));
            }

            return d;
        }

        // II: broad cathedral arches braced by flying buttresses from outer pillars.
        private static Design Cathedral()
        {
            Design d = new Design();
            d.Floor = Lathe(16, 11.25f, new float[] { 0f, -BaseDepth, 7.9f, -BaseDepth, 7.9f, -0.08f, 7.55f, 0.15f, 0f, 0.15f }, false);
            d.FloorHit = d.Floor;
            d.PillarRadius = 0.62f;
            for (int i = 0; i < 4; i++)
            {
                float yaw = i * 90f;
                Rib arch = new Rib { Yaw = yaw, P0 = V(4.9f, 0.05f), P1 = V(5.5f, 6.4f), P2 = V(3.9f, 10.9f), P3 = V(1.3f, 9.85f), Thick0 = 0.62f, Thick1 = 0.43f, Wide0 = 0.56f, Wide1 = 0.43f };
                d.Ribs.Add(arch);
                d.Tips.Add(arch.Turn(arch.P3));
                // The buttress starts inside the pillar cap and ends inside the arch.
                Vector3 meet = arch.Center(0.46f);
                d.Ribs.Add(new Rib { Yaw = yaw, P0 = V(6.7f, 5.1f), P1 = V(6.2f, 6.4f), P2 = V(5.4f, 6.9f), P3 = new Vector3(meet.x, meet.y + 0.6f, 0f), Thick0 = 0.36f, Thick1 = 0.3f, Wide0 = 0.4f, Wide1 = 0.34f, Runes = false });
                Vector3 foot = Spin(new Vector3(6.75f, 0f, 0f), yaw);
                d.Pillars.Add(new Vector3(foot.x, 6.3f, foot.z));
                d.Extras.Add(Moved(Lathe(8, 22.5f, new float[] { 0f, 0.02f, 0.86f, 0.02f, 0.86f, 0.5f, 0.62f, 0.75f, 0.55f, 4.9f, 0.76f, 5.1f, 0.76f, 5.4f, 0f, 6.5f }, false), foot));
            }

            return d;
        }

        // III: six sleek tapered blades curving tightly inward over a stepped round dais.
        private static Design Blades()
        {
            Design d = new Design();
            d.Floor = Lathe(64, 0f, new float[] { 0f, -BaseDepth, 7.4f, -BaseDepth, 7.4f, -0.08f, 7.2f, 0.14f, 5.7f, 0.14f, 5.55f, 0.25f, 4.0f, 0.25f, 3.85f, 0.36f, 0f, 0.36f }, false);
            // A convex hull of the dais is a shallow ramp over the steps.
            d.FloorHit = Lathe(20, 0f, new float[] { 0f, -BaseDepth, 7.4f, -BaseDepth, 7.4f, -0.08f, 7.2f, 0.14f, 3.85f, 0.36f, 0f, 0.36f }, false);
            for (int i = 0; i < 6; i++)
            {
                Rib blade = new Rib { Yaw = i * 60f, P0 = V(6.1f, 0.05f), P1 = V(7.9f, 5.0f), P2 = V(4.6f, 12.0f), P3 = V(0.95f, 10.25f), Thick0 = 0.62f, Thick1 = 0.09f, Wide0 = 0.56f, Wide1 = 0.09f, Curve = 1.6f, RuneTo = 0.72f };
                d.Ribs.Add(blade);
                d.Tips.Add(blade.Turn(blade.P3));
            }

            return d;
        }

        // IV: four doubled ribs holding a stone halo around the orb.
        private static Design Crown()
        {
            Design d = new Design();
            d.Floor = Lathe(12, 15f, new float[] { 0f, -BaseDepth, 7.6f, -BaseDepth, 7.6f, -0.08f, 7.25f, 0.17f, 0f, 0.17f }, false);
            d.FloorHit = d.Floor;
            d.RingRadius = 2.35f;
            d.RingTube = 0.38f;
            for (int i = 0; i < 4; i++)
            {
                float yaw = (i * 90f) + 45f;
                for (int side = -1; side <= 1; side += 2)
                {
                    d.Ribs.Add(new Rib { Yaw = yaw, Offset = side * 0.68f, P0 = V(6.25f, 0.05f), P1 = V(7.4f, 5.2f), P2 = V(5.0f, 9.9f), P3 = V(2.2f, 8.95f), Thick0 = 0.55f, Thick1 = 0.4f, Wide0 = 0.42f, Wide1 = 0.34f, RuneSide = side });
                }

                // Stone ties join each pair of ribs.
                Rib middle = d.Ribs[d.Ribs.Count - 1];
                float[] at = { 0.22f, 0.55f };
                for (int k = 0; k < at.Length; k++)
                {
                    Vector3 c = middle.Center(at[k]);
                    Vector3 a = new Vector3(c.x, c.y, -0.66f);
                    Vector3 b = new Vector3(c.x, c.y, 0.66f);
                    d.Extras.Add(Rotated(Beam(a, b, 0.24f), yaw));
                }

                Vector3 tip = Spin(new Vector3(2.2f, 8.95f, 0f), yaw);
                d.Tips.Add(tip);
                // A crown spike above each pair.
                Vector3 spike = Spin(new Vector3(2.35f, 0f, 0f), yaw);
                d.Extras.Add(Moved(Lathe(8, 22.5f, new float[] { 0f, 8.9f, 0.42f, 9.1f, 0.3f, 9.8f, 0f, 11.0f }, false), spike));
            }

            d.Extras.Add(Torus(new Vector3(0f, OrbHeight, 0f), d.RingRadius, d.RingTube, 72, 16));
            return d;
        }

        private static Vector3 V(float x, float y)
        {
            return new Vector3(x, y, 0f);
        }

        private static Solid Moved(Solid solid, Vector3 by)
        {
            for (int i = 0; i < solid.Verts.Count; i++)
            {
                solid.Verts[i] = solid.Verts[i] + by;
            }

            return solid;
        }

        private static Solid Rotated(Solid solid, float yaw)
        {
            for (int i = 0; i < solid.Verts.Count; i++)
            {
                solid.Verts[i] = Spin(solid.Verts[i], yaw);
            }

            return solid;
        }

        // A closed solid of revolution. The profile is (radius, height) pairs running from the bottom center
        // outward, up, and back to the top center. Each profile edge keeps its own vertices, so steps stay crisp.
        internal static Solid Lathe(int sides, float phase, float[] profile, bool unused)
        {
            Solid s = new Solid();
            float along = 0f;
            for (int e = 0; e + 3 < profile.Length; e += 2)
            {
                float r0 = profile[e];
                float y0 = profile[e + 1];
                float r1 = profile[e + 2];
                float y1 = profile[e + 3];
                float length = (float)Math.Sqrt(((r1 - r0) * (r1 - r0)) + ((y1 - y0) * (y1 - y0)));
                bool flat = Math.Abs(y1 - y0) < 0.0001f;
                int[] low = new int[sides + 1];
                int[] high = new int[sides + 1];
                for (int i = 0; i <= sides; i++)
                {
                    double a = ((phase / 360.0) + ((i % sides) / (double)sides)) * Math.PI * 2.0;
                    Vector3 p = new Vector3((float)Math.Cos(a) * r0, y0, (float)Math.Sin(a) * r0);
                    Vector3 q = new Vector3((float)Math.Cos(a) * r1, y1, (float)Math.Sin(a) * r1);
                    float u = i * 6.2832f * Mathf.Max(r0, r1) / sides / StoneTile;
                    low[i] = s.Point(p, flat ? p.x / StoneTile : u, flat ? p.z / StoneTile : along / StoneTile);
                    high[i] = s.Point(q, flat ? q.x / StoneTile : u, flat ? q.z / StoneTile : (along + length) / StoneTile);
                }

                for (int i = 0; i < sides; i++)
                {
                    if (r0 > 0.0001f)
                    {
                        s.Tri(low[i], high[i], low[i + 1]);
                    }

                    if (r1 > 0.0001f)
                    {
                        s.Tri(low[i + 1], high[i], high[i + 1]);
                    }
                }

                along += length;
            }

            return s;
        }

        // Points around the rounded rectangle section. The seam sits in the middle of a flat face.
        private static Vector2[] Section(float thick, float wide, float corner)
        {
            const int arc = 4;
            List<Vector2> points = new List<Vector2>();
            points.Add(new Vector2(thick, 0f));
            float[] sx = { 1f, -1f, -1f, 1f };
            float[] sy = { 1f, 1f, -1f, -1f };
            for (int q = 0; q < 4; q++)
            {
                for (int i = 0; i <= arc; i++)
                {
                    double a = (q + (i / (double)arc)) * Math.PI * 0.5;
                    points.Add(new Vector2((sx[q] * (thick - corner)) + ((float)Math.Cos(a) * corner), (sy[q] * (wide - corner)) + ((float)Math.Sin(a) * corner)));
                }
            }

            points.Add(new Vector2(thick, 0f));
            return points.ToArray();
        }

        // The stone of one rib: a smooth closed sweep with flat caps.
        internal static Solid Sweep(Rib rib, int segments)
        {
            Solid s = new Solid();
            int count = 0;
            int[] rows = null;
            float along = 0f;
            Vector3 before = rib.Center(0f);
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 center = rib.Center(t);
                Vector3 outward = Vector3.Cross(rib.Tangent(t), Vector3.forward).normalized;
                along += (center - before).magnitude;
                before = center;
                Vector2[] ring = Section(rib.Thick(t), rib.Wide(t), rib.Corner(t));
                if (rows == null)
                {
                    count = ring.Length;
                    rows = new int[(segments + 1) * count];
                }

                float around = 0f;
                for (int p = 0; p < count; p++)
                {
                    if (p > 0)
                    {
                        around += (ring[p] - ring[p - 1]).magnitude;
                    }

                    Vector3 point = center + (outward * ring[p].x) + (Vector3.forward * ring[p].y);
                    rows[(i * count) + p] = s.Point(rib.Turn(point), around / StoneTile, along / StoneTile);
                }
            }

            for (int i = 0; i < segments; i++)
            {
                for (int p = 0; p + 1 < count; p++)
                {
                    int a = rows[(i * count) + p];
                    int b = rows[(i * count) + p + 1];
                    int c = rows[((i + 1) * count) + p];
                    int d = rows[((i + 1) * count) + p + 1];
                    // Two section points can coincide where a flat run has zero length.
                    if ((s.Verts[a] - s.Verts[b]).sqrMagnitude < 1e-10f && (s.Verts[c] - s.Verts[d]).sqrMagnitude < 1e-10f)
                    {
                        continue;
                    }

                    s.Tri(a, c, b);
                    s.Tri(b, c, d);
                }
            }

            for (int end = 0; end < 2; end++)
            {
                Vector3 middle = rib.Turn(rib.Center(end));
                int hub = s.Point(middle, 0f, 0f);
                int first = s.Verts.Count;
                for (int p = 0; p < count; p++)
                {
                    Vector3 v = s.Verts[rows[(end * segments * count) + p]];
                    s.Point(v, (v - middle).x / StoneTile, (v - middle).y / StoneTile);
                }

                for (int p = 0; p + 1 < count; p++)
                {
                    if ((s.Verts[first + p] - s.Verts[first + p + 1]).sqrMagnitude < 1e-10f)
                    {
                        continue;
                    }

                    if (end == 0)
                    {
                        s.Tri(hub, first + p, first + p + 1);
                    }
                    else
                    {
                        s.Tri(hub, first + p + 1, first + p);
                    }
                }
            }

            return s;
        }

        // A strip lying on one flat side face of a rib, a fixed small height proud of the stone, following the same curve.
        internal static Solid Ribbon(Rib rib, int segments, int side, float proud, float share, float repeat)
        {
            Solid s = new Solid();
            float along = 0f;
            Vector3 before = rib.Center(rib.RuneFrom);
            int lastA = 0;
            int lastB = 0;
            int first = Mathf.CeilToInt(rib.RuneFrom * segments);
            int last = Mathf.FloorToInt(rib.RuneTo * segments);
            for (int i = first; i <= last; i++)
            {
                float t = i / (float)segments;
                Vector3 center = rib.Center(t);
                Vector3 outward = Vector3.Cross(rib.Tangent(t), Vector3.forward).normalized;
                along += (center - before).magnitude;
                before = center;
                float half = (rib.Thick(t) - rib.Corner(t)) * share;
                Vector3 face = center + (Vector3.forward * side * (rib.Wide(t) + proud));
                float v = along / repeat;
                int a = s.Point(rib.Turn(face - (outward * half)), side > 0 ? 1f : 0f, v);
                int b = s.Point(rib.Turn(face + (outward * half)), side > 0 ? 0f : 1f, v);
                if (i > first)
                {
                    if (side > 0)
                    {
                        s.Tri(lastA, lastB, b);
                        s.Tri(lastA, b, a);
                    }
                    else
                    {
                        s.Tri(lastA, b, lastB);
                        s.Tri(lastA, a, b);
                    }
                }

                lastA = a;
                lastB = b;
            }

            return s;
        }

        private static Solid Beam(Vector3 a, Vector3 b, float half)
        {
            Rib line = new Rib { P0 = new Vector3(a.x, a.y - 0.001f, 0f), P3 = new Vector3(a.x, a.y + 0.001f, 0f), Thick0 = half, Thick1 = half };
            Solid s = new Solid();
            Vector3 along = (b - a).normalized;
            Vector3 right = Vector3.right;
            Vector3 up = Vector3.Cross(along, right).normalized;
            Vector3[] corner = { (right * line.Thick0) + (up * half), (-right * half) + (up * half), (-right * half) - (up * half), (right * half) - (up * half) };
            for (int f = 0; f < 4; f++)
            {
                Vector3 c0 = corner[f];
                Vector3 c1 = corner[(f + 1) % 4];
                int p = s.Point(a + c0, 0f, 0f);
                int q = s.Point(a + c1, 2f * half / StoneTile, 0f);
                int r = s.Point(b + c1, 2f * half / StoneTile, (b - a).magnitude / StoneTile);
                int t = s.Point(b + c0, 0f, (b - a).magnitude / StoneTile);
                s.Tri(p, q, r);
                s.Tri(p, r, t);
            }

            int e0 = s.Point(a + corner[0], 0f, 0f);
            int e1 = s.Point(a + corner[1], 0.2f, 0f);
            int e2 = s.Point(a + corner[2], 0.2f, 0.2f);
            int e3 = s.Point(a + corner[3], 0f, 0.2f);
            s.Tri(e0, e2, e1);
            s.Tri(e0, e3, e2);
            int g0 = s.Point(b + corner[0], 0f, 0f);
            int g1 = s.Point(b + corner[1], 0.2f, 0f);
            int g2 = s.Point(b + corner[2], 0.2f, 0.2f);
            int g3 = s.Point(b + corner[3], 0f, 0.2f);
            s.Tri(g0, g1, g2);
            s.Tri(g0, g2, g3);
            return s;
        }

        internal static Solid Torus(Vector3 center, float radius, float tube, int around, int across)
        {
            Solid s = new Solid();
            for (int i = 0; i <= around; i++)
            {
                double a = (i % around) * Math.PI * 2.0 / around;
                Vector3 out_ = new Vector3((float)Math.Cos(a), 0f, (float)Math.Sin(a));
                for (int k = 0; k <= across; k++)
                {
                    double b = (k % across) * Math.PI * 2.0 / across;
                    Vector3 p = center + (out_ * (radius + (tube * (float)Math.Cos(b)))) + (Vector3.up * (tube * (float)Math.Sin(b)));
                    s.Point(p, i * 6.2832f * radius / around / StoneTile, k * 6.2832f * tube / across / StoneTile);
                }
            }

            int stride = across + 1;
            for (int i = 0; i < around; i++)
            {
                for (int k = 0; k < across; k++)
                {
                    int p = (i * stride) + k;
                    int q = p + stride;
                    s.Tri(p, p + 1, q);
                    s.Tri(q, p + 1, q + 1);
                }
            }

            return s;
        }
    }
}
