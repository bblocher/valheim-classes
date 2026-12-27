using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ValheimClasses.Catalog;
using ValheimClasses.Gameplay;
using ValheimClasses.State;

namespace ValheimClasses.UI
{
    public sealed class ClassBook
    {
        private readonly ManualLogSource log;
        private readonly Dictionary<string, Image> classButtons = new Dictionary<string, Image>();
        private readonly List<Button> pageTabs = new List<Button>();
        private readonly List<GameObject> rows = new List<GameObject>();
        private GameObject panel;
        private Text detail;
        private Text description;
        private RawImage portrait;
        private GameObject tip;
        private Text tipText;
        private GameObject chooseButton;
        private string pendingId;
        private int tab;
        private int page;
        private bool open;
        private bool built;
        private bool raised;
        private Vector2 homePosition;

        public static ClassBook Instance { get; private set; }

        public ClassBook(ManualLogSource log)
        {
            this.log = log;
            Instance = this;
        }

        public bool IsOpen
        {
            get { return open; }
        }

        public void Toggle()
        {
            if (open)
            {
                Close();
                return;
            }

            Open();
        }

        public void Close()
        {
            if (!open)
            {
                return;
            }

            open = false;
            if (panel != null)
            {
                panel.SetActive(false);
            }

            GUIManager.BlockInput(false);

            // Closing the book is one of the ways to stand up.
            if (Meditation.Active)
            {
                Meditation.End();
            }
        }

        /// <summary>
        /// Opens the book on the player's own class page, where skills can be dragged onto the bar.
        /// </summary>
        public void OpenForMeditation()
        {
            tab = 0;
            page = 0;
            pendingId = ClassSave.GetClassId();
            if (open)
            {
                Refresh();
                FitToScreen();
                return;
            }

            Open();
        }

        private void Open()
        {
            if (Player.m_localPlayer == null || GUIManager.CustomGUIFront == null)
            {
                return;
            }

            if (panel == null || ClassTabsMissing())
            {
                ReleaseBook();
            }

            EnsureBuilt();
            if (string.IsNullOrEmpty(pendingId))
            {
                pendingId = ClassSave.GetClassId();
                if (string.IsNullOrEmpty(pendingId) && ClassCatalog.All.Count > 0)
                {
                    pendingId = ClassCatalog.All[0].Id;
                }
            }

            Refresh();
            FitToScreen();
            panel.SetActive(true);
            open = true;
            GUIManager.BlockInput(true);
        }

        private bool ClassTabsMissing()
        {
            if (!built)
            {
                return false;
            }

            foreach (KeyValuePair<string, Image> pair in classButtons)
            {
                if (pair.Value == null)
                {
                    return true;
                }
            }

            return classButtons.Count == 0;
        }

        private void ReleaseBook()
        {
            built = false;
            raised = false;
            if (panel != null)
            {
                UnityEngine.Object.Destroy(panel);
            }

            panel = null;
            detail = null;
            description = null;
            portrait = null;
            chooseButton = null;
            tip = null;
            tipText = null;
            classButtons.Clear();
            pageTabs.Clear();
            rows.Clear();
        }

        private void EnsureBuilt()
        {
            if (built)
            {
                return;
            }

            panel = GUIManager.Instance.CreateWoodpanel(
                GUIManager.CustomGUIFront.transform,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0f, 10f),
                1080f,
                820f,
                true);
            panel.SetActive(false);

            portrait = CreateImage("vc-portrait", panel.transform, new Vector2(-340f, 120f), new Vector2(280f, 140f), true);

            detail = MakeText(panel.transform, new Vector2(0.5f, 1f), new Vector2(0f, -100f), 1000f, 32f, 16);
            description = MakeText(panel.transform, new Vector2(0.5f, 0.5f), new Vector2(140f, 120f), 620f, 130f, 16);

            MakeTab("Class", -250f, 0);
            MakeTab("Attributes", 0f, 1);
            MakeTab("Secondaries", 250f, 2);

            IReadOnlyList<GameClass> classes = ClassCatalog.All;
            for (int i = 0; i < classes.Count; i++)
            {
                CreateClassTab(classes[i], i);
            }

