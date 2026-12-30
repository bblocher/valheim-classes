using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Draining Essence: a level 43 necromancer concentration spell that holds 15 concentration.
    /// A dark green drill-shaped line locks onto one foe and siphons it into the caster.
    /// Every second the foe takes 45 x level / 80 x Blood Magic / 100 damage, and the caster heals for that damage
    /// and gains 1 x level / 80 eitr. It lasts until it is cancelled or concentration breaks, and only then does its cooldown start.
    /// </summary>
    public static class DrainingEssence
    {
        internal const string StatusName = "vc_drain";
        internal const float MeterAdd = 15f;
        private const float TickSeconds = 1f;
        private const float BaseDamage = 45f;

        private sealed class Drain
        {
            public long CasterId;
            public Player Caster;
            public Character Target;
            public SkillDef Skill;
            public float NextTick;
            public GameObject Visual;
            public System.Action End;
        }

        private static readonly List<Drain> drains = new List<Drain>();

        /// <summary>
        /// The foe this necromancer is siphoning, or null when Draining Essence is not up.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <returns>The siphoned foe, or null.</returns>
        public static Character Target(Player player)
        {
            Drain drain = Find(player);
            return drain != null ? drain.Target : null;
        }

        /// <summary>
        /// Starts Draining Essence on the foe the necromancer is looking at.
        /// </summary>
        /// <param name="player">The necromancer casting Draining Essence.</param>
        /// <param name="skill">The Draining Essence skill.</param>
        /// <param name="target">The creature under the crosshair, or null when none is.</param>
        /// <returns>True when the siphon started.</returns>
        public static bool Begin(Player player, SkillDef skill, Character target)
        {
            if (player == null || skill == null || FeignBody.Lying(player))
            {
                return false;
            }

            if (Find(player) != null)
            {
                EffectVisuals.Say(player, "Draining Essence already siphons a foe.");
                return false;
            }

            if (target == null || target == player || target.IsDead() || SkillCast.FriendlyTo(player, target))
            {
                ShowMissPreview(player, skill);
                NecromancerSounds.Broadcast(NecromancerSounds.KindDrainCast, player.GetEyePoint(), 0.78f, 30f);
                SkillCast.StartDrainCooldown(player, skill);
                return true;
            }

            Drain drain = new Drain();
            drain.CasterId = player.GetPlayerID();
            drain.Caster = player;
            drain.Target = target;
            drain.Skill = skill;
            drain.NextTick = Time.time + TickSeconds;
            drain.Visual = DrillVisual.Create();
            drains.Add(drain);
            Bind(drain);
            ColorForAim(drain);
            Statuses.FromSkill(player, StatusName, "poison", 99999f, 1f, skill, false);
            drain.End = delegate
            {
                if (drain.Visual != null)
                {
                    Object.Destroy(drain.Visual);
                    drain.Visual = null;
                }

                drains.Remove(drain);
                if (drain.Caster != null)
                {
                    Statuses.Clear(drain.Caster, StatusName);
                }

                SkillCast.StartDrainCooldown(drain.Caster, drain.Skill);
            };
            NecromancerSounds.Broadcast(NecromancerSounds.KindDrainCast, player.GetEyePoint(), 0.78f, 30f);
            Strike(drain);
            Concentration.Remember(player, StatusName, drain.End, MeterAdd, true);
            if (!GameRefs.IsTrainingDummy(target))
            {
                player.RaiseSkill(Skills.SkillType.BloodMagic, 1f);
            }
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Cancels this necromancer's Draining Essence, which starts its cooldown.
        /// </summary>
        /// <param name="player">The necromancer.</param>
        /// <returns>True when a siphon was cancelled.</returns>
        public static bool Cancel(Player player)
        {
            Drain drain = Find(player);
            if (drain == null)
            {
                return false;
            }

            if (!Concentration.Release(player, drain.End))
            {
                drain.End();
            }

            EffectVisuals.Say(player, "Draining Essence ends.");
            return true;
        }

        /// <summary>
        /// Keeps each drill drawn, siphons once a second, and ends a siphon whose foe died or moved out of reach.
        /// </summary>
        public static void Tick()
        {
            for (int i = drains.Count - 1; i >= 0; i--)
            {
                if (i >= drains.Count)
                {
                    continue;
                }

                Drain drain = drains[i];
                bool lost = drain.Caster == null || drain.Caster.IsDead() || drain.Target == null || drain.Target.IsDead()
                    || FeignBody.Lying(drain.Caster)
                    || Vector3.Distance(drain.Caster.transform.position, drain.Target.transform.position) > SkillCast.DrainReach(drain.Caster, drain.Skill) + 4f;
                if (lost)
                {
                    Player holder = drain.Caster != null ? drain.Caster : Player.m_localPlayer;
                    if (holder == null || holder.GetPlayerID() != drain.CasterId || !Concentration.Release(holder, drain.End))
                    {
                        drain.End();
                    }

                    continue;
                }

                Bind(drain);
                ColorForAim(drain);
                while (Time.time >= drain.NextTick)
                {
                    Strike(drain);
                    drain.NextTick += TickSeconds;
                }
            }
        }


        private static GameObject missPreview;

        // A failed cast still shows the beam, in red, along the direction the necromancer is looking.
        private static void ShowMissPreview(Player player, SkillDef skill)
        {
            if (player == null || player != Player.m_localPlayer)
            {
                return;
            }

            if (missPreview != null)
            {
                Object.Destroy(missPreview);
            }

            missPreview = DrillVisual.Create();
            DrillVisual visual = missPreview.GetComponent<DrillVisual>();
            float reach = Mathf.Clamp(SkillCast.DrainReach(player, skill), 4f, 18f);
            Vector3 end = player.GetEyePoint() + (player.GetLookDir().normalized * reach);
            visual.BindPreview(player, end, 0.9f);
            visual.SetRed(true);
        }

        // While siphoning, the beam is a darker dirty green only while the caster is aiming at an enemy.
        private static void ColorForAim(Drain drain)
        {
            DrillVisual visual = drain.Visual != null ? drain.Visual.GetComponent<DrillVisual>() : null;
            if (visual == null || drain.Caster == null)
            {
                return;
            }

            float reach = SkillCast.DrainReach(drain.Caster, drain.Skill) + 4f;
            Character looked = SkillCast.LookedCharacter(drain.Caster, reach);
            bool aimingAtEnemy = looked != null && looked != drain.Caster && !looked.IsDead() && !SkillCast.FriendlyTo(drain.Caster, looked);
            visual.SetRed(!aimingAtEnemy);
        }

        private static Drain Find(Player player)
        {
            if (player == null)
            {
                return null;
            }

            long id = player.GetPlayerID();
            for (int i = 0; i < drains.Count; i++)
            {
                if (drains[i].CasterId == id)
                {
                    return drains[i];
                }
            }

            return null;
        }

        private static void Bind(Drain drain)
        {
            DrillVisual visual = drain.Visual != null ? drain.Visual.GetComponent<DrillVisual>() : null;
            if (visual != null)
            {
                visual.Bind(drain.Target, drain.Caster);
            }
        }

        // One second of siphoning: damage the foe, heal the caster for that damage, and give the caster eitr.
        /// <summary>Damage one tick deals: 45 x level / 80 x Blood Magic / 100.</summary>
        /// <param name="caster">The Necromancer.</param>
        /// <returns>Damage before resistances.</returns>
        internal static float TickDamage(Player caster)
        {
            float blood = 0f;
            if (caster.GetSkills() != null)
            {
                blood = Mathf.Clamp(caster.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic), 0f, 100f);
            }

            return BaseDamage * (Mathf.Max(1, Progress.GetLevel(caster)) / 80f) * (blood / 100f);
        }

        /// <summary>Eitr one tick gives back.</summary>
        /// <param name="caster">The Necromancer.</param>
        /// <returns>Level / 80.</returns>
        internal static float TickEitr(Player caster)
        {
            return Mathf.Max(1, Progress.GetLevel(caster)) / 80f;
        }

        private static void Strike(Drain drain)
        {
            if (drain.Caster == null || drain.Target == null || drain.Target.IsDead())
            {
                return;
            }

            float damage = TickDamage(drain.Caster);
            if (damage > 0f)
            {
                NecromancerSounds.Broadcast(NecromancerSounds.KindDrainTick, drain.Target.GetCenterPoint(), 0.52f, 26f);
                EffectVisuals.Hit(drain.Target, drain.Caster, "poison", damage, false, Skills.SkillType.BloodMagic);
                DarkArts.BeginOwn();
                try
                {
                    drain.Caster.Heal(damage, false);
                }
                finally
                {
                    DarkArts.EndOwn();
                }
            }

            drain.Caster.AddEitr(TickEitr(drain.Caster));
            if (!GameRefs.IsTrainingDummy(drain.Target))
            {
                drain.Caster.RaiseSkill(Skills.SkillType.BloodMagic, 0.25f);
            }
        }
    }
}
