using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    // The two Necromancer ties, drawn so they never share a path. Pain Distribution is a sagging chain of rusty iron
    // links on one side; Blood Tether is streams of blood arching along the other side, flowing into the creature.
    internal sealed class TetherVisual : MonoBehaviour
    {
        private const int Strands = 3;
        private const int Points = 28;
        private const int Drops = 22;
        private const float LinkSpacing = 0.17f;
        private const int MostLinks = 130;

        private static Mesh linkMesh;
        private static Material iron;

        private readonly List<Transform> links = new List<Transform>();
        private readonly List<LineRenderer> strands = new List<LineRenderer>();
        private readonly List<Transform> drops = new List<Transform>();
        private Player caster;
        private Character target;
        private bool chain;

        internal static GameObject Iron()
        {
            GameObject go = new GameObject("vc-pain-chain");
            go.AddComponent<TetherVisual>().chain = true;
            return go;
        }

        internal static GameObject Blood()
        {
            return new GameObject("vc-blood-tether").AddComponent<TetherVisual>().gameObject;
        }

        internal void Bind(Player from, Character to)
        {
            caster = from;
            target = to;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < drops.Count; i++)
            {
                if (drops[i] != null)
                {
                    Destroy(drops[i].GetComponent<MeshRenderer>().sharedMaterial);
                }
            }

            if (strands.Count > 0 && strands[0] != null)
            {
                Destroy(strands[0].sharedMaterial);
            }
        }

        private void LateUpdate()
        {
            if (caster == null || target == null)
            {
                return;
            }

            // Both ties start and end inside the two bodies. They only part in between: the chain sags to the left
            // and the blood arches to the right.
            Vector3 from = BodyCenter(caster);
            Vector3 to = BodyCenter(target);
            Vector3 flat = to - from;
            flat.y = 0f;
            Vector3 side = flat.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, flat.normalized) : caster.transform.right;
            if (chain)
            {
                DrawIron(from, to, side);
                return;
            }

            DrawBlood(from, to, side);
        }

        // The chest bone on a humanoid rig, which follows jumps and animation. Otherwise the middle of the body
        // capsule, read through its transform so it keeps pace with the drawn creature between physics steps.
        private static Vector3 BodyCenter(Character character)
        {
            Animator animator = GameRefs.AnimatorOf(character);
            if (animator != null && animator.isHuman)
            {
                Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                if (chest != null)
                {
                    return chest.position;
                }
            }

            CapsuleCollider capsule = character.GetCollider();
            return capsule != null ? capsule.transform.TransformPoint(capsule.center) : character.GetCenterPoint();
        }

        private void DrawIron(Vector3 from, Vector3 to, Vector3 side)
        {
            float length = Vector3.Distance(from, to);
            int count = Mathf.Clamp(Mathf.CeilToInt(length * 1.04f / LinkSpacing), 1, MostLinks);
            float size = Mathf.Max(1f, length * 1.04f / (count * LinkSpacing));
            float sag = Mathf.Min(0.55f, length * 0.07f);
            while (links.Count < count)
            {
                GameObject link = new GameObject("vc-iron-link");
                link.transform.SetParent(transform, false);
                link.AddComponent<MeshFilter>().sharedMesh = LinkMesh();
                link.AddComponent<MeshRenderer>().sharedMaterial = IronMaterial();
                links.Add(link.transform);
            }

            for (int i = 0; i < links.Count; i++)
            {
                bool show = i < count && length > 0.05f;
                links[i].gameObject.SetActive(show);
                if (!show)
                {
                    continue;
                }

                float t = (i + 0.5f) / count;
                Vector3 at = Chain(from, to, side, t, sag);
                Vector3 way = Chain(from, to, side, Mathf.Min(1f, t + 0.01f), sag) - Chain(from, to, side, Mathf.Max(0f, t - 0.01f), sag);
                if (way.sqrMagnitude < 0.000001f)
                {
                    continue;
                }

                Vector3 up = Mathf.Abs(Vector3.Dot(way.normalized, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
                links[i].position = at;
                links[i].rotation = Quaternion.LookRotation(way, up) * Quaternion.Euler(0f, 0f, (i & 1) == 0 ? 25f : 115f);
                links[i].localScale = Vector3.one * size;
            }
        }

        private static Vector3 Chain(Vector3 from, Vector3 to, Vector3 side, float t, float sag)
        {
            return Hang(from, to, t, -sag) - (side * (0.32f * Mathf.Sin(Mathf.PI * t)));
        }

        private static Vector3 Hang(Vector3 from, Vector3 to, float t, float bow)
        {
            return Vector3.Lerp(from, to, t) + (Vector3.up * (bow * 4f * t * (1f - t)));
        }

        private void DrawBlood(Vector3 from, Vector3 to, Vector3 side)
        {
            if (strands.Count == 0)
            {
                BuildBlood();
            }

            float length = Vector3.Distance(from, to);
            float arch = Mathf.Min(0.6f, length * 0.08f);
            float time = Time.time;
            for (int s = 0; s < strands.Count; s++)
            {
                for (int i = 0; i < Points; i++)
                {
                    float t = i / (float)(Points - 1);
                    strands[s].SetPosition(i, Stream(from, to, side, arch, t, s, time));
                }
            }

            for (int i = 0; i < drops.Count; i++)
            {
                // Every drop travels from the caster into the creature.
                float t = Mathf.Repeat((time * (3.2f / Mathf.Max(3f, length))) + (i / (float)drops.Count), 1f);
                Vector3 at = Stream(from, to, side, arch, t, i % Strands, time);
                drops[i].position = at;
                drops[i].localScale = Vector3.one * (0.07f + (0.06f * Mathf.Abs(Mathf.Sin(i * 1.7f)))) * Mathf.Clamp01(Mathf.Min(t, 1f - t) * 8f + 0.3f);
                SoftSprite.Face(drops[i]);
            }
        }

        // Each strand winds loosely around the arch, and its ripples run toward the creature.
        private static Vector3 Stream(Vector3 from, Vector3 to, Vector3 side, float arch, float t, int strand, float time)
        {
            float turn = (t * 11f) - (time * 6f) + (strand * 2.094f);
            float wide = Mathf.Sin(Mathf.PI * t) * 0.11f;
            return Hang(from, to, t, arch) + (side * ((0.24f * Mathf.Sin(Mathf.PI * t)) + (Mathf.Cos(turn) * wide))) + (Vector3.up * (Mathf.Sin(turn) * wide));
        }

        private void BuildBlood()
        {
            Shader shader = Shader.Find("Sprites/Default");
            Material line = shader != null ? new Material(shader) : null;
            Color dark = new Color(0.45f, 0.01f, 0.02f, 0.72f);
            Color bright = new Color(0.82f, 0.03f, 0.03f, 0.85f);
            for (int s = 0; s < Strands; s++)
            {
                GameObject go = new GameObject("vc-blood-stream");
                go.transform.SetParent(transform, false);
                LineRenderer strand = go.AddComponent<LineRenderer>();
                strand.useWorldSpace = true;
                strand.positionCount = Points;
                strand.widthCurve = new AnimationCurve(new Keyframe(0f, 0.015f), new Keyframe(0.5f, 0.045f), new Keyframe(1f, 0.02f));
                strand.startColor = s == 0 ? bright : dark;
                strand.endColor = s == 0 ? bright : dark;
                strand.sharedMaterial = line;
                strand.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                strands.Add(strand);
            }

            for (int i = 0; i < Drops; i++)
            {
                drops.Add(SoftSprite.Make(transform, bright, 0.1f));
            }
        }

        // An oval iron ring lying along the chain (+z), with a rough round bar.
        private static Mesh LinkMesh()
        {
            if (linkMesh != null)
            {
                return linkMesh;
            }

            const int around = 20;
            const int bar = 8;
            const float halfLength = 0.12f;
            const float halfWidth = 0.068f;
            const float thick = 0.022f;
            List<Vector3> points = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> uv = new List<Vector2>();
            List<int> tris = new List<int>();
            for (int i = 0; i <= around; i++)
            {
                float a = i / (float)around * Mathf.PI * 2f;
                // Straight sides and round ends.
                float c = Mathf.Cos(a);
                float s = Mathf.Sin(a);
                Vector3 center = new Vector3(Mathf.Sign(s) * Mathf.Pow(Mathf.Abs(s), 0.6f) * (halfWidth - thick), 0f, Mathf.Sign(c) * Mathf.Pow(Mathf.Abs(c), 0.8f) * (halfLength - thick));
                Vector3 outward = new Vector3(s / (halfWidth - thick), 0f, c / (halfLength - thick)).normalized;
                for (int j = 0; j <= bar; j++)
                {
                    float b = j / (float)bar * Mathf.PI * 2f;
                    Vector3 normal = (outward * Mathf.Cos(b)) + (Vector3.up * Mathf.Sin(b));
                    points.Add(center + (normal * thick));
                    normals.Add(normal);
                    uv.Add(new Vector2(i / (float)around * 3f, j / (float)bar));
                }
            }

            for (int i = 0; i < around; i++)
            {
                for (int j = 0; j < bar; j++)
                {
                    int a = (i * (bar + 1)) + j;
                    int b = a + bar + 1;
                    Face(points, normals, tris, a, b, a + 1);
                    Face(points, normals, tris, a + 1, b, b + 1);
                }
            }

            linkMesh = new Mesh();
            linkMesh.name = "vc_iron_link";
            linkMesh.SetVertices(points);
            linkMesh.SetNormals(normals);
            linkMesh.SetUVs(0, uv);
            linkMesh.SetTriangles(tris, 0);
            linkMesh.RecalculateTangents();
            linkMesh.RecalculateBounds();
            return linkMesh;
        }

        private static void Face(List<Vector3> points, List<Vector3> normals, List<int> tris, int a, int b, int c)
        {
            bool outward = Vector3.Dot(Vector3.Cross(points[b] - points[a], points[c] - points[a]), normals[a] + normals[b] + normals[c]) >= 0f;
            tris.Add(a);
            tris.Add(outward ? b : c);
            tris.Add(outward ? c : b);
        }

        // Dark iron blotched with rust and pitted with black.
        private static Material IronMaterial()
        {
            if (iron != null)
            {
                return iron;
            }

            const int size = 64;
            Texture2D rust = new Texture2D(size, size, TextureFormat.RGBA32, true);
            System.Random random = new System.Random(7);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float blotch = Mathf.PerlinNoise(x * 0.11f, y * 0.11f);
                    float fine = Mathf.PerlinNoise((x * 0.4f) + 11f, (y * 0.4f) + 5f);
                    Color color = Color.Lerp(new Color(0.16f, 0.14f, 0.13f, 1f), new Color(0.48f, 0.21f, 0.08f, 1f), Mathf.Clamp01((blotch - 0.38f) * 3.5f));
                    color = Color.Lerp(color, new Color(0.66f, 0.36f, 0.14f, 1f), Mathf.Clamp01((fine - 0.66f) * 4f));
                    float grain = 0.82f + ((float)random.NextDouble() * 0.3f);
                    rust.SetPixel(x, y, new Color(color.r * grain, color.g * grain, color.b * grain, 1f));
                }
            }

            rust.Apply(true);
            Shader shader = Shader.Find("Standard");
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            iron = new Material(shader);
            iron.name = "vc_rusty_iron";
            iron.mainTexture = rust;
            if (iron.HasProperty("_Metallic"))
            {
                iron.SetFloat("_Metallic", 0.45f);
                iron.SetFloat("_Glossiness", 0.28f);
            }

            return iron;
        }
    }

    // A soft round dot that always faces the camera: blood drops, dust puffs, and shaken snow.
    internal static class SoftSprite
    {
        private static Texture2D dot;
        private static Mesh quad;
        private static Shader shader;

        internal static Transform Make(Transform parent, Color color, float size)
        {
            GameObject go = new GameObject("vc-soft");
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = Quad();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (shader == null)
            {
                shader = Shader.Find("Sprites/Default");
            }

            if (shader != null)
            {
                Material skin = new Material(shader);
                skin.mainTexture = Dot();
                skin.color = color;
                renderer.sharedMaterial = skin;
            }

            return go.transform;
        }

        // A sprite that borrows its owner's material, so the owner destroys it once.
        internal static Transform Shared(Transform parent, Material material, float size)
        {
            GameObject go = new GameObject("vc-soft");
            go.transform.SetParent(parent, false);
            go.transform.localScale = Vector3.one * size;
            go.AddComponent<MeshFilter>().sharedMesh = Quad();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;
            return go.transform;
        }

        internal static Texture2D DotTexture()
        {
            return Dot();
        }

        internal static void Face(Transform sprite)
        {
            Camera camera = Camera.main;
            if (camera != null)
            {
                sprite.rotation = camera.transform.rotation;
            }
        }

        private static Mesh Quad()
        {
            if (quad != null)
            {
                return quad;
            }

            quad = new Mesh();
            quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            quad.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            quad.RecalculateBounds();
            return quad;
        }

        private static Texture2D Dot()
        {
            if (dot != null)
            {
                return dot;
            }

            const int size = 32;
            dot = new Texture2D(size, size, TextureFormat.RGBA32, false);
            dot.wrapMode = TextureWrapMode.Clamp;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = new Vector2(x - 15.5f, y - 15.5f).magnitude / 15.5f;
                    dot.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01((1f - d) * 1.8f)));
                }
            }

            dot.Apply();
            return dot;
        }
    }

    // A short burst of soft dots that fly out, grow or shrink, fade, and are gone.
    internal sealed class Puff : MonoBehaviour
    {
        private readonly List<Transform> bits = new List<Transform>();
        private readonly List<Vector3> speeds = new List<Vector3>();
        private readonly List<Material> skins = new List<Material>();
        private Color tint;
        private float life;
        private float age;
        private float size;
        private float grow;
        private float fall;

        internal static void Burst(Vector3 at, Color color, int count, float size, float grow, float spread, float lift, float fall, float life)
        {
            Puff puff = new GameObject("vc-puff").AddComponent<Puff>();
            puff.transform.position = at;
            puff.tint = color;
            puff.life = life;
            puff.size = size;
            puff.grow = grow;
            puff.fall = fall;
            for (int i = 0; i < count; i++)
            {
                Transform bit = SoftSprite.Make(puff.transform, color, size);
                Vector3 way = Random.insideUnitSphere;
                way.y = Mathf.Abs(way.y) * 0.5f;
                puff.speeds.Add((way * spread) + (Vector3.up * lift));
                puff.bits.Add(bit);
                puff.skins.Add(bit.GetComponent<MeshRenderer>().sharedMaterial);
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= life)
            {
                for (int i = 0; i < skins.Count; i++)
                {
                    Destroy(skins[i]);
                }

                Destroy(gameObject);
                return;
            }

            float left = 1f - (age / life);
            for (int i = 0; i < bits.Count; i++)
            {
                speeds[i] += Vector3.down * (fall * Time.deltaTime);
                bits[i].position += speeds[i] * Time.deltaTime;
                bits[i].localScale = Vector3.one * (size * (1f + (grow * (age / life))));
                SoftSprite.Face(bits[i]);
                if (skins[i] != null)
                {
                    skins[i].color = new Color(tint.r, tint.g, tint.b, tint.a * left);
                }
            }
        }
    }
}
