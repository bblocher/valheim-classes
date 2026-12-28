using System.Reflection;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Shaman casts that the shared skill switch does not already perform.
    /// Sickness stacks and jumps. Chill always hits harder than Spirit Bolt, and a slowed foe takes more.
    /// Heavy Hands and Torpor cut attack speed on Malaise. Pulse Rite makes the totem slow and heal together.
    /// </summary>
    public static class ShamanKit
    {
        private const float LookReach = 28f;

        // A slowed foe takes this much of Chill's hit. The unslowed hit is already above Spirit Bolt.
        private const float SlowedChill = 1.25f;

        /// <summary>
        /// Poisons the foe you are looking at. Casting again stacks it, and the poison hops to a nearby foe.
        /// </summary>
        /// <param name="player">The shaman casting Sickness. Null fails the cast.</param>
        /// <param name="skill">The Sickness row. Null fails the cast.</param>
        /// <returns>True when the poison landed.</returns>
        [ClassCast("shasick")]
        public static bool Sickness(Player player, SkillDef skill)
        {
            ShamanRefuse.Clear();
            if (player == null || skill == null)
            {
                return false;
            }

            Character target = Foe(player);
            if (target == null)
            {
                EffectVisuals.Say(player, "No target.");
                ShamanRefuse.Mark();
                return false;
            }

            ShamanSickness sick = target.GetComponent<ShamanSickness>();
            if (sick == null)
            {
                sick = target.gameObject.AddComponent<ShamanSickness>();
            }

            int stacks = sick.Begin(player, skill);
            Vector3 from = player.transform.position + (Vector3.up * 1.2f);
            EffectVisuals.ShowShot(from, target.transform.position + Vector3.up, "poison", false);
            EffectVisuals.Flash(target.transform.position, "poison", 3f);
            if (stacks <= 1)
            {
                EffectVisuals.Say(player, "The sickness takes hold.");
            }
            else
            {
                EffectVisuals.Say(player, "The sickness stacks to " + stacks + ".");
            }

            return true;
        }

        /// <summary>
        /// Hits your target with frost. The hit is always the full amount, which is above Spirit Bolt.
        /// A foe that is already slowed takes more and stays slowed longer. A boss takes the full hit and only a light slow.
        /// </summary>
        /// <param name="player">The shaman casting Chill. Null fails the cast.</param>
        /// <param name="skill">The Chill row. Null fails the cast.</param>
        /// <returns>True when the frost landed.</returns>
        [ClassCast("shafrost")]
        public static bool Chill(Player player, SkillDef skill)
        {
            ShamanRefuse.Clear();
            if (player == null || skill == null)
            {
                return false;
            }

            Character target = Foe(player);
            if (target == null)
            {
                EffectVisuals.Say(player, "No target.");
                ShamanRefuse.Mark();
                return false;
            }

            bool boss = SkillCast.Boss(target);
            ClassStatus slow = Statuses.Find(target, "vc_slow");
            bool slowed = slow != null && slow.GetRemaningTime() > 0.2f;
            float damage = Spell(player, skill, skill.A);
            if (boss)
            {
                if (!slowed)
                {
                    SkillCast.ApplySlow(target, 0.8f, 4f, 0.06f, skill);
                }
            }
            else if (slowed)
            {
                damage *= SlowedChill;
                slow.m_ttl += 4f;
            }
            else
            {
                SkillCast.ApplySlow(target, 0.75f, 4f, 0.08f, skill);
            }

            Vector3 from = player.transform.position + (Vector3.up * 1.2f);
            EffectVisuals.ShowShot(from, target.transform.position + Vector3.up, "frost", false);
            EffectVisuals.Hit(target, player, "frost", damage, true);
            return true;
        }

        /// <summary>
        /// Spell damage for a shaman hit, scaled the same way as other eitr spells.
        /// </summary>
        /// <param name="player">The caster. Null uses the raw amount.</param>
        /// <param name="skill">The skill being cast. Null skips the elemental factor.</param>
        /// <param name="amount">The catalog amount before level and armor.</param>
        /// <returns>The hit amount before the target's resists.</returns>
        public static float Spell(Player player, SkillDef skill, float amount)
        {
            if (player == null)
            {
                return amount;
            }

            float intel = 1f + (Progress.AttributePoints(player, "int") * 0.003f);
            float spell = 1f + SkillMath.Stat(player, "spell");
            return amount * SkillMath.Power(player) * SkillMath.Growth(player) * spell * intel * NatureSkill.Factor(player) * ElementalSkill.For(player, skill);
        }

        private static Character Foe(Player player)
        {
            if (player == null)
            {
                return null;
            }

            Character target = SkillCast.LookedCharacter(player, LookReach);
            if (target == null || target.IsDead() || SkillCast.FriendlyTo(player, target))
            {
                return null;
            }

            return target;
        }
    }

    /// <summary>
    /// Poison that stacks on one body, then hops to a nearby foe and leaves a short weaker trace behind.
    /// </summary>
    public class ShamanSickness : MonoBehaviour
    {
        private Character host;
        private long casterId;
        private int stacks;
        private float dps;
        private string skillId = string.Empty;
        private bool hopping;
        private float phaseEnd;
        private float nextJump;
        private float tick;
        private bool spentDeath;

        /// <summary>
        /// Puts the shaman's sickness on this body, or adds a stack when it is already here.
        /// </summary>
        /// <param name="player">The shaman who cast it.</param>
        /// <param name="skill">The Sickness row, used for damage, duration, and the icon.</param>
        /// <returns>The stack count after this cast, from 1 to 4.</returns>
        public int Begin(Player player, SkillDef skill)
        {
            host = GetComponent<Character>();
            bool same = player != null && casterId == player.GetPlayerID() && Time.time < phaseEnd;
            if (same)
            {
                stacks = Mathf.Min(ShamanSicknessCap(), stacks + 1);
            }
            else
            {
                stacks = 1;
            }

            casterId = player != null ? player.GetPlayerID() : 0L;
            dps = ShamanKit.Spell(player, skill, skill != null ? skill.A : 3.5f);
            skillId = skill != null ? skill.Id : string.Empty;
            hopping = true;
            float seconds = skill != null && skill.B > 1f ? skill.B : 12f;
            phaseEnd = Time.time + seconds;
            nextJump = Time.time + JumpGap();
            tick = 0f;
            spentDeath = false;
            Show();
            return stacks;
        }

        /// <summary>
        /// Moves the hopping sickness onto this body and keeps the time it had left.
        /// </summary>
        /// <param name="from">The body the sickness is leaving. Null does nothing.</param>
        /// <param name="seconds">Seconds of sickness still left to carry over.</param>
        public void Receive(ShamanSickness from, float seconds)
        {
            if (from == null)
            {
                return;
            }

            host = GetComponent<Character>();
            casterId = from.Caster();
            stacks = from.Stacks();
            dps = from.Dps();
            skillId = from.Skill();
            hopping = true;
            phaseEnd = Time.time + Mathf.Max(2f, seconds);
            nextJump = Time.time + JumpGap();
            tick = 0f;
            spentDeath = false;
            Show();
        }

        /// <summary>
        /// The player id that owns this sickness.
        /// </summary>
        /// <returns>The caster id, or 0 when the cast had no player.</returns>
        public long Caster()
        {
            return casterId;
        }

        /// <summary>
        /// How many stacks are on this body.
        /// </summary>
        /// <returns>The stack count.</returns>
        public int Stacks()
        {
            return stacks;
        }

        /// <summary>
        /// Damage of one stack before the stack multiplier.
        /// </summary>
        /// <returns>Poison damage for one tick of one stack.</returns>
        public float Dps()
        {
            return dps;
        }

        /// <summary>
        /// Catalog id of the cast that started this sickness.
        /// </summary>
        /// <returns>The skill id, or empty when the row was missing.</returns>
        public string Skill()
        {
            return skillId;
        }

        /// <summary>
        /// True when this body still holds the hopping sickness rather than the short trace.
        /// </summary>
        /// <returns>True when the sickness can still jump from here.</returns>
        public bool Hopping()
        {
            return hopping && Time.time < phaseEnd;
        }

        private void Update()
        {
            if (host == null)
            {
                host = GetComponent<Character>();
            }

            if (host == null)
            {
                End();
                return;
            }

            if (host.IsDead())
            {
                if (hopping && !spentDeath)
                {
                    spentDeath = true;
                    TryJump(true);
                }

                End();
                return;
            }

            if (Time.time >= phaseEnd)
            {
                End();
                return;
            }

            if (ZNet.instance != null && !ZNet.instance.IsServer())
            {
                return;
            }

            tick += Time.deltaTime;
            if (tick >= 1f)
            {
                tick -= 1f;
                Pay();
            }

            if (hopping && Time.time >= nextJump)
            {
                nextJump = Time.time + JumpGap();
                TryJump(false);
            }
        }

        private void TryJump(bool dying)
        {
            float left = phaseEnd - Time.time;
            if (!dying && left < 1.5f)
            {
                return;
            }

            Character next = Nearest(host, JumpReach());
            if (next == null)
            {
                return;
            }

            float carry = dying ? Mathf.Max(left, 4f) : left;
            ShamanSickness dest = next.GetComponent<ShamanSickness>();
            if (dest == null)
            {
                dest = next.gameObject.AddComponent<ShamanSickness>();
            }

            dest.Receive(this, carry);
            hopping = false;
            phaseEnd = Time.time + 3f;
            nextJump = Time.time + 999f;
            EffectVisuals.ShowShot(host.transform.position + Vector3.up, next.transform.position + Vector3.up, "poison", false);
            EffectVisuals.Flash(next.transform.position, "poison", 2.5f);
            Show();
        }

        private void Pay()
        {
            if (host == null || dps <= 0f)
            {
                return;
            }

            float mul = StackMul(stacks);
            if (!hopping)
            {
                mul *= 0.5f;
            }

            Player caster = null;
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player != null && player.GetPlayerID() == casterId)
                    {
                        caster = player;
                        break;
                    }
                }
            }

            EffectVisuals.Hit(host, caster, "poison", dps * mul, false);
        }

        private void Show()
        {
            if (host == null)
            {
                return;
            }

            float left = phaseEnd - Time.time;
            if (left < 0.2f)
            {
                left = 0.2f;
            }

            SkillDef skill = string.IsNullOrEmpty(skillId) ? null : SkillCatalog.Find(skillId);
            long id = casterId;
            Statuses.FromSkill(host, "vc_shasick", "poison", left, stacks, skill, true, delegate (ClassStatus status)
            {
                status.DotDps = 0f;
                status.CasterId = id;
                status.Token = "poison";
            });
        }

        private void End()
        {
            if (host != null)
            {
                Statuses.Clear(host, "vc_shasick");
            }

            Destroy(this);
        }

        private static Character Nearest(Character from, float radius)
        {
            if (from == null)
            {
                return null;
            }

            Character bestFresh = null;
            float freshDist = radius;
            Character bestAny = null;
            float anyDist = radius;
            System.Collections.Generic.List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == from || foe.IsDead() || foe is Player || foe.IsTamed())
                {
                    continue;
                }

                if (foe.GetFaction() == Character.Faction.Players)
                {
                    continue;
                }

                float dist = Vector3.Distance(from.transform.position, foe.transform.position);
                if (dist > radius)
                {
                    continue;
                }

                if (dist < anyDist)
                {
                    anyDist = dist;
                    bestAny = foe;
                }

                ShamanSickness other = foe.GetComponent<ShamanSickness>();
                if ((other == null || !other.Hopping()) && dist <= freshDist)
                {
                    freshDist = dist;
                    bestFresh = foe;
                }
            }

            return bestFresh != null ? bestFresh : bestAny;
        }

        private static float StackMul(int count)
        {
            int n = count < 1 ? 1 : count;
            return 2f - Mathf.Pow(0.5f, n - 1);
        }

        private static int ShamanSicknessCap()
        {
            return 4;
        }

        private static float JumpGap()
        {
            return 4f;
        }

        private static float JumpReach()
        {
            return 8f;
        }
    }

    /// <summary>
    /// Replaces the stock totem pulse once Pulse Rite is learned, so every beat both slows and heals.
    /// </summary>
    public class ShamanTotemBeat : MonoBehaviour
    {
        private long ownerId;
        private string skillId = string.Empty;
        private float radius = 8f;
        private float wait;

        /// <summary>
        /// Takes over this totem's pulse. The stock pulse is turned off so it does not trade heal and slow.
        /// </summary>
        /// <param name="owner">The shaman who planted the totem.</param>
        /// <param name="skill">The totem row. Its radius is used when the placed pulse has none.</param>
        /// <param name="pulse">The stock pulse on this object. It is disabled.</param>
        public void Begin(Player owner, SkillDef skill, TotemPulse pulse)
        {
            ownerId = owner != null ? owner.GetPlayerID() : 0L;
            skillId = skill != null ? skill.Id : string.Empty;
            radius = pulse != null && pulse.Radius > 1f ? pulse.Radius : (skill != null ? skill.A : 8f);
            wait = 0.4f;
            if (pulse != null)
            {
                pulse.enabled = false;
            }
        }

        private void Update()
        {
            wait -= Time.deltaTime;
            if (wait > 0f)
            {
                return;
            }

            wait = 2f;
            Player owner = null;
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player != null && player.GetPlayerID() == ownerId)
                    {
                        owner = player;
                        break;
                    }
                }
            }

            if (owner == null || ClassSave.GetClassId(owner) != "shaman")
            {
                return;
            }

            SkillDef skill = string.IsNullOrEmpty(skillId) ? null : SkillCatalog.Find(skillId);
            float heal = 4f + SkillMath.Stat(owner, "pulseHeal");
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player ally = GameRefs.Players[i];
                    if (ally == null || ally.IsDead())
                    {
                        continue;
                    }

                    if (Vector3.Distance(transform.position, ally.transform.position) <= radius)
                    {
                        ally.Heal(heal, true);
                    }
                }
            }

            if (skill != null)
            {
                System.Collections.Generic.List<Character> all = Character.GetAllCharacters();
                for (int i = 0; i < all.Count; i++)
                {
                    Character foe = all[i];
                    if (foe == null || foe.IsDead() || foe is Player || SkillCast.FriendlyTo(owner, foe))
                    {
                        continue;
                    }

                    if (Vector3.Distance(transform.position, foe.transform.position) > radius)
                    {
                        continue;
                    }

                    float speed = SkillCast.Boss(foe) ? Mathf.Lerp(0.7f, 1f, 0.45f) : 0.7f;
                    ClassStatus slow = Statuses.Find(foe, "vc_slow");
                    if (slow != null && slow.SpeedMul <= speed + 0.02f && slow.GetRemaningTime() > 1.5f)
                    {
                        continue;
                    }

                    SkillCast.ApplySlow(foe, 0.7f, 3.2f, 0.1f, skill);
                }
            }

            EffectVisuals.Flash(transform.position, "green", radius);
        }
    }

    /// <summary>
    /// After Malaise lands, Heavy Hands and Torpor cut how often that foe swings.
    /// </summary>
    [HarmonyPatch(typeof(SkillCast), "Slow")]
    public static class ShamanSlowPatch
    {
        /// <summary>
        /// Writes the attack-speed cut onto slows Malaise just applied.
        /// </summary>
        /// <param name="player">The caster. Ignored unless they are a shaman using Malaise.</param>
        /// <param name="skill">The slow row that just ran. Torpor is the level 80 row of the same button.</param>
        public static void Postfix(Player player, SkillDef skill)
        {
            if (player == null || skill == null || ClassSave.GetClassId(player) != "shaman" || skill.Button != "malaise")
            {
                return;
            }

            float cut = SkillMath.Stat(player, "attackCut");
            if (skill.Level >= 80)
            {
                cut = Mathf.Max(cut, 0.45f);
            }

            if (cut <= 0.001f)
            {
                return;
            }

            float reach = skill.Arg != null && skill.Arg.IndexOf("area") >= 0 ? 12f : 36f;
            System.Collections.Generic.List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe.IsDead() || foe is Player || SkillCast.FriendlyTo(player, foe))
                {
                    continue;
                }

                if (Vector3.Distance(player.transform.position, foe.transform.position) > reach)
                {
                    continue;
                }

                ClassStatus slow = Statuses.Find(foe, "vc_slow");
                if (slow == null || slow.GetRemaningTime() < slow.m_ttl - 0.8f)
                {
                    continue;
                }

                float attack = SkillCast.Boss(foe) ? cut * 0.4f : cut;
                slow.AttackSpeedAdd = -attack;
                slow.CasterId = player.GetPlayerID();
            }
        }
    }

    /// <summary>
    /// Stretches a slowed creature's attack interval while a shaman's attack-speed cut is on it.
    /// The base interval is remembered on the creature so the stretch is undone when the slow ends.
    /// </summary>
    [HarmonyPatch(typeof(MonsterAI), "UpdateAI")]
    public static class ShamanAttackRatePatch
    {
        /// <summary>
        /// Lengthens the attack interval for this think when the creature is under a shaman slow that cuts attack speed.
        /// </summary>
        /// <param name="__instance">The creature AI that is about to pick an attack.</param>
        public static void Prefix(MonsterAI __instance)
        {
            if (__instance == null)
            {
                return;
            }

            Character foe = __instance.GetComponent<Character>();
            if (foe == null)
            {
                foe = __instance.GetComponentInParent<Character>();
            }

            if (foe == null || foe is Player)
            {
                return;
            }

            ZNetView view = GameRefs.View(foe);
            if (view != null && view.IsValid() && !view.IsOwner())
            {
                return;
            }

            float scale = IntervalScale(foe);
            ShamanAttackPace pace = __instance.GetComponent<ShamanAttackPace>();
            if (scale <= 1.01f)
            {
                if (pace != null)
                {
                    __instance.m_minAttackInterval = pace.BaseInterval;
                }

                return;
            }

            if (pace == null)
            {
                pace = __instance.gameObject.AddComponent<ShamanAttackPace>();
                pace.BaseInterval = __instance.m_minAttackInterval;
            }

            float stretched = pace.BaseInterval * scale;
            if (stretched < 0.4f)
            {
                stretched = 0.4f;
            }

            __instance.m_minAttackInterval = stretched;
        }

        private static float IntervalScale(Character foe)
        {
            ClassStatus slow = Statuses.Find(foe, "vc_slow");
            if (slow == null || slow.AttackSpeedAdd >= -0.001f || slow.CasterId == 0)
            {
                return 1f;
            }

            Player caster = null;
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player != null && player.GetPlayerID() == slow.CasterId)
                    {
                        caster = player;
                        break;
                    }
                }
            }

            if (caster == null || ClassSave.GetClassId(caster) != "shaman")
            {
                return 1f;
            }

            float rate = 1f + slow.AttackSpeedAdd;
            if (rate < 0.35f)
            {
                rate = 0.35f;
            }

            return 1f / rate;
        }
    }

    /// <summary>
    /// Remembers a creature's attack interval before a shaman slow stretches it.
    /// </summary>
    public class ShamanAttackPace : MonoBehaviour
    {
        /// <summary>
        /// The interval this creature had before the slow, in seconds.
        /// </summary>
        public float BaseInterval;
    }

    /// <summary>
    /// Heavy Air softens blows from foes standing near a shaman. Drawn Steel adds frost when a slowed foe is swung at.
    /// </summary>
    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    public static class ShamanHitPatch
    {
        /// <summary>
        /// Cuts a nearby foe's hit, and adds frost to a player's swing when the foe is slowed and a shaman is close.
        /// </summary>
        /// <param name="__instance">The character taking the hit.</param>
        /// <param name="hit">The hit about to land. Null does nothing.</param>
        public static void Prefix(Character __instance, HitData hit)
        {
            if (hit == null || __instance == null || ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            if (EffectVisuals.IsClassHit(hit.m_statusEffectHash))
            {
                return;
            }

            Character source = hit.GetAttacker();
            if (source == null)
            {
                return;
            }

            Player attacker = source as Player;
            if (attacker == null)
            {
                float burden = 0f;
                if (GameRefs.Players != null)
                {
                    for (int i = 0; i < GameRefs.Players.Count; i++)
                    {
                        Player player = GameRefs.Players[i];
                        if (player == null || player.IsDead() || ClassSave.GetClassId(player) != "shaman")
                        {
                            continue;
                        }

                        if (Vector3.Distance(player.transform.position, source.transform.position) > 10f)
                        {
                            continue;
                        }

                        float value = SkillMath.Stat(player, "burden");
                        if (value > burden)
                        {
                            burden = value;
                        }
                    }
                }

                if (burden > 0f)
                {
                    float cut = burden;
                    if (cut > 0.45f)
                    {
                        cut = 0.45f;
                    }

                    hit.ApplyModifier(1f - cut);
                }

                return;
            }

            ClassStatus slow = Statuses.Find(__instance, "vc_slow");
            if (slow == null)
            {
                return;
            }

            float frost = 0f;
            if (GameRefs.Players != null)
            {
                for (int i = 0; i < GameRefs.Players.Count; i++)
                {
                    Player player = GameRefs.Players[i];
                    if (player == null || player.IsDead() || ClassSave.GetClassId(player) != "shaman")
                    {
                        continue;
                    }

                    if (Vector3.Distance(player.transform.position, attacker.transform.position) > 20f)
                    {
                        continue;
                    }

                    float value = SkillMath.Stat(player, "slowFrost");
                    if (value > frost)
                    {
                        frost = value;
                    }
                }
            }

            if (frost > 0f)
            {
                hit.m_damage.m_frost += frost;
            }
        }
    }

    /// <summary>
    /// When Pulse Rite is learned, the planted totem pulses slow and heal together instead of alternating.
    /// </summary>
    [HarmonyPatch(typeof(SkillCast), "Totem")]
    public static class ShamanTotemPatch
    {
        /// <summary>
        /// Attaches the combined pulse when the planter is a shaman with Pulse Rite.
        /// </summary>
        /// <param name="player">The caster. Ignored unless they are a shaman.</param>
        /// <param name="skill">The totem row that was just placed.</param>
        public static void Postfix(Player player, SkillDef skill)
        {
            if (player == null || skill == null || ClassSave.GetClassId(player) != "shaman")
            {
                return;
            }

            if (SkillMath.Stat(player, "pulseHeal") <= 0f)
            {
                return;
            }

            Vector3 at = player.transform.position + player.transform.forward;
            TotemPulse[] pulses = Object.FindObjectsByType<TotemPulse>(FindObjectsSortMode.None);
            TotemPulse best = null;
            float bestDist = 3f;
            for (int i = 0; i < pulses.Length; i++)
            {
                TotemPulse pulse = pulses[i];
                if (pulse == null || pulse.OwnerId != player.GetPlayerID())
                {
                    continue;
                }

                float dist = Vector3.Distance(pulse.transform.position, at);
                if (dist < bestDist)
                {
                    best = pulse;
                    bestDist = dist;
                }
            }

            if (best == null || best.GetComponent<ShamanTotemBeat>() != null)
            {
                return;
            }

            ShamanTotemBeat beat = best.gameObject.AddComponent<ShamanTotemBeat>();
            beat.Begin(player, skill, best);
        }
    }

    /// <summary>
    /// A failed shaman cast must not spend eitr. The shared switch still marks the cast as landed, so this clears that mark.
    /// </summary>
    [HarmonyPatch(typeof(SkillCast), "Finish")]
    public static class ShamanRefusePatch
    {
        private static FieldInfo acceptedField;

        /// <summary>
        /// Clears the landed flag for a shaman cast that already reported it failed.
        /// </summary>
        /// <param name="player">The caster finishing the skill.</param>
        /// <param name="skill">The skill that just resolved.</param>
        public static void Prefix(Player player, SkillDef skill)
        {
            if (!ShamanRefuse.Take())
            {
                return;
            }

            if (player == null || skill == null || ClassSave.GetClassId(player) != "shaman")
            {
                return;
            }

            if (skill.Op != "shasick" && skill.Op != "shafrost")
            {
                return;
            }

            if (acceptedField == null)
            {
                acceptedField = AccessTools.Field(typeof(SkillCast), "accepted");
            }

            if (acceptedField != null)
            {
                acceptedField.SetValue(null, false);
            }
        }
    }

    /// <summary>
    /// Holds the one-cast flag that a failed Sickness or Chill set, so the finisher can see it.
    /// </summary>
    public static class ShamanRefuse
    {
        private static bool refuse;

        /// <summary>
        /// Drops a failure flag left over from an earlier cast.
        /// </summary>
        public static void Clear()
        {
            refuse = false;
        }

        /// <summary>
        /// Marks the cast that is resolving as a failure that should not spend.
        /// </summary>
        public static void Mark()
        {
            refuse = true;
        }

        /// <summary>
        /// Reads and clears the failure flag.
        /// </summary>
        /// <returns>True when the cast in progress already failed.</returns>
        public static bool Take()
        {
            if (!refuse)
            {
                return false;
            }

            refuse = false;
            return true;
        }
    }
}
