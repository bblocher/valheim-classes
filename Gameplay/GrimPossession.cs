using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// A creature reanimated by Grim Possesion. It fights for the caster and loses 1% of its max health each second.
    /// </summary>
    public class GrimShade : MonoBehaviour
    {
        public long OwnerId;
        public float DamageScale = 1f;
    }

    /// <summary>
    /// Grim Possesion: while the concentration spell is up, a creature that dies within 10 m of the caster
    /// is reanimated as a friendly unit and loses 1% of its max health each second.
    /// </summary>
    public static class GrimPossession
    {
        internal const float Range = 10f;
        internal const float MeterAdd = 60f;
        private static readonly HashSet<long> active = new HashSet<long>();
        private static readonly Dictionary<long, ValheimClasses.Catalog.SkillDef> skills = new Dictionary<long, ValheimClasses.Catalog.SkillDef>();
        // Kept on the player's network record so whichever machine owns a dying creature can see it.
        private const string ActiveKey = "vc_grim_on";
        private static readonly Dictionary<long, System.Action> ends = new Dictionary<long, System.Action>();

        /// <summary>
        /// True while this player has Grim Possesion up.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True when Grim Possesion is active.</returns>
        public static bool IsActive(Player player)
        {
            return player != null && active.Contains(player.GetPlayerID());
        }

        /// <summary>
        /// Starts Grim Possesion for this player and adds 40 to the concentration meter.
        /// </summary>
        /// <param name="player">The necromancer who cast Grim Possesion.</param>
        /// <param name="skill">The Grim Possesion skill.</param>
        public static void Begin(Player player, ValheimClasses.Catalog.SkillDef skill)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            if (active.Contains(id))
            {
                EffectVisuals.Say(player, "Grim Possesion.");
                return;
            }

            active.Add(id);
            Publish(player, true);
            skills[id] = skill;
            Statuses.FromSkill(player, "vc_grim", "grim", 99999f, 1f, skill, false);
            System.Action end = delegate
            {
                EndEffect(player, id);
            };
            ends[id] = end;
            Concentration.Remember(player, "vc_grim", end, MeterAdd);
            GrimPossessionVfx.BroadcastBurst(player);
            EffectVisuals.Say(player, "Grim Possesion.");
        }


        /// <summary>
        /// Ends Grim Possesion when it is already active, removes its concentration entry, and starts its cooldown.
        /// </summary>
        /// <param name="player">The necromancer who cast Grim Possesion again while it was up.</param>
        /// <returns>True when Grim Possesion was active and was cancelled.</returns>
        public static bool Cancel(Player player)
        {
            if (!IsActive(player))
            {
                return false;
            }

            long id = player.GetPlayerID();
            System.Action end;
            if (!ends.TryGetValue(id, out end) || end == null || !Concentration.Release(player, end))
            {
                EndEffect(player, id);
            }

            ends.Remove(id);
            EffectVisuals.Say(player, "Grim Possesion ends.");
            return true;
        }

        /// <summary>
        /// Starts the Grim Possesion cooldown if the effect is still marked active after concentration has ended.
        /// </summary>
        /// <param name="player">The local necromancer to check.</param>
        public static void SyncCooldown(Player player)
        {
            if (player == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            if (!active.Contains(id))
            {
                return;
            }

            if (Concentration.Holding(player, "vc_grim"))
            {
                return;
            }

            EndEffect(player, id);
        }

        private static void EndEffect(Player player, long id)
        {
            if (!active.Contains(id))
            {
                return;
            }

            active.Remove(id);
            ends.Remove(id);
            ValheimClasses.Catalog.SkillDef cast;
            skills.TryGetValue(id, out cast);
            skills.Remove(id);
            if (player != null)
            {
                Publish(player, false);
                Statuses.Clear(player, "vc_grim");
            }

            SkillCast.StartGrimCooldown(player, cast);
        }

        /// <summary>
        /// Queues the reanimation of a creature dying near a caster with Grim Possesion up. Runs on the
        /// creature's owner; the death itself, with its effects and loot, carries on untouched.
        /// </summary>
        /// <param name="dead">The creature that is dying.</param>
        public static void OnDeath(Character dead)
        {
            if (dead == null || dead is Player || ZNetScene.instance == null)
            {
                return;
            }

            ZNetView view = GameRefs.View(dead);
            if (view == null || !view.IsValid() || !view.IsOwner() || Possession.IsRisen(view.GetZDO()))
            {
                return;
            }

            if (dead.GetComponent<DyingForRaise>() != null || dead.GetComponent<GrimShade>() != null || dead.IsBoss())
            {
                return;
            }

            // One corpse, one reanimation: the nearest caster gets it.
            Player owner = null;
            float best = Range;
            foreach (Player player in Player.GetAllPlayers())
            {
                if (player == null || player.IsDead() || !Publishes(player))
                {
                    continue;
                }

                float distance = Vector3.Distance(player.transform.position, dead.transform.position);
                if (distance <= best)
                {
                    owner = player;
                    best = distance;
                }
            }

            if (owner == null)
            {
                return;
            }

            float health = Mathf.Max(1f, dead.GetMaxHealth() * NecroFormula.HealthScale(owner));
            Reanimation.Queue(dead, owner, health, health, null);
        }

        private static void Publish(Player player, bool on)
        {
            ZNetView view = GameRefs.View(player);
            if (view != null && view.IsValid() && view.IsOwner())
            {
                view.GetZDO().Set(ActiveKey, on);
            }
        }

        /// <summary>True when this player's synced ZDO reports Grim Possession active.</summary>
        /// <param name="player">The player to inspect.</param>
        /// <returns>True when vc_grim_on is set on the player's ZDO.</returns>
        internal static bool IsPublishedActive(Player player)
        {
            return Publishes(player);
        }

        private static bool Publishes(Player player)
        {
            ZNetView view = GameRefs.View(player);
            return view != null && view.IsValid() && view.GetZDO().GetBool(ActiveKey, false);
        }

        /// <summary>Blood magic level as a share of 100, or 0.5 when it cannot be read.</summary>
        /// <param name="owner">The player to read.</param>
        /// <returns>A value from 0 to 1.</returns>
        internal static float BloodMagic(Player owner)
        {
            if (owner == null || owner.GetSkills() == null)
            {
                return 0.5f;
            }

            float level = owner.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic);
            return Mathf.Clamp01(level / 100f);
        }

    }
}
