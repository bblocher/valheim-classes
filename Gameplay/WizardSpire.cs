using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Builds the Wizard Spire hammer piece at runtime and keeps it on the hammer.
    /// The template lives under an inactive holder so it never appears in the world by itself.
    /// </summary>
    internal static class WizardSpire
    {
        internal const string PrefabName = "vc_wizard_spire";

        private static GameObject holder;
        private static GameObject prefab;
        private static Material stone;
        private static Material glow;
        private static Texture2D runeTexture;
        private static Sprite icon;
        private static Mesh plinthMesh;
        private static Mesh archMesh;
        private static Mesh orbMesh;

        [HarmonyPatch(typeof(ZNetScene), "Awake")]
        private static class SceneAwake
        {
            private static void Prefix(ZNetScene __instance)
            {
                try
                {
                    EnsurePrefab(__instance);
                    EnsureBody(__instance);
                    if (prefab != null && __instance.m_prefabs != null && !__instance.m_prefabs.Contains(prefab))
                    {
                        __instance.m_prefabs.Add(prefab);
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not register the Wizard Spire prefab: " + ex.Message);
                }
            }

            private static void Postfix(ZNetScene __instance)
            {
                try
                {
                    EnsureBody(__instance);
                    UseSceneStone(__instance);
                    AddToHammer();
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
                AddToHammer();
            }
        }

        [HarmonyPatch(typeof(ObjectDB), "CopyOtherDB")]
        private static class DbCopy
        {
            private static void Postfix()
            {
                AddToHammer();
            }
        }

        private static void EnsurePrefab(ZNetScene scene)
        {
            if (prefab != null)
            {
                return;
            }

            if (holder == null)
            {
                holder = new GameObject("vc_prefab_holder");
                holder.SetActive(false);
                Object.DontDestroyOnLoad(holder);
            }

            prefab = new GameObject(PrefabName);
            prefab.transform.SetParent(holder.transform, false);
            prefab.SetActive(true);
            prefab.transform.localScale = Vector3.one;

            ZNetView view = prefab.AddComponent<ZNetView>();
            view.m_persistent = true;
            view.m_type = ZDO.ObjectType.Default;

            Piece piece = prefab.AddComponent<Piece>();
            piece.m_name = "Wizard Spire";
            piece.m_description = "Four arcane arches channeling a sphere of blue electricity.";
            piece.m_category = Piece.PieceCategory.Misc;
            piece.m_resources = new Piece.Requirement[0];
            piece.m_craftingStation = null;
            piece.m_canBeRemoved = true;
            piece.m_canRotate = true;
            piece.m_enabled = true;
            piece.m_icon = Icon();

            WearNTear wear = prefab.AddComponent<WearNTear>();
            wear.m_health = 800f;
            wear.m_materialType = WearNTear.MaterialType.Stone;
            wear.m_supports = false;
            wear.m_noSupportWear = true;
            wear.m_noRoofWear = true;

            int layer = LayerMask.NameToLayer("piece");
            if (layer < 0)
            {
                layer = 0;
            }

            prefab.layer = layer;
            BuildBody(prefab.transform, layer, scene);
        }

        // Rebuilds the stone body if an earlier attempt stopped before the plinth and arches existed.
        private static void EnsureBody(ZNetScene scene)
        {
            if (prefab == null)
            {
                return;
            }

            prefab.SetActive(true);
            if (prefab.transform.Find("plinth") != null)
            {
                return;
            }

            int layer = LayerMask.NameToLayer("piece");
            if (layer < 0)
            {
                layer = 0;
            }

            BuildBody(prefab.transform, layer, scene);
        }

        /// <summary>
        /// Makes a spawned Wizard Spire visible: unparented from any inactive holder, active, and carrying its stone body.
        /// </summary>
        /// <param name="spawned">The placement ghost or placed piece. Other objects are ignored.</param>
        internal static void Reveal(GameObject spawned)
        {
            if (spawned == null)
            {
                return;
            }

            string name = spawned.name;
            if (name != PrefabName && name != PrefabName + "(Clone)")
            {
                return;
            }

            try
            {
                if (spawned.transform.parent != null && spawned.transform.parent.name == "vc_prefab_holder")
                {
                    spawned.transform.SetParent(null, true);
                }

                if (!spawned.activeSelf)
                {
                    spawned.SetActive(true);
                }

                if (spawned.transform.localScale == Vector3.zero)
                {
                    spawned.transform.localScale = Vector3.one;
                }

                if (spawned.transform.Find("plinth") == null && prefab != null && spawned != prefab)
                {
                    Transform source = prefab.transform.Find("plinth");
                    if (source == null)
                    {
                        EnsureBody(ZNetScene.instance);
                        source = prefab.transform.Find("plinth");
                    }

                    if (source != null)
                    {
                        for (int i = 0; i < prefab.transform.childCount; i++)
                        {
                            Transform child = prefab.transform.GetChild(i);
                            if (spawned.transform.Find(child.name) != null)
                            {
                                continue;
                            }

                            GameObject copy = Object.Instantiate(child.gameObject, spawned.transform, false);
                            copy.name = child.name;
                            copy.SetActive(true);
                        }
                    }
                }

                Material rock = Stone(ZNetScene.instance);
                MeshRenderer[] renderers = spawned.GetComponentsInChildren<MeshRenderer>(true);
                for (int i = 0; i < renderers.Length; i++)
                {
                    MeshRenderer renderer = renderers[i];
                    if (renderer == null)
                    {
                        continue;
                    }

                    renderer.enabled = true;
                    if (!renderer.gameObject.activeSelf)
                    {
                        renderer.gameObject.SetActive(true);
                    }

                    string part = renderer.gameObject.name;
                    if ((part == "plinth" || part == "arch") && rock != null && (renderer.sharedMaterial == null || renderer.sharedMaterial.shader == null))
                    {
                        renderer.sharedMaterial = rock;
                    }
                }
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not show the Wizard Spire: " + ex.Message);
            }
        }

        [HarmonyPatch(typeof(Player), "SetupPlacementGhost")]
        private static class GhostShown
        {
            private static void Postfix()
            {
                // The ghost field is private, so the fresh ghost is found by its prefab name instead.
                Piece[] pieces = Resources.FindObjectsOfTypeAll<Piece>();
                for (int i = 0; i < pieces.Length; i++)
                {
                    Piece candidate = pieces[i];
                    if (candidate == null || candidate.gameObject == prefab)
                    {
                        continue;
                    }

                    if (candidate.gameObject.name == PrefabName || candidate.gameObject.name == PrefabName + "(Clone)")
                    {
                        Reveal(candidate.gameObject);
                    }
                }
            }
        }

        [HarmonyPatch(typeof(Player), "PlacePiece")]
        private static class PiecePlaced
        {
            private static void Postfix(Piece piece, Vector3 pos)
            {
                if (piece == null || piece.gameObject.name != PrefabName)
                {
                    return;
                }

                RevealPlaced(pos);
            }
        }

        [HarmonyPatch(typeof(ZNetScene), "CreateObject")]
        private static class SceneCreated
        {
            private static void Postfix(GameObject __result)
            {
                Reveal(__result);
            }
        }

        private static void RevealPlaced(Vector3 pos)
        {
            Piece[] pieces = Resources.FindObjectsOfTypeAll<Piece>();
            for (int i = 0; i < pieces.Length; i++)
            {
                Piece candidate = pieces[i];
                if (candidate == null || candidate.gameObject == prefab)
                {
                    continue;
                }

                string name = candidate.gameObject.name;
                if (name != PrefabName && name != PrefabName + "(Clone)")
                {
                    continue;
                }

                if ((candidate.transform.position - pos).sqrMagnitude > 0.25f)
                {
                    continue;
                }

                Reveal(candidate.gameObject);
            }
        }

        private static void AddToHammer()
        {
            if (prefab == null)
            {
                EnsurePrefab(ZNetScene.instance);
            }

            if (prefab == null || ObjectDB.instance == null)
            {
                return;
            }

            GameObject hammer = ObjectDB.instance.GetItemPrefab("Hammer");
            if (hammer == null && ZNetScene.instance != null)
            {
                hammer = ZNetScene.instance.GetPrefab("Hammer");
            }

            ItemDrop drop = hammer != null ? hammer.GetComponent<ItemDrop>() : null;
            PieceTable table = drop != null && drop.m_itemData != null && drop.m_itemData.m_shared != null ? drop.m_itemData.m_shared.m_buildPieces : null;
            if (table == null || table.m_pieces == null)
            {
                return;
            }

            for (int i = 0; i < table.m_pieces.Count; i++)
            {
                GameObject existing = table.m_pieces[i];
                if (existing != null && existing.name == PrefabName)
                {
                    return;
                }
            }

            table.m_pieces.Add(prefab);
        }

        private static void BuildBody(Transform root, int layer, ZNetScene scene)
        {
            Material rock = Stone(scene);
            GameObject plinth = new GameObject("plinth");
            plinth.layer = layer;
            plinth.transform.SetParent(root, false);
            plinth.AddComponent<MeshFilter>().sharedMesh = Plinth();
            plinth.AddComponent<MeshRenderer>().sharedMaterial = rock;
            MeshCollider plinthHit = plinth.AddComponent<MeshCollider>();
            plinthHit.sharedMesh = Plinth();

            Mesh arch = Arch();
            for (int i = 0; i < 4; i++)
            {
                GameObject rib = new GameObject("arch");
                rib.layer = layer;
                rib.transform.SetParent(root, false);
                rib.transform.localRotation = Quaternion.Euler(0f, i * 90f, 0f);
                rib.AddComponent<MeshFilter>().sharedMesh = arch;
                rib.AddComponent<MeshRenderer>().sharedMaterial = rock;
                MeshCollider hit = rib.AddComponent<MeshCollider>();
                hit.sharedMesh = arch;
            }

            GameObject fx = new GameObject("arcana");
            fx.transform.SetParent(root, false);
            fx.AddComponent<WizardSpireFx>();
        }

        private static void UseSceneStone(ZNetScene scene)
        {
            if (prefab == null || scene == null)
            {
                return;
            }

            Material rock = Stone(scene);
            MeshRenderer[] renderers = prefab.GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (rock != null && renderers[i] != null && (renderers[i].gameObject.name == "plinth" || renderers[i].gameObject.name == "arch"))
                {
                    renderers[i].sharedMaterial = rock;
                }
            }
        }

        private static Material Stone(ZNetScene scene)
        {
            if (stone != null && stone.shader != null)
            {
                return stone;
            }

            Material donor = FindDonor(scene, new string[] { "stone_pillar", "stone_wall_2x1", "piece_stonecutter", "stone_floor", "stone_wall_1x1", "stone_stair" }, false);
            if (donor == null)
            {
                donor = FindDonor(scene, null, false);
            }

            if (donor != null)
            {
                stone = new Material(donor);
            }
            else
            {
                Shader shader = FindShader();
                if (shader == null)
                {
                    return stone;
                }

                stone = new Material(shader);
            }

            if (stone.HasProperty("_Color"))
            {
                stone.color = new Color(0.16f, 0.17f, 0.22f, 1f);
            }

            stone.name = "vc_wizard_spire_stone";
            return stone;
        }

        internal static Material Glow()
        {
            if (glow != null && glow.shader != null)
            {
                return glow;
            }

            // Prefer a material already loaded with the game, because built-in shaders found by name can be stripped.
            ZNetScene scene = ZNetScene.instance;
            Material donor = FindDonor(scene, new string[] { "vfx_Potion_eitr_minor", "fx_eitr", "vfx_spawn", "piece_groundtorch_blue", "wisp" }, true);
            if (donor == null)
            {
                donor = FindDonor(scene, null, true);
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
                if (candidate == null || candidate == prefab || candidate.name == PrefabName)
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

        internal static Texture2D Runes()
        {
            if (runeTexture != null)
            {
                return runeTexture;
            }

            const int cell = 32;
            const int cells = 4;
            int size = cell * cells;
            runeTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            runeTexture.wrapMode = TextureWrapMode.Clamp;
            runeTexture.filterMode = FilterMode.Bilinear;
            Color clear = new Color(0.4f, 0.75f, 1f, 0f);
            Color ink = new Color(0.55f, 0.9f, 1f, 1f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    runeTexture.SetPixel(x, y, clear);
                }
            }

            for (int i = 0; i < cells * cells; i++)
            {
                int ox = (i % cells) * cell;
                int oy = (i / cells) * cell;
                DrawRune(runeTexture, ox, oy, cell, i, ink);
            }

            runeTexture.Apply();
            return runeTexture;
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

        private static Sprite Icon()
        {
            if (icon != null)
            {
                return icon;
            }

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            Color clear = new Color(0f, 0f, 0f, 0f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    texture.SetPixel(x, y, clear);
                }
            }

            Color stoneColor = new Color(0.18f, 0.2f, 0.28f, 1f);
            Color edge = new Color(0.35f, 0.55f, 0.85f, 1f);
            FillRect(texture, 14, 4, 50, 12, stoneColor);
            FillRect(texture, 18, 12, 46, 16, stoneColor);
            DrawArchIcon(texture, 20, stoneColor, edge);
            DrawArchIcon(texture, 44, stoneColor, edge);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x - 32f) / 8f;
                    float dy = (y - 46f) / 8f;
                    float d = Mathf.Sqrt((dx * dx) + (dy * dy));
                    if (d < 1.15f)
                    {
                        float a = Mathf.Clamp01(1.15f - d);
                        Color orb = new Color(0.35f, 0.75f, 1f, Mathf.Clamp01(0.35f + a));
                        if (d < 0.45f)
                        {
                            orb = new Color(0.8f, 0.95f, 1f, 1f);
                        }

                        texture.SetPixel(x, y, orb);
                    }
                }
            }

            texture.Apply();
            icon = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 64f);
            icon.name = "vc_wizard_spire_icon";
            return icon;
        }

        private static void DrawArchIcon(Texture2D texture, int baseX, Color stoneColor, Color edge)
        {
            for (int i = 0; i <= 28; i++)
            {
                float t = i / 28f;
                float x = Mathf.Lerp(baseX, 32f + ((baseX < 32) ? -6f : 6f), t * t);
                float y = Mathf.Lerp(16f, 52f, t);
                int ix = Mathf.RoundToInt(x);
                int iy = Mathf.RoundToInt(y);
                int thick = t > 0.85f ? 1 : 2;
                for (int dy = -thick; dy <= thick; dy++)
                {
                    for (int dx = -thick; dx <= thick; dx++)
                    {
                        Plot(texture, ix + dx, iy + dy, dx == 0 ? edge : stoneColor);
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

        private static Mesh Plinth()
        {
            if (plinthMesh != null)
            {
                return plinthMesh;
            }

            List<Vector3> verts = new List<Vector3>();
            List<Vector3> norms = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();
            AddPrism(verts, norms, uvs, tris, 8, 1.28f, 1.18f, 0f, 0.22f, 22.5f);
            AddPrism(verts, norms, uvs, tris, 8, 1.05f, 0.98f, 0.22f, 0.46f, 22.5f);
            AddPrism(verts, norms, uvs, tris, 8, 0.86f, 0.78f, 0.46f, 0.62f, 22.5f);
            plinthMesh = new Mesh();
            plinthMesh.name = "vc_wizard_spire_plinth";
            plinthMesh.SetVertices(verts);
            plinthMesh.SetNormals(norms);
            plinthMesh.SetUVs(0, uvs);
            plinthMesh.SetTriangles(tris, 0);
            plinthMesh.RecalculateBounds();
            return plinthMesh;
        }

        private static void AddPrism(List<Vector3> verts, List<Vector3> norms, List<Vector2> uvs, List<int> tris, int sides, float bottomRadius, float topRadius, float y0, float y1, float turn)
        {
            int start = verts.Count;
            for (int i = 0; i < sides; i++)
            {
                float a0 = ((i + turn / (360f / sides)) * Mathf.PI * 2f / sides);
                float a1 = (((i + 1) + turn / (360f / sides)) * Mathf.PI * 2f / sides);
                Vector3 b0 = new Vector3(Mathf.Cos(a0) * bottomRadius, y0, Mathf.Sin(a0) * bottomRadius);
                Vector3 b1 = new Vector3(Mathf.Cos(a1) * bottomRadius, y0, Mathf.Sin(a1) * bottomRadius);
                Vector3 t0 = new Vector3(Mathf.Cos(a0) * topRadius, y1, Mathf.Sin(a0) * topRadius);
                Vector3 t1 = new Vector3(Mathf.Cos(a1) * topRadius, y1, Mathf.Sin(a1) * topRadius);
                Vector3 normal = Vector3.Cross(b1 - b0, t0 - b0).normalized;
                int v = verts.Count;
                verts.Add(b0);
                verts.Add(b1);
                verts.Add(t1);
                verts.Add(t0);
                for (int k = 0; k < 4; k++)
                {
                    norms.Add(normal);
                }

                uvs.Add(new Vector2(i / (float)sides, 0f));
                uvs.Add(new Vector2((i + 1) / (float)sides, 0f));
                uvs.Add(new Vector2((i + 1) / (float)sides, 1f));
                uvs.Add(new Vector2(i / (float)sides, 1f));
                tris.Add(v);
                tris.Add(v + 2);
                tris.Add(v + 1);
                tris.Add(v);
                tris.Add(v + 3);
                tris.Add(v + 2);
            }

            int top = verts.Count;
            verts.Add(new Vector3(0f, y1, 0f));
            norms.Add(Vector3.up);
            uvs.Add(new Vector2(0.5f, 0.5f));
            for (int i = 0; i < sides; i++)
            {
                float a = ((i + turn / (360f / sides)) * Mathf.PI * 2f / sides);
                verts.Add(new Vector3(Mathf.Cos(a) * topRadius, y1, Mathf.Sin(a) * topRadius));
                norms.Add(Vector3.up);
                uvs.Add(new Vector2(0.5f + (Mathf.Cos(a) * 0.5f), 0.5f + (Mathf.Sin(a) * 0.5f)));
            }

            for (int i = 0; i < sides; i++)
            {
                tris.Add(top);
                tris.Add(top + 1 + i);
                tris.Add(top + 1 + ((i + 1) % sides));
            }

            if (y0 <= 0.001f)
            {
                int bottom = verts.Count;
                verts.Add(new Vector3(0f, y0, 0f));
                norms.Add(Vector3.down);
                uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i < sides; i++)
                {
                    float a = ((i + turn / (360f / sides)) * Mathf.PI * 2f / sides);
                    verts.Add(new Vector3(Mathf.Cos(a) * bottomRadius, y0, Mathf.Sin(a) * bottomRadius));
                    norms.Add(Vector3.down);
                    uvs.Add(new Vector2(0.5f + (Mathf.Cos(a) * 0.5f), 0.5f + (Mathf.Sin(a) * 0.5f)));
                }

                for (int i = 0; i < sides; i++)
                {
                    tris.Add(bottom);
                    tris.Add(bottom + 1 + ((i + 1) % sides));
                    tris.Add(bottom + 1 + i);
                }
            }

            start = start;
        }

        internal static Vector3 ArchPoint(float t)
        {
            Vector3 p0 = new Vector3(1.02f, 0.58f, 0f);
            Vector3 p1 = new Vector3(1.62f, 2.15f, 0f);
            Vector3 p2 = new Vector3(1.05f, 5.35f, 0f);
            Vector3 p3 = new Vector3(0.70f, 4.92f, 0f);
            float u = 1f - t;
            return (u * u * u * p0) + (3f * u * u * t * p1) + (3f * u * t * t * p2) + (t * t * t * p3);
        }

        private static Mesh Arch()
        {
            if (archMesh != null)
            {
                return archMesh;
            }

            const int segments = 28;
            const int sides = 6;
            List<Vector3> verts = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                Vector3 center = ArchPoint(t);
                Vector3 next = ArchPoint(Mathf.Min(1f, t + 0.01f));
                Vector3 prev = ArchPoint(Mathf.Max(0f, t - 0.01f));
                Vector3 tangent = (next - prev).normalized;
                Vector3 side = Vector3.forward;
                Vector3 outward = Vector3.Cross(side, tangent).normalized;
                if (outward.x < 0f)
                {
                    outward = -outward;
                }

                float width = Mathf.Lerp(0.20f, 0.035f, t * t);
                float thick = Mathf.Lerp(0.16f, 0.03f, t);
                for (int s = 0; s < sides; s++)
                {
                    float ang = (s * Mathf.PI * 2f / sides) + (Mathf.PI / sides);
                    float radial = Mathf.Cos(ang);
                    float lateral = Mathf.Sin(ang);
                    Vector3 point = center + (outward * radial * thick) + (side * lateral * width);
                    verts.Add(point);
                    uvs.Add(new Vector2(s / (float)sides, t));
                }
            }

            for (int i = 0; i < segments; i++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int a = (i * sides) + s;
                    int b = (i * sides) + ((s + 1) % sides);
                    int c = ((i + 1) * sides) + s;
                    int d = ((i + 1) * sides) + ((s + 1) % sides);
                    tris.Add(a);
                    tris.Add(c);
                    tris.Add(b);
                    tris.Add(b);
                    tris.Add(c);
                    tris.Add(d);
                }
            }

            int tip = verts.Count;
            verts.Add(ArchPoint(1f) + ((ArchPoint(1f) - ArchPoint(0.96f)).normalized * 0.16f));
            uvs.Add(new Vector2(0.5f, 1f));
            int last = segments * sides;
            for (int s = 0; s < sides; s++)
            {
                tris.Add(last + s);
                tris.Add(tip);
                tris.Add(last + ((s + 1) % sides));
            }

            int baseCenter = verts.Count;
            verts.Add(ArchPoint(0f));
            uvs.Add(new Vector2(0.5f, 0f));
            for (int s = 0; s < sides; s++)
            {
                tris.Add(s);
                tris.Add((s + 1) % sides);
                tris.Add(baseCenter);
            }

            archMesh = new Mesh();
            archMesh.name = "vc_wizard_spire_arch";
            archMesh.SetVertices(verts);
            archMesh.SetUVs(0, uvs);
            archMesh.SetTriangles(tris, 0);
            archMesh.RecalculateNormals();
            archMesh.RecalculateBounds();
            return archMesh;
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
            orbMesh.RecalculateNormals();
            orbMesh.RecalculateBounds();
            return orbMesh;
        }
    }

    /// <summary>
    /// Animates the Wizard Spire orb, lightning, light, and the glyph pulse.
    /// Safe on a placement ghost, which has no live ZNetView.
    /// </summary>
    internal class WizardSpireFx : MonoBehaviour
    {
        private static readonly Vector3 OrbCenter = new Vector3(0f, 4.42f, 0f);
        private readonly List<Renderer> glyphs = new List<Renderer>();
        private readonly List<float> glyphAlong = new List<float>();
        private readonly List<LineRenderer> tipArcs = new List<LineRenderer>();
        private readonly List<LineRenderer> shellArcs = new List<LineRenderer>();
        private Transform innerOrb;
        private Transform outerOrb;
        private Light glowLight;
        private MaterialPropertyBlock block;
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

            built = true;
            block = new MaterialPropertyBlock();
            Material glow = WizardSpire.Glow();
            if (glow == null)
            {
                // No usable material yet; the stone body still shows, and the effects retry on a later frame.
                built = false;
                return;
            }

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
            innerOrb = OrbPart("orb_inner", 0.62f, new Color(0.45f, 0.82f, 1f, 0.55f), glow);
            outerOrb = OrbPart("orb_shell", 0.86f, new Color(0.25f, 0.6f, 1f, 0.28f), glow);

            GameObject lightObject = new GameObject("orb_light");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = OrbCenter;
            glowLight = lightObject.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(0.35f, 0.7f, 1f);
            glowLight.range = 9f;
            glowLight.intensity = 1.6f;
            glowLight.shadows = LightShadows.None;

            for (int i = 0; i < 4; i++)
            {
                tipArcs.Add(MakeArc("tip_arc", new Color(0.55f, 0.85f, 1f, 0.95f)));
                AddGlyphs(i);
            }

            for (int i = 0; i < 3; i++)
            {
                shellArcs.Add(MakeArc("shell_arc", new Color(0.7f, 0.9f, 1f, 0.8f)));
            }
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
            line.startWidth = 0.035f;
            line.endWidth = 0.018f;
            line.positionCount = 7;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.numCapVertices = 2;
            return line;
        }

        private void AddGlyphs(int arch)
        {
            Texture2D runes = WizardSpire.Runes();
            Quaternion turn = Quaternion.Euler(0f, arch * 90f, 0f);
            const int count = 7;
            for (int i = 0; i < count; i++)
            {
                float t = 0.12f + (i * 0.11f);
                Vector3 center = WizardSpire.ArchPoint(t);
                Vector3 tangent = (WizardSpire.ArchPoint(Mathf.Min(1f, t + 0.02f)) - WizardSpire.ArchPoint(Mathf.Max(0f, t - 0.02f))).normalized;
                float width = Mathf.Lerp(0.20f, 0.05f, t * t);
                for (int side = -1; side <= 1; side += 2)
                {
                    GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Collider col = quad.GetComponent<Collider>();
                    if (col != null)
                    {
                        Object.Destroy(col);
                    }

                    quad.name = "glyph";
                    quad.transform.SetParent(transform, false);
                    Vector3 local = center + (Vector3.forward * side * (width + 0.012f));
                    quad.transform.localPosition = turn * local;
                    Vector3 face = turn * (Vector3.forward * side);
                    Vector3 up = turn * tangent;
                    quad.transform.rotation = Quaternion.LookRotation(face, up);
                    float size = Mathf.Lerp(0.28f, 0.14f, t);
                    quad.transform.localScale = new Vector3(size, size * 1.15f, 1f);
                    MeshRenderer renderer = quad.GetComponent<MeshRenderer>();
                    Material material = new Material(WizardSpire.Glow());
                    material.mainTexture = runes;
                    renderer.sharedMaterial = material;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                    int cell = (arch + i + (side > 0 ? 3 : 0)) % 16;
                    float cu = (cell % 4) / 4f;
                    float cv = (cell / 4) / 4f;
                    Mesh mesh = Object.Instantiate(quad.GetComponent<MeshFilter>().sharedMesh);
                    Vector2[] uv = mesh.uv;
                    for (int u = 0; u < uv.Length; u++)
                    {
                        uv[u] = new Vector2(cu + (uv[u].x * 0.25f), cv + (uv[u].y * 0.25f));
                    }

                    mesh.uv = uv;
                    quad.GetComponent<MeshFilter>().sharedMesh = mesh;
                    glyphs.Add(renderer);
                    glyphAlong.Add(1f - t);
                }
            }
        }

        private void Update()
        {
            if (!built)
            {
                Build();
            }

            float time = Time.time;
            float pulse = 0.5f + (0.5f * Mathf.Sin(time * 2.2f));
            if (innerOrb != null)
            {
                innerOrb.localScale = Vector3.one * (0.58f + (0.08f * pulse));
                innerOrb.Rotate(0f, 28f * Time.deltaTime, 12f * Time.deltaTime, Space.Self);
            }

            if (outerOrb != null)
            {
                outerOrb.localScale = Vector3.one * (0.82f + (0.1f * (1f - pulse)));
                outerOrb.Rotate(18f * Time.deltaTime, -36f * Time.deltaTime, 0f, Space.Self);
            }

            if (glowLight != null)
            {
                glowLight.intensity = 1.15f + (1.1f * pulse);
            }

            float wave = Mathf.Repeat(time * 0.35f, 1.35f);
            for (int i = 0; i < glyphs.Count; i++)
            {
                Renderer glyph = glyphs[i];
                if (glyph == null)
                {
                    continue;
                }

                float dist = Mathf.Abs(glyphAlong[i] - wave);
                float lit = Mathf.Clamp01(1f - (dist / 0.22f));
                float bright = 0.18f + (0.82f * lit) + (0.12f * pulse);
                Color color = new Color(0.35f * bright, 0.75f * bright, 1f * bright, Mathf.Clamp01(0.25f + bright));
                glyph.GetPropertyBlock(block);
                block.SetColor("_Color", color);
                glyph.SetPropertyBlock(block);
            }

            if (time >= nextBolt)
            {
                nextBolt = time + 0.07f;
                JitterTips();
                JitterShell(time);
            }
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

                Vector3 tip = Quaternion.Euler(0f, i * 90f, 0f) * WizardSpire.ArchPoint(1f);
                Vector3 end = OrbCenter + ((tip - OrbCenter).normalized * 0.28f);
                int count = line.positionCount;
                for (int p = 0; p < count; p++)
                {
                    float t = p / (float)(count - 1);
                    Vector3 point = Vector3.Lerp(tip, end, t);
                    if (p > 0 && p < count - 1)
                    {
                        point += Random.insideUnitSphere * 0.07f;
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
                    Vector3 point = new Vector3(Mathf.Cos(ang) * 0.34f, Mathf.Sin(ang * 1.3f) * 0.16f + tilt * 0.08f, Mathf.Sin(ang) * 0.34f);
                    point += Random.insideUnitSphere * 0.025f;
                    line.SetPosition(p, OrbCenter + point);
                }
            }
        }
    }
}
