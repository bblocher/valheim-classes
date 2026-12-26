using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Catalog;
using ValheimClasses.State;
using ValheimClasses.UI;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Pins the unlocked world spires on a wizard's map and lets Spire Portal pick one by clicking it.
    /// </summary>
    internal static class SpireMap
    {
        private const float ClickRadius = 32f;
        private const float RefreshSeconds = 0.5f;

        private sealed class Pin
        {
            public Minimap.PinData Data;
            public Vector3 Position;
        }

        private static readonly List<Pin> pins = new List<Pin>();
        private static Minimap owner;
        private static int shownVersion = -1;
        private static int shownLevel = -1;
        private static bool stale;
        private static float nextRefresh;
        private static SkillDef picking;
        private static int pickedFrame = -1;
        private static GameObject prompt;

        /// <summary>
        /// The class level a wizard needs before a biome's spires show.
        /// </summary>
        /// <param name="biome">The biome the spire stands in.</param>
        /// <returns>The unlocking level.</returns>
        private static int UnlockLevel(Heightmap.Biome biome)
        {
            switch (biome)
            {
                case Heightmap.Biome.Mountain:
                    return 30;
                case Heightmap.Biome.Plains:
                    return 40;
                case Heightmap.Biome.Mistlands:
                    return 50;
                case Heightmap.Biome.AshLands:
                    return 60;
                default:
                    return 20;
            }
        }

        private static string Label(Heightmap.Biome biome)
        {
            switch (biome)
            {
                case Heightmap.Biome.BlackForest:
                    return "Black Forest Spire";
                case Heightmap.Biome.AshLands:
                    return "Ashlands Spire";
                default:
                    return biome + " Spire";
            }
        }

        /// <summary>
        /// Keeps the pins matched to the class, level, and spire list, and drops a pick that no longer applies. Call once a frame.
        /// </summary>
        internal static void Tick()
        {
            Minimap map = Minimap.instance;
            if (map != owner || map == null)
            {
                pins.Clear();
                picking = null;
                owner = map;
                shownVersion = -1;
                if (map == null)
                {
                    return;
                }
            }

            if (Time.time < nextRefresh)
            {
                return;
            }

            nextRefresh = Time.time + RefreshSeconds;
            Refresh();
            Player player = Player.m_localPlayer;
            if (picking != null && (player == null || player.IsDead() || ClassSave.GetClassId(player) != "wizard"))
            {
                StopPicking(true);
            }
        }

        private static void Refresh()
        {
            Player player = Player.m_localPlayer;
            int level = player != null && ClassSave.GetClassId(player) == "wizard" ? Progress.GetLevel(player) : 0;
            int tier = level < 20 ? 0 : Mathf.Min(level / 10, 6);
            if (!stale && tier == shownLevel && SpireWorld.Version == shownVersion)
            {
                return;
            }

            stale = false;
            shownLevel = tier;
            shownVersion = SpireWorld.Version;
            for (int i = 0; i < pins.Count; i++)
            {
                owner.RemovePin(pins[i].Data);
            }

            pins.Clear();
            if (level < 20)
            {
                return;
            }

            Sprite icon = null;
            SkillDef skill = SkillCatalog.Find("wizard.20.spire_portal");
            if (skill != null)
            {
                icon = SkillIcons.StatusSprite(skill);
            }

            IReadOnlyList<SpireWorld.Entry> all = SpireWorld.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (level < UnlockLevel(all[i].Biome))
                {
                    continue;
                }

                // Not saved, so the pins never pile up in the character's map data.
                Minimap.PinData data = owner.AddPin(all[i].Position, Minimap.PinType.Icon4, Label(all[i].Biome), false, false);
                if (icon != null)
                {
                    data.m_icon = icon;
                }

                pins.Add(new Pin { Data = data, Position = all[i].Position });
            }
        }

        /// <summary>
        /// True while the map is open waiting for a spire to be clicked.
        /// </summary>
        internal static bool Picking
        {
            get { return picking != null; }
        }

        /// <summary>
        /// Opens the large map so the player can click a spire.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="skill">The Spire Portal row being cast.</param>
        internal static void BeginPick(Player player, SkillDef skill)
        {
            Minimap map = Minimap.instance;
            if (map == null || player != Player.m_localPlayer)
            {
                return;
            }

            if (Game.m_noMap)
            {
                EffectVisuals.Say(player, "This world has no map to pick a spire from.");
                return;
            }

            owner = map;
            stale = true;
            Refresh();
            if (pins.Count == 0)
            {
                EffectVisuals.Say(player, "No Wizard Spires are known yet.");
                return;
            }

            map.SetMapMode(Minimap.MapMode.Large);
            picking = skill;
            ShowPrompt(map);
        }

        /// <summary>
        /// Leaves spire picking without casting.
        /// </summary>
        /// <param name="closeMap">True to close the large map as well.</param>
        internal static void StopPicking(bool closeMap)
        {
            picking = null;
            if (prompt != null)
            {
                Object.Destroy(prompt);
                prompt = null;
            }

            if (closeMap && Minimap.instance != null)
            {
                Minimap.instance.SetMapMode(Minimap.MapMode.Small);
            }
        }

        private static void ShowPrompt(Minimap map)
        {
            if (prompt != null)
            {
                Object.Destroy(prompt);
            }

            prompt = new GameObject("vc-spire-prompt", typeof(RectTransform));
            prompt.transform.SetParent(map.m_largeRoot.transform, false);
            RectTransform rect = prompt.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -70f);
            rect.sizeDelta = new Vector2(1000f, 40f);
            Text text = prompt.AddComponent<Text>();
            text.font = GUIManager.Instance.AveriaSerifBold;
            text.fontSize = 24;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(0.6f, 0.85f, 1f, 1f);
            text.raycastTarget = false;
            text.text = "Click a Wizard Spire on the map to open a portal (Esc to cancel)";
            prompt.AddComponent<Outline>().effectColor = Color.black;
            prompt.transform.SetAsLastSibling();
        }

        private static void Click()
        {
            Vector2 pointer = ZInput.pointerPosition;
            Pin best = null;
            float closest = float.MaxValue;
            for (int i = 0; i < pins.Count; i++)
            {
                RectTransform mark = pins[i].Data.m_uiElement;
                if (mark == null || !mark.gameObject.activeInHierarchy)
                {
                    continue;
                }

                float distance = Vector2.Distance(pointer, RectTransformUtility.WorldToScreenPoint(null, mark.position));
                if (distance < closest && distance <= ClickRadius * Mathf.Max(0.5f, mark.lossyScale.x))
                {
                    closest = distance;
                    best = pins[i];
                }
            }

            if (best == null)
            {
                return;
            }

            SkillDef skill = picking;
            pickedFrame = Time.frameCount;
            StopPicking(true);
            SpirePortal.CastTo(Player.m_localPlayer, skill, best.Position);
        }

        [HarmonyPatch(typeof(Minimap), nameof(Minimap.OnMapLeftClick))]
        private static class LeftClick
        {
            private static bool Prefix()
            {
                if (picking == null)
                {
                    return true;
                }

                Click();
                return false;
            }
        }

        [HarmonyPatch(typeof(Minimap), nameof(Minimap.OnMapDblClick))]
        private static class DoubleClick
        {
            private static bool Prefix()
            {
                return picking == null && Time.frameCount != pickedFrame;
            }
        }

        // Esc, the map key, or anything else that closes the map cancels the pick with nothing spent.
        [HarmonyPatch(typeof(Minimap), nameof(Minimap.SetMapMode))]
        private static class Closed
        {
            private static void Postfix(Minimap.MapMode mode)
            {
                if (picking != null && mode != Minimap.MapMode.Large)
                {
                    StopPicking(false);
                    EffectVisuals.Say(Player.m_localPlayer, "Spire Portal cancelled.");
                }
            }
        }

        // The game clears every pin when it reloads shared map data, so they are pinned again.
        [HarmonyPatch(typeof(Minimap), "ClearPins")]
        private static class Cleared
        {
            private static void Postfix()
            {
                pins.Clear();
                stale = true;
            }
        }
    }
}
