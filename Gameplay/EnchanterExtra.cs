using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Extra Enchanter spells: Lull, Befuddle, Feedback, Fascination, and Mass Mind Control.
    /// </summary>
    public static class EnchanterExtra
    {
        internal const string FeedbackStatus = "vc_enc_feedback";

        /// <summary>
        /// Lull: the target stops fighting until it is hurt or the lull ends. Bosses are unaffected.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Lull skill row.</param>
        /// <returns>True when the lull is applied.</returns>
        [ClassCast("enclull")]
        public static bool Lull(Player player, SkillDef skill)
        {
            if (!EnchanterKit.IsEnchanterPublic(player) || skill == null)
            {
                return Fail(player, "Nothing happens.");
            }

            bool tooFar;
            Character target = EnchanterKit.FindFoe(player, 22f, out tooFar);
            if (target == null)
            {
                return Fail(player, tooFar ? "Too far away." : "No target.");
            }

            if (SkillCast.Boss(target))
            {
                return Fail(player, "Lull does not work on bosses.");
            }

            float seconds = 12f * EnchanterKit.PowerScale(player);
            EnchanterLull lull = target.GetComponent<EnchanterLull>();
            if (lull == null)
            {
                lull = target.gameObject.AddComponent<EnchanterLull>();
            }

            lull.Begin(seconds);
            EffectVisuals.Flash(target.transform.position, "violet", 2.5f);
            EnchantmentSkill.Train(player, 0.8f);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Befuddle: nearby foes move and swing slower for a short time.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Befuddle skill row.</param>
        /// <returns>True when cast.</returns>
        [ClassCast("encbefuddle")]
        public static bool Befuddle(Player player, SkillDef skill)
        {
            if (!EnchanterKit.IsEnchanterPublic(player) || skill == null)
            {
                return Fail(player, "Nothing happens.");
            }

            float seconds = 6f * EnchanterKit.PowerScale(player);
            int hit = 0;
            Vector3 origin = player.transform.position;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == player || foe.IsDead() || foe is Player || foe.IsTamed())
                {
                    continue;
                }

                if (Vector3.Distance(origin, foe.transform.position) > 8f)
                {
                    continue;
                }

                SkillCast.ApplySlow(foe, SkillCast.Boss(foe) ? 0.8f : 0.6f, seconds, 0.12f, skill);
                EffectVisuals.Flash(foe.transform.position, "violet", 2f);
                hit++;
            }

            EnchantmentSkill.Train(player, hit > 0 ? 1f : 0.4f);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Feedback: for a short time, creatures that hit you take spirit damage.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Feedback skill row.</param>
        /// <returns>True when cast.</returns>
        [ClassCast("encfeedback")]
        public static bool Feedback(Player player, SkillDef skill)
        {
            if (!EnchanterKit.IsEnchanterPublic(player) || skill == null)
            {
                return Fail(player, "Nothing happens.");
            }

            float damage = 8f * EnchanterKit.PowerScale(player);
            float seconds = 30f * EnchanterKit.LevelShare(player);
            Statuses.FromSkill(player, FeedbackStatus, "violet", seconds, damage, skill, true, delegate (ClassStatus status)
            {
                status.Power = damage;
            });
            EnchantmentSkill.Train(player, 0.8f);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Fascination: nearby non-boss creatures fall asleep.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Fascination skill row.</param>
        /// <returns>True when cast.</returns>
        [ClassCast("encfascinate")]
        public static bool Fascination(Player player, SkillDef skill)
        {
            if (!EnchanterKit.IsEnchanterPublic(player) || skill == null)
            {
                return Fail(player, "Nothing happens.");
            }

            float seconds = 8f * EnchanterKit.PowerScale(player);
            int slept = 0;
            Vector3 origin = player.transform.position;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == player || foe.IsDead() || foe is Player || foe.IsTamed())
                {
                    continue;
                }

                if (Vector3.Distance(origin, foe.transform.position) > 10f || SkillCast.Boss(foe))
                {
                    continue;
                }

                Statuses.FromSkill(foe, "vc_sleep", "slow", seconds, 1f, skill, true, delegate (ClassStatus status)
                {
                    status.SpeedMul = 0f;
                });
                EnchanterVfx.AttachMesmerizeVfx(foe);
                slept++;
            }

            EnchantmentSkill.Train(player, slept > 0 ? 1f : 0.4f);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Mass Mind Control: controls several nearby non-boss creatures, each costing concentration.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Mass Mind Control skill row.</param>
        /// <returns>True when the cast is attempted.</returns>
        [ClassCast("encmasscharm")]
        public static bool MassMindControl(Player player, SkillDef skill)
        {
            if (!EnchanterKit.IsEnchanterPublic(player) || skill == null)
            {
                return Fail(player, "Nothing happens.");
            }

            int level = Progress.GetLevel(player);
            float enc = EnchantmentSkill.Level(player);
            int cha = Progress.AttributePoints(player, "cha");
            float concCost = EnchanterKit.EntranceConcentrationCost(level, enc, SkillMath.Stat(player, "encConc"));
            int limit = 2 + Mathf.FloorToInt(enc / 25f);
            if (level >= 80)
            {
                limit += 1;
            }

            limit = Mathf.Clamp(limit, 2, 6);
            List<Character> picks = new List<Character>();
            Vector3 origin = player.transform.position;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == player || foe.IsDead() || foe is Player || SkillCast.Boss(foe))
                {
                    continue;
                }

                if (Vector3.Distance(origin, foe.transform.position) > 14f)
                {
                    continue;
                }

                EnchanterMindControl existing = foe.GetComponent<EnchanterMindControl>();
                if (existing != null && !existing.StillHeld())
                {
                    existing.ForceClear();
                    existing = null;
                }

                if (existing != null || foe.IsTamed())
                {
                    continue;
                }

                picks.Add(foe);
            }

            picks.Sort(delegate (Character a, Character b)
            {
                return Vector3.Distance(origin, a.transform.position).CompareTo(Vector3.Distance(origin, b.transform.position));
            });

            int controlled = 0;
            float chance = EnchanterKit.EntranceApplyChance(level, enc, cha);
            float duration = EnchanterKit.EntranceDuration(level, enc, cha, skill.A);
            float breakChance = EnchanterKit.EntranceBreakChancePerTick(level, enc, cha);
            for (int i = 0; i < picks.Count && controlled < limit; i++)
            {
                if (Concentration.Meter(player) + concCost >= Concentration.MeterMax)
                {
                    break;
                }

                Character target = picks[i];
                if (Random.value > chance)
                {
                    continue;
                }

                EnchanterMindControl mc = target.gameObject.AddComponent<EnchanterMindControl>();
                mc.Begin(player, target, duration, breakChance, concCost, skill);
                controlled++;
            }

            EnchantmentSkill.Train(player, controlled > 0 ? 1.2f : 0.4f);
            if (controlled == 0)
            {
                return Fail(player, "No creature fell under your control.");
            }

            EffectVisuals.Say(player, skill.Name + " (" + controlled + ").");
            return true;
        }

        private static bool Fail(Player player, string line)
        {
            EffectVisuals.Say(player, line);
            return false;
        }

        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        private static class FeedbackDamagePatch
        {
            private static void Postfix(Character __instance, HitData hit)
            {
                if (__instance == null || hit == null || __instance.IsDead())
                {
                    return;
                }

                ClassStatus status = Statuses.Find(__instance, FeedbackStatus);
                if (status == null || status.Power <= 0f)
                {
                    return;
                }

                Character attacker = hit.GetAttacker();
                if (attacker == null || attacker == __instance || attacker.IsDead())
                {
                    return;
                }

                EffectVisuals.Hit(attacker, __instance, "spirit", status.Power, false);
            }
        }
    }

    /// <summary>
    /// Keeps a lulled creature from attacking until it is hurt or the lull ends.
    /// </summary>
    public sealed class EnchanterLull : MonoBehaviour
    {
        private Character target;
        private float left;
        private float health;

        /// <summary>
        /// Starts or refreshes the lull.
        /// </summary>
        /// <param name="seconds">How long the lull lasts.</param>
        internal void Begin(float seconds)
        {
            target = GetComponent<Character>();
            left = seconds;
            health = target != null ? target.GetHealth() : 0f;
            Calm();
        }

        private void Update()
        {
            if (target == null || target.IsDead())
            {
                Destroy(this);
                return;
            }

            if (target.GetHealth() < health - 0.5f)
            {
                Destroy(this);
                return;
            }

            left -= Time.deltaTime;
            if (left <= 0f)
            {
                Destroy(this);
                return;
            }

            Calm();
        }

        private void Calm()
        {
            MonsterAI ai = GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetTarget(null);
            }
        }
    }
}
