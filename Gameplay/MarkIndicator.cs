using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// A glowing red downward arrow that floats above a marked or exposed mob, slowly turning and bobbing.
    /// </summary>
    public sealed class MarkIndicator : MonoBehaviour
    {
        private const float DegreesPerSecond = 70f;
        private const float BobHeight = 0.08f;
        private const float BobSpeed = 2.4f;
        private const float Gap = 0.45f;

        private Character owner;
        private Transform arrow;
        private float baseHeight = 2.4f;
        private float angle;
        private float phase;

        /// <summary>
        /// Builds the arrow and places it above the mob's head.
        /// </summary>
        /// <param name="character">The marked or exposed mob.</param>
        public void Build(Character character)
        {
            Build(character, Color.white);
        }

        /// <summary>
        /// Builds the arrow with its red recolored, such as purple for Possession.
        /// </summary>
        /// <param name="character">The creature under the arrow.</param>
        /// <param name="tint">White keeps the red arrow; any other color replaces it.</param>
        public void Build(Character character, Color tint)
        {
            owner = character;
            if (character != null)
            {
                Collider body = character.GetComponent<Collider>();
                if (body != null)
                {
                    baseHeight = Mathf.Max(1.2f, body.bounds.max.y - character.transform.position.y) + Gap;
                }
            }

            GameObject go = new GameObject("vc-mark-arrow-mesh");
            go.transform.SetParent(transform, false);
            go.layer = gameObject.layer;
            Mesh mesh = ArrowMesh();
            if (tint != Color.white)
            {
                Color[] colors = mesh.colors;
                for (int i = 0; i < colors.Length; i++)
                {
                    colors[i] = new Color(tint.r * colors[i].r, tint.g * colors[i].r, tint.b * colors[i].r, colors[i].a);
                }

                mesh.colors = colors;
            }

            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            Shader shader = Shader.Find("Sprites/Default");
            Material material = shader != null ? new Material(shader) : renderer.material;
            material.color = Color.white;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            arrow = go.transform;

            Light light = gameObject.AddComponent<Light>();
            light.color = tint == Color.white ? new Color(1f, 0.12f, 0.08f, 1f) : tint;
            light.range = 1.6f;
            light.intensity = 0.9f;
            phase = Random.value * 6.28f;
            Place();
        }

        private void LateUpdate()
        {
            if (owner == null || owner.IsDead())
            {
                Destroy(gameObject);
                return;
            }

            angle = Mathf.Repeat(angle + (DegreesPerSecond * Time.deltaTime), 360f);
            Place();
        }

        private void Place()
        {
            float bob = Mathf.Sin((Time.time * BobSpeed) + phase) * BobHeight;
            transform.localPosition = new Vector3(0f, baseHeight + bob, 0f);
            if (arrow != null)
            {
                arrow.localRotation = Quaternion.Euler(0f, angle, 0f);
            }
        }

        // A downward arrow drawn as two crossed flat arrows, so it reads from any side while it turns.
        private static Mesh ArrowMesh()
        {
            // Outline in the arrow's plane, tip at the bottom.
            Vector2[] outline =
            {
                new Vector2(-0.07f, 0.34f),
                new Vector2(0.07f, 0.34f),
                new Vector2(0.07f, 0.08f),
                new Vector2(0.2f, 0.08f),
                new Vector2(0f, -0.2f),
                new Vector2(-0.2f, 0.08f),
                new Vector2(-0.07f, 0.08f)
            };

            List<Vector3> vertices = new List<Vector3>();
            List<int> triangles = new List<int>();
            List<Color> colors = new List<Color>();
            Color red = new Color(1f, 0.08f, 0.05f, 0.95f);
            Color edge = new Color(0.45f, 0f, 0f, 0.95f);

            for (int plane = 0; plane < 2; plane++)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    float depth = side * 0.012f;
                    int center = vertices.Count;
                    vertices.Add(Plane(Vector2.zero, depth, plane));
                    colors.Add(red);
                    int start = vertices.Count;
                    for (int i = 0; i < outline.Length; i++)
                    {
                        vertices.Add(Plane(outline[i], depth, plane));
                        colors.Add(edge);
                    }

                    for (int i = 0; i < outline.Length; i++)
                    {
                        int a = start + i;
                        int b = start + ((i + 1) % outline.Length);
                        triangles.Add(center);
                        triangles.Add(a);
                        triangles.Add(b);
                        triangles.Add(center);
                        triangles.Add(b);
                        triangles.Add(a);
                    }
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "vc-mark-arrow";
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetColors(colors);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static Vector3 Plane(Vector2 point, float depth, int plane)
        {
            return plane == 0 ? new Vector3(point.x, point.y, depth) : new Vector3(depth, point.y, point.x);
        }
    }
}
