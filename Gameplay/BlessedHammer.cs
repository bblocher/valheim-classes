using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Cleric Blessed Hammer (level 24): timed self-buff that increases damage with
    /// one-handed and two-handed blunt weapons (maces, hammers, sledges), scaled by Divinity.
    /// </summary>
    internal static class BlessedHammer
    {
        internal const string Status = "vc_blessedhammer";
        internal const float BaseBonus = 0.20f;
        internal const float Duration = 30f;

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "cleric" && skill.Op == "clehammer";
        }

        internal static float BonusShare(Player player)
        {
            return BaseBonus * DivinitySkill.ClericFactor(player);
        }

        internal static bool IsBluntWeapon(ItemDrop.ItemData weapon)
        {
            if (weapon == null || weapon.m_shared == null)
            {
                return false;
            }

            if (weapon.m_shared.m_skillType != Skills.SkillType.Clubs)
            {
                return false;
            }

            ItemDrop.ItemData.ItemType type = weapon.m_shared.m_itemType;
            return type == ItemDrop.ItemData.ItemType.OneHandedWeapon
                || type == ItemDrop.ItemData.ItemType.TwoHandedWeapon
                || type == ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft;
        }

        internal static void Cast(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            float bonus = BonusShare(player);
            float seconds = skill.B > 0f ? skill.B : Duration;
            Statuses.FromSkill(player, Status, "gold", seconds, bonus, skill, true, delegate (ClassStatus st)
            {
                st.Power = bonus;
            });

            ShowCastVfx(player);
        }

        internal static void ApplyHit(Player attacker, HitData hit)
        {
            if (attacker == null || hit == null || ClassSave.GetClassId(attacker) != "cleric")
            {
                return;
            }

            ClassStatus status = Statuses.Find(attacker, Status);
            if (status == null || status.Power <= 0f)
            {
                return;
            }

            if (EffectVisuals.IsClassHit(hit.m_statusEffectHash))
            {
                return;
            }

            if (hit.m_skill != Skills.SkillType.Clubs || !IsBluntWeapon(attacker.GetCurrentWeapon()))
            {
                return;
            }

            hit.m_damage.Modify(1f + status.Power);
        }

        private static void ShowCastVfx(Player player)
        {
            Vector3 at = player.GetCenterPoint() + (player.transform.forward * 0.45f) + (Vector3.up * 0.15f);
            EffectVisuals.Flash(at, "gold", 2.8f);

            GameObject go = new GameObject("vc_blessed_hammer_vfx");
            go.transform.position = at;
            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.duration = 0.6f;
            main.loop = false;
            main.startLifetime = 0.7f;
            main.startSpeed = 1.6f;
            main.startSize = 0.12f;
            main.startColor = new Color(1f, 0.92f, 0.55f, 0.9f);
            main.maxParticles = 32;
            main.gravityModifier = -0.25f;

            ParticleSystem.EmissionModule em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 22) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            ParticleSystemRenderer psr = go.GetComponent<ParticleSystemRenderer>();
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Unlit/Color");
            if (psr != null && shader != null)
            {
                Material mat = new Material(shader);
                mat.color = new Color(1f, 0.93f, 0.6f, 0.9f);
                psr.material = mat;
            }

            Object.Destroy(go, 1.5f);
        }
    }
}
