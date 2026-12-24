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
        private const float Thickness = 0.04f;

        private const int Count = 3;

        private readonly Transform[] shields = new Transform[Count];
        private float radius = 0.95f;
        private float angle;

        /// <summary>
        /// Builds the shield meshes and sizes their orbit to the character.
        /// </summary>
        /// <param name="character">The character the shields circle.</param>
        public void Build(Character character)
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
                    // The colors live on the mesh, so the cross can be more solid than the shield around it.
                    Shader shader = Shader.Find("Sprites/Default");
                    material = shader != null ? new Material(shader) : renderer.material;
                    material.color = Color.white;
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

        // A heater-shield outline, extruded a little and closed on both faces, with a raised rim on the front.
        private static Mesh ShieldMesh()
        {
            Vector2[] outline =
            {
                new Vector2(-Width * 0.5f, Height * 0.42f),
                new Vector2(-Width * 0.5f, Height * 0.5f),
                new Vector2(Width * 0.5f, Height * 0.5f),
                new Vector2(Width * 0.5f, Height * 0.42f),
                new Vector2(Width * 0.46f, Height * 0.05f),
                new Vector2(Width * 0.3f, -Height * 0.28f),
                new Vector2(0f, -Height * 0.5f),
                new Vector2(-Width * 0.3f, -Height * 0.28f),
                new Vector2(-Width * 0.46f, Height * 0.05f)
            };

            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            int count = outline.Length;
            float half = Thickness * 0.5f;

            int frontCenter = vertices.Count;
            vertices.Add(new Vector3(0f, 0f, half));
            int frontStart = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                vertices.Add(new Vector3(outline[i].x, outline[i].y, half));
            }

            int backCenter = vertices.Count;
            vertices.Add(new Vector3(0f, 0f, -half));
            int backStart = vertices.Count;
            for (int i = 0; i < count; i++)
            {
                vertices.Add(new Vector3(outline[i].x, outline[i].y, -half));
            }

            for (int i = 0; i < count; i++)
            {
                int next = (i + 1) % count;
                triangles.Add(frontCenter);
                triangles.Add(frontStart + next);
                triangles.Add(frontStart + i);

                triangles.Add(backCenter);
                triangles.Add(backStart + i);
                triangles.Add(backStart + next);

                int f0 = frontStart + i;
                int f1 = frontStart + next;
                int b0 = backStart + i;
                int b1 = backStart + next;
                triangles.Add(f0);
                triangles.Add(f1);
                triangles.Add(b1);
                triangles.Add(f0);
                triangles.Add(b1);
                triangles.Add(b0);
            }

            // A wide, nearly solid cross raised on both faces, with a dark gold edge so it stands out from the shield.
            Color gold = new Color(1f, 0.8f, 0.28f, 0.45f);
            Color edge = new Color(0.55f, 0.32f, 0.02f, 0.95f);
            Color bright = new Color(1f, 1f, 0.92f, 1f);
            List<Color> colors = new List<Color>();
            for (int i = 0; i < vertices.Count; i++)
            {
                colors.Add(gold);
            }

            float border = Width * 0.06f;
            float upright = Width * 0.18f;
            float crossbar = Height * 0.15f;
            for (int face = -1; face <= 1; face += 2)
            {
                Vector3 stem = new Vector3(0f, -Height * 0.01f, face * (half + 0.006f));
                Vector3 arm = new Vector3(0f, Height * 0.15f, face * (half + 0.006f));
                Vector3 lift = new Vector3(0f, 0f, face * 0.004f);
                AddBar(vertices, triangles, colors, edge, upright + border, (Height * 0.8f) + border, stem);
                AddBar(vertices, triangles, colors, edge, (Width * 0.78f) + border, crossbar + border, arm);
                AddBar(vertices, triangles, colors, bright, upright, Height * 0.8f, stem + lift);
                AddBar(vertices, triangles, colors, bright, Width * 0.78f, crossbar, arm + lift);
            }

            Mesh mesh = new Mesh();
            mesh.name = "vc-faith-shield";
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetColors(colors);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void AddBar(List<Vector3> vertices, List<int> triangles, List<Color> colors, Color color, float width, float height, Vector3 center)
        {
            float w = width * 0.5f;
            float h = height * 0.5f;
            int start = vertices.Count;
            vertices.Add(center + new Vector3(-w, -h, 0f));
            vertices.Add(center + new Vector3(-w, h, 0f));
            vertices.Add(center + new Vector3(w, h, 0f));
            vertices.Add(center + new Vector3(w, -h, 0f));
            for (int i = 0; i < 4; i++)
            {
                colors.Add(color);
            }

            triangles.Add(start);
            triangles.Add(start + 1);
            triangles.Add(start + 2);
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 3);
            // Back side of the cross so it shows from either face.
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 1);
            triangles.Add(start);
            triangles.Add(start + 3);
            triangles.Add(start + 2);
        }
    }
}
