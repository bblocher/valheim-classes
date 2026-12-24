using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The druid's Pack Strength aura. Nearby players and pets get one bonus for each druid form around them.
    /// Wolf gives attack speed, bear gives health, and lox gives armor. Drake gives nothing.
    /// Nature's Avatar wears the wolf, the bear, and the lox, so it gives all three.
    /// </summary>
    public static class PackStrength
    {
        public const string Status = "vc_stride";
        private const string FormKey = "vc_form";
        private const float Radius = 12f;
        private static float next;

        private struct Bonus
        {
            public float Attack;
            public float Health;
            public float Armor;

            public bool Any
            {
                get { return Attack > 0f || Health > 0f || Armor > 0f; }
            }
        }

        private class Swing
        {
            public Animator Anim;
            public float Clip = 1f;
            public float Written = 1f;
            public bool Scaled;
        }

        private static readonly Dictionary<Character, Swing> swings = new Dictionary<Character, Swing>();

        /// <summary>
        /// Shares the local druid's form and refreshes the bonus on the local player and on pets this machine owns.
        /// </summary>
        public static void Tick()
        {
            if (Time.time < next || GameRefs.Players == null)
            {
                return;
            }

            next = Time.time + 0.5f;
            Publish();
            Player local = Player.m_localPlayer;
            if (local != null && !local.IsDead())
            {
                Apply(local, Around(local.transform.position, local));
            }

            Character[] all = Object.FindObjectsOfType<Character>();
            for (int i = 0; i < all.Length; i++)
            {
                Character creature = all[i];
                if (creature == null || creature is Player || creature.IsDead() || CrowSwarm.IsCrow(creature))
                {
                    continue;
                }

                if (creature.GetComponent<PetMark>() == null && !creature.IsTamed())
                {
                    continue;
                }

                ZNetView view = creature.GetComponent<ZNetView>();
                if (view == null || !view.IsValid() || !view.IsOwner())
                {
                    continue;
                }

                Apply(creature, Around(creature.transform.position, null));
            }
        }

        // Other machines cannot see a player's class statuses, so the form travels on the player's network record.
        private static void Publish()
        {
            Player local = Player.m_localPlayer;
            if (local == null)
            {
                return;
            }

            ZNetView view = local.GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            ClassStatus shape = Statuses.Find(local, "vc_shape");
            string form = shape == null ? string.Empty : shape.DotElement ?? string.Empty;
            if (view.GetZDO().GetString(FormKey, string.Empty) != form)
            {
                view.GetZDO().Set(FormKey, form);
            }
        }

        private static string FormOf(Player druid)
        {
            if (druid == Player.m_localPlayer)
            {
                ClassStatus shape = Statuses.Find(druid, "vc_shape");
                return shape == null ? string.Empty : shape.DotElement;
            }

            ZNetView view = druid.GetComponent<ZNetView>();
            return view != null && view.IsValid() ? view.GetZDO().GetString(FormKey, string.Empty) : string.Empty;
        }

        private static Bonus Around(Vector3 point, Player listener)
        {
            Bonus best = new Bonus();
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player druid = GameRefs.Players[i];
                if (druid == null || druid == listener || druid.IsDead() || GameRefs.IsDummy(druid))
                {
                    continue;
                }

                if (Vector3.Distance(druid.transform.position, point) > Radius)
                {
                    continue;
                }

                string form = FormOf(druid);
                bool avatar = form == "avatar";
                if (avatar || form == "wolf")
                {
                    best.Attack = Mathf.Max(best.Attack, SkillMath.Stat(druid, "wolfAttackSpeed"));
                }

                if (avatar || form == "bear")
                {
                    best.Health = Mathf.Max(best.Health, SkillMath.Stat(druid, "bearHealth"));
                }

                if (avatar || form == "lox")
                {
                    best.Armor = Mathf.Max(best.Armor, SkillMath.Stat(druid, "loxArmor"));
                }
            }

            return best;
        }

        private static void Apply(Character who, Bonus bonus)
        {
            ClassStatus current = Statuses.Find(who, Status);
            if (!bonus.Any)
            {
                if (current != null)
                {
                    Statuses.Clear(who, Status);
                }

                swings.Remove(who);
                return;
            }

            float before = current == null ? 0f : current.HealthAdd;
            float health = bonus.Health > 0f ? (who.GetMaxHealth() - before) * bonus.Health : 0f;
            SkillDef skill = SkillCatalog.Find("druid.50.pack");
            Sprite icon = skill == null ? null : SkillIcons.StatusSprite(skill);
            ClassStatus applied = Statuses.Apply(who, Status, "speed", 1.5f, 0f, icon, "Pack Strength", false, delegate (ClassStatus status)
            {
                status.AttackSpeedAdd = bonus.Attack;
                status.HealthAdd = health;
                status.ArmorAdd = bonus.Armor;
            });

            // Current health moves only when the health bonus starts or ends, so food changes cannot pump it.
            if (applied != null && !who.IsDead())
            {
                if (before <= 0f && health > 0f)
                {
                    who.SetHealth(Mathf.Min(who.GetMaxHealth(), who.GetHealth() + health));
                }
                else if (before > 0f && health <= 0f)
                {
                    who.SetHealth(Mathf.Max(1f, who.GetHealth() - before));
                }
            }

            if (!(who is Player))
            {
                if (bonus.Attack > 0f)
                {
                    if (!swings.ContainsKey(who))
                    {
                        swings[who] = new Swing { Anim = GameRefs.AnimatorOf(who) };
                    }
                }
                else
                {
                    swings.Remove(who);
                }
            }
        }

        /// <summary>
        /// Speeds up a pet's attack animation while wolf attack speed is on it.
        /// </summary>
        [HarmonyPatch(typeof(Character), "CustomFixedUpdate")]
        private static class PetSwingPatch
        {
            /// <summary>
            /// Scales the swing after the game has set the animation speed.
            /// </summary>
            /// <param name="__instance">The creature the game just updated.</param>
            private static void Postfix(Character __instance)
            {
                Swing swing;
                if (swings.Count == 0 || !swings.TryGetValue(__instance, out swing) || swing.Anim == null)
                {
                    return;
                }

                ClassStatus status = Statuses.Find(__instance, Status);
                float bonus = status == null ? 0f : status.AttackSpeedAdd;
                if (bonus <= 0f || !__instance.InAttack())
                {
                    if (swing.Scaled)
                    {
                        swing.Anim.speed = swing.Clip;
                        swing.Scaled = false;
                    }

                    return;
                }

                float now = swing.Anim.speed;
                if (now < 0.05f)
                {
                    return;
                }

                if (!swing.Scaled || Mathf.Abs(now - swing.Written) > 0.02f)
                {
                    swing.Clip = now;
                }

                swing.Written = swing.Clip * (1f + bonus);
                swing.Anim.speed = swing.Written;
                swing.Scaled = true;
            }
        }
    }
}
