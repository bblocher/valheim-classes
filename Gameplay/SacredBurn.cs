using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Makes the vanilla Burning flames on a foe that Paladin Sacred Flame set burning look golden, matching the golden Sacred Flame burst.
    /// The burn hit carries a Sacred Flame mark so the foe's owner knows the burn came from Sacred Flame. The owner records the
    /// burning effect objects on the foe's ZDO, and every client tints those objects gold. A foe that was already burning from
    /// another source keeps its normal fire, and burning from any other source is never tinted.
    /// </summary>
    internal static class SacredBurn
    {
        /// <summary>Hit mark on the Sacred Flame burn hit. It applies no status of its own.</summary>
        internal static readonly int HitMark = "vc_sacred_burn".GetStableHashCode();

        private const string FlagKey = "vc_sacred_burn";
        private const string StampKey = "vc_sacred_burn_stamp";
        private const string CountKey = "vc_sacred_burn_fx";
        private const string FxKey = "vc_sacred_burn_fx_";

        // Longer than the game's 5 second burn, so a burn lengthened by more fire still ends before the mark does.
        private const float MarkSeconds = 12f;
        private const int MaxEffects = 16;

        private static readonly Color GoldLow = new Color(1f, 0.84f, 0.28f, 1f);
        private static readonly Color GoldHigh = new Color(1f, 0.96f, 0.62f, 1f);
        private static readonly Color GoldLight = new Color(1f, 0.86f, 0.38f, 1f);

        private static readonly AccessTools.FieldRef<StatusEffect, GameObject[]> startEffectsRef =
            AccessTools.FieldRefAccess<StatusEffect, GameObject[]>("m_startEffectInstances");

        private static readonly Dictionary<int, float> pendingTicks = new Dictionary<int, float>();
        
        
        private static readonly List<Character> characters = new List<Character>();
        private static float nextScan;
        private static readonly List<SacredBurnTint> tinted = new List<SacredBurnTint>();
        private static readonly HashSet<GameObject> seenThisScan = new HashSet<GameObject>();

        /// <summary>
        /// True when the hit is the burn applied by Paladin Sacred Flame.
        /// </summary>
        /// <param name="hash">The hit's status effect hash.</param>
        /// <returns>True for the Sacred Flame burn mark.</returns>
        internal static bool IsHit(int hash)
        {
            return hash == HitMark;
        }

        /// <summary>
        /// Called on the foe's owner just before a hit lands. Notes whether the foe was already burning before a Sacred Flame burn.
        /// </summary>
        /// <param name="target">The foe being hit.</param>
        /// <param name="hit">The hit about to land.</param>
        /// <returns>True when the foe was already burning before this Sacred Flame burn.</returns>
        internal static bool BeforeHit(Character target, HitData hit)
        {
            if (target == null || hit == null || !IsHit(hit.m_statusEffectHash) || hit.m_damage.m_fire <= 0f)
            {
                return false;
            }

            SEMan seman = target.GetSEMan();
            return seman != null && seman.HaveStatusEffect(SEMan.s_statusEffectBurning);
        }

        /// <summary>
        /// Called on the foe's owner after a hit lands. Marks a burn that Sacred Flame started, or clears the mark when another source adds fire.
        /// </summary>
        /// <param name="target">The foe that was hit.</param>
        /// <param name="hit">The hit that landed.</param>
        /// <param name="wasBurning">True when the foe was already burning before this Sacred Flame burn.</param>
        internal static void AfterHit(Character target, HitData hit, bool wasBurning)
        {
            if (target == null || hit == null || hit.m_damage.m_fire <= 0f)
            {
                return;
            }

            ZNetView view = target.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner())
            {
                return;
            }

            ZDO zdo = view.GetZDO();
            SEMan seman = target.GetSEMan();
            bool burning = seman != null && seman.HaveStatusEffect(SEMan.s_statusEffectBurning);
            bool sacred = IsHit(hit.m_statusEffectHash);
            if (!sacred)
            {
                // Fire from another source joined the burn, so the flames go back to the normal fire look.
                if (zdo.GetBool(FlagKey, false))
                {
                    ClearMark(zdo);
                }

                return;
            }

            if (!burning)
            {
                return;
            }

            if (wasBurning)
            {
                // Already burning from something else: leave that fire as it is.
                return;
            }

            zdo.Set(FlagKey, true);
            zdo.Set(StampKey, Stamp());
            RecordEffects(target, zdo, seman.GetStatusEffect(SEMan.s_statusEffectBurning));
        }

        /// <summary>
        /// Tints the recorded burning effects of foes marked by Sacred Flame. Runs on every client.
        /// </summary>
        internal static void Tick()
        {
            if (Time.time < nextScan || ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            nextScan = Time.time + 0.1f;
            seenThisScan.Clear();
            characters.Clear();
            characters.AddRange(Character.GetAllCharacters());
            float now = Stamp();
            for (int i = 0; i < characters.Count; i++)
            {
                Character character = characters[i];
                if (character == null)
                {
                    continue;
                }

                ZNetView view = character.GetComponent<ZNetView>();
                if (view == null || !view.IsValid())
                {
                    continue;
                }

                ZDO zdo = view.GetZDO();
                if (!zdo.GetBool(FlagKey, false))
                {
                    continue;
                }

                if (view.IsOwner())
                {
                    SEMan seman = character.GetSEMan();
                    bool burning = seman != null && seman.HaveStatusEffect(SEMan.s_statusEffectBurning);
                    float age = now - zdo.GetFloat(StampKey, now);
                    if (!burning || age > MarkSeconds || age < -MarkSeconds)
                    {
                        ClearMark(zdo);
                        continue;
                    }

                    StatusEffect burn = seman.GetStatusEffect(SEMan.s_statusEffectBurning);
                    RecordEffects(character, zdo, burn);
                    int key = character.GetInstanceID();
                    float until;
                    if (pendingTicks.TryGetValue(key, out until))
                    {
                        if (Time.time <= until)
                        {
                            RecordNearby(character, zdo);
                        }
                        else
                        {
                            pendingTicks.Remove(key);
                        }
                    }
                }

                TintRecorded(zdo);
            }

            RestoreUntinted();
        }

        // Puts the normal fire colors back on burning effects that are no longer marked, such as when another fire source joins the burn.
        private static void RestoreUntinted()
        {
            for (int i = tinted.Count - 1; i >= 0; i--)
            {
                SacredBurnTint tint = tinted[i];
                if (tint == null)
                {
                    tinted.RemoveAt(i);
                    continue;
                }

                if (!seenThisScan.Contains(tint.gameObject))
                {
                    tint.Restore();
                    tinted.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// Notes that a marked foe's burn just played its tick effect, so the owner records that effect on the next scan.
        /// </summary>
        /// <param name="burn">The burning status that ticked.</param>
        internal static void NoteTick(SE_Burning burn)
        {
            if (burn == null || burn.m_character == null)
            {
                return;
            }

            ZNetView view = burn.m_character.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.IsOwner() || !view.GetZDO().GetBool(FlagKey, false))
            {
                return;
            }

            pendingTicks[burn.m_character.GetInstanceID()] = Time.time + 0.25f;
        }

        private static float Stamp()
        {
            return ZNet.instance != null ? (float)ZNet.instance.GetTimeSeconds() : Time.time;
        }

        private static void ClearMark(ZDO zdo)
        {
            zdo.Set(FlagKey, false);
            int count = zdo.GetInt(CountKey, 0);
            for (int i = 0; i < count; i++)
            {
                zdo.Set(FxKey + i, ZDOID.None);
            }

            zdo.Set(CountKey, 0);
        }

        private static void RecordEffects(Character target, ZDO zdo, StatusEffect burn)
        {
            if (burn == null)
            {
                return;
            }

            GameObject[] instances = startEffectsRef(burn);
            if (instances == null)
            {
                return;
            }

            for (int i = 0; i < instances.Length; i++)
            {
                Record(zdo, instances[i]);
            }
        }

        // Tick effects are spawned at the foe's feet and are not kept by the status, so find fresh ones close to the foe.
        private static void RecordNearby(Character target, ZDO zdo)
        {

            Vector3 at = target.transform.position;
            ZNetView[] views = Object.FindObjectsOfType<ZNetView>();
            if (views == null)
            {
                return;
            }

            for (int i = 0; i < views.Length; i++)
            {
                ZNetView view = views[i];
                if (view == null || !view.IsValid())
                {
                    continue;
                }

                GameObject go = view.gameObject;
                if ((go.transform.position - at).sqrMagnitude > 2.5f * 2.5f)
                {
                    continue;
                }

                string name = Utils.GetPrefabName(go).ToLowerInvariant();
                if (name.StartsWith("vc-") || !name.Contains("burn"))
                {
                    continue;
                }

                if (go.GetComponentInChildren<ParticleSystem>(true) == null)
                {
                    continue;
                }

                Record(zdo, go);
            }
        }

        private static void Record(ZDO zdo, GameObject go)
        {
            if (go == null)
            {
                return;
            }

            ZNetView view = go.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                // Local-only effect: tint it on this client, which is the owner.
                seenThisScan.Add(go);
                TintObject(go);
                return;
            }

            ZDOID id = view.GetZDO().m_uid;
            int count = zdo.GetInt(CountKey, 0);
            for (int i = 0; i < count; i++)
            {
                if (zdo.GetZDOID(FxKey + i) == id)
                {
                    return;
                }
            }

            if (count >= MaxEffects)
            {
                return;
            }

            zdo.Set(FxKey + count, id);
            zdo.Set(CountKey, count + 1);
        }

        private static void TintRecorded(ZDO zdo)
        {
            int count = Mathf.Min(zdo.GetInt(CountKey, 0), MaxEffects);
            for (int i = 0; i < count; i++)
            {
                ZDOID id = zdo.GetZDOID(FxKey + i);
                if (id.IsNone())
                {
                    continue;
                }

                GameObject go = ZNetScene.instance.FindInstance(id);
                if (go != null)
                {
                    seenThisScan.Add(go);
                    TintObject(go);
                }
            }
        }

        private static void TintObject(GameObject go)
        {
            SacredBurnTint tint = go.GetComponent<SacredBurnTint>();
            if (tint == null)
            {
                tint = go.AddComponent<SacredBurnTint>();
            }

            if (!tinted.Contains(tint))
            {
                tinted.Add(tint);
            }

            tint.Apply();
        }

        /// <summary>
        /// Tints one burning effect object gold: its particle colors, trail colors, and lights.
        /// </summary>
        /// <param name="system">Particle system to tint.</param>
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
        }

        private static ParticleSystem.MinMaxGradient TintGradient(ParticleSystem.MinMaxGradient gradient)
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

        private static Gradient GoldGradient(Gradient source)
        {
            if (source == null)
            {
                return source;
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

        // Keeps the original brightness and alpha, and moves the hue to the Sacred Flame gold.
        private static Color Gold(Color color)
        {
            float value = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            Color gold = Color.Lerp(GoldLow, GoldHigh, Mathf.Clamp01(value));
            return new Color(gold.r * value, gold.g * value, gold.b * value, color.a);
        }

        /// <summary>Gold used for lights on the burning effect.</summary>
        internal static Color LightColor
        {
            get { return GoldLight; }
        }
    }

    /// <summary>
    /// Marks a burning effect object that was tinted gold for Paladin Sacred Flame, and keeps newly spawned particles gold.
    /// </summary>
    internal sealed class SacredBurnTint : MonoBehaviour
    {
        private bool done;
        private bool restored;
        private readonly List<ParticleSystem> systems = new List<ParticleSystem>();
        private readonly List<ParticleSystem.MinMaxGradient> startColors = new List<ParticleSystem.MinMaxGradient>();
        private readonly List<ParticleSystem.MinMaxGradient> lifeColors = new List<ParticleSystem.MinMaxGradient>();
        private readonly List<ParticleSystem.MinMaxGradient> speedColors = new List<ParticleSystem.MinMaxGradient>();
        private readonly List<ParticleSystem.MinMaxGradient> trailLifeColors = new List<ParticleSystem.MinMaxGradient>();
        private readonly List<ParticleSystem.MinMaxGradient> trailColors = new List<ParticleSystem.MinMaxGradient>();
        private readonly List<Light> lights = new List<Light>();
        private readonly List<Color> lightColors = new List<Color>();
        private readonly List<TrailRenderer> trails = new List<TrailRenderer>();
        private readonly List<Color> trailStarts = new List<Color>();
        private readonly List<Color> trailEnds = new List<Color>();

        private void OnEnable()
        {
            done = false;
            Apply();
        }

        private void LateUpdate()
        {
            if (!done && !restored)
            {
                Apply();
            }
        }

        /// <summary>
        /// Tints this effect's particles, trails, and lights gold once, remembering the original colors.
        /// </summary>
        internal void Apply()
        {
            if (done)
            {
                return;
            }

            done = true;
            restored = false;
            bool remember = systems.Count == 0 && lights.Count == 0 && trails.Count == 0;
            foreach (ParticleSystem system in GetComponentsInChildren<ParticleSystem>(true))
            {
                if (system == null)
                {
                    continue;
                }

                if (remember)
                {
                    systems.Add(system);
                    startColors.Add(system.main.startColor);
                    lifeColors.Add(system.colorOverLifetime.color);
                    speedColors.Add(system.colorBySpeed.color);
                    trailLifeColors.Add(system.trails.colorOverLifetime);
                    trailColors.Add(system.trails.colorOverTrail);
                }

                SacredBurn.TintParticles(system);
            }

            foreach (Light light in GetComponentsInChildren<Light>(true))
            {
                if (light == null)
                {
                    continue;
                }

                if (remember)
                {
                    lights.Add(light);
                    lightColors.Add(light.color);
                }

                light.color = SacredBurn.LightColor;
            }

            foreach (TrailRenderer trail in GetComponentsInChildren<TrailRenderer>(true))
            {
                if (trail == null)
                {
                    continue;
                }

                if (remember)
                {
                    trails.Add(trail);
                    trailStarts.Add(trail.startColor);
                    trailEnds.Add(trail.endColor);
                }

                trail.startColor = SacredBurn.LightColor;
                trail.endColor = SacredBurn.LightColor;
            }
        }

        /// <summary>
        /// Puts back the original fire colors.
        /// </summary>
        internal void Restore()
        {
            for (int i = 0; i < systems.Count; i++)
            {
                ParticleSystem system = systems[i];
                if (system == null)
                {
                    continue;
                }

                ParticleSystem.MainModule main = system.main;
                main.startColor = startColors[i];
                ParticleSystem.ColorOverLifetimeModule over = system.colorOverLifetime;
                over.color = lifeColors[i];
                ParticleSystem.ColorBySpeedModule speed = system.colorBySpeed;
                speed.color = speedColors[i];
                ParticleSystem.TrailModule trailModule = system.trails;
                trailModule.colorOverLifetime = trailLifeColors[i];
                trailModule.colorOverTrail = trailColors[i];
            }

            for (int i = 0; i < lights.Count; i++)
            {
                if (lights[i] != null)
                {
                    lights[i].color = lightColors[i];
                }
            }

            for (int i = 0; i < trails.Count; i++)
            {
                if (trails[i] != null)
                {
                    trails[i].startColor = trailStarts[i];
                    trails[i].endColor = trailEnds[i];
                }
            }

            done = false;
            restored = true;
        }
    }

    /// <summary>
    /// Tells Sacred Flame's golden burn when a burning tick effect is played.
    /// </summary>
    [HarmonyPatch(typeof(SE_Burning), nameof(SE_Burning.UpdateStatusEffect))]
    internal static class SacredBurnTickPatch
    {
        private static readonly AccessTools.FieldRef<SE_Burning, float> timerRef =
            AccessTools.FieldRefAccess<SE_Burning, float>("m_timer");

        /// <summary>
        /// Records the tick effect shortly after the burn plays it.
        /// </summary>
        /// <param name="__instance">The burning status being updated.</param>
        /// <param name="dt">Seconds since the last update.</param>
        public static void Prefix(SE_Burning __instance, float dt)
        {
            if (__instance != null && timerRef(__instance) - dt <= 0f)
            {
                SacredBurn.NoteTick(__instance);
            }
        }
    }

    /// <summary>
    /// Marks burns started by Paladin Sacred Flame so their flames are tinted gold.
    /// </summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    internal static class SacredBurnDamagePatch
    {
        /// <summary>
        /// Notes whether the foe was already burning before a Sacred Flame burn.
        /// </summary>
        /// <param name="__instance">The character being hit.</param>
        /// <param name="hit">The hit about to land.</param>
        /// <param name="__state">True when the foe was already burning before this Sacred Flame burn.</param>
        public static void Prefix(Character __instance, HitData hit, out bool __state)
        {
            __state = SacredBurn.BeforeHit(__instance, hit);
        }

        /// <summary>
        /// Marks or clears the Sacred Flame golden burn after the hit lands.
        /// </summary>
        /// <param name="__instance">The character that was hit.</param>
        /// <param name="hit">The hit that landed.</param>
        /// <param name="__state">True when the foe was already burning before this Sacred Flame burn.</param>
        public static void Postfix(Character __instance, HitData hit, bool __state)
        {
            SacredBurn.AfterHit(__instance, hit, __state);
        }
    }
}
