using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Blood Tether: a necromancer concentration spell that spends a share of the caster's max health
    /// to heal one friendly creature for a share of that creature's max health, rising linearly from 1% at class level 0 to 2% at class level 80.
    /// While the stack stays concentrated, that health cost and that heal activate again every second.
    /// Each cast adds 10 concentration, and one caster can tether several creatures at once.
    /// Casting it again on a tethered creature removes that tether and its concentration. Otherwise tethers last until concentration breaks.
    /// Blood magic lowers the health cost linearly from 1% to 0.25% at skill level 100, and each cast grants blood magic experience.
    /// Every later tick of every stack grants 0.25 more to the caster.
    /// Streams of blood flow from the caster into the target while the stack lasts.
    /// </summary>
    public static class BloodTether
    {
        internal const float MeterAdd = 10f;
        private const float TickSeconds = 1f;
        private const float StartCost = 0.01f;
        private const float MaxSkillCost = 0.0025f;
        private const float HealShareStart = 0.01f;
        private const float HealShareGain = 0.01f;
        private const float FullLevel = 80f;
        private const float TickExperience = 0.25f;
        internal const string StatusName = "vc_tether";

        private sealed class Stack
        {
            public long CasterId;
            public Player Caster;
            public Character Target;
            public float NextTick;
            public GameObject Chain;
            public System.Action End;
        }

        private static readonly List<Stack> stacks = new List<Stack>();

        /// <summary>
        /// Casts Blood Tether on the friendly creature the necromancer is looking at.
        /// </summary>
        /// <param name="player">The necromancer casting Blood Tether.</param>
        /// <param name="skill">The Blood Tether skill.</param>
        /// <param name="target">The creature under the crosshair, or null when none is.</param>
        /// <returns>True when the tether was applied.</returns>
        public static bool Begin(Player player, ValheimClasses.Catalog.SkillDef skill, Character target)
        {
            if (player == null || skill == null || FeignBody.Lying(player))
            {
                return false;
            }

            if (target == null || target == player || target.IsDead() || !SkillCast.FriendlyTo(player, target))
            {
                EffectVisuals.Say(player, "Look at a friendly creature.");
                return false;
            }

            float cost = player.GetMaxHealth() * CostShare(player, target);
            if (player.GetHealth() <= cost)
            {
                EffectVisuals.Say(player, "Not enough health.");
                return false;
            }

            player.SetHealth(player.GetHealth() - cost);
            if (!GameRefs.IsTrainingDummy(target))
            {
                player.RaiseSkill(Skills.SkillType.BloodMagic, 1f);
            }

            Stack stack = new Stack();
            stack.CasterId = player.GetPlayerID();
            stack.Caster = player;
            stack.Target = target;
            stack.NextTick = Time.time + TickSeconds;
            stack.Chain = TetherVisual.Blood();
            stacks.Add(stack);
            DrawChain(stack);
            HealTarget(stack);

            Statuses.FromSkill(player, StatusName, "blood", 99999f, 1f, skill, false);
            stack.End = delegate
            {
                ClearChain(stack);
                stacks.Remove(stack);
                if (!AnyStack(stack.CasterId) && player != null)
                {
                    Statuses.Clear(player, StatusName);
                }
            };
            Concentration.Remember(player, StatusName, stack.End, MeterAdd, true);
            NecromancerSounds.Broadcast(NecromancerSounds.KindBloodTetherCreate, player.transform.position + Vector3.up, 0.90f, 34f);
            EffectVisuals.Flash(target.transform.position, "heal", 3f);
            EffectVisuals.Say(player, "Blood Tether.");
            return true;
        }


        /// <summary>
        /// Ends this caster's Blood Tether on one creature and releases the concentration it held.
        /// </summary>
        /// <param name="player">The necromancer recasting Blood Tether.</param>
        /// <param name="target">The creature under the crosshair, or null when none is.</param>
        /// <returns>True when that creature was tethered and no longer is.</returns>
        public static bool CancelOn(Player player, Character target)
        {
            if (player == null || target == null)
            {
                return false;
            }

            long id = player.GetPlayerID();
            bool cancelled = false;
            for (int i = stacks.Count - 1; i >= 0; i--)
            {
                Stack stack = stacks[i];
                if (stack == null || stack.CasterId != id || stack.Target != target)
                {
                    continue;
                }

                if (stack.End == null || !Concentration.Release(player, stack.End))
                {
                    ClearChain(stack);
                    stacks.RemoveAt(i);
                    if (!AnyStack(id))
                    {
                        Statuses.Clear(player, StatusName);
                    }
                }

                cancelled = true;
            }

            if (cancelled)
            {
                EffectVisuals.Say(player, "Blood Tether ends.");
            }

            return cancelled;
        }

        /// <summary>
        /// Sacrifices the living non-player creature this caster has tethered with Blood Tether or linked with Pain Distribution, whichever has the lowest current health as a percentage of its max health.
        /// </summary>
        /// <param name="player">The necromancer whose Blood Tether stacks are searched.</param>
        /// <param name="leftover">The sacrificed creature's remaining health.</param>
        /// <returns>True when a tethered creature was sacrificed.</returns>
        public static bool SacrificeLowest(Player player, out float leftover)
        {
            leftover = 0f;
            if (player == null)
            {
                return false;
            }

            long id = player.GetPlayerID();
            Character chosen = null;
            float best = 2f;
            for (int i = 0; i < stacks.Count; i++)
            {
                Stack stack = stacks[i];
                if (stack == null || stack.CasterId != id || stack.Target == null || stack.Target is Player || stack.Target.IsDead())
                {
                    continue;
                }

                float max = Mathf.Max(1f, stack.Target.GetMaxHealth());
                float ratio = Mathf.Clamp(stack.Target.GetHealth(), 0f, max) / max;
                if (chosen == null || ratio < best)
                {
                    chosen = stack.Target;
                    best = ratio;
                }
            }

            Character linked = PainDistribution.Linked(player);
            if (linked != null)
            {
                float max = Mathf.Max(1f, linked.GetMaxHealth());
                if (chosen == null || Mathf.Clamp(linked.GetHealth(), 0f, max) / max < best)
                {
                    chosen = linked;
                }
            }

            if (chosen == null)
            {
                return false;
            }

            leftover = Mathf.Max(0f, chosen.GetHealth());
            HitData hit = new HitData();
            hit.m_damage.m_damage = Mathf.Max(leftover + 1f, chosen.GetMaxHealth() + 1f);
            hit.m_point = chosen.transform.position;
            chosen.Damage(hit);
            if (!chosen.IsDead() && chosen.GetHealth() > 0f)
            {
                chosen.SetHealth(0f);
            }

            return true;
        }

        /// <summary>
        /// Heals each concentrated Blood Tether target for a share of its max health (1% at class level 0, up to 2% at class level 80) every second, and keeps the bloody chain between caster and target.
        /// </summary>
        public static void Tick()
        {
            for (int i = stacks.Count - 1; i >= 0; i--)
            {
                Stack stack = stacks[i];
                if (FeignBody.Lying(stack.Caster))
                {
                    Player lying = stack.Caster;
                    System.Action lyingEnd = stack.End;
                    if (lying == null || lyingEnd == null || !Concentration.Release(lying, lyingEnd))
                    {
                        ClearChain(stack);
                        stacks.Remove(stack);
                    }

                    continue;
                }

                DrawChain(stack);
                if (SummonGone(stack))
                {
                    Player caster = stack.Caster;
                    System.Action end = stack.End;
                    if (caster == null || end == null || !Concentration.Release(caster, end))
                    {
                        ClearChain(stack);
                        stacks.Remove(stack);
                    }

                    continue;
                }

                if (stack.Target == null || stack.Target.IsDead())
                {
                    continue;
                }

                while (Time.time >= stack.NextTick)
                {
                    if (!PayTick(stack))
                    {
                        // Out of health to spend: with Sacrificial Rites the tether holds, without healing, until it can.
                        if (stack.Caster != null && !stack.Caster.IsDead() && SkillMath.Stat(stack.Caster, "sacrifice") > 0f)
                        {
                            stack.NextTick += TickSeconds;
                            continue;
                        }

                        Player caster = stack.Caster;
                        System.Action end = stack.End;
                        if (caster == null || end == null || !Concentration.Release(caster, end))
                        {
                            ClearChain(stack);
                            stacks.Remove(stack);
                        }

                        break;
                    }

                    HealTarget(stack);
                    if (!GameRefs.IsTrainingDummy(stack.Target))
                    {
                        stack.Caster.RaiseSkill(Skills.SkillType.BloodMagic, TickExperience);
                    }
                    stack.NextTick += TickSeconds;
                }
            }
        }


        private static bool PayTick(Stack stack)
        {
            if (stack == null || stack.Caster == null || stack.Caster.IsDead())
            {
                return false;
            }

            float cost = stack.Caster.GetMaxHealth() * CostShare(stack.Caster, stack.Target);
            if (stack.Caster.GetHealth() <= cost)
            {
                return false;
            }

            stack.Caster.SetHealth(stack.Caster.GetHealth() - cost);
            return true;
        }

        private static void HealTarget(Stack stack)
        {
            if (stack == null || stack.Target == null || stack.Target.IsDead())
            {
                return;
            }

            // Show the green heal number, the same way other heals do through Character.Heal.
            stack.Target.Heal(stack.Target.GetMaxHealth() * HealShare(stack.Caster), true);
        }

        private static void DrawChain(Stack stack)
        {
            if (stack != null)
            {
                DrawChain(stack.Chain, stack.Caster, stack.Target);
            }
        }

        /// <summary>True when any of this Necromancer's Blood Tether stacks is on their Big Bones.</summary>
        /// <param name="player">The Necromancer.</param>
        /// <returns>True when Big Bones is tethered by this caster.</returns>
        internal static bool OnBigBones(Player player)
        {
            if (player == null)
            {
                return false;
            }

            long id = player.GetPlayerID();
            for (int i = 0; i < stacks.Count; i++)
            {
                Stack stack = stacks[i];
                if (stack != null && stack.CasterId == id && BigBones.Is(stack.Target))
                {
                    return true;
                }
            }

            return false;
        }

        internal static void DrawChain(GameObject chain, Player caster, Character target)
        {
            TetherVisual visual = chain != null ? chain.GetComponent<TetherVisual>() : null;
            if (visual != null)
            {
                visual.Bind(caster, target);
            }
        }

        private static void ClearChain(Stack stack)
        {
            if (stack != null && stack.Chain != null)
            {
                Object.Destroy(stack.Chain);
                stack.Chain = null;
            }
        }

        /// <summary>Share of the target's max health each Blood Tether tick heals, rising linearly with the caster's Necromancer level.</summary>
        /// <param name="player">The caster.</param>
        /// <returns>0.01 at class level 0, up to 0.02 at class level 80.</returns>
        internal static float HealShare(Player player)
        {
            float level = player != null ? Progress.GetLevel(player) : 0f;
            return HealShareStart + (HealShareGain * Mathf.Clamp01(level / FullLevel));
        }

        /// <summary>Share of the caster's max health each tick costs.</summary>
        /// <param name="player">The caster.</param>
        /// <returns>0.01, down to 0.0025 at Blood Magic 100.</returns>

        internal static float CostShare(Player player)
        {
            float level = 0f;
            if (player.GetSkills() != null)
            {
                level = player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic);
            }

            level = Mathf.Clamp(level, 0f, 100f);
            return StartCost + ((MaxSkillCost - StartCost) * (level / 100f));
        }

        /// <summary>Share of the caster's max health one Blood Tether payment costs for one tethered creature.</summary>
        /// <param name="player">The caster.</param>
        /// <param name="target">The tethered creature whose max health is compared with Blood Magic times 10.</param>
        /// <returns>0.01 when the creature's max health equals Blood Magic times 10, plus 0.001 for every 10 max health above that, or minus 0.0005 for every 10 max health below it, floored at 0.</returns>
        internal static float CostShare(Player player, Character target)
        {
            float bloodMagic = 0f;
            if (player != null && player.GetSkills() != null)
            {
                bloodMagic = player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic);
            }

            bloodMagic = Mathf.Clamp(bloodMagic, 0f, 100f);
            float cap = bloodMagic * 10f;
            float targetMaxHp = target != null ? target.GetMaxHealth() : cap;
            if (targetMaxHp > cap)
            {
                return 0.01f + ((targetMaxHp - cap) / 10f) * 0.001f;
            }

            if (targetMaxHp < cap)
            {
                return Mathf.Max(0f, 0.01f - ((cap - targetMaxHp) / 10f) * 0.0005f);
            }

            return 0.01f;
        }

        private static bool AnyStack(long casterId)
        {
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].CasterId == casterId)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool SummonGone(Stack stack)
        {
            if (stack == null)
            {
                return false;
            }

            if (stack.Target == null)
            {
                return true;
            }

            if (stack.Target is Player)
            {
                return false;
            }

            return stack.Target.IsDead();
        }

    }
}
