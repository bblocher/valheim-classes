using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Paladin Holy Weapon, the level 42 activated buff on button id holy.
    /// While active the held weapon looks completely golden, as if made of light, and weapon hits deal an additional
    /// 50% x Divinity/100 x Paladin level/80 of their damage. Duration rises from 20 s at level 42 to 60 s at level 80,
    /// and the cooldown falls from 120 s to 65 s.
    /// </summary>
    internal static class HolyWeapon
    {
        internal const string Status = "vc_holyweapon";
        private const string Rpc = "VC_HolyWeaponGlow";
        private static ZRoutedRpc listening;

        internal static bool Is(SkillDef skill)
        {
            return skill != null && skill.ClassId == "paladin" && skill.Button == "holy";
        }

        /// <summary>Divinity/100 x Paladin level/80.</summary>
        /// <param name="player">The paladin. Null reads as 0.</param>
        /// <returns>The factor, from 0 to 1.</returns>
        internal static float Factor(Player player)
        {
            if (player == null)
            {
                return 0f;
            }

            float divinity = DivinitySkill.Level(player) / 100f;
            float level = Mathf.Clamp(Progress.GetLevel(player), 0, 80) / 80f;
            return divinity * level;
        }

        private static float Span(Player player, SkillDef skill)
        {
            int unlock = skill != null ? skill.Level : 42;
            int level = player != null ? Progress.GetLevel(player) : unlock;
            if (unlock >= 80)
            {
                return 1f;
            }

            return Mathf.Clamp01((level - unlock) / (float)(80 - unlock));
        }

        /// <summary>Holy Weapon duration: 20 s at unlock, rising evenly to 60 s at level 80.</summary>
        /// <param name="player">The paladin.</param>
        /// <param name="skill">The Holy Weapon row.</param>
        /// <returns>Seconds.</returns>
        internal static float Duration(Player player, SkillDef skill)
        {
            return Mathf.Lerp(20f, 60f, Span(player, skill));
        }

        /// <summary>Holy Weapon cooldown: 120 s at unlock, falling evenly to 65 s at level 80.</summary>
        /// <param name="player">The paladin.</param>
        /// <param name="skill">The Holy Weapon row.</param>
        /// <returns>Seconds.</returns>
        internal static float Cooldown(Player player, SkillDef skill)
        {
            return Mathf.Lerp(120f, 65f, Span(player, skill));
        }

        /// <summary>Extra share of weapon damage while Holy Weapon is active: 50% x Divinity/100 x Paladin level/80.</summary>
        /// <param name="player">The paladin.</param>
        /// <returns>The bonus share, such as 0.5 at full Divinity and level 80.</returns>
        internal static float BonusShare(Player player)
        {
            return 0.5f * Factor(player);
        }

        private static bool WeaponSkill(Skills.SkillType skill)
        {
            return skill == Skills.SkillType.Swords || skill == Skills.SkillType.Axes || skill == Skills.SkillType.Clubs
                || skill == Skills.SkillType.Knives || skill == Skills.SkillType.Spears || skill == Skills.SkillType.Polearms
                || skill == Skills.SkillType.Unarmed || skill == Skills.SkillType.Bows || skill == Skills.SkillType.Crossbows
                || skill == Skills.SkillType.Pickaxes;
        }

        internal static bool Active(Player player)
        {
            return player != null && Statuses.Has(player, Status);
        }

        /// <summary>
        /// Starts Holy Weapon on the paladin and shows the golden weapon on every client.
        /// </summary>
        /// <param name="player">The paladin.</param>
        /// <param name="skill">The Holy Weapon row.</param>
        internal static void Cast(Player player, SkillDef skill)
        {
            if (player == null)
            {
                return;
            }

            float seconds = Duration(player, skill);
            Statuses.FromSkill(player, Status, "holy", seconds, BonusShare(player), skill, true);
            Show(player, seconds);
            EffectVisuals.Say(player, skill.Name + ".");
            SkillAudit.Detail("holy weapon " + seconds.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "s bonus " + (BonusShare(player) * 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + "%");
        }

        /// <summary>
        /// Adds Holy Weapon's bonus damage to a weapon hit and trains Divinity from the bonus.
        /// </summary>
        /// <param name="attacker">The player hitting.</param>
        /// <param name="hit">The hit being dealt.</param>
        internal static void ApplyHit(Player attacker, HitData hit)
        {
            if (attacker == null || hit == null || !Active(attacker) || ClassSave.GetClassId(attacker) != "paladin")
            {
                return;
            }

            if (!WeaponSkill(hit.m_skill))
            {
                return;
            }

            if (EffectVisuals.IsClassHit(hit.m_statusEffectHash))
            {
                return;
            }

            float share = BonusShare(attacker);
            if (share <= 0f)
            {
                return;
            }

            float before = hit.GetTotalDamage();
            hit.m_damage.Modify(1f + share);
            float bonus = hit.GetTotalDamage() - before;
            if (bonus > 0f)
            {
                DivinitySkill.NoteFormulaDamage(attacker, bonus);
            }
        }

        /// <summary>The Holy Weapon bonus share that applies to this hit, or 0.</summary>
        /// <param name="attacker">The player hitting.</param>
        /// <param name="hit">The hit being dealt.</param>
        /// <returns>The bonus share.</returns>
        internal static float AppliedShare(Player attacker, HitData hit)
        {
            if (attacker == null || hit == null || !Active(attacker) || ClassSave.GetClassId(attacker) != "paladin")
            {
                return 0f;
            }

            if (!WeaponSkill(hit.m_skill) || EffectVisuals.IsClassHit(hit.m_statusEffectHash))
            {
                return 0f;
            }

            return BonusShare(attacker);
        }

        /// <summary>
        /// Adds the Holy Weapon bonus to a Cleave hit only when Character.Damage will not already add it.
        /// </summary>
        /// <param name="attacker">The paladin using Cleave.</param>
        /// <param name="hit">The Cleave hit.</param>
        internal static void ApplyCleave(Player attacker, HitData hit)
        {
            if (attacker == null || hit == null)
            {
                return;
            }

            bool weaponPath = ZNet.instance != null && ZNet.instance.IsServer() && hit.m_toolTier != 99
                && WeaponSkill(hit.m_skill) && !EffectVisuals.IsClassHit(hit.m_statusEffectHash);
            if (weaponPath)
            {
                return;
            }

            ApplyMeleeAbility(attacker, hit);
        }

        /// <summary>
        /// Adds the Holy Weapon bonus to a Paladin melee ability hit that does not use the weapon hit path.
        /// </summary>
        /// <param name="attacker">The paladin using the ability.</param>
        /// <param name="hit">The ability hit.</param>
        private static void ApplyMeleeAbility(Player attacker, HitData hit)
        {
            if (attacker == null || hit == null || !Active(attacker) || ClassSave.GetClassId(attacker) != "paladin")
            {
                return;
            }

            float share = BonusShare(attacker);
            if (share <= 0f)
            {
                return;
            }

            float before = hit.GetTotalDamage();
            hit.m_damage.Modify(1f + share);
            float bonus = hit.GetTotalDamage() - before;
            if (bonus > 0f)
            {
                DivinitySkill.NoteFormulaDamage(attacker, bonus);
            }
        }

        /// <summary>
        /// Returns a Paladin melee class hit's damage with the Holy Weapon bonus, while that buff is active.
        /// </summary>
        /// <param name="attacker">The paladin using the ability.</param>
        /// <param name="target">The character taking the hit.</param>
        /// <param name="amount">Damage before the Holy Weapon bonus.</param>
        /// <returns>The boosted damage, or the original damage when the bonus does not apply.</returns>
        internal static float MeleeAbilityDamage(Player attacker, Character target, float amount)
        {
            if (attacker == null || target == null || target == attacker || amount <= 0f
                || !Active(attacker) || ClassSave.GetClassId(attacker) != "paladin")
            {
                return amount;
            }

            float share = BonusShare(attacker);
            if (share <= 0f)
            {
                return amount;
            }

            DivinitySkill.NoteFormulaDamage(attacker, amount * share);
            return amount * (1f + share);
        }

        internal static void Register()
        {
            if (ZRoutedRpc.instance == null || ZRoutedRpc.instance == listening)
            {
                return;
            }

            listening = ZRoutedRpc.instance;
            listening.Register<ZDOID, float>(Rpc, OnShow);
        }

        private static void Show(Player player, float seconds)
        {
            Register();
            ZDOID id = player.GetZDOID();
            if (ZRoutedRpc.instance != null && !id.IsNone())
            {
                ZRoutedRpc.instance.InvokeRoutedRPC(ZRoutedRpc.Everybody, Rpc, id, seconds);
                return;
            }

            Attach(player, seconds);
        }

        private static void OnShow(long sender, ZDOID id, float seconds)
        {
            if (ZNetScene.instance == null || (ZNet.instance != null && ZNet.instance.IsDedicated()))
            {
                return;
            }

            GameObject go = ZNetScene.instance.FindInstance(id);
            Player player = go != null ? go.GetComponent<Player>() : null;
            if (player != null)
            {
                Attach(player, seconds);
            }
        }

        private static void Attach(Player player, float seconds)
        {
            HolyWeaponGlow glow = player.GetComponent<HolyWeaponGlow>();
            if (glow == null)
            {
                glow = player.gameObject.AddComponent<HolyWeaponGlow>();
            }

            glow.Begin(seconds);
        }
    }

    /// <summary>
    /// Makes the held weapon look golden, as if made of light, while Holy Weapon lasts, and restores its materials afterward.
    /// It follows weapon swaps and cleans up on unequip, death, and logout.
    /// </summary>
    internal sealed class HolyWeaponGlow : MonoBehaviour
    {
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightItemInstance");
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> LeftItem = AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_leftItemInstance");

        private sealed class Saved
        {
            public Renderer Renderer;
            public Material[] Materials;
        }

        private readonly List<Saved> saved = new List<Saved>();
        private readonly List<GameObject> painted = new List<GameObject>();
        private Material gold;
        private Light glow;
        private Player player;
        private float left;
        private float nextCheck;

        internal void Begin(float seconds)
        {
            player = GetComponent<Player>();
            left = Mathf.Max(left, seconds);
            if (gold == null)
            {
                Shader shader = Shader.Find("Standard");
                if (shader == null)
                {
                    shader = Shader.Find("Sprites/Default");
                }

                if (shader != null)
                {
                    gold = new Material(shader);
                    gold.color = new Color(1f, 0.82f, 0.3f, 1f);
                    if (gold.HasProperty("_EmissionColor"))
                    {
                        gold.EnableKeyword("_EMISSION");
                        gold.SetColor("_EmissionColor", new Color(1.6f, 1.15f, 0.35f, 1f));
                    }

                    if (gold.HasProperty("_Metallic"))
                    {
                        gold.SetFloat("_Metallic", 0.85f);
                    }

                    if (gold.HasProperty("_Glossiness"))
                    {
                        gold.SetFloat("_Glossiness", 0.8f);
                    }
                }
            }

            Repaint();
        }

        private void Update()
        {
            left -= Time.deltaTime;
            if (player == null || player.IsDead() || left <= 0f)
            {
                Restore();
                Destroy(this);
                return;
            }

            if (player == Player.m_localPlayer && !Statuses.Has(player, HolyWeapon.Status))
            {
                Restore();
                Destroy(this);
                return;
            }

            nextCheck -= Time.deltaTime;
            if (nextCheck <= 0f)
            {
                nextCheck = 0.25f;
                Repaint();
            }

            if (glow != null)
            {
                glow.intensity = 1.4f + (0.3f * Mathf.Sin(Time.time * 5f));
            }
        }

        private void Repaint()
        {
            VisEquipment vis = GetComponent<VisEquipment>();
            List<GameObject> held = new List<GameObject>();
            if (vis != null)
            {
                GameObject right = RightItem(vis);
                GameObject leftHand = LeftItem(vis);
                if (right != null)
                {
                    held.Add(right);
                }

                if (leftHand != null && leftHand.GetComponentInChildren<Renderer>() != null && IsWeaponLike(leftHand))
                {
                    held.Add(leftHand);
                }
            }

            bool same = held.Count == painted.Count;
            if (same)
            {
                for (int i = 0; i < held.Count; i++)
                {
                    if (held[i] != painted[i])
                    {
                        same = false;
                        break;
                    }
                }
            }

            if (same && painted.Count > 0)
            {
                return;
            }

            Restore();
            painted.Clear();
            for (int i = 0; i < held.Count; i++)
            {
                Paint(held[i]);
                painted.Add(held[i]);
            }
        }

        private static bool IsWeaponLike(GameObject item)
        {
            // Shields stay as they are; a left-hand weapon such as a second axe is painted.
            string name = item.name.ToLowerInvariant();
            return name.IndexOf("shield") < 0;
        }

        private void Paint(GameObject item)
        {
            if (gold == null || item == null)
            {
                return;
            }

            Renderer[] renderers = item.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                {
                    continue;
                }

                Material[] original = renderer.sharedMaterials;
                saved.Add(new Saved { Renderer = renderer, Materials = original });
                Material[] golds = new Material[original.Length];
                for (int m = 0; m < golds.Length; m++)
                {
                    golds[m] = gold;
                }

                renderer.sharedMaterials = golds;
            }

            if (glow == null)
            {
                GameObject lightObject = new GameObject("vc-holy-weapon-glow");
                lightObject.transform.SetParent(item.transform, false);
                glow = lightObject.AddComponent<Light>();
                glow.color = new Color(1f, 0.84f, 0.4f, 1f);
                glow.range = 3f;
                glow.intensity = 1.5f;
                glow.shadows = LightShadows.None;
            }
        }

        private void Restore()
        {
            for (int i = 0; i < saved.Count; i++)
            {
                Saved entry = saved[i];
                if (entry.Renderer != null && entry.Materials != null)
                {
                    entry.Renderer.sharedMaterials = entry.Materials;
                }
            }

            saved.Clear();
            painted.Clear();
            if (glow != null)
            {
                Destroy(glow.gameObject);
                glow = null;
            }
        }

        private void OnDestroy()
        {
            Restore();
        }
    }
}
