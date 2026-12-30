using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Plate-tank casts and the passives that change them.
    /// Challenge is re-applied while it lasts, because a monster target scan replaces a one-shot taunt.
    /// </summary>
    public static class WarriorKit
    {
        internal static void CollectDownedTimer(long id, System.Collections.Generic.Dictionary<string, float> timers)
        {
            float value;
            if (nextRally.TryGetValue(id, out value))
            {
                timers["@rally"] = value;
            }
        }

        internal static void WriteDownedTimer(long id, float value)
        {
            nextRally[id] = value;
        }

        /// <summary>Status id for the planted line. Block, Challenge, and this row are the held line.</summary>
        public const string HoldStatus = "vc_warhold";

        private const string ChallengeStatus = "vc_challenge";
        private const float BashReach = 2.1f;
        private const float BashConeDot = 0.72f;
        private const string GongArmorStatus = "vc_gong_armor";
        private const float GongArmorDuration = 12f;
        private const float TauntPulse = 1.25f;
        private const float RallyGap = 4f;
        private const float RallyReach = 8f;
        private const float PhalanxReach = 8f;
        private const float CleaveReach = 3.2f;
        private const float StaggerKept = 0.2f;

        private static readonly Dictionary<long, float> nextTaunt = new Dictionary<long, float>();
        private static readonly Dictionary<long, float> nextRally = new Dictionary<long, float>();
        private static int splashDepth;

        /// <summary>
        /// Shielding Gong range: 3 m at level 17, scaling linearly to 20 m at level 80.
        /// </summary>
        public static float GongRange(Player player)
        {
            int level = player == null ? 17 : Progress.GetLevel(player);
            float t = Mathf.Clamp01((level - 17f) / (80f - 17f));
            return Mathf.Lerp(3f, 20f, t);
        }

        /// <summary>
        /// Shielding Gong ally armor share: 15% of Sentinel's armor at level 17, scaling linearly to 65% at level 80.
        /// </summary>
        public static float GongArmorRatio(Player player)
        {
            int level = player == null ? 17 : Progress.GetLevel(player);
            float t = Mathf.Clamp01((level - 17f) / (80f - 17f));
            return Mathf.Lerp(0.15f, 0.65f, t);
        }

        /// <summary>
        /// Shielding Gong cooldown: 60 s at level 17, scaling linearly to 15 s at level 80.
        /// </summary>
        internal static float GongCooldown(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 17;
            float t = Mathf.Clamp01((level - 17f) / (80f - 17f));
            return Mathf.Lerp(60f, 15f, t);
        }

        /// <summary>
        /// Immovable (L5, button brace): knockback taken while blocking reduced 10% at L5 to 100% at L80.
        /// </summary>
        internal static float ImmovableReduction(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 5;
            float t = Mathf.Clamp01((level - 5f) / (80f - 5f));
            return Mathf.Lerp(0.10f, 1.0f, t);
        }

        /// <summary>
        /// Impact Reduction (L27, button shieldwall): knockback enemies take when hitting your blocking shield
        /// reduced 10% at L27 to 100% at L80.
        /// </summary>
        internal static float ImpactReductionFraction(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 27;
            float t = Mathf.Clamp01((level - 27f) / (80f - 27f));
            return Mathf.Lerp(0.10f, 1.0f, t);
        }

        /// <summary>
        /// True Tenacity (L29, button shieldoath): stagger bar limit increased by 3% at L29 + 1% per level after.
        /// </summary>
        internal static float TrueTenacityBonus(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 29;
            return 0.03f + (0.01f * Mathf.Max(0, level - 29));
        }

        /// <summary>
        /// Hardened Valor (L33, button living): chance to negate damage and stagger from an incoming enemy hit,
        /// scaling linearly from 0.05% at level 33 to 10% at level 80.
        /// </summary>
        internal static float HardenedValorChance(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 33;
            float t = Mathf.Clamp01((level - 33f) / (80f - 33f));
            return Mathf.Lerp(0.0005f, 0.10f, t);
        }

        private static int valorFrame = -1;
        private static Player valorPlayer;
        private static bool valorResult;

        internal static bool TryHardenedValor(Character victim, HitData hit)
        {
            Player player = victim as Player;
            if (player == null || hit == null || player != Player.m_localPlayer || player.IsDead())
            {
                return false;
            }

            if (valorFrame == Time.frameCount && valorPlayer == player)
            {
                return valorResult;
            }

            if (hit.GetTotalDamage() <= 0f || SkillMath.Stat(player, "hardenedValor") <= 0f)
            {
                return false;
            }

            Character attacker = hit.GetAttacker();
            bool enemyAttack = (attacker != null && attacker != player && !(attacker is Player))
                || hit.m_hitType == HitData.HitType.EnemyHit;
            if (!enemyAttack)
            {
                return false;
            }

            bool negated = UnityEngine.Random.value < HardenedValorChance(player);
            valorFrame = Time.frameCount;
            valorPlayer = player;
            valorResult = negated;
            if (negated)
            {
                hit.m_staggerMultiplier = 0f;
                EffectVisuals.Flash(player.GetCenterPoint(), "gold", 2.4f);
            }

            return negated;
        }

        [System.ThreadStatic]
        private static Player activeImpactBlocker;

        [System.ThreadStatic]
        private static Character activeImpactAttacker;

        internal static void BeginImpactBlock(Player blocker, Character attacker)
        {
            if (blocker != null && attacker != null && SkillMath.Stat(blocker, "impactReduction") > 0f)
            {
                activeImpactBlocker = blocker;
                activeImpactAttacker = attacker;
            }
            else
            {
                activeImpactBlocker = null;
                activeImpactAttacker = null;
            }
        }

        internal static void EndImpactBlock()
        {
            activeImpactBlocker = null;
            activeImpactAttacker = null;
        }

        internal static bool FilterPushbackForce(Character target, ref float pushForce)
        {
            if (target == null || pushForce <= 0f)
            {
                return true;
            }

            // Impact Reduction: reduce knockback enemies take when they hit the Sentinel's blocking shield.
            if (target == activeImpactAttacker && activeImpactBlocker != null)
            {
                float keep = 1f - ImpactReductionFraction(activeImpactBlocker);
                pushForce *= Mathf.Clamp01(keep);
                return pushForce > 0.001f;
            }

            // Immovable: reduce knockback the Sentinel takes from all attacks while blocking.
            Player player = target as Player;
            if (player != null && player.IsBlocking() && SkillMath.Stat(player, "immovable") > 0f)
            {
                float keep = 1f - ImmovableReduction(player);
                pushForce *= Mathf.Clamp01(keep);
                return pushForce > 0.001f;
            }

            return true;
        }

        /// <summary>
        /// Strikes the shield (or claps dual shields together) to sound a metallic gong, taunting
        /// foes in range and granting nearby allies a temporary armor bonus based on the Sentinel's armor.
        /// </summary>
        [ClassCast("wargong")]
        public static bool WarGong(Player player, SkillDef skill)
        {
            if (!IsWarrior(player) || skill == null)
            {
                return false;
            }

            if (!HoldingShield(player))
            {
                EffectVisuals.Say(player, "You need a shield.");
                return false;
            }

            float range = GongRange(player);
            float tauntSeconds = SkillMath.Lasting(player, skill);
            ShieldingGongEffect.Play(player, range);

            SkillCast.Taunt(player, range, player);
            Statuses.FromSkill(player, ChallengeStatus, "armor", tauntSeconds, 1f, skill, true);
            nextTaunt[player.GetPlayerID()] = Time.time + TauntPulse;

            float sentinelArmor = player.GetBodyArmor();
            float ratio = GongArmorRatio(player);
            float allyArmor = Mathf.Max(0f, sentinelArmor * ratio);
            if (allyArmor > 0.1f && GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player ally = GameRefs.Players[i];
                    if (ally == null || ally == player || ally.IsDead() || DownedBody.IsDowned(ally) || GameRefs.IsDummy(ally))
                    {
                        continue;
                    }

                    if (Vector3.Distance(ally.transform.position, player.transform.position) > range)
                    {
                        continue;
                    }

                    Statuses.FromSkill(ally, GongArmorStatus, "armor", GongArmorDuration, allyArmor, skill, true, delegate (ClassStatus status)
                    {
                        status.ArmorAdd = allyArmor;
                    });
                    EffectVisuals.Flash(ally.transform.position, "gold", 2.2f);
                }
            }

            return true;
        }

        /// <summary>
        /// Slams the shield into the foe you are looking at. Punish makes that hit harder and staggers.
        /// </summary>
        /// <param name="player">The warrior casting Bash. Null does nothing.</param>
        /// <param name="skill">The Bash row. Its catalog number is the blunt hit before strength and level.</param>
        /// <returns>True when the shield hit landed.</returns>
        [ClassCast("warbash")]
        public static bool WarBash(Player player, SkillDef skill)
        {
            if (!IsWarrior(player) || skill == null)
            {
                return false;
            }

            if (!HoldingShield(player))
            {
                EffectVisuals.Say(player, "You need a shield.");
                return false;
            }

            Character initialTarget;
            LookBashFoe(player, BashReach, out initialTarget);

            float damage = Strike(player, skill.A > 0f ? skill.A : 10f);
            float punish = SkillMath.Stat(player, "warbash");
            if (punish > 0f)
            {
                damage *= 1f + punish;
            }

            ShieldBashSwing.Play(player, delegate ()
            {
                if (player == null || player.IsDead())
                {
                    return;
                }

                Character target;
                if (!LookBashFoe(player, BashReach, out target))
                {
                    if (initialTarget != null && !initialTarget.IsDead()
                        && Vector3.Distance(player.transform.position, initialTarget.transform.position) <= BashReach + 1.0f)
                    {
                        target = initialTarget;
                    }
                }

                if (target == null)
                {
                    EffectVisuals.Flash(player.transform.position + (Vector3.up * 1.2f) + (player.GetLookDir() * 1.2f), "blunt", 1.5f);
                    return;
                }

                EffectVisuals.Hit(target, player, "blunt", damage, true);
                ShieldClang.Play(target.GetCenterPoint(), ClassAudio.IsLocalPlayer(player));
                if (punish > 0f && !target.IsDead())
                {
                    Shove(player, target, skill);
                }
            });

            return true;
        }

        /// <summary>
        /// Activates Retaliate: for 5 seconds, absorbs a level-scaled fraction of incoming hits
        /// before they reach the player or shield, then releases all stored damage as a 5 m blunt burst.
        /// </summary>
        [ClassCast("warriposte")]
        public static bool WarRiposte(Player player, SkillDef skill)
        {
            return RetaliateEffect.Begin(player, skill);
        }

        /// <summary>
        /// Hits the ground. Foes around you take blunt damage and move slower. A boss only slows a little.
        /// </summary>
        /// <param name="player">The warrior casting Slam. Null does nothing.</param>
        /// <param name="skill">The Slam row. A is the blunt hit, B is the radius.</param>
        /// <returns>True when the slam landed.</returns>
        [ClassCast("warslam")]
        public static bool WarSlam(Player player, SkillDef skill)
        {
            if (!IsWarrior(player) || skill == null)
            {
                return false;
            }

            float radius = ClampRadius(skill.B, 5f);
            float damage = Strike(player, skill.A > 0f ? skill.A : 22f);
            List<Character> foes = FoesAround(player, player.transform.position, radius);
            for (int i = 0; i < foes.Count; i++)
            {
                Character foe = foes[i];
                EffectVisuals.Hit(foe, player, "blunt", damage, false);
                if (foe != null && !foe.IsDead())
                {
                    SlowFoe(foe, skill, SkillCast.Boss(foe));
                }
            }

            EffectVisuals.Flash(player.transform.position, "blunt", radius + 1f);
            return true;
        }

        /// <summary>
        /// Plants the warrior. For a short time hits hurt less and a raised shield covers more.
        /// </summary>
        /// <param name="player">The warrior casting Hold the Line. Null does nothing.</param>
        /// <param name="skill">The Hold the Line row. A is the damage cut before level, B is the seconds.</param>
        /// <returns>True when the plant landed.</returns>
        [ClassCast("warline")]
        public static bool WarLine(Player player, SkillDef skill)
        {
            if (!IsWarrior(player) || skill == null)
            {
                return false;
            }

            float mild = SkillMath.GrowthMild(player);
            float cut = (skill.A > 0f ? skill.A : 0.2f) * mild;
            if (cut > 0.4f)
            {
                cut = 0.4f;
            }

            float block = 0.1f * mild;
            if (block > 0.25f)
            {
                block = 0.25f;
            }

            float seconds = skill.B > 0f ? skill.B : 8f;
            Statuses.FromSkill(player, HoldStatus, "shield", seconds, cut, skill, true, delegate (ClassStatus status)
            {
                status.DamageCut = cut;
                status.BlockAdd = block;
            });
            EffectVisuals.Flash(player.transform.position, "shield", 3f);
            EffectVisuals.Say(player, "You hold the line.");
            return true;
        }

        /// <summary>
        /// Crosses to a downed ally and stands between them and the nearest foe. Foes turn onto the warrior.
        /// </summary>
        /// <param name="player">The warrior casting To the Front. Null does nothing.</param>
        /// <param name="skill">The To the Front row. A is the reach, B is how long the call and the armor last.</param>
        /// <returns>True when the warrior crossed to a downed ally.</returns>
        [ClassCast("warfront")]
        public static bool WarFront(Player player, SkillDef skill)
        {
            if (!IsWarrior(player) || skill == null)
            {
                return false;
            }

            if (player.IsDead() || player.IsTeleporting())
            {
                EffectVisuals.Say(player, "You cannot cross there.");
                return false;
            }

            float reach = skill.A > 0f ? skill.A : 18f;
            Player ally = NearestDowned(player, reach);
            if (ally == null)
            {
                EffectVisuals.Say(player, "No one is down in reach.");
                return false;
            }

            Vector3 body = DownedBody.BodyPosition(ally);
            Vector3 toward = ThreatFrom(player, body);
            float gap = toward.magnitude;
            if (gap < 0.05f)
            {
                toward = player.transform.forward;
                gap = 3f;
            }

            Vector3 flat = toward / gap;
            float step = gap > 2.6f ? 2.2f : Mathf.Max(1.15f, gap * 0.55f);
            Vector3 dest = Grounded(body + (flat * step));
            Step(player, dest, Quaternion.LookRotation(flat));

            float seconds = skill.B > 0f ? skill.B : 8f;
            float armor = 16f * SkillMath.Power(player) * SkillMath.Growth(player);
            Statuses.FromSkill(player, "vc_buff", "armor", seconds, armor, skill, true, delegate (ClassStatus status)
            {
                status.ArmorAdd = armor;
            });

            SkillDef call = SkillMath.Best(player, "challenge");
            Statuses.FromSkill(player, ChallengeStatus, "armor", seconds, 1f, call != null ? call : skill, true);
            float radius = call != null && call.Op == "wargong" ? GongRange(player) : (call != null && call.A > 0f ? call.A : 12f);
            SkillCast.Taunt(player, radius, player);
            nextTaunt[player.GetPlayerID()] = Time.time + TauntPulse;
            EffectVisuals.Flash(dest, "gold", 3f);
            EffectVisuals.Say(player, "You step in front of them.");
            return true;
        }

        /// <summary>
        /// True when this player is a warrior.
        /// </summary>
        /// <param name="player">The player to test. Null is not a warrior.</param>
        /// <returns>True when the saved class id is warrior.</returns>
        public static bool IsWarrior(Player player)
        {
            return player != null && ClassSave.GetClassId(player) == "warrior";
        }

        internal static void NoteBlock(Player player)
        {
            if (!IsWarrior(player))
            {
                return;
            }

            Rally(player);
        }

        private static bool Holding(Player player)
        {
            if (player == null)
            {
                return false;
            }

            if (player.IsBlocking() || Statuses.Has(player, ChallengeStatus) || Statuses.Has(player, HoldStatus))
            {
                return true;
            }

            return false;
        }

        private static void Rally(Player player)
        {
            if (SkillMath.Stat(player, "warally") <= 0f || GameRefs.Players == null)
            {
                return;
            }

            long id = player.GetPlayerID();
            float at;
            if (nextRally.TryGetValue(id, out at) && Time.time < at)
            {
                return;
            }

            float amount = 8f * SkillMath.GrowthMild(player);
            bool healed = false;
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player ally = GameRefs.Players[i];
                if (ally == null || ally == player || ally.IsDead() || GameRefs.IsDummy(ally) || DownedBody.IsDowned(ally))
                {
                    continue;
                }

                if (Vector3.Distance(ally.transform.position, player.transform.position) > RallyReach)
                {
                    continue;
                }

                ally.Heal(amount, true);
                healed = true;
            }

            if (healed)
            {
                nextRally[id] = Time.time + RallyGap;
            }
        }

        internal static void Retarget(Player player)
        {
            if (!IsWarrior(player) || player.IsDead() || DownedBody.IsDowned(player))
            {
                return;
            }

            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            long id = player.GetPlayerID();
            if (!Statuses.Has(player, ChallengeStatus))
            {
                nextTaunt.Remove(id);
                return;
            }

            float at;
            if (!nextTaunt.TryGetValue(id, out at))
            {
                // The cast just pointed them. The next pass is soon, before a target scan replaces it.
                nextTaunt[id] = Time.time + 0.4f;
                return;
            }

            if (Time.time < at)
            {
                return;
            }

            nextTaunt[id] = Time.time + TauntPulse;
            SkillDef call = SkillMath.Best(player, "challenge");
            float radius = call != null && call.Op == "wargong" ? GongRange(player) : (call != null && call.A > 0f ? call.A : 12f);
            // A monster target scan replaces a one-shot taunt, so the call is applied again while it lasts.
            SkillCast.Taunt(player, radius, player);
        }

        internal static void CutIncoming(Player player, HitData hit)
        {
            if (!IsWarrior(player) || hit == null)
            {
                return;
            }

            ClassStatus hold = Statuses.Find(player, HoldStatus);
            if (hold != null && hold.DamageCut > 0f)
            {
                float cut = hold.DamageCut > 0.45f ? 0.45f : hold.DamageCut;
                hit.ApplyModifier(1f - cut);
            }

            if (!player.IsBlocking())
            {
                return;
            }

            float anchor = SkillMath.Stat(player, "waranchor");
            if (anchor <= 0f)
            {
                return;
            }

            if (anchor > 0.3f)
            {
                anchor = 0.3f;
            }

            hit.ApplyModifier(1f - anchor);
        }

        internal static void ShareHit(Player ally, HitData hit)
        {
            if (ally == null || hit == null || hit.m_toolTier == 99 || GameRefs.Players == null)
            {
                return;
            }

            Character source = hit.GetAttacker();
            if (source is Player)
            {
                return;
            }

            float total = hit.GetTotalDamage();
            if (total < 2f)
            {
                return;
            }

            Player guard = null;
            float best = PhalanxReach + 0.01f;
            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (!IsWarrior(other) || other == ally || other.IsDead() || GameRefs.IsDummy(other) || DownedBody.IsDowned(other))
                {
                    continue;
                }

                if (!Statuses.Has(other, ChallengeStatus) || SkillMath.Stat(other, "warshare") <= 0f)
                {
                    continue;
                }

                float dist = Vector3.Distance(other.transform.position, ally.transform.position);
                if (dist < best)
                {
                    best = dist;
                    guard = other;
                }
            }

            if (guard == null)
            {
                return;
            }

            float share = SkillMath.Stat(guard, "warshare");
            if (share > 0.4f)
            {
                share = 0.4f;
            }

            if (share < 0.05f)
            {
                return;
            }

            hit.ApplyModifier(1f - share);
            EffectVisuals.Hit(guard, source, "blunt", total * share, false);
        }

        internal static void Cleave(Player attacker, Character victim, HitData hit)
        {
            if (splashDepth > 0 || !IsWarrior(attacker) || victim == null || hit == null || hit.m_toolTier == 99)
            {
                return;
            }

            if (SkillMath.Stat(attacker, "warunyield") <= 0f || !Holding(attacker))
            {
                return;
            }

            float splash = hit.GetTotalDamage() * 0.4f;
            if (splash < 1f)
            {
                return;
            }

            splashDepth++;
            try
            {
                List<Character> foes = FoesAround(attacker, victim.transform.position, CleaveReach);
                for (int i = 0; i < foes.Count; i++)
                {
                    Character foe = foes[i];
                    if (foe == null || foe == victim)
                    {
                        continue;
                    }

                    EffectVisuals.Hit(foe, attacker, "blunt", splash, false);
                }
            }
            finally
            {
                splashDepth--;
            }
        }

        internal static void AddBlock(Player player, HitData hit)
        {
            if (!IsWarrior(player) || hit == null)
            {
                return;
            }

            ClassStatus hold = Statuses.Find(player, HoldStatus);
            if (hold == null || hold.BlockAdd <= 0f)
            {
                return;
            }

            float extra = hold.BlockAdd > 0.25f ? 0.25f : hold.BlockAdd;
            hit.ApplyModifier(1f - extra);
        }

        internal static void KeepFeet(Player player, ref float use)
        {
            if (!IsWarrior(player) || SkillMath.Stat(player, "warunyield") <= 0f || !Holding(player))
            {
                return;
            }

            use *= StaggerKept;
        }

        private static float Strike(Player player, float amount)
        {
            float strength = 1f + (Progress.AttributePoints(player, "str") * 0.003f);
            return amount * SkillMath.Power(player) * SkillMath.Growth(player) * strength;
        }

        private static void Shove(Player player, Character foe, SkillDef skill)
        {
            if (foe == null || foe.IsDead())
            {
                return;
            }

            if (SkillCast.Boss(foe))
            {
                SlowFoe(foe, skill, true);
                return;
            }

            Vector3 away = foe.transform.position - player.transform.position;
            away.y = 0.2f;
            if (away.sqrMagnitude < 0.04f)
            {
                away = player.transform.forward;
            }

            foe.Stagger(away.normalized * 18f);
        }

        private static void SlowFoe(Character foe, SkillDef skill, bool boss)
        {
            float speed = boss ? 0.72f : 0.55f;
            float seconds = boss ? 3f : 4f;
            Statuses.FromSkill(foe, "vc_slow", "slow", seconds, 1f - speed, skill, true, delegate (ClassStatus status)
            {
                status.SpeedMul = speed;
            });
        }

        private static bool HoldingShield(Player player)
        {
            ItemDrop.ItemData left = player.LeftItem;
            if (left != null && left.m_shared != null && left.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield)
            {
                return true;
            }

            ItemDrop.ItemData right = player.RightItem;
            return right != null && right.m_shared != null && right.m_shared.m_itemType == ItemDrop.ItemData.ItemType.Shield;
        }

        private static bool LookBashFoe(Player player, float range, out Character target)
        {
            target = null;
            List<Character> all = Character.GetAllCharacters();
            if (all == null)
            {
                return false;
            }

            Vector3 origin = player.transform.position;
            Vector3 look = player.GetLookDir();
            Vector3 flatFwd = new Vector3(look.x, 0f, look.z);
            if (flatFwd.sqrMagnitude < 0.001f)
            {
                flatFwd = player.transform.forward;
                flatFwd.y = 0f;
            }

            flatFwd.Normalize();
            float bestScore = float.MaxValue;
            for (int i = 0; i < all.Count; i++)
            {
                Character c = all[i];
                if (c == null || c == player || c.IsDead() || SkillCast.FriendlyTo(player, c))
                {
                    continue;
                }

                Vector3 delta = c.transform.position - origin;
                float dist = delta.magnitude;
                if (dist > range)
                {
                    continue;
                }

                Vector3 flatDelta = new Vector3(delta.x, 0f, delta.z);
                float flatDist = flatDelta.magnitude;
                if (flatDist > 0.15f)
                {
                    float dot = Vector3.Dot(flatFwd, flatDelta / flatDist);
                    if (dot < BashConeDot)
                    {
                        continue;
                    }
                }

                float score = dist;
                if (score < bestScore)
                {
                    bestScore = score;
                    target = c;
                }
            }

            return target != null;
        }

        private static bool LookFoe(Player player, float range, out Character target)
        {
            target = null;
            RaycastHit[] hits = Physics.SphereCastAll(player.GetEyePoint(), 0.35f, player.GetLookDir(), Mathf.Max(range + 8f, 16f));
            System.Array.Sort(hits, delegate (RaycastHit a, RaycastHit b)
            {
                return a.distance.CompareTo(b.distance);
            });

            float wall = -1f;
            Character foe = null;
            float foeDist = 0f;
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

                    foe = character;
                    foeDist = hit.distance;
                    break;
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

            if (foe == null || (wall >= 0f && wall + 1.25f < foeDist))
            {
                return false;
            }

            float body = Vector3.Distance(player.transform.position, foe.transform.position);
            if (foeDist > range || body > range + 2.25f)
            {
                return false;
            }

            target = foe;
            return true;
        }

        private static List<Character> FoesAround(Player player, Vector3 pos, float radius)
        {
            List<Character> list = new List<Character>();
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe.IsDead() || SkillCast.FriendlyTo(player, foe))
                {
                    continue;
                }

                if (Vector3.Distance(pos, foe.transform.position) <= radius)
                {
                    list.Add(foe);
                }
            }

            return list;
        }

        private static Player NearestDowned(Player player, float reach)
        {
            Player best = null;
            float bestDist = reach;
            if (GameRefs.Players == null)
            {
                return null;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player other = GameRefs.Players[i];
                if (other == null || other == player || !DownedBody.IsDowned(other))
                {
                    continue;
                }

                float dist = Vector3.Distance(player.transform.position, DownedBody.BodyPosition(other));
                if (dist <= bestDist)
                {
                    bestDist = dist;
                    best = other;
                }
            }

            return best;
        }

        private static Vector3 ThreatFrom(Player player, Vector3 body)
        {
            Character foe = null;
            float best = 18f;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character candidate = all[i];
                if (candidate == null || candidate.IsDead() || SkillCast.FriendlyTo(player, candidate))
                {
                    continue;
                }

                float dist = Vector3.Distance(body, candidate.transform.position);
                if (dist < best)
                {
                    best = dist;
                    foe = candidate;
                }
            }

            Vector3 toward = foe != null ? foe.transform.position - body : player.transform.position - body;
            toward.y = 0f;
            return toward;
        }

        private static Vector3 Grounded(Vector3 point)
        {
            RaycastHit floor;
            int mask = LayerMask.GetMask("terrain", "static_solid", "Default", "piece");
            if (Physics.Raycast(point + (Vector3.up * 3f), Vector3.down, out floor, 8f, mask, QueryTriggerInteraction.Ignore))
            {
                point.y = floor.point.y + 0.15f;
            }

            return point;
        }

        // TeleportTo fades the screen and locks movement. A short step only moves the body.
        private static void Step(Player player, Vector3 dest, Quaternion rot)
        {
            Rigidbody body = player.GetComponent<Rigidbody>();
            player.transform.position = dest;
            player.transform.rotation = rot;
            if (body != null)
            {
                body.position = dest;
                body.rotation = rot;
            }

            player.SetVelocity(Vector3.zero);
            Physics.SyncTransforms();
        }

        private static float ClampRadius(float catalog, float fallback)
        {
            float radius = catalog > 0f ? catalog : fallback;
            if (radius < 2f)
            {
                return 2f;
            }

            if (radius > 5.5f)
            {
                return 5.5f;
            }

            return radius;
        }
    }

    /// <summary>
    /// Warrior hit changes: the planted line, Anchor, Phalanx, and Unyielding's cleave.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    public static class WarriorDamagePatch
    {
        /// <summary>
        /// Cuts a warrior's incoming hit, moves part of an ally's hit onto a challenging warrior, and splashes a held swing.
        /// </summary>
        /// <param name="__instance">The character taking the hit.</param>
        /// <param name="hit">The hit about to land. Null does nothing.</param>
        public static void Prefix(Character __instance, HitData hit)
        {
            if (__instance == null || hit == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            Player victim = __instance as Player;
            if (victim != null)
            {
                WarriorKit.CutIncoming(victim, hit);
            }

            if (hit.m_toolTier == 99)
            {
                return;
            }

            if (victim != null)
            {
                WarriorKit.ShareHit(victim, hit);
            }

            Player attacker = hit.GetAttacker() as Player;
            if (attacker != null)
            {
                WarriorKit.Cleave(attacker, __instance, hit);
            }
        }
    }

    /// <summary>
    /// Notes a warrior's successful block and adds the planted line's extra shield coverage.
    /// </summary>
    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.BlockAttack))]
    public static class WarriorBlockPatch
    {
        /// <summary>
        /// Covers more of the hit while Hold the Line is up.
        /// </summary>
        /// <param name="__instance">The humanoid raising a block.</param>
        /// <param name="hit">The hit being blocked. Null does nothing.</param>
        public static void Prefix(Humanoid __instance, HitData hit)
        {
            WarriorKit.AddBlock(__instance as Player, hit);
        }

        /// <summary>
        /// Remembers a block that held, and heals a nearby ally when Rally is learned.
        /// </summary>
        /// <param name="__instance">The humanoid that tried to block.</param>
        /// <param name="__result">True when the block held.</param>
        public static void Postfix(Humanoid __instance, bool __result)
        {
            if (!__result)
            {
                return;
            }

            WarriorKit.NoteBlock(__instance as Player);
        }
    }

    /// <summary>
    /// Keeps a warrior's feet while they are blocking, challenged, or holding the line, once Unyielding is learned.
    /// </summary>
    [HarmonyPatch(typeof(SEMan), nameof(SEMan.ModifyStagger))]
    public static class WarriorStaggerPatch
    {
        /// <summary>
        /// Leaves a small fraction of the stagger while the line is held.
        /// </summary>
        /// <param name="__instance">The status manager of the character being staggered.</param>
        /// <param name="use">The stagger amount the game is about to apply.</param>
        public static void Postfix(SEMan __instance, ref float use)
        {
            WarriorKit.KeepFeet(PassiveHooks.PlayerOf(__instance), ref use);
        }
    }

    /// <summary>
    /// Puts Challenge's targets back on the warrior while that call is still up.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.Update))]
    public static class WarriorTauntPatch
    {
        /// <summary>
        /// Re-applies the warrior taunt on a short pulse. A one-shot call loses to the monster target scan.
        /// </summary>
        /// <param name="__instance">The player whose update is running.</param>
        public static void Postfix(Player __instance)
        {
            WarriorKit.Retarget(__instance);
        }
    }

    [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.BlockAttack))]
    internal static class WarriorImpactBlockTrackPatch
    {
        private static void Prefix(Humanoid __instance, Character attacker)
        {
            WarriorKit.BeginImpactBlock(__instance as Player, attacker);
        }

        private static void Finalizer()
        {
            WarriorKit.EndImpactBlock();
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.ApplyPushback), typeof(HitData))]
    internal static class WarriorPushbackHitPatch
    {
        private static bool Prefix(Character __instance, HitData hit)
        {
            if (hit == null)
            {
                return true;
            }

            return WarriorKit.FilterPushbackForce(__instance, ref hit.m_pushForce);
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.ApplyPushback), typeof(Vector3), typeof(float))]
    internal static class WarriorPushbackVecPatch
    {
        private static bool Prefix(Character __instance, ref float pushForce)
        {
            return WarriorKit.FilterPushbackForce(__instance, ref pushForce);
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    internal static class WarriorHardenedValorPatch
    {
        [HarmonyPriority(Priority.First)]
        private static bool Prefix(Character __instance, HitData hit)
        {
            return !WarriorKit.TryHardenedValor(__instance, hit);
        }
    }

    [HarmonyPatch(typeof(Character), nameof(Character.GetStaggerTreshold))]
    internal static class WarriorTrueTenacityPatch
    {
        private static void Postfix(Character __instance, ref float __result)
        {
            Player player = __instance as Player;
            if (player != null && SkillMath.Stat(player, "trueTenacity") > 0f)
            {
                __result *= 1f + WarriorKit.TrueTenacityBonus(player);
            }
        }
    }
}
