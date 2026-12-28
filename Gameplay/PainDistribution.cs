using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Pain Distribution: a necromancer concentration spell that chains one tame or summon to the caster.
    /// While the chain holds, the linked creature takes 50% x level / 80 of the damage the caster would take,
    /// and the caster takes that much less. Only one creature can be linked at a time.
    /// </summary>
    public static class PainDistribution
    {
        internal const string StatusName = "vc_pain";
        internal const float MeterAdd = 5f;
        private const float FullShare = 0.5f;
        private const float FullLevel = 80f;
        private const float BaseCooldown = 20f;

        // Marks the redirected hit so it is not reduced or scaled a second time on its way into the linked creature.
        internal static readonly int HitMark = "vc_pain_hit".GetStableHashCode();

        private sealed class Link
        {
            public long CasterId;
            public Player Caster;
            public Character Target;
            public GameObject Chain;
            public System.Action End;
        }

        private static readonly Dictionary<long, Link> links = new Dictionary<long, Link>();

        /// <summary>
        /// The share of the caster's damage that moves to the linked creature.
        /// </summary>
        /// <param name="player">The necromancer. Null is no share.</param>
        /// <returns>A fraction from 0 to 0.5 at level 80.</returns>
        public static float Share(Player player)
        {
            return player == null ? 0f : FullShare * Mathf.Clamp(Progress.GetLevel(player) / FullLevel, 0f, 1f);
        }

        /// <summary>
        /// Seconds before Pain Distribution can be cast again: 20 x 80 / level.
        /// </summary>
        /// <param name="level">The caster's class level. Values under 1 count as 1.</param>
        /// <returns>The cooldown in seconds.</returns>
        public static float Cooldown(int level)
        {
            return BaseCooldown * FullLevel / Mathf.Max(1, level);
        }

        /// <summary>
        /// The living creature linked to this player, or null when none is.
        /// </summary>
        /// <param name="player">The necromancer who holds the link.</param>
        /// <returns>The linked creature, or null.</returns>
        public static Character Linked(Player player)
        {
            Link link;
            if (player == null || !links.TryGetValue(player.GetPlayerID(), out link))
            {
                return null;
            }

            return link.Target != null && !link.Target.IsDead() ? link.Target : null;
        }

        /// <summary>
        /// True when this creature is a tame or summon the player could link.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <param name="target">The creature looked at.</param>
        /// <returns>True for a living friendly creature that is not a player.</returns>
        public static bool Linkable(Player player, Character target)
        {
            return player != null && target != null && !(target is Player) && !target.IsDead() && SkillCast.FriendlyTo(player, target);
        }

        /// <summary>
        /// Chains the creature under the crosshair to the caster, replacing any earlier link.
        /// </summary>
        /// <param name="player">The necromancer casting Pain Distribution.</param>
        /// <param name="skill">The Pain Distribution skill.</param>
        /// <param name="target">The creature under the crosshair, or null when none is.</param>
        /// <returns>True when the link was made.</returns>
        public static bool Begin(Player player, SkillDef skill, Character target)
        {
            if (player == null || skill == null || FeignBody.Lying(player))
            {
                return false;
            }

            if (!Linkable(player, target))
            {
                EffectVisuals.Say(player, "Look at a tame or summon.");
                return false;
            }

            long id = player.GetPlayerID();
            Link old;
            if (links.TryGetValue(id, out old))
            {
                End(old);
            }

            Link link = new Link();
            link.CasterId = id;
            link.Caster = player;
            link.Target = target;
            link.Chain = TetherVisual.Iron();
            link.End = delegate { Remove(link); };
            links[id] = link;
            Draw(link);
            Statuses.FromSkill(player, StatusName, "violet", 99999f, 1f, skill, false);
            Concentration.Remember(player, StatusName, link.End, MeterAdd);
            NecromancerSounds.Broadcast(NecromancerSounds.KindPainChain, player.transform.position + Vector3.up, 0.82f, 32f);
            EffectVisuals.Flash(target.transform.position, "violet", 3f);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Cancels this necromancer's Pain Distribution link.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <returns>True when a link was cancelled.</returns>
        public static bool Cancel(Player player)
        {
            Link link;
            if (player == null || !links.TryGetValue(player.GetPlayerID(), out link))
            {
                return false;
            }

            End(link);
            EffectVisuals.Say(player, "Pain Distribution ends.");
            return true;
        }

        /// <summary>
        /// Keeps each chain drawn and drops a link whose caster left or whose creature died.
        /// </summary>
        public static void Tick()
        {
            if (links.Count == 0)
            {
                return;
            }

            List<Link> held = new List<Link>(links.Values);
            for (int i = 0; i < held.Count; i++)
            {
                Link link = held[i];
                if (link.Caster == null || link.Caster.IsDead() || link.Target == null || link.Target.IsDead())
                {
                    End(link);
                    continue;
                }

                Draw(link);
            }
        }

        private static void Draw(Link link)
        {
            BloodTether.DrawChain(link.Chain, link.Caster, link.Target);
        }

        private static void End(Link link)
        {
            // After a logout the old player object is gone, but the meter entry is filed under the same id.
            Player who = link.Caster;
            if (who == null && Player.m_localPlayer != null && Player.m_localPlayer.GetPlayerID() == link.CasterId)
            {
                who = Player.m_localPlayer;
            }

            if (who != null)
            {
                Concentration.Release(who, link.End);
            }

            Remove(link);
        }

        private static void Remove(Link link)
        {
            if (link.Chain != null)
            {
                Object.Destroy(link.Chain);
                link.Chain = null;
            }

            Link current;
            if (!links.TryGetValue(link.CasterId, out current) || current != link)
            {
                return;
            }

            links.Remove(link.CasterId);
            if (link.Caster != null)
            {
                Statuses.Clear(link.Caster, StatusName);
            }
        }

        /// <summary>
        /// Moves the linked share of a hit off the necromancer, on the client that owns that player, after armor.
        /// Also undoes the game's enemy damage scaling on the redirected hit, so the creature takes exactly the share.
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.ApplyDamage))]
        private static class Redirect
        {
            private static void Prefix(Character __instance, HitData hit)
            {
                if (__instance == null || hit == null)
                {
                    return;
                }

                Player player = __instance as Player;
                if (player == null)
                {
                    if (hit.m_statusEffectHash == HitMark && Game.instance != null)
                    {
                        float scale = Game.instance.GetDifficultyDamageScaleEnemy(__instance.transform.position) * Game.m_playerDamageRate;
                        if (scale > 0.001f)
                        {
                            hit.ApplyModifier(1f / scale);
                        }
                    }

                    return;
                }

                Character linked = Linked(player);
                if (linked == null || player.IsDead() || player.IsDebugFlying() || player.IsTeleporting() || player.InCutscene() || player.InGodMode())
                {
                    return;
                }

                float total = hit.GetTotalDamage();
                float taken = total * Game.m_localDamgeTakenRate;
                if (taken <= 0.1f)
                {
                    return;
                }

                // The creature can only take what it has left. The rest stays on the necromancer.
                float moved = Mathf.Min(taken * Share(player), linked.GetHealth());
                if (moved <= 0f)
                {
                    return;
                }

                // A hit that would still kill keeps the creature whole, so Sacrificial Rites can spend it.
                if (taken - moved >= player.GetHealth() && SkillMath.Stat(player, "sacrifice") > 0f)
                {
                    return;
                }

                hit.ApplyModifier(1f - (moved / taken));
                Hurt(linked, moved);
            }
        }

        private static void Hurt(Character creature, float amount)
        {
            HitData hit = new HitData();
            hit.m_damage.m_damage = amount;
            hit.m_point = creature.GetCenterPoint();
            hit.m_blockable = false;
            hit.m_dodgeable = false;
            hit.m_staggerMultiplier = 0f;
            hit.m_statusEffectHash = HitMark;
            ZNetView view = GameRefs.View(creature);
            if (view != null && view.IsValid() && view.IsOwner())
            {
                creature.ApplyDamage(hit, true, false);
                return;
            }

            creature.Damage(hit);
        }
    }
}
