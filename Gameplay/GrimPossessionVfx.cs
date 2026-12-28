using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Multiplayer-synced visual and audio effect for Necromancer Grim Possession:
    /// translucent spectral souls/ghosts erupt out of the ground within the 10 m effect radius,
    /// drift upward into the sky, and fade out smoothly, accompanied by a low ghostly moan SFX.
    /// </summary>
    public static class GrimPossessionVfx
    {
        private const string BurstRpc = "VC_GrimSoulsBurst";
        private static readonly Dictionary<long, float> nextSpawnAt = new Dictionary<long, float>();
        private static readonly Dictionary<long, float> nextMoanAt = new Dictionary<long, float>();
        private static ZRoutedRpc listening;
        private static Texture2D wispTexture;
        private static Mesh ghostBodyMesh;
        private static Mesh ghostHeadMesh;

        /// <summary>
        /// Registers the Grim Possession burst RPC on the current ZRoutedRpc instance.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<Vector3>(BurstRpc, OnBurstRpc);
            nextSpawnAt.Clear();
            nextMoanAt.Clear();
        }

        /// <summary>
        /// Broadcasts the opening eruption of rising souls and ghostly moan when Grim Possession is cast.
        /// </summary>
        /// <param name="caster">The necromancer who activated Grim Possession.</param>
        public static void BroadcastBurst(Player caster)
        {
            if (caster == null)
            {
                return;
            }

            Register();
            Vector3 center = caster.transform.position;
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, BurstRpc, center);
                return;
            }

            SpawnWave(center, 4, true, 0.42f);
        }

        /// <summary>
        /// Continuously spawns rising souls within the 10 m radius around every player whose
        /// Grim Possession aura is active, with periodic soft ghostly moans.
        /// </summary>
        public static void Tick()
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            Register();
            List<Player> players = Player.GetAllPlayers();
            if (players == null || players.Count == 0)
            {
                return;
            }

            float now = Time.time;
            for (int i = 0; i < players.Count; i++)
            {
                Player p = players[i];
                if (p == null || p.IsDead() || !GrimPossession.IsPublishedActive(p))
                {
                    continue;
                }

                long pid = p.GetPlayerID();
                bool isLocal = ClassAudio.IsLocalPlayer(p);
                float due;
                if (!nextSpawnAt.TryGetValue(pid, out due) || now >= due)
                {
                    nextSpawnAt[pid] = now + Random.Range(1.15f, 1.75f);
                    int count = 1;
                    for (int k = 0; k < count; k++)
                    {
                        SpawnSoul(RandomGroundPoint(p.transform.position, GrimPossession.Range));
                    }
                }

                float moanDue;
                if (!nextMoanAt.TryGetValue(pid, out moanDue))
                {
                    // Let the initial cast burst moan finish before ambient moans begin.
                    nextMoanAt[pid] = now + Random.Range(4.2f, 5.8f);
                }
                else if (now >= moanDue)
                {
                    nextMoanAt[pid] = now + Random.Range(6.4f, 9.2f);
                    Vector3 at = RandomGroundPoint(p.transform.position, GrimPossession.Range * 0.85f);
                    NecromancerSounds.PlayLocal(NecromancerSounds.KindGrimMoan, at + Vector3.up, 0.28f, 36f, isLocal);
                }
            }
        }

        private static void OnBurstRpc(long sender, Vector3 center)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            bool isLocal = ClassAudio.IsLocalSender(sender);
            SpawnWave(center, 4, isLocal, 0.42f);
        }

        private static void SpawnWave(Vector3 center, int count, bool isLocalPlayer, float moanVolume)
        {
            for (int i = 0; i < count; i++)
            {
                Vector3 ground = RandomGroundPoint(center, GrimPossession.Range);
                SpawnSoul(ground, Random.Range(0f, 0.55f));
            }

            NecromancerSounds.PlayLocal(NecromancerSounds.KindGrimMoan, center + Vector3.up, moanVolume, 34f, isLocalPlayer);
        }

        private static Vector3 RandomGroundPoint(Vector3 center, float radius)
        {
            // Area-uniform distribution across the full effect circle, staying at least 1.1m from caster center.
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float r = Mathf.Lerp(1.1f, radius, Mathf.Sqrt(Random.value));
            Vector3 pos = new Vector3(center.x + (Mathf.Cos(angle) * r), center.y, center.z + (Mathf.Sin(angle) * r));
            float groundY;
            if (ZoneSystem.instance != null && ZoneSystem.instance.GetSolidHeight(pos, out groundY))
            {
                pos.y = groundY;
            }

            return pos;
        }

        private static void SpawnSoul(Vector3 groundPos, float delay = 0f)
        {
            GameObject go = new GameObject("vc_grim_soul");
            go.transform.position = groundPos - new Vector3(0f, 0.35f, 0f);
            GrimSoulWisp wisp = go.AddComponent<GrimSoulWisp>();
            wisp.Init(groundPos, delay);
        }

        internal static Shader ParticleShader()
        {
            Shader s = Shader.Find("Particles/Standard Unlit");
            if (s != null)
            {
                return s;
            }

            s = Shader.Find("Legacy Shaders/Particles/Additive");
            return s != null ? s : Shader.Find("Sprites/Default");
        }

        internal static Texture2D WispTexture()
        {
            if (wispTexture != null)
            {
                return wispTexture;
            }

            const int size = 64;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = ((x + 0.5f) / size * 2f) - 1f;
                    float ny = ((y + 0.5f) / size * 2f) - 1f;
                    float d = Mathf.Sqrt((nx * nx) + (ny * ny));
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - (2f * a));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, a);
                }
            }

            tex.SetPixels(pixels);
            tex.Apply(false, true);
            wispTexture = tex;
            return wispTexture;
        }

        // Tapered translucent spectral robe/shroud mesh with a wispy trailing bottom.
        internal static Mesh GhostBodyMesh()
        {
            if (ghostBodyMesh != null)
            {
                return ghostBodyMesh;
            }

            const int rings = 32;
            const int segs = 36;
            Vector3[] verts = new Vector3[(rings + 1) * segs];
            Vector2[] uvs = new Vector2[verts.Length];
            int[] tris = new int[rings * segs * 6];

            for (int r = 0; r <= rings; r++)
            {
                float v = r / (float)rings; // 0 = bottom wisp tip, 1 = shoulders
                float y = Mathf.Lerp(-0.75f, 0.35f, v);
                // Smooth cosine profile, with only a faint organic swell so the silhouette stays rounded.
                float rad = Mathf.Lerp(0.025f, 0.27f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(v / 0.74f)));
                if (v > 0.74f)
                {
                    rad = Mathf.Lerp(0.27f, 0.15f, Mathf.SmoothStep(0f, 1f, (v - 0.74f) / 0.26f));
                }

                for (int s = 0; s < segs; s++)
                {
                    float ang = (s / (float)segs) * Mathf.PI * 2f;
                    float ripple = 1f + (0.035f * Mathf.Sin((ang * 2f) + (v * 3f)) * (1f - v));
                    int idx = (r * segs) + s;
                    verts[idx] = new Vector3(Mathf.Cos(ang) * rad * ripple, y, Mathf.Sin(ang) * rad * ripple);
                    uvs[idx] = new Vector2(s / (float)segs, v);
                }
            }

            int t = 0;
            for (int r = 0; r < rings; r++)
            {
                for (int s = 0; s < segs; s++)
                {
                    int next = (s + 1) % segs;
                    int a = (r * segs) + s;
                    int b = (r * segs) + next;
                    int c = ((r + 1) * segs) + s;
                    int d = ((r + 1) * segs) + next;
                    tris[t++] = a;
                    tris[t++] = c;
                    tris[t++] = b;
                    tris[t++] = b;
                    tris[t++] = c;
                    tris[t++] = d;
                }
            }

            Mesh m = new Mesh();
            m.name = "vc_grim_ghost_body";
            m.vertices = verts;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateNormals();
            ghostBodyMesh = m;
            return ghostBodyMesh;
        }

        internal static Mesh GhostHeadMesh()
        {
            if (ghostHeadMesh != null)
            {
                return ghostHeadMesh;
            }

            ghostHeadMesh = SmoothSphere(28, 18);
            return ghostHeadMesh;
        }


        private static Mesh SmoothSphere(int slices, int stacks)
        {
            List<Vector3> verts = new List<Vector3>();
            List<Vector3> norms = new List<Vector3>();
            List<int> tris = new List<int>();
            for (int y = 0; y <= stacks; y++)
            {
                float v = y / (float)stacks;
                float phi = v * Mathf.PI;
                float sy = Mathf.Cos(phi);
                float rr = Mathf.Sin(phi);
                for (int x = 0; x <= slices; x++)
                {
                    float u = x / (float)slices;
                    float ang = u * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Cos(ang) * rr, sy, Mathf.Sin(ang) * rr);
                    verts.Add(n * 0.5f);
                    norms.Add(n);
                }
            }

            int stride = slices + 1;
            for (int y = 0; y < stacks; y++)
            {
                for (int x = 0; x < slices; x++)
                {
                    int a = (y * stride) + x;
                    int b = a + stride;
                    tris.Add(a);
                    tris.Add(b);
                    tris.Add(a + 1);
                    tris.Add(a + 1);
                    tris.Add(b);
                    tris.Add(b + 1);
                }
            }

            Mesh mesh = new Mesh();
            mesh.name = "vc_grim_ghost_head";
            mesh.SetVertices(verts);
            mesh.SetNormals(norms);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        private sealed class GrimSoulWisp : MonoBehaviour
        {
            private Vector3 ground;
            private float delay;
            private float age;
            private float duration;
            private float riseHeight;
            private float swirlRadius;
            private float swirlSpeed;
            private float phase;
            private float baseScale;
            private bool started;

            private Material bodyMat;
            private Material headMat;
            private Material trailMat;
            private Material moteMat;
            private TrailRenderer trail;
            private ParticleSystem motes;
            private Color bodyBaseColor;
            private Color headBaseColor;

            internal void Init(Vector3 groundPos, float startDelay)
            {
                ground = groundPos;
                delay = startDelay;
                duration = Random.Range(2.8f, 4.0f);
                riseHeight = Random.Range(4.8f, 7.6f);
                swirlRadius = Random.Range(0.28f, 0.72f);
                swirlSpeed = Random.Range(1.5f, 2.6f) * (Random.value < 0.5f ? -1f : 1f);
                phase = Random.Range(0f, Mathf.PI * 2f);
                baseScale = Random.Range(0.82f, 1.25f);

                // Alternate slightly between pale ghostly cyan and eerie necrotic seafoam.
                float tint = Random.value;
                bodyBaseColor = Color.Lerp(new Color(0.42f, 0.90f, 0.82f, 0.62f), new Color(0.58f, 0.96f, 0.74f, 0.62f), tint);
                headBaseColor = Color.Lerp(new Color(0.75f, 1.0f, 0.96f, 0.86f), new Color(0.84f, 1.0f, 0.88f, 0.86f), tint);
            }

            private void BuildVisuals()
            {
                Shader shader = ParticleShader();

                bodyMat = MakeAdditiveMat(shader, bodyBaseColor);
                headMat = MakeAdditiveMat(shader, headBaseColor);
                trailMat = MakeAdditiveMat(shader, new Color(bodyBaseColor.r, bodyBaseColor.g, bodyBaseColor.b, 0.42f));
                moteMat = MakeAdditiveMat(shader, new Color(headBaseColor.r, headBaseColor.g, headBaseColor.b, 0.75f));
                moteMat.mainTexture = WispTexture();

                // Spectral draped body
                GameObject body = new GameObject("body");
                body.transform.SetParent(transform, false);
                body.AddComponent<MeshFilter>().sharedMesh = GhostBodyMesh();
                MeshRenderer bodyRend = body.AddComponent<MeshRenderer>();
                bodyRend.sharedMaterial = bodyMat;
                bodyRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                bodyRend.receiveShadows = false;

                // Glowing spirit head / hood core
                GameObject head = new GameObject("head");
                head.transform.SetParent(transform, false);
                head.transform.localPosition = new Vector3(0f, 0.46f, 0f);
                head.transform.localScale = new Vector3(0.32f, 0.36f, 0.32f);
                head.AddComponent<MeshFilter>().sharedMesh = GhostHeadMesh();
                MeshRenderer headRend = head.AddComponent<MeshRenderer>();
                headRend.sharedMaterial = headMat;
                headRend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                headRend.receiveShadows = false;

                // Wispy spectral ribbon tail
                trail = gameObject.AddComponent<TrailRenderer>();
                trail.time = 0.85f;
                trail.startWidth = 0.28f * baseScale;
                trail.endWidth = 0.02f;
                trail.minVertexDistance = 0.035f;
                trail.numCornerVertices = 8;
                trail.numCapVertices = 8;
                trail.sharedMaterial = trailMat;
                trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                trail.receiveShadows = false;

                // Faint rising spirit motes
                GameObject moteGo = new GameObject("motes");
                moteGo.transform.SetParent(transform, false);
                motes = moteGo.AddComponent<ParticleSystem>();
                ParticleSystem.MainModule main = motes.main;
                main.loop = true;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.45f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
                main.maxParticles = 24;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                ParticleSystem.EmissionModule em = motes.emission;
                em.rateOverTime = 8f;
                ParticleSystem.ShapeModule sh = motes.shape;
                sh.shapeType = ParticleSystemShapeType.Sphere;
                sh.radius = 0.22f;
                ParticleSystemRenderer psr = moteGo.GetComponent<ParticleSystemRenderer>();
                psr.sharedMaterial = moteMat;
                psr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                psr.receiveShadows = false;

                transform.localScale = Vector3.one * baseScale;
            }

            private static Material MakeAdditiveMat(Shader shader, Color color)
            {
                Material mat = new Material(shader);
                if (mat.HasProperty("_Color"))
                {
                    mat.SetColor("_Color", color);
                }

                if (mat.HasProperty("_TintColor"))
                {
                    mat.SetColor("_TintColor", color);
                }

                // Configure additive blending when using Particles/Standard Unlit
                if (mat.HasProperty("_Mode"))
                {
                    mat.SetFloat("_Mode", 2f);
                }

                if (mat.HasProperty("_SrcBlend"))
                {
                    mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                }

                if (mat.HasProperty("_DstBlend"))
                {
                    mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
                }

                if (mat.HasProperty("_ZWrite"))
                {
                    mat.SetInt("_ZWrite", 0);
                }

                mat.renderQueue = 3050;
                return mat;
            }

            private static void SetColor(Material mat, Color color)
            {
                if (mat == null)
                {
                    return;
                }

                if (mat.HasProperty("_Color"))
                {
                    mat.SetColor("_Color", color);
                }

                if (mat.HasProperty("_TintColor"))
                {
                    mat.SetColor("_TintColor", color);
                }
            }

            private void Update()
            {
                if (delay > 0f)
                {
                    delay -= Time.deltaTime;
                    return;
                }

                if (!started)
                {
                    started = true;
                    BuildVisuals();
                }

                age += Time.deltaTime;
                float u = Mathf.Clamp01(age / duration);
                if (u >= 1f)
                {
                    Destroy(gameObject);
                    return;
                }

                // Rise out of the ground (-0.4m) up into the sky (+riseHeight) with gentle helical drift.
                float easedY = Mathf.Lerp(-0.40f, riseHeight, 1f - Mathf.Pow(1f - u, 1.45f));
                float ang = phase + (age * swirlSpeed);
                float swirl = swirlRadius * Mathf.Sin(u * Mathf.PI);
                Vector3 nextPos = new Vector3(
                    ground.x + (Mathf.Cos(ang) * swirl),
                    ground.y + easedY,
                    ground.z + (Mathf.Sin(ang) * swirl));

                Vector3 move = nextPos - transform.position;
                transform.position = nextPos;
                if (move.sqrMagnitude > 0.00001f)
                {
                    transform.rotation = Quaternion.Slerp(
                        transform.rotation,
                        Quaternion.Euler(0f, Mathf.Atan2(move.x, move.z) * Mathf.Rad2Deg, 0f),
                        Time.deltaTime * 4f);
                }

                // Gently elongate vertically as the soul ascends into the sky.
                float stretch = 1f + (u * 0.35f);
                transform.localScale = new Vector3(baseScale * (1f - (u * 0.18f)), baseScale * stretch, baseScale * (1f - (u * 0.18f)));

                // Smooth fade-in as it emerges from soil, hold, then smooth fade-out into the sky.
                float alpha;
                if (u < 0.16f)
                {
                    alpha = Mathf.SmoothStep(0f, 1f, u / 0.16f);
                }
                else if (u > 0.62f)
                {
                    alpha = Mathf.SmoothStep(1f, 0f, (u - 0.62f) / 0.38f);
                }
                else
                {
                    alpha = 1f;
                }

                SetColor(bodyMat, new Color(bodyBaseColor.r, bodyBaseColor.g, bodyBaseColor.b, bodyBaseColor.a * alpha));
                SetColor(headMat, new Color(headBaseColor.r, headBaseColor.g, headBaseColor.b, headBaseColor.a * alpha));
                SetColor(trailMat, new Color(bodyBaseColor.r, bodyBaseColor.g, bodyBaseColor.b, 0.42f * alpha));
                if (motes != null && u > 0.65f)
                {
                    ParticleSystem.EmissionModule em = motes.emission;
                    em.rateOverTime = 0f;
                }
            }

            private void OnDestroy()
            {
                if (bodyMat != null) Destroy(bodyMat);
                if (headMat != null) Destroy(headMat);
                if (trailMat != null) Destroy(trailMat);
                if (moteMat != null) Destroy(moteMat);
            }
        }
    }
}
