using System.Collections.Generic;
using Jotunn.Managers;
using Splatform;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Catalog;
using ValheimClasses.State;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Local mist sight and short-lived creature pings. Nothing is written onto the saved map.
    /// </summary>
    public static class Sense
    {
        private const float PinRefreshSeconds = 0.5f;

        // Bright, high-contrast colors for creature types. Dark or muddy colors are left out so dots read on the map.
        private static readonly Color[] TypePalette = new Color[]
        {
            new Color(0.30f, 0.90f, 0.38f, 1f), // green
            new Color(1.00f, 0.78f, 0.18f, 1f), // amber
            new Color(0.30f, 0.72f, 1.00f, 1f), // sky blue
            new Color(1.00f, 0.36f, 0.30f, 1f), // red
            new Color(0.80f, 0.45f, 1.00f, 1f), // violet
            new Color(0.20f, 0.92f, 0.86f, 1f), // teal
            new Color(1.00f, 0.56f, 0.16f, 1f), // orange
            new Color(1.00f, 0.50f, 0.78f, 1f), // pink
            new Color(0.74f, 0.96f, 0.26f, 1f), // lime
            new Color(0.58f, 0.64f, 1.00f, 1f), // periwinkle
            new Color(1.00f, 0.92f, 0.50f, 1f), // pale yellow
            new Color(0.42f, 1.00f, 0.72f, 1f), // mint
            new Color(1.00f, 0.30f, 0.60f, 1f), // magenta
            new Color(0.62f, 0.88f, 1.00f, 1f), // light blue
            new Color(0.98f, 0.68f, 0.44f, 1f), // peach
            new Color(0.86f, 0.80f, 1.00f, 1f)  // lavender
        };

        private static GameObject demister;
        private static long demisterOwner;
        private static bool demisterFailed;
        private static float pinWait = PinRefreshSeconds;
        private static Minimap pinMap;
        private static readonly Dictionary<int, Sprite> pinDotSprites = new Dictionary<int, Sprite>();
        private static readonly Dictionary<int, Sprite> legendDotSprites = new Dictionary<int, Sprite>();
        private static readonly List<Minimap.PinData> pins = new List<Minimap.PinData>();
        private static readonly List<string> trackedTypes = new List<string>();
        private static readonly Dictionary<string, int> typeColors = new Dictionary<string, int>();
        private static GameObject legendRoot;
        private static Minimap legendMap;
        private static string legendSignature;
        private static float trackingXpWait;

        /// <summary>
        /// Keeps the local player's mist sight and creature pings in step with their skills.
        /// </summary>
        /// <param name="player">The local player. Other clients draw their own.</param>
        public static void Tick(Player player)
        {
            if (player == null)
            {
                ClearDemister();
                StopTracking();
                return;
            }

            if (SeesMist(player))
            {
                EnsureDemister(player);
            }
            else
            {
                ClearDemister();
            }

            // Mobs only show on the maps while the Track active is running.
            if (!Statuses.Has(player, SkillCast.TrackStatus) || player.IsDead())
            {
                StopTracking();
                return;
            }

            TrainTracking(player);

            pinWait += Time.deltaTime;
            if (pinWait < PinRefreshSeconds)
            {
                UpdateLegend(trackedTypes.Count > 0);
                return;
            }

            pinWait = 0f;
            RefreshPins(player, TrackingSkill.Range(player));
            UpdateLegend(trackedTypes.Count > 0);
        }

        private static void StopTracking()
        {
            trackingXpWait = 0f;
            if (pins.Count > 0)
            {
                ClearPins();
            }

            trackedTypes.Clear();
            typeColors.Clear();
            UpdateLegend(false);
        }

        private static void TrainTracking(Player player)
        {
            trackingXpWait += Time.deltaTime;
            while (trackingXpWait >= TrackingSkill.ExperienceInterval)
            {
                trackingXpWait -= TrackingSkill.ExperienceInterval;
                TrackingSkill.GrantTick(player);
            }
        }

        private static bool KnowsTrack(Player player)
        {
            return SkillMath.Best(player, "track") != null;
        }

        private static bool SeesMist(Player player)
        {
            // Track's mist sight stays on once Track is learned, as it was while Track was a passive.
            if (SkillMath.Stat(player, "mist") >= 1f || KnowsTrack(player))
            {
                return true;
            }

            if (GameRefs.Players == null)
            {
                return false;
            }

            for (int i = 0; i < GameRefs.Players.Count; i++)
            {
                Player bard = GameRefs.Players[i];
                if (bard == null || Vector3.Distance(bard.transform.position, player.transform.position) > 20f)
                {
                    continue;
                }

                if (SkillCast.AnySong(bard, "mist"))
                {
                    return true;
                }
            }

            return false;
        }

        private static void EnsureDemister(Player player)
        {
            long owner = player.GetPlayerID();
            if (demister != null && demisterOwner == owner)
            {
                return;
            }

            // Stripping the wisp's net view can destroy the object. Do not spawn that prefab again.
            if (demister == null && demisterOwner == owner)
            {
                demisterFailed = true;
            }

            if (demisterFailed)
            {
                if (demister == null || demisterOwner != owner)
                {
                    if (demister != null)
                    {
                        Object.Destroy(demister);
                    }

                    demisterOwner = owner;
                    AttachLight(player);
                }

                return;
            }

            ClearDemister();
            demisterOwner = owner;
            GameObject prefab = FindDemister();
            if (prefab != null)
            {
                try
                {
                    demister = Object.Instantiate(prefab, player.transform);
                    demister.transform.localPosition = Vector3.up * 0.6f;
                    ZNetView view = demister.GetComponent<ZNetView>();
                    if (view != null)
                    {
                        Object.Destroy(view);
                    }

                    ZSyncTransform sync = demister.GetComponent<ZSyncTransform>();
                    if (sync != null)
                    {
                        Object.Destroy(sync);
                    }

                    return;
                }
                catch (System.Exception)
                {
                    demisterFailed = true;
                    if (demister != null)
                    {
                        Object.Destroy(demister);
                        demister = null;
                    }
                }
            }

            AttachLight(player);
        }

        private static void AttachLight(Player player)
        {
            demister = new GameObject("vc-demister");
            demister.transform.SetParent(player.transform, false);
            demister.transform.localPosition = Vector3.up * 1.2f;
            Light light = demister.AddComponent<Light>();
            light.color = new Color(0.75f, 0.88f, 1f);
            light.range = 24f;
            light.intensity = 1.6f;
            light.shadows = LightShadows.None;
        }

        private static GameObject FindDemister()
        {
            if (ZNetScene.instance == null)
            {
                return null;
            }

            string[] names = { "demister", "Demister", "piece_demister" };
            for (int i = 0; i < names.Length; i++)
            {
                GameObject prefab = ZNetScene.instance.GetPrefab(names[i]);
                if (prefab != null)
                {
                    return prefab;
                }
            }

            return null;
        }

        private static void ClearDemister()
        {
            if (demister != null)
            {
                Object.Destroy(demister);
                demister = null;
            }

            demisterOwner = 0;
        }

        private static void RefreshPins(Player player, float range)
        {
            ClearPins();
            trackedTypes.Clear();
            Minimap map = Minimap.instance;
            if (map == null)
            {
                return;
            }

            pinMap = map;
            List<Character> near = new List<Character>();
            List<string> kinds = new List<string>();
            Character.GetCharactersInRange(player.transform.position, range, near);
            for (int i = 0; i < near.Count; i++)
            {
                Character creature = near[i];
                if (!IsWildAnimal(creature))
                {
                    continue;
                }

                kinds.Add(CreatureType(creature));
            }

            AssignColors(kinds);
            int drawn = 0;
            for (int i = 0; i < near.Count; i++)
            {
                Character creature = near[i];
                if (!IsWildAnimal(creature))
                {
                    continue;
                }

                string kind = kinds[drawn];
                drawn++;
                Sprite dot = PinDotSprite(typeColors[kind]);
                Minimap.PinData pin = map.AddPin(creature.transform.position, Minimap.PinType.Ping, string.Empty, false, false, 0L, default(PlatformUserID));
                if (pin != null)
                {
                    if (dot != null)
                    {
                        pin.m_icon = dot;
                    }

                    pin.m_animate = false;
                    pin.m_doubleSize = false;
                    pins.Add(pin);
                }

                if (!trackedTypes.Contains(kind))
                {
                    trackedTypes.Add(kind);
                }
            }

            trackedTypes.Sort(System.StringComparer.OrdinalIgnoreCase);
        }

        // Wild animals whose faction is not AnimalsVeg. Valheim puts most animals in monster factions
        // (Boar, Neck, and Deer are ForestMonsters, Wolf is MountainMonsters, Lox is PlainsMonsters, and so on),
        // so the faction alone cannot tell animals apart from monsters.
        private static readonly HashSet<string> WildAnimalPrefabs = new HashSet<string>(System.StringComparer.Ordinal)
        {
            "Deer", "Deer_White",
            "Boar", "Boar_piggy",
            "Neck",
            "Hen", "Chicken",
            "Bjorn", "Bjorn_sleeping",
            "Leech", "Leech_cave",
            "Bat", "Bat_Swamp",
            "Wolf", "Wolf_cub",
            "Serpent",
            "Lox", "Lox_Calf",
            "Hare",
            "Asksvin", "Asksvin_hatchling",
            "Moose", "Moose_calf",
            "Seal", "Seal_Pup"
        };

        /// <summary>
        /// True when Track should show this creature: a living wild animal that is not a player, boss, tamed creature, or summoned pet.
        /// </summary>
        /// <param name="creature">The creature found in tracking range. Null is not a wild animal.</param>
        /// <returns>True when the creature is a wild animal Track should mark on the map.</returns>
        private static bool IsWildAnimal(Character creature)
        {
            if (creature == null || creature.IsDead() || creature is Player || creature.IsPlayer()
                || creature.IsBoss() || creature.IsTamed())
            {
                return false;
            }

            if (creature.GetComponent<PetMark>() != null || creature.GetComponentInParent<PetMark>() != null)
            {
                return false;
            }

            Character.Faction faction = creature.GetFaction();
            if (faction == Character.Faction.Players || faction == Character.Faction.PlayerSpawned)
            {
                return false;
            }

            if (faction == Character.Faction.AnimalsVeg)
            {
                return true;
            }

            string prefab = Utils.GetPrefabName(creature.gameObject);
            return WildAnimalPrefabs.Contains(prefab);
        }

        private static string CreatureType(Character creature)
        {
            string raw = creature.m_name;
            if (string.IsNullOrEmpty(raw))
            {
                return "Creature";
            }

            string name = Localization.instance != null ? Localization.instance.Localize(raw) : raw;
            name = (name ?? string.Empty).Trim();
            return name.Length == 0 ? "Creature" : name;
        }

        /// <summary>
        /// Gives each creature type a palette color from its name, so a type keeps its color between refreshes.
        /// When two types in range would share a color, the later name in alphabetical order moves to the next free color.
        /// </summary>
        /// <param name="kinds">Creature type name of each tracked creature.</param>
        private static void AssignColors(List<string> kinds)
        {
            List<string> distinct = new List<string>();
            for (int i = 0; i < kinds.Count; i++)
            {
                if (!distinct.Contains(kinds[i]))
                {
                    distinct.Add(kinds[i]);
                }
            }

            distinct.Sort(System.StringComparer.OrdinalIgnoreCase);
            typeColors.Clear();
            bool[] used = new bool[TypePalette.Length];
            int taken = 0;
            for (int i = 0; i < distinct.Count; i++)
            {
                int slot = StableHash(distinct[i]) % TypePalette.Length;
                if (taken < TypePalette.Length)
                {
                    while (used[slot])
                    {
                        slot = (slot + 1) % TypePalette.Length;
                    }

                    used[slot] = true;
                    taken++;
                }

                typeColors[distinct[i]] = slot;
            }
        }

        private static int StableHash(string text)
        {
            unchecked
            {
                uint hash = 2166136261u;
                string lower = text.ToLowerInvariant();
                for (int i = 0; i < lower.Length; i++)
                {
                    hash ^= lower[i];
                    hash *= 16777619u;
                }

                return (int)(hash & 0x7fffffffu);
            }
        }

        private static Sprite PinDotSprite(int slot)
        {
            Sprite sprite;
            if (pinDotSprites.TryGetValue(slot, out sprite) && sprite != null)
            {
                return sprite;
            }

            // Half-size dot inside a 32x32 canvas so Minimap.UpdatePins draws it at half diameter on both small and large maps.
            sprite = BuildDotSprite(32, 0.24f, 0.17f, TypePalette[slot]);
            pinDotSprites[slot] = sprite;
            return sprite;
        }

        private static Sprite LegendDotSprite(int slot)
        {
            Sprite sprite;
            if (legendDotSprites.TryGetValue(slot, out sprite) && sprite != null)
            {
                return sprite;
            }

            sprite = BuildDotSprite(16, 0.46f, 0.34f, TypePalette[slot]);
            legendDotSprites[slot] = sprite;
            return sprite;
        }

        private static Sprite BuildDotSprite(int size, float outerShare, float innerShare, Color fill)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Bilinear;
            float center = (size - 1) * 0.5f;
            float outer = size * outerShare;
            float inner = size * innerShare;
            Color rim = new Color(0.08f, 0.06f, 0.05f, 0.95f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - center;
                    float dy = y - center;
                    float dist = Mathf.Sqrt((dx * dx) + (dy * dy));
                    if (dist <= inner)
                    {
                        tex.SetPixel(x, y, fill);
                    }
                    else if (dist <= outer)
                    {
                        tex.SetPixel(x, y, rim);
                    }
                    else if (dist <= outer + 1f)
                    {
                        float alpha = rim.a * Mathf.Clamp01(outer + 1f - dist);
                        tex.SetPixel(x, y, new Color(rim.r, rim.g, rim.b, alpha));
                    }
                    else
                    {
                        tex.SetPixel(x, y, Color.clear);
                    }
                }
            }

            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static void UpdateLegend(bool show)
        {
            Minimap map = Minimap.instance;
            if (map == null || map.m_largeRoot == null)
            {
                legendRoot = null;
                legendMap = null;
                legendSignature = null;
                return;
            }

            if (legendRoot != null && legendMap != map)
            {
                Object.Destroy(legendRoot);
                legendRoot = null;
                legendSignature = null;
            }

            bool active = show && trackedTypes.Count > 0 && map.m_mode == Minimap.MapMode.Large;
            if (!active)
            {
                if (legendRoot != null && legendRoot.activeSelf)
                {
                    legendRoot.SetActive(false);
                }

                return;
            }

            string signature = LegendSignature();
            if (legendRoot == null || legendSignature != signature)
            {
                if (legendRoot != null)
                {
                    Object.Destroy(legendRoot);
                }

                legendMap = map;
                legendRoot = BuildLegend(map.m_largeRoot.transform);
                legendSignature = signature;
            }

            if (legendRoot != null && !legendRoot.activeSelf)
            {
                legendRoot.SetActive(true);
            }
        }

        private static string LegendSignature()
        {
            System.Text.StringBuilder sb = new System.Text.StringBuilder();
            for (int i = 0; i < trackedTypes.Count; i++)
            {
                int slot;
                typeColors.TryGetValue(trackedTypes[i], out slot);
                sb.Append(trackedTypes[i]).Append('=').Append(slot).Append('|');
            }

            return sb.ToString();
        }

        private static GameObject BuildLegend(Transform parent)
        {
            GameObject root = new GameObject("ValheimClassesTrackKey", typeof(RectTransform));
            root.transform.SetParent(parent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0f);
            rt.anchorMax = new Vector2(0.5f, 0f);
            rt.pivot = new Vector2(0.5f, 0f);
            rt.anchoredPosition = new Vector2(0f, 18f);

            Image bg = root.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.06f, 0.08f, 0.8f);
            bg.raycastTarget = false;

            Outline border = root.AddComponent<Outline>();
            border.effectColor = new Color(0.58f, 0.5f, 0.36f, 0.7f);
            border.effectDistance = new Vector2(1f, -1f);

            Font font = GUIManager.Instance != null
                ? (GUIManager.Instance.AveriaSerifBold ?? GUIManager.Instance.AveriaSerif ?? Resources.GetBuiltinResource<Font>("Arial.ttf"))
                : Resources.GetBuiltinResource<Font>("Arial.ttf");

            // Lay entries out left to right and wrap onto new rows so the key never runs off the screen.
            RectTransform parentRt = parent as RectTransform;
            float parentWidth = parentRt != null ? parentRt.rect.width : 0f;
            float maxWidth = parentWidth > 300f ? Mathf.Min(parentWidth - 120f, 1100f) : 760f;
            const float padX = 12f;
            const float padY = 5f;
            const float rowHeight = 22f;
            const float dotSize = 12f;
            const float dotGap = 6f;
            const float itemGap = 18f;

            List<Text> labels = new List<Text>();
            List<RectTransform> dots = new List<RectTransform>();
            List<float> widths = new List<float>();
            for (int i = 0; i < trackedTypes.Count; i++)
            {
                string kind = trackedTypes[i];
                int slot;
                if (!typeColors.TryGetValue(kind, out slot))
                {
                    slot = 0;
                }

                GameObject dotGo = new GameObject("Dot_" + kind, typeof(RectTransform));
                dotGo.transform.SetParent(root.transform, false);
                RectTransform dotRt = dotGo.GetComponent<RectTransform>();
                dotRt.anchorMin = new Vector2(0f, 1f);
                dotRt.anchorMax = dotRt.anchorMin;
                dotRt.pivot = new Vector2(0f, 0.5f);
                dotRt.sizeDelta = new Vector2(dotSize, dotSize);
                Image dotImg = dotGo.AddComponent<Image>();
                dotImg.sprite = LegendDotSprite(slot);
                dotImg.raycastTarget = false;

                GameObject labelGo = new GameObject("Label_" + kind, typeof(RectTransform));
                labelGo.transform.SetParent(root.transform, false);
                RectTransform labelRt = labelGo.GetComponent<RectTransform>();
                labelRt.anchorMin = new Vector2(0f, 1f);
                labelRt.anchorMax = labelRt.anchorMin;
                labelRt.pivot = new Vector2(0f, 0.5f);
                labelRt.sizeDelta = new Vector2(200f, rowHeight);

                Text text = labelGo.AddComponent<Text>();
                text.font = font;
                text.fontSize = 13;
                text.color = new Color(0.95f, 0.92f, 0.85f, 1f);
                text.alignment = TextAnchor.MiddleLeft;
                text.horizontalOverflow = HorizontalWrapMode.Overflow;
                text.verticalOverflow = VerticalWrapMode.Overflow;
                text.text = kind;
                text.raycastTarget = false;

                Shadow shadow = labelGo.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                shadow.effectDistance = new Vector2(1f, -1f);

                float labelWidth = Mathf.Max(text.preferredWidth, 10f);
                labelRt.sizeDelta = new Vector2(labelWidth + 2f, rowHeight);
                dots.Add(dotRt);
                labels.Add(text);
                widths.Add(dotSize + dotGap + labelWidth);
            }

            // Break into rows.
            List<int> rowStart = new List<int>();
            List<float> rowWidth = new List<float>();
            float usable = maxWidth - (padX * 2f);
            int start = 0;
            float current = 0f;
            for (int i = 0; i < widths.Count; i++)
            {
                float add = widths[i] + (i > start ? itemGap : 0f);
                if (i > start && current + add > usable)
                {
                    rowStart.Add(start);
                    rowWidth.Add(current);
                    start = i;
                    current = widths[i];
                }
                else
                {
                    current += add;
                }
            }

            rowStart.Add(start);
            rowWidth.Add(current);

            float widest = 0f;
            for (int r = 0; r < rowWidth.Count; r++)
            {
                widest = Mathf.Max(widest, rowWidth[r]);
            }

            float boxWidth = Mathf.Min(maxWidth, widest + (padX * 2f));
            float boxHeight = (rowStart.Count * rowHeight) + (padY * 2f);
            rt.sizeDelta = new Vector2(boxWidth, boxHeight);

            for (int r = 0; r < rowStart.Count; r++)
            {
                int from = rowStart[r];
                int to = r + 1 < rowStart.Count ? rowStart[r + 1] : widths.Count;
                float x = (boxWidth - rowWidth[r]) * 0.5f;
                float y = -(padY + (r * rowHeight) + (rowHeight * 0.5f));
                for (int i = from; i < to; i++)
                {
                    dots[i].anchoredPosition = new Vector2(x, y);
                    RectTransform labelRt = labels[i].rectTransform;
                    labelRt.anchoredPosition = new Vector2(x + dotSize + dotGap, y);
                    x += widths[i] + itemGap;
                }
            }

            return root;
        }

        private static void ClearPins()
        {
            Minimap map = Minimap.instance;
            if (map != null && (pinMap == null || pinMap == map))
            {
                for (int i = 0; i < pins.Count; i++)
                {
                    if (pins[i] != null)
                    {
                        map.RemovePin(pins[i]);
                    }
                }
            }

            pins.Clear();
            pinMap = null;
        }
    }
}
