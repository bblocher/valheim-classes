using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Builds the four Wizard Spire hammer pieces at runtime and keeps them on the hammer.
    /// The templates live under an inactive holder so they never appear in the world by themselves.
    /// </summary>
    internal static class WizardSpire
    {
        internal const string PrefabName = "vc_wizard_spire";

        // Meters of rune strip that hold the eight carved runes once.
        internal const float RuneRepeat = 4.8f;
        internal const int Segments = 64;

        private static readonly GameObject[] prefabs = new GameObject[SpireGeometry.Variations];
        private static readonly Sprite[] icons = new Sprite[SpireGeometry.Variations];
        private static readonly Mesh[][] meshes = new Mesh[SpireGeometry.Variations][];
        private static readonly string[] Numerals = { "I", "II", "III", "IV" };
        private static readonly string[] Descriptions =
        {
            "Four arcane arches channeling a sphere of blue electricity.",
            "Cathedral arches and buttresses around a sphere of blue electricity.",
            "Six curved blades over a stone dais, holding a sphere of blue electricity.",
            "Twin ribs bearing a stone halo around a sphere of blue electricity."
        };

        private static GameObject holder;
        private static Material stone;
        private static Material groove;
        private static Material glow;
        private static Texture2D runeTexture;
        private static Texture2D grooveTexture;
        private static Texture2D proceduralStone;
        private static Mesh orbMesh;

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static class SceneAwake
        {
            private static void Prefix(ZNetScene __instance)
            {
                try
                {
                    EnsurePrefabs(__instance);
                    for (int i = 0; i < prefabs.Length; i++)
                    {
                        if (prefabs[i] != null && __instance.m_prefabs != null && !__instance.m_prefabs.Contains(prefabs[i]))
                        {
                            __instance.m_prefabs.Add(prefabs[i]);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not register the Wizard Spire prefabs: " + ex.Message);
                }
            }

            private static void Postfix(ZNetScene __instance)
            {
                try
                {
                    UseSceneStone(__instance);
                    AddToHammer();
                    ReportHammer();
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not add the Wizard Spire to the hammer: " + ex.Message);
                }
            }
        }

        [HarmonyPatch(typeof(ObjectDB), "Awake")]
        private static class DbAwake
        {
            private static void Postfix()
            {
                TryAddToHammer();
            }
        }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB")]
        private static class DbCopy
        {
            private static void Postfix()
            {
                TryAddToHammer();
            }
        }

        // The hammer only lists pieces whose name the character has learned, and the game only learns new ones when
        // the inventory changes. The spires cost nothing, so they are learned whenever the hammer list is rebuilt.
        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class TableUpdate
        {
            private static void Prefix(PieceTable __instance, HashSet<string> knownRecipies)
            {
                try
                {
                    if (knownRecipies == null || __instance.m_pieces == null)
                    {
                        return;
                    }

                    if (__instance == HammerTable())
                    {
                        AddToHammer();
                    }

                    for (int i = 0; i < __instance.m_pieces.Count; i++)
                    {
                        GameObject entry = __instance.m_pieces[i];
                        if (entry == null || !entry.name.StartsWith(PrefabName, System.StringComparison.Ordinal))
                        {
                            continue;
                        }

                        Piece spire = entry.GetComponent<Piece>();
                        if (spire != null)
                        {
                            knownRecipies.Add(spire.m_name);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not list the Wizard Spires on the hammer: " + ex);
                }
            }
        }

        private static void EnsurePrefabs(ZNetScene scene)
        {
            // The main menu has an ObjectDB but no scene; building then would cache a fallback stone material.
            if (scene == null)
            {
                return;
            }

            if (holder == null)
            {
                holder = new GameObject("vc_prefab_holder");
                holder.SetActive(false);
                Object.DontDestroyOnLoad(holder);
            }

            for (int i = 0; i < prefabs.Length; i++)
            {
                if (prefabs[i] == null)
                {
                    // One broken design must not keep the others off the hammer.
                    try
                    {
                        prefabs[i] = MakePrefab(i + 1, scene);
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning("Valheim Classes could not build Wizard Spire " + Numerals[i] + ": " + ex);
                    }
                }
            }
        }

        private static GameObject MakePrefab(int variation, ZNetScene scene)
        {
            GameObject prefab = new GameObject(variation == 1 ? PrefabName : PrefabName + "_" + variation);
            prefab.transform.SetParent(holder.transform, false);

            ZNetView view = prefab.AddComponent<ZNetView>();
            view.m_persistent = true;
            view.m_type = ZDO.ObjectType.Default;

            Piece piece = prefab.AddComponent<Piece>();
            piece.m_name = "Wizard Spire " + Numerals[variation - 1];
            piece.m_description = Descriptions[variation - 1];
            piece.m_category = Piece.PieceCategory.Misc;
            // The build menu's category list reads this, not m_category. Without it a piece is only under Show All.
            piece.m_usage = Piece.UsageTagFlags.Misc;
            piece.m_resources = new Piece.Requirement[0];
            piece.m_craftingStation = null;
            piece.m_canBeRemoved = true;
            piece.m_canRotate = true;
            // Stands on the aimed point itself; otherwise the game lifts the whole deep base out of the ground.
            piece.m_clipGround = true;
            piece.m_clipEverything = true;
            piece.m_enabled = true;
            piece.m_icon = Icon(variation);

            WearNTear wear = prefab.AddComponent<WearNTear>();
            wear.m_health = 800f;
            wear.m_materialType = WearNTear.MaterialType.Stone;
            wear.m_supports = false;
            wear.m_noSupportWear = true;
            wear.m_noRoofWear = false;
            wear.m_burnable = false;
            wear.m_ashDamageImmune = true;
            prefab.AddComponent<WizardSpireUnbreakable>();
            prefab.AddComponent<SpireGround>();

            int layer = LayerMask.NameToLayer("piece");
            if (layer < 0)
            {
                layer = 0;
            }

            prefab.layer = layer;
            BuildBody(prefab.transform, variation, layer, scene);
            return prefab;
        }

        private static void TryAddToHammer()
        {
            try
            {
                AddToHammer();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not add the Wizard Spire to the hammer: " + ex);
            }
        }

        private static PieceTable HammerTable()
        {
            GameObject hammer = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab("Hammer") : null;
            if (hammer == null && ZNetScene.instance != null)
            {
                hammer = ZNetScene.instance.GetPrefab("Hammer");
            }

            ItemDrop drop = hammer != null ? hammer.GetComponent<ItemDrop>() : null;
            return drop != null && drop.m_itemData != null && drop.m_itemData.m_shared != null ? drop.m_itemData.m_shared.m_buildPieces : null;
        }

        // Says in the log how many spires made it, so a missing one is never silent.
        private static void ReportHammer()
        {
            PieceTable table = HammerTable();
            int count = 0;
            for (int i = 0; table != null && table.m_pieces != null && i < prefabs.Length; i++)
            {
                if (prefabs[i] != null && table.m_pieces.Contains(prefabs[i]))
                {
                    count++;
                }
            }

            string message = "Valheim Classes Wizard Spires on the hammer: " + count + " of " + prefabs.Length + ".";
            if (count == prefabs.Length)
            {
                Debug.Log(message);
            }
            else
            {
                Debug.LogWarning(message + (table == null ? " The hammer piece table was not found." : string.Empty));
            }
        }

        private static void AddToHammer()
        {
            if (prefabs[0] == null)
            {
                EnsurePrefabs(ZNetScene.instance);
            }

            PieceTable table = HammerTable();
            if (table == null || table.m_pieces == null)
            {
                return;
            }

            for (int i = 0; i < prefabs.Length; i++)
            {
                if (prefabs[i] == null)
                {
                    continue;
                }

                bool there = false;
                for (int p = 0; p < table.m_pieces.Count; p++)
                {
                    GameObject existing = table.m_pieces[p];
                    if (existing != null && existing.name == prefabs[i].name)
                    {
                        there = true;
                        break;
                    }
                }

                if (!there)
                {
                    table.m_pieces.Add(prefabs[i]);
                }
            }
        }

        // Floor collider, floor, arch stone, and rune grooves of one variation, shared by every copy.
        private static Mesh[] Meshes(int variation)
        {
            if (meshes[variation - 1] != null)
            {
                return meshes[variation - 1];
            }

            SpireGeometry.Design design = SpireGeometry.Build(variation);
            SpireGeometry.Solid rock = new SpireGeometry.Solid();
            SpireGeometry.Solid cuts = new SpireGeometry.Solid();
            for (int i = 0; i < design.Ribs.Count; i++)
            {
                SpireGeometry.Rib rib = design.Ribs[i];
                rock.Add(SpireGeometry.Sweep(rib, Segments));
                if (!rib.Runes)
                {
                    continue;
                }

                for (int side = -1; side <= 1; side += 2)
                {
                    if (rib.RuneSide == 0 || rib.RuneSide == side)
                    {
                        cuts.Add(SpireGeometry.Ribbon(rib, Segments, side, SpireGeometry.Proud, 0.96f, RuneRepeat));
                    }
                }
            }

            rock.Add(design.Extras);
            SpireGrowth.Growth growth = SpireGrowth.Build(design, variation);
            string name = "vc_wizard_spire_" + variation;
            meshes[variation - 1] = new Mesh[]
            {
                ToMesh(design.FloorHit, name + "_floor_hit"),
                ToMesh(design.Floor, name + "_floor"),
                ToMesh(rock, name + "_stone"),
                ToMesh(cuts, name + "_groove"),
                ToMesh(growth.Moss, name + "_moss"),
                ToMesh(growth.Vines, name + "_vines"),
                ToMesh(growth.Leaves, name + "_leaves")
            };
            return meshes[variation - 1];
        }

        internal static Mesh ToMesh(SpireGeometry.Solid solid, string name)
        {
            Mesh mesh = new Mesh();
            mesh.name = name;
            if (solid.Verts.Count > 65000)
            {
                mesh.indexFormat = IndexFormat.UInt32;
            }

            mesh.SetVertices(solid.Verts);
            mesh.SetUVs(0, solid.Uvs);
            mesh.SetTriangles(solid.Tris, 0);
            mesh.colors = White(solid.Verts.Count);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void BuildBody(Transform root, int variation, int layer, ZNetScene scene)
        {
            Material rock = Stone(scene);
            Mesh[] shapes = Meshes(variation);
            GameObject floor = Part(root, "floor", layer, shapes[1], rock);
            MeshCollider floorHit = floor.AddComponent<MeshCollider>();
            // Player.UpdatePlacementGhost skips non-convex mesh colliders. With none left it moves the ghost
            // to twice the aim point plus 50 m, so every collider here has to be convex or a primitive.
            floorHit.convex = true;
            floorHit.sharedMesh = shapes[0];

            Part(root, "stone", layer, shapes[2], rock);
            Part(root, "groove", layer, shapes[3], Groove(rock)).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            AddColliders(root, SpireGeometry.Build(variation), layer);

            Part(root, "moss", layer, shapes[4], Overgrowth(rock, "vc_wizard_spire_moss", new Color(0.3f, 0.44f, 0.16f, 1f))).GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
            Part(root, "vines", layer, shapes[5], Overgrowth(rock, "vc_wizard_spire_vine", new Color(0.3f, 0.24f, 0.13f, 1f)));
            Part(root, "leaves", layer, shapes[6], Overgrowth(rock, "vc_wizard_spire_leaf", new Color(0.22f, 0.42f, 0.13f, 1f)));

            GameObject fx = new GameObject("arcana");
            fx.transform.SetParent(root, false);
            fx.AddComponent<WizardSpireFx>().Variation = variation;
        }

        private static readonly Dictionary<string, Material> overgrowth = new Dictionary<string, Material>();

        // A dull, mottled material in one color, made from the spire's own stone shader.
        private static Material Overgrowth(Material rock, string name, Color color)
        {
            if (rock == null)
            {
                return null;
            }

            Material material;
            if (overgrowth.TryGetValue(name, out material) && material != null)
            {
                return material;
            }

            const int size = 64;
            Texture2D mottle = new Texture2D(size, size, TextureFormat.RGBA32, true);
            for (int x = 0; x < size; x++)
            {
                for (int y = 0; y < size; y++)
                {
                    float shade = 0.55f + (0.45f * Mathf.PerlinNoise(x * 0.17f, y * 0.17f)) + (0.3f * (Mathf.PerlinNoise(x * 0.6f, y * 0.6f) - 0.5f));
                    shade = Mathf.Clamp01(shade);
                    mottle.SetPixel(x, y, new Color(shade, shade, shade, 1f));
                }
            }

            mottle.wrapMode = TextureWrapMode.Repeat;
            mottle.Apply(true);
            material = new Material(rock);
            material.name = name;
            material.mainTexture = mottle;
            if (material.HasProperty("_Color"))
            {
                material.color = color;
            }

            overgrowth[name] = material;
            return material;
        }

        private static GameObject Part(Transform root, string name, int layer, Mesh mesh, Material material)
        {
            GameObject part = new GameObject(name);
            part.layer = layer;
            part.transform.SetParent(root, false);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
            return part;
        }

        // Short boxes along each curve. A convex hull of a whole arch would fill the opening.
        private static void AddColliders(Transform root, SpireGeometry.Design design, int layer)
        {
            const int pieces = 12;
            for (int r = 0; r < design.Ribs.Count; r++)
            {
                SpireGeometry.Rib rib = design.Ribs[r];
                Vector3 side = rib.Turn(Vector3.forward);
                for (int i = 0; i < pieces; i++)
                {
                    float t = i / (float)pieces;
                    float next = (i + 1) / (float)pieces;
                    Vector3 from = rib.Turn(rib.Center(t));
                    Vector3 to = rib.Turn(rib.Center(next));
                    float mid = (t + next) * 0.5f;
                    Box(root, layer, (from + to) * 0.5f, Quaternion.LookRotation(side, to - from), new Vector3(rib.Thick(mid) * 1.9f, (to - from).magnitude, rib.Wide(mid) * 1.9f));
                }
            }

            for (int i = 0; i < design.Pillars.Count; i++)
            {
                Vector3 pillar = design.Pillars[i];
                Box(root, layer, new Vector3(pillar.x, pillar.y * 0.5f, pillar.z), Quaternion.identity, new Vector3(design.PillarRadius * 2f, pillar.y, design.PillarRadius * 2f));
            }

            if (design.RingRadius > 0f)
            {
                const int around = 24;
                for (int i = 0; i < around; i++)
                {
                    float a = i * Mathf.PI * 2f / around;
                    Vector3 at = new Vector3(Mathf.Cos(a) * design.RingRadius, SpireGeometry.OrbHeight, Mathf.Sin(a) * design.RingRadius);
                    Vector3 along = new Vector3(-Mathf.Sin(a), 0f, Mathf.Cos(a));
                    Box(root, layer, at, Quaternion.LookRotation(along, Vector3.up), new Vector3(design.RingTube * 1.8f, design.RingTube * 1.8f, design.RingRadius * 6.3f / around));
                }
            }
        }

        private static void Box(Transform root, int layer, Vector3 position, Quaternion rotation, Vector3 size)
        {
            GameObject part = new GameObject("hit");
            part.layer = layer;
            part.transform.SetParent(root, false);
            part.transform.localPosition = position;
            part.transform.localRotation = rotation;
            part.AddComponent<BoxCollider>().size = size;
        }

        private static void UseSceneStone(ZNetScene scene)
        {
            Material rock = Stone(scene);
            if (rock == null)
            {
                return;
            }

            for (int p = 0; p < prefabs.Length; p++)
            {
                if (prefabs[p] == null)
                {
                    continue;
                }

                MeshRenderer[] renderers = prefabs[p].GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    string part = renderers[i].gameObject.name;
                    if (part == "floor" || part == "stone")
                    {
                        renderers[i].sharedMaterial = rock;
                    }
                    else if (part == "groove")
                    {
                        renderers[i].sharedMaterial = Groove(rock);
                    }
                }
            }
        }

        // A plain opaque stone material. Cloning a Valheim piece material left ragged see-through patches, so only
        // its texture is borrowed, with alpha forced solid, and nothing of its cutout settings comes along.
        private static Material Stone(ZNetScene scene)
        {
            if (stone != null && stone.shader != null)
            {
                return stone;
            }

            if (scene == null)
            {
                return null;
            }

            Material donor = FindStoneDonor(scene);
            Shader shader = StandardShader();
            string used = "Standard";
            if (shader == null && donor != null)
            {
                shader = donor.shader;
                used = shader.name;
            }

            if (shader == null)
            {
                shader = FindShader();
                used = shader != null ? shader.name : string.Empty;
            }

            if (shader == null)
            {
                return null;
            }

            // A fresh material starts from the shader's defaults, not from the donor's settings.
            stone = new Material(shader);
            stone.name = "vc_wizard_spire_stone";
            Texture2D borrowed = donor != null ? Solid(donor.mainTexture) : null;
            stone.mainTexture = borrowed != null ? borrowed : ProceduralStone();
            if (stone.HasProperty("_Color"))
            {
                stone.color = borrowed != null ? new Color(0.82f, 0.82f, 0.84f, 1f) : Color.white;
            }

            SetIfPresent(stone, "_Cutoff", 0f);
            SetIfPresent(stone, "_Glossiness", 0.06f);
            SetIfPresent(stone, "_Metallic", 0f);
            SetIfPresent(stone, "_ZWrite", 1f);
            stone.DisableKeyword("_ALPHATEST_ON");
            stone.DisableKeyword("_ALPHABLEND_ON");
            stone.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            stone.renderQueue = (int)RenderQueue.Geometry;
            Debug.Log("Valheim Classes Wizard Spire stone uses shader " + used + (borrowed != null ? " with Valheim stone texture." : " with generated stone texture."));
            return stone;
        }

        private static void SetIfPresent(Material material, string property, float value)
        {
            if (material.HasProperty(property))
            {
                material.SetFloat(property, value);
            }
        }

        private static Shader StandardShader()
        {
            Shader shader = Shader.Find("Standard");
            if (shader != null)
            {
                return shader;
            }

            Material[] loaded = Resources.FindObjectsOfTypeAll<Material>();
            for (int i = 0; i < loaded.Length; i++)
            {
                if (loaded[i] != null && loaded[i].shader != null && loaded[i].shader.name == "Standard")
                {
                    return loaded[i].shader;
                }
            }

            return null;
        }

        // A fully opaque copy of a game texture. Null when it cannot be read or has cut-out areas.
        private static Texture2D Solid(Texture source)
        {
            if (source == null || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return null;
            }

            int size = Mathf.Clamp(source.width, 64, 512);
            RenderTexture target = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
            RenderTexture before = RenderTexture.active;
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            Texture2D copy = new Texture2D(size, size, TextureFormat.RGBA32, true);
            copy.ReadPixels(new Rect(0f, 0f, size, size), 0, 0);
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);

            Color32[] pixels = copy.GetPixels32();
            int holes = 0;
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a < 128)
                {
                    holes++;
                }

                pixels[i].a = 255;
            }

            if (holes > pixels.Length / 200)
            {
                Object.Destroy(copy);
                return null;
            }

            copy.SetPixels32(pixels);
            copy.wrapMode = TextureWrapMode.Repeat;
            copy.filterMode = FilterMode.Trilinear;
            copy.name = "vc_wizard_spire_stone_copy";
            copy.Apply(true);
            return copy;
        }

        // Copies the texture of a real Valheim stone piece. Only the named stone pieces are used. Null when none is loaded.
        private static Material FindStoneDonor(ZNetScene scene)
        {
            if (scene == null || scene.m_prefabs == null)
            {
                return null;
            }

            string[] names = { "stone_floor_2x2", "stone_wall_2x1", "stone_wall_1x1", "stone_pillar", "stone_arch", "stone_stair", "stone_wall_4x2" };
            for (int n = 0; n < names.Length; n++)
            {
                for (int p = 0; p < scene.m_prefabs.Count; p++)
                {
                    GameObject candidate = scene.m_prefabs[p];
                    if (candidate == null || candidate.name != names[n])
                    {
                        continue;
                    }

                    MeshRenderer[] renderers = candidate.GetComponentsInChildren<MeshRenderer>(true);
                    for (int i = 0; i < renderers.Length; i++)
                    {
                        Material material = renderers[i] != null ? renderers[i].sharedMaterial : null;
                        if (material != null && material.shader != null && material.mainTexture != null)
                        {
                            return material;
                        }
                    }
                }
            }

            return null;
        }

        private static Material Groove(Material rock)
        {
            if (groove != null && groove.shader != null)
            {
                return groove;
            }

            if (rock == null)
            {
                return null;
            }

            groove = new Material(rock);
            groove.name = "vc_wizard_spire_groove";
            groove.mainTexture = GrooveTexture();
            if (groove.HasProperty("_Color"))
            {
                groove.color = Color.white;
            }

            return groove;
        }

        // Eight runes stacked in one repeating strip, white on clear.
        internal static Texture2D Runes()
        {
            if (runeTexture != null)
            {
                return runeTexture;
            }

            const int cell = 32;
            const int count = 8;
            runeTexture = new Texture2D(cell, cell * count, TextureFormat.RGBA32, false);
            runeTexture.wrapModeU = TextureWrapMode.Clamp;
            runeTexture.wrapModeV = TextureWrapMode.Repeat;
            runeTexture.filterMode = FilterMode.Bilinear;
            runeTexture.SetPixels(new Color[cell * cell * count]);
            for (int i = 0; i < count; i++)
            {
                DrawRune(runeTexture, 0, i * cell, cell, i, Color.white);
            }

            runeTexture.Apply();
            return runeTexture;
        }

        // The carved channel: dark stone, a lighter chiselled lip at both edges, and each rune cut wider than its light.
        private static Texture2D GrooveTexture()
        {
            if (grooveTexture != null)
            {
                return grooveTexture;
            }

            Texture2D runes = Runes();
            int width = runes.width;
            int height = runes.height;
            grooveTexture = new Texture2D(width, height, TextureFormat.RGBA32, true);
            grooveTexture.wrapModeU = TextureWrapMode.Clamp;
            grooveTexture.wrapModeV = TextureWrapMode.Repeat;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float shade = 0.2f + (Hash(x, y) * 0.07f);
                    if (x < 2 || x >= width - 2)
                    {
                        shade = 0.46f;
                    }
                    else if (x < 4 || x >= width - 4)
                    {
                        shade = 0.08f;
                    }

                    for (int dy = -2; dy <= 2; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            int px = Mathf.Clamp(x + dx, 0, width - 1);
                            if (runes.GetPixel(px, (y + dy + height) % height).a > 0.3f)
                            {
                                shade = 0.04f;
                            }
                        }
                    }

                    grooveTexture.SetPixel(x, y, new Color(shade * 0.95f, shade, shade * 1.06f, 1f));
                }
            }

            grooveTexture.Apply(true);
            return grooveTexture;
        }

        private static Sprite Icon(int variation)
        {
            if (icons[variation - 1] != null)
            {
                return icons[variation - 1];
            }

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            texture.SetPixels(new Color[size * size]);
            SpireGeometry.Design design = SpireGeometry.Build(variation);
            Color body = new Color(0.55f, 0.58f, 0.66f, 1f);
            Color dark = new Color(0.3f, 0.32f, 0.4f, 1f);
            FillRect(texture, 6, 3, 58, 8, dark);
            if (variation == 3)
            {
                FillRect(texture, 13, 9, 51, 12, dark);
                FillRect(texture, 20, 13, 44, 15, dark);
            }

            // The silhouette is the design's own curves, seen from the front.
            for (int r = 0; r < design.Ribs.Count; r++)
            {
                SpireGeometry.Rib rib = design.Ribs[r];
                for (int i = 0; i <= 60; i++)
                {
                    float t = i / 60f;
                    Vector3 p = rib.Turn(rib.Center(t));
                    int x = Mathf.RoundToInt(32f + (p.x * 3.7f));
                    int y = Mathf.RoundToInt(7f + (p.y * 4.9f));
                    int half = variation == 3 ? Mathf.RoundToInt(Mathf.Lerp(2.4f, 0f, t)) : 1;
                    FillRect(texture, x - half, y, x + half + 1, y + 2, body);
                }
            }

            for (int i = 0; i < design.Pillars.Count; i++)
            {
                int x = Mathf.RoundToInt(32f + (design.Pillars[i].x * 3.7f));
                FillRect(texture, x - 2, 8, x + 3, 38, dark);
            }

            if (design.RingRadius > 0f)
            {
                for (int i = 0; i < 90; i++)
                {
                    float a = i * Mathf.PI * 2f / 90f;
                    int x = Mathf.RoundToInt(32f + (Mathf.Cos(a) * 11f));
                    int y = Mathf.RoundToInt(50f + (Mathf.Sin(a) * 5f));
                    FillRect(texture, x - 1, y - 1, x + 1, y + 1, body);
                }
            }

            for (int y = 42; y < 58; y++)
            {
                for (int x = 24; x < 41; x++)
                {
                    float d = Mathf.Sqrt(((x - 32f) * (x - 32f)) + ((y - 50f) * (y - 50f))) / 6f;
                    if (d < 1.15f)
                    {
                        Plot(texture, x, y, d < 0.45f ? new Color(0.85f, 0.97f, 1f, 1f) : new Color(0.3f, 0.7f, 1f, Mathf.Clamp01(1.5f - d)));
                    }
                }
            }

            // Roman numeral on a dark plate in the lower right corner.
            Color gold = new Color(1f, 0.85f, 0.35f, 1f);
            FillRect(texture, 40, 0, 64, 20, new Color(0.05f, 0.05f, 0.08f, 0.95f));
            if (variation == 4)
            {
                FillRect(texture, 43, 4, 46, 16, gold);
                for (int y = 4; y < 16; y++)
                {
                    int spread = Mathf.RoundToInt((y - 4) * 0.45f);
                    FillRect(texture, 54 - spread, y, 57 - spread, y + 1, gold);
                    FillRect(texture, 54 + spread, y, 57 + spread, y + 1, gold);
                }
            }
            else
            {
                int left = 52 - (((variation * 3) + ((variation - 1) * 3)) / 2);
                for (int n = 0; n < variation; n++)
                {
                    FillRect(texture, left + (n * 6), 4, left + (n * 6) + 3, 16, gold);
                }
            }

            texture.Apply();
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 64f);
            sprite.name = "vc_wizard_spire_icon_" + variation;
            icons[variation - 1] = sprite;
            return sprite;
        }

        // A tileable gray stone texture with grain, speckles, and darker cracks, used only when no stone piece is loaded.
        private static Texture2D ProceduralStone()
        {
            if (proceduralStone != null)
            {
                return proceduralStone;
            }

            const int size = 256;
            proceduralStone = new Texture2D(size, size, TextureFormat.RGBA32, true);
            proceduralStone.name = "vc_wizard_spire_stone_tex";
            proceduralStone.wrapMode = TextureWrapMode.Repeat;
            proceduralStone.filterMode = FilterMode.Trilinear;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = x / (float)size;
                    float v = y / (float)size;
                    float n = (TileNoise(u, v, 4) * 0.5f) + (TileNoise(u, v, 8) * 0.3f) + (TileNoise(u, v, 32) * 0.2f);
                    float shade = 0.42f + (n * 0.26f);
                    float crack = Mathf.Abs((TileNoise(u, v, 6) * 0.7f) + (TileNoise(u, v, 16) * 0.3f) - 0.5f);
                    if (crack < 0.025f)
                    {
                        shade *= 0.62f;
                    }

                    float speck = Hash(x, y);
                    if (speck > 0.93f)
                    {
                        shade *= 1.18f;
                    }
                    else if (speck < 0.06f)
                    {
                        shade *= 0.8f;
                    }

                    proceduralStone.SetPixel(x, y, new Color(shade * 0.98f, shade, shade * 1.03f, 1f));
                }
            }

            proceduralStone.Apply(true);
            return proceduralStone;
        }

        private static float Hash(int x, int y)
        {
            int h = (x * 374761393) + (y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            h ^= h >> 16;
            return (h & 0x7fffffff) / (float)0x7fffffff;
        }

        // Value noise on a lattice that wraps every "cells" cells, so the texture tiles.
        private static float TileNoise(float u, float v, int cells)
        {
            float fx = u * cells;
            float fy = v * cells;
            int x0 = Mathf.FloorToInt(fx);
            int y0 = Mathf.FloorToInt(fy);
            float tx = fx - x0;
            float ty = fy - y0;
            tx = tx * tx * (3f - (2f * tx));
            ty = ty * ty * (3f - (2f * ty));
            int xa = ((x0 % cells) + cells) % cells;
            int ya = ((y0 % cells) + cells) % cells;
            int xb = (xa + 1) % cells;
            int yb = (ya + 1) % cells;
            float a = Mathf.Lerp(Hash(xa, ya), Hash(xb, ya), tx);
            float b = Mathf.Lerp(Hash(xa, yb), Hash(xb, yb), tx);
            return Mathf.Lerp(a, b, ty);
        }

        internal static Material Glow()
        {
            if (glow != null && glow.shader != null)
            {
                return glow;
            }

            // Sprites/Default shows our own color and texture. A borrowed particle material keeps its donor tint.
            Shader sprite = Shader.Find("Sprites/Default");
            if (sprite != null)
            {
                glow = new Material(sprite);
            }
            else
            {
                Material donor = FindDonor(ZNetScene.instance, new string[] { "vfx_Potion_eitr_minor", "fx_eitr", "vfx_spawn", "piece_groundtorch_blue", "wisp" }, true);
                if (donor == null)
                {
                    donor = FindDonor(ZNetScene.instance, null, true);
                }

                if (donor != null)
                {
                    glow = new Material(donor);
                    glow.mainTexture = null;
                }
                else
                {
                    Shader shader = FindShader();
                    if (shader == null)
                    {
                        return null;
                    }

                    glow = new Material(shader);
                }
            }

            glow.name = "vc_wizard_spire_glow";
            return glow;
        }

        private static Shader FindShader()
        {
            string[] names = { "Sprites/Default", "Standard", "Unlit/Color", "Legacy Shaders/Particles/Additive", "Particles/Standard Unlit", "UI/Default" };
            for (int i = 0; i < names.Length; i++)
            {
                Shader shader = Shader.Find(names[i]);
                if (shader != null)
                {
                    return shader;
                }
            }

            return null;
        }

        // Finds a material with a live shader on a loaded game prefab. Particle materials are preferred for the glow.
        private static Material FindDonor(ZNetScene scene, string[] names, bool particles)
        {
            if (scene == null || scene.m_prefabs == null)
            {
                return null;
            }

            if (names != null)
            {
                for (int n = 0; n < names.Length; n++)
                {
                    for (int p = 0; p < scene.m_prefabs.Count; p++)
                    {
                        GameObject candidate = scene.m_prefabs[p];
                        if (candidate != null && candidate.name == names[n])
                        {
                            Material found = MaterialOn(candidate, particles);
                            if (found != null)
                            {
                                return found;
                            }
                        }
                    }
                }

                return null;
            }

            for (int p = 0; p < scene.m_prefabs.Count; p++)
            {
                GameObject candidate = scene.m_prefabs[p];
                if (candidate == null || candidate.name.StartsWith(PrefabName))
                {
                    continue;
                }

                Material found = MaterialOn(candidate, particles);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static Material MaterialOn(GameObject candidate, bool particles)
        {
            if (particles)
            {
                ParticleSystemRenderer[] systems = candidate.GetComponentsInChildren<ParticleSystemRenderer>(true);
                for (int i = 0; i < systems.Length; i++)
                {
                    if (systems[i] != null && systems[i].sharedMaterial != null && systems[i].sharedMaterial.shader != null)
                    {
                        return systems[i].sharedMaterial;
                    }
                }
            }

            MeshRenderer[] renderers = candidate.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null && renderers[i].sharedMaterial != null && renderers[i].sharedMaterial.shader != null)
                {
                    return renderers[i].sharedMaterial;
                }
            }

            return null;
        }

        private static void DrawRune(Texture2D texture, int ox, int oy, int cell, int kind, Color ink)
        {
            Stroke(texture, ox + 16, oy + 4, ox + 16, oy + 28, ink);
            switch (kind % 8)
            {
                case 0:
                    Stroke(texture, ox + 16, oy + 22, ox + 7, oy + 14, ink);
                    Stroke(texture, ox + 16, oy + 22, ox + 25, oy + 14, ink);
                    break;
                case 1:
                    Stroke(texture, ox + 16, oy + 8, ox + 7, oy + 16, ink);
                    Stroke(texture, ox + 16, oy + 8, ox + 25, oy + 16, ink);
                    Stroke(texture, ox + 16, oy + 24, ox + 8, oy + 18, ink);
                    break;
                case 2:
                    Stroke(texture, ox + 8, oy + 24, ox + 24, oy + 24, ink);
                    Stroke(texture, ox + 8, oy + 8, ox + 24, oy + 8, ink);
                    Stroke(texture, ox + 8, oy + 24, ox + 24, oy + 8, ink);
                    break;
                case 3:
                    Stroke(texture, ox + 16, oy + 26, ox + 6, oy + 16, ink);
                    Stroke(texture, ox + 6, oy + 16, ox + 16, oy + 6, ink);
                    Stroke(texture, ox + 16, oy + 6, ox + 26, oy + 16, ink);
                    Stroke(texture, ox + 26, oy + 16, ox + 16, oy + 26, ink);
                    break;
                case 4:
                    Stroke(texture, ox + 7, oy + 6, ox + 7, oy + 26, ink);
                    Stroke(texture, ox + 7, oy + 24, ox + 24, oy + 16, ink);
                    Stroke(texture, ox + 24, oy + 16, ox + 7, oy + 8, ink);
                    break;
                case 5:
                    Stroke(texture, ox + 16, oy + 24, ox + 6, oy + 10, ink);
                    Stroke(texture, ox + 16, oy + 24, ox + 26, oy + 10, ink);
                    Stroke(texture, ox + 10, oy + 14, ox + 22, oy + 14, ink);
                    break;
                case 6:
                    Stroke(texture, ox + 8, oy + 6, ox + 24, oy + 26, ink);
                    Stroke(texture, ox + 24, oy + 6, ox + 8, oy + 26, ink);
                    Stroke(texture, ox + 6, oy + 16, ox + 26, oy + 16, ink);
                    break;
                default:
                    Stroke(texture, ox + 16, oy + 26, ox + 8, oy + 18, ink);
                    Stroke(texture, ox + 8, oy + 18, ox + 16, oy + 12, ink);
                    Stroke(texture, ox + 16, oy + 12, ox + 24, oy + 18, ink);
                    Stroke(texture, ox + 10, oy + 6, ox + 22, oy + 6, ink);
                    break;
            }
        }

        private static void Stroke(Texture2D texture, int x0, int y0, int x1, int y1, Color ink)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
            if (steps < 1)
            {
                steps = 1;
            }

            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                int x = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
                int y = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                for (int dy = -1; dy <= 1; dy++)
                {
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        int px = x + dx;
                        int py = y + dy;
                        if (px < 0 || py < 0 || px >= texture.width || py >= texture.height)
                        {
                            continue;
                        }

                        float fall = dx == 0 && dy == 0 ? 1f : 0.45f;
                        Color was = texture.GetPixel(px, py);
                        texture.SetPixel(px, py, new Color(ink.r, ink.g, ink.b, Mathf.Max(was.a, fall)));
                    }
                }
            }
        }

        private static void FillRect(Texture2D texture, int x0, int y0, int x1, int y1, Color color)
        {
            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Plot(texture, x, y, color);
                }
            }
        }

        private static void Plot(Texture2D texture, int x, int y, Color color)
        {
            if (x < 0 || y < 0 || x >= texture.width || y >= texture.height)
            {
                return;
            }

            texture.SetPixel(x, y, color);
        }

        internal static Color[] White(int count)
        {
            Color[] colors = new Color[count];
            for (int i = 0; i < count; i++)
            {
                colors[i] = Color.white;
            }

            return colors;
        }

        internal static Mesh Orb()
        {
            if (orbMesh != null)
            {
                return orbMesh;
            }

            const int lon = 20;
            const int lat = 14;
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();
            for (int y = 0; y <= lat; y++)
            {
                float v = y / (float)lat;
                float pitch = (v - 0.5f) * Mathf.PI;
                for (int x = 0; x <= lon; x++)
                {
                    float u = x / (float)lon;
                    float yaw = u * Mathf.PI * 2f;
                    Vector3 p = new Vector3(Mathf.Cos(pitch) * Mathf.Cos(yaw), Mathf.Sin(pitch), Mathf.Cos(pitch) * Mathf.Sin(yaw));
                    verts.Add(p * 0.5f);
                    uvs.Add(new Vector2(u, v));
                }
            }

            for (int y = 0; y < lat; y++)
            {
                for (int x = 0; x < lon; x++)
                {
                    int a = (y * (lon + 1)) + x;
                    int b = a + lon + 1;
                    tris.Add(a);
                    tris.Add(b);
                    tris.Add(a + 1);
                    tris.Add(a + 1);
                    tris.Add(b);
                    tris.Add(b + 1);
                }
            }

            orbMesh = new Mesh();
            orbMesh.name = "vc_wizard_spire_orb";
            orbMesh.SetVertices(verts);
            orbMesh.SetUVs(0, uvs);
            orbMesh.SetTriangles(tris, 0);
            orbMesh.colors = White(verts.Count);
            orbMesh.RecalculateNormals();
            orbMesh.RecalculateBounds();
            return orbMesh;
        }

    }

    /// <summary>
    /// Animates a Wizard Spire's orb, lightning, light, rune pulse, and hum.
    /// Safe on a placement ghost, which has no live ZNetView and stays silent.
    /// </summary>
    internal class WizardSpireFx : MonoBehaviour
    {
        // One energy pulse, shared by the orb, the runes, and the looping sound.
        private const float Period = 2.8f;
        private const int Rate = 22050;

        private static readonly Vector3 OrbCenter = new Vector3(0f, SpireGeometry.OrbHeight, 0f);
        private static AudioClip hum;

        /// <summary>Which of the four spire designs this is, 1 to 4.</summary>
        public int Variation = 1;

        private readonly List<Vector3> tips = new List<Vector3>();
        private readonly List<LineRenderer> tipArcs = new List<LineRenderer>();
        private readonly List<LineRenderer> shellArcs = new List<LineRenderer>();
        private readonly List<Material> owned = new List<Material>();
        private Transform innerOrb;
        private Transform outerOrb;
        private Light glowLight;
        private Mesh runeMesh;
        private Color[] runeColors;
        private Vector3[] runeVerts;
        private AudioSource sound;
        private float nextBolt;
        private bool built;

        private void Awake()
        {
            Build();
        }

        private void Build()
        {
            if (built)
            {
                return;
            }

            Material glow = WizardSpire.Glow();
            if (glow == null)
            {
                // No usable material yet; the stone body still shows, and the effects retry on a later frame.
                return;
            }

            built = true;
            try
            {
                BuildEffects(glow);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not build the Wizard Spire effects: " + ex.Message);
            }
        }

        private void BuildEffects(Material glow)
        {
            // The piece name also says which design this is, in case the field was not carried onto the copy.
            string piece = transform.parent != null ? transform.parent.name : string.Empty;
            for (int v = 2; v <= SpireGeometry.Variations; v++)
            {
                if (piece.StartsWith(WizardSpire.PrefabName + "_" + v))
                {
                    Variation = v;
                }
            }

            SpireGeometry.Design design = SpireGeometry.Build(Variation);
            tips.AddRange(design.Tips);
            innerOrb = OrbPart("orb_inner", 1.24f, new Color(0.45f, 0.82f, 1f, 0.55f), glow);
            outerOrb = OrbPart("orb_shell", 1.72f, new Color(0.25f, 0.6f, 1f, 0.28f), glow);

            GameObject lightObject = new GameObject("orb_light");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = OrbCenter;
            glowLight = lightObject.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(0.35f, 0.7f, 1f);
            glowLight.range = 18f;
            glowLight.intensity = 1.6f;
            glowLight.shadows = LightShadows.None;

            for (int i = 0; i < tips.Count; i++)
            {
                tipArcs.Add(MakeArc("tip_arc", new Color(0.55f, 0.85f, 1f, 0.95f)));
            }

            for (int i = 0; i < 3; i++)
            {
                shellArcs.Add(MakeArc("shell_arc", new Color(0.7f, 0.9f, 1f, 0.8f)));
            }

            AddRunes(design, glow);
        }

        // The lit runes lie in the carved channels, one mesh per copy so their colors can travel.
        private void AddRunes(SpireGeometry.Design design, Material glow)
        {
            SpireGeometry.Solid strips = new SpireGeometry.Solid();
            for (int i = 0; i < design.Ribs.Count; i++)
            {
                SpireGeometry.Rib rib = design.Ribs[i];
                for (int side = -1; rib.Runes && side <= 1; side += 2)
                {
                    if (rib.RuneSide == 0 || rib.RuneSide == side)
                    {
                        strips.Add(SpireGeometry.Ribbon(rib, WizardSpire.Segments, side, SpireGeometry.GlowProud, 0.8f, WizardSpire.RuneRepeat));
                    }
                }
            }

            runeMesh = WizardSpire.ToMesh(strips, "vc_wizard_spire_runes");
            runeMesh.MarkDynamic();
            runeVerts = runeMesh.vertices;
            runeColors = runeMesh.colors;

            GameObject go = new GameObject("runes");
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = runeMesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            Material material = new Material(glow);
            material.mainTexture = WizardSpire.Runes();
            material.color = Color.white;
            owned.Add(material);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        private Transform OrbPart(string name, float scale, Color color, Material glow)
        {
            GameObject part = new GameObject(name);
            part.transform.SetParent(transform, false);
            part.transform.localPosition = OrbCenter;
            part.transform.localScale = Vector3.one * scale;
            part.AddComponent<MeshFilter>().sharedMesh = WizardSpire.Orb();
            MeshRenderer renderer = part.AddComponent<MeshRenderer>();
            Material material = new Material(glow);
            material.color = color;
            owned.Add(material);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return part.transform;
        }

        private LineRenderer MakeArc(string name, Color color)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(transform, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.sharedMaterial = WizardSpire.Glow();
            line.startColor = color;
            line.endColor = color;
            line.startWidth = 0.07f;
            line.endWidth = 0.036f;
            line.positionCount = 7;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            return line;
        }

        // Only a placed spire has a live network view; the placement ghost does not.
        private void StartSound()
        {
            ZNetView view = GetComponentInParent<ZNetView>();
            if (view == null || !view.IsValid())
            {
                return;
            }

            GameObject go = new GameObject("hum");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 2f, 0f);
            sound = go.AddComponent<AudioSource>();
            sound.playOnAwake = false;
            sound.clip = Hum();
            sound.loop = true;
            sound.spatialBlend = 1f;
            sound.dopplerLevel = 0f;
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.minDistance = 3f;
            sound.maxDistance = 22f;
            sound.volume = 0.4f;
            if (AudioMan.instance != null && AudioMan.instance.m_masterMixer != null)
            {
                UnityEngine.Audio.AudioMixerGroup[] groups = AudioMan.instance.m_masterMixer.FindMatchingGroups("SFX");
                if (groups != null && groups.Length > 0)
                {
                    sound.outputAudioMixerGroup = groups[0];
                }
            }

            sound.Play();
            sound.time = Mathf.Repeat(Time.time, Period);
        }

        // One pulse period: a deep hum that swells, with a burst of crackle as the energy leaves the orb.
        private static AudioClip Hum()
        {
            if (hum != null)
            {
                return hum;
            }

            int length = Mathf.RoundToInt(Rate * Period);
            float[] data = new float[length];
            System.Random random = new System.Random(3371);
            float crack = 0f;
            float low = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)Rate;
                float phase = i / (float)length;
                float pulse = 0.5f + (0.5f * Mathf.Cos(phase * Mathf.PI * 2f));
                // Every tone fits a whole number of cycles in the clip, so the loop has no click.
                float tone = (Wave(55f, t) * 0.5f) + (Wave(82.5f, t) * 0.25f) + (Wave(110.5f, t) * 0.18f) + (Wave(221f, t) * 0.07f * pulse);
                float sample = tone * (0.22f + (0.3f * pulse * pulse));

                float after = phase * Period;
                float burst = Mathf.Exp(-after * 3.2f) * Mathf.Clamp01(after / 0.01f);
                if (random.NextDouble() < 0.004 * burst)
                {
                    crack = 1f;
                }

                crack *= 0.985f;
                float noise = ((float)random.NextDouble() * 2f) - 1f;
                low = Mathf.Lerp(low, noise, 0.5f);
                float zap = Mathf.Sin(Mathf.PI * 2f * ((720f * after) - (500f * after * after))) * Mathf.Sign(Wave(30f, t));
                sample += (noise - low) * crack * 0.45f * Mathf.Clamp01(burst * 3f);
                sample += zap * burst * burst * 0.07f;
                data[i] = Mathf.Clamp(sample, -0.9f, 0.9f);
            }

            int next = 0;
            hum = AudioClip.Create("vc_wizard_spire_hum", length, 1, Rate, false, delegate (float[] buffer)
            {
                for (int i = 0; i < buffer.Length; i++)
                {
                    buffer[i] = data[next % data.Length];
                    next++;
                }
            });
            return hum;
        }

        private static float Wave(float frequency, float time)
        {
            float cycles = Mathf.Round(frequency * Period);
            return Mathf.Sin(Mathf.PI * 2f * cycles * time / Period);
        }

        private void Update()
        {
            if (!built)
            {
                Build();
                return;
            }

            if (sound == null)
            {
                StartSound();
            }

            float time = Time.time;
            float phase = Mathf.Repeat(time / Period, 1f);
            float pulse = 0.5f + (0.5f * Mathf.Cos(phase * Mathf.PI * 2f));
            if (innerOrb != null)
            {
                innerOrb.localScale = Vector3.one * (1.16f + (0.16f * pulse));
                innerOrb.Rotate(0f, 28f * Time.deltaTime, 12f * Time.deltaTime, Space.Self);
            }

            if (outerOrb != null)
            {
                outerOrb.localScale = Vector3.one * (1.64f + (0.2f * (1f - pulse)));
                outerOrb.Rotate(18f * Time.deltaTime, -36f * Time.deltaTime, 0f, Space.Self);
            }

            if (glowLight != null)
            {
                glowLight.intensity = 1.15f + (1.1f * pulse);
            }

            if (time >= nextBolt)
            {
                nextBolt = time + 0.07f;
                JitterTips();
                JitterShell(time);
                PulseRunes(phase, pulse);
            }
        }

        // A band of light runs down the carved runes from the tips to the floor once per pulse.
        private void PulseRunes(float phase, float pulse)
        {
            if (runeMesh == null)
            {
                return;
            }

            float wave = 11.5f - (phase * 13.5f);
            for (int i = 0; i < runeColors.Length; i++)
            {
                float lit = Mathf.Clamp01(1f - (Mathf.Abs(runeVerts[i].y - wave) / 2f));
                float bright = 0.2f + (0.8f * lit) + (0.1f * pulse);
                runeColors[i] = new Color(0.35f * bright, 0.75f * bright, bright, Mathf.Clamp01(0.3f + bright));
            }

            runeMesh.colors = runeColors;
        }

        private void JitterTips()
        {
            for (int i = 0; i < tipArcs.Count; i++)
            {
                LineRenderer line = tipArcs[i];
                if (line == null)
                {
                    continue;
                }

                Vector3 tip = tips[i];
                Vector3 end = OrbCenter + ((tip - OrbCenter).normalized * 0.56f);
                int count = line.positionCount;
                for (int p = 0; p < count; p++)
                {
                    float t = p / (float)(count - 1);
                    Vector3 point = Vector3.Lerp(tip, end, t);
                    if (p > 0 && p < count - 1)
                    {
                        point += Random.insideUnitSphere * 0.14f;
                    }

                    line.SetPosition(p, point);
                }
            }
        }

        private void JitterShell(float time)
        {
            for (int i = 0; i < shellArcs.Count; i++)
            {
                LineRenderer line = shellArcs[i];
                if (line == null)
                {
                    continue;
                }

                int count = line.positionCount;
                float spin = time * (1.4f + (i * 0.4f)) + (i * 2.1f);
                for (int p = 0; p < count; p++)
                {
                    float t = p / (float)(count - 1);
                    float ang = spin + (t * 2.4f);
                    float tilt = (i - 1) * 0.7f;
                    Vector3 point = new Vector3(Mathf.Cos(ang) * 0.68f, (Mathf.Sin(ang * 1.3f) * 0.32f) + (tilt * 0.16f), Mathf.Sin(ang) * 0.68f);
                    point += Random.insideUnitSphere * 0.05f;
                    line.SetPosition(p, OrbCenter + point);
                }
            }
        }

        private void OnDestroy()
        {
            if (runeMesh != null)
            {
                Destroy(runeMesh);
            }

            for (int i = 0; i < owned.Count; i++)
            {
                Destroy(owned[i]);
            }
        }
    }
}
