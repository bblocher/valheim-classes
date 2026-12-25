using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The wizard's concentration beams: Earthen Grasp, Ray of Frost, Witch Bolt, and Immolation.
    /// Each one damages its foe on cast and every second after, adds 10 concentration, and lasts
    /// until concentration breaks, the foe dies, or the foe gets out of reach.
    /// Each tick grants 0.25 Elemental Magic experience.
    /// </summary>
    public static class ElementalBeam
    {
        private const float MeterAdd = 10f;
        private const float TickSeconds = 1f;
        private const float TickExperience = 0.25f;

        private sealed class Beam
        {
            public Player Caster;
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
            Concentration.Remember(player, status, beam.End, MeterAdd, true);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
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
                    if (beam.Caster == null || !Concentration.Release(beam.Caster, beam.End))
                    {
                        beam.End();
                    }

                    continue;
                }

                Draw(beam);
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
            beam.Caster.RaiseSkill(Skills.SkillType.ElementalMagic, TickExperience);
        }

        private static void Draw(Beam beam)
        {
            beam.Visual.Draw(beam.Caster.transform.position + (Vector3.up * 1.2f), beam.Target.GetCenterPoint());
        }
    }
}
