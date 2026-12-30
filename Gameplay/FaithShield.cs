using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Three translucent golden shields that circle the character protected by Shield Of Faith, facing outward.
    /// </summary>
    public sealed class FaithShield : MonoBehaviour
    {
        private const float DegreesPerSecond = 80f;
        private const float Height = 0.62f;
        private const float Width = 0.46f;
        private const float Thickness = 0.05f;

        private const int Count = 3;

        private readonly Transform[] shields = new Transform[Count];
        private float radius = 0.95f;
        private float angle;

        /// <summary>
        /// Builds the shield meshes and sizes their orbit to the character.
        /// </summary>
        /// <param name="character">The character the shields circle.</param>
        public void Build(Character character, Color? tint = null)
        {
            Collider body = character == null ? null : character.GetComponent<Collider>();
            if (body != null)
            {
                radius = Mathf.Clamp(Mathf.Max(body.bounds.extents.x, body.bounds.extents.z) + 0.5f, 0.8f, 1.8f);
            }

            Mesh mesh = ShieldMesh();
            Material material = null;
            for (int i = 0; i < Count; i++)
            {
                GameObject go = new GameObject("vc-faith-shield-mesh");
                go.transform.SetParent(transform, false);
                go.layer = gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                if (material == null)
                {
                    // The colors live on the mesh, so the rim is a little stronger than the translucent face.
                    Shader shader = Shader.Find("Sprites/Default");
                    material = shader != null ? new Material(shader) : renderer.material;
                    material.color = tint.HasValue ? tint.Value : Color.white;
                }

                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                shields[i] = go.transform;
            }

            Place();
        }

        private void Update()
        {
            angle = Mathf.Repeat(angle + (DegreesPerSecond * Time.deltaTime), 360f);
            Place();
        }

        private void Place()
        {
            for (int i = 0; i < Count; i++)
            {
                if (shields[i] == null)
                {
                    continue;
                }

                float turn = angle + (i * (360f / Count));
                float rad = turn * Mathf.Deg2Rad;
                shields[i].localPosition = new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
                shields[i].localRotation = Quaternion.Euler(0f, turn, 0f);
            }
        }

        // A closed heater shield: flat on top, curved sides meeting at the bottom, a convex face, and a raised rim.
        private static Mesh ShieldMesh()
        {
            List<Vector2> outline = Outline();
            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            List<Color> colors = new List<Color>();

            Color face = new Color(1f, 0.82f, 0.36f, 0.45f);
            Color rim = new Color(1f, 0.96f, 0.80f, 0.68f);
            Color rimSide = new Color(0.94f, 0.70f, 0.25f, 0.64f);
            Color back = new Color(0.91f, 0.70f, 0.29f, 0.30f);

            // The profile runs from the middle of the front, over the raised rim, around the edge, and back to the middle.
            const int faceRings = 8;
            float[] faceScales = new float[faceRings];
            float[] faceOffsets = new float[faceRings];
            for (int r = 0; r < faceRings; r++)
            {
                faceScales[r] = 0.82f * r / (faceRings - 1);
                faceOffsets[r] = 0f;
            }

            AddProfile(outline, faceScales, faceOffsets, face, vertices, triangles, colors);

            AddProfile(outline,
                new[] { 0.82f, 0.82f },
                new[] { 0f, 0.028f },
                rimSide, vertices, triangles, colors);
            AddProfile(outline,
                new[] { 0.82f, 0.835f, 0.91f, 0.985f, 1f },
                new[] { 0.028f, 0.034f, 0.034f, 0.034f, 0.027f },
                rim, vertices, triangles, colors);
            AddProfile(outline,
                new[] { 1f, 1f, 0.985f },
                new[] { 0.027f, -Thickness + 0.007f, -Thickness },
                rimSide, vertices, triangles, colors);

            float[] backScales = new float[4];
            float[] backOffsets = new float[4];
            for (int r = 0; r < backScales.Length; r++)
            {
                backScales[r] = 0.985f * (1f - (r / (float)(backScales.Length - 1)));
                backOffsets[r] = -Thickness;
            }

            AddProfile(outline, backScales, backOffsets, back, vertices, triangles, colors);

            // A shallow raised white-gold cross follows the curve of the face.
            Color emblem = new Color(1f, 0.97f, 0.84f, 0.54f);
            AddEmblem(vertices, triangles, colors, emblem);

            Mesh mesh = new Mesh();
            mesh.name = "vc-faith-shield";
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetColors(colors);
            mesh.RecalculateNormals();

            // The sprite shader is unlit, so bake soft directional shading into the vertex colors.
            Vector3[] normals = mesh.normals;
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 n = normals[i];
                Vector3 light = new Vector3(-0.40f, 0.62f, n.z < -0.15f ? -0.67f : 0.67f).normalized;
                float shade = 0.70f + (0.30f * Mathf.Clamp01((Vector3.Dot(n, light) + 0.35f) / 1.35f));
                Color c = colors[i];
                colors[i] = new Color(c.r * shade, c.g * shade, c.b * shade, c.a);
            }

            mesh.SetColors(colors);
            mesh.RecalculateBounds();
            return mesh;
        }

        private static List<Vector2> Outline()
        {
            List<Vector2> points = new List<Vector2>();
            const int top = 10;
            const int side = 24;
            for (int i = 0; i < top; i++)
            {
                points.Add(new Vector2(Mathf.Lerp(-Width * 0.5f, Width * 0.5f, i / (float)top), Height * 0.5f));
            }

            for (int i = 0; i < side; i++)
            {
                points.Add(SidePoint(i / (float)side, 1f));
            }

            points.Add(new Vector2(0f, -Height * 0.5f));
            for (int i = side - 1; i >= 1; i--)
            {
                points.Add(SidePoint(i / (float)side, -1f));
            }

            return points;
        }

        private static Vector2 SidePoint(float t, float direction)
        {
            // Keep the upper sides broad, then curve inward more sharply toward the lower point.
            float half = Width * 0.5f;
            float x;
            if (t <= 0.25f)
            {
                x = half * (1f - (0.12f * t * t));
            }
            else
            {
                float u = (t - 0.25f) / 0.75f;
                float start = 1f - (0.12f * 0.25f * 0.25f);
                x = half * start * (1f - (0.08f * u) - (0.92f * u * u));
            }

            return new Vector2(direction * x, Mathf.Lerp(Height * 0.5f, -Height * 0.5f, t));
        }

        private static float Curve(float x, float y)
        {
            float nx = x / (Width * 0.5f);
            float ny = y / (Height * 0.5f);
            // The middle of the shield bows outward, with less depth toward the edges.
            return 0.05f * Mathf.Clamp01(1f - (0.65f * nx * nx) - (0.20f * ny * ny));
        }

        private static void AddProfile(List<Vector2> outline, float[] scales, float[] offsets, Color color,
            List<Vector3> vertices, List<int> triangles, List<Color> colors)
        {
            int count = outline.Count;
            int start = vertices.Count;
            for (int r = 0; r < scales.Length; r++)
            {
                for (int i = 0; i < count; i++)
                {
                    // Nested copies of the outline form the face and the border.
                    float scale = scales[r];
                    float x = outline[i].x * scale;
                    float y = outline[i].y * scale;
                    vertices.Add(new Vector3(x, y, Curve(x, y) + offsets[r]));
                    colors.Add(color);
                }
            }

            for (int r = 0; r < scales.Length - 1; r++)
            {
                for (int i = 0; i < count; i++)
                {
                    int next = (i + 1) % count;
                    int a = start + (r * count) + i;
                    int b = start + (r * count) + next;
                    int c = start + ((r + 1) * count) + i;
                    int d = start + ((r + 1) * count) + next;
                    AddTriangle(vertices, triangles, a, b, d);
                    AddTriangle(vertices, triangles, a, d, c);
                }
            }
        }

        private static void AddTriangle(List<Vector3> vertices, List<int> triangles, int a, int b, int c)
        {
            Vector3 cross = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]);
            if (cross.sqrMagnitude < 0.000000000001f)
            {
                return;
            }

            triangles.Add(a);
            triangles.Add(b);
            triangles.Add(c);
        }

        private static void AddEmblem(List<Vector3> vertices, List<int> triangles, List<Color> colors, Color color)
        {
            // One connected outline, clockwise, avoids overlapping transparent rectangles at the crossing.
            float stem = 0.022f;
            float arm = 0.125f;
            float lowArm = 0.085f;
            float highArm = 0.130f;
            Vector2[] cross =
            {
                new Vector2(-stem, 0.215f),
                new Vector2(stem, 0.215f),
                new Vector2(stem, highArm),
                new Vector2(arm, highArm),
                new Vector2(arm, lowArm),
                new Vector2(stem, lowArm),
                new Vector2(stem, -0.190f),
                new Vector2(-stem, -0.190f),
                new Vector2(-stem, lowArm),
                new Vector2(-arm, lowArm),
                new Vector2(-arm, highArm),
                new Vector2(-stem, highArm)
            };

            // Subdivide the upright and the two arms into grids so the emblem stays above the curved face.
            AddEmblemGrid(-stem, stem, -0.190f, lowArm, color, vertices, triangles, colors);
            AddEmblemGrid(-stem, stem, lowArm, highArm, color, vertices, triangles, colors);
            AddEmblemGrid(-stem, stem, highArm, 0.215f, color, vertices, triangles, colors);
            AddEmblemGrid(-arm, -stem, lowArm, highArm, color, vertices, triangles, colors);
            AddEmblemGrid(stem, arm, lowArm, highArm, color, vertices, triangles, colors);

            for (int i = 0; i < cross.Length; i++)
            {
                Vector2 from = cross[i];
                Vector2 to = cross[(i + 1) % cross.Length];
                int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(from, to) / 0.025f));
                for (int s = 0; s < steps; s++)
                {
                    Vector2 p = Vector2.Lerp(from, to, s / (float)steps);
                    Vector2 q = Vector2.Lerp(from, to, (s + 1) / (float)steps);
                    int start = vertices.Count;
                    vertices.Add(new Vector3(p.x, p.y, Curve(p.x, p.y) + 0.014f));
                    vertices.Add(new Vector3(q.x, q.y, Curve(q.x, q.y) + 0.014f));
                    vertices.Add(new Vector3(p.x, p.y, Curve(p.x, p.y) - 0.002f));
                    vertices.Add(new Vector3(q.x, q.y, Curve(q.x, q.y) - 0.002f));
                    for (int k = 0; k < 4; k++)
                    {
                        colors.Add(new Color(0.95f, 0.75f, 0.30f, 0.56f));
                    }

                    AddTriangle(vertices, triangles, start, start + 1, start + 3);
                    AddTriangle(vertices, triangles, start, start + 3, start + 2);
                }
            }
        }

        private static void AddEmblemGrid(float x0, float x1, float y0, float y1, Color color,
            List<Vector3> vertices, List<int> triangles, List<Color> colors)
        {
            int columns = Mathf.Max(1, Mathf.CeilToInt((x1 - x0) / 0.025f));
            int rows = Mathf.Max(1, Mathf.CeilToInt((y1 - y0) / 0.025f));
            int start = vertices.Count;
            for (int row = 0; row <= rows; row++)
            {
                for (int col = 0; col <= columns; col++)
                {
                    float x = Mathf.Lerp(x0, x1, col / (float)columns);
                    float y = Mathf.Lerp(y0, y1, row / (float)rows);
                    vertices.Add(new Vector3(x, y, Curve(x, y) + 0.014f));
                    colors.Add(color);
                }
            }

            for (int row = 0; row < rows; row++)
            {
                for (int col = 0; col < columns; col++)
                {
                    int a = start + (row * (columns + 1)) + col;
                    int b = a + 1;
                    int c = a + columns + 1;
                    int d = c + 1;
                    AddTriangle(vertices, triangles, a, d, c);
                    AddTriangle(vertices, triangles, a, b, d);
                }
            }
        }


    }
}
