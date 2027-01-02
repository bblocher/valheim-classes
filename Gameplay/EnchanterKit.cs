using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Enchanter cast handlers: Weight, Echo, concentration-based mind-control Entrance,
    /// cast AoE buffs (Clarity, Haste, Invigorate), Linger sleep extension, and scaling math.
    /// </summary>
    public static class EnchanterKit
    {
        /// <summary>Status id for Enchanter cast AoE Clarity (eitr regeneration).</summary>
        public const string ClarityStatus = "vc_enc_clarity";

        /// <summary>Status id for Enchanter cast AoE Haste (attack speed).</summary>
        public const string HasteStatus = "vc_enc_haste";

        /// <summary>Status id for Enchanter cast AoE Invigorate (stamina regeneration).</summary>
        public const string VigorStatus = "vc_enc_vigor";

        /// <summary>Status id for Enchanter concentration mind control (Entrance).</summary>
        public const string MindControlStatus = "vc_enc_charm";

        private const string ArmsName = "vc_enc_arms";
        private const float WeightRadius = 8f;
        private const float BuffRadius = 20f;
        private const float CharmReach = 22f;
        private const float EchoReach = 22f;
        private const float LingerSeconds = 4f;
        private const float LevelSharePerLevel = 1f / 79f;
        // Keeps utility effects and durations sensible when both multipliers reach 2.
        internal const float UtilityTune = 0.75f;
        private const float SwingFloor = 0.5f;
        private const float BreakTickSeconds = 4f;

        /// <summary>
        /// Concentration cost of Entrance: base 50, decreases slightly and equally with level and Enchantment skill,
        /// and is further reduced by the level 54 Dominion passive (encConc).
        /// </summary>
        /// <param name="level">Enchanter class level.</param>
        /// <param name="enchantment">Enchantment skill level (0 to 100).</param>
        /// <param name="dominionStat">Dominion passive value (0 or ~0.25).</param>
        /// <returns>Concentration meter cost per mind-controlled target.</returns>
        internal static float EntranceConcentrationCost(int level, float enchantment, float dominionStat)
        {
            float lvlDrop = LevelProgress(level) * 7f;
            float skillDrop = Mathf.Clamp01(enchantment / 100f) * 7f;
            float cost = Mathf.Max(30f, 50f - lvlDrop - skillDrop);
            if (dominionStat > 0f)
            {
                float scaled = DominionReduction(level, enchantment, dominionStat);
                cost *= Mathf.Clamp(1f - scaled, 0.35f, 1f);
            }

            return Mathf.Max(18f, cost);
        }

        /// <summary>
        /// Initial apply success chance for Entrance (0.40 to 0.95), scaled by level, Enchantment skill, and Charisma.
        /// </summary>
        /// <param name="level">Enchanter class level.</param>
        /// <param name="enchantment">Enchantment skill level (0 to 100).</param>
        /// <param name="charisma">Bought Charisma points (0 to 100).</param>
        /// <returns>Probability between 0.35 and 1, depending on Charisma.</returns>
        internal static float EntranceApplyChance(int level, float enchantment, int charisma)
        {
            float lvlTerm = LevelProgress(level) * 0.20f;
            float skillTerm = Mathf.Clamp01(enchantment / 100f) * 0.20f;
            float chaTerm = Mathf.Clamp(charisma, 0, 100) * 0.0025f;
            // Charisma can raise the usual 95% limit to 100%.
            float cap = chaTerm > 0f ? Mathf.Min(1f, 0.95f + chaTerm) : 0.95f;
            return Mathf.Clamp(0.55f + lvlTerm + skillTerm + chaTerm, 0.35f, cap);
        }

        /// <summary>
        /// Per-tick (every 4 s) chance that Entrance breaks early, reduced by level, Enchantment skill, and Charisma.
        /// </summary>
        /// <param name="level">Enchanter class level.</param>
        /// <param name="enchantment">Enchantment skill level (0 to 100).</param>
        /// <param name="charisma">Bought Charisma points (0 to 100).</param>
        /// <returns>Per-tick break probability between 0.02 and 0.18.</returns>
        internal static float EntranceBreakChancePerTick(int level, float enchantment, int charisma)
        {
            float lvlDrop = LevelProgress(level) * 0.05f;
            float skillDrop = Mathf.Clamp01(enchantment / 100f) * 0.05f;
            float chaDrop = Mathf.Clamp(charisma, 0, 100) * 0.001f;
            return Mathf.Clamp(0.16f - lvlDrop - skillDrop - chaDrop, 0.02f, 0.18f);
        }

        /// <summary>
        /// Maximum duration of Entrance in seconds, scaled by level, Enchantment skill, and Charisma.
        /// </summary>
        /// <param name="level">Enchanter class level.</param>
        /// <param name="enchantment">Enchantment skill level (0 to 100).</param>
        /// <param name="charisma">Bought Charisma points (0 to 100).</param>
        /// <param name="baseSeconds">Catalog base duration in seconds.</param>
        /// <returns>Duration in seconds.</returns>
        internal static float EntranceDuration(int level, float enchantment, int charisma, float baseSeconds)
        {
            float baseDur = baseSeconds > 1f ? baseSeconds : 45f;
            float lvlMult = 1f + LevelProgress(level);
            float skillMult = 1f + Mathf.Clamp01(enchantment / 100f);
            float chaMult = CharismaDuration(charisma);
            return baseDur * UtilityTune * lvlMult * skillMult * chaMult;
        }

        /// <summary>Each Charisma point adds 1% duration to Enchanter Mesmerize and Mind Control, up to double at 100.</summary>
        internal static float CharismaDuration(int charisma)
        {
            return 1f + (Mathf.Clamp(charisma, 0, 100) * 0.01f);
        }

        internal static float SleepDuration(Player player, float baseSeconds)
        {
            if (player == null)
            {
                return baseSeconds * UtilityTune;
            }

            float seconds = baseSeconds * UtilityScale(player) * CharismaDuration(Progress.AttributePoints(player, "cha"));
            if (SkillMath.Stat(player, "encSleep") > 0f)
            {
                seconds += LingerSeconds * UtilityScale(player);
            }
            return seconds;
        }

        /// <summary>
        /// Number of Rune weapon-hit charges granted by an Enchanter: 3 base, scaling with class level and Enchantment skill up to 16.
        /// </summary>
        /// <param name="level">Enchanter class level.</param>
        /// <param name="enchantment">Enchantment skill level (0 to 100).</param>
        /// <returns>Charge count from 4 to 16.</returns>
        internal static int RuneCharges(int level, float enchantment)
        {
            float levelShare = 1f + (Mathf.Max(1, level) - 1) * LevelSharePerLevel;
            float skillMul = 1f + Mathf.Clamp01(enchantment / 100f);
            return Mathf.Clamp(Mathf.RoundToInt(3f * levelShare * skillMul), 3, 16);
        }

        /// <summary>
        /// Returns Rune charges for the casting player (4 for non-Enchanters, scaled for Enchanters).
        /// </summary>
        /// <param name="player">The casting player.</param>
        /// <returns>Rune hit charge count.</returns>
        internal static int RuneChargesFor(Player player)
        {
            if (!IsEnchanter(player))
            {
                return 4;
            }

            return RuneCharges(Progress.GetLevel(player), EnchantmentSkill.Level(player));
        }

        /// <summary>
        /// Slows foes around the Enchanter. Their swings slow too. Spawns VFX around the caster and on every affected foe.
        /// </summary>
        /// <param name="player">The Enchanter casting Weight. Null fails the cast.</param>
        /// <param name="skill">The Weight row. Its A is move speed and its B is seconds.</param>
        /// <returns>True when the cast completes.</returns>
        [ClassCast("encweight")]
        public static bool Weight(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            float factor = skill.A > 0f && skill.A < 1f ? skill.A : 0.55f;
            float baseSec = skill.B > 1f ? skill.B : 8f;
            float seconds = baseSec * UtilityScale(player);
            float swingSlow = WeightSwing(player);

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
                float move = boss ? 0.6f : factor;
                float time = boss ? Mathf.Max(3f, seconds * 0.75f) : seconds;
                float cut = boss ? 0.1f : 0.16f;
                SkillCast.ApplySlow(foe, move, time, cut, skill);
                HoldArms(foe, player, time, boss ? 0.84f : swingSlow);
                EffectVisuals.Flash(foe.transform.position, "slow", 2.5f);
                EnchanterVfx.AttachWeightTargetVfx(foe, time);
                slowed++;
            }

            EffectVisuals.Flash(player.transform.position, "slow", WeightRadius);
            EnchanterVfx.SpawnWeightCastVfx(player, WeightRadius);
            ClericSummons.PlaySfx(player.transform.position, true, 0.8f, "sfx_staff_elder_cast", "sfx_demister_start");
            EnchantmentSkill.Train(player, slowed > 0 ? 1.0f : 0.5f);
            EffectVisuals.Say(player, skill.Name + ".");
            return true;
        }

        /// <summary>
        /// Hits the target with arcane damage scaled by class level and Enchantment. Sleeping or slowed foes take more.
        /// </summary>
        /// <param name="player">The Enchanter casting Echo.</param>
        /// <param name="skill">The Echo skill row.</param>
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
                return SkillCast.MissClassAttack(player, skill, "arcane");
            }

            float hit = skill.A * SkillMath.Power(player) * PowerScale(player);
            if (Statuses.Has(target, "vc_sleep") || Statuses.Has(target, "vc_slow") || Statuses.Has(target, ArmsName))
            {
                hit *= 1.5f;
            }

            EffectVisuals.Hit(target, player, "arcane", hit, false);
            EchoVisual.Launch(player.transform.position + (Vector3.up * 1.2f), target.transform.position + Vector3.up, target);
            EnchantmentSkill.Train(player, 1.0f);
            return true;
        }

        /// <summary>
        /// Casts Clarity: AoE buff increasing eitr regeneration for the Enchanter and nearby allies.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Clarity skill row.</param>
        /// <returns>True when cast.</returns>
        [ClassCast("encclarity")]
        public static bool Clarity(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            float bonus = ClarityBonus(player, skill);
            float seconds = BuffDuration(player, skill);
            ApplyAoEBuff(player, skill, ClarityStatus, "eitr", seconds, bonus,
                delegate (ClassStatus s) { s.EitrRegenAdd = bonus; },
                new Color(0.45f, 0.78f, 1f, 0.85f),
                new Color(0.62f, 0.35f, 1f, 0.65f));
            return true;
        }

        /// <summary>
        /// Casts Haste: AoE buff increasing attack speed for the Enchanter and nearby allies.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Haste skill row.</param>
        /// <returns>True when cast.</returns>
        [ClassCast("enchaste")]
        public static bool Haste(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            float bonus = HasteBonus(player, skill);
            float seconds = BuffDuration(player, skill);
            ApplyAoEBuff(player, skill, HasteStatus, "haste", seconds, bonus,
                delegate (ClassStatus s) { s.AttackSpeedAdd = bonus; },
                new Color(1f, 0.82f, 0.38f, 0.85f),
                new Color(0.75f, 0.42f, 1f, 0.65f));
            return true;
        }

        /// <summary>
        /// Casts Invigorate: AoE buff increasing stamina regeneration for the Enchanter and nearby allies.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Invigorate skill row.</param>
        /// <returns>True when cast.</returns>
        [ClassCast("encvigor")]
        public static bool Invigorate(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            float bonus = VigorBonus(player, skill);
            float seconds = BuffDuration(player, skill);
            float perSecond = VigorPerSecond(player);
            ApplyAoEBuff(player, skill, VigorStatus, "stamina", seconds, bonus,
                delegate (ClassStatus s) { s.StaminaRegenAdd = bonus; s.StaminaPerSecond = perSecond; },
                new Color(0.45f, 0.96f, 0.52f, 0.85f),
                new Color(0.95f, 0.88f, 0.35f, 0.65f));
            return true;
        }

        internal static float ClarityBonus(Player player, SkillDef skill)
        {
            float baseVal = skill != null && skill.A > 0f ? skill.A : 0.40f;
            return player == null ? baseVal * UtilityTune : baseVal * UtilityScale(player);
        }

        internal static float HasteBonus(Player player, SkillDef skill)
        {
            float baseVal = skill != null && skill.A > 0f ? skill.A : 0.20f;
            return player == null ? baseVal * UtilityTune : baseVal * UtilityScale(player);
        }

        internal static float VigorBonus(Player player, SkillDef skill)
        {
            float baseVal = skill != null && skill.A > 0f ? skill.A : 0.40f;
            return player == null ? baseVal * UtilityTune : baseVal * UtilityScale(player);
        }

        internal static float BuffDuration(Player player, SkillDef skill)
        {
            float baseSec = skill != null && skill.B > 1f ? skill.B : 90f;
            return player == null ? baseSec * UtilityTune : baseSec * UtilityScale(player);
        }

        /// <summary>
        /// Enchantment skill multiplier: 1 at skill 0, plus 1 percent per skill point, 2 at skill 100.
        /// </summary>
        /// <param name="player">The Enchanter. Null returns 1.</param>
        /// <returns>Multiplier from 1 to 2.</returns>
        internal static float SkillMultiplier(Player player)
        {
            return 1f + Mathf.Clamp01(EnchantmentSkill.Level(player) / 100f);
        }

        /// <summary>
        /// Class-level multiplier, equal to the Enchantment skill multiplier at the maximum.
        /// </summary>
        /// <param name="player">The caster. Null returns 1.</param>
        /// <returns>1 at level 1 and 2 at level 80.</returns>
        internal static float LevelShare(Player player)
        {
            int level = player != null ? Progress.GetLevel(player) : 1;
            return 1f + LevelProgress(level);
        }

        /// <summary>Class-level progress from 0 at level 1 to 1 at level 80.</summary>
        /// <param name="level">The class level.</param>
        /// <returns>Progress from 0 to 1.</returns>
        internal static float LevelProgress(int level)
        {
            return Mathf.Clamp01((level - 1) * LevelSharePerLevel);
        }

        /// <summary>Combined scale for buffs, stamina restoration, and control durations, with a retuned base.</summary>
        /// <param name="player">The caster. Null uses the tuned base value.</param>
        /// <returns>Utility multiplier.</returns>
        internal static float UtilityScale(Player player)
        {
            return UtilityTune * (player == null ? 1f : PowerScale(player));
        }

        /// <summary>Dominion's reduction to Mind Control concentration.</summary>
        /// <param name="level">The Enchanter's class level.</param>
        /// <param name="enchantment">Enchantment skill level.</param>
        /// <param name="dominionStat">Dominion passive value.</param>
        /// <returns>Reduction from 0 to 0.65.</returns>
        internal static float DominionReduction(int level, float enchantment, float dominionStat)
        {
            float scale = (1f + LevelProgress(level)) * (1f + Mathf.Clamp01(enchantment / 100f));
            return Mathf.Clamp(dominionStat * 0.65f * scale, 0f, 0.65f);
        }

        private static float WeightSwing(Player player)
        {
            float scale = player == null ? 1f : PowerScale(player);
            return Mathf.Clamp(0.64f - ((scale - 1f) * 0.04f), SwingFloor, 0.64f);
        }

        /// <summary>Maximum creatures Mass Mind Control can seize. Level and Enchantment each add up to two.</summary>
        /// <param name="level">The Enchanter's class level.</param>
        /// <param name="enchantment">Enchantment skill level.</param>
        /// <returns>Creature limit from 2 to 6.</returns>
        internal static int MassControlLimit(int level, float enchantment)
        {
            float extra = 2f * LevelProgress(level) + 2f * Mathf.Clamp01(enchantment / 100f);
            return Mathf.Clamp(2 + Mathf.FloorToInt(extra + 0.5f), 2, 6);
        }

        /// <summary>
        /// Combined Enchanter spell scale: class-level multiplier times the Enchantment multiplier.
        /// </summary>
        /// <param name="player">The caster.</param>
        /// <returns>Power multiplier.</returns>
        internal static float PowerScale(Player player)
        {
            return LevelShare(player) * SkillMultiplier(player);
        }

        /// <summary>
        /// Stamina restored each second by Invigorate, including while moving or fighting.
        /// </summary>
        /// <param name="player">The Enchanter who cast Invigorate.</param>
        /// <returns>Stamina per second.</returns>
        internal static float VigorPerSecond(Player player)
        {
            return 2f * UtilityScale(player);
        }

        private static void ApplyAoEBuff(
            Player caster,
            SkillDef skill,
            string statusName,
            string token,
            float seconds,
            float power,
            System.Action<ClassStatus> bind,
            Color primary,
            Color accent)
        {
            Vector3 origin = caster.transform.position;
            List<Player> players = GameRefs.Players;
            for (int i = 0; i < players.Count; i++)
            {
                Player ally = players[i];
                if (ally == null || ally.IsDead())
                {
                    continue;
                }

                if (ally != caster && Vector3.Distance(origin, ally.transform.position) > BuffRadius)
                {
                    continue;
                }

                Statuses.FromSkill(ally, statusName, token, seconds, power, skill, true, bind);
                EnchanterVfx.SpawnAllyBuffBurst(ally, primary, accent);
            }

            EnchanterVfx.SpawnAoEBuffVfx(origin, BuffRadius, primary, accent);
            ClericSummons.PlaySfx(origin, true, 0.85f, "sfx_staff_elder_cast", "sfx_demister_start");
            EnchantmentSkill.Train(caster, 1.0f);
            EffectVisuals.Say(caster, skill.Name + ".");
        }

        /// <summary>
        /// Concentration-based mind control (Entrance): seizes a non-boss creature so it fights for the Enchanter.
        /// May fail to apply or break early on periodic ticks; level, Enchantment, and Charisma improve success,
        /// resistance to breaking, and duration.
        /// </summary>
        /// <param name="player">The Enchanter casting Entrance.</param>
        /// <param name="skill">The Entrance skill row.</param>
        /// <returns>True when the cast attempt is executed.</returns>
        [ClassCast("enccharm")]
        public static bool Entrance(Player player, SkillDef skill)
        {
            if (!IsEnchanter(player) || skill == null)
            {
                return Miss(player, "Nothing happens.");
            }

            bool tooFar;
            Character target = Foe(player, CharmReach, out tooFar);
            if (target == null)
            {
                return Miss(player, tooFar ? "Too far away." : "No target.");
            }

            if (SkillCast.Boss(target))
            {
                return Miss(player, "Mind Control does not work on bosses.");
            }

            EnchanterMindControl existing = target.GetComponent<EnchanterMindControl>();
            if (existing != null && !existing.StillHeld())
            {
                existing.ForceClear();
                existing = null;
            }

            if (existing != null || (target.IsTamed() && target.m_faction == Character.Faction.Players && target.GetComponent<EnchanterMindControl>() != null))
            {
                return Miss(player, "That creature is already controlled.");
            }

            if (target.IsTamed() && target.GetComponent<EnchanterMindControl>() == null && target.m_faction == Character.Faction.Players)
            {
                return Miss(player, "That creature is already controlled.");
            }

            int level = Progress.GetLevel(player);
            float enc = EnchantmentSkill.Level(player);
            int cha = Progress.AttributePoints(player, "cha");
            float concCost = EntranceConcentrationCost(level, enc, SkillMath.Stat(player, "encConc"));

            if (Concentration.Meter(player) + concCost >= Concentration.MeterMax)
            {
                return Miss(player, "Not enough concentration.");
            }

            ClericSummons.PlaySfx(target.transform.position, false, 0.85f, "sfx_staff_elder_cast", "sfx_demister_start");
            EffectVisuals.Flash(target.transform.position, "violet", 3.5f);

            float applyChance = EntranceApplyChance(level, enc, cha);
            if (Random.value > applyChance)
            {
                EnchantmentSkill.Train(player, 0.4f);
                EffectVisuals.Say(player, target.GetHoverName() + " resisted Mind Control.");
                return true;
            }

            float duration = EntranceDuration(level, enc, cha, skill.A);
            float breakChance = EntranceBreakChancePerTick(level, enc, cha);

            EnchanterMindControl mc = target.gameObject.AddComponent<EnchanterMindControl>();
            mc.Begin(player, target, duration, breakChance, concCost, skill);
            EnchantmentSkill.Train(player, 1.2f);
            EffectVisuals.Say(player, target.GetHoverName() + " is under your control.");
            return true;
        }

        /// <summary>
        /// Appends Enchanter-specific tooltip lines for Entrance, Clarity, Haste, Invigorate, Weight, Echo, and Mirror Image.
        /// </summary>
        /// <param name="lines">Output tooltip lines.</param>
        /// <param name="player">Local player or null.</param>
        /// <param name="skill">Hovered skill row.</param>
        /// <returns>True when this method handled the skill's tooltip lines.</returns>
        internal static bool AddTooltipLines(List<string> lines, Player player, SkillDef skill)
        {
            if (skill == null || skill.ClassId != "enchanter")
            {
                return false;
            }

            int level = player != null ? Progress.GetLevel(player) : skill.Level;
            float enc = EnchantmentSkill.Level(player);
            int cha = player != null ? Progress.AttributePoints(player, "cha") : 0;

            switch (skill.Op)
            {
                case "enccharm":
                case "encmasscharm":
                    float cost = EntranceConcentrationCost(level, enc, player != null ? SkillMath.Stat(player, "encConc") : 0f);
                    float chance = EntranceApplyChance(level, enc, cha);
                    float dur = EntranceDuration(level, enc, cha, skill.A);
                    lines.Add("Concentration " + Mathf.RoundToInt(cost));
                    lines.Add("Chance " + Mathf.RoundToInt(chance * 100f) + "%");
                    lines.Add("Seconds " + Mathf.RoundToInt(dur));
                    if (skill.Op == "encmasscharm")
                    {
                        lines.Add("Creatures " + MassControlLimit(level, enc));
                        lines.Add("Radius 14 m");
                    }

                    return true;
                case "encclarity":
                    lines.Add("Eitr regen +" + Mathf.RoundToInt(ClarityBonus(player, skill) * 100f) + "%");
                    lines.Add("Radius " + Mathf.RoundToInt(BuffRadius) + " m");
                    lines.Add("Seconds " + Mathf.RoundToInt(BuffDuration(player, skill)));
                    return true;
                case "enchaste":
                    lines.Add("Attack speed +" + Mathf.RoundToInt(HasteBonus(player, skill) * 100f) + "%");
                    lines.Add("Radius " + Mathf.RoundToInt(BuffRadius) + " m");
                    lines.Add("Seconds " + Mathf.RoundToInt(BuffDuration(player, skill)));
                    return true;
                case "encvigor":
                    lines.Add("Stamina regen +" + Mathf.RoundToInt(VigorBonus(player, skill) * 100f) + "%");
                    lines.Add("Stamina +" + VigorPerSecond(player).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + "/s");
                    lines.Add("Radius " + Mathf.RoundToInt(BuffRadius) + " m");
                    lines.Add("Seconds " + Mathf.RoundToInt(BuffDuration(player, skill)));
                    return true;
                case "decoy":
                    lines.Add("Copies " + MirrorImage.CountFor(level, enc));
                    lines.Add(player != null ? "Health " + MirrorImage.Health(player, skill).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) : "Health 10% of max health");
                    lines.Add("Seconds " + Mathf.RoundToInt(MirrorImage.Duration(player, skill)));
                    return true;
                default:
                    return AddOtherTooltipLines(lines, player, skill, level);
            }
        }

        private static bool AddOtherTooltipLines(List<string> lines, Player player, SkillDef skill, int level)
        {
            float power = player == null ? 1f + LevelProgress(level) : PowerScale(player);
            float utility = player == null ? UtilityTune * (1f + LevelProgress(level)) : UtilityScale(player);
            switch (skill.Op)
            {
                case "encweight":
                    lines.Add("Swing speed -" + Mathf.RoundToInt((1f - WeightSwing(player)) * 100f) + "%");
                    lines.Add("Radius " + Mathf.RoundToInt(WeightRadius) + " m");
                    lines.Add("Seconds " + Mathf.RoundToInt((skill.B > 1f ? skill.B : 8f) * utility));
                    return true;
                case "encecho":
                    float echoDamage = skill.A * (player == null ? power : SkillMath.Power(player) * power);
                    lines.Add("Damage " + Mathf.RoundToInt(echoDamage));
                    lines.Add("Sleeping or slowed target damage " + Mathf.RoundToInt(echoDamage * 1.5f));
                    return true;
                case "encfeedback":
                    lines.Add("Damage " + Mathf.RoundToInt(8f * power));
                    lines.Add("Seconds " + Mathf.RoundToInt(30f * utility));
                    return true;
                case "encfascinate":
                    lines.Add("Radius 10 m");
                    lines.Add("Seconds " + Mathf.RoundToInt(8f * utility * (player != null ? CharismaDuration(Progress.AttributePoints(player, "cha")) : 1f)));
                    return true;
                case "sleep":
                    lines.Add("Seconds " + Mathf.RoundToInt(SleepDuration(player, skill.A)));
                    return true;
                case "stats":
                    if (skill.Button == "linger")
                    {
                        float linger = player == null ? LingerSeconds * utility : LingerSeconds * UtilityScale(player);
                        lines.Add("Mesmerize duration +" + linger.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s");
                        return true;
                    }

                    if (skill.Button == "dominion")
                    {
                        float reduction = DominionReduction(level, EnchantmentSkill.Level(player), 0.25f);
                        lines.Add("Mind Control concentration -" + Mathf.RoundToInt(reduction * 100f) + "%");
                        return true;
                    }

                    return false;
                default:
                    return false;
            }
        }

        /// <summary>True when the player is an Enchanter.</summary>
        /// <param name="player">The player to check.</param>
        /// <returns>True for an Enchanter.</returns>
        internal static bool IsEnchanterPublic(Player player)
        {
            return IsEnchanter(player);
        }

        /// <summary>Finds the foe the Enchanter is looking at.</summary>
        /// <param name="player">The Enchanter.</param>
        /// <param name="reach">Maximum distance in meters.</param>
        /// <param name="tooFar">True when a foe is in view but beyond reach.</param>
        /// <returns>The chosen foe, or null.</returns>
        internal static Character FindFoe(Player player, float reach, out bool tooFar)
        {
            return Foe(player, reach, out tooFar);
        }

        private static bool IsEnchanter(Player player)
        {
            return player != null && ClassSave.GetClassId(player) == "enchanter";
        }

        private static bool Miss(Player player, string line)
        {
            EffectVisuals.Say(player, line);
            return false;
        }

        private static bool CanHinder(Player player, Character foe, Vector3 origin, float radius)
        {
            if (foe == null || foe == player || foe.IsDead() || foe is Player || foe.IsTamed())
            {
                return false;
            }

            return Vector3.Distance(origin, foe.transform.position) <= radius;
        }

        private static Character Foe(Player player, float reach, out bool tooFar)
        {
            tooFar = false;
            Vector3 eye = player.GetEyePoint();
            Vector3 forward = player.GetLookDir();
            Character best = null;
            float bestScore = float.MaxValue;
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe == player || foe.IsDead() || foe is Player || foe.IsTamed())
                {
                    continue;
                }

                Vector3 to = foe.GetCenterPoint() - eye;
                float distance = to.magnitude;
                if (distance < 0.01f)
                {
                    continue;
                }

                float angle = Vector3.Angle(forward, to / distance);
                if (angle > 28f)
                {
                    continue;
                }

                if (distance > reach)
                {
                    if (distance <= reach + 12f)
                    {
                        tooFar = true;
                    }

                    continue;
                }

                float score = distance + (angle * 0.5f);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = foe;
                }
            }

            return best;
        }

        private static void HoldArms(Character target, Player caster, float seconds, float swingMul)
        {
            EnchanterArms arms = target.GetComponent<EnchanterArms>();
            if (arms == null)
            {
                arms = target.gameObject.AddComponent<EnchanterArms>();
            }

            arms.Seconds = seconds;
            arms.SwingMul = Mathf.Clamp(swingMul, SwingFloor, 0.95f);
            arms.CasterId = caster != null ? caster.GetPlayerID() : 0L;
            arms.Restart();
        }

        private static readonly Dictionary<Character, SkillDef> pendingSleep = new Dictionary<Character, SkillDef>();

        internal static void SleepFlushed(Character character)
        {
            SkillDef skill;
            if (!pendingSleep.TryGetValue(character, out skill))
            {
                return;
            }

            pendingSleep.Remove(character);
            NoteSleep(character, Statuses.Find(character, "vc_sleep"), skill);
        }

        private static void NoteSleep(Character character, ClassStatus status, SkillDef skill)
        {
            if (character == null || skill == null || skill.ClassId != "enchanter" || skill.Op != "sleep")
            {
                return;
            }

            Player caster = Player.m_localPlayer;
            if (caster == null)
            {
                return;
            }

            if (status == null && Statuses.IsPending(character, "vc_sleep"))
            {
                pendingSleep[character] = skill;
                return;
            }

            // Valheim stores a clone of a newly added status. Only that clone is attached to the creature.
            ClassStatus live = Statuses.Find(character, "vc_sleep");
            if (live == null)
            {
                return;
            }

            if (!IsEnchanter(caster))
            {
                EnchanterVfx.AttachMesmerizeVfx(character);
                return;
            }

            status = live;
            // Scale Mesmerize duration with Enchantment skill + Charisma + Linger passive.
            float encMult = UtilityScale(caster);
            float chaMult = CharismaDuration(Progress.AttributePoints(caster, "cha"));
            status.m_ttl *= encMult * chaMult;
            if (SkillMath.Stat(caster, "encSleep") > 0f)
            {
                status.m_ttl += LingerSeconds * UtilityScale(caster);
            }

            EnchanterVfx.AttachMesmerizeVfx(character);

            EnchantmentSkill.Train(caster, 1.0f);
        }

        /// <summary>
        /// Multiplies the attack clip while an Enchanter's Weight is on a creature.
        /// </summary>
        [HarmonyPatch(typeof(Character), "CustomFixedUpdate")]
        public static class EncHeavyArms
        {
            private static readonly Dictionary<int, float> written = new Dictionary<int, float>();
            private static readonly Dictionary<int, float> clip = new Dictionary<int, float>();

            /// <summary>Slows attack animations while EnchanterArms is attached.</summary>
            /// <param name="__instance">The creature that just updated.</param>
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
                if (arms == null || __instance.IsDead())
                {
                    float last;
                    if (written.TryGetValue(id, out last))
                    {
                        float baseSpeed;
                        if (Mathf.Abs(animator.speed - last) < 0.02f && clip.TryGetValue(id, out baseSpeed))
                        {
                            animator.speed = baseSpeed;
                        }

                        written.Remove(id);
                        clip.Remove(id);
                    }

                    return;
                }

                if (!__instance.InAttack())
                {
                    float last;
                    if (written.TryGetValue(id, out last))
                    {
                        float baseSpeed;
                        if (Mathf.Abs(animator.speed - last) < 0.02f && clip.TryGetValue(id, out baseSpeed))
                        {
                            animator.speed = baseSpeed;
                        }

                        written.Remove(id);
                    }

                    return;
                }

                float prev;
                if (!written.TryGetValue(id, out prev) || Mathf.Abs(animator.speed - prev) >= 0.02f)
                {
                    clip[id] = animator.speed;
                }

                float slow = Mathf.Max(0.1f, clip[id] * arms.SwingMul);
                animator.speed = slow;
                written[id] = slow;
            }
        }

        /// <summary>
        /// Extends Mesmerize duration and attaches "Zzzzz" + sleep VFX when vc_sleep is applied by an Enchanter.
        /// </summary>
        [HarmonyPatch(typeof(Statuses), nameof(Statuses.FromSkill))]
        public static class EncStatusExtend
        {
            /// <summary>Handles Enchanter vc_sleep post-application hooks.</summary>
            /// <param name="character">Creature that received the status.</param>
            /// <param name="name">Status id.</param>
            /// <param name="skill">Source skill definition.</param>
            /// <param name="__result">Applied ClassStatus instance.</param>
            public static void Postfix(Character character, string name, SkillDef skill, ClassStatus __result)
            {
                if (skill == null || skill.ClassId != "enchanter")
                {
                    return;
                }

                if (name == "vc_sleep")
                {
                    NoteSleep(character, __result, skill);
                }
            }
        }
    }

    /// <summary>
    /// Slows one creature's swings for a few seconds during Weight, then removes itself.
    /// </summary>
    public sealed class EnchanterArms : MonoBehaviour
    {
        /// <summary>How long the slow swings last.</summary>
        public float Seconds = 8f;

        /// <summary>Attack-clip multiplier.</summary>
        public float SwingMul = 0.62f;

        /// <summary>Player id of the Enchanter who applied this.</summary>
        public long CasterId;

        private float age;

        /// <summary>Restarts the timer when Weight is reapplied.</summary>
        public void Restart()
        {
            age = 0f;
        }

        private void Update()
        {
            age += Time.deltaTime;
            if (age >= Seconds)
            {
                Destroy(this);
            }
        }
    }

    /// <summary>
    /// Holds real-mob mind control (Entrance) on a living creature until duration expires,
    /// concentration breaks, a periodic break roll triggers, or the creature/caster dies.
    /// Restores the creature's original faction and wild state cleanly when control ends.
    /// </summary>
    public sealed class EnchanterMindControl : MonoBehaviour
    {
        private Player caster;
        private Character target;
        private Character.Faction originalFaction;
        private float maxSeconds;
        private float breakChancePerTick;
        private float age;
        private float nextBreakCheck;
        private GameObject haloVfx;
        private System.Action concEnd;
        private bool released;

        /// <summary>
        /// True while this creature is still held by Mind Control.
        /// </summary>
        /// <returns>True when control is active and the creature is still on the player's side.</returns>
        internal bool StillHeld()
        {
            if (released || target == null || target.IsDead() || caster == null || caster.IsDead())
            {
                return false;
            }

            return target.m_faction == Character.Faction.Players;
        }

        /// <summary>
        /// Drops a stale Mind Control component so the creature can be controlled again.
        /// </summary>
        internal void ForceClear()
        {
            Release(true, null);
            if (this != null)
            {
                DestroyImmediate(this);
            }
        }

        internal void Begin(Player owner, Character mob, float duration, float breakChance, float concCost, SkillDef skill)
        {
            caster = owner;
            target = mob;
            originalFaction = mob.m_faction;
            maxSeconds = duration;
            breakChancePerTick = breakChance;
            age = 0f;
            nextBreakCheck = 4f;
            released = false;
            mob.m_faction = Character.Faction.Players;
            mob.SetTamed(true);

            // Reserve before any visual work. Each controlled creature is its own entry.
            concEnd = delegate { Release(false, "Mind control ended."); };
            ClassStatus shown = Statuses.Find(owner, EnchanterKit.MindControlStatus);
            if (shown == null)
            {
                Sprite icon = skill != null ? ValheimClasses.UI.SkillIcons.StatusSprite(skill) : null;
                Statuses.Apply(owner, EnchanterKit.MindControlStatus, "violet", 99999f, 1f, icon, "Mind Control", false);
            }

            Concentration.Remember(owner, EnchanterKit.MindControlStatus, concEnd, concCost, false);
            if (released)
            {
                return;
            }

            Debug.Log("Valheim Classes: Mind Control reserved " + concCost.ToString("0.#") + " concentration; meter "
                + Concentration.Meter(owner).ToString("0.#") + ".");
            MonsterAI ai = mob.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.SetFollowTarget(owner.gameObject);
                SkillCast.DropFocus(ai);
            }

            Statuses.FromSkill(mob, EnchanterKit.MindControlStatus, "violet", duration, 1f, skill, true);
            try
            {
                haloVfx = EnchanterVfx.AttachMindControlVfx(mob);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not show Mind Control visual: " + ex.Message);
            }
        }

        private void Update()
        {
            if (released)
            {
                return;
            }

            if (target == null || target.IsDead() || caster == null || caster.IsDead())
            {
                Release(true, null);
                return;
            }

            // A creature that turned hostile again is no longer controlled.
            if (age > 0.5f && target.m_faction != Character.Faction.Players)
            {
                Release(true, target.GetHoverName() + " broke free of Mind Control.");
                return;
            }

            age += Time.deltaTime;
            if (age >= maxSeconds)
            {
                Release(true, target.GetHoverName() + " broke free of Mind Control.");
                return;
            }

            if (age >= nextBreakCheck)
            {
                nextBreakCheck += 4f;
                if (Random.value < breakChancePerTick)
                {
                    Release(true, target.GetHoverName() + " broke free of Mind Control!");
                    return;
                }

                EnchantmentSkill.Train(caster, 0.25f);
            }
        }

        private void OnDestroy()
        {
            if (!released)
            {
                Release(true, null, true);
            }
        }

        private void Release(bool releaseConcentration, string message)
        {
            Release(releaseConcentration, message, false);
        }

        private void Release(bool releaseConcentration, string message, bool destroying)
        {
            if (released)
            {
                return;
            }

            released = true;
            try
            {
                if (releaseConcentration && caster != null && concEnd != null)
                {
                    Concentration.Release(caster, concEnd);
                    if (caster != null)
                    {
                        if (!Concentration.Holding(caster, EnchanterKit.MindControlStatus))
                        {
                            Statuses.Clear(caster, EnchanterKit.MindControlStatus);
                        }
                        Debug.Log("Valheim Classes: Mind Control released concentration; meter "
                            + Concentration.Meter(caster).ToString("0.#") + ".");
                    }
                }

                if (caster != null && !Concentration.Holding(caster, EnchanterKit.MindControlStatus))
                {
                    Statuses.Clear(caster, EnchanterKit.MindControlStatus);
                }

                if (haloVfx != null)
                {
                    Destroy(haloVfx);
                    haloVfx = null;
                }

                if (target != null)
                {
                    Statuses.Clear(target, EnchanterKit.MindControlStatus);
                    if (!target.IsDead())
                    {
                        target.m_faction = originalFaction;
                        target.SetTamed(false);
                        MonsterAI ai = target.GetComponent<MonsterAI>();
                        if (ai != null)
                        {
                            ai.SetFollowTarget(null);
                            if (caster != null && !caster.IsDead())
                            {
                                SkillCast.PointAt(ai, caster);
                            }
                        }

                        if (!destroying)
                        {
                            EffectVisuals.Flash(target.transform.position, "violet", 2.5f);
                        }
                    }
                }

                if (!string.IsNullOrEmpty(message) && caster != null && !caster.IsDead())
                {
                    EffectVisuals.Say(caster, message);
                }
            }
            finally
            {
                if (!destroying && this != null)
                {
                    DestroyImmediate(this);
                }
            }
        }
    }
}
