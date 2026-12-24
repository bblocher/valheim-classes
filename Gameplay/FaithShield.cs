using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// A translucent golden shield that circles the character protected by Shield Of Faith, facing outward.
    /// </summary>
    public sealed class FaithShield : MonoBehaviour
    {
        private const float DegreesPerSecond = 80f;
        private const float Height = 0.62f;
        private const float Width = 0.46f;
        private const float Thickness = 0.04f;

        private Transform shield;
        private float radius = 0.95f;
        private float angle;

        /// <summary>
        /// Builds the shield mesh and sizes its orbit to the character.
        /// </summary>
        /// <param name="character">The character the shield circles.</param>
        public void Build(Character character)
        {
            Collider body = character == null ? null : character.GetComponent<Collider>();
            if (body != null)
            {
                radius = Mathf.Clamp(Mathf.Max(body.bounds.extents.x, body.bounds.extents.z) + 0.5f, 0.8f, 1.8f);
            }

            GameObject go = new GameObject("vc-faith-shield-mesh");
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;
            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = ShieldMesh();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            Shader shader = Shader.Find("Sprites/Default");
            Material material = shader != null ? new Material(shader) : renderer.material;
            material.color = new Color(1f, 0.8f, 0.28f, 0.55f);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            shield = go.transform;
            Place();
        }

        private void Update()
        {
            angle = Mathf.Repeat(angle + (DegreesPerSecond * Time.deltaTime), 360f);
            Place();
        }

        private void Place()
        {
            if (shield == null)
            {
                return;
            }

            float rad = angle * Mathf.Deg2Rad;
            shield.localPosition = new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
            shield.localRotation = Quaternion.Euler(0f, angle, 0f);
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

            // Raised cross on the front face, slightly brighter through vertex color.
            Color gold = Color.white;
            Color bright = new Color(1f, 1f, 0.85f, 1f);
            List<Color> colors = new List<Color>();
            for (int i = 0; i < vertices.Count; i++)
            {
                colors.Add(gold);
            }

            AddBar(vertices, triangles, colors, bright, Width * 0.07f, Height * 0.72f, new Vector3(0f, -Height * 0.02f, half + 0.006f));
            AddBar(vertices, triangles, colors, bright, Width * 0.62f, Height * 0.07f, new Vector3(0f, Height * 0.16f, half + 0.006f));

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
