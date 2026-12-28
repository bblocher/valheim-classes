using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using System.Globalization;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Registers the eight craftable Ancient Book of Knowledge Volume I–VIII pedestal pieces on the Hammer (Misc tab).
    /// Each volume combines a biome-themed carved stone base carrying bright pulsing runes, a distinct wood top table/lectern,
    /// and a solid open worn brown leather tome with dirty-white aged parchment pages that opens the F8 class selection view.
    /// </summary>
    internal static class KnowledgeBookPieces
    {
        internal const string PrefabPrefix = "vc_knowledge_book_";

        internal static readonly string[] Numerals = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII" };

        private static readonly string[] Descriptions =
        {
            "Meadows Fieldstone Pedestal — a compact rough-hewn fieldstone stump with flint pegs, rustic pine planks, glowing runes, and an open worn leather tome.",
            "Black Forest Lectern — a stepped mossy forest-stone pillar with burnished bronze collars, a slanted Core Wood reading desk, glowing runes, and an open worn leather tome.",
            "Swamp Crypt Pedestal — an octagonal dark crypt-masonry column with forged iron straps and brackets, a knotted Ancient Bark desk, glowing runes, and an open worn leather tome.",
            "Mountain Obsidian Pedestal — a faceted volcanic obsidian obelisk with hammered silver filigree, crystal finials, a frosted timber tabletop, glowing runes, and an open worn leather tome.",
            "Plains Sandstone Altar — a tiered sandstone altar with four corner pilasters, Black Metal braces, a tar-caulked Fine Wood lectern, glowing runes, and an open worn leather tome.",
            "Mistlands Marble Pedestal — a hexagonal Black Marble dais with flying Dvergr buttresses, eitr-crystal sconces, a golden Yggdrasil wood desk, glowing runes, and an open worn leather tome.",
            "Ashlands Grausten Monolith — a buttressed volcanic Grausten fortress pillar with double Flametal armor collars, horned ember prongs, a charred Ashwood altar, and an open worn leather tome.",
            "Deep North Glacier Monument — a three-tiered frost-grausten dais with detached Nordic pillars, a Bloodgold crown, floating Frostcore spires, a carved Timberwood lectern, and a hovering worn leather tome."
        };

        private static readonly string[] BodySkins =
        {
            "knowledge_stone_meadows",
            "knowledge_stone_forest",
            "knowledge_stone_swamp",
            "knowledge_stone_mountain",
            "knowledge_stone_plains",
            "knowledge_stone_mistlands",
            "knowledge_stone_ashlands",
            "knowledge_stone_deepnorth"
        };

        private static readonly float[] BodyGloss = { 0.08f, 0.10f, 0.22f, 0.42f, 0.12f, 0.36f, 0.18f, 0.28f };
        private static readonly float[] BodyMetallic = { 0.00f, 0.00f, 0.04f, 0.14f, 0.00f, 0.10f, 0.06f, 0.08f };

        private static readonly string[] TrimSkins =
        {
            "knowledge_trim_flint",
            "knowledge_trim_bronze",
            "knowledge_trim_iron",
            "knowledge_trim_silver",
            "knowledge_trim_blackmetal",
            "knowledge_trim_dvergr",
            "knowledge_trim_flametal",
            "knowledge_trim_bloodgold"
        };

        private static readonly float[] TrimGloss = { 0.16f, 0.54f, 0.42f, 0.72f, 0.64f, 0.62f, 0.58f, 0.74f };
        private static readonly float[] TrimMetallic = { 0.06f, 0.68f, 0.58f, 0.80f, 0.74f, 0.72f, 0.68f, 0.82f };

        private static readonly string[] WoodSkins =
        {
            "knowledge_wood_meadows",
            "knowledge_wood_corewood",
            "knowledge_wood_ancientbark",
            "knowledge_wood_frostedbark",
            "knowledge_wood_finewood",
            "knowledge_wood_yggdrasil",
            "knowledge_wood_ashwood",
            "knowledge_wood_timberwood"
        };

        private static readonly float[] WoodGloss = { 0.10f, 0.14f, 0.22f, 0.24f, 0.30f, 0.28f, 0.16f, 0.26f };

        private static readonly Color[] CrystalColors =
        {
            new Color(0.50f, 0.90f, 1.00f, 0.90f), // Vol I (unused)
            new Color(0.50f, 0.90f, 1.00f, 0.90f), // Vol II (unused)
            new Color(0.40f, 0.95f, 0.60f, 0.90f), // Vol III (unused)
            new Color(0.72f, 0.92f, 1.00f, 0.92f), // Vol IV Mountain pale crystal
            new Color(1.00f, 0.86f, 0.45f, 0.90f), // Vol V (unused)
            new Color(0.84f, 0.42f, 1.00f, 0.95f), // Vol VI Mistlands eitr crystal
            new Color(1.00f, 0.46f, 0.14f, 0.95f), // Vol VII Ashlands molten ember crystal
            new Color(0.42f, 0.96f, 1.00f, 0.95f)  // Vol VIII Deep North Frostcore spire
        };

        private struct RecipeEntry
        {
            internal readonly string Prefab;
            internal readonly string DisplayName;
            internal readonly int Amount;

            internal RecipeEntry(string prefab, string displayName, int amount)
            {
                Prefab = prefab;
                DisplayName = displayName;
                Amount = amount;
            }
        }

        private static readonly RecipeEntry[][] VolumeRecipes =
        {
            // Volume I — Meadows
            new[]
            {
                new RecipeEntry("Wood", "Wood", 10),
                new RecipeEntry("Stone", "Stone", 10),
                new RecipeEntry("LeatherScraps", "Leather scraps", 1),
                new RecipeEntry("Flint", "Flint", 1)
            },
            // Volume II — Black Forest
            new[]
            {
                new RecipeEntry("RoundLog", "Core wood", 10),
                new RecipeEntry("Stone", "Stone", 10),
                new RecipeEntry("DeerHide", "Deer hide", 1),
                new RecipeEntry("Bronze", "Bronze", 1),
                new RecipeEntry("SurtlingCore", "Surtling core", 1)
            },
            // Volume III — Swamp
            new[]
            {
                new RecipeEntry("ElderBark", "Ancient bark", 10),
                new RecipeEntry("Stone", "Stone", 10),
                new RecipeEntry("TrollHide", "Troll hide", 1),
                new RecipeEntry("Iron", "Iron", 1),
                new RecipeEntry("Guck", "Guck", 2)
            },
            // Volume IV — Mountain
            new[]
            {
                new RecipeEntry("ElderBark", "Ancient bark", 10),
                new RecipeEntry("Obsidian", "Obsidian", 10),
                new RecipeEntry("WolfPelt", "Wolf pelt", 1),
                new RecipeEntry("Silver", "Silver", 1),
                new RecipeEntry("Crystal", "Crystal", 1)
            },
            // Volume V — Plains
            new[]
            {
                new RecipeEntry("FineWood", "Fine wood", 10),
                new RecipeEntry("Stone", "Stone", 10),
                new RecipeEntry("LoxPelt", "Lox pelt", 1),
                new RecipeEntry("BlackMetal", "Black metal", 1),
                new RecipeEntry("Tar", "Tar", 2)
            },
            // Volume VI — Mistlands
            new[]
            {
                new RecipeEntry("YggdrasilWood", "Yggdrasil wood", 10),
                new RecipeEntry("BlackMarble", "Black marble", 10),
                new RecipeEntry("ScaleHide", "Scale hide", 1),
                new RecipeEntry("Eitr", "Refined eitr", 1),
                new RecipeEntry("Carapace", "Carapace", 2)
            },
            // Volume VII — Ashlands
            new[]
            {
                new RecipeEntry("Blackwood", "Ashwood", 10),
                new RecipeEntry("Grausten", "Grausten", 10),
                new RecipeEntry("AskHide", "Asksvin hide", 1),
                new RecipeEntry("FlametalNew", "Flametal", 1),
                new RecipeEntry("MoltenCore", "Molten core", 1)
            },
            // Volume VIII — Deep North
            new[]
            {
                new RecipeEntry("Frostwood", "Timberwood", 10),
                new RecipeEntry("Grausten", "Grausten", 10),
                new RecipeEntry("MooseHide", "Moose hide", 1),
                new RecipeEntry("Gold", "Bloodgold", 1),
                new RecipeEntry("FrostCore", "Frostcore", 1)
            }
        };

        private static readonly List<GameObject> prefabs = new List<GameObject>();
        private static readonly Dictionary<string, Texture2D> textureCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();
        private static readonly Sprite[] iconCache = new Sprite[KnowledgeBookGeometry.Variations];
        private static GameObject holder;
        private static Texture2D auraHaloTexture;

        /// <summary>
        /// Reads the volume number (1-8) from a Knowledge Book prefab name such as "vc_knowledge_book_3" or "vc_knowledge_book_3(Clone)".
        /// </summary>
        /// <param name="objectName">The GameObject or prefab name to inspect.</param>
        /// <returns>The volume number, or 0 when the name is not a Knowledge Book volume.</returns>
        internal static int VolumeFromName(string objectName)
        {
            if (string.IsNullOrEmpty(objectName) || !objectName.StartsWith(PrefabPrefix, StringComparison.Ordinal))
            {
                return 0;
            }

            int end = PrefabPrefix.Length;
            while (end < objectName.Length && char.IsDigit(objectName[end]))
            {
                end++;
            }

            int parsed;
            if (end > PrefabPrefix.Length &&
                int.TryParse(objectName.Substring(PrefabPrefix.Length, end - PrefabPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out parsed) &&
                parsed >= 1 && parsed <= KnowledgeBookGeometry.Variations)
            {
                return parsed;
            }

            return 0;
        }

        /// <summary>
        /// Finds which Knowledge Book volume a placed pedestal belongs to, preferring the networked prefab hash
        /// stored on its ZDO and falling back to the GameObject name.
        /// </summary>
        /// <param name="behaviour">The placed pedestal behaviour.</param>
        /// <returns>The volume number (1-8), or 0 when it cannot be determined.</returns>
        internal static int VolumeFromPlacedObject(KnowledgeBookBehaviour behaviour)
        {
            if (behaviour == null)
            {
                return 0;
            }

            try
            {
                ZNetView view = behaviour.GetComponent<ZNetView>();
                ZDO zdo = view != null && view.IsValid() ? view.GetZDO() : null;
                if (zdo != null && ZNetScene.instance != null)
                {
                    GameObject prefab = ZNetScene.instance.GetPrefab(zdo.GetPrefab());
                    if (prefab != null)
                    {
                        int fromPrefab = VolumeFromName(prefab.name);
                        if (fromPrefab >= 1)
                        {
                            return fromPrefab;
                        }
                    }
                }
            }
            catch (Exception)
            {
                // Fall back to the object name below.
            }

            return VolumeFromName(behaviour.gameObject.name);
        }

        private static readonly string[] StoneEffectDonors = { "stone_wall_2x1", "stone_pillar", "piece_stonecutter", "stone_wall_1x1", "stone_floor" };
        private static readonly string[] WoodEffectDonors = { "piece_workbench", "wood_wall_half", "woodwall" };

        private static GameObject FindEffectDonor(ZNetScene scene, string[] names, bool wantPlace)
        {
            if (scene == null)
            {
                return null;
            }

            for (int i = 0; i < names.Length; i++)
            {
                GameObject donor = scene.GetPrefab(names[i]);
                if (donor == null)
                {
                    continue;
                }

                if (wantPlace)
                {
                    Piece piece = donor.GetComponent<Piece>();
                    if (piece != null && piece.m_placeEffect != null && piece.m_placeEffect.m_effectPrefabs != null && piece.m_placeEffect.m_effectPrefabs.Length > 0)
                    {
                        return donor;
                    }
                }
                else
                {
                    WearNTear wear = donor.GetComponent<WearNTear>();
                    if (wear != null && wear.m_destroyedEffect != null && wear.m_destroyedEffect.m_effectPrefabs != null && wear.m_destroyedEffect.m_effectPrefabs.Length > 0)
                    {
                        return donor;
                    }
                }
            }

            return null;
        }

        /// <summary>
        /// Copies vanilla build, hit, and destroy sound/VFX lists onto every Knowledge Book volume so placing and
        /// removing them sounds like the vanilla stone and wood pieces they are built from.
        /// Runs after ZNetScene.Awake so the vanilla prefab lookup table is populated.
        /// </summary>
        /// <param name="scene">The active network scene.</param>
        private static void ApplyPieceEffects(ZNetScene scene)
        {
            GameObject placeDonor = FindEffectDonor(scene, StoneEffectDonors, true) ?? FindEffectDonor(scene, WoodEffectDonors, true);
            GameObject wearDonor = FindEffectDonor(scene, StoneEffectDonors, false) ?? FindEffectDonor(scene, WoodEffectDonors, false);
            Piece donorPiece = placeDonor != null ? placeDonor.GetComponent<Piece>() : null;
            WearNTear donorWear = wearDonor != null ? wearDonor.GetComponent<WearNTear>() : null;

            int applied = 0;
            foreach (GameObject prefab in prefabs)
            {
                if (prefab == null)
                {
                    continue;
                }

                Piece piece = prefab.GetComponent<Piece>();
                if (piece != null && donorPiece != null)
                {
                    piece.m_placeEffect = donorPiece.m_placeEffect;
                }

                WearNTear wear = prefab.GetComponent<WearNTear>();
                if (wear != null && donorWear != null)
                {
                    wear.m_destroyedEffect = donorWear.m_destroyedEffect;
                    wear.m_hitEffect = donorWear.m_hitEffect;
                    wear.m_switchEffect = donorWear.m_switchEffect;
                }

                applied++;
            }

            Debug.Log("Valheim Classes Ancient Book of Knowledge effects: place from " +
                (placeDonor != null ? placeDonor.name : "none") + ", wear from " +
                (wearDonor != null ? wearDonor.name : "none") + " on " + applied + " volumes.");
        }

        private static void EnsurePrefabs(ZNetScene scene)
        {
            if (scene == null || prefabs.Count > 0)
            {
                return;
            }

            if (holder == null)
            {
                holder = new GameObject("vc_knowledge_book_holder");
                holder.SetActive(false);
                UnityEngine.Object.DontDestroyOnLoad(holder);
            }

            for (int v = 1; v <= KnowledgeBookGeometry.Variations; v++)
            {
                try
                {
                    prefabs.Add(MakePrefab(v, scene));
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not build Ancient Book of Knowledge Volume " + Numerals[v - 1] + ": " + ex);
                }
            }
        }

        private static GameObject MakePrefab(int variation, ZNetScene scene)
        {
            int idx = variation - 1;
            GameObject prefab = new GameObject(PrefabPrefix + variation);
            prefab.transform.SetParent(holder.transform, false);

            ZNetView view = prefab.AddComponent<ZNetView>();
            view.m_persistent = true;
            view.m_type = ZDO.ObjectType.Default;

            Piece piece = prefab.AddComponent<Piece>();
            piece.m_name = "Ancient Book of Knowledge Volume " + Numerals[idx];
            piece.m_description = Descriptions[idx];
            piece.m_category = Piece.PieceCategory.Misc;
            piece.m_usage = Piece.UsageTagFlags.Misc;
            piece.m_resources = new Piece.Requirement[0];
            piece.m_craftingStation = null;
            piece.m_canBeRemoved = true;
            piece.m_canRotate = true;
            piece.m_clipGround = true;
            piece.m_clipEverything = true;
            piece.m_enabled = true;
            piece.m_icon = LoadIcon(variation);

            WearNTear wear = prefab.AddComponent<WearNTear>();
            wear.m_health = 600f;
            wear.m_materialType = WearNTear.MaterialType.Stone;
            wear.m_supports = false;
            wear.m_noSupportWear = true;
            wear.m_noRoofWear = false;
            wear.m_burnable = false;
            wear.m_ashDamageImmune = true;

            int layer = LayerMask.NameToLayer("piece");
            if (layer < 0)
            {
                layer = 0;
            }

            prefab.layer = layer;

            KnowledgeBookGeometry.Design design = KnowledgeBookGeometry.Build(variation);
            string baseName = prefab.name;

            Material bodyMat = SkinnedMaterial(scene, BodySkins[idx], BodyGloss[idx], BodyMetallic[idx], Color.white);
            Material trimMat = SkinnedMaterial(scene, TrimSkins[idx], TrimGloss[idx], TrimMetallic[idx], Color.white);
            Material woodTopMat = SkinnedMaterial(scene, WoodSkins[idx], WoodGloss[idx], 0f, Color.white);
            Material leatherMat = SkinnedMaterial(scene, "knowledge_book_leather", 0.18f, 0.04f, Color.white);
            Material pagesMat = SkinnedMaterial(scene, "knowledge_book_pages", 0.03f, 0f, Color.white);
            Material runeMat = RuneBaseMaterial();

            AddPart(prefab.transform, "body", layer, WizardSpire.ToMesh(design.Body, baseName + "_body"), bodyMat);
            if (design.Trim.Verts.Count > 0)
            {
                AddPart(prefab.transform, "trim", layer, WizardSpire.ToMesh(design.Trim, baseName + "_trim"), trimMat);
            }

            AddPart(prefab.transform, "wood_top", layer, WizardSpire.ToMesh(design.WoodTop, baseName + "_wood_top"), woodTopMat);
            AddPart(prefab.transform, "runes", layer, WizardSpire.ToMesh(design.Runes, baseName + "_runes"), runeMat);
            if (design.Crystals.Verts.Count > 0)
            {
                Material crystalMat = CrystalMaterial(CrystalColors[idx], baseName + "_crystal_mat");
                AddPart(prefab.transform, "crystals", layer, WizardSpire.ToMesh(design.Crystals, baseName + "_crystals"), crystalMat);
            }

            // Book (and floating collar on Volume III) live under a dedicated pivot so Volume III can gently bob.
            GameObject bookPivot = Child(prefab.transform, "book_pivot", layer, Vector3.zero);
            AddPart(bookPivot.transform, "book_cover", layer, WizardSpire.ToMesh(design.BookCover, baseName + "_cover"), leatherMat);
            AddPart(bookPivot.transform, "book_pages", layer, WizardSpire.ToMesh(design.BookPages, baseName + "_pages"), pagesMat);
            if (design.FloatingTrim.Verts.Count > 0)
            {
                AddPart(bookPivot.transform, "floating_trim", layer, WizardSpire.ToMesh(design.FloatingTrim, baseName + "_float_trim"), trimMat);
            }

            // Box colliders only so Valheim's placement ghost stays clean.
            for (int i = 0; i < design.Hits.Count; i++)
            {
                GameObject hit = Child(prefab.transform, "hit", layer, design.Hits[i].Center);
                hit.AddComponent<BoxCollider>().size = design.Hits[i].Size;
            }

            KnowledgeBookBehaviour behaviour = prefab.AddComponent<KnowledgeBookBehaviour>();
            behaviour.VariationIndex = variation;
            behaviour.BookAuraLocalPos = design.BookCenter;
            behaviour.RuneLightLocalPos = design.RuneLightPos;
            behaviour.HoverBook = design.HoverBook;
            return prefab;
        }

        private static GameObject Child(Transform root, string name, int layer, Vector3 position)
        {
            GameObject part = new GameObject(name);
            part.layer = layer;
            part.transform.SetParent(root, false);
            part.transform.localPosition = position;
            return part;
        }

        private static void AddPart(Transform root, string name, int layer, Mesh mesh, Material material)
        {
            GameObject part = Child(root, name, layer, Vector3.zero);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (name == "runes" || name == "crystals")
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        internal static Texture2D LoadTexture(string name, bool clamp)
        {
            Texture2D cached;
            if (textureCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            byte[] bytes = ReadTextureBytes(name);
            if (bytes != null && bytes.Length > 0)
            {
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
                if (SkillIcons.TryLoadImage(tex, bytes))
                {
                    tex.name = name;
                    tex.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                    tex.filterMode = FilterMode.Trilinear;
                    tex.Apply(true);
                    textureCache[name] = tex;
                    return tex;
                }

                UnityEngine.Object.Destroy(tex);
            }

            Texture2D fallback = ProceduralFallbackTexture(name, clamp);
            textureCache[name] = fallback;
            return fallback;
        }

        private static byte[] ReadTextureBytes(string name)
        {
            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "textures", name + ".png");
            if (File.Exists(path))
            {
                try
                {
                    return File.ReadAllBytes(path);
                }
                catch (Exception)
                {
                }
            }

            Assembly asm = typeof(KnowledgeBookPieces).Assembly;
            using (Stream stream = asm.GetManifestResourceStream("ValheimClasses.Textures." + name + ".png"))
            {
                if (stream == null)
                {
                    return null;
                }

                using (MemoryStream ms = new MemoryStream())
                {
                    stream.CopyTo(ms);
                    return ms.ToArray();
                }
            }
        }

        private static Texture2D ProceduralFallbackTexture(string name, bool clamp)
        {
            const int size = 128;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            tex.name = name + "_proc";
            tex.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;

            bool isWood = name.Contains("wood");
            bool isLeather = name.Contains("leather");
            bool isPages = name.Contains("pages");
            bool isRunes = name.Contains("runes");

            for (int y = 0; y < size; y++)
            {
                float v = y / (float)size;
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    if (isRunes)
                    {
                        bool border = x < 8 || x >= size - 8 || y < 8 || y >= size - 8;
                        bool stem = Mathf.Abs(x - (size / 2)) < 5 && y > 16 && y < size - 16;
                        bool diag = Mathf.Abs((x - (size / 2)) - (y - (size / 2))) < 5 && y > 24 && y < size - 24;
                        float a = (border || stem || diag) ? 1f : 0f;
                        tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                    }
                    else if (isWood)
                    {
                        float grain = 0.5f + (0.5f * Mathf.Sin(((u * 18f) + (Mathf.PerlinNoise(u * 4f, v * 2f) * 3f)) * Mathf.PI));
                        float seam = ((u * 4f) % 1f < 0.04f) ? 0.45f : 1f;
                        float s = (0.72f + (0.28f * grain)) * seam;
                        tex.SetPixel(x, y, new Color(0.54f * s, 0.34f * s, 0.18f * s, 1f));
                    }
                    else if (isLeather)
                    {
                        float n = 0.78f + (0.22f * Mathf.PerlinNoise(u * 8f, v * 8f));
                        tex.SetPixel(x, y, new Color(0.40f * n, 0.24f * n, 0.13f * n, 1f));
                    }
                    else if (isPages)
                    {
                        float n = 0.86f + (0.14f * Mathf.PerlinNoise(u * 7f, v * 7f));
                        tex.SetPixel(x, y, new Color(0.92f * n, 0.90f * n, 0.84f * n, 1f));
                    }
                    else
                    {
                        float n = 0.45f + (0.28f * Mathf.PerlinNoise(u * 6f, v * 6f));
                        tex.SetPixel(x, y, new Color(n, n, n * 1.02f, 1f));
                    }
                }
            }

            tex.Apply(true);
            return tex;
        }

        private static Sprite LoadIcon(int variation)
        {
            if (iconCache[variation - 1] != null)
            {
                return iconCache[variation - 1];
            }

            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "icons", "knowledge_book_" + variation + ".png");
            if (File.Exists(path))
            {
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (SkillIcons.TryLoadImage(tex, File.ReadAllBytes(path)))
                {
                    tex.name = "vc_knowledge_book_icon_" + variation;
                    Sprite sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), tex.width);
                    sprite.name = tex.name;
                    iconCache[variation - 1] = sprite;
                    return sprite;
                }

                UnityEngine.Object.Destroy(tex);
            }

            Texture2D fallback = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            Color[] px = new Color[64 * 64];
            for (int i = 0; i < px.Length; i++)
            {
                px[i] = new Color(0.24f, 0.30f, 0.42f, 1f);
            }

            fallback.SetPixels(px);
            fallback.Apply();
            Sprite fb = Sprite.Create(fallback, new Rect(0f, 0f, 64f, 64f), new Vector2(0.5f, 0.5f), 64f);
            iconCache[variation - 1] = fb;
            return fb;
        }

        private static Material SkinnedMaterial(ZNetScene scene, string texName, float gloss, float metallic, Color tint)
        {
            string key = texName + "_" + gloss.ToString("F2") + "_" + metallic.ToString("F2") + "_" + tint.r.ToString("F2") + "_" + tint.g.ToString("F2") + "_" + tint.b.ToString("F2");
            Material cached;
            if (materialCache.TryGetValue(key, out cached) && cached != null && cached.shader != null)
            {
                return cached;
            }

            Shader shader = Shader.Find("Standard");
            if (shader == null)
            {
                Material baseRock = WizardSpire.Stone(scene);
                shader = baseRock != null ? baseRock.shader : null;
            }

            if (shader == null)
            {
                return WizardSpire.Stone(scene);
            }

            Material mat = new Material(shader);
            mat.name = "vc_kb_" + texName;
            bool clamp = texName == "knowledge_book_pages" || texName == "knowledge_book_leather";
            Texture2D tex = LoadTexture(texName, clamp);
            if (tex != null)
            {
                mat.mainTexture = tex;
            }

            if (mat.HasProperty("_Color"))
            {
                mat.color = tint;
            }

            if (mat.HasProperty("_Glossiness"))
            {
                mat.SetFloat("_Glossiness", gloss);
            }

            if (mat.HasProperty("_Metallic"))
            {
                mat.SetFloat("_Metallic", metallic);
            }

            if (mat.HasProperty("_Cutoff"))
            {
                mat.SetFloat("_Cutoff", 0f);
            }

            if (mat.HasProperty("_ZWrite"))
            {
                mat.SetFloat("_ZWrite", 1f);
            }

            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHABLEND_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.renderQueue = (int)RenderQueue.Geometry;
            materialCache[key] = mat;
            return mat;
        }

        private static Material CrystalMaterial(Color color, string matName)
        {
            Material cached;
            if (materialCache.TryGetValue(matName, out cached) && cached != null)
            {
                return cached;
            }

            Material glow = WizardSpire.Glow();
            Material mat = glow != null ? new Material(glow) : new Material(Shader.Find("Sprites/Default"));
            mat.name = matName;
            mat.color = color;
            materialCache[matName] = mat;
            return mat;
        }

        internal static Material RuneBaseMaterial()
        {
            Material cached;
            if (materialCache.TryGetValue("runes_base", out cached) && cached != null && cached.shader != null)
            {
                return cached;
            }

            Material glow = WizardSpire.Glow();
            Material mat = glow != null ? new Material(glow) : new Material(Shader.Find("Sprites/Default"));
            mat.name = "vc_kb_runes";
            Texture2D runeTex = LoadTexture("knowledge_runes_panel", true);
            if (runeTex != null)
            {
                mat.mainTexture = runeTex;
            }

            mat.color = new Color(0.45f, 0.95f, 1f, 1f);
            materialCache["runes_base"] = mat;
            return mat;
        }

        internal static Texture2D AuraHaloTexture()
        {
            if (auraHaloTexture != null)
            {
                return auraHaloTexture;
            }

            const int size = 64;
            auraHaloTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            auraHaloTexture.name = "vc_kb_aura_halo";
            auraHaloTexture.wrapMode = TextureWrapMode.Clamp;
            auraHaloTexture.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (((x + 0.5f) / size) - 0.5f) * 2f;
                    float dy = (((y + 0.5f) / size) - 0.5f) * 2f;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float falloff = Mathf.Clamp01(1f - dist);
                    falloff = falloff * falloff * (3f - (2f * falloff));
                    auraHaloTexture.SetPixel(x, y, new Color(1f, 1f, 1f, falloff));
                }
            }

            auraHaloTexture.Apply();
            return auraHaloTexture;
        }

        private static GameObject FindItem(string prefabName, string displayName)
        {
            GameObject item = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(prefabName) : null;
            if (item == null && ZNetScene.instance != null)
            {
                item = ZNetScene.instance.GetPrefab(prefabName);
            }

            if (item != null)
            {
                return item;
            }

            // Fallback scan of ObjectDB.instance.m_items matching localized display name or prefab name case-insensitively.
            if (ObjectDB.instance != null && ObjectDB.instance.m_items != null)
            {
                string targetDisplay = string.IsNullOrEmpty(displayName) ? string.Empty : displayName.Trim();
                string compactDisplay = targetDisplay.Replace(" ", string.Empty);
                for (int i = 0; i < ObjectDB.instance.m_items.Count; i++)
                {
                    GameObject candidate = ObjectDB.instance.m_items[i];
                    if (candidate == null)
                    {
                        continue;
                    }

                    if (string.Equals(candidate.name, prefabName, StringComparison.OrdinalIgnoreCase) ||
                        (!string.IsNullOrEmpty(compactDisplay) && string.Equals(candidate.name, compactDisplay, StringComparison.OrdinalIgnoreCase)))
                    {
                        return candidate;
                    }

                    ItemDrop drop = candidate.GetComponent<ItemDrop>();
                    if (drop != null && drop.m_itemData != null && drop.m_itemData.m_shared != null && !string.IsNullOrEmpty(targetDisplay))
                    {
                        string rawName = drop.m_itemData.m_shared.m_name;
                        string localized = Localization.instance != null ? Localization.instance.Localize(rawName) : rawName;
                        if (string.Equals(localized != null ? localized.Trim() : string.Empty, targetDisplay, StringComparison.OrdinalIgnoreCase))
                        {
                            return candidate;
                        }
                    }
                }
            }

            return null;
        }

        private static bool ApplyRecipe(Piece piece, int variation)
        {
            if (piece == null || variation < 1 || variation > VolumeRecipes.Length)
            {
                return false;
            }

            RecipeEntry[] entries = VolumeRecipes[variation - 1];
            Piece.Requirement[] reqs = new Piece.Requirement[entries.Length];
            for (int i = 0; i < entries.Length; i++)
            {
                GameObject go = FindItem(entries[i].Prefab, entries[i].DisplayName);
                ItemDrop drop = go != null ? go.GetComponent<ItemDrop>() : null;
                if (drop == null)
                {
                    Debug.LogWarning(
                        "Valheim Classes Ancient Book of Knowledge Volume " + Numerals[variation - 1] +
                        " could not resolve ingredient '" + entries[i].Prefab + "' ('" + entries[i].DisplayName + "').");
                    return false;
                }

                reqs[i] = new Piece.Requirement
                {
                    m_resItem = drop,
                    m_amount = entries[i].Amount,
                    m_recover = true
                };
            }

            piece.m_resources = reqs;
            return true;
        }

        private static void AddToHammer()
        {
            EnsurePrefabs(ZNetScene.instance);
            PieceTable table = WizardSpire.HammerTable();
            if (table == null || table.m_pieces == null)
            {
                return;
            }

            for (int i = 0; i < prefabs.Count; i++)
            {
                Piece piece = prefabs[i].GetComponent<Piece>();
                if (ApplyRecipe(piece, i + 1) && !table.m_pieces.Contains(prefabs[i]))
                {
                    table.m_pieces.Add(prefabs[i]);
                }
            }
        }

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static class SceneAwake
        {
            private static void Prefix(ZNetScene __instance)
            {
                try
                {
                    EnsurePrefabs(__instance);
                    foreach (GameObject prefab in prefabs)
                    {
                        if (__instance.m_prefabs != null && !__instance.m_prefabs.Contains(prefab))
                        {
                            __instance.m_prefabs.Add(prefab);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not register Ancient Book of Knowledge prefabs: " + ex);
                }
            }

            private static void Postfix(ZNetScene __instance)
            {
                try
                {
                    ApplyPieceEffects(__instance);
                    AddToHammer();
                    PieceTable table = WizardSpire.HammerTable();
                    int count = 0;
                    foreach (GameObject prefab in prefabs)
                    {
                        count += table != null && table.m_pieces != null && table.m_pieces.Contains(prefab) ? 1 : 0;
                    }

                    Debug.Log("Valheim Classes Ancient Book of Knowledge volumes on hammer: " + count + " of " + KnowledgeBookGeometry.Variations + ".");
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not add Ancient Book of Knowledge to hammer: " + ex);
                }
            }
        }

        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class TableUpdate
        {
            // Vanilla discovery decides when a volume is known: it only shows once every one of its
            // materials has been discovered. Earlier builds forced these names into the known set, so a
            // saved entry is dropped again while any material is still unknown.
            private static void Prefix(PieceTable __instance, HashSet<string> knownRecipies, Player player)
            {
                try
                {
                    if (knownRecipies == null || __instance != WizardSpire.HammerTable())
                    {
                        return;
                    }

                    AddToHammer();
                    if (player == null)
                    {
                        return;
                    }

                    foreach (GameObject prefab in prefabs)
                    {
                        Piece piece = prefab != null ? prefab.GetComponent<Piece>() : null;
                        if (piece != null && piece.m_resources != null && piece.m_resources.Length > 0
                            && knownRecipies.Contains(piece.m_name)
                            && !player.HaveRequirements(piece, Player.RequirementMode.IsKnown))
                        {
                            knownRecipies.Remove(piece.m_name);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not list Ancient Book of Knowledge on hammer: " + ex);
                }
            }
        }
    }

    /// <summary>
    /// Live placed Ancient Book of Knowledge pedestal: animates bright pulsing runes on the stone pedestal sides,
    /// emits a pedestal rune glow and soft aura with rising motes from the open tome, and opens the F8 class selection view.
    /// </summary>
    internal sealed class KnowledgeBookBehaviour : MonoBehaviour, Hoverable, Interactable
    {
        private const int MoteCount = 10;

        private static readonly Color[] ArcanePalette =
        {
            new Color(0.28f, 0.94f, 1.00f, 1f), // Arcane Cyan
            new Color(0.42f, 0.64f, 1.00f, 1f), // Deep Sapphire
            new Color(0.84f, 0.46f, 1.00f, 1f), // Mystic Violet
            new Color(1.00f, 0.84f, 0.36f, 1f), // Ancient Gold
            new Color(0.36f, 1.00f, 0.68f, 1f)  // Runic Emerald
        };

        private static readonly Color[] MistlandsPalette =
        {
            new Color(0.86f, 0.42f, 1.00f, 1f), // Eitr Violet
            new Color(1.00f, 0.46f, 0.86f, 1f), // Arcane Magenta
            new Color(0.56f, 0.62f, 1.00f, 1f), // Mist Sapphire
            new Color(0.76f, 0.84f, 1.00f, 1f)  // Pale Lavender
        };

        private static readonly Color[] AshlandsPalette =
        {
            new Color(1.00f, 0.48f, 0.16f, 1f), // Molten Ember
            new Color(1.00f, 0.28f, 0.18f, 1f), // Volcanic Crimson
            new Color(1.00f, 0.78f, 0.28f, 1f), // Forged Flametal Gold
            new Color(1.00f, 0.56f, 0.20f, 1f)  // Ash Amber
        };

        private static readonly Color[] DeepNorthPalette =
        {
            new Color(0.38f, 0.96f, 1.00f, 1f), // Glacial Cyan
            new Color(0.76f, 0.96f, 1.00f, 1f), // Frost White-Blue
            new Color(0.34f, 0.72f, 1.00f, 1f), // Boreal Ice
            new Color(0.58f, 0.88f, 1.00f, 1f)  // Arctic Mist
        };

        internal int VariationIndex = 1;
        internal Vector3 BookAuraLocalPos = new Vector3(0f, 1.46f, 0f);
        internal Vector3 RuneLightLocalPos = new Vector3(0f, 0.66f, 0f);
        internal bool HoverBook;

        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly Transform[] motes = new Transform[MoteCount];
        private readonly Material[] moteMats = new Material[MoteCount];
        private readonly float[] motePhases = new float[MoteCount];
        private readonly float[] moteRadii = new float[MoteCount];
        private readonly float[] moteAngles = new float[MoteCount];

        private MeshRenderer runeRenderer;
        private Material runeMat;
        private Material haloMat;
        private Transform haloTransform;
        private Transform bookPivot;
        private Light auraLight;
        private Light runeLight;
        private bool liveBuilt;
        private float seedOffset;

        private int resolvedVariation;

        private int SafeVariation
        {
            get
            {
                if (resolvedVariation >= 1 && resolvedVariation <= KnowledgeBookGeometry.Variations)
                {
                    return resolvedVariation;
                }

                // VariationIndex is an internal (non-serialized) field, so Unity Instantiate resets it to 1
                // on every placed copy. The prefab identity survives placement, so derive the volume from it first.
                int fromPrefab = KnowledgeBookPieces.VolumeFromPlacedObject(this);
                if (fromPrefab >= 1)
                {
                    resolvedVariation = fromPrefab;
                    return fromPrefab;
                }

                if (VariationIndex >= 1 && VariationIndex <= KnowledgeBookGeometry.Variations)
                {
                    return VariationIndex;
                }

                int at = KnowledgeBookPieces.PrefabPrefix.Length;
                if (name.Length > at)
                {
                    int end = at;
                    while (end < name.Length && char.IsDigit(name[end]))
                    {
                        end++;
                    }

                    int parsed;
                    if (end > at && int.TryParse(name.Substring(at, end - at), out parsed) &&
                        parsed >= 1 && parsed <= KnowledgeBookGeometry.Variations)
                    {
                        return parsed;
                    }
                }

                return 1;
            }
        }

        /// <summary>
        /// Display name shown when hovering the pedestal.
        /// </summary>
        /// <returns>The pedestal display name.</returns>
        public string GetHoverName()
        {
            return "Ancient Book of Knowledge Volume " + KnowledgeBookPieces.Numerals[SafeVariation - 1];
        }

        /// <summary>
        /// Extra hover reach offset for this piece.
        /// </summary>
        /// <returns>Zero.</returns>
        public float GetHoverOffset()
        {
            return 0f;
        }

        /// <summary>
        /// Hover text showing the piece name, level band, and use prompt.
        /// </summary>
        /// <returns>Localized hover text.</returns>
        public string GetHoverText()
        {
            int volume = SafeVariation;
            int minLevel = ((volume - 1) * 10) + 1;
            int maxLevel = volume * 10;
            string action = string.IsNullOrEmpty(ClassSave.GetClassId())
                ? "Open Class Selection"
                : "Study Book (Lv. " + minLevel.ToString(CultureInfo.InvariantCulture) + "-" + maxLevel.ToString(CultureInfo.InvariantCulture) + ")";
            return Localization.instance.Localize(GetHoverName() + "\n[<color=yellow><b>$KEY_Use</b></color>] " + action);
        }

        /// <summary>
        /// Teaches available skills from this volume's level band for the player's class,
        /// or opens Class Selection if no class has been chosen yet.
        /// </summary>
        /// <param name="user">The player interacting with the book.</param>
        /// <param name="hold">True while the use key is held.</param>
        /// <param name="alt">True for alternate interact.</param>
        /// <returns>True when the interaction was handled.</returns>
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            Player player = user as Player;
            ZNetView view = GetComponent<ZNetView>();
            if (hold || player == null || player != Player.m_localPlayer || view == null || !view.IsValid())
            {
                return false;
            }

            string classId = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(classId))
            {
                if (ClassBook.Instance != null && !ClassBook.Instance.IsOpen)
                {
                    ClassBook.Instance.Toggle();
                }

                return true;
            }

            int volume = SafeVariation;
            int futureCount;
            List<SkillDef> learnedNow = LearnedSkills.LearnAvailableFromVolume(player, classId, volume, out futureCount);
            if (learnedNow.Count > 0)
            {
                Vector3 fxPos = transform.TransformPoint(BookAuraLocalPos);
                ArcaneSounds.Play(ArcaneSounds.Bind(), fxPos, 0.7f);
                EffectVisuals.Flash(fxPos, "spirit", 4.5f);

                string[] names = new string[learnedNow.Count];
                for (int i = 0; i < learnedNow.Count; i++)
                {
                    SkillDef skill = learnedNow[i];
                    names[i] = skill.Name;
                    string line = "Learned " + skill.Name + " (Lv. " + skill.Level.ToString(CultureInfo.InvariantCulture) + ")";
                    player.Message(MessageHud.MessageType.TopLeft, line);
                    if (Chat.instance != null)
                    {
                        Chat.instance.AddString("[Valheim Classes] " + line);
                    }
                }

                string banner = learnedNow.Count == 1
                    ? "Learned: " + learnedNow[0].Name + " (Lv. " + learnedNow[0].Level.ToString(CultureInfo.InvariantCulture) + ")"
                    : "Learned: " + string.Join(", ", names);
                if (futureCount > 0)
                {
                    banner += "\nThis book still has more to teach once you reach a higher level.";
                    if (Chat.instance != null)
                    {
                        Chat.instance.AddString("[Valheim Classes] This book still has more to teach, but you don't understand it yet. Come back when you're ready.");
                    }
                }

                player.Message(MessageHud.MessageType.Center, banner);
            }
            else if (futureCount > 0)
            {
                player.Message(MessageHud.MessageType.Center, "This book still has more to teach, but you don't understand it yet. Come back when you're ready.");
            }
            else
            {
                player.Message(MessageHud.MessageType.Center, "You have nothing more to learn from this book.");
            }

            return true;
        }

        /// <summary>
        /// Items cannot be used directly on the Ancient Book of Knowledge.
        /// </summary>
        /// <param name="user">The player holding the item.</param>
        /// <param name="item">The item being used.</param>
        /// <returns>Always false.</returns>
        public bool UseItem(Humanoid user, ItemDrop.ItemData item)
        {
            return false;
        }

        private void Awake()
        {
            seedOffset = Mathf.Abs(GetInstanceID() % 997) * 0.037f;
            bookPivot = transform.Find("book_pivot");
            RestoreVolumeLayout();
        }

        /// <summary>
        /// Recomputes the per-volume aura anchor, rune light anchor, and hovering-tome flag from this volume's geometry,
        /// because those internal fields also reset to their Volume I defaults when the prefab is instantiated.
        /// </summary>
        private void RestoreVolumeLayout()
        {
            try
            {
                int volume = SafeVariation;
                KnowledgeBookGeometry.Design design = KnowledgeBookGeometry.Build(volume);
                BookAuraLocalPos = design.BookCenter;
                RuneLightLocalPos = design.RuneLightPos;
                HoverBook = design.HoverBook;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not restore Ancient Book of Knowledge layout: " + ex);
            }
        }

        private void Update()
        {
            ZNetView view = GetComponent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            if (!liveBuilt)
            {
                BuildLiveEffects();
            }

            float t = Time.time + seedOffset;

            Color runeColor = SamplePalette(PaletteForVolume(SafeVariation), t * 0.18f);
            float runePulse = 0.80f + (0.28f * (0.5f + (0.5f * Mathf.Sin(t * 2.1f))));
            if (runeMat != null)
            {
                runeMat.color = new Color(
                    Mathf.Min(1.25f, runeColor.r * runePulse * 1.15f),
                    Mathf.Min(1.25f, runeColor.g * runePulse * 1.15f),
                    Mathf.Min(1.25f, runeColor.b * runePulse * 1.15f),
                    0.96f);
            }

            if (runeRenderer != null)
            {
                runeRenderer.SetPropertyBlock(null);
            }

            if (runeLight != null)
            {
                runeLight.color = runeColor;
                runeLight.intensity = 0.95f + (0.55f * (0.5f + (0.5f * Mathf.Sin(t * 2.1f))));
            }

            float auraPulse = 0.5f + (0.5f * Mathf.Sin(t * 1.65f));
            Color warmBook = new Color(1.00f, 0.90f, 0.64f, 1f);
            Color auraColor = Color.Lerp(warmBook, runeColor, 0.40f);

            if (auraLight != null)
            {
                auraLight.color = auraColor;
                auraLight.intensity = 0.85f + (0.65f * auraPulse);
            }

            if (haloTransform != null && haloMat != null)
            {
                Camera cam = Camera.main;
                if (cam != null)
                {
                    haloTransform.rotation = cam.transform.rotation;
                }

                float haloScale = 0.54f + (0.14f * auraPulse);
                haloTransform.localScale = new Vector3(haloScale, haloScale, 1f);
                haloMat.color = new Color(auraColor.r, auraColor.g, auraColor.b, 0.24f + (0.18f * auraPulse));
            }

            if (HoverBook && bookPivot != null)
            {
                float bob = Mathf.Sin(t * 1.8f) * 0.025f;
                bookPivot.localPosition = new Vector3(0f, bob, 0f);
            }

            for (int i = 0; i < MoteCount; i++)
            {
                if (motes[i] == null || moteMats[i] == null)
                {
                    continue;
                }

                float cycle = Mathf.Repeat((t * 0.32f) + motePhases[i], 1f);
                float angle = moteAngles[i] + (t * 0.55f);
                float radius = moteRadii[i] * (0.85f + (0.35f * cycle));
                float y = cycle * 0.72f;
                motes[i].localPosition = BookAuraLocalPos + new Vector3(Mathf.Cos(angle) * radius, y - 0.04f, Mathf.Sin(angle) * radius);

                float alpha = Mathf.Sin(cycle * Mathf.PI) * 0.65f;
                float size = 0.026f + (0.014f * Mathf.Sin(cycle * Mathf.PI));
                motes[i].localScale = Vector3.one * size;
                moteMats[i].color = new Color(auraColor.r, auraColor.g, auraColor.b, alpha);
            }
        }

        private void BuildLiveEffects()
        {
            liveBuilt = true;

            Transform runesChild = transform.Find("runes");
            runeRenderer = runesChild != null ? runesChild.GetComponent<MeshRenderer>() : null;
            if (runeRenderer != null)
            {
                runeMat = new Material(KnowledgeBookPieces.RuneBaseMaterial());
                ownedMaterials.Add(runeMat);
                runeRenderer.sharedMaterial = runeMat;
                runeRenderer.shadowCastingMode = ShadowCastingMode.Off;
                runeRenderer.receiveShadows = false;
                runeRenderer.SetPropertyBlock(null);
            }

            GameObject runeLightGo = new GameObject("pedestal_rune_light");
            runeLightGo.transform.SetParent(transform, false);
            runeLightGo.transform.localPosition = RuneLightLocalPos;
            runeLight = runeLightGo.AddComponent<Light>();
            runeLight.type = LightType.Point;
            runeLight.range = 2.6f;
            runeLight.intensity = 1.1f;
            runeLight.shadows = LightShadows.None;

            GameObject lightGo = new GameObject("book_aura_light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = BookAuraLocalPos + new Vector3(0f, 0.14f, 0f);
            auraLight = lightGo.AddComponent<Light>();
            auraLight.type = LightType.Point;
            auraLight.range = 3.8f;
            auraLight.intensity = 1.1f;
            auraLight.shadows = LightShadows.None;

            Material glowBase = WizardSpire.Glow();
            if (glowBase != null)
            {
                GameObject haloGo = new GameObject("book_aura_halo");
                haloGo.transform.SetParent(transform, false);
                haloGo.transform.localPosition = BookAuraLocalPos + new Vector3(0f, 0.04f, 0f);
                haloGo.AddComponent<MeshFilter>().sharedMesh = CreateQuadMesh();
                MeshRenderer haloRenderer = haloGo.AddComponent<MeshRenderer>();
                haloRenderer.shadowCastingMode = ShadowCastingMode.Off;
                haloRenderer.receiveShadows = false;
                haloMat = new Material(glowBase);
                haloMat.mainTexture = KnowledgeBookPieces.AuraHaloTexture();
                haloMat.color = new Color(1f, 0.92f, 0.72f, 0.30f);
                ownedMaterials.Add(haloMat);
                haloRenderer.sharedMaterial = haloMat;
                haloTransform = haloGo.transform;

                Mesh orbMesh = WizardSpire.Orb();
                for (int i = 0; i < MoteCount; i++)
                {
                    GameObject moteGo = new GameObject("book_aura_mote_" + i);
                    moteGo.transform.SetParent(transform, false);
                    moteGo.AddComponent<MeshFilter>().sharedMesh = orbMesh;
                    MeshRenderer mr = moteGo.AddComponent<MeshRenderer>();
                    mr.shadowCastingMode = ShadowCastingMode.Off;
                    mr.receiveShadows = false;
                    Material mm = new Material(glowBase);
                    mm.color = new Color(1f, 0.94f, 0.76f, 0.45f);
                    ownedMaterials.Add(mm);
                    mr.sharedMaterial = mm;

                    motes[i] = moteGo.transform;
                    moteMats[i] = mm;
                    motePhases[i] = i / (float)MoteCount;
                    moteRadii[i] = 0.06f + ((i % 4) * 0.055f);
                    moteAngles[i] = i * 2.39996f;
                }
            }
        }

        private static Color[] PaletteForVolume(int variation)
        {
            switch (variation)
            {
                case 6: return MistlandsPalette;
                case 7: return AshlandsPalette;
                case 8: return DeepNorthPalette;
                default: return ArcanePalette;
            }
        }

        private static Color SamplePalette(Color[] palette, float t)
        {
            int count = palette.Length;
            float scaled = Mathf.Repeat(t, count);
            int idx = Mathf.FloorToInt(scaled) % count;
            int next = (idx + 1) % count;
            float frac = scaled - Mathf.Floor(scaled);
            frac = frac * frac * (3f - (2f * frac));
            return Color.Lerp(palette[idx], palette[next], frac);
        }

        private static Mesh sharedQuad;

        private static Mesh CreateQuadMesh()
        {
            if (sharedQuad != null)
            {
                return sharedQuad;
            }

            sharedQuad = new Mesh { name = "vc_kb_halo_quad" };
            sharedQuad.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3( 0.5f, -0.5f, 0f),
                new Vector3( 0.5f,  0.5f, 0f),
                new Vector3(-0.5f,  0.5f, 0f)
            };
            sharedQuad.uv = new[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(1f, 1f),
                new Vector2(0f, 1f)
            };
            sharedQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            sharedQuad.RecalculateNormals();
            sharedQuad.RecalculateBounds();
            return sharedQuad;
        }

        private void OnDestroy()
        {
            for (int i = 0; i < ownedMaterials.Count; i++)
            {
                if (ownedMaterials[i] != null)
                {
                    UnityEngine.Object.Destroy(ownedMaterials[i]);
                }
            }

            ownedMaterials.Clear();
        }
    }
}
