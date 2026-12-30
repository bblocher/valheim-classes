using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Intercepts lethal player damage to run death-save passives or enter the downed ragdoll state,
    /// and drives Cleric and Paladin Resurrection channels.
    /// </summary>
    public static class Rescue
    {
        private static readonly MethodInfo CheckDeathMethod = AccessTools.Method(typeof(Character), "CheckDeath");
        private static long channelCaster;
        private static long channelTarget;
        private static string channelName = string.Empty;
        private static float channelStart;
        private static float channelEnd;
        private static float channelHeal;
        private static bool channelCleric;
        private static float channelRestore;
        private static float channelRange = 5f;
        private static bool allowDeath;
        private static Player channelPractice;
        private static bool channelIsPractice;

        /// <summary>
        /// True while an intentional Give In death is bypassing interception.
        /// </summary>
        public static bool AllowDeath
        {
            get { return allowDeath; }
        }

        /// <summary>
        /// True when this player is currently downed and awaiting revival.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True while the player is downed.</returns>
        public static bool IsDowned(Player player)
        {
            return DownedBody.IsDowned(player);
        }

        /// <summary>
        /// Returns true when this death should be skipped (saved by a passive or held in the downed ragdoll state).
        /// </summary>
        /// <param name="player">The player who took lethal damage.</param>
        /// <returns>True when vanilla death should not run.</returns>
        public static bool TryIntercept(Player player)
        {
            if (player == null || allowDeath)
            {
                return false;
            }

            // A player who logged back in downed keeps that state; no death save may clear it before it is restored.
            if (DownedBody.IsDowned(player) || DownedBody.AwaitingRestore(player))
            {
                DownedBody.ClearDeadFlag(player);
                player.SetHealth(1f);
                return true;
            }

            if (TrySacrifice(player))
            {
                DownedBody.ClearDeadFlag(player);
                Concentration.FinishRitesBreak(player);
                return true;
            }

            if (TryCheat(player))
            {
                DownedBody.ClearDeadFlag(player);
                Concentration.FinishRitesBreak(player);
                return true;
            }

            if (player == Player.m_localPlayer && DownedBody.Begin(player))
            {
                return true;
            }

            // A practice ally goes down like a real player. Vanilla Player.OnDeath would change the
            // local player's death statistics and request a respawn.
            if (PracticeAllyBehavior.IsAlly(player) && Player.m_localPlayer != null)
            {
                if (DownedBody.BeginPractice(player, Player.m_localPlayer))
                {
                    DownedBody.ClearDeadFlag(player);
                    return true;
                }

                // No ragdoll could be made. Remove only the practice ally.
                if (ZNetScene.instance != null)
                {
                    ZNetScene.instance.Destroy(player.gameObject);
                }
                else
                {
                    UnityEngine.Object.Destroy(player.gameObject);
                }

                return true;
            }

            return false;
        }

        /// <summary>
        /// Forces a real vanilla Valheim death and respawn for a player who chose to Give In.
        /// </summary>
        /// <param name="player">The local player who is giving in.</param>
        public static void TriggerRealDeath(Player player)
        {
            if (player == null)
            {
                return;
            }

            DownedBody.ClearDeadFlag(player);
            // Player.OnDeath reads the last hit, which a freshly spawned player does not have.
            if (GameRefs.LastHit(player) == null)
            {
                GameRefs.SetLastHit(player, new HitData());
            }

            allowDeath = true;
            try
            {
                player.SetHealth(0f);
                if (CheckDeathMethod != null)
                {
                    CheckDeathMethod.Invoke(player, null);
                }
                else
                {
                    player.OnDeath();
                }
            }
            finally
            {
                allowDeath = false;
            }
        }

        /// <summary>
        /// Starts a Cleric or Paladin Resurrection channel on the nearest downed ally within 5 meters.
        /// </summary>
        /// <param name="caster">The player casting Resurrection.</param>
        /// <param name="skill">The Resurrection skill definition.</param>
        /// <returns>True when a downed ally was found and the channel started.</returns>
        public static bool BeginRaise(Player caster, SkillDef skill)
        {
            channelRestore = ReviveSkills.RestoreFor(skill);
            channelRange = skill != null && skill.Button == "revive" ? 3.5f : 5f;
            Player target = NearestDowned(caster, channelRange);
            if (target == null)
            {
                EffectVisuals.Say(caster, "No fallen ally here.");
                return false;
            }

            channelCaster = caster.GetPlayerID();
            channelTarget = target.GetPlayerID();
            channelIsPractice = DownedBody.IsPracticeDowned(target);
            channelPractice = channelIsPractice ? target : null;
            channelName = skill != null && !string.IsNullOrEmpty(skill.Name) ? skill.Name : "Resurrection";
            channelStart = Time.time;
            channelEnd = channelStart + Mathf.Max(1f, skill.B);
            channelCleric = skill.ClassId == "cleric" && ClassSave.GetClassId(caster) == "cleric";
            channelHeal = channelCleric ? DivinitySkill.ClericReviveFraction(caster, skill.A) : skill.A;
            EffectVisuals.Say(caster, "Raising " + target.GetPlayerName() + ".");
            return true;
        }

        /// <summary>
        /// The resurrection channel still running for this player, for the cast bar.
        /// </summary>
        /// <param name="player">The player who started the raise. Null is nobody.</param>
        /// <param name="name">The skill name printed on the bar.</param>
        /// <param name="fraction">How far the channel has come, from 0 at the start to 1 at the end.</param>
        /// <param name="left">Seconds still left.</param>
        /// <returns>False when that player is not raising anyone.</returns>
        public static bool Channel(Player player, out string name, out float fraction, out float left)
        {
            name = string.Empty;
            fraction = 0f;
            left = 0f;
            if (player == null || channelEnd <= Time.time || player.GetPlayerID() != channelCaster)
            {
                return false;
            }

            float span = channelEnd - channelStart;
            left = Mathf.Max(0f, channelEnd - Time.time);
            fraction = span <= 0.05f ? 1f : Mathf.Clamp01(1f - (left / span));
            name = string.IsNullOrEmpty(channelName) ? "Resurrection" : channelName;
            return true;
        }

        /// <summary>
        /// Completes an active Resurrection channel when its timer finishes.
        /// </summary>
        public static void Tick()
        {
            if (channelEnd > 0f && Time.time >= channelEnd)
            {
                FinishChannel();
            }
        }

        /// <summary>
        /// Clears the once-per-rest Divine Intervention save marker on the player.
        /// </summary>
        /// <param name="player">The player resting.</param>
        public static void ClearCheat(Player player)
        {
            if (player == null || player.m_customData == null)
            {
                return;
            }

            player.m_customData.Remove("ValheimClasses.CheatDeath");
            SaveSync.Write(player, "ValheimClasses.CheatDeath", "0");
        }

        private static void FinishChannel()
        {
            long casterId = channelCaster;
            channelEnd = 0f;
            channelCaster = 0L;
            bool isPractice = channelIsPractice;
            Player practiceTarget = channelPractice;
            channelIsPractice = false;
            channelPractice = null;
            Player target = isPractice ? practiceTarget : Find(channelTarget);
            if (target == null || !DownedBody.IsDowned(target))
            {
                return;
            }

            Player caster = Find(casterId);
            string casterName = caster != null ? caster.GetPlayerName() : "an ally";
            if (isPractice)
            {
                if (caster == null || caster.IsDead() || DownedBody.IsDowned(caster))
                {
                    return;
                }

                DownedBody.RevivePractice(target, casterName, channelHeal, channelRestore);
            }
            else
            {
                DownedBody.RequestRevive(target.GetPlayerID(), casterName, channelHeal, channelRestore);
            }
            if (channelCleric && caster != null)
            {
                DivinitySkill.NoteClericCast(caster);
            }

            channelCleric = false;
            EffectVisuals.Flash(DownedBody.BodyPosition(target), "gold", 6f);
        }

        private static bool TrySacrifice(Player player)
        {
            if (SkillMath.Stat(player, "sacrifice") <= 0f)
            {
                return false;
            }

            float leftover;
            if (!BloodTether.SacrificeLowest(player, out leftover))
            {
                return false;
            }

            float heal = Mathf.Min(leftover, player.GetMaxHealth() * 0.75f);
            player.SetHealth(Mathf.Max(1f, heal));
            EffectVisuals.Flash(player.transform.position, "blood", 5f);
            EffectVisuals.Say(player, "Sacrificial Rites.");
            return true;
        }

        private static bool TryCheat(Player player)
        {
            if (SkillMath.Stat(player, "cheatDeath") <= 0f)
            {
                return false;
            }

            if (SaveSync.Read(player, "ValheimClasses.CheatDeath") == "1")
            {
                return false;
            }

            SaveSync.Write(player, "ValheimClasses.CheatDeath", "1");
            player.SetHealth(1f);
            DivineInterventionEffect.StartOn(player);
            EffectVisuals.Say(player, "Divine Intervention.");
            EffectVisuals.Flash(player.transform.position, "gold", 7f);
            return true;
        }

        private static Player NearestDowned(Player caster, float range)
        {
            Player best = null;
            float bestDist = range;
            if (caster == null || GameRefs.Players == null)
            {
                return null;
            }

            Player practiceTarget = DownedBody.PracticeDowned();
            if (practiceTarget != null && practiceTarget != caster)
            {
                float practiceDist = Vector3.Distance(caster.transform.position, DownedBody.BodyPosition(practiceTarget));
                if (practiceDist < bestDist)
                {
                    best = practiceTarget;
                    bestDist = practiceDist;
                }
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || other == caster || !IsDowned(other))
                {
                    continue;
                }

                float dist = Vector3.Distance(caster.transform.position, DownedBody.BodyPosition(other));
                if (dist < bestDist)
                {
                    best = other;
                    bestDist = dist;
                }
            }

            return best;
        }

        private static Player Find(long id)
        {
            if (GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player != null && player.GetPlayerID() == id)
                {
                    return player;
                }
            }

            return null;
        }
    }
}
