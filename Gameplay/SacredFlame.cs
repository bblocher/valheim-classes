using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Sacred Flame, the level 2 aimed holy fire spell that replaced Swing on button id swing.
    /// The caster's client picks the aimed foe and lands the damage. The golden flame pillar, embers,
    /// light flash, and sound are sent to every client so everyone nearby sees and hears the holy flame.
    /// </summary>
    internal static class SacredFlame
    {
        /// <summary>Button id kept from the replaced Swing ability.</summary>
        public const string Button = "swing";

        private const string Rpc = "VC_SacredFlame";

        /// <summary>Share of the burst dealt again as the game's 5 second burn.</summary>
        public const float BurnShare = 0.5f;

        /// <summary>Sacred Flame damage at Divinity 0 or Paladin level 0.</summary>
        public const float BaseDamage = 5f;

        /// <summary>Sacred Flame damage added at Divinity 100 and Paladin level 80.</summary>
        public const float ScaledDamage = 120f;

        /// <summary>
        /// Sacred Flame's burst damage: 120 x Divinity skill level / 100 x Paladin class level / 80 + 5.
        /// </summary>
        /// <param name="player">The paladin casting Sacred Flame. Null reads as Divinity 0 and level 0.</param>
        /// <returns>The burst damage before the undead bonus.</returns>
        public static float Damage(Player player)
        {
            float divinity = DivinitySkill.Level(player) / 100f;
            float level = player != null ? Mathf.Clamp(State.Progress.GetLevel(player), 0, 80) / 80f : 0f;
            return (ScaledDamage * divinity * level) + BaseDamage;
        }

        /// <summary>Undead take this much more of both the burst and the burn.</summary>
        public const float UndeadMultiplier = 1.5f;

        private const float PillarSeconds = 1.4f;
        private static ZRoutedRpc listening;

        /// <summary>
        /// True for the Paladin Sacred Flame row.
        /// </summary>
        /// <param name="skill">The skill being checked. Null is not Sacred Flame.</param>
        /// <returns>True when this is Paladin's swing button.</returns>
        public static bool Is(Catalog.SkillDef skill)
        {
            return skill != null && skill.ClassId == "paladin" && skill.Button == Button;
        }

        /// <summary>
        /// Registers the visual message once the routed RPC system exists.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID>(Rpc, OnShow);
        }

        /// <summary>
        /// Shows the holy flame on the struck foe on every client.
        /// </summary>
        /// <param name="target">The foe the flame erupts on.</param>
        public static void Show(Character target)
        {
            if (target == null)
            {
                return;
            }

            Register();
            ZDOID id = target.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id);
                return;
            }

            Draw(target);
        }

        private static void OnShow(long sender, ZDOID targetId)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(targetId);
            Character target = go != null ? go.GetComponent<Character>() : null;
            if (target == null)
            {
                return;
            }

            Draw(target, State.ClassAudio.IsLocalSender(sender));
        }

        private static void Draw(Character target)
        {
            Draw(target, true);
        }

        private static void Draw(Character target, bool isLocalPlayer)
        {
            Vector3 feet = target.transform.position;
            Vector3 center = target.GetCenterPoint();
            float height = Mathf.Clamp((center.y - feet.y) * 2f, 1.6f, 5f);

            GameObject root = new GameObject("vc-sacred-flame");
            root.transform.position = feet;
            root.transform.SetParent(target.transform, true);

            ParticleSystem flame = BeamVisual.CloneFlame();
            if (flame != null)
            {
                flame.transform.SetParent(root.transform, false);
                flame.transform.localPosition = Vector3.zero;
                Tint(flame, new Color(1f, 0.84f, 0.28f, 1f), new Color(1f, 0.96f, 0.62f, 1f));
                ParticleSystem.MainModule main = flame.main;
                main.startSizeMultiplier = main.startSizeMultiplier * Mathf.Clamp(height / 1.6f, 1f, 2.6f) * 1.6f;
                ParticleSystem.ShapeModule shape = flame.shape;
                shape.radius = Mathf.Max(shape.radius, 0.35f);
                ParticleSystem.EmissionModule emission = flame.emission;
                emission.rateOverTimeMultiplier = emission.rateOverTimeMultiplier * 2.5f;
                flame.Play(true);
            }
            else
            {
                FallbackPillar(root.transform, height);
            }

            Embers(root.transform, height);

            Light light = root.AddComponent<Light>();
            light.color = new Color(1f, 0.86f, 0.38f);
            light.range = 9f;
            light.intensity = 4.5f;
            light.shadows = LightShadows.None;

            EffectVisuals.Flash(center, "gold", 8f, 5f);
            PlaySound(center, isLocalPlayer);

            SacredFlameFade fade = root.AddComponent<SacredFlameFade>();
            fade.Light = light;
            fade.Seconds = PillarSeconds;
            Object.Destroy(root, PillarSeconds + 1.6f);
        }

        private static void Tint(ParticleSystem system, Color low, Color high)
        {
            ParticleSystem.MainModule main = system.main;
            main.startColor = new ParticleSystem.MinMaxGradient(low, high);
            ParticleSystem.ColorOverLifetimeModule over = system.colorOverLifetime;
            over.enabled = false;
        }

        // Rising golden sparks around the pillar.
        private static void Embers(Transform parent, float height)
        {
            GameObject go = new GameObject("vc-sacred-embers");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.2f, 0f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = PillarSeconds;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.12f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.82f, 0.25f, 1f), new Color(1f, 0.97f, 0.7f, 1f));
            main.gravityModifier = -0.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 80;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 36f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.45f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            ParticleSystem donor = BeamVisual.CloneFlame();
            if (donor != null)
            {
                ParticleSystemRenderer donorRenderer = donor.GetComponent<ParticleSystemRenderer>();
                if (donorRenderer != null && renderer != null)
                {
                    renderer.sharedMaterial = donorRenderer.sharedMaterial;
                }

                Object.Destroy(donor.gameObject);
            }

            ps.Play(true);
        }

        // Used only when no torch flame can be copied.
        private static void FallbackPillar(Transform parent, float height)
        {
            GameObject go = new GameObject("vc-sacred-pillar");
            go.transform.SetParent(parent, false);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.duration = PillarSeconds;
            main.startLifetime = 0.6f;
            main.startSpeed = new ParticleSystem.MinMaxCurve(height * 1.2f, height * 2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.5f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.82f, 0.25f, 0.9f), new Color(1f, 0.95f, 0.6f, 0.9f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 60f;
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 4f;
            shape.radius = 0.35f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            ps.Play(true);
        }

        private static void PlaySound(Vector3 point, bool isLocalPlayer)
        {
            if (ZNetScene.instance == null)
            {
                return;
            }

            string[] names = { "sfx_firestaff_hit", "sfx_fire_hit", "sfx_FireAddFuel", "sfx_firestaff_launch" };
            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab == null)
                {
                    continue;
                }

                EffectList list = new EffectList();
                EffectList.EffectData data = new EffectList.EffectData();
                data.m_prefab = prefab;
                data.m_enabled = true;
                list.m_effectPrefabs = new EffectList.EffectData[] { data };
                State.ClassAudio.ScaleCreated(list.Create(point, Quaternion.identity, null, 1f, -1, ZDOID.None), 1f, isLocalPlayer);
                return;
            }
        }
    }

    /// <summary>
    /// Stops the Sacred Flame pillar emitting and fades its light out before the object is removed.
    /// </summary>
    internal sealed class SacredFlameFade : MonoBehaviour
    {
        /// <summary>Light that fades with the flame.</summary>
        public Light Light;

        /// <summary>Seconds the flame keeps burning before it stops.</summary>
        public float Seconds = 1.4f;

        private float elapsed;
        private float startIntensity;
        private bool stopped;

        private void Start()
        {
            startIntensity = Light != null ? Light.intensity : 0f;
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            if (!stopped && elapsed >= Seconds)
            {
                stopped = true;
                ParticleSystem[] systems = GetComponentsInChildren<ParticleSystem>();
                for (int i = 0; i < systems.Length; i++)
                {
                    systems[i].Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }
            }

            if (Light != null)
            {
                float left = Mathf.Clamp01(1f - (elapsed / (Seconds + 0.6f)));
                Light.intensity = startIntensity * left;
            }
        }
    }
}
