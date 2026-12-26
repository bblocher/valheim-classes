using System.Collections.Generic;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Blood Tether: a necromancer concentration spell that spends a share of the caster's max health
    /// to heal one friendly creature for 1% of that creature's max health.
    /// While the stack stays concentrated, that health cost and that heal activate again every second.
    /// Each cast adds 10 concentration and stacks with earlier casts. Stacks last until concentration breaks.
    /// Blood magic lowers the health cost linearly from 1% to 0.25% at skill level 100, and each cast grants blood magic experience.
    /// Every later tick of every stack grants 0.25 more to the caster.
    /// A relatively transparent bloody chain runs from the caster to the target while the stack lasts.
    /// </summary>
    public static class BloodTether
    {
        private const float MeterAdd = 10f;
        private const float TickSeconds = 1f;
        private const float StartCost = 0.01f;
        private const float MaxSkillCost = 0.0025f;
        private const float HealShare = 0.01f;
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

            float cost = player.GetMaxHealth() * CostShare(player);
            if (player.GetHealth() <= cost)
            {
                EffectVisuals.Say(player, "Not enough health.");
                return false;
            }

            player.SetHealth(player.GetHealth() - cost);
            player.RaiseSkill(Skills.SkillType.BloodMagic, 1f);

            Stack stack = new Stack();
            stack.CasterId = player.GetPlayerID();
            stack.Caster = player;
            stack.Target = target;
            stack.NextTick = Time.time + TickSeconds;
            stack.Chain = BuildChain("vc-blood-tether", new Color(0.55f, 0.04f, 0.06f, 0.38f));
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
            EffectVisuals.Flash(target.transform.position, "heal", 3f);
            EffectVisuals.Say(player, "Blood Tether.");
            return true;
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
        /// Heals each concentrated Blood Tether target for 1% of its max health every second, and keeps the bloody chain between caster and target.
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
                    stack.Caster.RaiseSkill(Skills.SkillType.BloodMagic, TickExperience);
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

            float cost = stack.Caster.GetMaxHealth() * CostShare(stack.Caster);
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

            stack.Target.Heal(stack.Target.GetMaxHealth() * HealShare, false);
        }

        internal static GameObject BuildChain(string name, Color blood)
        {
            GameObject root = new GameObject(name);
            LineRenderer cord = root.AddComponent<LineRenderer>();
            cord.useWorldSpace = true;
            cord.positionCount = 2;
            cord.startWidth = 0.045f;
            cord.endWidth = 0.045f;
            cord.startColor = blood;
            cord.endColor = blood;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                cord.material = new Material(shader);
            }

            return root;
        }

        private static void DrawChain(Stack stack)
        {
            if (stack != null)
            {
                DrawChain(stack.Chain, stack.Caster, stack.Target);
            }
        }

        internal static void DrawChain(GameObject chain, Player caster, Character target)
        {
            if (chain == null || caster == null || target == null)
            {
                return;
            }

            Vector3 from = caster.transform.position + (Vector3.up * 1.1f);
            Vector3 to = target.transform.position + (Vector3.up * 1.0f);
            LineRenderer cord = chain.GetComponent<LineRenderer>();
            if (cord != null)
            {
                cord.SetPosition(0, from);
                cord.SetPosition(1, to);
            }

            Vector3 delta = to - from;
            float length = delta.magnitude;
            int links = Mathf.Clamp(Mathf.RoundToInt(length / 0.42f), 1, 24);
            while (chain.transform.childCount < links)
            {
                Color cordColor = cord != null ? cord.startColor : new Color(0.55f, 0.04f, 0.06f, 0.38f);
                // The rings sit a shade brighter than the cord.
                AddLink(chain.transform, chain.transform.childCount, cordColor + new Color(0.07f, 0.01f, 0.01f, 0.04f));
            }

            for (int i = 0; i < chain.transform.childCount; i++)
            {
                Transform link = chain.transform.GetChild(i);
                bool show = i < links && length > 0.05f;
                link.gameObject.SetActive(show);
                if (!show)
                {
                    continue;
                }

                float t = (i + 0.5f) / links;
                link.position = Vector3.Lerp(from, to, t);
                Vector3 dir = delta.normalized;
                Vector3 up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) > 0.95f ? Vector3.right : Vector3.up;
                Quaternion along = Quaternion.LookRotation(dir, up);
                if ((i & 1) == 1)
                {
                    along *= Quaternion.Euler(0f, 0f, 90f);
                }

                link.rotation = along;
            }
        }

        private static void AddLink(Transform parent, int index, Color blood)
        {
            GameObject link = new GameObject("vc-blood-link");
            link.transform.SetParent(parent, false);
            LineRenderer ring = link.AddComponent<LineRenderer>();
            ring.useWorldSpace = false;
            ring.loop = true;
            const int points = 12;
            ring.positionCount = points;
            float rx = (index & 1) == 0 ? 0.11f : 0.07f;
            float ry = (index & 1) == 0 ? 0.07f : 0.11f;
            for (int i = 0; i < points; i++)
            {
                float ang = i * (360f / points) * Mathf.Deg2Rad;
                ring.SetPosition(i, new Vector3(Mathf.Cos(ang) * rx, Mathf.Sin(ang) * ry, 0f));
            }

            ring.startWidth = 0.025f;
            ring.endWidth = 0.025f;
            ring.startColor = blood;
            ring.endColor = blood;
            Shader shader = Shader.Find("Sprites/Default");
            if (shader != null)
            {
                ring.material = new Material(shader);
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

        private static float CostShare(Player player)
        {
            float level = 0f;
            if (player.GetSkills() != null)
            {
                level = player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic);
            }

            level = Mathf.Clamp(level, 0f, 100f);
            return StartCost + ((MaxSkillCost - StartCost) * (level / 100f));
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
