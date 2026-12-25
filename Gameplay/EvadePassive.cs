using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Rogue Evade, a level 50 passive. An incoming attack that would hit the rogue has a chance
    /// to be dodged with the game's own dodge roll. The chance is 10% at Dodge skill 0 and 25% at Dodge skill 100.
    /// </summary>
    public static class EvadePassive
    {
        private const string Button = "evade";
        private const float StartChance = 0.10f;
        private const float EndChance = 0.25f;
        private static readonly MethodInfo dodgeMethod = AccessTools.Method(typeof(Player), "Dodge", new[] { typeof(Vector3) });
        private static readonly FieldInfo queuedTimer = AccessTools.Field(typeof(Player), "m_queuedDodgeTimer");
        private static readonly FieldInfo queuedDir = AccessTools.Field(typeof(Player), "m_queuedDodgeDir");
        private static readonly FieldInfo dodgeInvincible = AccessTools.Field(typeof(Player), "m_dodgeInvincible");
        private static int decidedFrame = -1;
        private static Player decidedPlayer;
        private static bool decidedResult;

        /// <summary>
        /// Rolls Evade for one incoming hit on the rogue who owns this character, and starts the dodge roll when it procs.
        /// A hit already decided this frame keeps that decision, so the damage call and its RPC agree.
        /// </summary>
        /// <param name="victim">The character being hit.</param>
        /// <param name="hit">The incoming hit.</param>
        /// <returns>True when the hit is evaded and should deal no damage.</returns>
        public static bool TryEvade(Character victim, HitData hit)
        {
            Player player = victim as Player;
            if (player == null || hit == null || player != Player.m_localPlayer)
            {
                return false;
            }

            if (decidedFrame == Time.frameCount && decidedPlayer == player)
            {
                return decidedResult;
            }

            if (!Eligible(player, hit))
            {
                return false;
            }

            float dodge = player.GetSkills() != null ? Mathf.Clamp(player.GetSkills().GetSkillLevel(Skills.SkillType.Dodge), 0f, 100f) : 0f;
            float chance = Mathf.Lerp(StartChance, EndChance, dodge / 100f);
            bool evaded = UnityEngine.Random.value < chance && StartDodge(player, hit);
            decidedFrame = Time.frameCount;
            decidedPlayer = player;
            decidedResult = evaded;
            if (evaded)
            {
                SkillAudit.Detail("evade " + chance.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            }

            return evaded;
        }

        private static bool Eligible(Player player, HitData hit)
        {
            if (ClassSave.GetClassId(player) != "rogue" || Progress.GetLevel(player) < EvadeLevel())
            {
                return false;
            }

            if (hit.GetTotalDamage() <= 0f || !hit.m_dodgeable || !AttackHit(hit.m_hitType))
            {
                return false;
            }

            Character attacker = hit.GetAttacker();
            if (attacker == null || attacker == player)
            {
                return false;
            }

            if (player.IsDead() || player.InDodge() || player.IsDodgeInvincible() || player.IsStaggering() || player.IsEncumbered())
            {
                return false;
            }

            if (!player.IsOnGround() || player.InAttack())
            {
                return false;
            }

            return dodgeMethod != null && queuedTimer != null && queuedDir != null && dodgeInvincible != null;
        }

        private static bool AttackHit(HitData.HitType type)
        {
            return type == HitData.HitType.Undefined
                || type == HitData.HitType.EnemyHit
                || type == HitData.HitType.PlayerHit
                || type == HitData.HitType.Turret
                || type == HitData.HitType.Catapult;
        }

        private static int EvadeLevel()
        {
            foreach (SkillDef skill in SkillCatalog.ForClass("rogue"))
            {
                if (skill.Button == Button && skill.Name == "Evade")
                {
                    return skill.Level;
                }
            }

            return 50;
        }

        /// <summary>
        /// Queues the vanilla dodge away from the hit and runs it now, so the roll starts on this frame.
        /// The vanilla dodge spends its normal stamina and is skipped when the rogue lacks that stamina.
        /// </summary>
        /// <param name="player">The rogue who evades.</param>
        /// <param name="hit">The hit being evaded. Its direction points away from the attacker.</param>
        /// <returns>True when the dodge roll started.</returns>
        private static bool StartDodge(Player player, HitData hit)
        {
            Vector3 dir = hit.m_dir;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f && hit.GetAttacker() != null)
            {
                dir = player.transform.position - hit.GetAttacker().transform.position;
                dir.y = 0f;
            }

            if (dir.sqrMagnitude < 0.001f)
            {
                dir = -player.transform.forward;
            }

            dir.Normalize();
            dodgeMethod.Invoke(player, new object[] { dir });
            if ((float)queuedTimer.GetValue(player) <= 0f)
            {
                return false;
            }

            // UpdateDodge runs the queued dodge on the next physics step and checks stamina there.
            // Run that same step now, then see whether the dodge actually began.
            AccessTools.Method(typeof(Player), "UpdateDodge", new[] { typeof(float) })?.Invoke(player, new object[] { 0f });
            bool started = (bool)dodgeInvincible.GetValue(player) && (float)queuedTimer.GetValue(player) <= 0f;
            if (!started)
            {
                queuedTimer.SetValue(player, 0f);
            }

            return started;
        }

        [HarmonyPatch(typeof(Character), "RPC_Damage")]
        private static class EvadeDamagePatch
        {
            /// <summary>
            /// Drops an evaded hit before the game applies it.
            /// </summary>
            /// <param name="__instance">The character being hit.</param>
            /// <param name="hit">The incoming hit.</param>
            /// <returns>False when Evade dodged the hit.</returns>
            private static bool Prefix(Character __instance, HitData hit)
            {
                return !TryEvade(__instance, hit);
            }
        }
    }
}
