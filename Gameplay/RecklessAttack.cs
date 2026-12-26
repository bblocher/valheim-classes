using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Berserker Reckless Attack, which replaced Chop on the chop button.
    /// While it is up, every successful hit adds 10% * level/80 attack speed.
    /// It ends when the berserker takes damage or when its time runs out, and the hit that ends it deals 50% more damage.
    /// </summary>
    public static class RecklessAttack
    {
        /// <summary>
        /// Status id of the Reckless Attack row.
        /// </summary>
        public const string Status = "vc_reckless_attack";

        private const string HitRpc = "VC_RecklessHit";

        private static bool registered;

        /// <summary>
        /// True for the berserker Reckless Attack row.
        /// </summary>
        /// <param name="skill">The skill being checked.</param>
        /// <returns>True when the skill is Reckless Attack.</returns>
        public static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "berserker" && skill.Button == "chop";
        }

        /// <summary>
        /// Level share from 0 at level 0 to 1 at level 80, clamped outside that range.
        /// </summary>
        /// <param name="player">The berserker. Null counts as level 0.</param>
        /// <returns>The clamped level divided by 80.</returns>
        public static float Share(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 0;
            return Mathf.Clamp(level, 0, 80) / 80f;
        }

        /// <summary>
        /// How long Reckless Attack lasts: 5 seconds at level 0, 13 seconds at level 80.
        /// </summary>
        /// <param name="player">The berserker.</param>
        /// <returns>The duration in seconds.</returns>
        public static float Duration(Player player)
        {
            return Mathf.Lerp(5f, 13f, Share(player));
        }

        /// <summary>
        /// Reckless Attack cooldown: 60 seconds at level 0, 20 seconds at level 80.
        /// </summary>
        /// <param name="player">The berserker.</param>
        /// <returns>The cooldown in seconds.</returns>
        public static float Cooldown(Player player)
        {
            return Mathf.Lerp(60f, 20f, Share(player));
        }

        /// <summary>
        /// Starts Reckless Attack with no attack speed yet.
        /// </summary>
        /// <param name="player">The berserker using the skill.</param>
        /// <param name="skill">The Reckless Attack row.</param>
        public static void Begin(Player player, SkillDef skill)
        {
            if (player == null)
            {
                return;
            }

            float seconds = Duration(player);
            Statuses.FromSkill(player, Status, "haste", seconds, 1f, skill, true, delegate (ClassStatus status)
            {
                status.AttackSpeedAdd = 0f;
                status.m_ttl = seconds;
            });
            EffectVisuals.Flash(player.transform.position, "haste", 3f);
            EffectVisuals.Say(player, skill.Name + ".");
        }

        /// <summary>
        /// Registers the message that tells a remote berserker about a successful hit.
        /// </summary>
        public static void Register()
        {
            if (registered || ZRoutedRpc.instance == null)
            {
                return;
            }

            ZRoutedRpc.instance.Register<long>(HitRpc, OnHitRpc);
            registered = true;
        }

        /// <summary>
        /// Notes a hit on a creature where that creature's owner applies it, and credits the attacking berserker.
        /// </summary>
        /// <param name="victim">The creature that was hit.</param>
        /// <param name="hit">The hit that was applied.</param>
        /// <param name="healthBefore">The victim's health before the hit.</param>
        public static void NoteHit(Character victim, HitData hit, float healthBefore)
        {
            if (victim == null || hit == null || victim is Player || victim.IsTamed() || ZDOMan.instance == null || hit.m_attacker.IsNone())
            {
                return;
            }

            if (victim.GetHealth() >= healthBefore - 0.01f)
            {
                return;
            }

            ZDO attacker = ZDOMan.instance.GetZDO(hit.m_attacker);
            if (attacker == null)
            {
                return;
            }

            long owner = attacker.GetLong(ZDOVars.s_playerID, 0L);
            if (owner == 0L)
            {
                return;
            }

            Player local = Player.m_localPlayer;
            if (local != null && local.GetPlayerID() == owner)
            {
                AddStack(local);
            }
            else if (ZRoutedRpc.instance != null)
            {
                Register();
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, HitRpc, owner);
            }
        }

        private static void OnHitRpc(long sender, long playerId)
        {
            Player player = Player.m_localPlayer;
            if (player != null && Player.m_localPlayer.GetPlayerID() == playerId)
            {
                AddStack(player);
            }
        }

        /// <summary>
        /// Adds one successful hit's attack speed while Reckless Attack is up: 10% * level/80.
        /// </summary>
        /// <param name="player">The berserker who landed the hit.</param>
        public static void AddStack(Player player)
        {
            ClassStatus status = Statuses.Find(player, Status);
            if (status == null)
            {
                return;
            }

            status.AttackSpeedAdd += 0.10f * Share(player);
        }

        /// <summary>
        /// Ends Reckless Attack when the berserker takes damage. The first such hit deals 50% more damage.
        /// </summary>
        /// <param name="status">The status row that was damaged.</param>
        /// <param name="hit">The incoming hit.</param>
        public static void OnDamaged(ClassStatus status, HitData hit)
        {
            if (status == null || hit == null || status.name != Status || hit.GetTotalDamage() <= 0.01f)
            {
                return;
            }

            hit.ApplyModifier(1.5f);
            status.m_ttl = 0.05f;
        }
    }

    /// <summary>
    /// Counts successful hits where the victim's owner applies them, for Reckless Attack stacks.
    /// </summary>
    [HarmonyPatch(typeof(Character), "RPC_Damage")]
    public static class RecklessAttackHitPatch
    {
        /// <summary>
        /// Records the victim's health before the hit.
        /// </summary>
        /// <param name="__instance">The character being hit.</param>
        /// <param name="__state">Health before the hit.</param>
        public static void Prefix(Character __instance, out float __state)
        {
            __state = __instance != null ? __instance.GetHealth() : 0f;
        }

        /// <summary>
        /// Credits the attacking berserker when the hit took health off.
        /// </summary>
        /// <param name="__instance">The character that was hit.</param>
        /// <param name="hit">The hit that was applied.</param>
        /// <param name="__state">Health before the hit.</param>
        public static void Postfix(Character __instance, HitData hit, float __state)
        {
            RecklessAttack.NoteHit(__instance, hit, __state);
        }
    }
}
