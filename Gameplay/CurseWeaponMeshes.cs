using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Detailed procedural weapon meshes for the Necromancer Curse skulls:
    /// a tapered sword with a fuller, a beveled warhammer, and a broadhead arrow with fletching.
    /// Meshes are built in the same local space the old primitive weapons used.
    /// </summary>
    internal static class CurseWeaponMeshes
    {
        private static Mesh sword;
        private static Mesh hammer;
        private static Mesh arrow;

        /// <summary>Sword running along local X, point toward +X.</summary>
        internal static Mesh Sword()
        {
            if (sword == null)
            {
                sword = BuildSword();
            }

            return sword;
        }

        /// <summary>Warhammer standing along local Y, head toward +Y.</summary>
        internal static Mesh Hammer()
        {
            if (hammer == null)
            {
                hammer = BuildHammer();
            }

            return hammer;
        }

        /// <summary>Arrow running along local X, broadhead toward +X.</summary>
        internal static Mesh Arrow()
        {
            if (arrow == null)
            {
                arrow = BuildArrow();
            }

            return arrow;
        }

        private sealed class Buf
        {
            public readonly List<Vector3> V = new List<Vector3>();
            public readonly List<Color> C = new List<Color>();
            public readonly List<int> T = new List<int>();

            public int Add(Vector3 p, Color color)
            {
                V.Add(p);
                C.Add(color);
                return V.Count - 1;
            }

            public void Tri(int a, int b, int c)
            {
                T.Add(a);
                T.Add(b);
                T.Add(c);
            }

            public void Quad(int a, int b, int c, int d)
            {
                Tri(a, b, c);
                Tri(a, c, d);
            }

            public Mesh Finish(string name)
            {
                Mesh mesh = new Mesh();
                mesh.name = name;
                mesh.SetVertices(V);
                mesh.SetColors(C);
                mesh.SetTriangles(T, 0);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        // Lofts a closed ring sequence. Each ring is the same length and ordered around the section.
        private static void Loft(Buf buf, List<Vector3[]> rings, Color color, bool capStart, bool capEnd)
        {
            if (rings.Count < 2)
            {
                return;
            }

            int sides = rings[0].Length;
            int[][] ids = new int[rings.Count][];
            for (int r = 0; r < rings.Count; r++)
            {
                ids[r] = new int[sides];
                for (int s = 0; s < sides; s++)
                {
                    ids[r][s] = buf.Add(rings[r][s], color);
                }
            }

            for (int r = 0; r < rings.Count - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int n = (s + 1) % sides;
                    buf.Quad(ids[r][s], ids[r][n], ids[r + 1][n], ids[r + 1][s]);
                }
            }

            if (capStart)
            {
                Cap(buf, rings[0], color, true);
            }

            if (capEnd)
            {
                Cap(buf, rings[rings.Count - 1], color, false);
            }
        }

        private static void Cap(Buf buf, Vector3[] ring, Color color, bool start)
        {
            Vector3 center = Vector3.zero;
            for (int i = 0; i < ring.Length; i++)
            {
                center += ring[i];
            }

            center /= ring.Length;
            int c = buf.Add(center, color);
            int[] ids = new int[ring.Length];
            for (int i = 0; i < ring.Length; i++)
            {
                ids[i] = buf.Add(ring[i], color);
            }

            for (int i = 0; i < ring.Length; i++)
            {
                int n = (i + 1) % ring.Length;
                if (start)
                {
                    buf.Tri(c, ids[n], ids[i]);
                }
                else
                {
                    buf.Tri(c, ids[i], ids[n]);
                }
            }
        }

        private static Vector3[] Circle(Vector3 center, Vector3 axisA, Vector3 axisB, float radiusA, float radiusB, int sides)
        {
            Vector3[] ring = new Vector3[sides];
            for (int i = 0; i < sides; i++)
            {
                float a = (i / (float)sides) * Mathf.PI * 2f;
                ring[i] = center + (axisA * (Mathf.Cos(a) * radiusA)) + (axisB * (Mathf.Sin(a) * radiusB));
            }

            return ring;
        }

        private static void Tube(Buf buf, Vector3 from, Vector3 to, float r0, float r1, int sides, Color color)
        {
            Vector3 axis = (to - from).normalized;
            Vector3 a = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
            Vector3 b = Vector3.Cross(axis, a).normalized;
            List<Vector3[]> rings = new List<Vector3[]>();
            const int steps = 6;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                rings.Add(Circle(Vector3.Lerp(from, to, t), a, b, Mathf.Lerp(r0, r1, t), Mathf.Lerp(r0, r1, t), sides));
            }

            Loft(buf, rings, color, true, true);
        }

        private static void Sphere(Buf buf, Vector3 center, Vector3 radii, int slices, int stacks, Color color)
        {
            List<Vector3[]> rings = new List<Vector3[]>();
            for (int y = 0; y <= stacks; y++)
            {
                float v = y / (float)stacks;
                float phi = v * Mathf.PI;
                float ry = Mathf.Cos(phi) * radii.y;
                float rr = Mathf.Sin(phi);
                Vector3[] ring = new Vector3[slices];
                for (int s = 0; s < slices; s++)
                {
                    float a = (s / (float)slices) * Mathf.PI * 2f;
                    ring[s] = center + new Vector3(Mathf.Cos(a) * rr * radii.x, ry, Mathf.Sin(a) * rr * radii.z);
                }

                rings.Add(ring);
            }

            Loft(buf, rings, color, false, false);
        }

        // Double-edged blade section with a fuller groove down each face.
        private static Vector3[] BladeSection(float x, float halfWidth, float halfThick)
        {
            float w = halfWidth;
            float t = halfThick;
            return new[]
            {
                new Vector3(x, w, 0f),
                new Vector3(x, w * 0.62f, t * 0.72f),
                new Vector3(x, w * 0.34f, t),
                new Vector3(x, w * 0.16f, t * 0.42f),
                new Vector3(x, 0f, t * 0.28f),
                new Vector3(x, -w * 0.16f, t * 0.42f),
                new Vector3(x, -w * 0.34f, t),
                new Vector3(x, -w * 0.62f, t * 0.72f),
                new Vector3(x, -w, 0f),
                new Vector3(x, -w * 0.62f, -t * 0.72f),
                new Vector3(x, -w * 0.34f, -t),
                new Vector3(x, -w * 0.16f, -t * 0.42f),
                new Vector3(x, 0f, -t * 0.28f),
                new Vector3(x, w * 0.16f, -t * 0.42f),
                new Vector3(x, w * 0.34f, -t),
                new Vector3(x, w * 0.62f, -t * 0.72f)
            };
        }

        private static Mesh BuildSword()
        {
            Buf buf = new Buf();
            Color steel = new Color(0.86f, 0.89f, 0.94f, 1f);
            Color fuller = new Color(0.62f, 0.66f, 0.74f, 1f);
            Color iron = new Color(0.28f, 0.28f, 0.32f, 1f);
            Color grip = new Color(0.32f, 0.16f, 0.09f, 1f);
            Color wrap = new Color(0.48f, 0.30f, 0.16f, 1f);
            Color brass = new Color(0.72f, 0.55f, 0.24f, 1f);

            List<Vector3[]> blade = new List<Vector3[]>();
            const int stations = 18;
            for (int i = 0; i <= stations; i++)
            {
                float u = i / (float)stations;
                float x = Mathf.Lerp(-0.50f, 0.78f, u);
                float taper = 1f - (0.18f * u);
                blade.Add(BladeSection(x, 0.078f * taper, 0.026f * Mathf.Lerp(1f, 0.82f, u)));
            }

            // Tip narrows to a point.
            blade.Add(BladeSection(0.90f, 0.042f, 0.014f));
            blade.Add(BladeSection(0.98f, 0.016f, 0.006f));
            Vector3[] point = new Vector3[16];
            for (int i = 0; i < point.Length; i++)
            {
                point[i] = new Vector3(1.06f, 0f, 0f);
            }

            blade.Add(point);
            Loft(buf, blade, steel, true, false);

            // A slightly darker fuller strip so the groove reads even in flat light.
            List<Vector3[]> groove = new List<Vector3[]>();
            for (int i = 0; i <= 12; i++)
            {
                float u = i / 12f;
                float x = Mathf.Lerp(-0.46f, 0.70f, u);
                float w = 0.012f * (1f - (0.25f * u));
                groove.Add(new[]
                {
                    new Vector3(x, w, 0.012f),
                    new Vector3(x, 0f, 0.006f),
                    new Vector3(x, -w, 0.012f),
                    new Vector3(x, -w, -0.012f),
                    new Vector3(x, 0f, -0.006f),
                    new Vector3(x, w, -0.012f)
                });
            }

            Loft(buf, groove, fuller, true, true);

            // Crossguard: a gently curved bar with rounded, slightly flared ends.
            List<Vector3[]> guard = new List<Vector3[]>();
            const int guardSteps = 14;
            for (int i = 0; i <= guardSteps; i++)
            {
                float u = i / (float)guardSteps;
                float y = Mathf.Lerp(-0.30f, 0.30f, u);
                float flare = Mathf.Abs((u * 2f) - 1f);
                float bend = 0.018f * flare * flare;
                float thick = Mathf.Lerp(0.055f, 0.034f, flare);
                float deep = Mathf.Lerp(0.048f, 0.030f, flare);
                Vector3 center = new Vector3(-0.54f + bend, y, 0f);
                guard.Add(Circle(center, Vector3.right, Vector3.forward, thick, deep, 12));
            }

            Loft(buf, guard, iron, true, true);
            Sphere(buf, new Vector3(-0.52f, 0.30f, 0f), new Vector3(0.040f, 0.046f, 0.036f), 12, 8, brass);
            Sphere(buf, new Vector3(-0.52f, -0.30f, 0f), new Vector3(0.040f, 0.046f, 0.036f), 12, 8, brass);

            Tube(buf, new Vector3(-0.58f, 0f, 0f), new Vector3(-0.88f, 0f, 0f), 0.038f, 0.034f, 16, grip);
            for (int i = 0; i < 5; i++)
            {
                float x = -0.62f - (i * 0.05f);
                Tube(buf, new Vector3(x, 0f, 0f), new Vector3(x - 0.016f, 0f, 0f), 0.044f, 0.044f, 16, wrap);
            }

            Sphere(buf, new Vector3(-0.96f, 0f, 0f), new Vector3(0.070f, 0.062f, 0.062f), 16, 10, iron);
            Tube(buf, new Vector3(-0.88f, 0f, 0f), new Vector3(-0.91f, 0f, 0f), 0.046f, 0.040f, 16, brass);
            return buf.Finish("vc_curse_sword");
        }

        private static Vector3[] ChamferBox(float x, float y, float halfY, float halfZ, float bevel)
        {
            float by = Mathf.Min(bevel, halfY * 0.45f);
            float bz = Mathf.Min(bevel, halfZ * 0.45f);
            return new[]
            {
                new Vector3(x, y + halfY, halfZ - bz),
                new Vector3(x, y + halfY, -(halfZ - bz)),
                new Vector3(x, y + halfY - by, -halfZ),
                new Vector3(x, y - halfY + by, -halfZ),
                new Vector3(x, y - halfY, -(halfZ - bz)),
                new Vector3(x, y - halfY, halfZ - bz),
                new Vector3(x, y - halfY + by, halfZ),
                new Vector3(x, y + halfY - by, halfZ)
            };
        }

        private static Mesh BuildHammer()
        {
            Buf buf = new Buf();
            Color wood = new Color(0.40f, 0.24f, 0.12f, 1f);
            Color wrap = new Color(0.28f, 0.16f, 0.08f, 1f);
            Color iron = new Color(0.46f, 0.47f, 0.50f, 1f);
            Color face = new Color(0.62f, 0.63f, 0.66f, 1f);
            Color bronze = new Color(0.70f, 0.48f, 0.20f, 1f);

            Tube(buf, new Vector3(0f, 0.40f, 0f), new Vector3(0f, 1.02f, 0f), 0.048f, 0.040f, 18, wood);
            for (int i = 0; i < 4; i++)
            {
                float y = 0.46f + (i * 0.055f);
                Tube(buf, new Vector3(0f, y, 0f), new Vector3(0f, y + 0.018f, 0f), 0.056f, 0.056f, 18, wrap);
            }

            Tube(buf, new Vector3(0f, 0.38f, 0f), new Vector3(0f, 0.43f, 0f), 0.058f, 0.050f, 16, bronze);
            Tube(buf, new Vector3(0f, 0.90f, 0f), new Vector3(0f, 0.98f, 0f), 0.062f, 0.070f, 16, bronze);

            // Head lofted along X, with chamfered long edges and slightly flared striking faces.
            List<Vector3[]> head = new List<Vector3[]>();
            float[] xs = { -0.40f, -0.36f, -0.30f, -0.12f, 0.12f, 0.30f, 0.36f, 0.40f };
            float[] hy = { 0.175f, 0.168f, 0.150f, 0.145f, 0.145f, 0.150f, 0.168f, 0.175f };
            float[] hz = { 0.175f, 0.168f, 0.150f, 0.145f, 0.145f, 0.150f, 0.168f, 0.175f };
            for (int i = 0; i < xs.Length; i++)
            {
                head.Add(ChamferBox(xs[i], 1.04f, hy[i], hz[i], 0.045f));
            }

            Loft(buf, head, iron, true, true);

            // Bright striking faces, slightly proud of the head.
            List<Vector3[]> left = new List<Vector3[]>();
            left.Add(ChamferBox(-0.415f, 1.04f, 0.168f, 0.168f, 0.040f));
            left.Add(ChamferBox(-0.395f, 1.04f, 0.172f, 0.172f, 0.040f));
            Loft(buf, left, face, true, true);
            List<Vector3[]> right = new List<Vector3[]>();
            right.Add(ChamferBox(0.395f, 1.04f, 0.172f, 0.172f, 0.040f));
            right.Add(ChamferBox(0.415f, 1.04f, 0.168f, 0.168f, 0.040f));
            Loft(buf, right, face, true, true);

            // Bronze collar bands around the eye of the head.
            Tube(buf, new Vector3(0f, 0.88f, 0f), new Vector3(0f, 0.93f, 0f), 0.078f, 0.078f, 16, bronze);
            Sphere(buf, new Vector3(0f, 1.20f, 0f), new Vector3(0.055f, 0.035f, 0.055f), 14, 8, bronze);
            return buf.Finish("vc_curse_hammer");
        }

        private static Mesh BuildArrow()
        {
            Buf buf = new Buf();
            Color wood = new Color(0.46f, 0.30f, 0.15f, 1f);
            Color steel = new Color(0.84f, 0.87f, 0.92f, 1f);
            Color edge = new Color(0.70f, 0.74f, 0.80f, 1f);
            Color feather = new Color(0.93f, 0.90f, 0.82f, 1f);
            Color nock = new Color(0.55f, 0.42f, 0.22f, 1f);

            Tube(buf, new Vector3(-0.92f, 0f, 0f), new Vector3(0.70f, 0f, 0f), 0.026f, 0.022f, 16, wood);
            Tube(buf, new Vector3(-0.98f, 0f, 0f), new Vector3(-0.90f, 0f, 0f), 0.034f, 0.028f, 14, nock);

            // Broadhead: a central ridge with two swept blades and small barbs.
            List<Vector3[]> head = new List<Vector3[]>();
            head.Add(BladeSection(0.66f, 0.030f, 0.016f));
            head.Add(BladeSection(0.74f, 0.105f, 0.018f));
            head.Add(BladeSection(0.86f, 0.078f, 0.014f));
            head.Add(BladeSection(0.98f, 0.036f, 0.008f));
            Vector3[] tip = new Vector3[16];
            for (int i = 0; i < tip.Length; i++)
            {
                tip[i] = new Vector3(1.10f, 0f, 0f);
            }

            head.Add(tip);
            Loft(buf, head, steel, true, false);

            // Barbs swept back from the widest part of the broadhead.
            Barb(buf, 0.74f, 1f, edge);
            Barb(buf, 0.74f, -1f, edge);

            for (int i = 0; i < 3; i++)
            {
                float ang = (i / 3f) * Mathf.PI * 2f;
                Fletch(buf, ang, feather);
            }

            return buf.Finish("vc_curse_arrow");
        }

        private static void Barb(Buf buf, float x, float side, Color color)
        {
            Vector3 root = new Vector3(x + 0.02f, side * 0.04f, 0f);
            Vector3 outer = new Vector3(x - 0.10f, side * 0.15f, 0f);
            Vector3 back = new Vector3(x - 0.02f, side * 0.09f, 0f);
            float z = 0.008f;
            int a = buf.Add(root + (Vector3.forward * z), color);
            int b = buf.Add(outer + (Vector3.forward * z), color);
            int c = buf.Add(back + (Vector3.forward * z), color);
            int d = buf.Add(root - (Vector3.forward * z), color);
            int e = buf.Add(outer - (Vector3.forward * z), color);
            int f = buf.Add(back - (Vector3.forward * z), color);
            buf.Tri(a, b, c);
            buf.Tri(d, f, e);
            buf.Quad(a, d, e, b);
            buf.Quad(b, e, f, c);
            buf.Quad(c, f, d, a);
        }

        private static void Fletch(Buf buf, float angle, Color color)
        {
            Vector3 radial = new Vector3(0f, Mathf.Cos(angle), Mathf.Sin(angle));
            Vector3 side = new Vector3(0f, -Mathf.Sin(angle), Mathf.Cos(angle));
            const int along = 8;
            const int across = 4;
            int[][] ids = new int[along + 1][];
            for (int i = 0; i <= along; i++)
            {
                float u = i / (float)along;
                float x = Mathf.Lerp(-0.88f, -0.58f, u);
                float height = Mathf.Sin(u * Mathf.PI) * 0.16f;
                float sweep = Mathf.Sin(u * Mathf.PI) * 0.02f;
                ids[i] = new int[across + 1];
                for (int j = 0; j <= across; j++)
                {
                    float v = j / (float)across;
                    Vector3 p = new Vector3(x + (sweep * v), 0f, 0f) + (radial * (0.024f + (height * v))) + (side * (0.006f * Mathf.Sin(v * Mathf.PI)));
                    ids[i][j] = buf.Add(p, color);
                }
            }

            for (int i = 0; i < along; i++)
            {
                for (int j = 0; j < across; j++)
                {
                    buf.Quad(ids[i][j], ids[i + 1][j], ids[i + 1][j + 1], ids[i][j + 1]);
                    buf.Quad(ids[i][j], ids[i][j + 1], ids[i + 1][j + 1], ids[i + 1][j]);
                }
            }
        }
    }
}
