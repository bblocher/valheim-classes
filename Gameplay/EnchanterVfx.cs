using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Visual effects for Enchanter spells: Glimmer orbiting violet crystal light, Mesmerize "Zzzzz" sleep indicator,
    /// Weight caster and target gravity VFX, AoE buff rings (Clarity, Haste, Invigorate), and mind-control halo.
    /// </summary>
    internal static class EnchanterVfx
    {
        private static Texture2D softCircleTex;
        private static Material glimmerCoreMat;
        private static Material glimmerMoteMat;

        private static Texture2D SoftCircle()
        {
            if (softCircleTex != null)
            {
                return softCircleTex;
            }

            const int size = 64;
            softCircleTex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            softCircleTex.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            float half = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - half) / half;
                    float dy = (y - half) / half;
                    float d = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - (2f * a));
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, a);
                }
            }

            softCircleTex.SetPixels(pixels);
            softCircleTex.Apply(false, true);
            return softCircleTex;
        }

        private static Material CreateGlowMaterial(Color color, bool additive)
        {
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Unlit/Color");
            if (shader == null)
            {
                return null;
            }

            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_Color"))
            {
                mat.SetColor("_Color", color);
            }

            if (mat.HasProperty("_MainTex"))
            {
                mat.SetTexture("_MainTex", SoftCircle());
            }

            if (additive && mat.HasProperty("_SrcBlend") && mat.HasProperty("_DstBlend"))
            {
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            }

            return mat;
        }

        /// <summary>
        /// Builds the visible orbiting violet crystal and shimmering motes for Enchanter's Glimmer light spell.
        /// </summary>
        /// <param name="root">The vc-glimmer parent GameObject attached to the player.</param>
        internal static void BuildGlimmerOrbs(GameObject root)
        {
            if (root == null)
            {
                return;
            }

            if (glimmerCoreMat == null)
            {
                Shader s = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
                if (s != null)
                {
                    glimmerCoreMat = new Material(s);
                    glimmerCoreMat.name = "vc-glimmer-core";
                    glimmerCoreMat.color = new Color(0.76f, 0.45f, 1f, 0.92f);
                }
            }

            if (glimmerMoteMat == null)
            {
                glimmerMoteMat = CreateGlowMaterial(new Color(0.82f, 0.58f, 1f, 0.78f), true);
                if (glimmerMoteMat != null)
                {
                    glimmerMoteMat.name = "vc-glimmer-mote";
                }
            }

            // Three orbiting violet crystal-motes circling the Enchanter, matching the other class light objects.
            const int count = 3;
            for (int i = 0; i < count; i++)
            {
                GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                orb.name = "vc-glimmer-orb-" + i;
                Collider col = orb.GetComponent<Collider>();
                if (col != null)
                {
                    Object.Destroy(col);
                }

                orb.transform.SetParent(root.transform, false);
                float sz = i == 0 ? 0.13f : 0.085f;
                orb.transform.localScale = new Vector3(sz, sz * 1.35f, sz);
                Renderer rend = orb.GetComponent<Renderer>();
                if (rend != null && glimmerCoreMat != null)
                {
                    rend.sharedMaterial = glimmerCoreMat;
                    rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    rend.receiveShadows = false;
                }

                GlimmerOrbit orbit = orb.AddComponent<GlimmerOrbit>();
                orbit.Radius = i == 0 ? 0.78f : 0.92f;
                orbit.Speed = i == 0 ? 64f : -48f;
                orbit.Phase = i * 120f;
                orbit.Bob = 0.09f;
                orbit.BobSpeed = 2.1f + (0.3f * i);

                AddSparkleTrail(orb, new Color(0.78f, 0.50f, 1f, 0.72f), 0.05f, 8f, 0.75f);
            }
        }

        private static void AddSparkleTrail(GameObject host, Color color, float size, float rate, float life)
        {
            GameObject psGo = new GameObject("vc_glimmer_sparks");
            psGo.transform.SetParent(host.transform, false);
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.22f);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.4f);
            main.startColor = color;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 32;

            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = true;
            em.rateOverTime = rate;

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.08f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(new Color(0.55f, 0.32f, 0.95f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            if (pr != null && glimmerMoteMat != null)
            {
                pr.sharedMaterial = glimmerMoteMat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }

            ps.Play(true);
        }

        /// <summary>
        /// Attaches a floating "Zzzzz" billboard and subtle sleep particles above a mesmerized creature.
        /// Cleans itself up when vc_sleep ends or the creature dies.
        /// </summary>
        /// <param name="target">The sleeping creature.</param>
        internal static void AttachMesmerizeVfx(Character target)
        {
            if (target == null || target.IsDead())
            {
                return;
            }

            MesmerizeIndicator existing = target.GetComponentInChildren<MesmerizeIndicator>();
            if (existing != null)
            {
                return;
            }

            GameObject go = new GameObject("vc_mesmerize_zzz");
            go.transform.SetParent(target.transform, false);
            MesmerizeIndicator ind = go.AddComponent<MesmerizeIndicator>();
            ind.Init(target);
        }

        /// <summary>
        /// Spawns a dark-violet gravity pulse around the Enchanter when Weight is cast.
        /// </summary>
        /// <param name="caster">The Enchanter casting Weight.</param>
        /// <param name="radius">Effect radius in meters.</param>
        internal static void SpawnWeightCastVfx(Player caster, float radius)
        {
            if (caster == null)
            {
                return;
            }

            SpawnAoEBuffVfx(caster.transform.position, radius, new Color(0.42f, 0.20f, 0.72f, 0.78f), new Color(0.24f, 0.12f, 0.45f, 0.60f), -0.45f);
        }

        /// <summary>
        /// Attaches a downward-pulling violet gravity aura to a creature affected by Weight.
        /// </summary>
        /// <param name="target">The slowed creature.</param>
        /// <param name="seconds">How long the aura lasts.</param>
        internal static void AttachWeightTargetVfx(Character target, float seconds)
        {
            if (target == null || target.IsDead())
            {
                return;
            }

            WeightTargetAura existing = target.GetComponentInChildren<WeightTargetAura>();
            if (existing != null)
            {
                existing.Refresh(seconds);
                return;
            }

            GameObject go = new GameObject("vc_weight_aura");
            go.transform.SetParent(target.transform, false);
            WeightTargetAura aura = go.AddComponent<WeightTargetAura>();
            aura.Init(target, seconds);
        }

        /// <summary>
        /// Spawns an expanding ground ring and rising arcane motes for Enchanter AoE casts (Clarity, Haste, Invigorate, Weight).
        /// </summary>
        /// <param name="origin">World position of the cast center.</param>
        /// <param name="radius">Radius of the AoE ring.</param>
        /// <param name="primary">Primary particle color.</param>
        /// <param name="accent">Secondary fade color.</param>
        /// <param name="gravity">Particle gravity modifier (negative drifts up, positive pulls down).</param>
        internal static void SpawnAoEBuffVfx(Vector3 origin, float radius, Color primary, Color accent, float gravity = -0.18f)
        {
            GameObject go = new GameObject("vc_enc_aoe_vfx");
            go.transform.position = origin + (Vector3.up * 0.2f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 0.6f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.85f, 1.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.35f, 1.15f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.22f, 0.52f);
            main.startColor = primary;
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 64;

            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 44) });

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = Mathf.Clamp(radius * 0.35f, 1.5f, 6.5f);
            sh.radiusThickness = 0.35f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(primary, 0f), new GradientColorKey(accent, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.15f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            Material mat = CreateGlowMaterial(Color.white, true);
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            if (pr != null && mat != null)
            {
                pr.sharedMaterial = mat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }

            ps.Play(true);
            Object.Destroy(go, 2.5f);
            if (mat != null)
            {
                Object.Destroy(mat, 2.6f);
            }
        }

        /// <summary>
        /// Spawns a rising shimmer burst on each ally receiving Clarity, Haste, or Invigorate.
        /// </summary>
        /// <param name="target">The buffed character.</param>
        /// <param name="primary">Primary particle color.</param>
        /// <param name="accent">Secondary fade color.</param>
        internal static void SpawnAllyBuffBurst(Character target, Color primary, Color accent)
        {
            if (target == null)
            {
                return;
            }

            GameObject go = new GameObject("vc_enc_ally_buff");
            go.transform.position = target.transform.position + (Vector3.up * 0.6f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = 0.4f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.65f, 1.15f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.0f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.34f);
            main.startColor = primary;
            main.gravityModifier = -0.25f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 24;

            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, 18) });

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Sphere;
            sh.radius = 0.65f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(primary, 0f), new GradientColorKey(accent, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.2f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            Material mat = CreateGlowMaterial(Color.white, true);
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            if (pr != null && mat != null)
            {
                pr.sharedMaterial = mat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }

            ps.Play(true);
            Object.Destroy(go, 2.0f);
            if (mat != null)
            {
                Object.Destroy(mat, 2.1f);
            }
        }

        /// <summary>
        /// Attaches a subtle violet psychic crown of orbiting motes above a mind-controlled creature.
        /// </summary>
        /// <param name="target">The mind-controlled creature.</param>
        /// <returns>The created GameObject so Entrance can destroy it when control ends.</returns>
        internal static GameObject AttachMindControlVfx(Character target)
        {
            if (target == null)
            {
                return null;
            }

            float height = Mathf.Clamp(target.GetTopPoint().y - target.transform.position.y, 1.0f, 4.5f);
            GameObject go = new GameObject("vc_mind_control_halo");
            go.transform.SetParent(target.transform, false);
            go.transform.localPosition = Vector3.up * (height + 0.35f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = ps.main;
            main.loop = true;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.18f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.22f);
            main.startColor = new Color(0.78f, 0.35f, 1f, 0.85f);
            main.gravityModifier = -0.08f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.maxParticles = 24;

            ParticleSystem.EmissionModule em = ps.emission;
            em.enabled = true;
            em.rateOverTime = 12f;

            ParticleSystem.ShapeModule sh = ps.shape;
            sh.enabled = true;
            sh.shapeType = ParticleSystemShapeType.Circle;
            sh.radius = 0.38f;
            sh.radiusThickness = 0.15f;

            ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
            col.enabled = true;
            Gradient g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(new Color(0.88f, 0.50f, 1f), 0f), new GradientColorKey(new Color(0.45f, 0.18f, 0.85f), 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.25f), new GradientAlphaKey(0f, 1f) });
            col.color = new ParticleSystem.MinMaxGradient(g);

            Material mat = CreateGlowMaterial(Color.white, true);
            ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
            if (pr != null && mat != null)
            {
                pr.sharedMaterial = mat;
                pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                pr.receiveShadows = false;
            }

            ps.Play(true);
            return go;
        }

        private sealed class GlimmerOrbit : MonoBehaviour
        {
            public float Radius = 0.8f;
            public float Speed = 60f;
            public float Phase;
            public float Bob = 0.08f;
            public float BobSpeed = 2f;

            private void LateUpdate()
            {
                float angle = (Time.time * Speed + Phase) * Mathf.Deg2Rad;
                float y = Mathf.Sin((Time.time * BobSpeed) + Phase) * Bob;
                transform.localPosition = new Vector3(Mathf.Cos(angle) * Radius, y, Mathf.Sin(angle) * Radius);
                transform.Rotate(Vector3.up, 110f * Time.deltaTime, Space.Self);
            }
        }

        private sealed class MesmerizeIndicator : MonoBehaviour
        {
            private Character target;
            private float height = 2.0f;
            private TextMesh label;
            private Material particleMat;

            internal void Init(Character who)
            {
                target = who;
                height = Mathf.Clamp(who.GetTopPoint().y - who.transform.position.y, 1.0f, 4.5f);
                transform.localPosition = Vector3.up * (height + 0.45f);

                GameObject textGo = new GameObject("vc_zzz_text");
                textGo.transform.SetParent(transform, false);
                label = textGo.AddComponent<TextMesh>();
                label.text = "Zzzzz";
                label.fontSize = 36;
                label.characterSize = 0.085f;
                label.anchor = TextAnchor.MiddleCenter;
                label.alignment = TextAlignment.Center;
                label.color = new Color(0.84f, 0.72f, 1f, 0.95f);
                label.fontStyle = FontStyle.Bold;
                Font font = Resources.GetBuiltinResource<Font>("Arial.ttf");
                if (font != null)
                {
                    label.font = font;
                    MeshRenderer textRenderer = textGo.GetComponent<MeshRenderer>();
                    if (textRenderer != null)
                    {
                        textRenderer.sharedMaterial = font.material;
                    }
                }

                label.characterSize = 0.16f;
                label.fontSize = 64;

                GameObject psGo = new GameObject("vc_sleep_mist");
                psGo.transform.SetParent(transform, false);
                psGo.transform.localPosition = Vector3.down * 0.25f;
                ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                ParticleSystem.MainModule main = ps.main;
                main.loop = true;
                main.duration = 2f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.08f, 0.22f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.30f);
                main.startColor = new Color(0.65f, 0.52f, 0.98f, 0.65f);
                main.gravityModifier = -0.10f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 24;

                ParticleSystem.EmissionModule em = ps.emission;
                em.enabled = true;
                em.rateOverTime = 8f;

                ParticleSystem.ShapeModule sh = ps.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = 0.42f;

                particleMat = CreateGlowMaterial(Color.white, true);
                ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                if (pr != null && particleMat != null)
                {
                    pr.sharedMaterial = particleMat;
                    pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    pr.receiveShadows = false;
                }

                ps.Play(true);
            }

            private void LateUpdate()
            {
                if (target == null || target.IsDead() || !Statuses.Has(target, "vc_sleep"))
                {
                    Destroy(gameObject);
                    return;
                }

                float bob = Mathf.Sin(Time.time * 2.4f) * 0.14f;
                transform.localPosition = Vector3.up * (height + 0.45f + bob);
                Camera cam = Camera.main;
                if (cam != null && label != null)
                {
                    label.transform.rotation = Quaternion.LookRotation(label.transform.position - cam.transform.position, Vector3.up);
                }
            }

            private void OnDestroy()
            {
                if (particleMat != null)
                {
                    Destroy(particleMat);
                    particleMat = null;
                }
            }
        }

        private sealed class WeightTargetAura : MonoBehaviour
        {
            private Character target;
            private float remaining;
            private Material particleMat;

            internal void Init(Character who, float seconds)
            {
                target = who;
                remaining = seconds;
                float h = Mathf.Clamp(who.GetTopPoint().y - who.transform.position.y, 1.0f, 4.5f);
                transform.localPosition = Vector3.up * (h * 0.75f);

                ParticleSystem ps = gameObject.AddComponent<ParticleSystem>();
                ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

                ParticleSystem.MainModule main = ps.main;
                main.loop = true;
                main.duration = 2f;
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.0f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.15f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.16f, 0.28f);
                main.startColor = new Color(0.45f, 0.22f, 0.75f, 0.78f);
                main.gravityModifier = 0.55f;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.maxParticles = 28;

                ParticleSystem.EmissionModule em = ps.emission;
                em.enabled = true;
                em.rateOverTime = 14f;

                ParticleSystem.ShapeModule sh = ps.shape;
                sh.enabled = true;
                sh.shapeType = ParticleSystemShapeType.Circle;
                sh.radius = Mathf.Clamp(who.GetRadius() * 0.9f, 0.35f, 1.2f);

                particleMat = CreateGlowMaterial(Color.white, false);
                ParticleSystemRenderer pr = ps.GetComponent<ParticleSystemRenderer>();
                if (pr != null && particleMat != null)
                {
                    pr.sharedMaterial = particleMat;
                    pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    pr.receiveShadows = false;
                }

                ps.Play(true);
            }

            internal void Refresh(float seconds)
            {
                if (seconds > remaining)
                {
                    remaining = seconds;
                }
            }

            private void Update()
            {
                remaining -= Time.deltaTime;
                if (remaining <= 0f || target == null || target.IsDead())
                {
                    Destroy(gameObject);
                }
            }

            private void OnDestroy()
            {
                if (particleMat != null)
                {
                    Destroy(particleMat);
                    particleMat = null;
                }
            }
        }
    }
}
