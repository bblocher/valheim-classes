using System.IO;
using System.Reflection;
using HarmonyLib;
using Jotunn.Managers;
using ValheimClasses.UI;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// The Enchanter's Blank Scroll and Scroll of Revival. The Blank Scroll is held in the weapon slot while it is written.
    /// The Scroll of Revival stays a hotbar consumable.
    /// </summary>
    public static class ScrollOfRevival
    {
        /// <summary>Catalog op of Inscribe Scroll.</summary>
        public const string Op = "scroll";

        /// <summary>Prefab name of the Blank Scroll.</summary>
        public const string BlankPrefab = "vc_blank_scroll";

        /// <summary>Prefab name of the Scroll of Revival.</summary>
        public const string WrittenPrefab = "vc_revival_scroll";

        private const string SkillId = "enchanter.40.scroll";

        internal static void CreateItems()
        {
            Jotunn.Entities.CustomItem blank = RevivalAid.CreateItem(BlankPrefab, "LeatherScraps", "Blank Scroll", "An unmarked page. An Enchanter can write on it.",
                SkillId, ItemDrop.ItemData.ItemType.OneHandedWeapon, 1f, "Coal", "enchanter", "piece_workbench", "LeatherScraps");
            CustomScrollIcon(blank);
            if (blank != null)
            {
                ItemDrop.ItemData.SharedData shared = blank.ItemDrop.m_itemData.m_shared;
                shared.m_animationState = ItemDrop.ItemData.AnimationState.Unarmed;
                shared.m_skillType = Skills.SkillType.Unarmed;
                shared.m_equipDuration = 0f;
            }

            CustomScrollIcon(RevivalAid.CreateItem(WrittenPrefab, "LeatherScraps", "Scroll of Revival",
                "A written scroll. Use it on a fallen ally. They stand at 45% health. The scroll is destroyed. " + RevivalAid.RestoreTip(),
                SkillId, ItemDrop.ItemData.ItemType.Consumable, 1f, null, null, "enchanter_scroll_revive.png"));
        }

        // The Blank Scroll keeps the plain scroll; the written Scroll of Revival shows the Inscribe Scroll of Revive icon.
        private static void CustomScrollIcon(Jotunn.Entities.CustomItem custom, string icon = "revival_scroll.png")
        {
            if (custom == null || custom.ItemDrop == null || GUIManager.IsHeadless())
            {
                return;
            }

            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "icons", icon);
            if (!File.Exists(path))
            {
                return;
            }

            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!SkillIcons.TryLoadImage(texture, File.ReadAllBytes(path)))
            {
                return;
            }

            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;
            custom.ItemDrop.m_itemData.m_shared.m_icons = new[]
            {
                Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f)
            };
        }

        // Held blank scroll placement, in RightHand_Attach space (meters), the same palm spot as the held rune (0.3.302).
        // +X runs toward the fingertips, +Z toward the thumb, and -Y points out of the palm.
        // The LeatherScraps "attach" child is the scrap mesh itself, scaled 0.6, about 0.84 m across.
        // The equipped copy hides that mesh and shows a rolled scroll resting on the palm instead.
        // The hand spans about z = -0.065 to z = 0.12, so a 0.24 m roll shows past both sides of the hand.
        private static readonly Vector3 HeldCenter = new Vector3(0f, -0.03f, 0.02f);
        private const float RollLength = 0.24f;
        private const float RollRadius = 0.02f;
        private const float CapLength = 0.018f;
        private static Mesh rollMesh;
        private static Material parchmentMaterial;
        private static Material capMaterial;
        private static Material bandMaterial;

        // VisEquipment.AttachItem runs on every client that draws this player, the owner and everyone else alike,
        // whenever the right hand item changes. It instantiates the prefab's "attach" child under m_rightHand
        // with an identity local position and rotation.
        [HarmonyPatch(typeof(VisEquipment), "AttachItem")]
        private static class HeldScrollPatch
        {
            private static void Postfix(VisEquipment __instance, int itemHash, Transform joint, GameObject __result)
            {
                if (__result == null || joint == null || joint != __instance.m_rightHand)
                {
                    return;
                }

                if (itemHash != BlankPrefab.GetStableHashCode())
                {
                    return;
                }

                if (__result.transform.Find("vc_roll") != null)
                {
                    return;
                }

                Material leather = null;
                Renderer[] scraps = __result.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < scraps.Length; i++)
                {
                    if (leather == null && scraps[i] is MeshRenderer)
                    {
                        leather = scraps[i].sharedMaterial;
                    }

                    scraps[i].enabled = false;
                }

                Collider[] colliders = __result.GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                {
                    colliders[i].enabled = false;
                }

                __result.transform.localPosition = Vector3.zero;
                __result.transform.localRotation = Quaternion.identity;
                __result.transform.localScale = Vector3.one;

                GameObject roll = new GameObject("vc_roll");
                roll.layer = __result.layer;
                roll.transform.SetParent(__result.transform, false);
                roll.transform.localPosition = HeldCenter;
                // Lay the roll across the palm, from the thumb side toward the little finger.
                roll.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                roll.AddComponent<MeshFilter>().sharedMesh = RollMesh();
                MeshRenderer renderer = roll.AddComponent<MeshRenderer>();
                if (parchmentMaterial == null || parchmentMaterial.shader == null)
                {
                    parchmentMaterial = Solid(leather, "vc_scroll_parchment", new Color(0.93f, 0.84f, 0.62f));
                    capMaterial = Solid(leather, "vc_scroll_cap", new Color(0.42f, 0.24f, 0.12f));
                    bandMaterial = Solid(leather, "vc_scroll_band", new Color(0.62f, 0.10f, 0.08f));
                }

                renderer.sharedMaterials = new[] { parchmentMaterial, capMaterial, bandMaterial };
            }
        }

        // The leather scraps material cuts out every pixel whose texture alpha is under 0.5, and the corner of its
        // texture is fully transparent. A mesh without UVs samples that corner, so the 0.3.307 roll drew nothing.
        // Keep the game's shader for lighting, but give it a plain opaque texture and no cutout.
        private static Material Solid(Material source, string name, Color color)
        {
            Material material;
            if (source != null)
            {
                material = new Material(source);
            }
            else
            {
                Shader shader = Shader.Find("Custom/Creature");
                material = new Material(shader != null ? shader : Shader.Find("Standard"));
            }

            material.name = name;
            if (material.HasProperty("_MainTex"))
            {
                material.mainTexture = Texture2D.whiteTexture;
                material.mainTextureScale = Vector2.one;
                material.mainTextureOffset = Vector2.zero;
            }

            // Keep the normal map bound, since the shader may always sample it, and flatten it instead.
            if (material.HasProperty("_BumpScale"))
            {
                material.SetFloat("_BumpScale", 0f);
            }

            material.DisableKeyword("_ALPHATEST_ON");
            if (material.HasProperty("_Cutoff"))
            {
                material.SetFloat("_Cutoff", 0f);
            }

            if (material.HasProperty("_Color"))
            {
                material.color = color;
            }

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            if (material.HasProperty("_Glossiness"))
            {
                material.SetFloat("_Glossiness", 0.15f);
            }

            if (material.HasProperty("_Metallic"))
            {
                material.SetFloat("_Metallic", 0f);
            }

            return material;
        }

        // A rolled scroll along Y: a parchment cylinder (submesh 0) with a slightly wider roller at each end (submesh 1)
        // and a narrow red band around the middle (submesh 2).
        private static Mesh RollMesh()
        {
            if (rollMesh != null)
            {
                return rollMesh;
            }

            System.Collections.Generic.List<Vector3> vertices = new System.Collections.Generic.List<Vector3>();
            System.Collections.Generic.List<Vector3> normals = new System.Collections.Generic.List<Vector3>();
            System.Collections.Generic.List<int>[] parts = { new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>(), new System.Collections.Generic.List<int>() };
            float half = RollLength * 0.5f;
            Cylinder(vertices, normals, parts[0], RollRadius, -half + CapLength - 0.004f, half - CapLength + 0.004f);
            Cylinder(vertices, normals, parts[1], RollRadius + 0.005f, -half, -half + CapLength);
            Cylinder(vertices, normals, parts[1], RollRadius + 0.005f, half - CapLength, half);
            Cylinder(vertices, normals, parts[2], RollRadius + 0.002f, -0.012f, 0.012f);

            Vector2[] uvs = new Vector2[vertices.Count];
            Color[] colors = new Color[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3 v = vertices[i];
                uvs[i] = new Vector2(0.5f + (v.x * 8f) + (v.z * 5f), 0.5f + (v.y * 2f) + (v.z * 3f));
                colors[i] = Color.white;
            }

            Mesh mesh = new Mesh();
            mesh.name = "vc_rolled_scroll";
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.uv = uvs;
            mesh.colors = colors;
            mesh.subMeshCount = 3;
            for (int i = 0; i < 3; i++)
            {
                mesh.SetTriangles(parts[i], i);
            }

            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            rollMesh = mesh;
            return mesh;
        }

        private static void Cylinder(System.Collections.Generic.List<Vector3> vertices, System.Collections.Generic.List<Vector3> normals,
            System.Collections.Generic.List<int> triangles, float radius, float y0, float y1)
        {
            const int sides = 16;
            int start = vertices.Count;
            for (int i = 0; i <= sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                Vector3 normal = new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                vertices.Add(normal * radius + Vector3.up * y0);
                vertices.Add(normal * radius + Vector3.up * y1);
                normals.Add(normal);
                normals.Add(normal);
            }

            for (int i = 0; i < sides; i++)
            {
                int a = start + i * 2;
                triangles.Add(a);
                triangles.Add(a + 1);
                triangles.Add(a + 2);
                triangles.Add(a + 2);
                triangles.Add(a + 1);
                triangles.Add(a + 3);
            }

            // Caps.
            for (int end = 0; end < 2; end++)
            {
                float y = end == 0 ? y0 : y1;
                Vector3 normal = end == 0 ? Vector3.down : Vector3.up;
                int center = vertices.Count;
                vertices.Add(Vector3.up * y);
                normals.Add(normal);
                int ring = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    vertices.Add(new Vector3(Mathf.Cos(angle) * radius, y, Mathf.Sin(angle) * radius));
                    normals.Add(normal);
                }

                for (int i = 0; i < sides; i++)
                {
                    int a = ring + i;
                    int b = ring + (i + 1) % sides;
                    triangles.Add(center);
                    triangles.Add(end == 0 ? a : b);
                    triangles.Add(end == 0 ? b : a);
                }
            }
        }

        internal static ItemDrop.ItemData HeldBlank(Player player)
        {
            ItemDrop.ItemData held = player != null ? player.GetCurrentWeapon() : null;
            return RevivalAid.Is(held, BlankPrefab) ? held : null;
        }

        internal static bool CanInscribe(Player player)
        {
            if (HeldBlank(player) != null)
            {
                return true;
            }

            EffectVisuals.Say(player, "Equip a Blank Scroll.");
            return false;
        }

        /// <summary>
        /// Turns the equipped Blank Scroll this writing started with into a Scroll of Revival in the inventory.
        /// </summary>
        /// <param name="player">The Enchanter who finished writing.</param>
        /// <param name="blank">The Blank Scroll recorded when the writing began.</param>
        /// <returns>True when the scroll was written.</returns>
        internal static bool Finish(Player player, ItemDrop.ItemData blank)
        {
            if (blank == null || HeldBlank(player) != blank)
            {
                return false;
            }

            bool made;
            RevivalAid.Replace(player, blank, WrittenPrefab, out made);
            if (made)
            {
                EffectVisuals.Say(player, "The scroll is written.");
            }

            return made;
        }

        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.UseItem))]
        private static class UsePatch
        {
            private static bool Prefix(Humanoid __instance, Inventory inventory, ItemDrop.ItemData item)
            {
                // The Blank Scroll is a held item, so using it equips it the normal way.
                if (!RevivalAid.Is(item, WrittenPrefab))
                {
                    return true;
                }

                Player player = __instance as Player;
                if (player == null || player != Player.m_localPlayer)
                {
                    return false;
                }

                if ((inventory != null && inventory != player.GetInventory()) || !RevivalAid.Carries(player, item))
                {
                    return false;
                }

                if (RevivalAid.Down(player) || FeignBody.Active(player))
                {
                    return false;
                }

                RevivalAid.BeginUse(player, item, "Scroll of Revival", false);
                return false;
            }
        }

        // Holding the Blank Scroll never swings or deals damage.
        [HarmonyPatch(typeof(Humanoid), nameof(Humanoid.StartAttack))]
        private static class AttackPatch
        {
            [HarmonyPriority(Priority.Low)]
            private static bool Prefix(Humanoid __instance, ref bool __result)
            {
                Player player = __instance as Player;
                if (player == null || player != Player.m_localPlayer || HeldBlank(player) == null)
                {
                    return true;
                }

                __result = false;
                return false;
            }
        }

        // Only a finished channel may use up a scroll.
        [HarmonyPatch(typeof(Player), nameof(Player.ConsumeItem))]
        private static class ConsumePatch
        {
            private static bool Prefix(ItemDrop.ItemData item, ref bool __result)
            {
                if (!RevivalAid.Is(item, WrittenPrefab))
                {
                    return true;
                }

                __result = false;
                return false;
            }
        }
    }
}
