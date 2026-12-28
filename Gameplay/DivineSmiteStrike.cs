using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Divine Smite's overhead swing and the golden beam of light that crashes down on the target.
    /// The swing uses vanilla attack triggers: swing_longsword2 (the third sword, mace, and club combo hit, a downward strike)
    /// for one-handed weapons, torches, and knives, and swing_sledge (the sledge overhead slam) for two-handed weapons.
    /// A shield in the other hand does not change the swing. The beam is sent to every client.
    /// </summary>
    internal static class DivineSmiteStrike
    {
        private const string Rpc = "VC_SmiteBeam";

        /// <summary>Seconds from the one-handed swing start to its hit.</summary>
        public const float OneHandImpact = 0.3f;

        /// <summary>Seconds from the sledge slam start to its hit.</summary>
        public const float TwoHandImpact = 1.25f;

        private const float BeamHeight = 14f;
        private const float FallSeconds = 0.18f;
        private static ZRoutedRpc listening;

        /// <summary>
        /// Registers the beam message once the routed RPC system exists.
        /// </summary>
        public static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<Vector3>(Rpc, OnBeam);
        }

        /// <summary>
        /// True when the item is a melee weapon Divine Smite can swing: a one-handed or two-handed melee weapon, a torch, or a pickaxe.
        /// Bows, crossbows, magic staves, shields, and tools such as the hammer are not.
        /// </summary>
        /// <param name="item">The item in hand. Null is not a melee weapon.</param>
        /// <returns>True for a melee weapon.</returns>
        public static bool IsMeleeWeapon(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
            {
                return false;
            }

            ItemDrop.ItemData.SharedData shared = item.m_shared;
            if (shared.m_skillType == Skills.SkillType.Bows || shared.m_skillType == Skills.SkillType.Crossbows || shared.m_skillType == Skills.SkillType.ElementalMagic || shared.m_skillType == Skills.SkillType.BloodMagic)
            {
                return false;
            }

            ItemDrop.ItemData.ItemType type = shared.m_itemType;
            if (type == ItemDrop.ItemData.ItemType.Torch)
            {
                return true;
            }

            if (type == ItemDrop.ItemData.ItemType.OneHandedWeapon || type == ItemDrop.ItemData.ItemType.TwoHandedWeapon || type == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft)
            {
                return shared.m_attack != null && !string.IsNullOrEmpty(shared.m_attack.m_attackAnimation) && shared.m_attack.m_attackAnimation != "emote_drink";
            }

            return type == ItemDrop.ItemData.ItemType.Tool && shared.m_attack != null && shared.m_attack.m_attackAnimation == "swing_pickaxe";
        }

        /// <summary>
        /// True when the melee weapon is held in two hands.
        /// </summary>
        /// <param name="item">The equipped weapon.</param>
        /// <returns>True for a two-handed weapon or pickaxe.</returns>
        public static bool IsTwoHanded(ItemDrop.ItemData item)
        {
            if (item == null || item.m_shared == null)
            {
                return false;
            }

            ItemDrop.ItemData.ItemType type = item.m_shared.m_itemType;
            return type == ItemDrop.ItemData.ItemType.TwoHandedWeapon || type == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft || type == ItemDrop.ItemData.ItemType.Tool;
        }

        /// <summary>
        /// Plays the overhead swing and returns the seconds until it lands.
        /// </summary>
        /// <param name="player">The paladin using Divine Smite.</param>
        /// <param name="weapon">The melee weapon in hand.</param>
        /// <returns>Seconds until the swing hits.</returns>
        public static float PlaySwing(Player player, ItemDrop.ItemData weapon)
        {
            bool two = IsTwoHanded(weapon);
            if (player == null)
            {
                return two ? TwoHandImpact : OneHandImpact;
            }

            ZSyncAnimation anim = player.GetZAnim();
            if (anim != null)
            {
                player.transform.rotation = player.GetLookYaw();
                string trigger;
                if (two)
                {
                    trigger = "swing_sledge";
                }
                else if (weapon != null && weapon.m_shared != null && weapon.m_shared.m_skillType == Skills.SkillType.Axes)
                {
                    trigger = "swing_axe2";
                }
                else
                {
                    trigger = "swing_longsword2";
                }

                anim.SetTrigger(trigger);
            }

            return two ? TwoHandImpact : OneHandImpact;
        }

        /// <summary>
        /// Shows the golden beam crashing down onto a point on every client.
        /// </summary>
        /// <param name="at">The ground point under the target.</param>
        public static void ShowBeam(Vector3 at)
        {
            Register();
            if (ZRoutedRpc.instance != null)
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, at);
                return;
            }

            DrawBeam(at);
        }

        private static void OnBeam(long sender, Vector3 at)
        {
            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            DrawBeam(at);
        }

        private static void DrawBeam(Vector3 at)
        {
            GameObject root = new GameObject("vc-smite-beam");
            root.transform.position = at;
            SmiteBeam beam = root.AddComponent<SmiteBeam>();
            beam.Build();
        }

        internal static Material GlowMaterial()
        {
            Shader shader = Shader.Find("Sprites/Default");
            return shader != null ? new Material(shader) : null;
        }

        internal static float FallTime
        {
            get { return FallSeconds; }
        }

        internal static float Height
        {
            get { return BeamHeight; }
        }
    }

    /// <summary>
    /// A golden column of light that drops from above onto the Divine Smite target, then flares and fades.
    /// </summary>
    internal sealed class SmiteBeam : MonoBehaviour
    {
        private Transform column;
        private LineRenderer core;
        private LineRenderer glow;
        private Light light;
        private float age;
        private bool landed;

        /// <summary>
        /// Builds the beam column above the strike point.
        /// </summary>
        internal void Build()
        {
            GameObject col = new GameObject("vc-smite-column");
            col.transform.SetParent(transform, false);
            col.transform.localPosition = new Vector3(0f, DivineSmiteStrike.Height, 0f);
            column = col.transform;
            glow = MakeLine(col, 1.3f, new Color(1f, 0.8f, 0.3f, 0.35f));
            core = MakeLine(col, 0.45f, new Color(1f, 0.97f, 0.78f, 0.95f));
            light = col.AddComponent<Light>();
            light.color = new Color(1f, 0.88f, 0.45f);
            light.range = 8f;
            light.intensity = 3f;
            light.shadows = LightShadows.None;
        }

        private static LineRenderer MakeLine(GameObject parent, float width, Color color)
        {
            GameObject go = new GameObject("vc-smite-line");
            go.transform.SetParent(parent.transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.positionCount = 2;
            line.SetPosition(0, Vector3.zero);
            line.SetPosition(1, new Vector3(0f, 7f, 0f));
            line.startWidth = width;
            line.endWidth = width * 0.7f;
            Material material = DivineSmiteStrike.GlowMaterial();
            if (material != null)
            {
                line.material = material;
            }

            line.startColor = color;
            line.endColor = new Color(color.r, color.g, color.b, color.a * 0.2f);
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return line;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float fall = DivineSmiteStrike.FallTime;
            if (column == null)
            {
                Destroy(gameObject);
                return;
            }

            if (age < fall)
            {
                float t = age / fall;
                column.localPosition = new Vector3(0f, DivineSmiteStrike.Height * (1f - (t * t)), 0f);
                return;
            }

            if (!landed)
            {
                landed = true;
                column.localPosition = Vector3.zero;
                EffectVisuals.Flash(transform.position + Vector3.up, "gold", 7f, 6f);
                Burst();
            }

            float fade = Mathf.Clamp01(1f - ((age - fall) / 0.55f));
            SetAlpha(core, 0.95f * fade);
            SetAlpha(glow, 0.35f * fade);
            if (light != null)
            {
                light.intensity = 5f * fade;
            }

            if (fade <= 0f)
            {
                Destroy(gameObject);
            }
        }

        private static void SetAlpha(LineRenderer line, float alpha)
        {
            if (line == null)
            {
                return;
            }

            Color a = line.startColor;
            a.a = alpha;
            line.startColor = a;
            Color b = line.endColor;
            b.a = alpha * 0.2f;
            line.endColor = b;
        }

        // Golden sparks bursting out where the beam lands.
        private void Burst()
        {
            GameObject go = new GameObject("vc-smite-burst");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.2f, 0f);
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 6f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.84f, 0.3f, 1f), new Color(1f, 0.97f, 0.72f, 1f));
            main.gravityModifier = 0.4f;
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 40) });
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.4f;
            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            Material material = ArrowFx.TrailMaterial();
            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
            }

            ps.Play(true);
        }
    }
}
