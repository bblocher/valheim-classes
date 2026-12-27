using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Necromancer passive Convert Undead. A nearby hostile undead that is weak enough dies, drops its loot,
    /// and is reanimated for the caster, then loses 1% of its max health each second like the other risen.
    /// </summary>
    public static class ConvertUndead
    {
        private const string Button = "convert";
        private const int UnlockLevel = 48;
        private const float FullRange = 5f;
        private const float FullMark = 80f;
        private const float LesserShare = 0.75f;
        private const int CharredLevel = 73;
        private const int MorgenLevel = 79;
        private const float MorgenShare = 0.05f;

        /// <summary>True for the Convert Undead catalog row.</summary>
        /// <param name="skill">The row to check.</param>
        /// <returns>True when the row is Convert Undead.</returns>
        public static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "necromancer" && skill.Button == Button;
        }

        /// <summary>Reach of the passive: 5 m at class level 80, scaled by level.</summary>
        /// <param name="player">The necromancer.</param>
        /// <returns>Meters.</returns>
        public static float Range(Player player)
        {
            return FullRange * Progress.GetLevel(player) / FullMark;
        }

        /// <summary>Health share a skeleton must be below: level / 80 times Blood Magic / 80, at most 1.</summary>
        /// <param name="player">The local necromancer, whose skills are known on this client.</param>
        /// <returns>0 to 1.</returns>
        public static float Threshold(Player player)
        {
            if (player == null || player.GetSkills() == null)
            {
                return 0f;
            }

            float blood = player.GetSkills().GetSkillLevel(Skills.SkillType.BloodMagic);
            return Mathf.Clamp01((Progress.GetLevel(player) / FullMark) * (blood / FullMark));
        }

        internal static void AddLines(List<string> lines, Player player)
        {
            if (player == null)
            {
                return;
            }

            string others = Progress.GetLevel(player) >= CharredLevel ? "Draugr, Wraith, Charred" : "Draugr, Wraith";
            lines.Add("HP threshold (skeletons): " + (Threshold(player) * 100f).ToString("0", CultureInfo.InvariantCulture) + "%");
            lines.Add("HP threshold (" + others + "): " + (Threshold(player) * LesserShare * 100f).ToString("0", CultureInfo.InvariantCulture) + "%");
            if (Progress.GetLevel(player) >= MorgenLevel)
            {
                lines.Add("Morgens: " + (MorgenShare * 100f).ToString("0", CultureInfo.InvariantCulture) + "%");
            }
            lines.Add("Range: " + Range(player).ToString("0.0", CultureInfo.InvariantCulture) + "m");
        }

        /// <summary>Once a second: the local necromancer takes over every weak enough undead in reach.</summary>
        public static void Tick()
        {
            Player player = Player.m_localPlayer;
            if (player == null || player.IsDead() || ClassSave.GetClassId(player) != "necromancer" || Progress.GetLevel(player) < UnlockLevel)
            {
                return;
            }

            float threshold = Threshold(player);
            float range = Range(player);
            if (threshold <= 0f)
            {
                return;
            }

            bool charred = Progress.GetLevel(player) >= CharredLevel;
            bool morgens = Progress.GetLevel(player) >= MorgenLevel;
            List<Character> all = Character.GetAllCharacters();
            for (int i = all.Count - 1; i >= 0; i--)
            {
                Character target = all[i];
                bool inclusive;
                float limit = LimitFor(target, charred, morgens, threshold, out inclusive);
                float ratio = target == null ? 1f : target.GetHealth() / Mathf.Max(1f, target.GetMaxHealth());
                if (limit <= 0f
                    || Vector3.Distance(player.transform.position, target.transform.position) > range
                    || (inclusive ? ratio > limit : ratio >= limit))
                {
                    continue;
                }

                if (Possession.Convert(player, target))
                {
                    SkillAudit.Detail("convert " + target.name);
                }
            }
        }

        // The health share this creature must be at or under to be converted, or 0 when it cannot be converted.
        // Skeletons, Draugr, Wraiths, and Charred must be strictly below their share of the skeleton threshold;
        // Morgens, from level 79, convert at 5% max health or below (inclusive).
        // Named mini bosses (Brenna and the other Hildir foes, and Lord Reto, the Dyrnwyn Charred) are left alone.
        private static float LimitFor(Character target, bool charred, bool morgens, float threshold, out bool inclusive)
        {
            inclusive = false;
            if (target == null || target is Player || target.IsDead() || target.IsBoss() || target.IsTamed()
                || target.GetFaction() == Character.Faction.Players || target.GetHealth() <= 0f)
            {
                return 0f;
            }

            string name = Utils.GetPrefabName(target.gameObject);
            if (name.IndexOf("Hildir", System.StringComparison.Ordinal) >= 0
                || name.IndexOf("Dyrnwyn", System.StringComparison.Ordinal) >= 0
                || target.GetComponent<PetMark>() != null
                || target.GetComponent<GrimShade>() != null)
            {
                return 0f;
            }

            if (Is(name, "Skeleton"))
            {
                return threshold;
            }

            if (Is(name, "Draugr") || name == "Wraith" || (charred && name.StartsWith("Charred_", System.StringComparison.Ordinal)))
            {
                return threshold * LesserShare;
            }

            if (morgens && Is(name, "Morgen"))
            {
                inclusive = true;
                return MorgenShare;
            }

            return 0f;
        }

        // The base prefab or one of its underscore variants.
        private static bool Is(string name, string family)
        {
            return name == family || name.StartsWith(family + "_", System.StringComparison.Ordinal);
        }
    }

    /// <summary>A short violet ring that closes up around a creature as it changes sides, with a soft light.</summary>
    internal sealed class ConvertFlash : MonoBehaviour
    {
        private const float Life = 1.2f;
        private const int Points = 32;
        private LineRenderer ring;
        private Light glow;
        private Material material;
        private float age;

        internal static void Show(Vector3 point)
        {
            GameObject go = new GameObject("vc-convert");
            go.transform.position = point;
            ConvertFlash flash = go.AddComponent<ConvertFlash>();
            flash.material = NecroVfx.Dot(new Color(0.45f, 0.1f, 0.7f, 0.9f), 3000);
            flash.ring = NecroVfx.Line(go.transform, flash.material);
            flash.ring.useWorldSpace = false;
            flash.ring.loop = true;
            flash.ring.positionCount = Points;
            flash.glow = go.AddComponent<Light>();
            flash.glow.color = EffectVisuals.ColorOf("violet");
            flash.glow.range = 4f;
        }

        private void Update()
        {
            age += Time.deltaTime;
            float t = age / Life;
            if (t >= 1f || ring == null)
            {
                Destroy(gameObject);
                return;
            }

            float radius = Mathf.Lerp(1.1f, 0.25f, t);
            float height = Mathf.Lerp(0.1f, 1.7f, t);
            for (int i = 0; i < Points; i++)
            {
                float angle = i * Mathf.PI * 2f / Points;
                ring.SetPosition(i, new Vector3(Mathf.Cos(angle) * radius, height, Mathf.Sin(angle) * radius));
            }

            ring.widthMultiplier = 0.14f * (1f - t);
            glow.intensity = 2.5f * (1f - t);
        }

        private void OnDestroy()
        {
            if (material != null)
            {
                Destroy(material);
            }
        }
    }
}
