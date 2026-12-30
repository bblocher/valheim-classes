using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shadow Knight melee kit. Harm Touch stays on lifetap until level 80, because that handler already heals off a physical hit.
    /// Innoruuk's Curse is the same button with a new op: nearby foes, a taunt onto the knight, and a heal shared with allies.
    /// Disease, Blood Price, and Execute make that tap heavier. Blood Pact spills the heal. Blood Link takes an ally's wound.
    /// </summary>
    public static class ShadowKnightKit
    {
        private const string ClassId = "shadowknight";
        private const string BlightStatus = "vc_sk_blight";
        private const string BloodStatus = "vc_sk_blood";
        private const string LinkStatus = "vc_sk_link";
        private const float TouchReach = 4.5f;
        private const float PactRange = 12f;
        private const float LinkRange = 16f;
        private const float BaseHealShare = 0.45f;
        private const float AllySplash = 0.3f;
        private const float ExecuteHealth = 0.35f;
        private const float PoisonPerSecond = 2.2f;

        private static bool castOpen;
        private static bool manualHeal;
        private static bool spilling;
        private static bool movingWound;
        private static bool refuse;
        private static long castId;
        private static float hitFactor = 1f;
        private static float recorded;
        private static bool harmed;

        private static readonly FieldInfo acceptedField = AccessTools.Field(typeof(SkillCast), "accepted");

        /// <summary>
        /// Spends health and primes the next Harm Touch to hit harder.
        /// </summary>
        /// <param name="player">The shadow knight paying the blood. Null fails.</param>
        /// <param name="skill">The Blood Price row. A is the damage bonus, B is how long the priming lasts.</param>
        /// <returns>True when the blood was spent and the next Harm Touch is primed.</returns>
        [ClassCast("skblood")]
        public static bool BloodPrice(Player player, SkillDef skill)
        {
            if (!Knight(player) || skill == null)
            {
                return false;
            }

            if (player.IsDead())
            {
                return Fail(player, "You are dead.");
            }

            float cost = Mathf.Max(8f, player.GetMaxHealth() * 0.1f);
            if (player.GetHealth() <= cost + 1f)
            {
                return Fail(player, "Not enough health.");
            }

            player.UseHealth(cost);
            float bonus = skill.A > 0f ? skill.A : 0.4f;
            float seconds = skill.B > 0f ? skill.B : 16f;
            Statuses.FromSkill(player, BloodStatus, "blood", seconds, bonus, skill, true, delegate (ClassStatus status)
            {
                status.Power = bonus;
            });
            EffectVisuals.Flash(player.transform.position, "blood", 2.5f);
            EffectVisuals.Say(player, "Your next Harm Touch is heavier.");
            return true;
        }

        /// <summary>
        /// Links an ally so part of the damage they take is moved onto the knight.
        /// </summary>
        /// <param name="player">The shadow knight taking the wounds. Null fails.</param>
        /// <param name="skill">The Blood Link row. A is the share, B is the duration in seconds.</param>
        /// <returns>True when an ally was linked.</returns>
        [ClassCast("sklink")]
        public static bool BloodLink(Player player, SkillDef skill)
        {
            if (!Knight(player) || skill == null)
            {
                return false;
            }

            string miss;
            Player ally = LookAlly(player, out miss);
            if (ally == null)
            {
                return Fail(player, miss);
            }

            float share = skill.A > 0f ? skill.A : 0.25f;
            if (share > 0.5f)
            {
                share = 0.5f;
            }

            float seconds = skill.B > 0f ? skill.B : 18f;
            Statuses.FromSkill(ally, LinkStatus, "bond", seconds, share, skill, true, delegate (ClassStatus status)
            {
                // ClassStatus.Share sends the hit to a pet. This link stores the fraction on Power.
                status.Power = share;
                status.CasterId = player.GetPlayerID();
            });
            EffectVisuals.Flash(ally.transform.position, "violet", 3f);
            EffectVisuals.Say(player, "Part of their wounds will land on you.");
            return true;
        }

        /// <summary>
        /// Poisons the foe you are looking at and primes the next Harm Touch on that foe.
        /// </summary>
        /// <param name="player">The shadow knight casting Disease. Null fails.</param>
        /// <param name="skill">The Disease row. A is the extra Harm Touch damage, B is how long the poison lasts.</param>
        /// <returns>True when the poison landed.</returns>
        [ClassCast("skblight")]
        public static bool Disease(Player player, SkillDef skill)
        {
            if (!Knight(player) || skill == null)
            {
                return false;
            }

            string miss;
            Character foe = Foe(player, TouchReach, out miss);
            if (foe == null)
            {
                return SkillCast.MissClassAttack(player, skill, "poison");
            }

            float bonus = skill.A > 0f ? skill.A : 0.5f;
            float seconds = skill.B > 0f ? skill.B : 10f;
            float dot = PoisonPerSecond * SkillMath.Power(player) * SkillMath.Growth(player);
            Statuses.FromSkill(foe, BlightStatus, "poison", seconds, bonus, skill, true, delegate (ClassStatus status)
            {
                status.Power = bonus;
                status.BonusHit = bonus;
                status.CasterId = player.GetPlayerID();
                status.DotElement = "poison";
                status.DotDps = dot;
            });
            EffectVisuals.Flash(foe.transform.position, "poison", 3f);
            EffectVisuals.Say(player, "Poison clings to your target.");
            return true;
        }

        /// <summary>
        /// Strikes nearby foes, pulls them onto the knight, heals from the hits, and shares that heal with allies.
        /// </summary>
        /// <param name="player">The shadow knight casting Innoruuk's Curse. Null fails.</param>
        /// <param name="skill">The level 80 Harm Touch row. A is the hit, B is the radius.</param>
        /// <returns>True when at least one foe was hit.</returns>
        [ClassCast("skcurse")]
        public static bool Curse(Player player, SkillDef skill)
        {
            if (!Knight(player) || skill == null)
            {
                return false;
            }

            float radius = skill.B > 1f ? skill.B : 6f;
            if (radius > 8f)
            {
                radius = 8f;
            }

            float amount = Physical(player, skill.A > 0f ? skill.A : 20f);
            int hits = 0;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (!Hostile(player, foe))
                {
                    continue;
                }

                Vector3 gap = foe.transform.position - player.transform.position;
                if (new Vector2(gap.x, gap.z).magnitude > radius || Mathf.Abs(gap.y) > 4f)
                {
                    continue;
                }

                EffectVisuals.Hit(foe, player, "blunt", amount, true);
                hits++;
            }

            if (hits == 0)
            {
                EffectVisuals.Flash(player.transform.position, "blunt", radius);
                return true;
            }

            SkillCast.Taunt(player, radius, player);
            float heal = recorded * HealShare(player);
            manualHeal = true;
            try
            {
                if (heal > 0.5f)
                {
                    player.Heal(heal, true);
                    Splash(player, heal * AllySplash);
                }
            }
            finally
            {
                manualHeal = false;
            }

            EffectVisuals.Flash(player.transform.position, "heal", radius);
            EffectVisuals.Say(player, "Nearby foes are pulled onto you.");
            return true;
        }

        private static bool Knight(Player player)
        {
            return player != null && ClassSave.GetClassId(player) == "shadowknight";
        }

        private static bool Fail(Player player, string text)
        {
            refuse = true;
            EffectVisuals.Say(player, text);
            return false;
        }

        private static bool TapRow(SkillDef skill)
        {
            if (skill == null || skill.Button != "harm")
            {
                return false;
            }

            return skill.Op == "lifetap" || skill.Op == "skcurse";
        }

        private static void OpenCast(Player player)
        {
            castOpen = true;
            castId = player.GetPlayerID();
            hitFactor = 1f;
            recorded = 0f;
            harmed = false;
            manualHeal = false;
        }

        private static void CloseCast()
        {
            if (harmed)
            {
                Player knight = PlayerById(castId);
                if (knight != null)
                {
                    Statuses.Clear(knight, BloodStatus);
                }
            }

            castOpen = false;
            castId = 0L;
            hitFactor = 1f;
            recorded = 0f;
            harmed = false;
            manualHeal = false;
        }

        private static float Physical(Player player, float amount)
        {
            float strength = player != null ? Progress.AttributePoints(player, "str") : 0f;
            return amount * SkillMath.Power(player) * SkillMath.Growth(player) * (1f + (strength * 0.003f));
        }

        private static float HealShare(Player player)
        {
            float extra = player != null ? SkillMath.Stat(player, "skTapHeal") : 0f;
            if (extra < 0f)
            {
                extra = 0f;
            }

            return BaseHealShare + extra;
        }

        // Blood, disease, and execute feed this Harm Touch. Disease is spent on the foe that was hit.
        private static float HarmFactor(Player player, Character target)
        {
            float factor = 1f;
            ClassStatus blight = Statuses.Find(target, BlightStatus);
            if (blight != null && blight.BonusHit > 0f && blight.CasterId == player.GetPlayerID())
            {
                factor += blight.BonusHit;
                blight.BonusHit = 0f;
            }

            ClassStatus blood = Statuses.Find(player, BloodStatus);
            if (blood != null && blood.Power > 0f)
            {
                factor += blood.Power;
            }

            float execute = SkillMath.Stat(player, "skExecute");
            float max = target.GetMaxHealth();
            if (execute > 0f && max > 1f && target.GetHealth() / max <= ExecuteHealth)
            {
                factor += execute;
            }

            return factor;
        }

        private static void Splash(Player player, float amount)
        {
            if (amount <= 0.5f)
            {
                return;
            }

            EachAlly(player, PactRange, delegate (Player ally)
            {
                ally.Heal(amount, true);
            });
        }

        private static void EachAlly(Player self, float range, System.Action<Player> action)
        {
            if (action == null)
            {
                return;
            }

            List<Player> players = GameRefs.Players;
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    Player ally = players[i];
                    if (!AllyNear(self, ally, range))
                    {
                        continue;
                    }

                    action(ally);
                }
            }

            Player practice = TestTargets.Ally();
            if (practice == null || !AllyNear(self, practice, range))
            {
                return;
            }

            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    if (players[i] == practice)
                    {
                        return;
                    }
                }
            }

            action(practice);
        }

        private static bool AllyNear(Player self, Player ally, float range)
        {
            if (ally == null || ally == self || ally.IsDead() || GameRefs.IsDummy(ally))
            {
                return false;
            }

            return Vector3.Distance(self.transform.position, ally.transform.position) <= range;
        }

        private static Player NearestAlly(Player self, float range)
        {
            Player best = null;
            float bestDist = range;
            EachAlly(self, range, delegate (Player ally)
            {
                float dist = Vector3.Distance(self.transform.position, ally.transform.position);
                if (dist <= bestDist)
                {
                    best = ally;
                    bestDist = dist;
                }
            });
            return best;
        }

        private static Player PlayerById(long id)
        {
            if (id == 0L)
            {
                return null;
            }

            List<Player> players = GameRefs.Players;
            if (players != null)
            {
                for (int i = 0; i < players.Count; i++)
                {
                    Player player = players[i];
                    if (player != null && player.GetPlayerID() == id)
                    {
                        return player;
                    }
                }
            }

            Player local = Player.m_localPlayer;
            if (local != null && local.GetPlayerID() == id)
            {
                return local;
            }

            return null;
        }

        private static bool Hostile(Player player, Character foe)
        {
            if (foe == null || foe == player || foe.IsDead())
            {
                return false;
            }

            return !SkillCast.FriendlyTo(player, foe);
        }

        private static Character Foe(Player player, float reach, out string miss)
        {
            miss = "No target.";
            Character looked = LookFoe(player, reach + 10f);
            if (looked != null)
            {
                float gap = Vector3.Distance(player.transform.position, looked.transform.position);
                if (gap <= reach + 1.25f)
                {
                    return looked;
                }

                miss = "Target too far.";
                return null;
            }

            Character near = NearestHostile(player, reach);
            if (near != null)
            {
                return near;
            }

            return null;
        }

        private static Character LookFoe(Player player, float distance)
        {
            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.35f, player.GetLookDir(), distance);
            System.Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger)
                {
                    continue;
                }

                if (hit.collider.transform.IsChildOf(player.transform))
                {
                    continue;
                }

                Character character = hit.collider.GetComponentInParent<Character>();
                if (character == null)
                {
                    return null;
                }

                if (character == player || character.IsDead() || SkillCast.FriendlyTo(player, character))
                {
                    continue;
                }

                return character;
            }

            return null;
        }

        private static Character NearestHostile(Player player, float reach)
        {
            Vector3 look = player.GetLookDir();
            look.y = 0f;
            if (look.sqrMagnitude < 0.01f)
            {
                look = player.transform.forward;
                look.y = 0f;
            }

            if (look.sqrMagnitude > 0.01f)
            {
                look.Normalize();
            }

            Character best = null;
            float bestDist = reach;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (!Hostile(player, foe))
                {
                    continue;
                }

                Vector3 to = foe.transform.position - player.transform.position;
                float dist = new Vector2(to.x, to.z).magnitude;
                if (dist > bestDist || Mathf.Abs(to.y) > 3f)
                {
                    continue;
                }

                to.y = 0f;
                if (to.sqrMagnitude > 0.25f && look.sqrMagnitude > 0.01f && Vector3.Dot(look, to.normalized) < 0.15f)
                {
                    continue;
                }

                best = foe;
                bestDist = dist;
            }

            return best;
        }

        private static Player LookAlly(Player player, out string miss)
        {
            miss = "Look at an ally.";
            Player aimed = null;
            float aimedDist = 999f;
            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.4f, player.GetLookDir(), 14f);
            System.Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger)
                {
                    continue;
                }

                if (hit.collider.transform.IsChildOf(player.transform))
                {
                    continue;
                }

                Player ally = hit.collider.GetComponentInParent<Player>();
                if (ally == null || ally == player || ally.IsDead() || GameRefs.IsDummy(ally))
                {
                    Character body = hit.collider.GetComponentInParent<Character>();
                    if (body != null && !(body is Player))
                    {
                        break;
                    }

                    continue;
                }

                aimed = ally;
                aimedDist = Vector3.Distance(player.transform.position, ally.transform.position);
                break;
            }

            if (aimed != null)
            {
                if (aimedDist <= 10f)
                {
                    return aimed;
                }

                miss = "Target too far.";
                return null;
            }

            Player practice = TestTargets.Ally();
            if (Facing(player, practice, 8f))
            {
                return practice;
            }

            Player near = NearestAlly(player, 4f);
            if (near != null && Facing(player, near, 4f))
            {
                return near;
            }

            return null;
        }

        private static bool Facing(Player player, Player ally, float range)
        {
            if (!AllyNear(player, ally, range))
            {
                return false;
            }

            Vector3 to = ally.transform.position - player.transform.position;
            to.y = 0f;
            Vector3 look = player.GetLookDir();
            look.y = 0f;
            if (to.sqrMagnitude < 0.25f)
            {
                return true;
            }

            if (look.sqrMagnitude < 0.01f)
            {
                return false;
            }

            return Vector3.Dot(look.normalized, to.normalized) > 0.2f;
        }

        /// <summary>
        /// Marks a Harm Touch cast so disease, blood, and execute can change that hit.
        /// </summary>
        [HarmonyPatch(typeof(SkillCast), nameof(SkillCast.Use))]
        public static class ShadowKnightTapWatch
        {
            /// <summary>
            /// Opens the tap window when this shadow knight starts Harm Touch or Innoruuk's Curse.
            /// </summary>
            /// <param name="player">The caster. Other classes are ignored.</param>
            /// <param name="skill">The row passed into the cast. Null does nothing.</param>
            public static void Prefix(Player player, SkillDef skill)
            {
                if (!Knight(player) || !TapRow(skill))
                {
                    return;
                }

                OpenCast(player);
            }

            /// <summary>
            /// Closes the tap window and spends a primed Blood Price if the tap hit.
            /// </summary>
            /// <param name="player">The caster. Ignored when this cast was not a shadow knight tap.</param>
            /// <param name="skill">The row passed into the cast.</param>
            public static void Postfix(Player player, SkillDef skill)
            {
                if (!castOpen)
                {
                    return;
                }

                if (player != null && player.GetPlayerID() != castId)
                {
                    return;
                }

                CloseCast();
            }
        }

        /// <summary>
        /// Applies Blood Price, Disease, and Execute to a Harm Touch hit.
        /// </summary>
        [HarmonyPatch(typeof(EffectVisuals), nameof(EffectVisuals.Hit), new System.Type[] { typeof(Character), typeof(Character), typeof(string), typeof(float), typeof(bool), typeof(Skills.SkillType) })]
        public static class ShadowKnightHitPatch
        {
            /// <summary>
            /// Multiplies the hit when a shadow knight's Harm Touch is in progress.
            /// </summary>
            /// <param name="target">The foe being hit. Null does nothing.</param>
            /// <param name="attacker">The character dealing the hit. Only the casting shadow knight counts.</param>
            /// <param name="element">Damage element. Only a blunt Harm Touch is changed.</param>
            /// <param name="amount">Hit amount before resists. Raised when the tap is fed.</param>
            /// <param name="flash">Unused. Present so the overload matches.</param>
            /// <param name="source">Unused. Present so the overload matches.</param>
            public static void Prefix(Character target, Character attacker, string element, ref float amount, bool flash, Skills.SkillType source)
            {
                if (!castOpen || target == null || amount <= 0f || element != "blunt")
                {
                    return;
                }

                Player player = attacker as Player;
                if (!Knight(player) || player.GetPlayerID() != castId)
                {
                    return;
                }

                float factor = HarmFactor(player, target);
                amount *= factor;
                hitFactor = factor;
                recorded += amount;
                harmed = true;
            }
        }

        /// <summary>
        /// Grows the Harm Touch heal and spills Blood Pact to the nearest ally.
        /// Heal is declared on Character, so the patch sits there and ignores every other body.
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.Heal))]
        public static class ShadowKnightHealPatch
        {
            /// <summary>
            /// Scales the knight's own tap heal, then heals the nearest ally for the pact share.
            /// </summary>
            /// <param name="__instance">The character receiving the heal. Creatures and other players are ignored.</param>
            /// <param name="hp">Heal amount. Raised for a fed Harm Touch before the pact reads it.</param>
            public static void Prefix(Character __instance, ref float hp)
            {
                Player player = __instance as Player;
                if (spilling || !castOpen || player == null || player.GetPlayerID() != castId)
                {
                    return;
                }

                if (!Knight(player))
                {
                    return;
                }

                // Innoruuk's Curse already folded the heavier hit and Hungry Edge into the heal it passes.
                if (!manualHeal)
                {
                    float extra = SkillMath.Stat(player, "skTapHeal");
                    if (extra < 0f)
                    {
                        extra = 0f;
                    }

                    float factor = hitFactor < 1f ? 1f : hitFactor;
                    hp *= ((BaseHealShare + extra) / BaseHealShare) * factor;
                }

                Spill(player, hp);
            }
        }

        /// <summary>
        /// Moves a linked ally's damage onto the knight, and spills weapon leech through Blood Pact.
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        public static class ShadowKnightWoundPatch
        {
            /// <summary>
            /// Remembers health, then moves part of a linked ally's hit onto the shadow knight.
            /// </summary>
            /// <param name="__instance">The character taking the hit.</param>
            /// <param name="hit">The incoming hit. Reduced when Blood Link applies.</param>
            /// <param name="__state">Health before the hit, for the weapon-leech spill.</param>
            public static void Prefix(Character __instance, HitData hit, out float __state)
            {
                __state = __instance != null ? __instance.GetHealth() : 0f;
                if (movingWound || hit == null || __instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                Player victim = __instance as Player;
                if (victim == null)
                {
                    return;
                }

                ClassStatus link = Statuses.Find(victim, LinkStatus);
                if (link == null || link.Power <= 0f || link.CasterId == 0L)
                {
                    return;
                }

                Player knight = PlayerById(link.CasterId);
                if (!Knight(knight) || knight.IsDead() || knight == victim)
                {
                    return;
                }

                if (Vector3.Distance(knight.transform.position, victim.transform.position) > LinkRange)
                {
                    return;
                }

                float share = link.Power + SkillMath.Stat(knight, "skLink");
                if (share > 0.6f)
                {
                    share = 0.6f;
                }

                if (share <= 0f)
                {
                    return;
                }

                float total = hit.GetTotalDamage();
                float moved = total * share;
                if (total <= 0.5f || moved < 0.5f || knight.GetHealth() <= 1f)
                {
                    return;
                }

                hit.ApplyModifier(1f - share);

                movingWound = true;
                try
                {
                    knight.UseHealth(Mathf.Min(moved, Mathf.Max(0f, knight.GetHealth() - 1f)));
                    EffectVisuals.Flash(knight.transform.position, "slash", 2f);
                }
                finally
                {
                    movingWound = false;
                }
            }

            /// <summary>
            /// Heals the nearest ally for a share of the life a shadow knight weapon hit just returned.
            /// </summary>
            /// <param name="__instance">The character that was hit.</param>
            /// <param name="hit">The hit that landed. Class hits are ignored so the tap pact is not paid twice.</param>
            /// <param name="__state">Health before the hit. No spill when the swing dealt nothing.</param>
            public static void Postfix(Character __instance, HitData hit, float __state)
            {
                if (hit == null || __instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
                {
                    return;
                }

                if (hit.m_toolTier == 99 || __state - __instance.GetHealth() <= 0.5f)
                {
                    return;
                }

                Player attacker = hit.GetAttacker() as Player;
                if (!Knight(attacker) || attacker == __instance)
                {
                    return;
                }

                float leech = SkillMath.Stat(attacker, "hitLeech");
                float pact = SkillMath.Stat(attacker, "skPact");
                if (leech <= 0f || pact <= 0f)
                {
                    return;
                }

                Spill(attacker, leech);
            }
        }

        /// <summary>
        /// Stops a refused shadow knight op from spending stamina. The shared switch still accepts that cast.
        /// </summary>
        [HarmonyPatch(typeof(SkillCast), "Finish")]
        public static class ShadowKnightCostPatch
        {
            /// <summary>
            /// Clears the accept flag when a shadow knight op just refused the cast.
            /// </summary>
            /// <param name="player">The caster. Other classes are left alone.</param>
            /// <param name="skill">The row that just finished. Only an sk op can be refused here.</param>
            public static void Prefix(Player player, SkillDef skill)
            {
                if (!refuse)
                {
                    return;
                }

                refuse = false;
                if (!Knight(player) || skill == null || skill.Op == null || skill.Op.IndexOf("sk") != 0)
                {
                    return;
                }

                if (acceptedField != null)
                {
                    acceptedField.SetValue(null, false);
                }
            }
        }

        private static void Spill(Player knight, float heal)
        {
            if (spilling || heal <= 0.5f)
            {
                return;
            }

            float pact = SkillMath.Stat(knight, "skPact");
            if (pact <= 0f)
            {
                return;
            }

            Player ally = NearestAlly(knight, PactRange);
            if (ally == null)
            {
                return;
            }

            spilling = true;
            try
            {
                ally.Heal(heal * pact, true);
            }
            finally
            {
                spilling = false;
            }
        }
    }
}
