using HarmonyLib;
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
            float levelBonus = Mathf.Clamp((level - 40) * 0.04f, 0f, 1.6f);
            return (baseSec + levelBonus) * EnchanterKit.SkillMultiplier(player);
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

            return baseHp * EnchanterKit.PowerScale(player);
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

            // Hide the skeleton's own renderers and replace with a copy of the caster's current appearance.
            foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = false;
            }

            MonsterAI ai = body.GetComponent<MonsterAI>();
            if (ai != null)
            {
                ai.enabled = false;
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
            if (caster == null)
            {
                return;
            }

            Transform src = caster.transform.Find("Visual");
            if (src == null)
            {
                return;
            }

            GameObject visual = Object.Instantiate(src.gameObject, host.transform);
            visual.name = "vc_mirror_visual";
            visual.transform.localPosition = Vector3.zero;
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            visual.SetActive(true);

            foreach (Collider col in visual.GetComponentsInChildren<Collider>(true))
            {
                col.enabled = false;
            }

            foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
            {
                r.enabled = true;
            }

            // Keep the copied model index aligned with the caster's public model (0 male, 1 female).
            int model = caster.GetPlayerModel();
            VisEquipment vis = visual.GetComponent<VisEquipment>();
            if (vis == null)
            {
                vis = host.GetComponent<VisEquipment>();
            }

            if (vis != null)
            {
                vis.SetModel(model);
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


    [HarmonyPatch(typeof(Character), nameof(Character.Damage))]
    internal static class MirrorImageDamagePatch
    {
        /// <summary>Mirror images deal no damage.</summary>
        /// <param name="hit">The incoming hit.</param>
        private static void Prefix(HitData hit)
        {
            if (hit == null)
            {
                return;
            }

            Character attacker = hit.GetAttacker();
            if (attacker == null || attacker.gameObject.name != "vc_mirror_image")
            {
                return;
            }

            hit.m_damage.m_damage = 0f;
            hit.m_damage.m_blunt = 0f;
            hit.m_damage.m_slash = 0f;
            hit.m_damage.m_pierce = 0f;
            hit.m_damage.m_chop = 0f;
            hit.m_damage.m_pickaxe = 0f;
            hit.m_damage.m_fire = 0f;
            hit.m_damage.m_frost = 0f;
            hit.m_damage.m_lightning = 0f;
            hit.m_damage.m_poison = 0f;
            hit.m_damage.m_spirit = 0f;
        }
    }
}
