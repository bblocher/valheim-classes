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
        private enum TrackKind
        {
            Wildlife = 0,
            Hostile = 1,
            Starred = 2,
            Boss = 3
        }

        private const float PinRefreshSeconds = 0.5f;
        private static readonly Color[] KindColors = new Color[]
        {
            new Color(0.28f, 0.88f, 0.36f, 1f), // Wildlife / Passive / Tamed
            new Color(1f, 0.72f, 0.2f, 1f),     // Hostile
            new Color(1f, 0.24f, 0.2f, 1f),     // Starred (1-star / 2-star+)
            new Color(0.76f, 0.34f, 1f, 1f)     // Boss
        };

        private static readonly string[] KindLabels = new string[]
        {
            "Wildlife",
            "Hostile",
            "Starred",
            "Boss"
        };

        private static GameObject demister;
        private static long demisterOwner;
        private static bool demisterFailed;
        private static float pinWait = PinRefreshSeconds;
        private static Minimap pinMap;
        private static readonly Sprite[] pinDotSprites = new Sprite[4];
        private static readonly Sprite[] legendDotSprites = new Sprite[4];
        private static readonly List<Minimap.PinData> pins = new List<Minimap.PinData>();
        private static GameObject legendRoot;
        private static Minimap legendMap;

        /// <summary>
        /// Keeps the local player's mist sight and creature pings in step with their skills.
        /// </summary>
        /// <param name="player">The local player. Other clients draw their own.</param>
        public static void Tick(Player player)
        {
            if (player == null)
            {
                ClearDemister();
                ClearPins();
                UpdateLegend(false);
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

            pinWait += Time.deltaTime;
            float range = SkillMath.Stat(player, "ping");
            if (range <= 0f)
            {
                ClearPins();
                UpdateLegend(false);
                return;
            }

            UpdateLegend(true);
            if (pinWait < PinRefreshSeconds)
            {
                return;
            }

            pinWait = 0f;
            RefreshPins(player, range);
        }

        private static bool SeesMist(Player player)
        {
            if (SkillMath.Stat(player, "mist") >= 1f)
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
            Minimap map = Minimap.instance;
            if (map == null)
            {
                return;
            }

            pinMap = map;
            List<Character> near = new List<Character>();
            Character.GetCharactersInRange(player.transform.position, range, near);
            for (int i = 0; i < near.Count; i++)
            {
                Character creature = near[i];
                if (creature == null || creature.IsDead() || creature is Player || creature.GetComponent<PetMark>() != null)
                {
                    continue;
                }

                TrackKind kind = Classify(creature);
                Sprite dot = PinDotSprite(kind);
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
            }
        }

        private static TrackKind Classify(Character creature)
        {
            Character.Faction faction = creature.GetFaction();
            if (creature.IsBoss() || faction == Character.Faction.Boss)
            {
                return TrackKind.Boss;
            }

            if (creature.IsTamed()
                || faction == Character.Faction.AnimalsVeg
                || faction == Character.Faction.Dverger
                || faction == Character.Faction.Players
                || faction == Character.Faction.PlayerSpawned
                || faction == Character.Faction.TrainingDummy)
            {
                return TrackKind.Wildlife;
            }

            if (creature.GetLevel() > 1)
            {
                return TrackKind.Starred;
            }

            return TrackKind.Hostile;
        }

        private static Sprite PinDotSprite(TrackKind kind)
        {
            int idx = (int)kind;
            if (pinDotSprites[idx] != null)
            {
                return pinDotSprites[idx];
            }

            // Half-size dot inside a 32x32 canvas so Minimap.UpdatePins draws it at half diameter on both small and large maps.
            pinDotSprites[idx] = BuildDotSprite(32, 0.24f, 0.17f, KindColors[idx]);
            return pinDotSprites[idx];
        }

        private static Sprite LegendDotSprite(TrackKind kind)
        {
            int idx = (int)kind;
            if (legendDotSprites[idx] != null)
            {
                return legendDotSprites[idx];
            }

            legendDotSprites[idx] = BuildDotSprite(16, 0.46f, 0.34f, KindColors[idx]);
            return legendDotSprites[idx];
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
                return;
            }

            if (legendRoot == null || legendMap != map)
            {
                if (legendRoot != null)
                {
                    Object.Destroy(legendRoot);
                    legendRoot = null;
                }

                if (!show)
                {
                    return;
                }

                legendMap = map;
                legendRoot = BuildLegend(map.m_largeRoot.transform);
            }

            if (legendRoot != null)
            {
                bool active = show && map.m_mode == Minimap.MapMode.Large;
                if (legendRoot.activeSelf != active)
                {
                    legendRoot.SetActive(active);
                }
            }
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
            rt.sizeDelta = new Vector2(400f, 30f);

            Image bg = root.AddComponent<Image>();
            bg.color = new Color(0.06f, 0.06f, 0.08f, 0.8f);
            bg.raycastTarget = false;

            Outline border = root.AddComponent<Outline>();
            border.effectColor = new Color(0.58f, 0.5f, 0.36f, 0.7f);
            border.effectDistance = new Vector2(1f, -1f);

            Font font = GUIManager.Instance != null
                ? (GUIManager.Instance.AveriaSerifBold ?? GUIManager.Instance.AveriaSerif ?? Resources.GetBuiltinResource<Font>("Arial.ttf"))
                : Resources.GetBuiltinResource<Font>("Arial.ttf");

            float slotWidth = 96f;
            float startX = -144f;
            for (int i = 0; i < KindLabels.Length; i++)
            {
                float x = startX + (i * slotWidth);
                GameObject dotGo = new GameObject("Dot_" + KindLabels[i], typeof(RectTransform));
                dotGo.transform.SetParent(root.transform, false);
                RectTransform dotRt = dotGo.GetComponent<RectTransform>();
                dotRt.anchorMin = new Vector2(0.5f, 0.5f);
                dotRt.anchorMax = dotRt.anchorMin;
                dotRt.pivot = new Vector2(0.5f, 0.5f);
                dotRt.anchoredPosition = new Vector2(x - 28f, 0f);
                dotRt.sizeDelta = new Vector2(12f, 12f);

                Image dotImg = dotGo.AddComponent<Image>();
                dotImg.sprite = LegendDotSprite((TrackKind)i);
                dotImg.raycastTarget = false;

                GameObject labelGo = new GameObject("Label_" + KindLabels[i], typeof(RectTransform));
                labelGo.transform.SetParent(root.transform, false);
                RectTransform labelRt = labelGo.GetComponent<RectTransform>();
                labelRt.anchorMin = new Vector2(0.5f, 0.5f);
                labelRt.anchorMax = labelRt.anchorMin;
                labelRt.pivot = new Vector2(0f, 0.5f);
                labelRt.anchoredPosition = new Vector2(x - 18f, 0f);
                labelRt.sizeDelta = new Vector2(72f, 24f);

                Text text = labelGo.AddComponent<Text>();
                text.font = font;
                text.fontSize = 13;
                text.color = new Color(0.95f, 0.92f, 0.85f, 1f);
                text.alignment = TextAnchor.MiddleLeft;
                text.text = KindLabels[i];
                text.raycastTarget = false;

                Shadow shadow = labelGo.AddComponent<Shadow>();
                shadow.effectColor = new Color(0f, 0f, 0f, 0.85f);
                shadow.effectDistance = new Vector2(1f, -1f);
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
