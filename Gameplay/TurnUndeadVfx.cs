using System.IO;
using UnityEngine;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Terrifying Turn Undead visuals, synced to every client:
    /// a large semi-transparent dark spectral skull billboard rises and looms over the turned
    /// undead for about 1.2 s (scale-up plus fade) with a vanilla wraith/ghost shriek, then dark
    /// shadow wisps trail the fleeing target for the rest of the fear duration.
    /// </summary>
    internal static class TurnUndeadVfx
    {
        private const string Rpc = "VC_TurnUndeadVfx";
        private static ZRoutedRpc listening;
        private static Texture2D skullTexture;
        private static bool skullTried;
        private static Texture2D wispTexture;

        /// <summary>Registers the Turn Undead visual RPC on the current routed RPC instance.</summary>
        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, Vector3, float>(Rpc, OnVfxRpc);
        }

        /// <summary>
        /// Shows the skull and trailing wisps on this client and broadcasts them to all other clients.
        /// </summary>
        /// <param name="target">The undead creature that was turned.</param>
        /// <param name="duration">Fear duration in seconds; wisps trail for this long.</param>
        internal static void Broadcast(Character target, float duration)
        {
            if (target == null)
            {
                return;
            }

            Register();
            ZDOID id = target.GetZDOID();
            Vector3 pos = target.transform.position;
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, pos, duration);
                return;
            }

            Spawn(id, pos, duration);
        }

        private static void OnVfxRpc(long sender, ZDOID id, Vector3 pos, float duration)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            Spawn(id, pos, duration);
        }

        private static void Spawn(ZDOID id, Vector3 pos, float duration)
        {
            Transform follow = null;
            if (ZNetScene.instance != null && !id.IsNone())
            {
                GameObject inst = ZNetScene.instance.FindInstance(id);
                if (inst != null)
                {
                    follow = inst.transform;
                    pos = inst.transform.position;
                }
            }

            GameObject go = new GameObject("vc_turn_undead_vfx");
            go.transform.position = pos;
            TurnUndeadHaunt haunt = go.AddComponent<TurnUndeadHaunt>();
            haunt.Init(follow, pos, Mathf.Clamp(duration, 2f, 14f));
            ClericSummons.PlaySfx(pos + Vector3.up * 2f, false, 1f, "sfx_wraith_alerted", "sfx_ghost_alert", "sfx_draugr_alerted", "sfx_ghost_attack");
        }

        internal static Texture2D SkullTexture()
        {
            if (skullTried)
            {
                return skullTexture;
            }

            skullTried = true;
            string path = CelestialAssetPaths.Find(Path.Combine("textures", "turn_undead_skull.png"));
            if (string.IsNullOrEmpty(path))
            {
                Debug.LogWarning("Valheim Classes: missing textures/turn_undead_skull.png");
                return null;
            }

            try
            {
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (SkillIcons.TryLoadImage(tex, File.ReadAllBytes(path)))
                {
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Bilinear;
                    skullTexture = tex;
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: failed to load turn undead skull: " + ex.Message);
            }

            return skullTexture;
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

        internal static Material MakeMaterial(Texture2D tex, Color tint)
        {
            Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Unlit/Transparent");
            if (s == null)
            {
                return null;
            }

            Material m = new Material(s);
            if (tex != null)
            {
                m.mainTexture = tex;
            }

            m.color = tint;
            if (m.HasProperty("_TintColor"))
            {
                m.SetColor("_TintColor", tint);
            }

            m.renderQueue = 3100;
            return m;
        }
    }

    /// <summary>Drives one Turn Undead haunt: looming skull, then shadow wisps chasing the target.</summary>
    internal sealed class TurnUndeadHaunt : MonoBehaviour
    {
        private const float SkullTime = 1.2f;
        private Transform follow;
        private Vector3 lastPos;
        private float age;
        private float duration;
        private Transform skull;
        private Material skullMat;
        private ParticleSystem wisps;
        private float nextWisp;
        private float targetHeight = 1.8f;

        /// <summary>Starts the haunt.</summary>
        /// <param name="target">Transform of the turned undead, or null to stay at the cast position.</param>
        /// <param name="pos">World position of the target at cast time.</param>
        /// <param name="fearSeconds">Fear duration in seconds.</param>
        internal void Init(Transform target, Vector3 pos, float fearSeconds)
        {
            follow = target;
            lastPos = pos;
            duration = fearSeconds;
            if (target != null)
            {
                Character c = target.GetComponent<Character>();
                if (c != null)
                {
                    targetHeight = Mathf.Max(1.2f, c.GetTopPoint().y - target.position.y);
                }
            }

            Texture2D tex = TurnUndeadVfx.SkullTexture();
            skullMat = TurnUndeadVfx.MakeMaterial(tex, new Color(1f, 1f, 1f, 0f));
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "vc_turn_undead_skull";
            Collider col = quad.GetComponent<Collider>();
            if (col != null)
            {
                Destroy(col);
            }

            quad.transform.SetParent(transform, false);
            MeshRenderer mr = quad.GetComponent<MeshRenderer>();
            if (mr != null && skullMat != null)
            {
                mr.sharedMaterial = skullMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;
            }

            skull = quad.transform;
            BuildWisps();
        }

        private void BuildWisps()
        {
            GameObject go = new GameObject("vc_turn_undead_wisps");
            go.transform.SetParent(transform, false);
            wisps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = wisps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 0.95f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.08f, 0.04f, 0.12f, 0.75f), new Color(0.16f, 0.08f, 0.22f, 0.6f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;
            main.gravityModifier = -0.04f;
            ParticleSystem.EmissionModule em = wisps.emission;
            em.enabled = false;
            ParticleSystem.ShapeModule shape = wisps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.35f;
            ParticleSystem.ColorOverLifetimeModule col = wisps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);
            ParticleSystem.SizeOverLifetimeModule size = wisps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.5f));
            ParticleSystemRenderer pr = go.GetComponent<ParticleSystemRenderer>();
            if (pr != null)
            {
                Material m = TurnUndeadVfx.MakeMaterial(TurnUndeadVfx.WispTexture(), Color.white);
                if (m != null)
                {
                    pr.sharedMaterial = m;
                }

                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            age += dt;
            if (follow != null)
            {
                lastPos = follow.position;
            }

            transform.position = lastPos;

            if (skull != null)
            {
                if (age <= SkullTime + 0.35f)
                {
                    float u = Mathf.Clamp01(age / SkullTime);
                    float rise = Mathf.SmoothStep(0f, 1f, u);
                    float scale = Mathf.Lerp(0.6f, 3.2f, Mathf.Sqrt(u)) * (1f + 0.04f * Mathf.Sin(age * 18f));
                    float alpha;
                    if (age < SkullTime)
                    {
                        alpha = Mathf.Clamp01(age / 0.18f) * 0.82f;
                    }
                    else
                    {
                        alpha = 0.82f * (1f - Mathf.Clamp01((age - SkullTime) / 0.35f));
                    }

                    skull.position = lastPos + Vector3.up * (targetHeight + 0.4f + 1.3f * rise);
                    skull.localScale = new Vector3(scale, scale, scale);
                    Camera cam = Camera.main;
                    if (cam != null)
                    {
                        Vector3 toCam = cam.transform.position - skull.position;
                        if (toCam.sqrMagnitude > 0.001f)
                        {
                            skull.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
                        }
                    }

                    if (skullMat != null)
                    {
                        skullMat.color = new Color(1f, 1f, 1f, alpha);
                    }
                }
                else if (skull.gameObject.activeSelf)
                {
                    skull.gameObject.SetActive(false);
                }
            }

            if (wisps != null && age >= SkullTime * 0.6f && age <= duration)
            {
                nextWisp -= dt;
                if (nextWisp <= 0f)
                {
                    nextWisp = 0.06f;
                    ParticleSystem.EmitParams ep = new ParticleSystem.EmitParams();
                    Vector3 back = follow != null ? -follow.forward : Vector3.zero;
                    ep.position = lastPos + Vector3.up * (targetHeight * 0.55f) + back * 0.4f
                        + new Vector3(Random.Range(-0.35f, 0.35f), Random.Range(-0.3f, 0.4f), Random.Range(-0.35f, 0.35f));
                    ep.velocity = back * 0.6f + Vector3.up * Random.Range(0.2f, 0.6f);
                    wisps.Emit(ep, 2);
                }
            }

            if (age > duration + 1.8f)
            {
                Destroy(gameObject);
            }
        }

        private void OnDestroy()
        {
            if (skullMat != null)
            {
                Destroy(skullMat);
            }
        }
    }
}
