using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Builds the Grounding Stone and Spire Astrolabe prototypes at runtime and keeps them on the hammer.
    /// </summary>
    internal static class ArcaneDevices
    {
        internal const string StonePrefab = "vc_grounding_stone_";
        internal const string AstrolabePrefab = "vc_spire_astrolabe_";

        private static readonly string[] Numerals = { "I", "II", "III", "IV" };
        private static readonly string[] StoneDescriptions =
        {
            "A six-sided standing stone bound in copper bands and runes.",
            "A squat binding drum strapped and inlaid with copper.",
            "Three leaning stone shards lashed with a copper hoop.",
            "A round-headed waystone edged in copper."
        };

        private static readonly string[] AstrolabeDescriptions =
        {
            "A sphere held in nested copper rings on a stone column.",
            "Copper-clawed stone arms closing around a sphere.",
            "A sphere hung between two stone pillars under a copper arch.",
            "A sphere floating above a copper-ribbed stone font."
        };

        private static readonly List<GameObject> prefabs = new List<GameObject>();
        private static GameObject holder;
        private static Material copper;

        private static void EnsurePrefabs(ZNetScene scene)
        {
            if (scene == null || prefabs.Count > 0)
            {
                return;
            }

            if (holder == null)
            {
                holder = new GameObject("vc_arcane_holder");
                holder.SetActive(false);
                Object.DontDestroyOnLoad(holder);
            }

            for (int kind = 0; kind < 2; kind++)
            {
                for (int v = 1; v <= ArcaneGeometry.Variations; v++)
                {
                    try
                    {
                        prefabs.Add(MakePrefab(kind == 1, v, scene));
                    }
                    catch (System.Exception ex)
                    {
                        Debug.LogWarning("Valheim Classes could not build an arcane device: " + ex);
                    }
                }
            }
        }

        private static GameObject MakePrefab(bool astrolabe, int variation, ZNetScene scene)
        {
            GameObject prefab = new GameObject((astrolabe ? AstrolabePrefab : StonePrefab) + variation);
            prefab.transform.SetParent(holder.transform, false);

            ZNetView view = prefab.AddComponent<ZNetView>();
            view.m_persistent = true;
            view.m_type = ZDO.ObjectType.Default;

            ArcaneGeometry.Design design = astrolabe ? ArcaneGeometry.Astrolabe(variation) : ArcaneGeometry.Grounding(variation);
            Piece piece = prefab.AddComponent<Piece>();
            piece.m_name = astrolabe ? "The Calling Orb" : "Grounding Stone";
            piece.m_description = (astrolabe ? AstrolabeDescriptions : StoneDescriptions)[variation - 1];
            piece.m_category = Piece.PieceCategory.Misc;
            piece.m_usage = Piece.UsageTagFlags.Misc;
            piece.m_resources = new Piece.Requirement[0];
            piece.m_craftingStation = null;
            piece.m_canBeRemoved = true;
            piece.m_canRotate = true;
            piece.m_clipGround = true;
            piece.m_clipEverything = true;
            piece.m_enabled = true;
            piece.m_icon = Icon(design);

            WearNTear wear = prefab.AddComponent<WearNTear>();
            wear.m_health = 800f;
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
            Material rock = WizardSpire.Stone(scene);
            string name = prefab.name;
            Part(prefab.transform, "stone", layer, WizardSpire.ToMesh(design.Stone, name + "_stone"), rock);
            Part(prefab.transform, "copper", layer, WizardSpire.ToMesh(design.Copper, name + "_copper"), Copper(scene, rock));

            // Boxes and a sphere only: the placement ghost cannot use non-convex mesh colliders.
            for (int i = 0; i < design.Hits.Count; i++)
            {
                GameObject hit = Child(prefab.transform, "hit", layer, design.Hits[i].Center);
                hit.AddComponent<BoxCollider>().size = design.Hits[i].Size;
            }

            if (design.OrbRadius > 0f)
            {
                Child(prefab.transform, "hit_orb", layer, design.Orb).AddComponent<SphereCollider>().radius = design.OrbRadius;
            }

            prefab.AddComponent<ArcaneDevice>();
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

        private static void Part(Transform root, string name, int layer, Mesh mesh, Material material)
        {
            GameObject part = Child(root, name, layer, Vector3.zero);
            part.AddComponent<MeshFilter>().sharedMesh = mesh;
            part.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        // The same pipeline as the spire stone: the grain of the game's copper bar, made solid, on a fresh material.
        private static Material Copper(ZNetScene scene, Material rock)
        {
            if (copper != null && copper.shader != null)
            {
                return copper;
            }

            if (rock == null)
            {
                return null;
            }

            Texture source = null;
            GameObject bar = scene.GetPrefab("Copper");
            MeshRenderer renderer = bar != null ? bar.GetComponentInChildren<MeshRenderer>(true) : null;
            if (renderer != null && renderer.sharedMaterial != null)
            {
                source = renderer.sharedMaterial.mainTexture;
            }

            Texture2D grain = source != null ? WizardSpire.Solid(source) : null;
            if (grain == null)
            {
                grain = new Texture2D(64, 64, TextureFormat.RGBA32, true);
                for (int x = 0; x < 64; x++)
                {
                    for (int y = 0; y < 64; y++)
                    {
                        float shade = Mathf.PerlinNoise(x * 0.19f, y * 0.19f);
                        grain.SetPixel(x, y, new Color(shade, shade, shade, 1f));
                    }
                }
            }

            // Keep only the light and dark of the grain, held close to even so the copper color always reads.
            Color[] pixels = grain.GetPixels();
            float mean = 0f;
            for (int i = 0; i < pixels.Length; i++)
            {
                mean += pixels[i].grayscale / pixels.Length;
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                float shade = Mathf.Clamp01(0.86f + ((pixels[i].grayscale - mean) * 0.6f));
                pixels[i] = new Color(shade, shade, shade, 1f);
            }

            grain.SetPixels(pixels);
            grain.wrapMode = TextureWrapMode.Repeat;
            grain.Apply(true);

            copper = new Material(rock);
            copper.name = "vc_arcane_copper";
            copper.mainTexture = grain;
            if (copper.HasProperty("_Color"))
            {
                copper.color = new Color(0.93f, 0.52f, 0.3f, 1f);
            }

            if (copper.HasProperty("_Metallic"))
            {
                copper.SetFloat("_Metallic", 0.45f);
            }

            if (copper.HasProperty("_Glossiness"))
            {
                copper.SetFloat("_Glossiness", 0.45f);
            }

            return copper;
        }

        // A small front view of the design, drawn far faces first.
        private static Sprite Icon(ArcaneGeometry.Design design)
        {
            const int size = 64;
            float top = design.OrbRadius > 0f ? 2.85f : 1.38f;
            float scale = 60f / top;
            Color[] pixels = new Color[size * size];
            List<KeyValuePair<float, Vector2[]>> faces = new List<KeyValuePair<float, Vector2[]>>();
            List<Color> colors = new List<Color>();
            Add(design.Stone, new Color(0.55f, 0.56f, 0.6f, 1f), scale, faces, colors);
            Add(design.Copper, new Color(0.86f, 0.48f, 0.27f, 1f), scale, faces, colors);
            if (design.OrbRadius > 0f)
            {
                Vector2 middle = new Vector2(32f, 2f + (design.Orb.y * scale));
                for (int i = 0; i < 16; i++)
                {
                    float a = i * Mathf.PI / 8f;
                    float b = (i + 1) * Mathf.PI / 8f;
                    float r = design.OrbRadius * scale;
                    faces.Add(new KeyValuePair<float, Vector2[]>(0f, new[] { middle, middle + (new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r), middle + (new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r) }));
                    colors.Add(new Color(0.45f, 0.8f, 1f, 1f));
                }
            }

            List<int> order = new List<int>();
            for (int i = 0; i < faces.Count; i++)
            {
                order.Add(i);
            }

            // The viewer looks along +z, so larger z is farther away.
            order.Sort((a, b) => faces[b].Key.CompareTo(faces[a].Key));
            foreach (int index in order)
            {
                Vector2[] t = faces[index].Value;
                int x0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(t[0].x, t[1].x, t[2].x)), 0, size - 1);
                int x1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(t[0].x, t[1].x, t[2].x)), 0, size - 1);
                int y0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(t[0].y, t[1].y, t[2].y)), 0, size - 1);
                int y1 = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(t[0].y, t[1].y, t[2].y)), 0, size - 1);
                for (int x = x0; x <= x1; x++)
                {
                    for (int y = y0; y <= y1; y++)
                    {
                        Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                        float a = Side(t[0], t[1], p);
                        float b = Side(t[1], t[2], p);
                        float c = Side(t[2], t[0], p);
                        if ((a >= 0f && b >= 0f && c >= 0f) || (a <= 0f && b <= 0f && c <= 0f))
                        {
                            pixels[(y * size) + x] = colors[index];
                        }
                    }
                }
            }

            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static float Side(Vector2 a, Vector2 b, Vector2 p)
        {
            return ((b.x - a.x) * (p.y - a.y)) - ((b.y - a.y) * (p.x - a.x));
        }

        private static void Add(SpireGeometry.Solid solid, Color color, float scale, List<KeyValuePair<float, Vector2[]>> faces, List<Color> colors)
        {
            for (int i = 0; i + 2 < solid.Tris.Count; i += 3)
            {
                Vector3 a = solid.Verts[solid.Tris[i]];
                Vector3 b = solid.Verts[solid.Tris[i + 1]];
                Vector3 c = solid.Verts[solid.Tris[i + 2]];
                if (a.y < 0f && b.y < 0f && c.y < 0f)
                {
                    continue;
                }

                Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
                float light = 0.5f + (0.5f * Mathf.Clamp01(Vector3.Dot(normal, new Vector3(-0.4f, 0.65f, -0.65f))));
                faces.Add(new KeyValuePair<float, Vector2[]>((a.z + b.z + c.z) / 3f, new[] { new Vector2(32f + (a.x * scale), 2f + (a.y * scale)), new Vector2(32f + (b.x * scale), 2f + (b.y * scale)), new Vector2(32f + (c.x * scale), 2f + (c.y * scale)) }));
                colors.Add(new Color(color.r * light, color.g * light, color.b * light, 1f));
            }
        }

        private static GameObject Item(string name)
        {
            GameObject item = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(name) : null;
            if (item == null && ZNetScene.instance != null)
            {
                item = ZNetScene.instance.GetPrefab(name);
            }

            return item;
        }

        // Nothing goes on the hammer until its cost is set, so a piece is never free to build.
        private static bool Price(Piece piece, bool astrolabe)
        {
            string[] names = astrolabe ? new[] { "Copper", "Stone", "SurtlingCore" } : new[] { "Copper", "Stone" };
            int[] amounts = astrolabe ? new[] { 5, 25, 2 } : new[] { 1, 10 };
            Piece.Requirement[] cost = new Piece.Requirement[names.Length];
            for (int i = 0; i < names.Length; i++)
            {
                GameObject item = Item(names[i]);
                ItemDrop drop = item != null ? item.GetComponent<ItemDrop>() : null;
                if (drop == null)
                {
                    return false;
                }

                cost[i] = new Piece.Requirement { m_resItem = drop, m_amount = amounts[i], m_recover = true };
            }

            piece.m_resources = cost;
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
                if (!Listed(prefabs[i].name))
                {
                    // Earlier prototypes stay registered so ones already placed still load, but leave the hammer.
                    table.m_pieces.Remove(prefabs[i]);
                }
                else if (Price(piece, prefabs[i].name.StartsWith(AstrolabePrefab)) && !table.m_pieces.Contains(prefabs[i]))
                {
                    table.m_pieces.Add(prefabs[i]);
                }
            }
        }

        // Grounding Stone III and Spire Astrolabe I are the pieces kept on the hammer.
        private static bool Listed(string prefab)
        {
            return prefab == StonePrefab + "3" || prefab == AstrolabePrefab + "1";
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
                    Debug.LogWarning("Valheim Classes could not register the arcane devices: " + ex);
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
                        count += table != null && table.m_pieces.Contains(prefab) ? 1 : 0;
                    }

                    Debug.Log("Valheim Classes arcane devices on the hammer: " + count + " of 2.");
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not add the arcane devices to the hammer: " + ex);
                }
            }
        }

        // Keeps the pieces on the hammer, but lets vanilla discovery decide when they are known:
        // a piece only shows once every one of its materials has been discovered. Earlier builds forced
        // these names into the known set, so a saved entry is dropped again while a material is still unknown.
        [HarmonyPatch(typeof(PieceTable), nameof(PieceTable.UpdateAvailable))]
        private static class TableUpdate
        {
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
                        Piece piece = Listed(prefab.name) ? prefab.GetComponent<Piece>() : null;
                        if (piece != null && piece.m_resources != null && piece.m_resources.Length > 0
                            && knownRecipies.Contains(piece.m_name)
                            && !player.HaveRequirements(piece, Player.RequirementMode.IsKnown))
                        {
                            knownRecipies.Remove(piece.m_name);
                        }
                    }
                }
                catch (System.Exception ex)
                {
                    Debug.LogWarning("Valheim Classes could not list the arcane devices: " + ex);
                }
            }
        }
    }

    /// <summary>
    /// A placed Grounding Stone or Spire Astrolabe: what it says, who may use it, and its blue light.
    /// </summary>
    internal class ArcaneDevice : MonoBehaviour, Hoverable, Interactable
    {
        private const int StoneLevel = 15;
        private const int AstrolabeLevel = 20;

        private const string StoneRefusal = "An ancient arcane resonance hums within the copper veins - a vast, unfamiliar power beyond your grasp.";
        private const string AstrolabeRefusal = "A great and unknown power sleeps within, far beyond your reach.";

        private readonly List<Material> owned = new List<Material>();
        private Transform inner;
        private Transform outer;
        private Light glowLight;
        private float orbRadius;
        private float surge;
        private bool built;

        private bool Astrolabe
        {
            get { return name.StartsWith(ArcaneDevices.AstrolabePrefab); }
        }

        private int Variation
        {
            get
            {
                int at = Astrolabe ? ArcaneDevices.AstrolabePrefab.Length : ArcaneDevices.StonePrefab.Length;
                int number = name.Length > at ? name[at] - '0' : 1;
                return number >= 1 && number <= ArcaneGeometry.Variations ? number : 1;
            }
        }

        /// <summary>
        /// The name shown over the structure.
        /// </summary>
        /// <returns>The hover name.</returns>
        public string GetHoverName()
        {
            return Astrolabe ? "The Calling Orb" : "Grounding Stone";
        }

        /// <summary>
        /// No extra reach is added for using these structures.
        /// </summary>
        /// <returns>Zero.</returns>
        public float GetHoverOffset()
        {
            return 0f;
        }

        /// <summary>
        /// The name and use key shown while looking at the structure.
        /// </summary>
        /// <returns>The hover text.</returns>
        public string GetHoverText()
        {
            string use = Astrolabe ? "Touch the sphere" : "Ground yourself";
            if (Astrolabe)
            {
                long left = CallingOrbCooldown.Remaining(Player.m_localPlayer);
                if (left > 0)
                {
                    use += " (" + CallingOrbCooldown.Format(left) + ")";
                }
            }

            return Localization.instance.Localize(GetHoverName() + "\n[<color=yellow><b>$KEY_Use</b></color>] " + use);
        }

        /// <summary>
        /// Grounds a wizard at a stone, or draws a wizard into an astrolabe.
        /// </summary>
        /// <param name="user">Who pressed use.</param>
        /// <param name="hold">True while the key is being held.</param>
        /// <param name="alt">True for the alternate use key.</param>
        /// <returns>True when the press was taken.</returns>
        public bool Interact(Humanoid user, bool hold, bool alt)
        {
            Player player = user as Player;
            ZNetView view = GetComponent<ZNetView>();
            if (hold || player == null || player != Player.m_localPlayer || view == null || !view.IsValid())
            {
                return false;
            }

            bool astrolabe = Astrolabe;
            string cid = ClassSave.GetClassId(player);
            bool canRecallClass = cid == "wizard" || cid == "cleric" || cid == "druid" || cid == "shaman" || cid == "magician" || cid == "enchanter" || cid == "necromancer";
            bool allowed = astrolabe
                ? (cid == "wizard" && Progress.GetLevel(player) >= AstrolabeLevel)
                : ((canRecallClass && Progress.GetLevel(player) >= StoneLevel) || RecallItems.CarriesRecallItem(player));
            if (!allowed)
            {
                player.Message(MessageHud.MessageType.Center, astrolabe ? AstrolabeRefusal : StoneRefusal);
                ArcaneSounds.Play(ArcaneSounds.Refuse(), transform.position, 0.7f);
                return true;
            }

            if (astrolabe)
            {
                long left = CallingOrbCooldown.Remaining(player);
                if (left > 0)
                {
                    player.Message(MessageHud.MessageType.Center, "The Calling Orb is recharging (" + CallingOrbCooldown.Format(left) + " remaining).");
                    ArcaneSounds.Play(ArcaneSounds.Refuse(), transform.position, 0.7f);
                    return true;
                }

                Seek(player);
            }
            else
            {
                Grounding.Bind(player, transform.position, view);
                surge = 1f;
                ArcaneSounds.Play(ArcaneSounds.Bind(), transform.position, 0.8f);
                Burst();
                player.Message(MessageHud.MessageType.Center, "You are grounded to this Grounding Stone.");
            }

            return true;
        }

        /// <summary>
        /// Items cannot be used on these structures.
        /// </summary>
        /// <param name="user">Who held the item.</param>
        /// <param name="item">The item.</param>
        /// <returns>Always false.</returns>
        public bool UseItem(Humanoid user, ItemDrop.ItemData item)
        {
            return false;
        }

        private void Seek(Player player)
        {
            if (SpirePull.Busy || player.IsTeleporting())
            {
                return;
            }

            IReadOnlyList<SpireWorld.Entry> all = SpireWorld.All;
            if (all.Count == 0)
            {
                EffectVisuals.Say(player, "No Wizard Spires are known yet.");
                return;
            }

            int level = Progress.GetLevel(player);
            List<SpireWorld.Entry> open = new List<SpireWorld.Entry>();
            for (int i = 0; i < all.Count; i++)
            {
                if (level >= SpireMap.UnlockLevel(all[i].Biome) && !SpireMap.HasVisited(player, all[i].Position))
                {
                    open.Add(all[i]);
                }
            }

            if (open.Count == 0)
            {
                EffectVisuals.Say(player, "No undiscovered spires resonate within your reach.");
                return;
            }

            ArcaneGeometry.Design design = ArcaneGeometry.Astrolabe(Variation);
            SpirePull.Begin(player, transform.TransformPoint(design.Orb), design.OrbRadius, open[Random.Range(0, open.Count)]);
        }

        private void Start()
        {
            ZNetView view = GetComponent<ZNetView>();
            if (!Astrolabe && view != null && view.IsValid())
            {
                ArcaneTravel.AddAnchor(this);
                Grounding.EnsureId(view);
            }
        }

        private void Build(Material glow)
        {
            built = true;
            ArcaneGeometry.Design design = Astrolabe ? ArcaneGeometry.Astrolabe(Variation) : ArcaneGeometry.Grounding(Variation);
            Vector3 lamp = design.Glints.Count > 0 ? design.Glints[0] : design.Orb;
            for (int i = 0; i < design.Glints.Count; i++)
            {
                Sphere("glint", design.Glints[i], 0.07f, new Color(0.55f, 0.85f, 1f, 0.9f), glow);
            }

            if (design.OrbRadius > 0f)
            {
                lamp = design.Orb;
                orbRadius = design.OrbRadius;
                inner = Sphere("orb_inner", design.Orb, orbRadius * 1.7f, new Color(0.45f, 0.82f, 1f, 0.6f), glow);
                outer = Sphere("orb_shell", design.Orb, orbRadius * 2.2f, new Color(0.25f, 0.6f, 1f, 0.28f), glow);
            }

            GameObject lightObject = new GameObject("lamp");
            lightObject.transform.SetParent(transform, false);
            lightObject.transform.localPosition = lamp;
            glowLight = lightObject.AddComponent<Light>();
            glowLight.type = LightType.Point;
            glowLight.color = new Color(0.35f, 0.7f, 1f);
            glowLight.range = design.OrbRadius > 0f ? 10f : 4f;
            glowLight.shadows = LightShadows.None;
        }

        private Transform Sphere(string part, Vector3 at, float scale, Color color, Material glow)
        {
            GameObject go = new GameObject(part);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = at;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = WizardSpire.Orb();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            Material material = new Material(glow);
            material.color = color;
            owned.Add(material);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return go.transform;
        }

        // Rings of blue and copper light that widen and fade around a freshly bound stone.
        private void Burst()
        {
            Material glow = WizardSpire.Glow();
            if (glow == null)
            {
                return;
            }

            for (int i = 0; i < 3; i++)
            {
                GameObject go = new GameObject("vc_bind_ring");
                go.transform.position = transform.position + (Vector3.up * (0.15f + (i * 0.5f)));
                ArcaneRing ring = go.AddComponent<ArcaneRing>();
                ring.Color = i == 1 ? new Color(1f, 0.62f, 0.3f, 1f) : new Color(0.45f, 0.82f, 1f, 1f);
                ring.Glow = glow;
            }
        }

        private void Update()
        {
            if (!built)
            {
                Material glow = WizardSpire.Glow();
                if (glow != null)
                {
                    Build(glow);
                }

                return;
            }

            float pulse = 0.5f + (0.5f * Mathf.Sin(Time.time * 2.2f));
            if (!Astrolabe && Time.frameCount % 50 == 0)
            {
                // The owner gives the stone its lasting id once it has none.
                Grounding.EnsureId(GetComponent<ZNetView>());
            }

            surge = Mathf.MoveTowards(surge, 0f, Time.deltaTime * 0.7f);
            if (glowLight != null)
            {
                glowLight.intensity = (orbRadius > 0f ? 1f : 0.5f) + (0.5f * pulse) + (surge * 5f);
            }

            if (inner != null)
            {
                inner.localScale = Vector3.one * (orbRadius * (1.65f + (0.2f * pulse)));
                inner.Rotate(0f, 28f * Time.deltaTime, 12f * Time.deltaTime, Space.Self);
            }

            if (outer != null)
            {
                outer.localScale = Vector3.one * (orbRadius * (2.1f + (0.25f * (1f - pulse))));
            }
        }

        private void OnDestroy()
        {
            ArcaneTravel.RemoveAnchor(this);
            for (int i = 0; i < owned.Count; i++)
            {
                Destroy(owned[i]);
            }
        }
    }

    internal class ArcaneRing : MonoBehaviour
    {
        private const float Seconds = 0.9f;
        private const int Points = 40;

        internal Color Color;
        internal Material Glow;

        private LineRenderer line;
        private float born;

        private void Start()
        {
            born = Time.time;
            line = gameObject.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = true;
            line.sharedMaterial = Glow;
            line.positionCount = Points;
            line.shadowCastingMode = ShadowCastingMode.Off;
        }

        private void Update()
        {
            float t = (Time.time - born) / Seconds;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }

            float radius = Mathf.Lerp(0.5f, 1.8f, t);
            for (int i = 0; i < Points; i++)
            {
                float a = i * Mathf.PI * 2f / Points;
                line.SetPosition(i, new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }

            Color faded = Color;
            faded.a = 1f - t;
            line.startColor = faded;
            line.endColor = faded;
            line.startWidth = Mathf.Lerp(0.14f, 0.02f, t);
            line.endWidth = line.startWidth;
        }
    }

    /// <summary>
    /// The Calling Orb's per-player 60 minute cooldown, kept as a UTC Unix expiry in the character save so relogging does not clear it.
    /// </summary>
    internal static class CallingOrbCooldown
    {
        private static Player heldOwner;
        private static bool held;
        private static long heldLeft;

        internal static long RawRemaining(Player player)
        {
            if (player == null)
            {
                return 0L;
            }

            string raw = ValheimClasses.State.SaveSync.Read(player, Key);
            long expiry;
            if (string.IsNullOrEmpty(raw) || !long.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out expiry))
            {
                return 0L;
            }

            long left = expiry - Now();
            return left <= 0L ? 0L : (left > Seconds ? Seconds : left);
        }

        internal static void HoldWhileDowned(Player player, long left)
        {
            heldOwner = player;
            held = left > 0L;
            heldLeft = left;
        }

        internal static void ResumeAfterDowned(Player player, long left)
        {
            if (player != null && left > 0L)
            {
                ValheimClasses.State.SaveSync.Write(player, Key, (Now() + left).ToString(System.Globalization.CultureInfo.InvariantCulture));
            }

            ForgetDowned();
        }

        internal static void ForgetDowned()
        {
            heldOwner = null;
            held = false;
            heldLeft = 0L;
        }

        private const string Key = "ValheimClasses.CallingOrbReady";
        private const long Seconds = 3600L;

        /// <summary>
        /// Seconds left on this player's Calling Orb cooldown.
        /// </summary>
        /// <param name="player">The player to check.</param>
        /// <returns>Seconds remaining, or zero when the orb is ready.</returns>
        internal static long Remaining(Player player)
        {
            if (player == null || ClassSave.GetClassId(player) != "wizard" || Progress.GetLevel(player) < 20)
            {
                return 0L;
            }

            if (held && heldOwner == player)
            {
                return heldLeft;
            }

            string raw = SaveSync.Read(player, Key);
            long expiry;
            if (string.IsNullOrEmpty(raw) || !long.TryParse(raw, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out expiry))
            {
                return 0L;
            }

            long left = expiry - Now();
            if (left <= 0L)
            {
                return 0L;
            }

            // A clock set backwards cannot hold the orb longer than one full cooldown.
            return left > Seconds ? Seconds : left;
        }

        /// <summary>
        /// Starts the 60 minute cooldown after the orb has carried this player to a spire.
        /// </summary>
        /// <param name="player">The wizard who was sent to a spire.</param>
        internal static void Start(Player player)
        {
            if (player == null)
            {
                return;
            }

            SaveSync.Write(player, Key, (Now() + Seconds).ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// A short remaining-time label such as "42m 15s" or "15s".
        /// </summary>
        /// <param name="seconds">Seconds remaining.</param>
        /// <returns>The label.</returns>
        internal static string Format(long seconds)
        {
            long minutes = seconds / 60L;
            long rest = seconds % 60L;
            if (minutes <= 0L)
            {
                return rest + "s";
            }

            return minutes + "m " + rest + "s";
        }

        private static long Now()
        {
            return System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }
    }
}