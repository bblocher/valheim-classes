using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The wizard's concentration beams: Earthen Grasp, Ray of Frost, Witch Bolt, and Immolation.
    /// Each one damages its foe on cast and every second after, holds 50 concentration at the level it is
    /// learned falling to 20 at level 80, and lasts until concentration breaks, the foe dies, or the foe gets out of reach.
    /// Each tick grants 0.25 Elemental Magic experience.
    /// </summary>
    public static class ElementalBeam
    {
        private const float LearnedCost = 50f;
        private const float MasteredCost = 20f;
        private const int MasteredLevel = 80;
        private const float TickSeconds = 1f;
        private const float TickExperience = 0.25f;

        private sealed class Beam
        {
            public Player Caster;
            public long CasterId;
            public Character Target;
            public SkillDef Skill;
            public string Element;
            public float BreakRange;
            public float NextTick;
            public BeamVisual Visual;
            public System.Action End;
        }

        private static readonly List<Beam> beams = new List<Beam>();

        /// <summary>
        /// Concentration one beam holds: 50 at the level it is learned, falling to 20 at level 80.
        /// </summary>
        /// <param name="player">The wizard. Null gives the learned cost.</param>
        /// <param name="skill">The beam's catalog row.</param>
        /// <returns>Concentration points.</returns>
        public static float Cost(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return LearnedCost;
            }

            float along = Mathf.InverseLerp(skill.Level, MasteredLevel, Progress.GetLevel(player));
            return Mathf.Round(Mathf.Lerp(LearnedCost, MasteredCost, along));
        }

        /// <summary>
        /// Starts a concentration beam from the wizard to a foe.
        /// </summary>
        /// <param name="player">The casting wizard.</param>
        /// <param name="skill">The beam's catalog row.</param>
        /// <param name="target">The foe to hold.</param>
        /// <param name="element">Damage element name.</param>
        /// <param name="breakRange">Distance past which the beam snaps.</param>
        /// <returns>True when the beam was started.</returns>
        public static bool Begin(Player player, SkillDef skill, Character target, string element, float breakRange)
        {
            if (player == null || skill == null || target == null || target.IsDead() || FeignBody.Lying(player))
            {
                return false;
            }

            for (int i = 0; i < beams.Count; i++)
            {
                if (beams[i].Caster == player && beams[i].Target == target && beams[i].Skill.Button == skill.Button)
                {
                    EffectVisuals.Say(player, skill.Name + " already holds that foe.");
                    return false;
                }
            }

            Beam beam = new Beam();
            beam.Caster = player;
            beam.CasterId = player.GetPlayerID();
            beam.Target = target;
            beam.Skill = skill;
            beam.Element = element;
            beam.BreakRange = breakRange;
            beam.NextTick = Time.time + TickSeconds;
            beam.Visual = new BeamVisual(element);
            beams.Add(beam);
            Draw(beam);

            string status = "vc_" + skill.Button;
            Statuses.FromSkill(player, status, element, 99999f, 1f, skill, false);
            beam.End = delegate
            {
                beam.Visual.Destroy();
                beams.Remove(beam);
            };
            Strike(beam);
            Concentration.Remember(player, status, beam.End, Cost(player, skill), true);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Cancels this wizard's beam of the same skill on the foe they are looking at.
        /// </summary>
        /// <param name="player">The wizard.</param>
        /// <param name="skill">The beam skill being cast again.</param>
        /// <param name="target">The creature under the crosshair.</param>
        /// <returns>True when that beam was cancelled.</returns>
        public static bool CancelOn(Player player, SkillDef skill, Character target)
        {
            if (player == null || skill == null || target == null)
            {
                return false;
            }

            for (int i = 0; i < beams.Count; i++)
            {
                Beam beam = beams[i];
                if (beam.CasterId != player.GetPlayerID() || beam.Target != target || beam.Skill.Button != skill.Button)
                {
                    continue;
                }

                if (!Concentration.Release(player, beam.End))
                {
                    beam.End();
                }

                EffectVisuals.Say(player, skill.Name + " ends.");
                return true;
            }

            return false;
        }

        /// <summary>
        /// Redraws every beam, breaks the ones that can no longer hold, and deals the damage that is due.
        /// </summary>
        public static void Tick()
        {
            for (int i = beams.Count - 1; i >= 0; i--)
            {
                if (i >= beams.Count)
                {
                    continue;
                }

                Beam beam = beams[i];
                if (Broken(beam) || FeignBody.Lying(beam.Caster))
                {
                    // A dead caster's body is already gone, so the meter is freed through the living player with the same id.
                    Player holder = beam.Caster != null ? beam.Caster : Player.m_localPlayer;
                    if (holder == null || holder.GetPlayerID() != beam.CasterId || !Concentration.Release(holder, beam.End))
                    {
                        beam.End();
                    }

                    continue;
                }

                // Levelling mid-cast lowers the cost right away. A full meter ends this beam too.
                Concentration.SetMeter(beam.Caster, beam.End, Cost(beam.Caster, beam.Skill));
                if (!beams.Contains(beam))
                {
                    continue;
                }

                if (Time.time >= beam.NextTick)
                {
                    beam.NextTick = Mathf.Max(beam.NextTick + TickSeconds, Time.time);
                    Strike(beam);
                }
            }
        }

        private static bool Broken(Beam beam)
        {
            if (beam.Caster == null || beam.Caster.IsDead() || ClassSave.GetClassId(beam.Caster) != beam.Skill.ClassId)
            {
                return true;
            }

            if (beam.Target == null || beam.Target.IsDead() || SkillCast.FriendlyTo(beam.Caster, beam.Target))
            {
                return true;
            }

            return Vector3.Distance(beam.Caster.transform.position, beam.Target.transform.position) > beam.BreakRange;
        }

        private static void Strike(Beam beam)
        {
            // The hit is marked as Elemental Magic so the per-hit training skips it; the tick trains its own smaller amount.
            EffectVisuals.Hit(beam.Target, beam.Caster, beam.Element, SkillCast.BeamDamage(beam.Caster, beam.Skill), false, Skills.SkillType.ElementalMagic);
            if (!GameRefs.IsTrainingDummy(beam.Target))
            {
                beam.Caster.RaiseSkill(Skills.SkillType.ElementalMagic, TickExperience);
            }
        }

        /// <summary>
        /// Finds the foe a wizard is channeling a one-handed concentration beam at.
        /// </summary>
        /// <param name="player">The caster.</param>
        /// <param name="point">The foe's center when a beam is active.</param>
        /// <returns>True when this player has a live beam target.</returns>
        public static bool TryTargetPoint(Player player, out Vector3 point)
        {
            point = Vector3.zero;
            if (player == null)
            {
                return false;
            }

            for (int i = 0; i < beams.Count; i++)
            {
                Beam beam = beams[i];
                if (beam.Caster == player && beam.Target != null && !beam.Target.IsDead())
                {
                    point = beam.Target.GetCenterPoint();
                    return true;
                }
            }

            return false;
        }

        private static Vector3 HandOrigin(Player caster)
        {
            Vector3 fallback = caster.transform.position + (Vector3.up * 1.2f);
            Animator animator = caster.GetComponentInChildren<Animator>();
            if (animator == null)
            {
                return fallback;
            }

            Transform hand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
            if (hand == null)
            {
                return fallback;
            }

            return hand.position;
        }

        /// <summary>
        /// Redraws every active beam from the caster's posed left hand. Call from LateUpdate after ChannelPose.Tick.
        /// </summary>
        public static void DrawAll()
        {
            for (int i = 0; i < beams.Count; i++)
            {
                Beam beam = beams[i];
                if (beam.Caster != null && !beam.Caster.IsDead() && beam.Target != null && !beam.Target.IsDead())
                {
                    Draw(beam);
                }
            }
        }

        private static void Draw(Beam beam)
        {
            beam.Visual.Draw(HandOrigin(beam.Caster), beam.Target.GetCenterPoint());
        }
    }
}
