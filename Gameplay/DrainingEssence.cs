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
        private const float MeterAdd = 15f;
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

            if (target == null || target == player || target.IsDead() || SkillCast.FriendlyTo(player, target))
            {
                EffectVisuals.Say(player, "Look at a foe.");
                return false;
            }

            if (Find(player) != null)
            {
                EffectVisuals.Say(player, "Draining Essence already siphons a foe.");
                return false;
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
            Strike(drain);
            Concentration.Remember(player, StatusName, drain.End, MeterAdd, true);
            player.RaiseSkill(Skills.SkillType.BloodMagic, 1f);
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
                while (Time.time >= drain.NextTick)
                {
                    Strike(drain);
                    drain.NextTick += TickSeconds;
                }
            }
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
        private static void Strike(Drain drain)
        {
            if (drain.Caster == null || drain.Target == null || drain.Target.IsDead())
            {
                return;
            }

            float level = Mathf.Max(1, Progress.GetLevel(drain.Caster));
            float blood = 0f;
            if (drain.Caster.GetSkills() != null)
            {
                blood = Mathf.Clamp(drain.Caster.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic), 0f, 100f);
            }

            float damage = BaseDamage * (level / 80f) * (blood / 100f);
            if (damage > 0f)
            {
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

            drain.Caster.AddEitr(level / 80f);
            drain.Caster.RaiseSkill(Skills.SkillType.BloodMagic, 0.25f);
        }
    }

    // A dark green drill: two helix lines twisting from the foe toward the caster, turning so the siphon looks like it flows in.
    internal sealed class DrillVisual : MonoBehaviour
    {
        private const int Points = 48;
        private const float Turns = 5f;
        private readonly LineRenderer[] lines = new LineRenderer[2];
        private Material material;
        private Character from;
        private Player to;

        internal static GameObject Create()
        {
            GameObject go = new GameObject("vc-draining-essence");
            go.AddComponent<DrillVisual>();
            return go;
        }

        internal void Bind(Character source, Player caster)
        {
            from = source;
            to = caster;
        }

        private void Awake()
        {
            Shader shader = Shader.Find("Sprites/Default");
            material = new Material(shader != null ? shader : Shader.Find("Unlit/Color"));
            for (int i = 0; i < lines.Length; i++)
            {
                GameObject child = new GameObject("vc-drill-strand");
                child.transform.SetParent(transform, false);
                LineRenderer line = child.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.positionCount = Points;
                line.material = material;
                line.startColor = new Color(0.05f, 0.32f, 0.08f, 0.95f);
                line.endColor = new Color(0.12f, 0.5f, 0.14f, 0.95f);
                line.startWidth = 0.05f;
                line.endWidth = 0.11f;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.receiveShadows = false;
                lines[i] = line;
            }
        }

        private void OnDestroy()
        {
            if (material != null)
            {
                Destroy(material);
            }
        }

        private void LateUpdate()
        {
            if (from == null || to == null)
            {
                return;
            }

            Vector3 start = from.GetCenterPoint();
            Vector3 end = to.transform.position + (Vector3.up * 1.2f);
            Vector3 axis = end - start;
            float length = axis.magnitude;
            if (length < 0.05f)
            {
                return;
            }

            axis /= length;
            Vector3 side = Vector3.Cross(axis, Vector3.up);
            if (side.sqrMagnitude < 0.001f)
            {
                side = Vector3.Cross(axis, Vector3.right);
            }

            side.Normalize();
            Vector3 up = Vector3.Cross(side, axis).normalized;
            float spin = Time.time * 6f;
            for (int s = 0; s < lines.Length; s++)
            {
                for (int p = 0; p < Points; p++)
                {
                    float t = p / (float)(Points - 1);
                    // The drill is narrow at the foe and widens toward the caster, and the twist travels toward the caster.
                    float radius = Mathf.Lerp(0.06f, 0.32f, t) * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t * 1.15f + 0.05f));
                    float angle = (t * Turns * Mathf.PI * 2f) - spin + (s * Mathf.PI);
                    Vector3 at = Vector3.Lerp(start, end, t) + ((side * Mathf.Cos(angle)) + (up * Mathf.Sin(angle))) * radius;
                    lines[s].SetPosition(p, at);
                }
            }
        }
    }
}
