using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Makes the flames of a burn from Paladin Sacred Flame gold for as long as that burn lasts.
    /// Only spawned effect instances are recolored, and the mark on each instance and on its target is synced to every client.
    /// </summary>
    internal static class SacredBurn
    {
        /// <summary>Hit mark on the Sacred Flame burn hit. It applies no status of its own.</summary>
        internal static readonly int HitMark = "vc_sacred_burn".GetStableHashCode();

        private const string FlagKey = "vc_sacred_burn";
        private const string EffectKey = "vc_sacred_burn_gold";

        internal static readonly Color GoldLow = new Color(1f, 0.84f, 0.28f, 1f);
        internal static readonly Color GoldHigh = new Color(1f, 0.96f, 0.62f, 1f);
        internal static readonly Color GoldLight = new Color(1f, 0.86f, 0.38f, 1f);

        private static readonly AccessTools.FieldRef<StatusEffect, GameObject[]> startEffectsRef =
            AccessTools.FieldRefAccess<StatusEffect, GameObject[]>("m_startEffectInstances");

        private static float nextScan;

        internal sealed class HitContext
        {
            internal Character Target;
            internal HitData Hit;
            internal bool Sacred;
        }

        private static readonly List<HitContext> contexts = new List<HitContext>();

        /// <summary>
        /// True when the hit is the burn applied by Paladin Sacred Flame.
        /// </summary>
        /// <param name="hash">The hit's status effect hash.</param>
        /// <returns>True for the Sacred Flame burn mark.</returns>
        internal static bool IsHit(int hash)
        {
            return hash == HitMark;
        }

        internal static bool Dedicated
        {
            get { return ZNet.instance != null && ZNet.instance.IsDedicated(); }
        }

        internal static HitContext BeginHit(Character target, HitData hit)
        {
            HitContext context = new HitContext();
            context.Target = target;
            context.Hit = hit;
            context.Sacred = hit != null && IsHit(hit.m_statusEffectHash);
            contexts.Add(context);
            return context;
        }

        internal static void EndHit(HitContext context)
        {
            if (context != null)
            {
                contexts.Remove(context);
            }
        }

        // Called after Valheim actually adds fire to the target. Valheim zeroes HitData.m_damage.m_fire before RPC_Damage returns,
        // so the fire amount has to be taken from Character.AddFireDamage itself.
        internal static void FireAdded(Character target, float damage)
        {
            if (target == null || damage <= 0f || contexts.Count == 0)
            {
                return;
            }

            HitContext context = contexts[contexts.Count - 1];
            if (!context.Sacred || context.Target != target)
            {
                return;
            }

            ZNetView view = target.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            SEMan seman = target.GetSEMan();
            StatusEffect burn = seman != null ? seman.GetStatusEffect(SEMan.s_statusEffectBurning) : null;
            if (burn == null)
            {
                return;
            }

            view.GetZDO().Set(FlagKey, true);
            RecordEffects(burn);
        }

        internal static void Tick()
        {
            if (Time.time < nextScan || ZNetScene.instance == null)
            {
                return;
            }

            nextScan = Time.time + 0.1f;
            List<Character> characters = Character.GetAllCharacters();
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (character == null)
                {
                    continue;
                }

                ZNetView view = character.GetComponent<ZNetView>();
                if (view == null || !view.IsValid() || !view.IsOwner())
                {
                    continue;
                }

                ZDO zdo = view.GetZDO();
                if (!zdo.GetBool(FlagKey, false))
                {
                    continue;
                }

                SEMan seman = character.GetSEMan();
                StatusEffect burn = seman != null ? seman.GetStatusEffect(SEMan.s_statusEffectBurning) : null;
                if (burn == null)
                {
                    zdo.Set(FlagKey, false);
                    continue;
                }

                RecordEffects(burn);
            }
        }

        internal static void UpdateBurn(SE_Burning burn)
        {
            if (burn == null || burn.m_character == null || burn.NameHash() != SEMan.s_statusEffectBurning)
            {
                return;
            }

            ZNetView view = burn.m_character.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.IsOwner() && view.GetZDO().GetBool(FlagKey, false))
            {
                RecordEffects(burn);
            }
        }

        internal static void EndBurn(StatusEffect status)
        {
            if (status == null || status.m_character == null || status.NameHash() != SEMan.s_statusEffectBurning)
            {
                return;
            }

            ZNetView view = status.m_character.GetComponent<ZNetView>();
            if (view != null && view.IsValid() && view.IsOwner() && view.GetZDO().GetBool(FlagKey, false))
            {
                view.GetZDO().Set(FlagKey, false);
            }
        }

        private static void RecordEffects(StatusEffect burn)
        {
            GameObject[] instances = startEffectsRef(burn);
            if (instances == null)
            {
                return;
            }

            for (int i = 0; i < instances.Length; i++)
            {
                GameObject go = instances[i];
                if (go == null)
                {
                    continue;
                }

                ZNetView view = go.GetComponent<ZNetView>();
                if (view != null && view.IsValid())
                {
                    ZDO zdo = view.GetZDO();
                    if (!zdo.GetBool(EffectKey, false))
                    {
                        // Valheim also claims the burning effect's ownership when the status removes it.
                        if (!view.IsOwner())
                        {
                            view.ClaimOwnership();
                        }

                        zdo.Set(EffectKey, true);
                    }
                }

                if (!Dedicated)
                {
                    SacredBurnTint tint = Watch(go);
                    tint.MakeGold();
                }
            }
        }

        internal static SacredBurnTint Watch(GameObject go)
        {
            SacredBurnTint tint = go.GetComponent<SacredBurnTint>();
            return tint != null ? tint : go.AddComponent<SacredBurnTint>();
        }

        private static readonly int[] burningPrefabs =
        {
            "vfx_Burning".GetStableHashCode(),
            "vfx_Burning_blue".GetStableHashCode(),
            "vfx_Burning_green".GetStableHashCode()
        };

        internal static void Created(ZDO zdo, GameObject go)
        {
            if (zdo == null || go == null || Dedicated)
            {
                return;
            }

            int prefab = zdo.GetPrefab();
            if (System.Array.IndexOf(burningPrefabs, prefab) >= 0 || zdo.GetBool(EffectKey, false))
            {
                Watch(go).Refresh();
            }
        }

        internal static bool IsMarked(GameObject go)
        {
            ZNetView view = go.GetComponent<ZNetView>();
            return view != null && view.IsValid() && view.GetZDO().GetBool(EffectKey, false);
        }

        // Keeps the original brightness and alpha, and moves the hue to the Sacred Flame gold.
        internal static Color Gold(Color color)
        {
            float value = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            Color gold = Color.Lerp(GoldLow, GoldHigh, Mathf.Clamp01(value));
            return new Color(gold.r * value, gold.g * value, gold.b * value, color.a);
        }

        private static Gradient GoldGradient(Gradient source)
        {
            if (source == null)
            {
                return null;
            }

            Gradient gradient = new Gradient();
            GradientColorKey[] colors = source.colorKeys;
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i].color = Gold(colors[i].color);
            }

            gradient.SetKeys(colors, source.alphaKeys);
            gradient.mode = source.mode;
            return gradient;
        }

        internal static ParticleSystem.MinMaxGradient TintGradient(ParticleSystem.MinMaxGradient gradient)
        {
            switch (gradient.mode)
            {
                case ParticleSystemGradientMode.Color:
                    gradient.color = Gold(gradient.color);
                    break;
                case ParticleSystemGradientMode.TwoColors:
                    gradient.colorMin = Gold(gradient.colorMin);
                    gradient.colorMax = Gold(gradient.colorMax);
                    break;
                case ParticleSystemGradientMode.Gradient:
                case ParticleSystemGradientMode.RandomColor:
                    gradient.gradient = GoldGradient(gradient.gradient);
                    break;
                case ParticleSystemGradientMode.TwoGradients:
                    gradient.gradientMin = GoldGradient(gradient.gradientMin);
                    gradient.gradientMax = GoldGradient(gradient.gradientMax);
                    break;
            }

            return gradient;
        }

        internal static void TintParticles(ParticleSystem system)
        {
            ParticleSystem.MainModule main = system.main;
            main.startColor = TintGradient(main.startColor);

            ParticleSystem.ColorOverLifetimeModule over = system.colorOverLifetime;
            if (over.enabled)
            {
                over.color = TintGradient(over.color);
            }

            ParticleSystem.ColorBySpeedModule speed = system.colorBySpeed;
            if (speed.enabled)
            {
                speed.color = TintGradient(speed.color);
            }

            ParticleSystem.TrailModule trails = system.trails;
            if (trails.enabled)
            {
                trails.colorOverLifetime = TintGradient(trails.colorOverLifetime);
                trails.colorOverTrail = TintGradient(trails.colorOverTrail);
            }

            // Valheim's main burning flames use a gradient-mapped shader whose colors come from these two custom streams.
            ParticleSystem.CustomDataModule custom = system.customData;
            if (custom.enabled)
            {
                for (int i = 0; i < 2; i++)
                {
                    ParticleSystemCustomData stream = (ParticleSystemCustomData)i;
                    if (custom.GetMode(stream) == ParticleSystemCustomDataMode.Color)
                    {
                        custom.SetColor(stream, TintGradient(custom.GetColor(stream)));
                    }
                }
            }

            ParticleSystem.LightsModule lights = system.lights;
            if (lights.enabled)
            {
                lights.useParticleColor = true;
            }

            int count = system.particleCount;
            if (count > 0)
            {
                ParticleSystem.Particle[] particles = new ParticleSystem.Particle[count];
                count = system.GetParticles(particles);
                for (int i = 0; i < count; i++)
                {
                    particles[i].startColor = Gold(particles[i].startColor);
                }

                system.SetParticles(particles, count);
            }
        }
    }

    /// <summary>
    /// Watches one spawned burning effect and keeps its own particles, materials, trails, and lights gold when Sacred Flame marked it.
    /// </summary>
    internal sealed class SacredBurnTint : MonoBehaviour
    {
        private bool gold;
        private float nextRefresh;
        private ZNetView view;
        private bool viewKnown;
        private readonly HashSet<int> tintedSystems = new HashSet<int>();
        private readonly HashSet<int> tintedRenderers = new HashSet<int>();
        private readonly Dictionary<Light, bool> knownLights = new Dictionary<Light, bool>();
        private readonly List<Material> materials = new List<Material>();

        private static readonly string[] colorProperties = { "_Color", "_TintColor", "_BaseColor", "_EmissionColor" };

        internal void MakeGold()
        {
            if (!gold)
            {
                gold = true;
                Apply();
            }
        }

        internal void Refresh()
        {
            if (gold)
            {
                return;
            }

            if (!viewKnown)
            {
                view = GetComponent<ZNetView>();
                viewKnown = true;
            }

            if (view != null && view.IsValid() && view.GetZDO().GetBool("vc_sacred_burn_gold", false))
            {
                MakeGold();
            }
        }

        private void Start()
        {
            Refresh();
        }

        private void LateUpdate()
        {
            Refresh();
            if (!gold)
            {
                return;
            }

            foreach (KeyValuePair<Light, bool> entry in knownLights)
            {
                if (entry.Key != null && entry.Key.color != SacredBurn.GoldLight)
                {
                    entry.Key.color = SacredBurn.GoldLight;
                }
            }

            if (Time.time >= nextRefresh)
            {
                Apply();
            }
        }

        private void Apply()
        {
            nextRefresh = Time.time + 0.25f;
            List<ParticleSystem> systems = new List<ParticleSystem>(GetComponentsInChildren<ParticleSystem>(true));
            for (int i = 0; i < systems.Count; i++)
            {
                ParticleSystem system = systems[i];
                if (system == null)
                {
                    continue;
                }

                ParticleSystem.SubEmittersModule subs = system.subEmitters;
                if (subs.enabled)
                {
                    for (int j = 0; j < subs.subEmittersCount; j++)
                    {
                        ParticleSystem sub = subs.GetSubEmitterSystem(j);
                        // Never recolor a prefab or another object outside this effect instance.
                        if (sub != null && sub.transform.IsChildOf(transform) && !systems.Contains(sub))
                        {
                            systems.Add(sub);
                        }
                    }
                }

                if (tintedSystems.Add(system.GetInstanceID()))
                {
                    SacredBurn.TintParticles(system);
                }
            }

            foreach (Light light in GetComponentsInChildren<Light>(true))
            {
                if (light != null)
                {
                    knownLights[light] = true;
                    light.color = SacredBurn.GoldLight;
                }
            }

            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                if (renderer == null || !tintedRenderers.Add(renderer.GetInstanceID()))
                {
                    continue;
                }

                TrailRenderer trail = renderer as TrailRenderer;
                if (trail != null)
                {
                    trail.startColor = SacredBurn.Gold(trail.startColor);
                    trail.endColor = SacredBurn.Gold(trail.endColor);
                }

                LineRenderer line = renderer as LineRenderer;
                if (line != null)
                {
                    line.startColor = SacredBurn.Gold(line.startColor);
                    line.endColor = SacredBurn.Gold(line.endColor);
                }

                Material[] shared = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < shared.Length; i++)
                {
                    Material material = shared[i];
                    if (material == null)
                    {
                        continue;
                    }

                    Material copy = null;
                    for (int j = 0; j < colorProperties.Length; j++)
                    {
                        string property = colorProperties[j];
                        if (!material.HasProperty(property))
                        {
                            continue;
                        }

                        Color color = material.GetColor(property);
                        bool emission = property == "_EmissionColor";
                        bool visible = Mathf.Max(color.r, Mathf.Max(color.g, color.b)) > 0f;
                        bool colored = Mathf.Abs(color.r - color.g) > 0.01f || Mathf.Abs(color.g - color.b) > 0.01f || Mathf.Abs(color.r - color.b) > 0.01f;
                        if (visible && (colored || (emission && material.IsKeywordEnabled("_EMISSION"))))
                        {
                            if (copy == null)
                            {
                                copy = new Material(material);
                                copy.name = material.name + " (Sacred Flame)";
                                materials.Add(copy);
                            }

                            copy.SetColor(property, SacredBurn.Gold(color));
                        }
                    }

                    if (copy != null)
                    {
                        shared[i] = copy;
                        changed = true;
                    }
                }

                if (changed)
                {
                    renderer.sharedMaterials = shared;
                }
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < materials.Count; i++)
            {
                if (materials[i] != null)
                {
                    Destroy(materials[i]);
                }
            }

            materials.Clear();
        }
    }

    /// <summary>Tracks which hit is currently being applied to a character.</summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    internal static class SacredBurnDamagePatch
    {
        /// <summary>Remembers the incoming hit before Valheim converts its fire damage into a burn.</summary>
        /// <param name="__instance">The character being hit.</param>
        /// <param name="hit">The incoming hit.</param>
        /// <param name="__state">The stored hit context.</param>
        [HarmonyPriority(Priority.First)]
        public static void Prefix(Character __instance, HitData hit, out SacredBurn.HitContext __state)
        {
            __state = SacredBurn.BeginHit(__instance, hit);
        }

        /// <summary>Removes the stored hit context after the hit finishes.</summary>
        /// <param name="__state">The stored hit context.</param>
        public static void Finalizer(SacredBurn.HitContext __state)
        {
            SacredBurn.EndHit(__state);
        }
    }

    /// <summary>Marks a burn when Valheim adds fire from Paladin Sacred Flame.</summary>
    [HarmonyPatch(typeof(Character), "AddFireDamage")]
    internal static class SacredBurnFirePatch
    {
        /// <summary>Turns the resulting burn gold when the current hit is Sacred Flame.</summary>
        /// <param name="__instance">The character receiving fire damage.</param>
        /// <param name="__0">The fire damage after resistance.</param>
        [HarmonyPriority(Priority.Last)]
        public static void Postfix(Character __instance, float __0)
        {
            SacredBurn.FireAdded(__instance, __0);
        }
    }

    /// <summary>Keeps Sacred Flame's spawned burning effects marked while the burn updates.</summary>
    [HarmonyPatch(typeof(SE_Burning), nameof(SE_Burning.UpdateStatusEffect))]
    internal static class SacredBurnTickPatch
    {
        /// <summary>Records any burning effects that are not yet marked.</summary>
        /// <param name="__instance">The burning status being updated.</param>
        public static void Postfix(SE_Burning __instance)
        {
            SacredBurn.UpdateBurn(__instance);
        }
    }

    /// <summary>Clears the Sacred Flame mark when the burn ends, so a later normal fire stays orange.</summary>
    [HarmonyPatch(typeof(StatusEffect), nameof(StatusEffect.Stop))]
    internal static class SacredBurnStopPatch
    {
        /// <summary>Clears the mark from the burning character.</summary>
        /// <param name="__instance">The status being stopped.</param>
        public static void Prefix(StatusEffect __instance)
        {
            SacredBurn.EndBurn(__instance);
        }
    }

    /// <summary>Watches burning effects as networked clients load them.</summary>
    [HarmonyPatch(typeof(ZNetScene), "CreateObject")]
    internal static class SacredBurnCreatePatch
    {
        /// <summary>Applies the synced gold mark to a newly loaded burning effect.</summary>
        /// <param name="__0">The networked data of the object.</param>
        /// <param name="__result">The created object.</param>
        public static void Postfix(ZDO __0, GameObject __result)
        {
            SacredBurn.Created(__0, __result);
        }
    }
}
