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
    /// Pins the discovered world spires on a wizard's map and lets Spire Portal pick one by clicking it.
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
        /// The class level a wizard needs before the astrolabe can seek a biome's spires.
        /// </summary>
        /// <param name="biome">The biome the spire stands in.</param>
        /// <returns>The unlocking level.</returns>
        internal static int UnlockLevel(Heightmap.Biome biome)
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
                case Heightmap.Biome.DeepNorth:
                    return 70;
                default:
                    return 20;
            }
        }

        private const string VisitedKey = "ValheimClasses.SpiresVisited";
        private const float VisitDistance = 14f;
        private static string visitedCache;
        private static Player visitedOwner;

        private static string Key(Vector3 position)
        {
            return Mathf.RoundToInt(position.x) + "," + Mathf.RoundToInt(position.z);
        }

        private static string Visited(Player player)
        {
            if (player != visitedOwner)
            {
                visitedOwner = player;
                visitedCache = null;
            }

            if (visitedCache == null)
            {
                visitedCache = player == null ? string.Empty : (SaveSync.Read(player, VisitedKey) ?? string.Empty);
            }

            return visitedCache;
        }

        internal static bool HasVisited(Player player, Vector3 position)
        {
            string all = Visited(player);
            if (string.IsNullOrEmpty(all))
            {
                return false;
            }

            string key = Key(position);
            string[] parts = all.Split(';');
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i] == key)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Marks a world spire as discovered by this wizard, which pins it and opens it to Spire Portal.
        /// </summary>
        /// <param name="player">The local wizard.</param>
        /// <param name="position">Where the spire stands.</param>
        internal static void Discover(Player player, Vector3 position)
        {
            if (player == null || HasVisited(player, position))
            {
                return;
            }

            string saved = Visited(player);
            visitedCache = string.IsNullOrEmpty(saved) ? Key(position) : saved + ";" + Key(position);
            SaveSync.Write(player, VisitedKey, visitedCache);
            stale = true;
        }

        // A wizard who comes within a short walk of a world spire has visited it, whether on foot or by Spire Portal.
        private static void NoteVisits(Player player)
        {
            if (player == null || player.IsDead() || ClassSave.GetClassId(player) != "wizard")
            {
                return;
            }

            IReadOnlyList<SpireWorld.Entry> all = SpireWorld.All;
            Vector3 here = player.transform.position;
            for (int i = 0; i < all.Count; i++)
            {
                Vector3 flat = all[i].Position - here;
                flat.y = 0f;
                if (flat.magnitude > VisitDistance || HasVisited(player, all[i].Position))
                {
                    continue;
                }

                Discover(player, all[i].Position);
                EffectVisuals.Say(player, "You have discovered the " + Label(all[i].Biome) + ".");
            }
        }

        internal static string Label(Heightmap.Biome biome)
        {
            switch (biome)
            {
                case Heightmap.Biome.BlackForest:
                    return "Black Forest Spire";
                case Heightmap.Biome.AshLands:
                    return "Ashlands Spire";
                case Heightmap.Biome.DeepNorth:
                    return "Deep North Spire";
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
            NoteVisits(Player.m_localPlayer);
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
                if (!HasVisited(player, all[i].Position))
                {
                    continue;
                }

                // Not saved, so the pins never pile up in the character's map data.
                string label = Label(all[i].Biome);
                Minimap.PinData data = owner.AddPin(all[i].Position, Minimap.PinType.Icon4, label, false, false);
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
                EffectVisuals.Say(player, SpireWorld.All.Count == 0 ? "No Wizard Spires are known yet." : "You have not discovered any Wizard Spires yet.");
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
