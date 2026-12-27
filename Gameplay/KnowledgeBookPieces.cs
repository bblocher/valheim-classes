using System.Collections.Generic;
using System.IO;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Registers the five craftable Ancient Book of Knowledge pedestal variations on the Hammer (Misc tab).
    /// Each pedestal is skinned with custom textures, carries pulsing multi-color ancient runes, emits a soft
    /// aura from its open worn tome, and opens the F8 class selection view when interacted with.
    /// </summary>
    internal static class KnowledgeBookPieces
    {
        internal const string PrefabPrefix = "vc_knowledge_book_";

        private static readonly string[] Numerals = { "I", "II", "III", "IV", "V" };
        private static readonly string[] Descriptions =
        {
            "Runestone Pillar — a weathered Nordic stone pedestal bearing pulsing runes and an open worn tome of knowledge.",
            "Timber & Iron Lectern — a carved dark oak lectern bound in forged iron with glowing runes and an open grimoire.",
            "Obsidian Obelisk — a tapered volcanic obsidian pillar with a floating collar, pulsing glyphs, and a hovering relic tome.",
            "Mossy Ruin Altar — a cracked moss-streaked ruin column inlaid with pulsing runes and a battered open tome.",
            "Gilded Temple Pedestal — a fluted marble temple pedestal with burnished gold trim, pulsing runes, and an ornate open tome."
        };

        private static readonly string[] BodySkins =
        {
            "knowledge_stone_nordic",
            "knowledge_wood_oak",
            "knowledge_obsidian",
            "knowledge_stone_mossy",
            "knowledge_stone_temple"
        };

        private static readonly string[] TrimSkins =
        {
            "knowledge_stone_nordic",
            "knowledge_iron_trim",
            "knowledge_obsidian",
            "knowledge_stone_mossy",
            "knowledge_gold_trim"
        };

        private static readonly List<GameObject> prefabs = new List<GameObject>();
        private static readonly Dictionary<string, Texture2D> textureCache = new Dictionary<string, Texture2D>();
        private static readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();
        private static readonly Sprite[] iconCache = new Sprite[KnowledgeBookGeometry.Variations];
        private static GameObject holder;
        private static Texture2D auraHaloTexture;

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
                Object.DontDestroyOnLoad(holder);
            }

            for (int v = 1; v <= KnowledgeBookGeometry.Variations; v++)
            {
                try
                {
                    prefabs.Add(MakePrefab(v, scene));
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not build Ancient Book of Knowledge " + Numerals[v - 1] + ": " + ex);
                }
            }
        }

        private static GameObject MakePrefab(int variation, ZNetScene scene)
        {
            GameObject prefab = new GameObject(PrefabPrefix + variation);
            prefab.transform.SetParent(holder.transform, false);

            ZNetView view = prefab.AddComponent<ZNetView>();
            view.m_persistent = true;
            view.m_type = ZDO.ObjectType.Default;

            Piece piece = prefab.AddComponent<Piece>();
            piece.m_name = "Ancient Book of Knowledge " + Numerals[variation - 1];
            piece.m_description = Descriptions[variation - 1];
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
            wear.m_materialType = variation == 2 ? WearNTear.MaterialType.Wood : WearNTear.MaterialType.Stone;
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

            Material bodyMat = SkinnedMaterial(scene, BodySkins[variation - 1], variation == 3 ? 0.35f : 0.08f, variation == 3 ? 0.15f : 0f, Color.white);
            Material trimMat = SkinnedMaterial(
                scene,
                TrimSkins[variation - 1],
                variation == 2 ? 0.45f : (variation == 5 ? 0.58f : 0.14f),
                variation == 2 ? 0.55f : (variation == 5 ? 0.65f : 0.04f),
                variation == 1 || variation == 4 ? new Color(0.84f, 0.84f, 0.86f, 1f) : Color.white);
            Material leatherMat = SkinnedMaterial(scene, "knowledge_book_leather", 0.22f, 0.08f, Color.white);
            Material pagesMat = SkinnedMaterial(scene, "knowledge_book_pages", 0.04f, 0f, Color.white);
            Material runeMat = RuneBaseMaterial();

            AddPart(prefab.transform, "body", layer, WizardSpire.ToMesh(design.Body, baseName + "_body"), bodyMat);
            if (design.Trim.Verts.Count > 0)
            {
                AddPart(prefab.transform, "trim", layer, WizardSpire.ToMesh(design.Trim, baseName + "_trim"), trimMat);
            }

            AddPart(prefab.transform, "runes", layer, WizardSpire.ToMesh(design.Runes, baseName + "_runes"), runeMat);

            // Book (and floating collar on Variation III) live under a dedicated pivot so Variation III can gently bob.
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
            if (name == "runes")
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        internal static Texture2D LoadTexture(string name, bool clamp)
        {
            Texture2D cached;
            if (textureCache.TryGetValue(name, out cached) && cached != null)
            {
                return cached;
            }

            string folder = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
            string path = Path.Combine(folder ?? string.Empty, "textures", name + ".png");
            if (!File.Exists(path))
            {
                return null;
            }

            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true);
            if (!SkillIcons.TryLoadImage(tex, File.ReadAllBytes(path)))
            {
                Object.Destroy(tex);
                return null;
            }

            tex.name = name;
            tex.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            tex.filterMode = FilterMode.Trilinear;
            tex.Apply(true);
            textureCache[name] = tex;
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

                Object.Destroy(tex);
            }

            // Fallback procedural icon if png is ever missing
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
            string key = texName + "_" + gloss.ToString("F2") + "_" + metallic.ToString("F2");
            Material cached;
            if (materialCache.TryGetValue(key, out cached) && cached != null && cached.shader != null)
            {
                return cached;
            }

            Material baseRock = WizardSpire.Stone(scene);
            Shader shader = baseRock != null && baseRock.shader != null ? baseRock.shader : Shader.Find("Standard");
            if (shader == null)
            {
                return baseRock;
            }

            Material mat = new Material(shader);
            mat.name = "vc_kb_" + texName;
            bool clamp = texName == "knowledge_book_pages" || texName == "knowledge_book_leather";
            Texture2D tex = LoadTexture(texName, clamp);
            if (tex != null)
            {
                mat.mainTexture = tex;
            }
            else if (baseRock != null)
            {
                mat.mainTexture = baseRock.mainTexture;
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

            mat.color = new Color(0.45f, 0.88f, 1f, 0.92f);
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
                    float dx = ((x + 0.5f) / size - 0.5f) * 2f;
                    float dy = ((y + 0.5f) / size - 0.5f) * 2f;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    float falloff = Mathf.Clamp01(1f - dist);
                    falloff = falloff * falloff * (3f - (2f * falloff));
                    auraHaloTexture.SetPixel(x, y, new Color(1f, 1f, 1f, falloff));
                }
            }

            auraHaloTexture.Apply();
            return auraHaloTexture;
        }

        private static GameObject FindItem(string name)
        {
            GameObject item = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(name) : null;
            if (item == null && ZNetScene.instance != null)
            {
                item = ZNetScene.instance.GetPrefab(name);
            }

            return item;
        }

        // Requires 10 Stone and 10 Wood, fully recoverable on dismantle.
        private static bool ApplyRecipe(Piece piece)
        {
            if (piece == null)
            {
                return false;
            }

            GameObject stoneGo = FindItem("Stone");
            GameObject woodGo = FindItem("Wood");
            ItemDrop stone = stoneGo != null ? stoneGo.GetComponent<ItemDrop>() : null;
            ItemDrop wood = woodGo != null ? woodGo.GetComponent<ItemDrop>() : null;
            if (stone == null || wood == null)
            {
                return false;
            }

            piece.m_resources = new[]
            {
                new Piece.Requirement { m_resItem = stone, m_amount = 10, m_recover = true },
                new Piece.Requirement { m_resItem = wood, m_amount = 10, m_recover = true }
            };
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
                if (ApplyRecipe(piece) && !table.m_pieces.Contains(prefabs[i]))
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
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not register Ancient Book of Knowledge prefabs: " + ex);
                }
            }

            private static void Postfix()
            {
                try
                {
                    AddToHammer();
                    PieceTable table = WizardSpire.HammerTable();
                    int count = 0;
                    foreach (GameObject prefab in prefabs)
                    {
                        count += table != null && table.m_pieces != null && table.m_pieces.Contains(prefab) ? 1 : 0;
                    }

                    Debug.Log("Valheim Classes Ancient Book of Knowledge variations on hammer: " + count + " of " + KnowledgeBookGeometry.Variations + ".");
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not add Ancient Book of Knowledge to hammer: " + ex);
                }
            }
        }

        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class TableUpdate
        {
            private static void Prefix(PieceTable __instance, HashSet<string> knownRecipies)
            {
                try
                {
                    if (knownRecipies == null || __instance != WizardSpire.HammerTable())
                    {
                        return;
                    }

                    AddToHammer();
                    foreach (GameObject prefab in prefabs)
                    {
                        Piece piece = prefab != null ? prefab.GetComponent<Piece>() : null;
                        if (piece != null)
                        {
                            knownRecipies.Add(piece.m_name);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not list Ancient Book of Knowledge on hammer: " + ex);
                }
            }
        }
    }

    /// <summary>
    /// Live placed Ancient Book of Knowledge pedestal: animates pulsing multi-color runes on the pedestal sides,
    /// emits a soft pulsing aura and rising luminous motes from the open tome, and opens the F8 class selection view.
    /// </summary>
    internal sealed class KnowledgeBookBehaviour : MonoBehaviour, Hoverable, Interactable
    {
        private const int MoteCount = 10;

        private static readonly string[] Numerals = { "I", "II", "III", "IV", "V" };
        private static readonly Color[] RunePalette =
        {
            new Color(0.28f, 0.88f, 1.00f, 1f), // Arcane Cyan
            new Color(0.38f, 0.56f, 1.00f, 1f), // Deep Sapphire
            new Color(0.76f, 0.42f, 1.00f, 1f), // Mystic Violet
            new Color(1.00f, 0.80f, 0.34f, 1f), // Ancient Gold
            new Color(0.34f, 0.96f, 0.64f, 1f)  // Runic Emerald
        };

        internal int VariationIndex = 1;
        internal Vector3 BookAuraLocalPos = new Vector3(0f, 1.46f, 0f);
        internal bool HoverBook;

        private readonly List<Material> ownedMaterials = new List<Material>();
        private readonly Transform[] motes = new Transform[MoteCount];
        private readonly Material[] moteMats = new Material[MoteCount];
        private readonly float[] motePhases = new float[MoteCount];
        private readonly float[] moteRadii = new float[MoteCount];
        private readonly float[] moteAngles = new float[MoteCount];

        private Material runeMat;
        private Material haloMat;
        private Transform haloTransform;
        private Transform bookPivot;
        private Light auraLight;
        private bool liveBuilt;
        private float seedOffset;

        private int SafeVariation
        {
            get
            {
                if (VariationIndex >= 1 && VariationIndex <= KnowledgeBookGeometry.Variations)
                {
                    return VariationIndex;
                }

                int at = KnowledgeBookPieces.PrefabPrefix.Length;
                int parsed = name.Length > at ? name[at] - '0' : 1;
                return parsed >= 1 && parsed <= KnowledgeBookGeometry.Variations ? parsed : 1;
            }
        }

        /// <summary>
        /// Display name shown when hovering the pedestal.
        /// </summary>
        /// <returns>The pedestal display name.</returns>
        public string GetHoverName()
        {
            return "Ancient Book of Knowledge " + Numerals[SafeVariation - 1];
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
        /// Hover text showing the piece name and use prompt to open Class Selection.
        /// </summary>
        /// <returns>Localized hover text.</returns>
        public string GetHoverText()
        {
            return Localization.instance.Localize(GetHoverName() + "\n[<color=yellow><b>$KEY_Use</b></color>] Open Class Selection");
        }

        /// <summary>
        /// Opens the Class Selection view (the same view bound to F8).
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

            if (ClassBook.Instance != null && !ClassBook.Instance.IsOpen)
            {
                ClassBook.Instance.Toggle();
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

            // Smoothly cycle ancient symbols through multiple arcane hues with a gentle breathing pulse.
            Color runeColor = SamplePalette(t * 0.18f);
            float runePulse = 0.68f + (0.32f * (0.5f + (0.5f * Mathf.Sin(t * 2.1f))));
            if (runeMat != null)
            {
                runeMat.color = new Color(runeColor.r * runePulse, runeColor.g * runePulse, runeColor.b * runePulse, 0.88f * runePulse);
            }

            // Soft pulsing aura above the open book (warm golden-parchment blended with the cycling arcane hue).
            float auraPulse = 0.5f + (0.5f * Mathf.Sin(t * 1.65f));
            Color warmBook = new Color(1.00f, 0.90f, 0.64f, 1f);
            Color auraColor = Color.Lerp(warmBook, runeColor, 0.35f);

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

            // Variation III (Obsidian Obelisk) gently bobs its hovering tome and collar.
            if (HoverBook && bookPivot != null)
            {
                float bob = Mathf.Sin(t * 1.8f) * 0.025f;
                bookPivot.localPosition = new Vector3(0f, bob, 0f);
            }

            // Soft rising luminous motes drifting upward from the open book pages.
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

            // Give this placed pedestal its own rune material instance so its color pulse is independent.
            Transform runesChild = transform.Find("runes");
            MeshRenderer runeRenderer = runesChild != null ? runesChild.GetComponent<MeshRenderer>() : null;
            if (runeRenderer != null)
            {
                runeMat = new Material(KnowledgeBookPieces.RuneBaseMaterial());
                ownedMaterials.Add(runeMat);
                runeRenderer.sharedMaterial = runeMat;
            }

            // Soft point light above the open book.
            GameObject lightGo = new GameObject("book_aura_light");
            lightGo.transform.SetParent(transform, false);
            lightGo.transform.localPosition = BookAuraLocalPos + new Vector3(0f, 0.14f, 0f);
            auraLight = lightGo.AddComponent<Light>();
            auraLight.type = LightType.Point;
            auraLight.range = 3.8f;
            auraLight.intensity = 1.1f;
            auraLight.shadows = LightShadows.None;

            // Soft translucent radial aura halo over the open pages.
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
                    moteAngles[i] = i * 2.39996f; // golden angle spread
                }
            }
        }

        private static Color SamplePalette(float t)
        {
            int count = RunePalette.Length;
            float scaled = Mathf.Repeat(t, count);
            int idx = Mathf.FloorToInt(scaled) % count;
            int next = (idx + 1) % count;
            float frac = scaled - Mathf.Floor(scaled);
            frac = frac * frac * (3f - (2f * frac));
            return Color.Lerp(RunePalette[idx], RunePalette[next], frac);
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
                    Object.Destroy(ownedMaterials[i]);
                }
            }

            ownedMaterials.Clear();
        }
    }
}
