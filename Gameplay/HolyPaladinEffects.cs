using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Synchronized visual and sound effects for Paladin Cleanse and Channel Divinity.
    /// </summary>
    internal static class HolyPaladinEffects
    {
        private const string Rpc = "VC_HolyPaladinEffect";
        private static ZRoutedRpc listening;
        private static readonly Dictionary<int, GameObject> cleanses = new Dictionary<int, GameObject>();
        private static readonly Dictionary<int, GameObject> divinities = new Dictionary<int, GameObject>();

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, float>(Rpc, OnReceive);
        }

        internal static void Cleanse(Player player, float radius)
        {
            Send(player, radius);
        }

        internal static void ChannelDivinity(Player player)
        {
            Send(player, 0f);
        }

        private static void Send(Player player, float radius)
        {
            if (player == null)
            {
                return;
            }

            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, radius);
                return;
            }

            Draw(player, radius);
        }

        private static void OnReceive(long sender, ZDOID id, float radius)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player player = go != null ? go.GetComponent<Player>() : null;
            if (player != null)
            {
                Draw(player, radius);
            }
        }

        private static void Draw(Player player, float radius)
        {
            Dictionary<int, GameObject> active = radius > 0f ? cleanses : divinities;
            int key = player.GetInstanceID();
            GameObject previous;
            if (active.TryGetValue(key, out previous) && previous != null)
            {
                Object.Destroy(previous);
            }

            GameObject root = new GameObject(radius > 0f ? "vc-cleanse-light" : "vc-channel-divinity");
            root.transform.position = player.transform.position;
            if (radius > 0f)
            {
                root.AddComponent<CleanseWave>().Begin(player, radius);
            }
            else
            {
                root.AddComponent<DivinityManifestation>().Begin(player);
            }

            active[key] = root;
        }

        internal static MeshRenderer Surface(GameObject root, Mesh mesh, out Material material)
        {
            root.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = root.AddComponent<MeshRenderer>();
            material = DivineSmiteStrike.GlowMaterial();
            if (material != null)
            {
                renderer.sharedMaterial = material;
            }
            else
            {
                renderer.enabled = false;
            }

            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
    }

    /// <summary>
    /// A soft blanket of holy light spreading over the ground from the paladin, followed by a holy chord.
    /// </summary>
    internal sealed class CleanseWave : MonoBehaviour
    {
        private const float Duration = 2.3f;
        private const float SpreadSeconds = 1.35f;
        private const float SoundDelay = 0.35f;
        private const int Segments = 64;
        private const int Rings = 20;
        private const int Layers = 2;

        private static AudioClip holySound;
        private Mesh mesh;
        private Material material;
        private Vector3[] vertices;
        private Color[] colors;
        private float[] ground;
        private Light glow;
        private ParticleSystem motes;
        private Player player;
        private bool local;
        private bool sounded;
        private float radius;
        private float age;
        private float carry;

        internal void Begin(Player owner, float reach)
        {
            player = owner;
            local = State.ClassAudio.IsLocalPlayer(owner);
            radius = reach;
            int layerSize = 1 + (Rings * Segments);
            vertices = new Vector3[layerSize * Layers];
            colors = new Color[vertices.Length];
            ground = new float[layerSize];
            int mask = LayerMask.GetMask("Default", "static_solid", "Default_small", "piece", "terrain", "vehicle");

            ground[0] = Ground(0f, 0f, mask);
            for (int ring = 1; ring <= Rings; ring++)
            {
                float distance = radius * ring / Rings;
                for (int s = 0; s < Segments; s++)
                {
                    float angle = s * Mathf.PI * 2f / Segments;
                    ground[Index(ring, s)] = Ground(Mathf.Cos(angle) * distance, Mathf.Sin(angle) * distance, mask);
                }
            }

            List<int> triangles = new List<int>();
            for (int layer = 0; layer < Layers; layer++)
            {
                int offset = layer * layerSize;
                for (int ring = 0; ring <= Rings; ring++)
                {
                    int count = ring == 0 ? 1 : Segments;
                    for (int s = 0; s < count; s++)
                    {
                        int index = Index(ring, s);
                        float angle = s * Mathf.PI * 2f / Segments;
                        float distance = radius * ring / Rings;
                        vertices[offset + index] = new Vector3(
                            Mathf.Cos(angle) * distance,
                            ground[index] + (layer == 0 ? 0.10f : 0.48f),
                            Mathf.Sin(angle) * distance);
                    }
                }

                for (int s = 0; s < Segments; s++)
                {
                    int next = (s + 1) % Segments;
                    triangles.Add(offset);
                    triangles.Add(offset + Index(1, next));
                    triangles.Add(offset + Index(1, s));
                    for (int ring = 1; ring < Rings; ring++)
                    {
                        int a = offset + Index(ring, s);
                        int b = offset + Index(ring, next);
                        int c = offset + Index(ring + 1, s);
                        int d = offset + Index(ring + 1, next);
                        triangles.Add(a); triangles.Add(b); triangles.Add(c);
                        triangles.Add(b); triangles.Add(d); triangles.Add(c);
                    }
                }
            }

            mesh = new Mesh();
            mesh.name = "vc-cleanse-light";
            mesh.MarkDynamic();
            mesh.vertices = vertices;
            mesh.colors = colors;
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            HolyPaladinEffects.Surface(gameObject, mesh, out material);

            GameObject lightObject = new GameObject("vc-cleanse-glow");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = Vector3.up * 1.2f;
            glow = lightObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.90f, 0.62f);
            glow.range = radius + 2f;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
            motes = StormArt.Particles(transform, "vc-cleanse-motes", 160, -0.02f);
            Redraw();
        }

        private static int Index(int ring, int segment)
        {
            return ring == 0 ? 0 : 1 + ((ring - 1) * Segments) + segment;
        }

        private float Ground(float x, float z, int mask)
        {
            Vector3 origin = transform.position + new Vector3(x, 1.8f, z);
            RaycastHit hit;
            if (Physics.Raycast(origin, Vector3.down, out hit, 5f, mask, QueryTriggerInteraction.Ignore))
            {
                return hit.point.y - transform.position.y;
            }

            return 0f;
        }

        private float Front()
        {
            float t = Mathf.Clamp01(age / SpreadSeconds);
            return 1f - ((1f - t) * (1f - t));
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (!sounded && age >= SoundDelay)
            {
                sounded = true;
                Vector3 at = player != null ? player.transform.position + Vector3.up : transform.position + Vector3.up;
                ArcaneSounds.Play(HolySound(), at, 0.75f, local);
            }

            if (age >= Duration)
            {
                Destroy(gameObject);
                return;
            }

            Redraw();
            if (age < Duration - 0.55f)
            {
                carry += Time.deltaTime * 75f;
                int count = Mathf.FloorToInt(carry);
                carry -= count;
                float front = Front();
                for (int i = 0; i < count; i++)
                {
                    int s = Random.Range(0, Segments);
                    float f = Mathf.Clamp01(front * Random.Range(0.55f, 1f));
                    int ring = Mathf.Clamp(Mathf.RoundToInt(f * Rings), 0, Rings);
                    float angle = s * Mathf.PI * 2f / Segments;
                    Vector3 direction = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                    Vector3 at = transform.position + (direction * (radius * f)) + (Vector3.up * (ground[Index(ring, s)] + 0.15f));
                    Vector3 velocity = (direction * 0.65f) + (Vector3.up * Random.Range(0.25f, 0.7f));
                    StormArt.Emit(motes, at, velocity, Random.Range(0.06f, 0.15f), Random.Range(0.35f, 0.65f),
                        Color.Lerp(new Color(1f, 0.84f, 0.40f, 0.75f), new Color(1f, 1f, 0.90f, 0.75f), Random.value));
                }
            }
        }

        private void Redraw()
        {
            float front = Front();
            float appear = Mathf.Clamp01(age / 0.10f);
            float end = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(1.25f, Duration, age));
            int layerSize = 1 + (Rings * Segments);
            for (int layer = 0; layer < Layers; layer++)
            {
                for (int ring = 0; ring <= Rings; ring++)
                {
                    int count = ring == 0 ? 1 : Segments;
                    float f = ring / (float)Rings;
                    for (int s = 0; s < count; s++)
                    {
                        float angle = s * Mathf.PI * 2f / Segments;
                        float ripple = Mathf.Sin((angle * 5f) + (age * 3f) + (f * 4f)) * 0.018f;
                        float behind = front - f + ripple;
                        float reached = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-0.10f, 0.04f, behind));
                        float wave = Mathf.Exp(-Mathf.Pow((f - front) / 0.15f, 2f));
                        float outer = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.82f, 1f, f));
                        float shimmer = 0.85f + (0.15f * Mathf.Sin((angle * 3f) - (f * 9f) + (age * 4f)));
                        float alpha = ((0.20f * reached) + (0.27f * wave * reached)) * outer * appear * end * shimmer;
                        if (layer == 1)
                        {
                            alpha *= 0.38f;
                        }

                        int index = (layer * layerSize) + Index(ring, s);
                        Color color = Color.Lerp(new Color(1f, 0.84f, 0.43f), new Color(1f, 0.98f, 0.84f), wave);
                        color.a = alpha;
                        colors[index] = color;
                    }
                }
            }

            mesh.colors = colors;
            if (glow != null)
            {
                glow.intensity = 1.5f * appear * end;
            }
        }

        // A gentle ascending major chord with bell-like overtones and a soft sustained pad.
        private static AudioClip HolySound()
        {
            if (holySound == null)
            {
                float[] notes = { 293.66f, 440f, 587.33f, 739.99f, 880f, 1174.66f };
                float[] pad = { 293.66f, 369.99f, 440f, 587.33f };
                holySound = ArcaneSounds.Make("vc_cleanse_holy", 2.4f, t =>
                {
                    float sample = 0f;
                    for (int i = 0; i < notes.Length; i++)
                    {
                        float localTime = t - (i * 0.105f);
                        if (localTime <= 0f)
                        {
                            continue;
                        }

                        float envelope = Mathf.Clamp01(localTime / 0.025f) * Mathf.Exp(-localTime * 1.9f);
                        float phase = 2f * Mathf.PI * notes[i] * localTime;
                        sample += envelope * (Mathf.Sin(phase) + (0.28f * Mathf.Sin(phase * 2f)) + (0.10f * Mathf.Sin(phase * 3.01f))) * 0.095f;
                    }

                    float swell = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.38f)) * Mathf.Exp(-Mathf.Max(0f, t - 0.38f) * 1.6f);
                    for (int i = 0; i < pad.Length; i++)
                    {
                        sample += swell * (Mathf.Sin(2f * Mathf.PI * pad[i] * t) + Mathf.Sin(2f * Mathf.PI * (pad[i] + 1.3f) * t)) * 0.045f;
                    }

                    float tail = Mathf.Clamp01((2.4f - t) / 0.35f);
                    return sample * tail;
                });
            }

            return holySound;
        }

        private void OnDestroy()
        {
            if (mesh != null)
            {
                Destroy(mesh);
            }

            if (material != null)
            {
                Destroy(material);
            }
        }
    }
}