            chooseButton = MakeButton("Choose", -240f, 28f, Choose);
            MakeButton("Refund", 0f, 28f, Refund);
            MakeButton("Close", 240f, 28f, Close);
            BarLayout.Changed = Refresh;
            built = true;
        }

        /// <summary>
        /// Grows the whole book, text and buttons included, until it nearly fills the screen.
        /// </summary>
        private void FitToScreen()
        {
            RectTransform rect = panel.GetComponent<RectTransform>();
            RectTransform parent = panel.transform.parent as RectTransform;
            if (rect == null || parent == null)
            {
                return;
            }

            Canvas.ForceUpdateCanvases();
            Vector2 size = rect.sizeDelta;
            float parentW = parent.rect.width;
            float parentH = parent.rect.height;
            if (size.x < 1f || size.y < 1f || parentW < 1f || parentH < 1f)
            {
                return;
            }

            // While meditating the book stays clear of the health and eitr bars along the bottom.
            bool meditating = Meditation.Active;
            float reserve = meditating ? parentH * MeditationScreen.BarShare : 0f;
            float scale = Mathf.Min(parentW / size.x, (parentH - reserve) / size.y) * 0.94f;
            if (scale < 1f && !meditating)
            {
                scale = 1f;
            }

            if (meditating)
            {
                if (!raised)
                {
                    homePosition = rect.anchoredPosition;
                    raised = true;
                }

                rect.anchoredPosition = new Vector2(0f, reserve * 0.5f);
            }
            else if (raised)
            {
                rect.anchoredPosition = homePosition;
                raised = false;
            }

            panel.transform.localScale = new Vector3(scale, scale, 1f);
        }

        private Text MakeText(Transform parent, Vector2 anchor, Vector2 position, float width, float height, int size)
        {
            GameObject go = GUIManager.Instance.CreateText(
                string.Empty,
                parent,
                anchor,
                anchor,
                position,
                GUIManager.Instance.AveriaSerifBold,
                size,
                GUIManager.Instance.ValheimOrange,
                true,
                Color.black,
                width,
                height,
                false);
            Text text = go.GetComponent<Text>();
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.alignment = TextAnchor.UpperLeft;
            return text;
        }

