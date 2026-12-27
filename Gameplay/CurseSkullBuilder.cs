using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Builds one Curse skull in a space where the skull is one unit across, with its face toward local forward.
    /// Only meshes are copied from the skeleton trophy, so nothing is networked, lit, or collidable.
    /// </summary>
    internal static class CurseSkullBuilder
    {
        private const int Blunt = 0;
        private const int Slash = 1;
        private const int Pierce = 2;
        private const int Fire = 3;
        private const int Frost = 4;
        private const int Lightning = 5;
        private const int Poison = 6;

        /// <summary>Index of the plain purple skull that Possession uses. It carries no damage type extras.</summary>
        internal const int Possessed = 7;

        private static readonly Color[] Tints =
        {
            new Color(0.78f, 0.56f, 0.32f, 1f),
            new Color(0.78f, 0.1f, 0.14f, 1f),
            new Color(0.66f, 0.72f, 0.82f, 1f),
            new Color(1f, 0.45f, 0.08f, 1f),
            new Color(0.62f, 0.85f, 1f, 1f),
            new Color(0.15f, 0.5f, 1f, 1f),
            new Color(0.25f, 0.85f, 0.18f, 1f),
            new Color(0.62f, 0.2f, 0.95f, 1f)
        };

        private static readonly Dictionary<long, Material> tinted = new Dictionary<long, Material>();
        private static readonly Dictionary<Color, Material> flat = new Dictionary<Color, Material>();
        private static Material soft;
        private static Mesh spike;
        private static Mesh crystal;

        /// <summary>
        /// Builds the skull and the extras that show which damage type it stands for.
        /// </summary>
        /// <param name="type">Index of the damage type, in the order Curse stores them.</param>
        /// <returns>The pivot of the new skull.</returns>
        internal static Transform Build(int type)
        {
            Transform pivot = new GameObject("vc-curse-skull").transform;
            AddSkull(pivot, type);
            switch (type)
            {
                case Pierce:
                    AddArrow(pivot);
                    break;
                case Blunt:
                    AddHammer(pivot);
                    break;
                case Slash:
                    AddSword(pivot);
                    break;
                case Fire:
                    AddFlame(pivot);
                    break;
                case Frost:
                    AddCrystals(pivot);
                    break;
                case Lightning:
                    AddArcs(pivot);
                    break;
                case Poison:
                    AddMist(pivot, new Color(0.3f, 0.9f, 0.2f, 0.22f), 12f);
                    break;
            }

            return pivot;
        }

        private static void AddSkull(Transform pivot, int type)
        {
            Vector3 size;
            if (!CopySkull(pivot, source => Tint(source, type), out size))
            {
                Shape(pivot, PrimitiveType.Sphere, Vector3.zero, Vector3.one, Vector3.zero, Tints[type]);
            }
        }

        /// <summary>
        /// Copies the skeleton trophy's meshes under a pivot, one unit across, centered, and facing local forward.
        /// </summary>
        /// <param name="pivot">The parent of the new skull model.</param>
        /// <param name="paint">Gives the material to use in place of each trophy material.</param>
        /// <param name="size">The copied skull's width, height, and depth in pivot units.</param>
        /// <returns>False when the trophy meshes are not available.</returns>
        internal static bool CopySkull(Transform pivot, System.Func<Material, Material> paint, out Vector3 size)
        {
            size = Vector3.one;
            GameObject model = new GameObject("model");
            model.transform.SetParent(pivot, false);
            GameObject prefab = ZNetScene.instance == null ? null : ZNetScene.instance.GetPrefab("TrophySkeleton");
            if (prefab != null)
            {
                foreach (MeshRenderer source in prefab.GetComponentsInChildren<MeshRenderer>(true))
                {
                    MeshFilter filter = source.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null || !source.enabled || !source.gameObject.activeSelf)
                    {
                        continue;
                    }

                    Matrix4x4 local = prefab.transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
                    GameObject part = new GameObject("mesh");
                    part.transform.SetParent(model.transform, false);
                    part.transform.localPosition = local.GetColumn(3);
                    part.transform.localRotation = local.rotation;
                    part.transform.localScale = local.lossyScale;
                    part.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
                    Material[] materials = source.sharedMaterials;
                    Material[] colored = new Material[materials.Length];
                    for (int i = 0; i < materials.Length; i++)
                    {
                        colored[i] = paint(materials[i]);
                    }

                    Quiet(part.AddComponent<MeshRenderer>()).sharedMaterials = colored;
                }
            }

            if (model.transform.childCount == 0)
            {
                Object.Destroy(model);
                return false;
            }

            SkillCast.FaceSkullForward(model);

            // The trophy has its own size and pivot, so it is scaled to one unit and centered.
            Bounds bounds = new Bounds();
            bool any = false;
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>())
            {
                Matrix4x4 toPivot = pivot.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                Bounds mesh = filter.sharedMesh.bounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    Vector3 sign = new Vector3((corner & 1) == 0 ? -1f : 1f, (corner & 2) == 0 ? -1f : 1f, (corner & 4) == 0 ? -1f : 1f);
                    Vector3 point = toPivot.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents, sign));
                    if (!any)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        any = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            float widest = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
            if (widest > 0.0001f)
            {
                model.transform.localScale = Vector3.one / widest;
                model.transform.localPosition = -bounds.center / widest;
                size = bounds.size / widest;
            }

            return true;
        }

        private static Material Tint(Material source, int type)
        {
            if (source == null)
            {
                return Flat(Tints[type]);
            }

            long key = ((long)source.GetInstanceID() * 16L) + type;
            Material material;
            if (tinted.TryGetValue(key, out material) && material != null)
            {
                return material;
            }

            material = new Material(source);
            if (material.HasProperty("_Color"))
            {
                material.color = Tints[type];
            }

            if (material.HasProperty("_EmissionColor"))
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Tints[type] * 0.35f);
            }

            tinted[key] = material;
            return material;
        }

        private static Material Flat(Color color)
        {
            Material material;
            if (flat.TryGetValue(color, out material) && material != null)
            {
                return material;
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Custom/Piece");
            }

            material = new Material(shader);
            material.color = color;
            flat[color] = material;
            return material;
        }

        private static Renderer Quiet(Renderer renderer)
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private static Transform Shape(Transform parent, PrimitiveType shape, Vector3 at, Vector3 size, Vector3 turn, Color color)
        {
            GameObject part = GameObject.CreatePrimitive(shape);
            Collider body = part.GetComponent<Collider>();
            if (body != null)
            {
                Object.DestroyImmediate(body);
            }

            Place(part.transform, parent, at, size, turn);
            Quiet(part.GetComponent<Renderer>()).sharedMaterial = Flat(color);
            return part.transform;
        }

        private static void Solid(Transform parent, Mesh mesh, Vector3 at, Vector3 size, Quaternion turn, Color color)
        {
            GameObject part = new GameObject("part");
            Place(part.transform, parent, at, size, turn.eulerAngles);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            Quiet(part.AddComponent<MeshRenderer>()).sharedMaterial = Flat(color);
        }

        private static void Place(Transform part, Transform parent, Vector3 at, Vector3 size, Vector3 turn)
        {
            part.SetParent(parent, false);
            part.localPosition = at;
            part.localScale = size;
            part.localRotation = Quaternion.Euler(turn);
        }

        // Runs side to side through the skull: shaft, head, and fletching.
        private static void AddArrow(Transform pivot)
        {
            Color wood = new Color(0.45f, 0.28f, 0.14f, 1f);
            Color steel = new Color(0.82f, 0.85f, 0.9f, 1f);
            Color feather = new Color(0.93f, 0.9f, 0.82f, 1f);
            Shape(pivot, PrimitiveType.Cylinder, Vector3.zero, new Vector3(0.07f, 0.9f, 0.07f), new Vector3(0f, 0f, 90f), wood);
            Solid(pivot, Spike(), new Vector3(0.88f, 0f, 0f), new Vector3(0.24f, 0.32f, 0.24f), Quaternion.Euler(0f, 0f, -90f), steel);
            for (int i = 0; i < 2; i++)
            {
                float x = -0.72f - (i * 0.14f);
                Shape(pivot, PrimitiveType.Cube, new Vector3(x, 0f, 0f), new Vector3(0.1f, 0.34f, 0.02f), new Vector3(0f, 0f, -25f), feather);
                Shape(pivot, PrimitiveType.Cube, new Vector3(x, 0f, 0f), new Vector3(0.1f, 0.02f, 0.34f), new Vector3(0f, 25f, 0f), feather);
            }
        }

        // Stands on the crown: handle and head.
        private static void AddHammer(Transform pivot)
        {
            Shape(pivot, PrimitiveType.Cylinder, new Vector3(0f, 0.68f, 0f), new Vector3(0.11f, 0.26f, 0.11f), Vector3.zero, new Color(0.42f, 0.26f, 0.13f, 1f));
            Shape(pivot, PrimitiveType.Cube, new Vector3(0f, 1.02f, 0f), new Vector3(0.68f, 0.32f, 0.32f), Vector3.zero, new Color(0.42f, 0.42f, 0.45f, 1f));
            Color bronze = new Color(0.72f, 0.5f, 0.22f, 1f);
            Shape(pivot, PrimitiveType.Cube, new Vector3(-0.27f, 1.02f, 0f), new Vector3(0.07f, 0.36f, 0.36f), Vector3.zero, bronze);
            Shape(pivot, PrimitiveType.Cube, new Vector3(0.27f, 1.02f, 0f), new Vector3(0.07f, 0.36f, 0.36f), Vector3.zero, bronze);
        }

        // Runs through the skull at a slant: blade and point on one side, crossguard and hilt on the other.
        private static void AddSword(Transform pivot)
        {
            Transform sword = new GameObject("sword").transform;
            Place(sword, pivot, Vector3.zero, Vector3.one, new Vector3(0f, 0f, 32f));
            Color steel = new Color(0.84f, 0.87f, 0.92f, 1f);
            Color iron = new Color(0.3f, 0.3f, 0.34f, 1f);
            Shape(sword, PrimitiveType.Cube, new Vector3(0.14f, 0f, 0f), new Vector3(1.4f, 0.15f, 0.04f), Vector3.zero, steel);
            Solid(sword, Spike(), new Vector3(0.93f, 0f, 0f), new Vector3(0.15f, 0.2f, 0.04f), Quaternion.Euler(0f, 0f, -90f), steel);
            Shape(sword, PrimitiveType.Cube, new Vector3(-0.6f, 0f, 0f), new Vector3(0.09f, 0.52f, 0.11f), Vector3.zero, iron);
            Shape(sword, PrimitiveType.Cylinder, new Vector3(-0.78f, 0f, 0f), new Vector3(0.09f, 0.14f, 0.09f), new Vector3(0f, 0f, 90f), new Color(0.35f, 0.18f, 0.1f, 1f));
            Shape(sword, PrimitiveType.Sphere, new Vector3(-0.96f, 0f, 0f), new Vector3(0.15f, 0.15f, 0.15f), Vector3.zero, iron);
        }

        private static void AddFlame(Transform pivot)
        {
            ParticleSystem flame = BeamVisual.CloneFlame();
            if (flame == null)
            {
                AddMist(pivot, new Color(1f, 0.45f, 0.05f, 0.5f), 18f);
                return;
            }

            ParticleSystem.MainModule main = flame.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            float natural = flame.transform.localScale.x;
            flame.transform.SetParent(pivot, false);
            flame.transform.localPosition = new Vector3(0f, 0.25f, 0f);
            flame.transform.localScale = Vector3.one * (natural * 2.2f);
        }

        private static void AddCrystals(Transform pivot)
        {
            Color ice = new Color(0.45f, 0.95f, 1f, 0.6f);
            Vector3[] directions =
            {
                new Vector3(0f, 1f, -0.2f),
                new Vector3(0.75f, 0.65f, 0f),
                new Vector3(-0.75f, 0.65f, 0f),
                new Vector3(1f, -0.15f, -0.2f),
                new Vector3(-1f, -0.15f, -0.2f),
                new Vector3(0.45f, 0.35f, -0.85f),
                new Vector3(-0.45f, 0.35f, -0.85f)
            };
            for (int i = 0; i < directions.Length; i++)
            {
                Vector3 out3 = directions[i].normalized;
                float length = i % 2 == 0 ? 0.55f : 0.42f;
                Solid(pivot, Crystal(), out3 * 0.6f, new Vector3(0.17f, length, 0.17f), Quaternion.FromToRotation(Vector3.up, out3), ice);
            }
        }

        private static void AddArcs(Transform pivot)
        {
            GameObject set = new GameObject("arcs");
            set.transform.SetParent(pivot, false);
            LightningArcs arcs = set.AddComponent<LightningArcs>();
            for (int i = 0; i < 5; i++)
            {
                GameObject line = new GameObject("arc");
                line.transform.SetParent(set.transform, false);
                LineRenderer arc = line.AddComponent<LineRenderer>();
                arc.useWorldSpace = false;
                arc.sharedMaterial = Flat(new Color(0.65f, 0.85f, 1f, 0.95f));
                Quiet(arc);
                arcs.Add(arc);
            }
        }

        private static void AddMist(Transform pivot, Color color, float rate)
        {
            GameObject cloud = new GameObject("mist");
            cloud.transform.SetParent(pivot, false);
            ParticleSystem system = cloud.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = system.main;
            main.loop = true;
            main.startLifetime = 1.1f;
            main.startSpeed = 0.12f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.05f);
            main.startColor = color;
            main.maxParticles = 30;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = rate;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;

            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.35f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);

            ParticleSystemRenderer renderer = cloud.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = Soft();
            Quiet(renderer);
            system.Play();
        }

        // A round, soft-edged particle so the mist does not show as squares.
        private static Material Soft()
        {
            if (soft != null)
            {
                return soft;
            }

            const int side = 32;
            Texture2D texture = new Texture2D(side, side, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < side; y++)
            {
                for (int x = 0; x < side; x++)
                {
                    float dx = ((x + 0.5f) / side * 2f) - 1f;
                    float dy = ((y + 0.5f) / side * 2f) - 1f;
                    float alpha = Mathf.Clamp01(1f - Mathf.Sqrt((dx * dx) + (dy * dy)));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
                }
            }

            texture.Apply();
            soft = new Material(Flat(Color.white).shader);
            soft.mainTexture = texture;
            return soft;
        }

        private static Mesh Spike()
        {
            if (spike == null)
            {
                spike = Pointed(new Vector3(0f, -0.5f, 0f));
            }

            return spike;
        }

        private static Mesh Crystal()
        {
            if (crystal == null)
            {
                crystal = Pointed(new Vector3(0f, -0.5f, 0f), true);
            }

            return crystal;
        }

        // A four-sided point, or a double-ended gem when "gem" is set. Both faces are drawn.
        private static Mesh Pointed(Vector3 bottom, bool gem = false)
        {
            float waist = gem ? 0f : -0.5f;
            Vector3[] vertices =
            {
                new Vector3(0f, 0.5f, 0f),
                new Vector3(0.5f, waist, 0f),
                new Vector3(0f, waist, 0.5f),
                new Vector3(-0.5f, waist, 0f),
                new Vector3(0f, waist, -0.5f),
                bottom
            };
            List<int> triangles = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                int a = 1 + i;
                int b = 1 + ((i + 1) % 4);
                triangles.AddRange(new[] { 0, b, a, 0, a, b, 5, a, b, 5, b, a });
            }

            Color[] colors = new Color[vertices.Length];
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i] = i == 0 || i % 2 == 0 ? Color.white : new Color(0.75f, 0.75f, 0.75f, 1f);
            }

            Mesh mesh = new Mesh();
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
