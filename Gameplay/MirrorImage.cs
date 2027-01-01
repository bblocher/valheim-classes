using System.Collections.Generic;
using UnityEngine;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Enchanter Mirror Image (formerly Decoy, keeping button id decoy).
    /// Spawns 1 to 5 illusionary copies of the caster wearing the caster's current armor and weapon,
    /// drawing nearby foes' aggro and popping in a violet shimmer when destroyed or expired.
    /// </summary>
    internal static class MirrorImage
    {
        private static readonly Dictionary<long, List<GameObject>> activeClones = new Dictionary<long, List<GameObject>>();

        /// <summary>
        /// Number of mirror images created at this class level: 1 at 40, 2 at 48, 3 at 56, 4 at 64, 5 at 72+.
        /// </summary>
        /// <param name="level">The Enchanter's class level.</param>
        /// <returns>Copy count from 1 to 5.</returns>
        internal static int CountForLevel(int level)
        {
            if (level >= 72)
            {
                return 5;
            }

            if (level >= 64)
            {
                return 4;
            }

            if (level >= 56)
            {
                return 3;
            }

            if (level >= 48)
            {
                return 2;
            }

            return 1;
        }

        /// <summary>
        /// Duration of the mirror images in seconds, scaled by level and Enchantment skill.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Mirror Image skill row.</param>
        /// <returns>Duration in seconds.</returns>
        internal static float Duration(Player player, SkillDef skill)
        {
            float baseSec = skill != null && skill.B > 1f ? skill.B : 14f;
            if (player == null)
            {
                return baseSec;
            }

            int level = Progress.GetLevel(player);
            float levelBonus = Mathf.Clamp((level - 40) * 0.15f, 0f, 6f);
            return (baseSec + levelBonus) * EnchantmentSkill.Factor(player);
        }

        /// <summary>
        /// Health of each mirror image, scaled by level and Enchantment skill.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Mirror Image skill row.</param>
        /// <returns>Max health per clone.</returns>
        internal static float Health(Player player, SkillDef skill)
        {
            float baseHp = skill != null && skill.A > 0f ? 40f + skill.A : 90f;
            if (player == null)
            {
                return baseHp;
            }

            return baseHp * SkillMath.Growth(player) * EnchantmentSkill.Factor(player);
        }

        /// <summary>
        /// Casts Mirror Image, replacing any previous mirror images owned by this player.
        /// </summary>
        /// <param name="player">The casting Enchanter.</param>
        /// <param name="skill">The Mirror Image skill definition.</param>
        internal static void Cast(Player player, SkillDef skill)
        {
            if (player == null || skill == null)
            {
                return;
            }

            ClearFor(player.GetPlayerID());

            int level = Progress.GetLevel(player);
            int count = CountForLevel(level);
            float seconds = Duration(player, skill);
            float hp = Health(player, skill);

            List<GameObject> spawned = new List<GameObject>(count);
            Vector3 forward = player.transform.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
            {
                forward = Vector3.forward;
            }
            else
            {
                forward.Normalize();
            }

            for (int i = 0; i < count; i++)
            {
                float angleDeg = count == 1 ? 0f : Mathf.Lerp(-65f, 65f, (float)i / (count - 1));
                Vector3 dir = Quaternion.Euler(0f, angleDeg, 0f) * forward;
                Vector3 pos = player.transform.position + (dir * 2.2f);
                float ground;
                if (ZoneSystem.instance != null && ZoneSystem.instance.GetGroundHeight(pos, out ground))
                {
                    pos.y = ground;
                }

                GameObject clone = SpawnOne(player, pos, Quaternion.LookRotation(dir, Vector3.up), hp, seconds);
                if (clone != null)
                {
                    spawned.Add(clone);
                    Character ch = clone.GetComponent<Character>();
                    if (ch != null)
                    {
                        TauntNearby(player, ch, 12f);
                    }
                }
            }

            activeClones[player.GetPlayerID()] = spawned;
            EnchantmentSkill.Train(player, 1.0f);
            EffectVisuals.Flash(player.transform.position, "violet", 4f);
            EffectVisuals.Say(player, skill.Name + " (" + spawned.Count + ").");
        }

        private static GameObject SpawnOne(Player caster, Vector3 pos, Quaternion rot, float hp, float seconds)
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            GameObject skelPrefab = ZNetScene.instance.GetPrefab("Skeleton");
            if (skelPrefab == null)
            {
                return null;
            }

            GameObject body = Object.Instantiate(skelPrefab, pos, rot);
            body.name = "vc_mirror_image";

            Character ch = body.GetComponent<Character>();
            if (ch != null)
            {
                ch.m_faction = Character.Faction.Players;
                ch.SetTamed(true);
                ch.m_name = caster.GetPlayerName();
                ch.SetMaxHealth(Mathf.Max(20f, hp));
                ch.SetHealth(Mathf.Max(20f, hp));
            }

            // Strip drops so mirror images never drop bones or trophies.
            CharacterDrop drop = body.GetComponent<CharacterDrop>();
            if (drop != null)
            {
                Object.Destroy(drop);
            }

            // Hide the skeleton's own renderers and replace with a Player visual wearing the caster's gear.
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }

            AttachPlayerVisual(body, caster);

            MirrorImageLife life = body.AddComponent<MirrorImageLife>();
            life.Seconds = seconds;
            life.OwnerId = caster.GetPlayerID();
            EffectVisuals.Flash(pos, "violet", 2.2f);
            return body;
        }

        private static void AttachPlayerVisual(GameObject host, Player caster)
        {
            if (ZNetScene.instance == null || caster == null)
            {
                return;
            }

            GameObject playerPrefab = ZNetScene.instance.GetPrefab("Player");
            if (playerPrefab == null)
            {
                return;
            }

            Transform visualSrc = playerPrefab.transform.Find("Visual");
            if (visualSrc == null)
            {
                return;
            }

            GameObject hold = new GameObject("vc_mirror_hold");
            hold.SetActive(false);
            GameObject visual = Object.Instantiate(visualSrc.gameObject, hold.transform);
            visual.name = "vc_mirror_visual";

            // Strip any non-visual/network scripts from the copied Visual.
            foreach (Component comp in visual.GetComponentsInChildren<Component>(true))
            {
                if (comp == null
                    || comp is Transform
                    || comp is Animator
                    || comp is SkinnedMeshRenderer
                    || comp is MeshRenderer
                    || comp is MeshFilter
                    || comp is LODGroup)
                {
                    continue;
                }

                Object.DestroyImmediate(comp);
            }

            visual.transform.SetParent(host.transform, false);
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            Object.DestroyImmediate(hold);

            // Copy the caster's model, hair, beard, colors, and currently equipped armor & weapons via public APIs.
            VisEquipment vis = host.GetComponent<VisEquipment>();
            if (vis == null)
            {
                vis = host.AddComponent<VisEquipment>();
            }

            VisEquipment srcVis = caster.GetComponent<VisEquipment>();
            if (srcVis != null)
            {
                CopyVisStructure(vis, visual.transform, srcVis);
            }

            vis.SetModel(caster.GetPlayerModel());
            vis.SetHairItem(caster.GetHair().GetStableHashCode());
            vis.SetBeardItem(caster.GetBeard().GetStableHashCode());
            vis.SetHairColor(caster.GetHairColor());

            Inventory inv = caster.GetInventory();
            if (inv != null)
            {
                List<ItemDrop.ItemData> equipped = inv.GetEquippedItems();
                for (int i = 0; i < equipped.Count; i++)
                {
                    ItemDrop.ItemData item = equipped[i];
                    if (item == null || item.m_dropPrefab == null)
                    {
                        continue;
                    }

                    int hash = item.m_dropPrefab.name.GetStableHashCode();
                    switch (item.m_shared.m_itemType)
                    {
                        case ItemDrop.ItemData.ItemType.Helmet:
                            vis.SetHelmetItem(hash);
                            break;
                        case ItemDrop.ItemData.ItemType.Chest:
                            vis.SetChestItem(hash);
                            break;
                        case ItemDrop.ItemData.ItemType.Legs:
                            vis.SetLegItem(hash);
                            break;
                        case ItemDrop.ItemData.ItemType.Shoulder:
                            vis.SetShoulderItem(hash, item.m_variant, item.m_quality);
                            break;
                        case ItemDrop.ItemData.ItemType.Utility:
                            vis.SetUtilityItem(hash);
                            break;
                        case ItemDrop.ItemData.ItemType.OneHandedWeapon:
                        case ItemDrop.ItemData.ItemType.TwoHandedWeapon:
                            vis.SetRightItem(hash, item.m_quality);
                            break;
                        case ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft:
                        case ItemDrop.ItemData.ItemType.Bow:
                        case ItemDrop.ItemData.ItemType.Shield:
                        case ItemDrop.ItemData.ItemType.Torch:
                            vis.SetLeftItem(hash, item.m_variant, item.m_quality);
                            break;
                    }
                }
            }
        }

        private static void CopyVisStructure(VisEquipment dst, Transform visualRoot, VisEquipment src)
        {
            dst.m_bodyModel = visualRoot.GetComponentInChildren<SkinnedMeshRenderer>(true);
            dst.m_models = src.m_models;
            dst.m_leftHand = FindChildByName(visualRoot, src.m_leftHand != null ? src.m_leftHand.name : "LeftHand_Attach");
            dst.m_rightHand = FindChildByName(visualRoot, src.m_rightHand != null ? src.m_rightHand.name : "RightHand_Attach");
            dst.m_helmet = FindChildByName(visualRoot, src.m_helmet != null ? src.m_helmet.name : "Helmet_attach");
            dst.m_backShield = FindChildByName(visualRoot, src.m_backShield != null ? src.m_backShield.name : "BackShield_attach");
            dst.m_backMelee = FindChildByName(visualRoot, src.m_backMelee != null ? src.m_backMelee.name : "BackOneHanded_attach");
            dst.m_backTwohandedMelee = FindChildByName(visualRoot, src.m_backTwohandedMelee != null ? src.m_backTwohandedMelee.name : "BackTwohanded_attach");
            dst.m_backBow = FindChildByName(visualRoot, src.m_backBow != null ? src.m_backBow.name : "BackBow_attach");
            dst.m_backTool = FindChildByName(visualRoot, src.m_backTool != null ? src.m_backTool.name : "BackTool_attach");
            dst.m_backAtgeir = FindChildByName(visualRoot, src.m_backAtgeir != null ? src.m_backAtgeir.name : "BackAtgeir_attach");
            dst.m_isPlayer = true;
        }

        private static Transform FindChildByName(Transform root, string name)
        {
            if (root == null || string.IsNullOrEmpty(name))
            {
                return null;
            }

            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }

        private static void TauntNearby(Player caster, Character decoy, float radius)
        {
            List<Character> all = Character.GetAllCharacters();
            for (int i = 0; i < all.Count; i++)
            {
                Character foe = all[i];
                if (foe == null || foe.IsDead() || foe is Player || foe.IsTamed() || foe == decoy)
                {
                    continue;
                }

                if (Vector3.Distance(foe.transform.position, decoy.transform.position) > radius)
                {
                    continue;
                }

                MonsterAI ai = foe.GetComponent<MonsterAI>();
                if (ai != null)
                {
                    ai.SetTarget(decoy);
                }
            }
        }

        internal static void ClearFor(long ownerId)
        {
            List<GameObject> existing;
            if (!activeClones.TryGetValue(ownerId, out existing))
            {
                return;
            }

            for (int i = 0; i < existing.Count; i++)
            {
                DestroyClone(existing[i]);
            }

            activeClones.Remove(ownerId);
        }

        private static void DestroyClone(GameObject go)
        {
            if (go == null)
            {
                return;
            }

            EffectVisuals.Flash(go.transform.position, "violet", 2f);
            if (ZNetScene.instance != null && go.GetComponent<ZNetView>() != null)
            {
                ZNetScene.instance.Destroy(go);
                return;
            }

            Object.Destroy(go);
        }

        private sealed class MirrorImageLife : MonoBehaviour
        {
            public float Seconds = 14f;
            public long OwnerId;
            private float age;

            private void Update()
            {                age += Time.deltaTime;
                Character ch = GetComponent<Character>();
                if (age >= Seconds || (ch != null && ch.IsDead()))
                {
                    DestroyClone(gameObject);
                }
            }
        }
    }
}