        private static RawImage CreateImage(string name, Transform parent, Vector2 position, Vector2 size, bool bright)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            RawImage image = go.GetComponent<RawImage>();
            image.raycastTarget = false;
            image.color = bright ? Color.white : new Color(0.42f, 0.42f, 0.42f, 0.92f);
            go.SetActive(false);
            return image;
        }

        private void MakeTab(string label, float x, int index)
        {
            GameObject button = GUIManager.Instance.CreateButton(
                label,
                panel.transform,
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(x, -34f),
                200f,
                32f);
            Button tabButton = button.GetComponent<Button>();
            tabButton.onClick.AddListener(() =>
            {
                tab = index;
                page = 0;
                Refresh();
            });
            pageTabs.Add(tabButton);
        }

        /// <summary>
        /// Paints the Class, Attributes, and Secondaries tabs so the open page stands out:
        /// the active tab gets a vivid Valheim orange background with bright text, and the
        /// inactive tabs stay muted gray. Each tab's color states are set explicitly so the
        /// hover, pressed, and selected states never wash the active highlight out.
        /// </summary>
        private void UpdatePageTabs()
        {
            Color orange = GUIManager.Instance.ValheimOrange;
            for (int i = 0; i < pageTabs.Count; i++)
            {
                Button button = pageTabs[i];
                if (button == null)
                {
                    continue;
                }

                bool active = i == tab;
                Image image = button.targetGraphic as Image;
                if (image == null)
                {
                    image = button.GetComponent<Image>();
                }

                if (image != null)
                {
                    image.color = active ? orange : Color.white;
                }

                ColorBlock colors = button.colors;
                if (active)
                {
                    // The image already carries the orange, so every state keeps it at full strength.
                    colors.normalColor = Color.white;
                    colors.highlightedColor = new Color(1.15f, 1.08f, 1f, 1f);
                    colors.pressedColor = new Color(0.9f, 0.9f, 0.9f, 1f);
                    colors.selectedColor = Color.white;
                }
                else
                {
                    colors.normalColor = new Color(0.5f, 0.5f, 0.5f, 1f);
                    colors.highlightedColor = new Color(0.72f, 0.72f, 0.72f, 1f);
                    colors.pressedColor = new Color(0.42f, 0.42f, 0.42f, 1f);
                    colors.selectedColor = new Color(0.5f, 0.5f, 0.5f, 1f);
                }

                colors.disabledColor = new Color(0.5f, 0.5f, 0.5f, 0.5f);
                colors.colorMultiplier = 1f;
                button.colors = colors;

                Text text = button.GetComponentInChildren<Text>();
                if (text != null)
                {
                    text.color = active ? new Color(1f, 0.97f, 0.85f, 1f) : new Color(0.72f, 0.72f, 0.72f, 1f);
                    text.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
                }
            }
        }

        private GameObject MakeButton(string label, float x, float y, UnityEngine.Events.UnityAction action)
        {
            GameObject button = GUIManager.Instance.CreateButton(
                label,
                panel.transform,
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(x, y),
                160f,
                40f);
            button.GetComponent<Button>().onClick.AddListener(action);
            return button;
        }

        private void CreateClassTab(GameClass gameClass, int index)
        {
            int column = index % 8;
            int row = index / 8;
            float x = -462f + (column * 132f);
            float y = row == 0 ? -148f : -184f;
            GameObject buttonObject = GUIManager.Instance.CreateButton(
                gameClass.DisplayName,
                panel.transform,
                new Vector2(0.5f, 1f),
                new Vector2(0.5f, 1f),
                new Vector2(x, y),
                126f,
                30f);
            string id = gameClass.Id;
            Image image = buttonObject.GetComponent<Image>();
            classButtons[id] = image;
            Text text = buttonObject.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.resizeTextForBestFit = true;
                text.resizeTextMinSize = 10;
                text.resizeTextMaxSize = 14;
            }

            buttonObject.GetComponent<Button>().onClick.AddListener(() =>
            {
                pendingId = id;
                page = 0;
                tab = 0;
                Refresh();
            });
        }

        private void Choose()
        {
            if (string.IsNullOrEmpty(pendingId) || Player.m_localPlayer == null)
            {
                return;
            }

            ClassSave.SetClass(pendingId);
            log.LogInfo("Class set to " + pendingId + ".");
            GameClass picked = ClassCatalog.Find(pendingId);
            string label = picked == null ? pendingId : picked.DisplayName;
            Player.m_localPlayer.Message(MessageHud.MessageType.Center, "Your class is " + label + ".");
            Refresh();
        }

        private void Refund()
        {
            Player player = Player.m_localPlayer;
            if (player == null || Game.instance == null)
            {
                return;
            }

            PlayerProfile profile = Game.instance.GetPlayerProfile();
            if (profile == null || !profile.HaveCustomSpawnPoint() || Vector3.Distance(player.transform.position, profile.GetCustomSpawnPoint()) > 6f)
            {
                player.Message(MessageHud.MessageType.Center, "Rest at your spawn bed to refund points.");
                return;
            }

            Progress.Refund(player);
            player.Message(MessageHud.MessageType.Center, "Attribute and secondary points refunded.");
            Refresh();
        }

        /// <summary>
        /// Refreshes the Class Book UI immediately when it is currently open.
        /// </summary>
        public void RefreshIfOpen()
        {
            if (IsOpen)
            {
                Refresh();
            }
        }

        private void Refresh()
        {
            ClearRows();
            Player player = Player.m_localPlayer;
            string saved = ClassSave.GetClassId();
            GameClass current = ClassCatalog.Find(saved);
            GameClass shown = ClassCatalog.Find(pendingId);
            bool classTab = tab == 0;
            UpdatePageTabs();
            if (chooseButton != null)
            {
                // No class change in the middle of a meditation.
                chooseButton.SetActive(classTab && !Meditation.Active);
            }

            foreach (KeyValuePair<string, Image> pair in classButtons)
            {
                if (pair.Value == null)
                {
                    continue;
                }

                pair.Value.gameObject.SetActive(classTab);
                if (pair.Key == pendingId)
                {
                    pair.Value.color = GUIManager.Instance.ValheimOrange;
                }
                else if (pair.Key == saved)
                {
                    pair.Value.color = new Color(1f, 0.86f, 0.55f);
                }
                else
                {
                    pair.Value.color = Color.white;
                }
            }

            if (player == null)
            {
                return;
            }

            int level = Progress.GetLevel(player);
            int xp = Progress.GetXp(player);
            int need = Progress.XpForNextLevel(level);
            int penaltyPercent = SkillMath.Steps(player);
            string penalty = penaltyPercent <= 0 ? string.Empty : "    <color=#ff4d4d>Armor penalty " + penaltyPercent + "%.</color>";
            string who = current == null ? "No class" : current.DisplayName;
            string song = SkillCast.SongLine(player);

            detail.text = who + "  " + level + "    " + xp + " / " + need + " xp" + penalty + song;
            string artId = classTab && shown != null ? shown.Id : saved;
            ApplyArt(artId, classTab, player.GetPlayerModel() == 1);

            if (classTab)
            {
                description.gameObject.SetActive(true);
                description.text = shown == null ? "Pick a class." : shown.Summary;
                ShowSkills(player, string.IsNullOrEmpty(pendingId) ? saved : pendingId);
                return;
            }

            description.gameObject.SetActive(false);
            if (tab == 1)
            {
                ShowAttributes(player);
            }
            else
            {
                ShowSecondaries(player);
            }
        }

        private void ApplyArt(string classId, bool classTab, bool female)
        {
            Texture2D texture = PortraitLoader.Load(classId, female);
            bool show = texture != null && classTab;
            portrait.gameObject.SetActive(show);
            portrait.texture = texture;
        }

        private static bool Passive(SkillDef skill)
        {
            return skill.Op == "stats" || skill.Kind == "Passive" || skill.Kind == "Aura";
        }

        private static string SkillRowLabel(SkillDef skill)
        {
            string name = Passive(skill) ? skill.Name + " (P)" : skill.Name;
            if (skill.Level <= 1)
            {
                // Man's Best Friend shows its level like every later row, without the word Class in front of it.
                if (skill.Button == "warder")
                {
                    return skill.Level + "   " + name;
                }

                return Passive(skill) ? name : "Class   " + name;
            }

            return skill.Level + "   " + name;
        }

        private void ShowSkills(Player player, string classId)
        {
            if (string.IsNullOrEmpty(classId))
            {
                return;
            }

            List<SkillDef> skills = SkillCatalog.ForClass(classId);
            skills.Sort(delegate (SkillDef a, SkillDef b)
            {
                int byLevel = a.Level.CompareTo(b.Level);
                if (byLevel != 0)
                {
                    return byLevel;
                }

                return string.CompareOrdinal(a.Name, b.Name);
            });
            int pages = Mathf.Max(1, Mathf.CeilToInt(skills.Count / 8f));
            if (page >= pages)
            {
                page = 0;
            }

            AddRow("Back", -360f, -252f, 160f, () =>
            {
                page = (page + pages - 1) % pages;
                Refresh();
            });
            AddLabel("Page " + (page + 1) + " / " + pages, 0f, -252f);
            AddRow("Next", 360f, -252f, 160f, () =>
            {
                page = (page + 1) % pages;
                Refresh();
            });

            int start = page * 8;
            int level = Progress.GetLevel(player);
            for (int i = 0; i < 8 && start + i < skills.Count; i++)
            {
                SkillDef skill = skills[start + i];
                bool hasLevel = level >= skill.Level;
                bool isLearned = LearnedSkills.IsLearned(player, skill);
                bool known = hasLevel && isLearned;
                int volume = LearnedSkills.VolumeForLevel(skill.Level);
                string roman = LearnedSkills.VolumeRoman(volume);
                SkillDef pick = skill;
                int column = i / 4;
                int row = i % 4;
                float x = column == 0 ? -240f : 240f;
                float y = 16f - (row * 68f);
                GameObject button = AddRow(SkillRowLabel(skill), x, y, 450f, 60f, null);
                AddMark(button, SkillIcons.For(skill), 48f, true);
                if (!known)
                {
                    AddMark(button, SkillIcons.Lock(), 28f, false);
                }

                Text text = button.GetComponentInChildren<Text>();
                if (text != null)
                {
                    text.color = known
                        ? Color.white
                        : (hasLevel && !isLearned ? new Color(0.95f, 0.85f, 0.55f) : new Color(0.7f, 0.7f, 0.7f));
                    text.alignment = TextAnchor.MiddleLeft;
                    text.rectTransform.anchorMin = new Vector2(0f, 0f);
                    text.rectTransform.anchorMax = new Vector2(1f, 1f);
                    text.rectTransform.offsetMin = new Vector2(58f, 2f);
                    text.rectTransform.offsetMax = new Vector2(-36f, -2f);
                }

                EventTrigger trigger = button.AddComponent<EventTrigger>();
                EventTrigger.Entry enter = new EventTrigger.Entry();
                enter.eventID = EventTriggerType.PointerEnter;
                enter.callback.AddListener(delegate { ShowTip(Tip(pick, player), button); });
                trigger.triggers.Add(enter);
                EventTrigger.Entry exit = new EventTrigger.Entry();
                exit.eventID = EventTriggerType.PointerExit;
                exit.callback.AddListener(delegate { HideTip(); });
                trigger.triggers.Add(exit);
                BarDrag drag = button.AddComponent<BarDrag>();
                drag.ButtonId = pick.Button;
                drag.ClassId = classId;
                drag.FromSlot = -1;
                drag.Icon = SkillIcons.For(pick);
                if (!known)
                {
                    drag.Placeable = false;
                    if (!isLearned && !hasLevel)
                    {
                        drag.Blocked = "Requires Lv. " + skill.Level + " and Ancient Book of Knowledge Volume " + roman + ".";
                    }
                    else if (!isLearned)
                    {
                        drag.Blocked = "Learn from Ancient Book of Knowledge Volume " + roman + ".";
                    }
                    else
                    {
                        drag.Blocked = "Requires Lv. " + skill.Level + ".";
                    }
                }
                else if (!pick.OnBar)
                {
                    drag.Placeable = false;
                    drag.Blocked = pick.Op == "stats" ? "That skill is always on." : "This one grows a skill you put on the bar.";
                }
                else
                {
                    drag.Placeable = true;
                }
            }

            ShowBar(player, classId, level);
        }

        private void ShowBar(Player player, string classId, int level)
        {
            BarLayout.Ensure(player, classId);
            string[] laid = BarLayout.Read(player, classId);
            const float size = 68f;
            const float step = 74f;
            for (int i = 0; i < BarLayout.Slots; i++)
            {
                string buttonId = laid[i];
                string keyName = i == 9 ? "0" : (i + 1).ToString();
                SkillDef skill = string.IsNullOrEmpty(buttonId) ? null : SkillMath.Shown(player, classId, level, buttonId);
                float x = (i - 4.5f) * step;
                GameObject slot = AddRow(keyName, x, -316f, size, size, null);
                BarSlotTag tag = slot.AddComponent<BarSlotTag>();
                tag.Slot = i;
                tag.ClassId = classId;
                if (skill != null)
                {
                    FillSlotIcon(slot, SkillIcons.For(skill));
                }

                Text text = slot.GetComponentInChildren<Text>();
                if (text != null)
                {
                    text.text = keyName;
                    text.fontSize = 15;
                    text.resizeTextForBestFit = false;
                    text.alignment = TextAnchor.UpperLeft;
                    text.color = new Color(1f, 0.95f, 0.8f, 1f);
                    text.rectTransform.anchorMin = Vector2.zero;
                    text.rectTransform.anchorMax = Vector2.one;
                    text.rectTransform.offsetMin = new Vector2(3f, 2f);
                    text.rectTransform.offsetMax = new Vector2(-2f, -2f);
                    text.raycastTarget = false;
                    Outline outline = text.GetComponent<Outline>();
                    if (outline == null)
                    {
                        outline = text.gameObject.AddComponent<Outline>();
                    }

                    outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
                    outline.effectDistance = new Vector2(1.2f, -1.2f);
                    text.transform.SetAsLastSibling();
                }

                if (skill == null)
                {
                    Watch(slot, "Empty slot.");
                    continue;
                }

                BarDrag drag = slot.AddComponent<BarDrag>();
                drag.ButtonId = buttonId;
                drag.ClassId = classId;
                drag.FromSlot = i;
                drag.Placeable = true;
                drag.Icon = SkillIcons.For(skill);
                SkillDef shown = skill;
                Watch(slot, delegate { return Tip(shown); });
            }
        }

        private static void FillSlotIcon(GameObject slot, Texture2D texture)
        {
            GameObject go = new GameObject("vc-skill-icon", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(slot.transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(7f, 7f);
            rect.offsetMax = new Vector2(-7f, -7f);
            RawImage image = go.GetComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
        }

        private static string Tip(SkillDef skill, Player player = null)
        {
            string body = skill.Text;
            if (Passive(skill))
            {
                body = "Passive. " + body;
            }

            string text = skill.Name + "\n" + body;
            string values = SkillCast.ValueLine(skill);
            if (values.Length > 0)
            {
                text += "\n" + values;
            }

            string cost = SkillCast.CostLine(skill);
            if (cost.Length > 0)
            {
                text += "\n" + cost;
            }

            if (player != null)
            {
                bool hasLevel = Progress.GetLevel(player) >= skill.Level;
                bool isLearned = LearnedSkills.IsLearned(player, skill);
                string roman = LearnedSkills.VolumeRoman(LearnedSkills.VolumeForLevel(skill.Level));
                if (!isLearned && hasLevel)
                {
                    text += "\n<color=#ffd266>Learn from Ancient Book of Knowledge Volume " + roman + "</color>";
                }
                else if (!isLearned)
                {
                    text += "\n<color=#b8b8b8>Requires Lv. " + skill.Level + " — Ancient Book of Knowledge Volume " + roman + "</color>";
                }
                else if (!hasLevel)
                {
                    text += "\n<color=#b8b8b8>Learned — requires Lv. " + skill.Level + "</color>";
                }
            }

            return text;
        }

        private void Watch(GameObject row, string text)
        {
            Watch(row, delegate { return text; });
        }

        private void Watch(GameObject row, Func<string> text)
        {
            EventTrigger trigger = row.AddComponent<EventTrigger>();
            EventTrigger.Entry enter = new EventTrigger.Entry();
            enter.eventID = EventTriggerType.PointerEnter;
            enter.callback.AddListener(delegate { ShowTip(text(), row); });
            trigger.triggers.Add(enter);
            EventTrigger.Entry exit = new EventTrigger.Entry();
            exit.eventID = EventTriggerType.PointerExit;
            exit.callback.AddListener(delegate { HideTip(); });
            trigger.triggers.Add(exit);
        }

        private void ShowTip(string text, GameObject row)
        {
            EnsureTip();
            const float width = 480f;
            const float pad = 14f;
            RectTransform textRect = tipText.rectTransform;
            textRect.sizeDelta = new Vector2(width - (pad * 2f), 32f);
            tipText.text = text;
            float height = tipText.preferredHeight + (pad * 2f);
            if (height < 72f)
            {
                height = 72f;
            }

            RectTransform rowRect = row.GetComponent<RectTransform>();
            RectTransform tipRect = tip.GetComponent<RectTransform>();
            tipRect.sizeDelta = new Vector2(width, height);
            textRect.sizeDelta = new Vector2(width - (pad * 2f), height - (pad * 2f));
            float x = Mathf.Clamp(rowRect.anchoredPosition.x, -280f, 280f);
            float top;
            if (row.GetComponent<BarSlotTag>() != null)
            {
                float slotTop = rowRect.anchoredPosition.y + (rowRect.rect.height * 0.5f);
                top = slotTop + 8f + height;
            }
            else
            {
                top = rowRect.anchoredPosition.y - 28f;
                if (top - height < -390f)
                {
                    top = height - 390f;
                }
            }

            tipRect.anchoredPosition = new Vector2(x, top);
            tip.transform.SetAsLastSibling();
            tip.SetActive(true);
        }

        private void HideTip()
        {
            if (tip != null)
            {
                tip.SetActive(false);
            }
        }

        private void EnsureTip()
        {
            if (tip != null)
            {
                return;
            }

            tip = new GameObject("vc-tip", typeof(RectTransform), typeof(Image));
            tip.transform.SetParent(panel.transform, false);
            RectTransform rect = tip.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.sizeDelta = new Vector2(420f, 72f);
            Image image = tip.GetComponent<Image>();
            image.color = new Color(0.12f, 0.1f, 0.08f, 0.94f);
            image.raycastTarget = false;
            tipText = MakeText(tip.transform, new Vector2(0.5f, 0.5f), Vector2.zero, 400f, 64f, 14);
            tipText.color = new Color(0.95f, 0.9f, 0.78f);
            tipText.raycastTarget = false;
            tip.SetActive(false);
        }

        private static void AddMark(GameObject button, Texture2D texture, float size, bool left)
        {
            GameObject go = new GameObject(left ? "vc-skill-icon" : "vc-lock", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(button.transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            if (left)
            {
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(0f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.anchoredPosition = new Vector2(6f, 0f);
            }
            else
            {
                rect.anchorMin = new Vector2(1f, 0.5f);
                rect.anchorMax = new Vector2(1f, 0.5f);
                rect.pivot = new Vector2(1f, 0.5f);
                rect.anchoredPosition = new Vector2(-6f, 0f);
            }

            rect.sizeDelta = new Vector2(size, size);
            RawImage image = go.GetComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
        }

        private void ShowAttributes(Player player)
        {
            int unspent = Progress.UnspentAttributes(player);
            AddLabel("Unspent " + unspent, 0f, 250f);
            for (int i = 0; i < AttributeCatalog.Ids.Length; i++)
            {
                string id = AttributeCatalog.Ids[i];
                int points = Progress.AttributePoints(player, id);
                float y = 190f - (i * 58f);
                string label = AttributeCatalog.Name(id) + "   " + points;
                if (points > 0)
                {
                    label += "     " + AttributeCatalog.Bonus(id, points);
                }

                AddRow("-", -360f, y, 48f, () =>
                {
                    try
                    {
                        int remove = AttributeStep(Progress.AttributePoints(player, id));
                        if (remove > 0 && Progress.TrySpendAttribute(player, id, -remove))
                        {
                            AttributeSpend.Apply(player, id, -remove);
                        }
                    }
                    finally
                    {
                        Refresh();
                    }
                });
                GameObject row = AddRow(label, 0f, y, 620f, 52f, null);
                Text text = row.GetComponentInChildren<Text>();
                if (text != null)
                {
                    text.alignment = TextAnchor.MiddleCenter;
                }

                string tipId = id;
                Watch(row, AttributeCatalog.Name(tipId) + "\n" + AttributeCatalog.Tip(tipId));
                AddRow("+", 360f, y, 48f, () =>
                {
                    try
                    {
                        int room = 100 - Progress.AttributePoints(player, id);
                        int have = Progress.UnspentAttributes(player);
                        int add = AttributeStep(room < have ? room : have);
                        if (add > 0 && Progress.TrySpendAttribute(player, id, add))
                        {
                            AttributeSpend.Apply(player, id, add);
                        }
                    }
                    finally
                    {
                        Refresh();
                    }
                });
            }
        }

        private static int AttributeStep(int available)
        {
            if (available < 1)
            {
                return 0;
            }

            int step = 1;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl))
            {
                step = 10;
            }

            return available < step ? available : step;
        }

        private void ShowSecondaries(Player player)
        {
            int unspent = Progress.UnspentSecondaries(player);
            AddLabel("Unspent " + unspent, 0f, 250f);
            for (int i = 0; i < SecondaryCatalog.Ids.Length; i++)
            {
                string id = SecondaryCatalog.Ids[i];
                int rank = Progress.SecondaryRank(player, id);
                int column = i % 2;
                int rowIndex = i / 2;
                float x = column == 0 ? -250f : 250f;
                float y = 190f - (rowIndex * 64f);
                AddRow("-", x - 200f, y, 40f, () =>
                {
                    int remove = AttributeStep(Progress.SecondaryRank(player, id));
                    if (remove > 0)
                    {
                        Progress.TrySpendSecondary(player, id, -remove);
                    }

                    Refresh();
                });
                GameObject row = AddRow(rank + "   " + SecondaryCatalog.Name(id) + "   " + SecondaryCatalog.Bonus(id, rank), x, y, 340f, 56f, null);
                AddMark(row, SkillIcons.Secondary(id), 40f, true);
                Text text = row.GetComponentInChildren<Text>();
                if (text != null)
                {
                    text.alignment = TextAnchor.MiddleLeft;
                    text.rectTransform.offsetMin = new Vector2(50f, 2f);
                    text.rectTransform.offsetMax = new Vector2(-8f, -2f);
                }

                string tipId = id;
                int tipRank = rank;
                string tip = SecondaryCatalog.Name(tipId) + "\n" + SecondaryCatalog.Effect(tipId);
                if (tipRank > 0)
                {
                    tip += "\nNow " + SecondaryCatalog.Bonus(tipId, tipRank) + ".";
                }

                Watch(row, tip);
                AddRow("+", x + 200f, y, 40f, () =>
                {
                    int room = 10 - Progress.SecondaryRank(player, id);
                    int have = Progress.UnspentSecondaries(player);
                    int add = AttributeStep(room < have ? room : have);
                    if (add > 0)
                    {
                        Progress.TrySpendSecondary(player, id, add);
                    }

                    Refresh();
                });
            }
        }

        private void AddLabel(string label, float x, float y)
        {
            GameObject go = GUIManager.Instance.CreateText(
                label,
                panel.transform,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(x, y),
                GUIManager.Instance.AveriaSerifBold,
                18,
                GUIManager.Instance.ValheimOrange,
                true,
                Color.black,
                280f,
                32f,
                false);
            Text text = go.GetComponent<Text>();
            text.alignment = TextAnchor.MiddleCenter;
            rows.Add(go);
        }

        private GameObject AddRow(string label, float x, float y, float width, UnityEngine.Events.UnityAction action)
        {
            return AddRow(label, x, y, width, 30f, action);
        }

        private GameObject AddRow(string label, float x, float y, float width, float height, UnityEngine.Events.UnityAction action)
        {
            GameObject button = GUIManager.Instance.CreateButton(
                label,
                panel.transform,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(x, y),
                width,
                height);
            button.name = "vc-row";
            if (action != null)
            {
                button.GetComponent<Button>().onClick.AddListener(action);
            }

            rows.Add(button);
            return button;
        }

        private void ClearRows()
        {
            for (int i = 0; i < rows.Count; i++)
            {
                if (rows[i] != null)
                {
                    UnityEngine.Object.Destroy(rows[i]);
                }
            }

            rows.Clear();
            HideTip();
        }
    }

    /// <summary>
    /// Escape closes the class book before the game menu opens.
    /// </summary>
    [HarmonyPatch(typeof(Menu), nameof(Menu.Update))]
    public static class ClassBookEscapePatch
    {
        /// <summary>
        /// Closes the book and skips the menu when Escape is pressed.
        /// </summary>
        /// <returns>False when the book consumed Escape.</returns>
        public static bool Prefix()
        {
            ClassBook book = ClassBook.Instance;
            if (book == null || !book.IsOpen || !Input.GetKeyDown(KeyCode.Escape))
            {
                return true;
            }

            book.Close();
            return false;
        }
    }
}
