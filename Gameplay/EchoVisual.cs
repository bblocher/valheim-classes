using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>Visual-only violet resonance wave for the Enchanter's Echo spell.</summary>
    internal static class EchoVisual
    {
        private const string Rpc = "VC_EnchanterEchoVisual";
        private static ZRoutedRpc listening;
        private static Material soft;
        private static Material plain;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZPackage>(Rpc, OnRpc);
        }

        internal static void Launch(Vector3 from, Vector3 to, Character target)
        {
            try
            {
                Register();
                ZDOID id = target != null ? target.GetZDOID() : ZDOID.None;
                Show(from, to, target != null, target);
                if (listening != null)
                {
                    ZPackage package = new ZPackage();
                    package.Write(from);
                    package.Write(to);
                    package.Write(target != null);
                    package.Write(id);
                    listening.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, package);
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: Echo visual failed: " + ex.Message);
            }
        }

        private static void OnRpc(long sender, ZPackage package)
        {
            if (ZNet.instance != null && sender == ZNet.GetUID())
            {
                return;
            }

            try
            {
                Vector3 from = package.ReadVector3();
                Vector3 to = package.ReadVector3();
                bool targeted = package.ReadBool();
                ZDOID id = package.ReadZDOID();
                Character target = null;
                if (targeted && ZNetScene.instance != null)
                {
                    GameObject body = ZNetScene.instance.FindInstance(id);
                    if (body != null)
                    {
                        target = body.GetComponent<Character>();
                    }
                }
                Show(from, to, targeted, target);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes: Echo visual failed: " + ex.Message);
            }
        }

        private static void Materials()
        {
            if (soft != null && plain != null)
            {
                return;
            }

            Material donor = null;
            if (ZNetScene.instance != null)
            {
                string[] names = { "vfx_Potion_eitr_minor", "vfx_ghost_spawn", "staff_skeleton_projectile", "vfx_Cold" };
                foreach (string name in names)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(name);
                    if (prefab == null)
                    {
                        continue;
                    }

                    foreach (ParticleSystemRenderer renderer in prefab.GetComponentsInChildren<ParticleSystemRenderer>(true))
                    {
                        Material candidate = renderer.sharedMaterial;
                        if (candidate == null || candidate.shader == null)
                        {
                            continue;
                        }

                        if (donor == null || renderer.name == "flare")
                        {
                            donor = candidate;
                        }
                        if (renderer.name == "flare")
                        {
                            break;
                        }
                    }

                    if (donor != null)
                    {
                        break;
                    }
                }
            }

            if (donor != null)
            {
                soft = new Material(donor);
                if (soft.HasProperty("_TintColor"))
                {
                    soft.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
                }
                if (soft.HasProperty("_Color"))
                {
                    soft.SetColor("_Color", Color.white);
                }
            }
            else
            {
                soft = StormArt.Soft();
            }

            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                plain = new Material(shader);
                plain.color = Color.white;
            }
            else if (donor != null)
            {
                plain = new Material(soft);
                if (plain.HasProperty("_MainTex"))
                {
                    plain.SetTexture("_MainTex", Texture2D.whiteTexture);
                }
            }
        }

        private static void Show(Vector3 from, Vector3 to, bool targeted, Character target)
        {
            if ((ZNet.instance != null && ZNet.instance.IsDedicated())
                || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                return;
            }

            Materials();
            GameObject go = new GameObject("vc_enchanter_echo");
            go.transform.position = from;
            EchoFlight flight = go.AddComponent<EchoFlight>();
            flight.Begin(from, to, targeted, target, soft, plain);
        }
    }

    internal sealed class EchoFlight : MonoBehaviour
    {
        private static readonly Color Violet = new Color(0.72f, 0.32f, 1f, 1f);
        private static readonly Color Pink = new Color(0.94f, 0.55f, 1f, 1f);
        private const int Segments = 48;

        private Vector3 from;
        private Vector3 to;
        private Vector3 direction;
        private Character target;
        private bool targeted;
        private bool arrived;
        private bool second;
        private float age;
        private float duration;
        private float impactAge;
        private ParticleSystem sparks;
        private Light glow;
        private LineRenderer[] rings;
        private LineRenderer[] impacts;
        private Material softMaterial;

        internal void Begin(Vector3 start, Vector3 end, bool hasTarget, Character foe, Material soft, Material plain)
        {
            from = start;
            to = end;
            target = foe;
            targeted = hasTarget;
            softMaterial = soft;
            direction = (to - from).sqrMagnitude > 0.001f ? (to - from).normalized : Vector3.forward;
            duration = Mathf.Clamp(Vector3.Distance(from, to) / 30f, 0.16f, 0.4f);

            GameObject particleObject = new GameObject("echo_particles");
            particleObject.transform.SetParent(transform, false);
            sparks = particleObject.AddComponent<ParticleSystem>();
            sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = sparks.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startSpeed = 0f;
            main.maxParticles = 160;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.enabled = false;
            ParticleSystem.ShapeModule shape = sparks.shape;
            shape.enabled = false;
            ParticleSystem.ColorOverLifetimeModule fade = sparks.colorOverLifetime;
            fade.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.75f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(gradient);
            ParticleSystemRenderer renderer = particleObject.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = softMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            sparks.Play();

            glow = gameObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = Violet;
            glow.range = 4f;
            glow.intensity = 2.5f;
            glow.shadows = LightShadows.None;

            rings = new LineRenderer[3];
            for (int i = 0; i < rings.Length; i++)
            {
                rings[i] = Ring("echo_wave_" + i, plain);
            }
            impacts = new LineRenderer[4];
            for (int i = 0; i < impacts.Length; i++)
            {
                impacts[i] = Ring("echo_pulse_" + i, plain);
                impacts[i].enabled = false;
            }

            // Start slightly ahead of the caster so the waves do not fill the camera.
            StormArt.Emit(sparks, from + direction * 0.45f, Vector3.zero, 0.45f, 0.18f, Violet);
            DrawFlight(from);
        }

        private LineRenderer Ring(string name, Material material)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.loop = true;
            line.positionCount = Segments;
            line.sharedMaterial = material;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        private static void DrawRing(LineRenderer line, Vector3 center, Vector3 normal, float radius, float width, Color color, float alpha, float phase)
        {
            Vector3 reference = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(normal, reference).normalized;
            Vector3 up = Vector3.Cross(right, normal).normalized;
            for (int i = 0; i < Segments; i++)
            {
                float angle = i * Mathf.PI * 2f / Segments;
                float r = radius * (1f + 0.045f * Mathf.Sin(angle * 5f + phase));
                line.SetPosition(i, center + (right * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * r);
            }
            line.startWidth = width;
            line.endWidth = width;
            color.a = Mathf.Clamp01(alpha);
            line.startColor = color;
            line.endColor = color;
        }

        private void DrawFlight(Vector3 position)
        {
            float travelled = Vector3.Distance(from, position);
            for (int i = 0; i < rings.Length; i++)
            {
                float back = Mathf.Min(travelled, i * 0.38f);
                Vector3 center = position - direction * back;
                float wave = 0.5f + 0.5f * Mathf.Sin(age * 30f - i * 1.4f);
                float radius = (0.30f + i * 0.13f) * (0.85f + wave * 0.25f);
                DrawRing(rings[i], i == 0 && travelled < 0.45f ? from + direction * 0.45f : center,
                    direction, radius, 0.075f - i * 0.015f, i == 0 ? Pink : Violet, 0.95f - i * 0.22f, age * 18f);
            }
        }

        private void Update()
        {
            if (rings == null)
            {
                return;
            }

            if (!arrived)
            {
                age += Time.deltaTime;
                if (target != null && !target.IsDead())
                {
                    to = target.transform.position + Vector3.up;
                }
                float u = Mathf.Clamp01(age / duration);
                Vector3 previous = transform.position;
                Vector3 position = Vector3.Lerp(from, to, u);
                if ((position - previous).sqrMagnitude > 0.0001f)
                {
                    direction = (position - previous).normalized;
                }
                transform.position = position;
                DrawFlight(position);

                if (Time.deltaTime > 0f)
                {
                    Vector3 visible = Vector3.Distance(from, position) < 0.45f ? from + direction * 0.45f : position;
                    StormArt.Emit(sparks, visible, Vector3.zero, 0.42f, 0.10f, new Color(0.86f, 0.52f, 1f, 0.95f));
                    StormArt.Emit(sparks, visible + Random.insideUnitSphere * 0.18f, Random.insideUnitSphere * 0.4f,
                        0.20f, 0.32f, new Color(0.65f, 0.25f, 1f, 0.8f));
                }

                if (u >= 1f)
                {
                    arrived = true;
                    foreach (LineRenderer ring in rings)
                    {
                        ring.enabled = false;
                    }
                    Pulse(false);
                }
                return;
            }

            impactAge += Time.deltaTime;
            if (target != null && !target.IsDead())
            {
                transform.position = target.transform.position + Vector3.up;
            }
            if (!second && impactAge >= 0.18f)
            {
                second = true;
                Pulse(true);
            }

            float light = 0f;
            for (int pulse = 0; pulse < 2; pulse++)
            {
                float elapsed = impactAge - pulse * 0.18f;
                bool active = elapsed >= 0f && elapsed < 0.48f;
                LineRenderer front = impacts[pulse * 2];
                LineRenderer side = impacts[pulse * 2 + 1];
                front.enabled = active;
                side.enabled = active;
                if (!active)
                {
                    continue;
                }

                float u = elapsed / 0.48f;
                float scale = targeted ? 1f : 0.45f;
                float radius = Mathf.Lerp(0.18f, pulse == 0 ? 1.35f : 1.85f, 1f - (1f - u) * (1f - u)) * scale;
                Color color = pulse == 0 ? Pink : Violet;
                float alpha = (1f - u) * 0.95f;
                DrawRing(front, transform.position, direction, radius, Mathf.Lerp(0.12f, 0.025f, u), color, alpha, elapsed * 15f);
                DrawRing(side, transform.position, Vector3.up, radius * 0.85f, Mathf.Lerp(0.08f, 0.02f, u), color, alpha * 0.75f, -elapsed * 15f);
                light = Mathf.Max(light, (1f - u) * (pulse == 0 ? 3.5f : 2.7f) * scale);
            }
            glow.intensity = light;

            if (impactAge >= 0.85f)
            {
                Destroy(gameObject);
            }
        }

        private void Pulse(bool repeat)
        {
            Vector3 reference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
            Vector3 right = Vector3.Cross(direction, reference).normalized;
            Vector3 up = Vector3.Cross(right, direction).normalized;
            int count = targeted ? 24 : 10;
            float scale = targeted ? 1f : 0.45f;
            for (int i = 0; i < count; i++)
            {
                float angle = i * Mathf.PI * 2f / count;
                Vector3 outward = right * Mathf.Cos(angle) + up * Mathf.Sin(angle);
                StormArt.Emit(sparks, transform.position + outward * 0.15f * scale,
                    outward * (repeat ? 3.2f : 2.4f) * scale,
                    repeat ? 0.23f : 0.28f, 0.45f, repeat ? Violet : Pink);
            }
            StormArt.Emit(sparks, transform.position, Vector3.zero, (repeat ? 0.9f : 1.2f) * scale, 0.18f, Violet);
        }
    }
}
