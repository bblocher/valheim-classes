using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Divinity skill in the vanilla Skills panel, described as "Holy damage and healing".
    /// It is saved with the character's other skills and is not tied to one class.
    /// It grows from holy damage dealt and holy healing done by class abilities: Paladin and Cleric spirit and holy fire damage,
    /// and Paladin and Cleric heals, heals over time, and resurrection.
    /// Sacred Flame's damage uses this skill level.
    /// </summary>
    public static class DivinitySkill
    {
        private const string Identifier = "com.bbloc.valheimclasses.divinity";

        /// <summary>Holy damage or healing that gives 1 Divinity experience.</summary>
        public const float AmountPerExperience = 20f;

        private static Skills.SkillType type = Skills.SkillType.None;
        /// <summary>The vanilla skill type Jotunn assigned to this custom skill, or None before it is registered.</summary>
        internal static Skills.SkillType SkillType
        {
            get { return type; }
        }

        private static bool registered;

        /// <summary>
        /// Adds the Divinity skill once. Call it when the plugin starts.
        /// </summary>
        public static void Register()
        {
            if (registered)
            {
                return;
            }

            registered = true;
            SkillConfig config = new SkillConfig();
            config.Identifier = Identifier;
            config.Name = "Divinity";
            config.Description = "Holy damage and healing";
            config.IncreaseStep = 1f;
            Sprite icon = SkillIcons.OriginalDivinitySprite();
            if (icon != null)
            {
                config.Icon = icon;
            }

            type = SkillManager.Instance.AddSkill(config);
        }

        /// <summary>
        /// The player's Divinity skill level.
        /// </summary>
        /// <param name="player">The player whose skill is read. Null reads as 0.</param>
        /// <returns>The level, from 0 to 100.</returns>
        public static float Level(Player player)
        {
            if (player == null || type == Skills.SkillType.None || player.GetSkills() == null)
            {
                return 0f;
            }

            return Mathf.Clamp(player.GetSkills().GetSkillLevel(type), 0f, 100f);
        }

        /// <summary>
        /// True when the player is a Paladin or a Cleric, the classes whose abilities are holy.
        /// </summary>
        /// <param name="player">The player to check. Null is not holy.</param>
        /// <returns>True for a Paladin or Cleric.</returns>
        public static bool IsHolyClass(Player player)
        {
            if (player == null)
            {
                return false;
            }

            string id = ClassSave.GetClassId(player);
            return id == "paladin" || id == "cleric";
        }

        /// <summary>
        /// Trains Divinity from holy damage a Paladin or Cleric dealt with a class ability.
        /// Experience is the damage divided by 20.
        /// </summary>
        /// <param name="attacker">The character who dealt the damage. Only a Paladin or Cleric player trains.</param>
        /// <param name="amount">Holy damage dealt before resists.</param>
        public static void NoteDamage(Character attacker, float amount)
        {
            Player player = attacker as Player;
            if (player == null || !IsHolyClass(player))
            {
                return;
            }

            Grant(player, amount);
        }

        /// <summary>
        /// Called for every class spell hit. Spirit hits, and Sacred Flame's fire half, from a Paladin or Cleric train Divinity.
        /// </summary>
        /// <param name="attacker">The character who dealt the hit.</param>
        /// <param name="element">The hit's element name, such as spirit or fire.</param>
        /// <param name="amount">Hit amount before resists.</param>
        /// <param name="sacredFlame">True when the hit is part of Paladin Sacred Flame.</param>
        public static void NoteHit(Character attacker, string element, float amount, bool sacredFlame)
        {
            if (sacredFlame)
            {
                NoteFormulaDamage(attacker, amount);
                return;
            }

            if (element == "spirit")
            {
                NoteDamage(attacker, amount);
            }
        }

        /// <summary>
        /// Trains Divinity from holy healing a Paladin or Cleric did with a class ability.
        /// Experience is the healing divided by 20.
        /// </summary>
        /// <param name="caster">The player who healed. Only a Paladin or Cleric trains.</param>
        /// <param name="amount">Healing done.</param>
        public static void NoteHeal(Player caster, float amount)
        {
            if (caster == null || !IsHolyClass(caster))
            {
                return;
            }

            Grant(caster, amount);
        }

        /// <summary>
        /// Trains Divinity from damage dealt by an ability whose formula uses Divinity, whatever the player's class.
        /// Experience is the damage divided by 20.
        /// </summary>
        /// <param name="attacker">The character who dealt the damage.</param>
        /// <param name="amount">Damage from that ability before resists.</param>
        public static void NoteFormulaDamage(Character attacker, float amount)
        {
            Player player = attacker as Player;
            if (player != null)
            {
                GrantFormula(player, amount);
            }
        }

        /// <summary>
        /// Trains Divinity from healing done by an ability whose formula uses Divinity, whatever the player's class.
        /// Experience is the healing divided by 20.
        /// </summary>
        /// <param name="caster">The player who healed.</param>
        /// <param name="amount">Healing done by that ability.</param>
        public static void NoteFormulaHeal(Player caster, float amount)
        {
            if (caster != null)
            {
                GrantFormula(caster, amount);
            }
        }

        private const string FormulaRpc = "VC_DivinityFormula";
        private static ZRoutedRpc listening;

        internal static void RegisterNetwork()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<float>(FormulaRpc, OnFormula);
        }

        private static void GrantFormula(Player player, float amount)
        {
            if (amount <= 0f)
            {
                return;
            }

            if (player == Player.m_localPlayer)
            {
                Grant(player, amount);
                return;
            }

            // Weapon bonuses are applied on the server. Send that experience to the player who earned it.
            if (ZNet.instance == null || !ZNet.instance.IsServer())
            {
                return;
            }

            ZNetView view = State.GameRefs.View(player);
            if (view == null || !view.IsValid() || view.GetZDO() == null || ZRoutedRpc.instance == null)
            {
                return;
            }

            RegisterNetwork();
            ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(), FormulaRpc, amount);
        }

        private static void OnFormula(long sender, float amount)
        {
            if (ZNet.instance == null)
            {
                return;
            }

            ZNetPeer server = ZNet.instance.GetServerPeer();
            if (server != null && server.m_uid == sender)
            {
                Grant(Player.m_localPlayer, amount);
            }
        }

        /// <summary>Cleric healing and damage bonus at Divinity 100, matching Paladin Lesser Restoration.</summary>
        private const float ClericBonus = 0.5f;

        // One experience per successful Cleric cast, like one hit for Elemental Magic or Nature.
        private const float ClericCastExperience = 1f;
        private static Player clericCast;

        internal static float ClericFactor(Player player)
        {
            return 1f + (ClericBonus * Level(player) / 100f);
        }

        internal static float ClericSpellFactor(Player player, SkillDef skill)
        {
            if (skill != null && skill.ClassId == "cleric" && (skill.Op == "bolt" || skill.Op == "burst"))
            {
                return ClericFactor(player);
            }

            return 1f;
        }

        internal static float ClericReviveFraction(Player player, float fraction)
        {
            return Mathf.Min(1f, fraction * ClericFactor(player));
        }

        internal static bool IsClericDivinitySpell(Player player, SkillDef skill)
        {
            if (player == null || skill == null || skill.ClassId != "cleric" || ClassSave.GetClassId(player) != "cleric")
            {
                return false;
            }

            switch (skill.Op)
            {
                case "cleheal":
                case "clefullheal":
                case "clehammer":
                case "clesense":
                case "cleturnundead":
                case "clewrathhammer":
                case "cleknight":
                case "clehot":
                case "shield":
                case "raise":
                case "bolt":
                case "burst":
                case "stun":
                    return true;
                default:
                    return false;
            }
        }

        // Suppresses the per-target experience while a Cleric spell resolves, so each cast trains once.
        internal static Player BeginClericCast(Player player, SkillDef skill)
        {
            Player previous = clericCast;
            clericCast = IsClericDivinitySpell(player, skill) ? player : null;
            return previous;
        }

        internal static void EndClericCast(Player previous)
        {
            clericCast = previous;
        }

        internal static void NoteClericCast(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "cleric" || type == Skills.SkillType.None || player != Player.m_localPlayer || player.IsDead())
            {
                return;
            }

            player.RaiseSkill(type, ClericCastExperience);
        }

        private static void Grant(Player player, float amount)
        {
            if (clericCast != null && clericCast == player)
            {
                return;
            }

            if (type == Skills.SkillType.None || amount <= 0f || player != Player.m_localPlayer || player.IsDead())
            {
                return;
            }

            player.RaiseSkill(type, amount / AmountPerExperience);
        }
    }
}
