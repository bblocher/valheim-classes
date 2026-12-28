using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The growing vines or roots of one patch, with their spores, soil, light, and sound. It removes itself
    /// once the growth has drawn back into the ground.
    /// </summary>
    internal sealed class GroveVisual : MonoBehaviour
    {
        private const float WitherSeconds = 0.8f;
        private const float FrameSeconds = 1f / 30f;

        private sealed class Growth
        {
            public List<GroveGeometry.Strand> Strands;
            public Transform Root;
            public Character Follow;
            public float Born;
            public readonly GroveGeometry.Sheet[] Sheets = { new GroveGeometry.Sheet(), new GroveGeometry.Sheet(), new GroveGeometry.Sheet() };
            public readonly Mesh[] Meshes = new Mesh[3];
        }

        private readonly List<Growth> growths = new List<Growth>();
        private static readonly Material[,] materials = new Material[2, 3];
        private static readonly AudioClip[] made = new AudioClip[2];

        private static readonly List<GroveVisual> grips = new List<GroveVisual>();

        // The one foe a Snare or Root follows. Null for a ground patch.
        private Character held;
        private bool roots;
        private bool isLocalPlayer = true;
        private float radius;
        private float life;
        private float age;
        private float frame;
        private float carry;
        private bool withering;
        private ParticleSystem mist;
        private ParticleSystem motes;
        private ParticleSystem soil;
        private Light glow;

        /// <summary>
        /// Grows a new patch.
        /// </summary>
        /// <param name="center">The middle, on the ground.</param>
        /// <param name="radius">The spell radius in meters.</param>
        /// <param name="roots">True for Entangle's roots, false for Creeping Vines.</param>
        /// <param name="seconds">How long it lasts, including drawing back.</param>
        /// <param name="isLocalPlayer">True when the local player cast the spell.</param>
        /// <returns>The patch.</returns>
        internal static GroveVisual Patch(Vector3 center, float radius, bool roots, float seconds, bool isLocalPlayer)
        {
            GameObject go = new GameObject(roots ? "vc-entangle" : "vc-creeping-vines");
            go.transform.position = center;
            GroveVisual visual = go.AddComponent<GroveVisual>();
            visual.roots = roots;
            visual.isLocalPlayer = isLocalPlayer;
            visual.radius = radius;
            visual.life = Mathf.Max(seconds, WitherSeconds + 1f);
            int seed = Mathf.RoundToInt((center.x * 13f) + (center.z * 7f));
            System.Func<float, float, float> ground = (x, z) => Ground(center, x, z);
            List<GroveGeometry.Strand> strands = roots ? GroveGeometry.Roots(radius, seed, ground) : GroveGeometry.Vines(radius, seed, ground);
            visual.Add(strands, go.transform, null);
            visual.Effects();
            visual.Erupt(center);
            return visual;
        }

        /// <summary>
        /// Grows vines or roots on one foe alone, following it until the spell ends. A new cast of the same
        /// kind on that foe replaces the old growth.
        /// </summary>
        /// <param name="foe">The foe.</param>
        /// <param name="roots">True for Root, false for Snare.</param>
        /// <param name="seconds">How long it lasts, including drawing back.</param>
        internal static void Grip(Character foe, bool roots, float seconds)
        {
            for (int i = grips.Count - 1; i >= 0; i--)
            {
                GroveVisual old = grips[i];
                if (old == null)
                {
                    grips.RemoveAt(i);
                }
                else if (old.held == foe && old.roots == roots)
                {
                    Destroy(old.gameObject);
                    grips.RemoveAt(i);
                }
            }

            GameObject go = new GameObject(roots ? "vc-root" : "vc-snare");
            go.transform.position = foe.transform.position;
            GroveVisual visual = go.AddComponent<GroveVisual>();
            visual.roots = roots;
            visual.radius = Mathf.Max(1f, foe.GetRadius() + 0.6f);
            visual.life = Mathf.Max(seconds, WitherSeconds + 1f);
            visual.held = foe;
            visual.Effects();
            visual.Wrap(foe);
            visual.Erupt(foe.transform.position);
            grips.Add(visual);
        }

        /// <summary>
        /// Winds a few extra strands around one caught foe.
        /// </summary>
        /// <param name="foe">The foe.</param>
        internal void Wrap(Character foe)
        {
            // A destroyed patch compares equal to null.
            if (this == null || withering || foe == null)
            {
                return;
            }

            GameObject go = new GameObject("vc-grove-wrap");
            go.transform.position = foe.transform.position;
            Add(GroveGeometry.Wrap(foe.GetRadius(), foe.GetHeight(), roots, foe.GetInstanceID()), go.transform, foe);
        }

        private static float Ground(Vector3 center, float x, float z)
        {
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            RaycastHit hit;
            Vector3 from = new Vector3(center.x + x, center.y + 3f, center.z + z);
            if (Physics.Raycast(from, Vector3.down, out hit, 9f, mask, QueryTriggerInteraction.Ignore))
            {
                return hit.point.y - center.y;
            }

            return 0f;
        }

        private void Add(List<GroveGeometry.Strand> strands, Transform parent, Character follow)
        {
            Growth growth = new Growth { Strands = strands, Root = parent, Follow = follow, Born = age };
            for (int i = 0; i < 3; i++)
            {
                GameObject go = new GameObject("part" + i);
                go.transform.SetParent(parent, false);
                Mesh mesh = new Mesh();
                mesh.name = "vc_grove";
                mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                mesh.MarkDynamic();
                growth.Meshes[i] = mesh;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Surface(roots, i);
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            growths.Add(growth);
        }

        private static Material Surface(bool roots, int part)
        {
            int kind = roots ? 1 : 0;
            if (materials[kind, part] != null)
            {
                return materials[kind, part];
            }

            Texture2D texture = new Texture2D(64, 64, TextureFormat.RGBA32, true);
            texture.wrapMode = part == 0 ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            for (int y = 0; y < 64; y++)
            {
                for (int x = 0; x < 64; x++)
                {
                    Vector3 c = GroveGeometry.Paint(roots, part, x / 64f, y / 64f);
                    texture.SetPixel(x, y, new Color(c.x, c.y, c.z, 1f));
                }
            }

            texture.Apply();

            // A creature's own shader takes the world's light, rain, and fog.
            Material basis = null;
            GameObject wolf = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab("Wolf") : null;
            SkinnedMeshRenderer skin = wolf != null ? wolf.GetComponentInChildren<SkinnedMeshRenderer>(true) : null;
            if (skin != null)
            {
                basis = skin.sharedMaterial;
            }

            Material material = basis != null ? new Material(basis) : new Material(Shader.Find("Sprites/Default"));
            material.name = "vc_grove";
            material.mainTexture = texture;
            if (material.HasProperty("_Color"))
            {
                material.color = Color.white;
            }

            if (material.HasProperty("_BumpMap"))
            {
                material.SetTexture("_BumpMap", null);
            }

            if (material.HasProperty("_MetallicGlossMap"))
            {
                material.SetTexture("_MetallicGlossMap", null);
            }

            if (material.HasProperty("_Glossiness"))
            {
                material.SetFloat("_Glossiness", 0.1f);
            }

            if (material.HasProperty("_EmissionMap"))
            {
                material.SetTexture("_EmissionMap", null);
            }

            if (material.HasProperty("_EmissionColor"))
            {
                // Vine thorns glow with venom. Everything else only keeps a trace of green so it reads at night.
                Color lit = !roots && part == 1 ? new Color(0.3f, 0.85f, 0.1f) : new Color(0.01f, 0.035f, 0.005f);
                material.SetColor("_EmissionColor", lit);
                material.EnableKeyword("_EMISSION");
            }

            materials[kind, part] = material;
            return material;
        }

        private void Effects()
        {
            mist = StormArt.Particles(transform, "mist", 300, -0.01f);
            motes = StormArt.Particles(transform, "motes", 400, -0.02f);
            soil = StormArt.Particles(transform, "soil", 500, 1f);
            GameObject go = new GameObject("glow");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            glow = go.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(0.35f, 0.95f, 0.3f);
            glow.range = radius * 1.5f;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
        }

        // Soil jumps where the growth breaks the ground, and the sound of it carries over the patch.
        private void Erupt(Vector3 center)
        {
            float sky = StormArt.SkyLight();
            int clods = Mathf.RoundToInt(radius * (roots ? 40f : 16f));
            for (int i = 0; i < clods; i++)
            {
                Vector3 at = Spot(Random.value < 0.35f ? 1f : Mathf.Sqrt(Random.value)) + (Vector3.up * 0.1f);
                Color dirt = new Color(0.34f * sky, 0.25f * sky, 0.15f * sky, 0.95f);
                StormArt.Emit(soil, at, new Vector3(Random.Range(-1f, 1f), Random.Range(1.5f, 4f), Random.Range(-1f, 1f)), Random.Range(0.06f, roots ? 0.2f : 0.13f), Random.Range(0.5f, 0.9f), dirt);
            }

            if (roots)
            {
                Sound(center, 0, Own(), 0.9f, 1f);
                Sound(center, 0, Borrow("sfx_staff_elder_root_swing"), 0.8f, 0.9f);
                Sound(center, 0.12f, Borrow("sfx_gdking_rock_destroyed"), 0.62f, 0.55f);
            }
            else
            {
                Sound(center, 0, Own(), 1f, 0.9f);
                Sound(center, 0, Borrow("sfx_Poison_Start"), 0.85f, 0.85f);
                Sound(center, 0.15f, Borrow("sfx_blob_alerted"), 0.7f, 0.6f);
            }
        }

        private Vector3 Spot(float out01)
        {
            float angle = Random.value * 6.283f;
            return transform.position + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * out01 * radius;
        }

        private static AudioClip Borrow(string prefabName)
        {
            GameObject prefab = ZNetScene.instance != null ? ZNetScene.instance.GetPrefab(prefabName) : null;
            ZSFX sound = prefab != null ? prefab.GetComponentInChildren<ZSFX>(true) : null;
            if (sound == null || sound.m_audioClips == null || sound.m_audioClips.Length == 0)
            {
                return null;
            }

            return sound.m_audioClips[Random.Range(0, sound.m_audioClips.Length)];
        }

        // Leaves rustling and a poison hiss for vines. Wood creaking and snapping for roots.
        private AudioClip Own()
        {
            int kind = roots ? 1 : 0;
            if (made[kind] != null)
            {
                return made[kind];
            }

            const int rate = 22050;
            float[] data = new float[(int)(rate * 1.4f)];
            System.Random random = new System.Random(roots ? 41 : 17);
            float low = 0f;
            float grain = 0f;
            float snap = 0f;
            float pitch = 90f;
            for (int i = 0; i < data.Length; i++)
            {
                float t = i / (float)rate;
                float noise = (float)((random.NextDouble() * 2.0) - 1.0);
                float fade = Mathf.Clamp01(t / 0.05f) * Mathf.Clamp01((1.4f - t) / 0.5f);
                if (roots)
                {
                    if (random.NextDouble() < 0.0011 * Mathf.Exp(-t * 1.5f))
                    {
                        snap = 1f;
                        pitch = 70f + ((float)random.NextDouble() * 160f);
                    }

                    snap *= 0.9975f;
                    low = Mathf.Lerp(low, noise, 0.05f);
                    float creak = Mathf.Sin(6.283f * ((pitch * t) + (Mathf.Sin(t * 23f) * 0.6f)));
                    data[i] = Mathf.Clamp(((noise * snap * snap * snap * 0.7f) + (creak * snap * 0.3f) + (low * 1.6f * Mathf.Exp(-t * 3f))) * fade, -1f, 1f);
                }
                else
                {
                    if (random.NextDouble() < 0.004)
                    {
                        grain = 0.4f + (0.6f * (float)random.NextDouble());
                    }

                    grain *= 0.996f;
                    float high = noise - low;
                    low = Mathf.Lerp(low, noise, 0.35f);
                    data[i] = Mathf.Clamp(((high * grain * 0.45f) + (high * 0.14f * Mathf.Exp(-t * 1.6f))) * fade, -1f, 1f);
                }
            }

            AudioClip clip = GroveCastVfx.Clip(roots ? "vc_roots" : "vc_vines", data, rate);
            made[kind] = clip;
            return clip;
        }

        private void Sound(Vector3 point, float delay, AudioClip clip, float pitch, float volume)
        {
            if (clip == null)
            {
                return;
            }

            GameObject go = new GameObject("vc-grove-sound");
            go.transform.position = point + Vector3.up;
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.clip = clip;
            source.pitch = pitch;
            State.ClassAudio.Apply(source, volume, isLocalPlayer);
            source.spatialBlend = 1f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = radius + 4f;
            source.maxDistance = radius + 50f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups.Length > 0)
                {
                    source.outputAudioMixerGroup = groups[0];
                }
            }

            source.PlayDelayed(delay);
            Destroy(go, delay + (clip.length / Mathf.Max(0.1f, pitch)) + 0.2f);
        }

        private void Update()
        {
            age += Time.deltaTime;
            bool single = !ReferenceEquals(held, null);
            if (single && held != null && !held.IsDead())
            {
                transform.position = held.transform.position;
            }

            if (age >= life || (single && (held == null || held.IsDead())))
            {
                Destroy(gameObject);
                return;
            }

            float wither = Mathf.Clamp01((age - (life - WitherSeconds)) / WitherSeconds);
            if (wither > 0f && !withering)
            {
                withering = true;
                Sound(transform.position, 0f, Own(), roots ? 0.7f : 0.8f, 0.45f);
            }

            float shine = Mathf.Clamp01(age * 2f) * (1f - wither);
            if (glow != null)
            {
                glow.intensity = (roots ? 0.7f : 1.3f) * shine * (0.85f + (0.15f * Mathf.Sin(age * 5f)));
            }

            Drift(shine);
            for (int i = growths.Count - 1; i >= 0; i--)
            {
                Growth growth = growths[i];
                if (growth.Follow != null && !growth.Follow.IsDead())
                {
                    growth.Root.position = growth.Follow.transform.position;
                }
                else if (growth.Root != transform)
                {
                    // The foe it held is gone.
                    Drop(growth);
                    growths.RemoveAt(i);
                }
            }

            frame -= Time.deltaTime;
            if (frame > 0f)
            {
                return;
            }

            // Full rate while it grows or draws back, half rate while it only sways.
            frame = age < 1f || wither > 0f ? FrameSeconds : FrameSeconds * 2f;
            for (int i = 0; i < growths.Count; i++)
            {
                Draw(growths[i], wither);
            }
        }

        private void Drift(float shine)
        {
            carry += Time.deltaTime * radius * shine;
            float sky = StormArt.SkyLight();
            while (carry >= 1f)
            {
                carry -= 1f;
                Vector3 at = Spot(Mathf.Sqrt(Random.value)) + (Vector3.up * Random.Range(0.1f, 0.9f));
                Vector3 rise = new Vector3(Random.Range(-0.15f, 0.15f), Random.Range(0.1f, 0.4f), Random.Range(-0.15f, 0.15f));
                StormArt.Emit(motes, at, rise, Random.Range(0.04f, 0.09f), Random.Range(0.9f, 1.8f), new Color(0.55f, 1f, 0.25f, 0.9f));
                StormArt.Emit(motes, at + (Random.insideUnitSphere * 0.4f), rise * 1.4f, Random.Range(0.03f, 0.06f), 1f, new Color(0.3f, 0.9f, 0.45f, 0.8f));
                if (!roots)
                {
                    // Low poison haze over the vines.
                    StormArt.Emit(mist, Spot(Mathf.Sqrt(Random.value) * 0.92f) + (Vector3.up * 0.35f), rise * 0.3f, Random.Range(1f, 1.9f), Random.Range(1.6f, 2.6f), new Color(0.22f * sky, 0.62f * sky, 0.1f * sky, 0.17f));
                }
            }
        }

        private void Draw(Growth growth, float wither)
        {
            GroveGeometry.Build(growth.Strands, age - growth.Born, wither, growth.Sheets[0], growth.Sheets[1], growth.Sheets[2]);
            for (int i = 0; i < 3; i++)
            {
                GroveGeometry.Sheet sheet = growth.Sheets[i];
                Mesh mesh = growth.Meshes[i];
                mesh.Clear();
                mesh.SetVertices(sheet.Points);
                mesh.SetNormals(sheet.Normals);
                mesh.SetUVs(0, sheet.Uv);
                mesh.SetTriangles(sheet.Triangles, 0);
            }
        }

        private void Drop(Growth growth)
        {
            for (int i = 0; i < 3; i++)
            {
                Destroy(growth.Meshes[i]);
            }

            if (growth.Root != null && growth.Root != transform)
            {
                Destroy(growth.Root.gameObject);
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < growths.Count; i++)
            {
                Drop(growths[i]);
            }

            growths.Clear();
        }
    }
}
