using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric Word of Spirit (level 26, button turn): creates a visible golden-white spirit ring
    /// on the ground that pulses every 1 second, dealing spirit damage and slowing foes inside.
    /// Duration scales from 2 s at Divinity 0 to 10 s at Divinity 100. Synced via RPC.
    /// </summary>
    public class WordOfSpiritField : MonoBehaviour
    {
        private const string Rpc = "VC_WordOfSpirit";
        internal const float PulseInterval = 1f;
        internal const float MinDuration = 2f;
        internal const float MaxDuration = 10f;
        internal const float PulseDamageShare = 0.5f;

        private static ZRoutedRpc listening;

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<Vector3, float, float>(Rpc, OnRpc);
        }

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Button == "turn";
        }

        internal static float Duration(Player player)
        {
            float div = player != null ? DivinitySkill.Level(player) : 0f;
            return Mathf.Lerp(MinDuration, MaxDuration, Mathf.Clamp01(div / 100f));
        }

        internal static void Cast(Player player, Vector3 center, SkillDef skill, float perPulseDamage, float radius)
        {
            if (player == null || skill == null)
            {
                return;
            }

            Register();
            float duration = Duration(player);

            GameObject runnerGo = new GameObject("vc_word_of_spirit_runner");
            runnerGo.transform.position = center;
            WordOfSpiritRunner runner = runnerGo.AddComponent<WordOfSpiritRunner>();
            runner.Setup(player, center, skill, perPulseDamage, radius, duration);

            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, center, radius, duration);
            }
            else
            {
                SpawnVisual(center, radius, duration);
            }
        }

        private static void OnRpc(long sender, Vector3 center, float radius, float duration)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            SpawnVisual(center, radius, duration);
        }

        private static void SpawnVisual(Vector3 center, float radius, float duration)
        {
            GameObject go = new GameObject("vc_word_of_spirit_vfx");
            go.transform.position = center;
            WordOfSpiritVisual vfx = go.AddComponent<WordOfSpiritVisual>();
            vfx.Begin(center, radius, duration);
        }
    }

    internal class WordOfSpiritRunner : MonoBehaviour
    {
        private Player caster;
        private Vector3 center;
        private SkillDef skill;
        private float damage;
        private float radius;
        private float duration;
        private float elapsed;
        private float nextPulse;

        internal void Setup(Player owner, Vector3 at, SkillDef row, float perPulse, float r, float seconds)
        {
            caster = owner;
            center = at;
            skill = row;
            damage = perPulse;
            radius = r;
            duration = seconds;
            elapsed = 0f;
            nextPulse = 0f;
            Pulse();
            nextPulse = WordOfSpiritField.PulseInterval;
        }

        private void Update()
        {
            if (caster == null || caster.IsDead())
            {
                Object.Destroy(gameObject);
                return;
            }

            elapsed += Time.deltaTime;
            while (elapsed >= nextPulse && nextPulse < duration - 0.001f)
            {
                Pulse();
                nextPulse += WordOfSpiritField.PulseInterval;
            }

            if (elapsed >= duration)
            {
                Object.Destroy(gameObject);
            }
        }

        private void Pulse()
        {
            SkillCast.EachEnemy(center, radius, caster, delegate (Character foe)
            {
                EffectVisuals.Hit(foe, caster, "spirit", damage, false);
                SkillCast.ApplySlow(foe, 0.6f, 2.2f, 0f, skill);
            });
        }
    }

    internal class WordOfSpiritVisual : MonoBehaviour
    {
        private const int Segments = 48;
        private float radius;
        private float duration;
        private float elapsed;
        private LineRenderer outerRing;
        private LineRenderer innerRing;
        private LineRenderer burstRing;
        private Renderer discRend;
        private Light centerLight;
        private float burstAge;

        internal void Begin(Vector3 center, float r, float seconds)
        {
            radius = Mathf.Max(1.5f, r);
            duration = Mathf.Max(1f, seconds);
            elapsed = 0f;
            burstAge = 0f;

            Vector3 ground = center;
            float floor;
            if (ZoneSystem.instance != null && ZoneSystem.instance.FindFloor(center + Vector3.up, out floor))
            {
                ground.y = floor;
            }

            transform.position = ground + (Vector3.up * 0.08f);
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");

            outerRing = MakeRing("outer", shader, radius, 0.16f);
            innerRing = MakeRing("inner", shader, radius * 0.62f, 0.09f);
            burstRing = MakeRing("burst", shader, 0.4f, 0.24f);

            GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            disc.name = "disc";
            Collider col = disc.GetComponent<Collider>();
            if (col != null)
            {
                Object.Destroy(col);
            }

            disc.transform.SetParent(transform, false);
            disc.transform.localPosition = Vector3.zero;
            disc.transform.localScale = new Vector3(radius * 2f, 0.01f, radius * 2f);
            discRend = disc.GetComponent<Renderer>();
            if (discRend != null && shader != null)
            {
                Material mat = new Material(shader);
                mat.color = new Color(1f, 0.94f, 0.68f, 0.12f);
                discRend.material = mat;
            }

            GameObject lightGo = new GameObject("light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = Vector3.up * 1.1f;
            centerLight = lightGo.AddComponent<Light>();
            centerLight.type = LightType.Point;
            centerLight.color = new Color(1f, 0.95f, 0.72f);
            centerLight.range = radius + 2.5f;
            centerLight.intensity = 1.6f;

            GameObject psGo = new GameObject("motes");
            psGo.transform.SetParent(transform, false);
            psGo.transform.localPosition = Vector3.up * 0.15f;
            ParticleSystem ps = psGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.duration = duration;
            main.loop = false;
            main.startLifetime = 1.1f;
            main.startSpeed = 1.1f;
            main.startSize = 0.11f;
            main.startColor = new Color(1f, 0.96f, 0.76f, 0.75f);
            main.maxParticles = 96;
            main.gravityModifier = -0.18f;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 24f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = radius * 0.92f;

            ParticleSystemRenderer psr = psGo.GetComponent<ParticleSystemRenderer>();
            if (psr != null && shader != null)
            {
                Material mat = new Material(shader);
                mat.color = new Color(1f, 0.95f, 0.75f, 0.75f);
                psr.material = mat;
            }

            EffectVisuals.Flash(ground + Vector3.up, "spirit", radius + 1.5f);
        }

        private LineRenderer MakeRing(string name, Shader shader, float r, float width)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = false;
            lr.loop = true;
            lr.positionCount = Segments;
            lr.startWidth = width;
            lr.endWidth = width;
            if (shader != null)
            {
                lr.material = new Material(shader);
            }

            SetRingRadius(lr, r);
            return lr;
        }

        private static void SetRingRadius(LineRenderer lr, float r)
        {
            for (int i = 0; i < Segments; i++)
            {
                float a = (i / (float)Segments) * Mathf.PI * 2f;
                lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
            }
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            burstAge += Time.deltaTime;

            float fade = elapsed > duration - 0.4f ? Mathf.Clamp01((duration - elapsed) / 0.4f) : 1f;
            float pulsePhase = 1f - Mathf.Clamp01((elapsed % WordOfSpiritField.PulseInterval) / 0.35f);

            if (outerRing != null)
            {
                Color c = new Color(1f, 0.95f, 0.72f, (0.55f + (0.35f * pulsePhase)) * fade);
                outerRing.startColor = c;
                outerRing.endColor = c;
                outerRing.transform.Rotate(0f, 18f * Time.deltaTime, 0f);
            }

            if (innerRing != null)
            {
                Color c = new Color(1f, 0.98f, 0.85f, (0.40f + (0.35f * pulsePhase)) * fade);
                innerRing.startColor = c;
                innerRing.endColor = c;
                innerRing.transform.Rotate(0f, -28f * Time.deltaTime, 0f);
            }

            if (discRend != null)
            {
                discRend.material.color = new Color(1f, 0.94f, 0.68f, (0.09f + (0.08f * pulsePhase)) * fade);
            }

            if (centerLight != null)
            {
                centerLight.intensity = (1.1f + (0.8f * pulsePhase)) * fade;
            }

            if (burstRing != null)
            {
                float bt = Mathf.Clamp01(burstAge / 0.4f);
                SetRingRadius(burstRing, Mathf.Lerp(0.4f, radius * 1.05f, bt));
                Color bc = new Color(1f, 0.98f, 0.85f, 0.85f * (1f - bt));
                burstRing.startColor = bc;
                burstRing.endColor = bc;
                if (bt >= 1f)
                {
                    Object.Destroy(burstRing.gameObject);
                    burstRing = null;
                }
            }

            if (elapsed >= duration + 0.1f)
            {
                Object.Destroy(gameObject);
            }
        }
    }
}
