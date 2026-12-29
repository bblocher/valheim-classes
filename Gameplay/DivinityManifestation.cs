using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// A brief, faint divine figure surrounding the paladin, with low light and a slight glow on held weapons.
    /// </summary>
    [DefaultExecutionOrder(1100)]
    internal sealed class DivinityManifestation : MonoBehaviour
    {
        private const float Duration = 4f;
        private static readonly FieldInfo RightItem = AccessTools.Field(typeof(VisEquipment), "m_rightItemInstance");
        private static readonly FieldInfo LeftItem = AccessTools.Field(typeof(VisEquipment), "m_leftItemInstance");
        private static readonly FieldInfo RightHash = AccessTools.Field(typeof(VisEquipment), "m_currentRightItemHash");
        private static readonly FieldInfo LeftHash = AccessTools.Field(typeof(VisEquipment), "m_currentLeftItemHash");

        private readonly List<Vector3> vertices = new List<Vector3>();
        private readonly List<int> triangles = new List<int>();
        private readonly List<Color> colors = new List<Color>();
        private readonly List<HandGlow> hands = new List<HandGlow>();

        private sealed class HandGlow
        {
            internal FieldInfo Item;
            internal FieldInfo Hash;
            internal GameObject Weapon;
            internal readonly List<Renderer> Sources = new List<Renderer>();
            internal readonly List<GameObject> Copies = new List<GameObject>();
        }

        private Player player;
        private VisEquipment equipment;
        private Mesh mesh;
        private Material material;
        private Material weaponMaterial;
        private Light lightSource;
        private ParticleSystem motes;
        private float age;
        private float carry;

        internal void Begin(Player owner)
        {
            player = owner;
            Color gold = new Color(1f, 0.88f, 0.55f, 0.19f);
            Color white = new Color(1f, 0.98f, 0.88f, 0.24f);
            Color feather = new Color(1f, 0.93f, 0.70f, 0.15f);

            // Robed torso and a mantle that opens around both sides of the paladin.
            Tube(new[]
            {
                new Vector3(0f, 0.25f, -0.65f),
                new Vector3(0f, 0.95f, -0.62f),
                new Vector3(0f, 1.65f, -0.55f),
                new Vector3(0f, 2.25f, -0.48f),
                new Vector3(0f, 2.65f, -0.40f),
                new Vector3(0f, 2.82f, -0.38f),
                new Vector3(0f, 2.94f, -0.38f)
            }, new[] { 0.88f, 0.72f, 0.46f, 0.60f, 0.72f, 0.24f, 0.16f }, 0.42f, gold);

            Ellipsoid(new Vector3(0f, 2.98f, -0.38f), new Vector3(0.16f, 0.22f, 0.16f), gold);
            Ellipsoid(new Vector3(0f, 3.30f, -0.36f), new Vector3(0.27f, 0.36f, 0.26f), white);

            // A crown of small rays above the head.
            for (int i = -2; i <= 2; i++)
            {
                float x = i * 0.12f;
                float baseY = 3.53f - (Mathf.Abs(i) * 0.035f);
                float tipY = 3.88f - (Mathf.Abs(i) * 0.07f);
                Tube(new[] { new Vector3(x, baseY, -0.36f), new Vector3(x * 1.35f, tipY, -0.36f) },
                    new[] { 0.065f, 0.008f }, 1f, white);
            }

            const int haloSegments = 40;
            Vector3[] halo = new Vector3[haloSegments + 1];
            float[] haloRadius = new float[haloSegments + 1];
            for (int i = 0; i <= haloSegments; i++)
            {
                float a = i * Mathf.PI * 2f / haloSegments;
                halo[i] = new Vector3(Mathf.Cos(a) * 0.53f, 3.36f + (Mathf.Sin(a) * 0.53f), -0.68f);
                haloRadius[i] = 0.035f;
            }

            Tube(halo, haloRadius, 1f, new Color(1f, 0.95f, 0.72f, 0.34f));

            for (int side = -1; side <= 1; side += 2)
            {
                // Open arms reach forward around the paladin.
                Tube(new[]
                {
                    new Vector3(side * 0.55f, 2.64f, -0.42f),
                    new Vector3(side * 1.02f, 2.40f, -0.38f),
                    new Vector3(side * 1.30f, 1.94f, -0.05f),
                    new Vector3(side * 1.25f, 1.68f, 0.43f),
                    new Vector3(side * 1.03f, 1.62f, 0.80f)
                }, new[] { 0.29f, 0.27f, 0.23f, 0.20f, 0.13f }, 1f, gold);
                Ellipsoid(new Vector3(side * 0.96f, 1.64f, 0.91f), new Vector3(0.13f, 0.08f, 0.20f), white);

                // Side panels of the mantle curve around the paladin without covering the view in front.
                Mantle(side, new Color(1f, 0.85f, 0.48f, 0.15f));

                for (int f = 0; f < 9; f++)
                {
                    float t = f / 8f;
                    Vector3 start = new Vector3(side * (0.30f + (t * 0.30f)), 2.62f - (t * 0.30f), -0.82f);
                    Vector3 middle = new Vector3(side * (1.05f + (t * 0.45f)), 3.25f - (t * 0.85f), -0.91f);
                    Vector3 end = new Vector3(side * (1.35f + Mathf.Sin(t * Mathf.PI) * 0.85f), 4.05f - (t * 2.85f), -0.80f + (t * 0.20f));
                    Feather(start, middle, end, 0.22f, feather);
                }
            }

            mesh = new Mesh();
            mesh.name = "vc-channel-divinity";
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles, 0);
            mesh.SetColors(colors);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            GameObject figure = new GameObject("vc-divinity-figure");
            figure.transform.SetParent(transform, false);
            HolyPaladinEffects.Surface(figure, mesh, out material);
            weaponMaterial = DivineSmiteStrike.GlowMaterial();
            if (weaponMaterial != null)
            {
                weaponMaterial.color = new Color(1f, 0.88f, 0.48f, 0f);
            }

            GameObject lightObject = new GameObject("vc-divinity-light");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = Vector3.up * 1.8f;
            lightSource = lightObject.AddComponent<Light>();
            lightSource.type = LightType.Point;
            lightSource.color = new Color(1f, 0.90f, 0.65f);
            lightSource.range = 8f;
            lightSource.intensity = 0f;
            lightSource.shadows = LightShadows.None;

            motes = StormArt.Particles(transform, "vc-divinity-motes", 50, 0f);
            equipment = player.GetComponent<VisEquipment>();
            if (RightItem != null && RightHash != null)
            {
                hands.Add(new HandGlow { Item = RightItem, Hash = RightHash });
            }

            if (LeftItem != null && LeftHash != null)
            {
                hands.Add(new HandGlow { Item = LeftItem, Hash = LeftHash });
            }

            Apply(0f);
        }

        private void LateUpdate()
        {
            age += Time.deltaTime;
            if (player == null || player.IsDead() || age >= Duration)
            {
                Destroy(gameObject);
                return;
            }

            float fade = Mathf.Min(
                Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / 0.45f)),
                Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((Duration - age) / 0.85f)));
            Apply(fade);

            carry += Time.deltaTime * 12f;
            int count = Mathf.FloorToInt(carry);
            carry -= count;
            for (int h = 0; h < hands.Count; h++)
            {
                HandGlow hand = hands[h];
                if (hand.Weapon == null || !hand.Weapon.activeInHierarchy)
                {
                    continue;
                }

                for (int n = 0; n < count; n++)
                {
                    for (int r = 0; r < hand.Sources.Count; r++)
                    {
                        Renderer source = hand.Sources[r];
                        if (source == null || !source.enabled)
                        {
                            continue;
                        }

                        Bounds bounds = source.bounds;
                        Vector3 random = new Vector3(Random.Range(-1f, 1f), Random.Range(-1f, 1f), Random.Range(-1f, 1f));
                        Vector3 at = bounds.center + Vector3.Scale(bounds.extents, random) * 0.65f;
                        StormArt.Emit(motes, at, Vector3.up * 0.18f, Random.Range(0.04f, 0.075f), 0.35f,
                            new Color(1f, 0.91f, 0.58f, 0.45f * fade));
                        break;
                    }
                }
            }
        }

        private void Apply(float fade)
        {
            transform.position = player.transform.position;
            Vector3 forward = player.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(forward.normalized, Vector3.up);
            }

            if (material != null)
            {
                material.color = new Color(1f, 1f, 1f, fade * (0.94f + (0.06f * Mathf.Sin(age * 3f))));
            }

            float glow = 0.22f * fade;
            if (weaponMaterial != null)
            {
                weaponMaterial.color = new Color(1f, 0.88f, 0.48f, glow);
            }

            if (lightSource != null)
            {
                lightSource.intensity = 0.85f * fade;
            }

            if (equipment == null || weaponMaterial == null)
            {
                return;
            }

            for (int i = 0; i < hands.Count; i++)
            {
                HandGlow hand = hands[i];
                GameObject weapon = hand.Item.GetValue(equipment) as GameObject;
                if (weapon != null && ObjectDB.instance != null)
                {
                    int hash = (int)hand.Hash.GetValue(equipment);
                    GameObject prefab = ObjectDB.instance.GetItemPrefab(hash);
                    ItemDrop item = prefab != null ? prefab.GetComponent<ItemDrop>() : null;
                    if (item != null && item.m_itemData != null && item.m_itemData.m_shared != null)
                    {
                        ItemDrop.ItemData.ItemType type = item.m_itemData.m_shared.m_itemType;
                        if (type == ItemDrop.ItemData.ItemType.Shield || type == ItemDrop.ItemData.ItemType.Tool
                            || type == ItemDrop.ItemData.ItemType.Misc)
                        {
                            weapon = null;
                        }
                    }
                }

                if (weapon != hand.Weapon)
                {
                    ClearHand(hand);
                    hand.Weapon = weapon;
                    if (weapon != null)
                    {
                        AddWeaponGlow(hand);
                    }
                }

                for (int r = 0; r < hand.Copies.Count; r++)
                {
                    if (hand.Copies[r] != null && hand.Sources[r] != null)
                    {
                        hand.Copies[r].GetComponent<Renderer>().enabled = hand.Sources[r].enabled && fade > 0f;
                    }
                }
            }
        }

        private void AddWeaponGlow(HandGlow hand)
        {
            Renderer[] renderers = hand.Weapon.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer source = renderers[i];
                MeshFilter filter = source as MeshRenderer != null ? source.GetComponent<MeshFilter>() : null;
                SkinnedMeshRenderer skin = source as SkinnedMeshRenderer;
                Mesh sourceMesh = filter != null ? filter.sharedMesh : skin != null ? skin.sharedMesh : null;
                if (sourceMesh == null)
                {
                    continue;
                }

                GameObject copy = new GameObject("vc-divinity-weapon-glow");
                copy.transform.SetParent(source.transform, false);
                copy.layer = source.gameObject.layer;
                Material[] materials = new Material[Mathf.Max(1, sourceMesh.subMeshCount)];
                for (int m = 0; m < materials.Length; m++)
                {
                    materials[m] = weaponMaterial;
                }

                Renderer renderer;
                if (skin != null)
                {
                    SkinnedMeshRenderer skinned = copy.AddComponent<SkinnedMeshRenderer>();
                    skinned.sharedMesh = sourceMesh;
                    skinned.bones = skin.bones;
                    skinned.rootBone = skin.rootBone;
                    skinned.localBounds = skin.localBounds;
                    renderer = skinned;
                }
                else
                {
                    copy.AddComponent<MeshFilter>().sharedMesh = sourceMesh;
                    renderer = copy.AddComponent<MeshRenderer>();
                }

                renderer.sharedMaterials = materials;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.enabled = false;
                hand.Sources.Add(source);
                hand.Copies.Add(copy);
            }
        }

        private static void ClearHand(HandGlow hand)
        {
            for (int i = 0; i < hand.Copies.Count; i++)
            {
                if (hand.Copies[i] != null)
                {
                    Destroy(hand.Copies[i]);
                }
            }

            hand.Copies.Clear();
            hand.Sources.Clear();
            hand.Weapon = null;
        }

        private void Ellipsoid(Vector3 center, Vector3 size, Color color)
        {
            const int rows = 10;
            const int columns = 16;
            int start = vertices.Count;
            for (int y = 0; y <= rows; y++)
            {
                float v = Mathf.PI * y / rows;
                for (int x = 0; x <= columns; x++)
                {
                    float u = Mathf.PI * 2f * x / columns;
                    Vector3 n = new Vector3(Mathf.Sin(v) * Mathf.Cos(u), Mathf.Cos(v), Mathf.Sin(v) * Mathf.Sin(u));
                    vertices.Add(center + Vector3.Scale(n, size));
                    colors.Add(Shade(color, n));
                }
            }

            Grid(start, rows, columns);
        }

        private void Tube(Vector3[] points, float[] radii, float depth, Color color)
        {
            const int columns = 16;
            int start = vertices.Count;
            for (int i = 0; i < points.Length; i++)
            {
                Vector3 tangent = (points[Mathf.Min(i + 1, points.Length - 1)] - points[Mathf.Max(i - 1, 0)]).normalized;
                Vector3 reference = Mathf.Abs(Vector3.Dot(tangent, Vector3.forward)) > 0.9f ? Vector3.up : Vector3.forward;
                Vector3 a = Vector3.Cross(tangent, reference).normalized;
                Vector3 b = Vector3.Cross(tangent, a).normalized;
                for (int x = 0; x <= columns; x++)
                {
                    float angle = x * Mathf.PI * 2f / columns;
                    Vector3 normal = (a * Mathf.Cos(angle)) + (b * Mathf.Sin(angle));
                    Vector3 offset = (a * (Mathf.Cos(angle) * radii[i])) + (b * (Mathf.Sin(angle) * radii[i] * depth));
                    vertices.Add(points[i] + offset);
                    Color c = Shade(color, normal);
                    if (depth < 1f && i == 0)
                    {
                        c.a *= 0.15f;
                    }

                    colors.Add(c);
                }
            }

            Grid(start, points.Length - 1, columns);
        }

        private void Mantle(int side, Color color)
        {
            const int rows = 10;
            const int columns = 12;
            int start = vertices.Count;
            for (int y = 0; y <= rows; y++)
            {
                float v = y / (float)rows;
                for (int x = 0; x <= columns; x++)
                {
                    float u = x / (float)columns;
                    float angle = Mathf.Lerp(0f, 115f, u) * Mathf.Deg2Rad;
                    float radius = Mathf.Lerp(0.48f, 1.30f, Mathf.Sin(v * Mathf.PI * 0.5f));
                    vertices.Add(new Vector3(
                        side * Mathf.Sin(angle) * radius,
                        Mathf.Lerp(2.70f, 0.35f, v),
                        -0.10f - (Mathf.Cos(angle) * radius * 0.65f)));
                    Color c = color;
                    c.a *= Mathf.Sin(Mathf.PI * Mathf.Clamp(u, 0.08f, 1f)) * (1f - (0.75f * v * v));
                    colors.Add(c);
                }
            }

            Grid(start, rows, columns);
        }

        private void Feather(Vector3 a, Vector3 b, Vector3 c, float width, Color color)
        {
            const int rows = 10;
            const int columns = 2;
            int start = vertices.Count;
            for (int y = 0; y <= rows; y++)
            {
                float t = y / (float)rows;
                Vector3 center = ((1f - t) * (1f - t) * a) + (2f * (1f - t) * t * b) + (t * t * c);
                Vector3 tangent = ((2f * (1f - t)) * (b - a)) + (2f * t * (c - b));
                Vector3 across = Vector3.Cross(tangent.normalized, Vector3.forward).normalized;
                float w = width * Mathf.Sin(Mathf.PI * Mathf.Lerp(0.08f, 1f, t));
                for (int x = 0; x <= columns; x++)
                {
                    float u = (x - 1) / 1f;
                    vertices.Add(center + (across * (u * w)));
                    Color tint = color;
                    if (x != 1)
                    {
                        tint.a *= 0.30f;
                    }

                    colors.Add(tint);
                }
            }

            Grid(start, rows, columns);
        }

        private void Grid(int start, int rows, int columns)
        {
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    int a = start + (y * (columns + 1)) + x;
                    int b = a + 1;
                    int c = a + columns + 1;
                    int d = c + 1;
                    triangles.Add(a); triangles.Add(c); triangles.Add(b);
                    triangles.Add(b); triangles.Add(c); triangles.Add(d);
                }
            }
        }

        private static Color Shade(Color color, Vector3 normal)
        {
            Color c = color;
            float rim = Mathf.Abs(normal.x);
            c.a = Mathf.Clamp01(color.a * (0.75f + (0.40f * rim)));
            return c;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < hands.Count; i++)
            {
                ClearHand(hands[i]);
            }

            if (mesh != null)
            {
                Destroy(mesh);
            }

            if (material != null)
            {
                Destroy(material);
            }

            if (weaponMaterial != null)
            {
                Destroy(weaponMaterial);
            }
        }
    }
}
