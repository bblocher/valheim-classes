using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Enchanter cast handlers. A normal foe can be held or slowed. A boss is only slowed.
    /// Rune charges already land on weapon hits. Gloss adds charges and a spirit rider on top of that.
    /// </summary>
    public static class EnchanterKit
    {
        private const string ArmsName = "vc_enc_arms";
        private const float WeightRadius = 8f;
        private const float CharmReach = 22f;
        private const float EchoReach = 22f;
        private const float HeldSeconds = 8f;
        private const float GrandHeldSeconds = 14f;
        private const float BossSlowSeconds = 4f;
        private const float GrandBossSlowSeconds = 8f;
        private const float LingerSeconds = 4f;
        private const int GlossCharges = 2;
        private const float RiderShare = 0.6f;
        private const float SwingFloor = 0.5f;

        private static bool glossWait;
        private static bool inRider;
        private static int runeBefore;
        private static float runeBonus;

        /// <summary>
        /// Slows foes around the enchanter. Their swings slow too. A boss is only slowed.
        /// </summary>
        /// <param name="player">The enchanter casting Weight. Null fails the cast.</param>
        /// <param name="skill">The Weight row. Its A is move speed and its B is seconds. Null fails the cast.</param>
        /// <returns>True when at least one foe was slowed.</returns>
        [ClassCast("encweight")]
        public static bool Weight(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            float factor = skill.A > 0f && skill.A < 1f ? skill.A : 0.55f;
            float seconds = skill.B > 1f ? skill.B : 8f;
            int slowed = 0;
            List<Character> all = Character.GetAllCharacters();
            Vector3 origin = player.transform.position;
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (!CanHinder(player, foe, origin, WeightRadius))
                {
                    continue;
                }

                bool boss = SkillCast.Boss(foe);
                // Bosses keep most of their speed. The slow never drops them to a root.
                float move = boss ? 0.6f : factor;
                float time = boss ? Mathf.Max(3f, seconds * 0.75f) : seconds;
                float cut = boss ? 0.1f : 0.16f;
                SkillCast.ApplySlow(foe, move, time, cut, skill);
                HoldArms(foe, player, time, boss ? 0.84f : 0.62f);
                EffectVisuals.Flash(foe.transform.position, "slow", 2.5f);
                slowed++;
            }

            if (slowed == 0)
            {
                return Miss(player, "Nothing is close enough to slow.");
            }

            EffectVisuals.Flash(player.transform.position, "slow", WeightRadius);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Hits your target with spirit. A foe that is asleep or slowed takes more.
        /// </summary>
        /// <param name="player">The enchanter casting Echo. Null fails the cast.</param>
        /// <param name="skill">The Echo row. Its A is the hit before level. Null fails the cast.</param>
        /// <returns>True when the hit landed.</returns>
        [ClassCast("encecho")]
        public static bool Echo(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            bool tooFar;
            Character target = Foe(player, EchoReach, out tooFar);
            if (target == null)
            {
                return Miss(player, tooFar ? "Target too far." : "No target.");
            }

            float amount = Spell(player, skill.A > 0f ? skill.A : 24f);
            if (Statuses.Has(target, "vc_sleep") || Statuses.Has(target, "vc_slow") || Statuses.Has(target, ArmsName))
            {
                amount *= 1.45f;
            }

            EffectVisuals.ShowShot(player.GetEyePoint(), target.GetCenterPoint(), "spirit", false);
            EffectVisuals.Hit(target, player, "spirit", amount, true);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Holds a normal foe in place and sends a copy to fight, unless that foe is a wolf.
        /// A boss is only slowed. The level 80 row on this button lasts longer.
        /// </summary>
        /// <param name="player">The enchanter casting Entrance. Null fails the cast.</param>
        /// <param name="skill">The Entrance row that was cast, including the level 80 upgrade. Null fails the cast.</param>
        /// <returns>True when the foe was held or the boss was slowed.</returns>
        [ClassCast("enccharm")]
        public static bool Charm(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            bool tooFar;
            Character target = Foe(player, CharmReach, out tooFar);
            if (target == null)
            {
                return Miss(player, tooFar ? "Target too far." : "No target.");
            }

            // The upgrade row is the only one that holds and slows longer.
            bool grand = skill.Level >= 80;
            float held = grand ? GrandHeldSeconds : HeldSeconds;
            float bossTime = grand ? GrandBossSlowSeconds : BossSlowSeconds;
            if (SkillCast.Boss(target))
            {
                SkillCast.ApplySlow(target, grand ? 0.42f : 0.6f, bossTime, 0.12f, skill);
                HoldArms(target, player, bossTime, grand ? 0.75f : 0.84f);
                EffectVisuals.Flash(target.transform.position, "violet", 4f);
                EffectVisuals.Say(player, skill.Name + ". The boss slows.");
                return true;
            }

            SkillCast.ApplySlow(target, 0f, held, 0f, skill);
            HoldArms(target, player, held, 0.62f);
            MonsterAI mind = target.GetComponent<MonsterAI>();
            if (mind != null)
            {
                SkillCast.DropFocus(mind);
            }

            string prefab = PrefabOf(target);
            if (prefab == "Wolf")
            {
                EffectVisuals.Flash(target.transform.position, "violet", 4f);
                EffectVisuals.Say(player, skill.Name + ". The wolf is held still.");
                return true;
            }

            bool copied = SendCopy(player, target, prefab, held);
            EffectVisuals.Flash(target.transform.position, "violet", 4f);
            EffectVisuals.Say(player, copied ? skill.Name + ". A copy fights for you." : skill.Name + ". Your target is held in place.");
            return true;
        }

        private static bool Miss(Player player, string text)
        {
            EffectVisuals.Say(player, text);
            return false;
        }

        private static bool IsEnchanter(Player player)
        {
            return player != null && ClassSave.GetClassId(player) == "enchanter";
        }

        private static bool CanHinder(Player player, Character foe, Vector3 origin, float radius)
        {
            if (foe == null || foe == player || foe.IsDead() || SkillCast.FriendlyTo(player, foe))
            {
                return false;
            }

            return Vector3.Distance(origin, foe.transform.position) <= radius;
        }

        private static void HoldArms(Character foe, Player caster, float seconds, float swingMul)
        {
            if (foe == null)
            {
                return;
            }

            if (swingMul < SwingFloor)
            {
                swingMul = SwingFloor;
            }

            EnchanterArms arms = foe.GetComponent<EnchanterArms>();
            if (arms == null)
            {
                arms = foe.gameObject.AddComponent<EnchanterArms>();
            }

            arms.Seconds = seconds;
            arms.SwingMul = swingMul;
            arms.CasterId = caster != null ? caster.GetPlayerID() : 0L;
            arms.Restart();
            Statuses.FromSkill(foe, ArmsName, "slow", seconds, 1f - swingMul, null, true, delegate (ClassStatus status)
            {
                status.CasterId = arms.CasterId;
                status.AttackSpeedAdd = swingMul - 1f;
            });
        }

        private static bool SendCopy(Player player, Character target, string prefab, float seconds)
        {
            if (player == null || target == null || string.IsNullOrEmpty(prefab) || ZNetScene.instance == null)
            {
                return false;
            }

            if (ZNetScene.instance.GetPrefab(prefab) == null)
            {
                return false;
            }

            float hp = Mathf.Max(40f, target.GetMaxHealth() * 0.5f);
            PetService.Request(player, prefab, hp, 5f, "blunt", 1, false, false);
            Character pet = PetService.Pet(player, 1);
            if (pet == null || pet.gameObject.name.IndexOf(prefab) < 0)
            {
                return false;
            }

            EnchanterCopy life = pet.GetComponent<EnchanterCopy>();
            if (life == null)
            {
                life = pet.gameObject.AddComponent<EnchanterCopy>();
            }

            life.Seconds = seconds;
            life.Restart();
            SkillCast.Taunt(player, 10f, pet);
            return true;
        }

        private static string PrefabOf(Character target)
        {
            if (target == null)
            {
                return string.Empty;
            }

            string name = target.gameObject.name;
            int cut = name.IndexOf('(');
            if (cut > 0)
            {
                name = name.Substring(0, cut);
            }

            return name.Trim();
        }

        private static Character Foe(Player player, float range, out bool tooFar)
        {
            tooFar = false;
            if (player == null)
            {
                return null;
            }

            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.35f, player.GetLookDir(), range + 8f);
            System.Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });
            float wall = -1f;
            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.collider == null || hit.collider.isTrigger)
                {
                    continue;
                }

                Character character = hit.collider.GetComponentInParent<Character>();
                if (character != null)
                {
                    if (character == player || character.IsDead() || SkillCast.FriendlyTo(player, character))
                    {
                        continue;
                    }

                    if (wall >= 0f && wall + 1.25f < hit.distance)
                    {
                        return null;
                    }

                    float body = Vector3.Distance(player.transform.position, character.transform.position);
                    if (hit.distance > range || body > range + 2.25f)
                    {
                        tooFar = true;
                        return null;
                    }

                    return character;
                }

                if (hit.collider.transform.IsChildOf(player.transform))
                {
                    continue;
                }

                if (wall < 0f)
                {
                    wall = hit.distance;
                }
            }

            return null;
        }

        private static float Spell(Player player, float amount)
        {
            float intel = 1f + (Progress.AttributePoints(player, "int") * 0.003f);
            float spell = SkillMath.Stat(player, "spell");
            return amount * SkillMath.Power(player) * SkillMath.Growth(player) * (1f + spell) * intel * NatureSkill.Factor(player);
        }

        private static Player PlayerById(long id)
        {
            if (id == 0 || GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player player = GameRefs.Players[i];
                if (player != null && player.GetPlayerID() == id)
                {
                    return player;
                }
            }

            return null;
        }

        private static void NoteRune(ClassStatus status, Character character, SkillDef skill)
        {
            if (status == null || skill == null || skill.ClassId != "enchanter" || skill.Button != "rune")
            {
                return;
            }

            Player owner = character as Player;
            if (!IsEnchanter(owner) || SkillMath.Stat(owner, "encRune") <= 0f || status.RuneHits <= 0)
            {
                return;
            }

            status.RuneHits += GlossCharges;
        }

        private static void NoteSleep(ClassStatus status, SkillDef skill)
        {
            if (status == null || skill == null || skill.ClassId != "enchanter" || skill.Op != "sleep" || status.name != "vc_sleep")
            {
                return;
            }

            Player caster = Player.m_localPlayer;
            if (!IsEnchanter(caster) || SkillMath.Stat(caster, "encSleep") <= 0f)
            {
                return;
            }

            status.m_ttl += LingerSeconds;
        }

        /// <summary>
        /// Slows a hindered foe's attack clip without replacing the speed the clip already chose.
        /// </summary>
        [HarmonyPatch(typeof(Character), "CustomFixedUpdate")]
        public static class EncHeavyArms
        {
            private static readonly Dictionary<int, float> written = new Dictionary<int, float>();
            private static readonly Dictionary<int, float> clip = new Dictionary<int, float>();

            /// <summary>
            /// Multiplies the attack clip while an enchanter's weight or charm is on this creature.
            /// </summary>
            /// <param name="__instance">The creature that just updated. Players are left alone.</param>
            public static void Postfix(Character __instance)
            {
                if (__instance == null || __instance is Player)
                {
                    return;
                }

                EnchanterArms arms = __instance.GetComponent<EnchanterArms>();
                Animator animator = __instance.GetComponentInChildren<Animator>();
                if (animator == null)
                {
                    return;
                }

                int id = __instance.GetInstanceID();
                if (arms == null || !ArmsBelong(arms))
                {
                    Restore(animator, id);
                    return;
                }

                float mul = arms.SwingMul;
                if (mul < SwingFloor)
                {
                    mul = SwingFloor;
                }

                if (!__instance.InAttack() || mul >= 0.98f)
                {
                    Restore(animator, id);
                    return;
                }

                float current = animator.speed;
                if (current < 0.05f)
                {
                    return;
                }

                float previous;
                float baseSpeed;
                if (!written.TryGetValue(id, out previous) || Mathf.Abs(current - previous) > 0.02f)
                {
                    baseSpeed = current;
                    clip[id] = baseSpeed;
                }
                else
                {
                    baseSpeed = clip[id];
                }

                float next = baseSpeed * mul;
                animator.speed = next;
                written[id] = next;
            }

            private static bool ArmsBelong(EnchanterArms arms)
            {
                if (arms.CasterId == 0)
                {
                    return false;
                }

                Player caster = PlayerById(arms.CasterId);
                return caster == null || ClassSave.GetClassId(caster) == "enchanter";
            }

            private static void Restore(Animator animator, int id)
            {
                float previous;
                if (!written.TryGetValue(id, out previous))
                {
                    return;
                }

                float baseSpeed;
                animator.speed = clip.TryGetValue(id, out baseSpeed) ? baseSpeed : previous;
                written.Remove(id);
                clip.Remove(id);
            }
        }

        /// <summary>
        /// Records rune charges before the shared weapon patch spends one.
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        public static class EncRuneWatch
        {
            /// <summary>
            /// Saves how many rune charges the enchanter had before this hit.
            /// </summary>
            /// <param name="hit">The hit that is about to land. Null records nothing.</param>
            [HarmonyPriority(Priority.First)]
            public static void Prefix(HitData hit)
            {
                if (inRider)
                {
                    return;
                }

                runeBefore = 0;
                runeBonus = 0f;
                Player attacker = hit != null ? hit.GetAttacker() as Player : null;
                if (!IsEnchanter(attacker) || SkillMath.Stat(attacker, "encRune") <= 0f)
                {
                    return;
                }

                ClassStatus buff = Statuses.Find(attacker, "vc_buff");
                if (buff == null || buff.RuneHits <= 0 || buff.RuneDamage <= 0f)
                {
                    return;
                }

                runeBefore = buff.RuneHits;
                runeBonus = buff.RuneDamage;
            }
        }

        /// <summary>
        /// Adds the Gloss spirit rider after a rune charge is spent on a weapon hit.
        /// </summary>
        [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
        public static class EncRuneRider
        {
            /// <summary>
            /// Deals spirit when this hit spent a rune charge and Gloss is learned.
            /// </summary>
            /// <param name="__instance">The creature taking the weapon hit.</param>
            /// <param name="hit">The weapon hit. Null does nothing.</param>
            [HarmonyPriority(Priority.Last)]
            public static void Prefix(Character __instance, HitData hit)
            {
                if (inRider)
                {
                    return;
                }

                int before = runeBefore;
                float bonus = runeBonus;
                runeBefore = 0;
                runeBonus = 0f;
                if (before <= 0 || bonus <= 0f || hit == null || __instance == null)
                {
                    return;
                }

                Player attacker = hit.GetAttacker() as Player;
                if (!IsEnchanter(attacker))
                {
                    return;
                }

                ClassStatus buff = Statuses.Find(attacker, "vc_buff");
                int now = buff != null ? buff.RuneHits : 0;
                if (now >= before)
                {
                    return;
                }

                inRider = true;
                try
                {
                    EffectVisuals.Hit(__instance, attacker, "spirit", bonus * RiderShare, false);
                }
                finally
                {
                    inRider = false;
                }
            }
        }

        /// <summary>
        /// Gloss adds rune charges. Linger adds sleep time. Other classes are left alone.
        /// </summary>
        [HarmonyPatch(typeof(Statuses), nameof(Statuses.FromSkill))]
        public static class EncRuneAndSleep
        {
            /// <summary>
            /// Extends an enchanter rune or an enchanter sleep after the status is written.
            /// </summary>
            /// <param name="character">The character who received the status.</param>
            /// <param name="name">The status id, such as vc_sleep.</param>
            /// <param name="skill">The skill that caused the status. Null does nothing.</param>
            /// <param name="__result">The status that was applied, or null when the icon waits a frame.</param>
            public static void Postfix(Character character, string name, SkillDef skill, ClassStatus __result)
            {
                if (skill == null || skill.ClassId != "enchanter")
                {
                    return;
                }

                if (__result == null)
                {
                    if (skill.Button == "rune" && IsEnchanter(Player.m_localPlayer) && SkillMath.Stat(Player.m_localPlayer, "encRune") > 0f)
                    {
                        glossWait = true;
                    }

                    return;
                }

                NoteRune(__result, character, skill);
                if (name == "vc_sleep")
                {
                    NoteSleep(__result, skill);
                }
            }
        }

        /// <summary>
        /// Applies Gloss if the rune icon had to wait a frame before the status existed.
        /// </summary>
        [HarmonyPatch(typeof(Statuses), nameof(Statuses.Flush))]
        public static class EncRuneFlush
        {
            /// <summary>
            /// Adds the extra rune charges once the delayed status is on the enchanter.
            /// </summary>
            public static void Postfix()
            {
                if (!glossWait)
                {
                    return;
                }

                glossWait = false;
                Player player = Player.m_localPlayer;
                if (!IsEnchanter(player) || SkillMath.Stat(player, "encRune") <= 0f)
                {
                    return;
                }

                ClassStatus buff = Statuses.Find(player, "vc_buff");
                if (buff != null && buff.RuneHits == 4)
                {
                    buff.RuneHits += GlossCharges;
                }
            }
        }
    }

    /// <summary>
    /// Slows one creature's swings for a few seconds, then removes itself.
    /// </summary>
    public sealed class EnchanterArms : MonoBehaviour
    {
        /// <summary>How long the slow swings last.</summary>
        public float Seconds = 8f;

        /// <summary>Attack-clip multiplier. 0.62 is slower. Never a full stop.</summary>
        public float SwingMul = 0.62f;

        /// <summary>Player id of the enchanter who applied this. 0 is ignored.</summary>
        public long CasterId;

        private float age;

        /// <summary>Starts the timer over when the same slow is applied again.</summary>
        public void Restart()
        {
            age = 0f;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age < Seconds)
            {
                return;
            }

            Destroy(this);
        }
    }

    /// <summary>
    /// Removes the charmed copy after the hold ends.
    /// </summary>
    public sealed class EnchanterCopy : MonoBehaviour
    {
        /// <summary>Seconds before the copy pops.</summary>
        public float Seconds = 8f;

        private float age;

        /// <summary>Starts the timer over when Entrance is cast again on the same copy.</summary>
        public void Restart()
        {
            age = 0f;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age < Seconds)
            {
                return;
            }

            if (ZNetScene.instance != null)
            {
                ZNetScene.instance.Destroy(gameObject);
                return;
            }

            Destroy(gameObject);
        }
    }
}
