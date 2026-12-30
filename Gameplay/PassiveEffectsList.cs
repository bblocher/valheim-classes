using System.Collections.Generic;
using System.Reflection;
using System.Text;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    public static partial class SkillCast
    {
        /// <summary>
        /// The stat lines a learned passive or aura gives right now, using the same plain labels as the skill hover.
        /// </summary>
        /// <param name="player">The character whose level, class, and skills scale the numbers.</param>
        /// <param name="skill">The passive or aura row.</param>
        /// <param name="lines">Receives one line per stat the passive changes.</param>
        public static void PassiveStatLines(Player player, SkillDef skill, List<string> lines)
        {
            if (skill == null || lines == null)
            {
                return;
            }

            if (ConvertUndead.Is(skill))
            {
                ConvertUndead.AddLines(lines, player);
                return;
            }

            if (skill.ClassId == "berserker" && skill.Button == "frenzy" && skill.Name == "Bloody Knuckles")
            {
                lines.Add("Damage +" + Percent(BloodyKnuckles.Bonus(player)));
                return;
            }

            if (skill.ClassId == "beastlord" && skill.Name == "Blood Savage")
            {
                string bonus = Percent(BloodSavage.Bonus(player));
                lines.Add("Damage +" + bonus);
                lines.Add("Attack speed +" + bonus);
                return;
            }

            if (skill.ClassId == "rogue" && skill.Button == "evade" && skill.Kind == "Passive")
            {
                float dodge = player != null && player.GetSkills() != null ? Mathf.Clamp(player.GetSkillLevel(Skills.SkillType.Dodge), 0f, 100f) : 0f;
                lines.Add("Dodge chance " + Percent(Mathf.Lerp(0.10f, 0.25f, dodge / 100f)));
                return;
            }

            if (skill.ClassId == "ranger" && skill.Button == "arrowrecovery")
            {
                float chance = player != null ? RangerShots.BowLevel(player) / 100f : 0f;
                lines.Add("Arrow recovery chance " + Percent(chance));
                return;
            }

            AddStatLines(lines, player, skill);
        }
    }

    /// <summary>
    /// Adds each learned class passive or aura that changes stats to the Compendium Active effects page.
    /// The entries are written only into that page, so the HUD status bar stays as it was.
    /// </summary>
    internal static class PassiveEffectsList
    {
        private static readonly AccessTools.FieldRef<TextsDialog, List<TextsDialog.TextInfo>> TextsRef =
            AccessTools.FieldRefAccess<TextsDialog, List<TextsDialog.TextInfo>>("m_texts");

        /// <summary>
        /// Appends the local player's learned passives to the Active effects entry after the vanilla list is built.
        /// </summary>
        /// <param name="dialog">The Compendium text dialog being filled.</param>
        public static void Append(TextsDialog dialog)
        {
            Player player = Player.m_localPlayer;
            if (dialog == null || player == null)
            {
                return;
            }

            string classId = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(classId))
            {
                return;
            }

            Dictionary<string, SkillDef> bestByButton = new Dictionary<string, SkillDef>();
            IReadOnlyList<SkillDef> all = SkillCatalog.All;
            for (int i = 0; i < all.Count; i++)
            {
                SkillDef skill = all[i];
                bool passiveRow = skill.Kind == "Passive" || skill.Kind == "Aura" || (skill.Kind == "Upgrade" && skill.Op == "stats");
                if (skill.ClassId != classId || !passiveRow || !SkillMath.Unlocked(player, skill))
                {
                    continue;
                }

                string key = string.IsNullOrEmpty(skill.Button) ? skill.Name : skill.Button;
                SkillDef current;
                if (!bestByButton.TryGetValue(key, out current) || skill.Level > current.Level)
                {
                    bestByButton[key] = skill;
                }
            }

            List<SkillDef> passives = new List<SkillDef>(bestByButton.Values);

            if (passives.Count == 0)
            {
                return;
            }

            passives.Sort(delegate (SkillDef a, SkillDef b)
            {
                int byLevel = a.Level.CompareTo(b.Level);
                return byLevel != 0 ? byLevel : string.CompareOrdinal(a.Name, b.Name);
            });

            string topic = Localization.instance.Localize("$inventory_activeeffects");
            List<TextsDialog.TextInfo> texts = TextsRef(dialog);
            TextsDialog.TextInfo page = null;
            for (int i = 0; i < texts.Count; i++)
            {
                if (texts[i].m_topic == topic)
                {
                    page = texts[i];
                    break;
                }
            }

            if (page == null)
            {
                return;
            }

            string existing = page.m_text ?? string.Empty;
            StringBuilder add = new StringBuilder();
            List<string> lines = new List<string>();
            for (int i = 0; i < passives.Count; i++)
            {
                SkillDef skill = passives[i];
                string heading = "<color=orange>" + skill.Name + "</color>\n";
                if (existing.Contains(heading) || add.ToString().Contains(heading))
                {
                    // Paladin Aura Of Protection already has its own status row on this page.
                    continue;
                }

                lines.Clear();
                SkillCast.PassiveStatLines(player, skill, lines);
                if (lines.Count == 0)
                {
                    continue;
                }

                if (add.Length == 0 && existing.Length > 0 && !existing.EndsWith("\n"))
                {
                    add.Append('\n');
                }

                add.Append(heading);
                for (int j = 0; j < lines.Count; j++)
                {
                    add.Append(lines[j]).Append('\n');
                }

                add.Append('\n');
            }

            if (add.Length == 0)
            {
                return;
            }

            // Keep the selected guardian power at the end of the page.
            string guardian = "<color=yellow>" + Localization.instance.Localize("$inventory_selectedgp") + "</color>";
            int at = existing.IndexOf(guardian, System.StringComparison.Ordinal);
            if (at >= 0)
            {
                string before = existing.Substring(0, at);
                if (before.Length > 0 && !before.EndsWith("\n\n"))
                {
                    before = before.TrimEnd('\n') + "\n\n";
                }

                page.m_text = before + add + existing.Substring(at);
            }
            else
            {
                page.m_text = existing + add;
            }
        }

        [HarmonyPatch(typeof(TextsDialog), "UpdateTextsList")]
        private static class TextsDialogUpdateTextsListPatch
        {
            private static void Postfix(TextsDialog __instance)
            {
                Append(__instance);
            }
        }
    }
}
