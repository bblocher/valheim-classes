using System;
using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Lesser Restoration, the level 5 heal that replaced Sacred Light on button id light.
    /// It heals for (20% + 10% x Divinity / 100) of the target's current health.
    /// The target is any friendly unit under the crosshair: another player, the practice ally, a tamed creature, or a companion.
    /// </summary>
    internal static class LesserRestoration
    {
        private const string Rpc = "VC_LesserRestoration";
        private static ZRoutedRpc listening;
        private static readonly Dictionary<int, GameObject> active = new Dictionary<int, GameObject>();

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "paladin" && skill.Button == "light" && skill.Op == "heal";
        }

        /// <summary>Share of the target's current health restored.</summary>
        /// <param name="player">The paladin casting. Null reads as Divinity 0.</param>
        /// <returns>The share, from 0.20 to 0.30.</returns>
        internal static float Share(Player player)
        {
            return 0.20f + (0.10f * DivinitySkill.Level(player) / 100f);
        }

        /// <summary>Healing based on the paladin's own current health.</summary>
        /// <param name="player">The paladin casting.</param>
        /// <returns>The healing amount.</returns>
        internal static float Healing(Player player)
        {
            return Healing(player, player);
        }

        /// <summary>Healing based on the target's current health and the caster's Divinity.</summary>
        /// <param name="player">The paladin casting.</param>
        /// <param name="target">The friendly unit being healed.</param>
        /// <returns>The healing amount.</returns>
        internal static float Healing(Player player, Character target)
        {
            return player != null && target != null ? Mathf.Max(0f, target.GetHealth()) * Share(player) : 0f;
        }

        /// <summary>Heals the target and always floats the green heal number on every nearby client.</summary>
        /// <param name="target">The friendly unit being healed.</param>
        /// <param name="healing">The healing amount.</param>
        internal static void Apply(Character target, float healing)
        {
            if (target == null || healing <= 0f)
            {
                return;
            }

            // Character.Heal reaches the target's owner and shows the number, but only when health actually rose.
            // showText stays true because Dark Arts reads it to tell a spell heal from regeneration.
            bool full = target.GetHealth() >= target.GetMaxHealth();
            target.Heal(healing, true);
            if (full && !Infect.BlocksHeal(target))
            {
                ShowHealingNumber(target, healing);
            }
        }

        /// <summary>Shows a green heal number above a character on every nearby client, without healing again.</summary>
        /// <param name="target">The character that was healed.</param>
        /// <param name="healing">The healing amount to show.</param>
        internal static void ShowHealingNumber(Character target, float healing)
        {
            if (target != null && healing > 0f && DamageText.instance != null && ZRoutedRpc.instance != null)
            {
                DamageText.instance.ShowText(DamageText.TextType.Heal, target.GetTopPoint(), healing, target.IsPlayer());
            }
        }

        /// <summary>The friendly unit under the crosshair, or the caster when there is none.</summary>
        /// <param name="player">The paladin casting.</param>
        /// <param name="range">Normal heal range in meters.</param>
        /// <returns>The player, practice ally, tamed creature, or companion to heal.</returns>
        internal static Character Target(Player player, float range)
        {
            Character looked = SkillCast.LookedCharacter(player, range);
            if (CanHeal(player, looked))
            {
                return looked;
            }

            if (looked != null)
            {
                return player;
            }

            Character hovered = player.GetHoverCreature();
            if (CanHeal(player, hovered) && Vector3.Distance(player.transform.position, hovered.transform.position) <= range + 2.25f)
            {
                return hovered;
            }

            // A little aim help for small creatures and bodies the cast ray slipped past.
            Vector3 eye = player.GetEyePoint();
            Vector3 look = player.GetLookDir().normalized;
            Character best = null;
            float bestAlong = range;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character other = all[i];
                if (!CanHeal(player, other))
                {
                    continue;
                }

                Vector3 to = other.GetCenterPoint() - eye;
                float along = Vector3.Dot(to, look);
                if (along <= 0f || along > bestAlong)
                {
                    continue;
                }

                float off = (to - (look * along)).magnitude;
                if (off <= other.GetRadius() + 0.6f + (along * 0.04f))
                {
                    best = other;
                    bestAlong = along;
                }
            }

            return best != null ? best : player;
        }

        private static bool CanHeal(Player player, Character other)
        {
            if (other == null || other == player || other.IsDead() || other.GetHealth() <= 0f)
            {
                return false;
            }

            Player ally = other as Player;
            if (ally != null)
            {
                return !Rescue.IsDowned(ally) && !GameRefs.IsDummy(ally) && SkillCast.FriendlyTo(player, ally);
            }

            if (GameRefs.IsTrainingDummy(other))
            {
                return false;
            }

            return SkillCast.FriendlyTo(player, other) || other.GetComponent<PetMark>() != null;
        }

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID>(Rpc, OnShow);
        }

        /// <summary>Shows the golden heal glow and plays the vanilla heal sound on the recipient for every client.</summary>
        /// <param name="target">The unit that was healed.</param>
        internal static void Show(Character target)
        {
            if (target == null)
            {
                return;
            }

            try
            {
                Register();
                ZDOID id = target.GetZDOID();
                if (ZRoutedRpc.instance != null && !id.IsNone())
                {
                    ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id);
                    return;
                }

                Draw(target);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not show Lesser Restoration: " + ex.Message);
            }
        }

        private static void OnShow(long sender, ZDOID id)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Character player = go != null ? go.GetComponent<Character>() : null;
            if (player != null)
            {
                Draw(player);
            }
        }

        private static void Draw(Character player)
        {
            if (player == null || player.IsDead())
            {
                return;
            }

            if (ZNet.instance != null && ZNet.instance.IsDedicated())
            {
                return;
            }

            int key = player.GetInstanceID();
            GameObject previous;
            if (active.TryGetValue(key, out previous) && previous != null)
            {
                UnityEngine.Object.Destroy(previous);
            }

            GameObject root = new GameObject("vc-lesser-restoration");
            LesserRestorationGlow glow = root.AddComponent<LesserRestorationGlow>();
            glow.Begin(player);
            active[key] = root;

            Vector3 at = player.transform.position + (Vector3.up * 1.1f);
            WildSounds.GameFor(at, 1f, 0.8f, ClassAudio.IsLocalPlayer(player as Player), "sfx_Potion_health_Start", "sfx_staff_elder_cast");
        }
    }

    /// <summary>A soft golden glow with rising motes on the player healed by Lesser Restoration.</summary>
    internal sealed class LesserRestorationGlow : MonoBehaviour
    {
        private const float Seconds = 1.6f;
        private Character player;
        private Light glow;
        private ParticleSystem core;
        private ParticleSystem motes;
        private float age;
        private float carry;

        internal void Begin(Character owner)
        {
            player = owner;
            transform.position = owner.transform.position + (Vector3.up * 1.05f);

            glow = gameObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.color = new Color(1f, 0.84f, 0.42f);
            glow.range = 4f;
            glow.intensity = 0.6f;
            glow.shadows = LightShadows.None;

            core = StormArt.Particles(transform, "vc-restoration-core", 30, 0f);
            ParticleSystem.MainModule main = core.main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 0.55f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.9f, 1.35f);
            main.startColor = new Color(1f, 0.84f, 0.42f, 0.16f);
            ParticleSystem.EmissionModule emission = core.emission;
            emission.rateOverTime = 12f;
            core.Play(true);

            motes = StormArt.Particles(transform, "vc-restoration-motes", 80, -0.03f);
            Emit(10);
        }

        private void Emit(int count)
        {
            for (int i = 0; i < count; i++)
            {
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float radius = UnityEngine.Random.Range(0.25f, 0.62f);
                Vector3 at = player.transform.position + new Vector3(
                    Mathf.Cos(angle) * radius,
                    UnityEngine.Random.Range(0.15f, 1.6f),
                    Mathf.Sin(angle) * radius);
                Vector3 velocity = new Vector3(0f, UnityEngine.Random.Range(0.45f, 0.95f), 0f);
                Color color = Color.Lerp(new Color(1f, 0.78f, 0.28f, 0.75f), new Color(1f, 0.95f, 0.68f, 0.8f), UnityEngine.Random.value);
                StormArt.Emit(motes, at, velocity, UnityEngine.Random.Range(0.05f, 0.12f), UnityEngine.Random.Range(0.5f, 0.85f), color);
            }
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (player == null || player.IsDead() || age >= Seconds)
            {
                UnityEngine.Object.Destroy(gameObject);
                return;
            }

            transform.position = player.transform.position + (Vector3.up * 1.05f);
            float fadeIn = 0.4f + (0.6f * Mathf.Clamp01(age / 0.2f));
            float fadeOut = Mathf.Clamp01((Seconds - age) / 0.65f);
            glow.intensity = 1.5f * fadeIn * fadeOut;

            if (age < Seconds - 0.6f)
            {
                carry += Time.deltaTime * 28f;
                int count = Mathf.FloorToInt(carry);
                carry -= count;
                Emit(count);
            }
            else if (core != null && core.isEmitting)
            {
                core.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }

    }
}
