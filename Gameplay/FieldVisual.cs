using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The see-through sheet laid over a zone, with drifting dust or frost.
    /// </summary>
    public sealed class FieldVisual
    {
        private const int Rings = 16;
        private const int Spokes = 64;

        private static Material material;
        private readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Vector3 center;
        private readonly float radius;
        private readonly bool ice;

        /// <summary>
        /// Builds the sheet.
        /// </summary>
        /// <param name="center">The middle of the zone.</param>
        /// <param name="radius">The radius in meters.</param>
        /// <param name="ice">True for a frost sheet, false for churned earth.</param>
        public FieldVisual(Vector3 center, float radius, bool ice)
        {
            this.center = center;
            this.radius = radius;
            this.ice = ice;
            root = new GameObject(ice ? "vc-ice-sheet" : "vc-rough-ground");
            root.transform.position = center;
            mesh = new Mesh();
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            root.AddComponent<MeshRenderer>().sharedMaterial = SheetMaterial();
            Drape();
            Motes();
        }

        /// <summary>
        /// Lays the sheet over the ground as it is now.
        /// </summary>
        public void Drape()
        {
            if (root == null)
            {
                return;
            }

            int count = 1 + (Rings * Spokes);
            Vector3[] points = new Vector3[count];
            Color[] colors = new Color[count];
            points[0] = Ground(0f, 0f);
            colors[0] = Tint(0f, 0);
            for (int ring = 1; ring <= Rings; ring++)
            {
                float reach = radius * ring / Rings;
                for (int spoke = 0; spoke < Spokes; spoke++)
                {
                    float angle = spoke * Mathf.PI * 2f / Spokes;
                    int index = 1 + ((ring - 1) * Spokes) + spoke;
                    points[index] = Ground(Mathf.Cos(angle) * reach, Mathf.Sin(angle) * reach);
                    colors[index] = Tint(ring / (float)Rings, spoke);
                }
            }

            int[] triangles = new int[(Spokes * 3) + ((Rings - 1) * Spokes * 6)];
            int at = 0;
            for (int spoke = 0; spoke < Spokes; spoke++)
            {
                triangles[at++] = 0;
                triangles[at++] = 1 + ((spoke + 1) % Spokes);
                triangles[at++] = 1 + spoke;
            }

            for (int ring = 1; ring < Rings; ring++)
            {
                int inner = 1 + ((ring - 1) * Spokes);
                int outer = inner + Spokes;
                for (int spoke = 0; spoke < Spokes; spoke++)
                {
                    int next = (spoke + 1) % Spokes;
                    triangles[at++] = inner + spoke;
                    triangles[at++] = outer + next;
                    triangles[at++] = outer + spoke;
                    triangles[at++] = inner + spoke;
                    triangles[at++] = inner + next;
                    triangles[at++] = outer + next;
                }
            }

            mesh.Clear();
            mesh.vertices = points;
            mesh.colors = colors;
            mesh.triangles = triangles;
            mesh.RecalculateBounds();
        }

        /// <summary>
        /// Removes the sheet.
        /// </summary>
        public void Destroy()
        {
            if (root != null)
            {
                Object.Destroy(root);
            }

            Object.Destroy(mesh);
        }

        private Color Tint(float out01, int spoke)
        {
            float fleck = Mathf.PerlinNoise(out01 * 9f, spoke * 0.37f);
            bool rim = out01 > 0.93f;
            if (ice)
            {
                Color frost = Color.Lerp(new Color(0.55f, 0.8f, 1f, 0.34f), new Color(0.95f, 0.99f, 1f, 0.55f), fleck);
                return rim ? new Color(0.85f, 0.96f, 1f, 0.7f) : frost;
            }

            Color dirt = Color.Lerp(new Color(0.22f, 0.15f, 0.09f, 0.25f), new Color(0.5f, 0.4f, 0.27f, 0.45f), fleck);
            return rim ? new Color(0.6f, 0.45f, 0.25f, 0.65f) : dirt;
        }

        private Vector3 Ground(float x, float z)
        {
            Vector3 from = center + new Vector3(x, 6f, z);
            float y = center.y;
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            RaycastHit hit;
            if (Physics.Raycast(from, Vector3.down, out hit, 16f, mask, QueryTriggerInteraction.Ignore))
            {
                y = hit.point.y;
            }

            return new Vector3(x, y - center.y + 0.12f, z);
        }

        /// <summary>
        /// Throws up one short burst of dirt as the ground breaks, then removes itself.
        /// </summary>
        /// <param name="center">The middle of the burst.</param>
        /// <param name="radius">The radius in meters.</param>
        public static void DirtBurst(Vector3 center, float radius)
        {
            Material look = SheetMaterial();
            if (look == null)
            {
                return;
            }

            GameObject go = new GameObject("vc-dirt-burst");
            go.transform.position = center + (Vector3.up * 0.3f);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = system.main;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
            main.startColor = new Color(0.42f, 0.32f, 0.2f, 0.9f);
            main.gravityModifier = 1f;
            main.maxParticles = 600;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)Mathf.Min(600f, radius * 30f)) });
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(radius * 1.4f, 0.5f, radius * 1.4f);
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = look;
            system.Play();
            Object.Destroy(go, 2f);
        }

        private static Material SheetMaterial()
        {
            if (material == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader != null)
                {
                    material = new Material(shader);
                }
            }

            return material;
        }

        private void Motes()
        {
            if (material == null)
            {
                return;
            }

            GameObject go = new GameObject("vc-field-motes");
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = new Vector3(0f, 0.3f, 0f);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.startLifetime = 1.4f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(ice ? 0.05f : 0.15f, ice ? 0.14f : 0.45f);
            main.startColor = ice ? new Color(0.9f, 0.97f, 1f, 0.9f) : new Color(0.55f, 0.45f, 0.32f, 0.55f);
            main.gravityModifier = ice ? 0f : -0.04f;
            main.maxParticles = 600;
            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = radius * (ice ? 10f : 16f);
            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(radius * 1.4f, 1f, radius * 1.4f);
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = material;
        }
    }
}
