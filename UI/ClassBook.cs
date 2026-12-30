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
        private GameObject refundButton;
        private readonly List<InputField> settingsInputs = new List<InputField>();
        private string pendingId;
        private GameObject acceptPendingButton;
        private GameObject refundPopup;
        private Text refundPopupText;
        private GameObject refundConfirmButton;
        private int refundPopupTab = -1;
        private string refundNotice;
        private readonly Dictionary<string, int> pendingAttributes = new Dictionary<string, int>();
        private readonly Dictionary<string, int> pendingSecondaries = new Dictionary<string, int>();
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

        /// <summary>True while a text input field inside the class book currently has keyboard focus.</summary>
        public bool HasFocusedInput
        {
            get
            {
                if (!open)
                {
                    return false;
                }

                for (int i = 0; i < settingsInputs.Count; i++)
                {
                    if (settingsInputs[i] != null && settingsInputs[i].isFocused)
                    {
                        return true;
                    }
                }

                return false;
            }
        }

        /// <summary>True when the open class book has a focused text input field.</summary>
        public static bool AnyInputFocused
        {
            get { return Instance != null && Instance.HasFocusedInput; }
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
            DiscardPending();
            CloseRefundPopup();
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
            DiscardPending();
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

            if (refundPopup != null)
            {
                UnityEngine.Object.Destroy(refundPopup);
            }

            panel = null;
            detail = null;
            description = null;
            portrait = null;
            chooseButton = null;
            refundButton = null;
            acceptPendingButton = null;
            refundPopup = null;
            refundPopupText = null;
            refundConfirmButton = null;
            refundPopupTab = -1;
            settingsInputs.Clear();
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

            MakeTab("Class", -315f, 0);
            MakeTab("Attributes", -105f, 1);
            MakeTab("Secondaries", 105f, 2);
            MakeTab("Settings", 315f, 3);

            IReadOnlyList<GameClass> classes = ClassCatalog.All;
            for (int i = 0; i < classes.Count; i++)
            {
                CreateClassTab(classes[i], i);
            }

            chooseButton = MakeButton("Accept", -360f, 28f, Choose);
            refundButton = MakeButton("Refund", 0f, 28f, Refund);
            acceptPendingButton = MakeButton("Accept", 0f, 28f, AcceptPending);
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
                185f,
                32f);
            Button tabButton = button.GetComponent<Button>();
            tabButton.onClick.AddListener(() =>
            {
                // Uncommitted attribute or secondary points never carry over to another tab.
                DiscardPending();
                CloseRefundPopup();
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
            if (string.IsNullOrEmpty(pendingId) || Player.m_localPlayer == null || Meditation.Active)
            {
                return;
            }

            // A class is locked in once accepted; only Refund on the Class tab clears it.
            if (!string.IsNullOrEmpty(ClassSave.GetClassId()))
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

        /// <summary>
        /// Commits every staged attribute or secondary point on the open tab to the save.
        /// </summary>
        private void AcceptPending()
        {
            Player player = Player.m_localPlayer;
            if (player == null)
            {
                return;
            }

            if (tab == 1)
            {
                foreach (KeyValuePair<string, int> pair in pendingAttributes)
                {
                    if (pair.Value > 0 && Progress.TrySpendAttribute(player, pair.Key, pair.Value))
                    {
                        AttributeSpend.Apply(player, pair.Key, pair.Value);
                    }
                }

                pendingAttributes.Clear();
            }
            else if (tab == 2)
            {
                foreach (KeyValuePair<string, int> pair in pendingSecondaries)
                {
                    if (pair.Value > 0)
                    {
                        Progress.TrySpendSecondary(player, pair.Key, pair.Value);
                    }
                }

                pendingSecondaries.Clear();
            }

            Refresh();
        }

        /// <summary>
        /// Drops all staged attribute and secondary points without touching saved points.
        /// </summary>
        private void DiscardPending()
        {
            pendingAttributes.Clear();
            pendingSecondaries.Clear();
        }

        /// <summary>
        /// Clears staged Attribute and Secondary points and closes the refund popup, then refreshes the book if it is open.
        /// Used when vcskills reset hands back every spent point.
        /// </summary>
        public void ClearStagedPoints()
        {
            DiscardPending();
            CloseRefundPopup();
            RefreshIfOpen();
        }

        /// <summary>
        /// Reads the staged (not yet accepted) points for one attribute or secondary.
        /// </summary>
        /// <param name="pending">Staged points for the tab, keyed by stat id.</param>
        /// <param name="id">Attribute or secondary id.</param>
        /// <returns>Staged points, or 0 when nothing is staged.</returns>
        private static int PendingOf(Dictionary<string, int> pending, string id)
        {
            int value;
            return pending.TryGetValue(id, out value) ? value : 0;
        }

        /// <summary>
        /// Adds up every staged point on one tab.
        /// </summary>
        /// <param name="pending">Staged points for the tab, keyed by stat id.</param>
        /// <returns>Total staged points.</returns>
        private static int PendingTotal(Dictionary<string, int> pending)
        {
            int total = 0;
            foreach (KeyValuePair<string, int> pair in pending)
            {
                total += pair.Value;
            }

            return total;
        }

        /// <summary>
        /// Stages more points on one attribute or secondary, limited by the points still free and the stat maximum.
        /// </summary>
        /// <param name="pending">Staged points for the tab, keyed by stat id.</param>
        /// <param name="id">Attribute or secondary id.</param>
        /// <param name="free">Unspent points not yet staged anywhere on this tab.</param>
        /// <param name="room">Points this stat can still take before its maximum.</param>
        private static void StageAdd(Dictionary<string, int> pending, string id, int free, int room)
        {
            int add = AttributeStep(room < free ? room : free);
            if (add > 0)
            {
                pending[id] = PendingOf(pending, id) + add;
            }
        }

        /// <summary>
        /// Removes staged points from one attribute or secondary. Saved points are never removed this way.
        /// </summary>
        /// <param name="pending">Staged points for the tab, keyed by stat id.</param>
        /// <param name="id">Attribute or secondary id.</param>
        private static void StageRemove(Dictionary<string, int> pending, string id)
        {
            int staged = PendingOf(pending, id);
            int remove = AttributeStep(staged);
            if (remove <= 0)
            {
                return;
            }

            if (staged - remove <= 0)
            {
                pending.Remove(id);
            }
            else
            {
                pending[id] = staged - remove;
            }
        }

        private void Refund()
        {
            Player player = Player.m_localPlayer;
            if (player == null || Game.instance == null)
            {
                log.LogInfo("Refund clicked with no local player.");
                return;
            }

            log.LogInfo("Refund clicked on tab " + tab.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
            if (tab == 0)
            {
                RefundClass(player);
                return;
            }

            if (tab == 1 || tab == 2)
            {
                // Attribute and secondary refunds are gated by the gold-cost confirmation, not by the spawn bed.
                int spent = SpentOnTab(player, tab);
                log.LogInfo("Refund on tab " + tab.ToString(System.Globalization.CultureInfo.InvariantCulture) + ": spent " + spent.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + ", next cost " + Progress.RefundCost(Progress.RefundCount(player, tab == 1)).ToString(System.Globalization.CultureInfo.InvariantCulture) + " Coins.");
                OpenRefundPopup(player, tab);
                if (spent <= 0)
                {
                    ShowRefundNotice(tab == 1 ? "No attribute points to refund." : "No secondary points to refund.");
                }
            }
        }

        /// <summary>
        /// Counts the saved points spent on the Attributes tab (1) or the Secondaries tab (2).
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="which">1 for Attributes, 2 for Secondaries.</param>
        /// <returns>Total spent points or ranks on that tab.</returns>
        private static int SpentOnTab(Player player, int which)
        {
            int spent = 0;
            if (which == 1)
            {
                foreach (string id in Catalog.AttributeCatalog.Ids)
                {
                    spent += Progress.AttributePoints(player, id);
                }
            }
            else if (which == 2)
            {
                foreach (string id in Catalog.SecondaryCatalog.Ids)
                {
                    spent += Progress.SecondaryRank(player, id);
                }
            }

            return spent;
        }

        /// <summary>
        /// Centers the bottom buttons that are visible right now as one group, keeping their left-to-right
        /// order with Accept always furthest right. One visible button sits dead center.
        /// </summary>
        private void LayoutFooterButtons()
        {
            List<GameObject> visible = new List<GameObject>();
            if (refundButton != null && refundButton.activeSelf)
            {
                visible.Add(refundButton);
            }

            if (chooseButton != null && chooseButton.activeSelf)
            {
                visible.Add(chooseButton);
            }

            if (acceptPendingButton != null && acceptPendingButton.activeSelf)
            {
                visible.Add(acceptPendingButton);
            }

            const float spacing = 200f;
            for (int i = 0; i < visible.Count; i++)
            {
                float x = (i - ((visible.Count - 1) * 0.5f)) * spacing;
                visible[i].GetComponent<RectTransform>().anchoredPosition = new Vector2(x, 28f);
            }
        }

        /// <summary>
        /// Opens the refund confirmation popup for the Attributes or Secondaries tab, showing that tab's next refund cost.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="which">1 for Attributes, 2 for Secondaries.</param>
        private void OpenRefundPopup(Player player, int which)
        {
            EnsureRefundPopup();
            if (refundPopup == null)
            {
                return;
            }

            refundPopupTab = which;
            refundNotice = null;
            UpdateRefundPopup(player);
            refundPopup.transform.SetAsLastSibling();
            refundPopup.SetActive(true);
            RaiseRefundPopup();
            Canvas popupCanvas = refundPopup.GetComponent<Canvas>();
            log.LogInfo("Refund popup opened for tab " + which.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ", active " + refundPopup.activeInHierarchy + ", sorting " + (popupCanvas != null ? popupCanvas.sortingOrder.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none")
                + ", text: " + (refundPopupText != null ? refundPopupText.text.Replace("\n", " ") : "none"));
            HideTip();
        }

        /// <summary>
        /// Puts the refund popup's own canvas above the Jotunn front GUI canvas (sorting order 2000) and every book element.
        /// overrideSorting is applied while the popup is active, because Unity ignores it on an inactive canvas.
        /// </summary>
        private void RaiseRefundPopup()
        {
            if (refundPopup == null || !refundPopup.activeInHierarchy)
            {
                return;
            }

            Canvas popupCanvas = refundPopup.GetComponent<Canvas>();
            if (popupCanvas == null)
            {
                popupCanvas = refundPopup.AddComponent<Canvas>();
            }

            popupCanvas.overrideSorting = true;
            popupCanvas.sortingOrder = 30000;
            if (refundPopup.GetComponent<GraphicRaycaster>() == null)
            {
                refundPopup.AddComponent<GraphicRaycaster>();
            }
        }

        /// <summary>
        /// Shows a short message inside the open refund popup, where it cannot be hidden behind the book.
        /// </summary>
        /// <param name="notice">The message to show under the refund cost.</param>
        private void ShowRefundNotice(string notice)
        {
            refundNotice = notice;
            UpdateRefundPopup(Player.m_localPlayer);
        }

        /// <summary>Closes the refund confirmation popup without refunding anything.</summary>
        private void CloseRefundPopup()
        {
            refundPopupTab = -1;
            if (refundPopup != null)
            {
                refundPopup.SetActive(false);
            }
        }

        /// <summary>
        /// Writes the popup text for the pending refund and enables Confirm only when the player can pay.
        /// </summary>
        /// <param name="player">The local player.</param>
        private void UpdateRefundPopup(Player player)
        {
            if (refundPopupText == null || refundPopupTab < 1 || player == null)
            {
                return;
            }

            bool attributes = refundPopupTab == 1;
            int spent = SpentOnTab(player, refundPopupTab);
            int cost = Progress.RefundCost(Progress.RefundCount(player, attributes));
            int held = Progress.CoinsHeld(player);
            bool afford = spent > 0 && held >= cost;
            string coins = cost.ToString(System.Globalization.CultureInfo.InvariantCulture) + (cost == 1 ? " gold coin" : " gold coins");
            string text = (attributes ? "Refund Attribute points for " : "Refund Secondary Skill points for ") + coins + "?";
            text += "\n\nYou have " + held.ToString(System.Globalization.CultureInfo.InvariantCulture) + (held == 1 ? " gold coin." : " gold coins.");
            // "Not enough gold coins." is never shown: the disabled Confirm button and the coin count already say so.
            if (spent <= 0)
            {
                text += "\n" + (attributes ? "No attribute points to refund." : "No secondary points to refund.");
            }

            if (!string.IsNullOrEmpty(refundNotice) && refundNotice != "Not enough gold coins." && !text.Contains(refundNotice))
            {
                text += "\n" + refundNotice;
            }

            refundPopupText.text = text;
            if (refundConfirmButton != null)
            {
                Button confirm = refundConfirmButton.GetComponent<Button>();
                if (confirm != null)
                {
                    confirm.interactable = afford;
                }

                SetButtonLook(refundConfirmButton, afford);
            }
        }

        /// <summary>
        /// Confirms the popup refund: checks spent points and Coins again, pays the cost, counts the refund,
        /// and resets only the popup's tab.
        /// </summary>
        private void ConfirmRefund()
        {
            Player player = Player.m_localPlayer;
            int which = refundPopupTab;
            if (player == null || (which != 1 && which != 2))
            {
                CloseRefundPopup();
                return;
            }

            bool attributes = which == 1;
            if (SpentOnTab(player, which) <= 0)
            {
                ShowRefundNotice(attributes ? "No attribute points to refund." : "No secondary points to refund.");
                return;
            }

            int cost = Progress.RefundCost(Progress.RefundCount(player, attributes));
            if (cost > 0 && Progress.CoinsHeld(player) < cost)
            {
                ShowRefundNotice("Not enough gold coins.");
                return;
            }

            if (cost > 0 && !Progress.TryPayCoins(player, cost))
            {
                ShowRefundNotice("Not enough gold coins.");
                return;
            }

            Progress.AddRefund(player, attributes);
            if (attributes)
            {
                pendingAttributes.Clear();
                Progress.RefundAttributes(player);
                player.Message(MessageHud.MessageType.Center, "Attribute points refunded.");
            }
            else
            {
                pendingSecondaries.Clear();
                Progress.RefundSecondaries(player);
                player.Message(MessageHud.MessageType.Center, "Secondary points refunded.");
            }

            log.LogInfo((attributes ? "Attribute" : "Secondary") + " refund confirmed for " + cost.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " Coins. Spent now " + SpentOnTab(player, which).ToString(System.Globalization.CultureInfo.InvariantCulture)
                + ", unspent " + (attributes ? Progress.UnspentAttributes(player) : Progress.UnspentSecondaries(player)).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".");
            CloseRefundPopup();
            Refresh();
        }

        private void EnsureRefundPopup()
        {
            if (refundPopup != null || panel == null)
            {
                return;
            }

            refundPopup = new GameObject("vc-refund-popup", typeof(RectTransform), typeof(Image));
            // Parent beside the book on the front GUI canvas, so nothing inside the book panel can cover or clip it.
            Transform popupParent = GUIManager.CustomGUIFront != null ? GUIManager.CustomGUIFront.transform : panel.transform;
            refundPopup.transform.SetParent(popupParent, false);
            RectTransform shade = refundPopup.GetComponent<RectTransform>();
            shade.anchorMin = Vector2.zero;
            shade.anchorMax = Vector2.one;
            shade.offsetMin = Vector2.zero;
            shade.offsetMax = Vector2.zero;
            Image shadeImage = refundPopup.GetComponent<Image>();
            shadeImage.color = new Color(0f, 0f, 0f, 0.55f);
            shadeImage.raycastTarget = true;

            // Draw and raycast the popup above every row, scroll view, and tooltip in the book,
            // even if something is added to the panel after the popup opens.
            refundPopup.AddComponent<Canvas>();
            refundPopup.AddComponent<GraphicRaycaster>();

            GameObject box = GUIManager.Instance.CreateWoodpanel(
                refundPopup.transform,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                560f,
                260f,
                false);

            // Span the wood area above the Cancel/Confirm buttons (their tops sit 68 above the panel bottom)
            // and center the text block in it, so both refund popups read the same whichever lines they show.
            refundPopupText = MakeText(box.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 24f), 500f, 176f, 22);
            refundPopupText.alignment = TextAnchor.MiddleCenter;
            refundPopupText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            refundPopupText.raycastTarget = false;

            GameObject cancel = GUIManager.Instance.CreateButton(
                "Cancel",
                box.transform,
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(-100f, 48f),
                160f,
                40f);
            cancel.GetComponent<Button>().onClick.AddListener(CloseRefundPopup);

            refundConfirmButton = GUIManager.Instance.CreateButton(
                "Confirm",
                box.transform,
                new Vector2(0.5f, 0f),
                new Vector2(0.5f, 0f),
                new Vector2(100f, 48f),
                160f,
                40f);
            refundConfirmButton.GetComponent<Button>().onClick.AddListener(ConfirmRefund);
            refundPopup.SetActive(false);
        }

        /// <summary>
        /// Clears the accepted class so the Class tab shows the class list again. Level, experience,
        /// attribute and secondary points, and each class's learned skills and bar layout stay saved.
        /// </summary>
        /// <param name="player">The local player whose class is cleared.</param>
        private void RefundClass(Player player)
        {
            if (Meditation.Active || string.IsNullOrEmpty(ClassSave.GetClassId()))
            {
                return;
            }

            ClassSave.ClearClass();
            pendingId = null;
            page = 0;
            log.LogInfo("Class refunded.");
            player.Message(MessageHud.MessageType.Center, "Class refunded. Pick a class.");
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
            bool hasClass = !string.IsNullOrEmpty(saved);
            bool locked = classTab && hasClass;
            bool pendingHere = (tab == 1 && PendingTotal(pendingAttributes) > 0) || (tab == 2 && PendingTotal(pendingSecondaries) > 0);
            bool acceptVisible = (classTab && !hasClass && !Meditation.Active) || pendingHere;
            if (chooseButton != null)
            {
                // No class change in the middle of a meditation.
                chooseButton.SetActive(classTab && !hasClass && !Meditation.Active);
                SetButtonLook(chooseButton, !string.IsNullOrEmpty(pendingId));
            }

            if (acceptPendingButton != null)
            {
                acceptPendingButton.SetActive(pendingHere);
            }

            if (refundButton != null)
            {
                // Refund stays hidden while Accept is up and points or a class are still being chosen.
                bool refundVisible = tab != 3 && !acceptVisible && !(classTab && (!hasClass || Meditation.Active));
                // On Attributes and Secondaries, Refund is hidden while that tab has no accepted spent points.
                if (refundVisible && (tab == 1 || tab == 2) && (player == null || SpentOnTab(player, tab) <= 0))
                {
                    refundVisible = false;
                }

                refundButton.SetActive(refundVisible);
            }

            LayoutFooterButtons();
            if (refundPopup != null && refundPopup.activeSelf)
            {
                refundPopup.transform.SetAsLastSibling();
            }

            foreach (KeyValuePair<string, Image> pair in classButtons)
            {
                if (pair.Value == null)
                {
                    continue;
                }

                pair.Value.gameObject.SetActive(classTab && !hasClass);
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
            LayoutClassHeader(locked);

            if (classTab)
            {
                description.gameObject.SetActive(true);
                description.text = shown == null ? "Pick a class." : shown.Summary;
                PlaceClassPrompt(shown == null);
                ShowSkills(player, string.IsNullOrEmpty(pendingId) ? saved : pendingId, locked);
                return;
            }

            description.gameObject.SetActive(false);
            if (tab == 1)
            {
                ShowAttributes(player);
            }
            else if (tab == 2)
            {
                ShowSecondaries(player);
            }
            else
            {
                ShowSettings();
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

        /// <summary>
        /// Draws the class skill grid, its page buttons, and the skill bar. The locked view (class accepted,
        /// class list hidden) fits 5 skill rows per column, 10 per page; the class-selection view keeps 4 rows, 8 per page.
        /// </summary>
        /// <param name="player">The local player.</param>
        /// <param name="classId">Class whose skills are shown.</param>
        /// <param name="locked">True when a class is accepted and the class list is hidden.</param>
        private void ShowSkills(Player player, string classId, bool locked)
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
            int perColumn = locked ? 5 : 4;
            int perPage = perColumn * 2;
            float rowStep = locked ? 58f : 68f;
            float rowHeight = locked ? 54f : 60f;
            float firstY = locked ? 42f : 16f;
            float navY = locked ? -256f : -252f;
            int pages = Mathf.Max(1, Mathf.CeilToInt(skills.Count / (float)perPage));
            if (page >= pages)
            {
                page = 0;
            }

            AddRow("Back", -360f, navY, 160f, () =>
            {
                page = (page + pages - 1) % pages;
                Refresh();
            });
            AddLabel("Page " + (page + 1) + " / " + pages, 0f, navY);
            AddRow("Next", 360f, navY, 160f, () =>
            {
                page = (page + 1) % pages;
                Refresh();
            });

            int start = page * perPage;
            int level = Progress.GetLevel(player);
            for (int i = 0; i < perPage && start + i < skills.Count; i++)
            {
                SkillDef skill = skills[start + i];
                bool hasLevel = level >= skill.Level;
                bool isLearned = LearnedSkills.IsLearned(player, skill);
                bool known = hasLevel && isLearned;
                int volume = LearnedSkills.VolumeForLevel(skill.Level);
                string roman = LearnedSkills.VolumeRoman(volume);
                SkillDef pick = skill;
                int column = i / perColumn;
                int row = i % perColumn;
                float x = column == 0 ? -240f : 240f;
                float y = firstY - (row * rowStep);
                GameObject button = AddRow(SkillRowLabel(skill), x, y, 450f, rowHeight, null);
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
            string body = ChannelDivinityUndead.Describe(skill, player != null ? player : Player.m_localPlayer);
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

        // Split view (Option A) geometry, in panel coordinates (panel is 1080 x 820, origin at its center).
        private const float SplitTop = 224f;
        private const float SplitBottom = -344f;
        private const float SplitLeftEdge = -512f;
        private const float SplitLeftWidth = 584f;
        private const float SplitRightEdge = 512f;
        private const float SplitRightWidth = 412f;
        private const float AttrRowHeight = 74f;
        private const float AttrRowGap = 7f;
        private const float SecRowHeight = 60f;
        private const float SecRowGap = 6f;
        private static readonly Color SplitGold = new Color(1f, 0.82f, 0.48f, 1f);
        private static readonly Color SplitMuted = new Color(0.56f, 0.52f, 0.47f, 1f);
        private static readonly Color SplitBody = new Color(0.95f, 0.89f, 0.78f, 1f);
        private static readonly Color SplitLabel = new Color(0.85f, 0.76f, 0.63f, 1f);
        private static readonly Color PendingGreen = new Color(0.55f, 1f, 0.45f, 1f);

        private string selectedAttribute;
        private string selectedSecondary;
        private ScrollRect secondaryScroll;
        private float secondaryScrollPos = 1f;
        private ScrollRect bonusScroll;
        private float bonusScrollPos = 1f;
        private int bonusScrollTab = -1;

        private void ShowAttributes(Player player)
        {
            int unspent = Progress.UnspentAttributes(player) - PendingTotal(pendingAttributes);
            AddLabel("Unspent " + unspent, 0f, 250f);
            string[] ids = AttributeCatalog.Ids;
            if (string.IsNullOrEmpty(selectedAttribute) || Array.IndexOf(ids, selectedAttribute) < 0)
            {
                selectedAttribute = ids[0];
            }

            float leftCenter = SplitLeftEdge + (SplitLeftWidth * 0.5f);
            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                int committed = Progress.AttributePoints(player, id);
                int staged = PendingOf(pendingAttributes, id);
                int points = committed + staged;
                float y = SplitTop - (AttrRowHeight * 0.5f) - (i * (AttrRowHeight + AttrRowGap));
                GameObject row = MakeSplitRow(panel.transform, id == selectedAttribute, leftCenter, y, SplitLeftWidth - 8f, AttrRowHeight, () =>
                {
                    selectedAttribute = id;
                    Refresh();
                });
                AddSplitIcon(row.transform, SkillIcons.Attribute(id), 50f, 12f);
                Text name = AddSplitText(row.transform, AttributeCatalog.Name(id), 74f, 0f, 280f, AttrRowHeight, 24, GUIManager.Instance.ValheimOrange, TextAnchor.MiddleLeft);
                name.fontStyle = FontStyle.Bold;
                AddPendingMark(row.transform, staged, 250f, AttrRowHeight);
                AddStepper(row.transform, points.ToString(), AttrRowHeight, staged > 0, unspent > 0 && points < 100, () =>
                {
                    selectedAttribute = id;
                    StageRemove(pendingAttributes, id);
                    Refresh();
                }, () =>
                {
                    selectedAttribute = id;
                    int room = 100 - (Progress.AttributePoints(player, id) + PendingOf(pendingAttributes, id));
                    int have = Progress.UnspentAttributes(player) - PendingTotal(pendingAttributes);
                    StageAdd(pendingAttributes, id, have, room);
                    Refresh();
                }, staged > 0);
            }

            string sel = selectedAttribute;
            int selStaged = PendingOf(pendingAttributes, sel);
            int selPoints = Progress.AttributePoints(player, sel) + selStaged;
            List<string[]> bonuses = new List<string[]>();
            for (int i = 0; i < ids.Length; i++)
            {
                int points = Progress.AttributePoints(player, ids[i]) + PendingOf(pendingAttributes, ids[i]);
                if (points > 0)
                {
                    bonuses.Add(new string[] { AttributeCatalog.Name(ids[i]), AttributeCatalog.Bonus(ids[i], points) });
                }
            }

            BuildDetailsPanel(
                SkillIcons.Attribute(sel),
                AttributeCatalog.Name(sel),
                "Points " + selPoints + " / 100" + (selStaged > 0 ? "   (+" + selStaged + " pending)" : string.Empty),
                AttributeCatalog.Tip(sel),
                selPoints > 0 ? AttributeCatalog.Bonus(sel, selPoints) : null,
                "Each point: " + AttributeCatalog.Bonus(sel, 1),
                bonuses);
        }

        private void ShowSecondaries(Player player)
        {
            int unspent = Progress.UnspentSecondaries(player) - PendingTotal(pendingSecondaries);
            AddLabel("Unspent " + unspent, 0f, 250f);
            string[] ids = SecondaryCatalog.Ids;
            if (string.IsNullOrEmpty(selectedSecondary) || Array.IndexOf(ids, selectedSecondary) < 0)
            {
                selectedSecondary = ids[0];
            }

            float viewHeight = SplitTop - SplitBottom;
            float contentHeight = (ids.Length * SecRowHeight) + ((ids.Length - 1) * SecRowGap) + 8f;
            float leftCenter = SplitLeftEdge + (SplitLeftWidth * 0.5f);
            RectTransform content;
            secondaryScroll = MakeSplitScroll(panel.transform, new Vector2(leftCenter, (SplitTop + SplitBottom) * 0.5f), new Vector2(SplitLeftWidth, viewHeight), contentHeight, secondaryScrollPos, out content);
            rows.Add(secondaryScroll.gameObject);
            // ScrollRect moves content by scrollDelta * scrollSensitivity, and one wheel notch
            // arrives as a scrollDelta of about 0.1, so 600 moves about one 60px row plus its 6px gap.
            secondaryScroll.scrollSensitivity = 600f;
            if (contentHeight > viewHeight)
            {
                AddSplitScrollbar(secondaryScroll, viewHeight);
            }

            for (int i = 0; i < ids.Length; i++)
            {
                string id = ids[i];
                int staged = PendingOf(pendingSecondaries, id);
                int rank = Progress.SecondaryRank(player, id) + staged;
                GameObject row = MakeSplitRow(content, id == selectedSecondary, 0f, 0f, SplitLeftWidth - 22f, SecRowHeight, () =>
                {
                    selectedSecondary = id;
                    Refresh();
                });
                RectTransform rowRect = row.GetComponent<RectTransform>();
                rowRect.anchorMin = new Vector2(0f, 1f);
                rowRect.anchorMax = new Vector2(0f, 1f);
                rowRect.pivot = new Vector2(0f, 1f);
                rowRect.anchoredPosition = new Vector2(4f, -(4f + (i * (SecRowHeight + SecRowGap))));
                AddSplitIcon(row.transform, SkillIcons.Secondary(id), 44f, 10f);
                Text name = AddSplitText(row.transform, SecondaryCatalog.Name(id), 64f, 0f, 260f, SecRowHeight, 22, GUIManager.Instance.ValheimOrange, TextAnchor.MiddleLeft);
                name.fontStyle = FontStyle.Bold;
                AddPendingMark(row.transform, staged, 236f, SecRowHeight);
                AddStepper(row.transform, rank.ToString(), SecRowHeight, staged > 0, unspent > 0 && rank < 10, () =>
                {
                    selectedSecondary = id;
                    StageRemove(pendingSecondaries, id);
                    Refresh();
                }, () =>
                {
                    selectedSecondary = id;
                    int room = 10 - (Progress.SecondaryRank(player, id) + PendingOf(pendingSecondaries, id));
                    int have = Progress.UnspentSecondaries(player) - PendingTotal(pendingSecondaries);
                    StageAdd(pendingSecondaries, id, have, room);
                    Refresh();
                }, staged > 0);
            }

            string sel = selectedSecondary;
            int selStaged = PendingOf(pendingSecondaries, sel);
            int selRank = Progress.SecondaryRank(player, sel) + selStaged;
            List<string[]> bonuses = new List<string[]>();
            for (int i = 0; i < ids.Length; i++)
            {
                int rank = Progress.SecondaryRank(player, ids[i]) + PendingOf(pendingSecondaries, ids[i]);
                if (rank > 0)
                {
                    bonuses.Add(new string[] { SecondaryCatalog.Name(ids[i]), SecondaryCatalog.Bonus(ids[i], rank) });
                }
            }

            string each = SecondaryCatalog.Bonus(sel, 0);
            if (each.EndsWith(" each", StringComparison.Ordinal))
            {
                each = each.Substring(0, each.Length - 5);
            }

            BuildDetailsPanel(
                SkillIcons.Secondary(sel),
                SecondaryCatalog.Name(sel),
                "Rank " + selRank + " / 10" + (selStaged > 0 ? "   (+" + selStaged + " pending)" : string.Empty),
                SecondaryCatalog.Effect(sel),
                selRank > 0 ? SecondaryCatalog.Bonus(sel, selRank) : null,
                "Each rank: " + each,
                bonuses);
        }

        /// <summary>
        /// Builds the framed "Active Benefits &amp; Details" panel on the right of the split view:
        /// the selected stat's icon, name, points, description, current bonus, and per-point scaling on top,
        /// then an "All Active Bonuses" list of every stat on this tab that has points.
        /// </summary>
        /// <param name="icon">Icon of the selected stat.</param>
        /// <param name="name">Display name of the selected stat.</param>
        /// <param name="pointsLine">Points or rank line, such as "Points 50 / 100".</param>
        /// <param name="tip">Existing description of the selected stat, shown unchanged.</param>
        /// <param name="bonus">Current bonus text, or null when the stat has no points yet.</param>
        /// <param name="scale">Per-point or per-rank scaling line.</param>
        /// <param name="bonuses">Name and bonus pairs for each stat on this tab that has points.</param>
        private void BuildDetailsPanel(Texture2D icon, string name, string pointsLine, string tip, string bonus, string scale, List<string[]> bonuses)
        {
            float height = SplitTop - SplitBottom;
            float width = SplitRightWidth;
            float center = SplitRightEdge - (width * 0.5f);
            GameObject frame = GUIManager.Instance.CreateButton(
                string.Empty,
                panel.transform,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(center, (SplitTop + SplitBottom) * 0.5f),
                width,
                height);
            frame.name = "vc-row";
            rows.Add(frame);
            Button frameButton = frame.GetComponent<Button>();
            if (frameButton != null)
            {
                frameButton.transition = Selectable.Transition.None;
                frameButton.interactable = false;
            }

            Image frameImage = frame.GetComponent<Image>();
            if (frameImage != null)
            {
                frameImage.color = new Color(0.92f, 0.92f, 0.92f, 1f);
            }

            Text frameText = frame.GetComponentInChildren<Text>();
            if (frameText != null)
            {
                frameText.text = string.Empty;
            }

            Transform t = frame.transform;
            float inner = width - 36f;
            float top = 14f;
            AddPanelText(t, "Active Benefits & Details", 18f, top, inner, 28f, 20, new Color(0.95f, 0.84f, 0.66f, 1f), TextAnchor.MiddleLeft, true);
            top += 30f;
            AddPanelRule(t, top, inner);
            top += 12f;

            AddSplitIcon(t, icon, 64f, 18f, top);
            Text title = AddPanelText(t, name, 94f, top + 4f, inner - 76f, 32f, 26, GUIManager.Instance.ValheimOrange, TextAnchor.MiddleLeft, true);
            title.fontStyle = FontStyle.Bold;
            AddPanelText(t, pointsLine, 94f, top + 36f, inner - 76f, 24f, 16, SplitLabel, TextAnchor.MiddleLeft, false);
            top += 74f;

            Text tipText2 = AddPanelText(t, tip, 18f, top, inner, 24f, 16, SplitBody, TextAnchor.UpperLeft, false);
            float tipHeight = Mathf.Max(22f, tipText2.preferredHeight);
            tipText2.rectTransform.sizeDelta = new Vector2(inner, tipHeight);
            top += tipHeight + 10f;

            // "Current bonus" is its own label row; the value sits on the line below it and takes its full wrapped height,
            // so a value that wraps to two or three lines never runs into the per-point line.
            AddPanelText(t, "Current bonus", 18f, top, inner * 0.45f, 24f, 16, SplitLabel, TextAnchor.MiddleLeft, false);
            if (string.IsNullOrEmpty(bonus))
            {
                AddPanelText(t, "No bonus yet", 18f + (inner * 0.4f), top, inner * 0.6f, 24f, 16, SplitMuted, TextAnchor.MiddleRight, false);
                top += 26f;
            }
            else
            {
                top += 24f;
                Text bonusText = AddPanelText(t, bonus, 18f, top, inner, 24f, 17, SplitGold, TextAnchor.UpperRight, true);
                float bonusHeight = Mathf.Max(22f, bonusText.preferredHeight);
                bonusText.rectTransform.sizeDelta = new Vector2(inner, bonusHeight);
                top += bonusHeight + 4f;
            }

            Text scaleText = AddPanelText(t, scale, 18f, top, inner, 22f, 14, SplitLabel, TextAnchor.UpperLeft, false);
            float scaleHeight = Mathf.Max(20f, scaleText.preferredHeight);
            scaleText.rectTransform.sizeDelta = new Vector2(inner, scaleHeight);
            top += scaleHeight + 10f;

            AddPanelText(t, "All Active Bonuses", 18f, top, inner, 26f, 19, new Color(0.95f, 0.84f, 0.66f, 1f), TextAnchor.MiddleLeft, true);
            top += 28f;
            AddPanelRule(t, top, inner);
            top += 8f;

            float listHeight = height - top - 12f;
            if (bonuses.Count == 0)
            {
                AddPanelText(t, "No bonus yet", 18f, top + 4f, inner, 24f, 15, SplitMuted, TextAnchor.UpperLeft, false);
                bonusScroll = null;
                return;
            }

            const float lineHeight = 24f;
            const float rowGap = 4f;
            // Measure each row at the narrower width used when a scrollbar shows, so wrapping is never underestimated.
            float lineWidth = inner - 14f;
            float[] rowHeights = new float[bonuses.Count];
            float contentHeight = 0f;
            for (int i = 0; i < bonuses.Count; i++)
            {
                Text probeName = AddPanelText(t, bonuses[i][0], 0f, 0f, lineWidth * 0.42f, lineHeight, 15, GUIManager.Instance.ValheimOrange, TextAnchor.UpperLeft, true);
                Text probeValue = AddPanelText(t, bonuses[i][1], lineWidth * 0.42f, 0f, lineWidth * 0.58f, lineHeight, 15, SplitGold, TextAnchor.UpperRight, true);
                rowHeights[i] = Mathf.Max(lineHeight, Mathf.Max(probeName.preferredHeight, probeValue.preferredHeight));
                // Moved outside the panel so they are not drawn before Destroy removes them at the end of the frame.
                probeName.rectTransform.anchoredPosition = new Vector2(-10000f, 0f);
                probeValue.rectTransform.anchoredPosition = new Vector2(-10000f, 0f);
                UnityEngine.Object.Destroy(probeName.gameObject);
                UnityEngine.Object.Destroy(probeValue.gameObject);
                contentHeight += rowHeights[i] + (i > 0 ? rowGap : 0f);
            }

            bool scrolls = contentHeight > listHeight;
            RectTransform content;
            if (bonusScrollTab != tab)
            {
                bonusScrollPos = 1f;
                bonusScrollTab = tab;
            }

            bonusScroll = MakeSplitScroll(t, Vector2.zero, new Vector2(inner, listHeight), Mathf.Max(contentHeight, listHeight), bonusScrollPos, out content);
            RectTransform scrollRect = bonusScroll.GetComponent<RectTransform>();
            scrollRect.anchorMin = new Vector2(0f, 1f);
            scrollRect.anchorMax = new Vector2(0f, 1f);
            scrollRect.pivot = new Vector2(0f, 1f);
            scrollRect.anchoredPosition = new Vector2(18f, -top);
            // Same ~0.1 scrollDelta per notch as the Secondary Skills list, so 600 moves about 60px.
            bonusScroll.scrollSensitivity = 600f;
            if (scrolls)
            {
                AddSplitScrollbar(bonusScroll, listHeight);
            }

            float y = 0f;
            for (int i = 0; i < bonuses.Count; i++)
            {
                float rowHeight = rowHeights[i];
                Text n = AddPanelText(content, bonuses[i][0], 0f, y, lineWidth * 0.42f, rowHeight, 15, GUIManager.Instance.ValheimOrange, TextAnchor.UpperLeft, true);
                n.horizontalOverflow = HorizontalWrapMode.Wrap;
                AddPanelText(content, bonuses[i][1], lineWidth * 0.42f, y, lineWidth * 0.58f, rowHeight, 15, SplitGold, TextAnchor.UpperRight, true);
                y += rowHeight + rowGap;
            }
        }

        /// <summary>
        /// Creates one framed, clickable stat row for the left column of the split view.
        /// The selected row is tinted warm and outlined in bright Valheim orange.
        /// </summary>
        /// <param name="parent">Transform the row is placed under.</param>
        /// <param name="selected">True when this row is the stat shown on the right.</param>
        /// <param name="x">Horizontal position relative to the parent's center.</param>
        /// <param name="y">Vertical position relative to the parent's center.</param>
        /// <param name="width">Row width.</param>
        /// <param name="height">Row height.</param>
        /// <param name="action">Called when the row is clicked.</param>
        /// <returns>The row button object.</returns>
        private GameObject MakeSplitRow(Transform parent, bool selected, float x, float y, float width, float height, UnityEngine.Events.UnityAction action)
        {
            GameObject button = GUIManager.Instance.CreateButton(
                string.Empty,
                parent,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(x, y),
                width,
                height);
            button.name = "vc-row";
            if (parent == panel.transform)
            {
                rows.Add(button);
            }

            if (action != null)
            {
                button.GetComponent<Button>().onClick.AddListener(action);
            }

            Text text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.text = string.Empty;
            }

            Image image = button.GetComponent<Image>();
            if (image != null)
            {
                image.color = selected ? new Color(1f, 0.8f, 0.55f, 1f) : Color.white;
                Outline outline = button.GetComponent<Outline>();
                if (selected)
                {
                    if (outline == null)
                    {
                        outline = button.AddComponent<Outline>();
                    }

                    outline.effectColor = new Color(1f, 0.66f, 0.22f, 1f);
                    outline.effectDistance = new Vector2(3f, -3f);
                }
            }

            return button;
        }

        /// <summary>
        /// Adds the compact [-] value [+] stepper to the right side of a split-view row.
        /// </summary>
        /// <param name="row">Row the stepper belongs to.</param>
        /// <param name="value">Current points or rank, shown between the buttons.</param>
        /// <param name="rowHeight">Height of the row, used to size the buttons.</param>
        /// <param name="canRemove">False when the minus button should look dimmed.</param>
        /// <param name="canAdd">False when the plus button should look dimmed.</param>
        /// <param name="minus">Called when minus is clicked.</param>
        /// <param name="plus">Called when plus is clicked.</param>
        /// <param name="pendingLook">True when the shown value includes staged points, which paints it bright green.</param>
        private void AddStepper(Transform row, string value, float rowHeight, bool canRemove, bool canAdd, UnityEngine.Events.UnityAction minus, UnityEngine.Events.UnityAction plus, bool pendingLook)
        {
            float size = Mathf.Min(42f, rowHeight - 16f);
            AddStepButton(row, "-", -(10f + (size * 0.5f) + 58f + size), size, canRemove, minus);
            Text val = AddSplitText(row, value, 0f, 0f, 54f, rowHeight, 24, pendingLook ? PendingGreen : GUIManager.Instance.ValheimOrange, TextAnchor.MiddleCenter);
            RectTransform vr = val.rectTransform;
            vr.anchorMin = new Vector2(1f, 0.5f);
            vr.anchorMax = new Vector2(1f, 0.5f);
            vr.pivot = new Vector2(1f, 0.5f);
            vr.anchoredPosition = new Vector2(-(10f + size + 2f), 0f);
            val.fontStyle = FontStyle.Bold;
            AddStepButton(row, "+", -(10f + (size * 0.5f)), size, canAdd, plus);
        }

        /// <summary>
        /// Shows a small "+N" beside a stat name while N points are staged on it and not yet accepted.
        /// </summary>
        /// <param name="row">Row the mark belongs to.</param>
        /// <param name="staged">Staged points on this stat.</param>
        /// <param name="left">Distance from the row's left edge.</param>
        /// <param name="rowHeight">Height of the row.</param>
        private void AddPendingMark(Transform row, int staged, float left, float rowHeight)
        {
            if (staged <= 0)
            {
                return;
            }

            Text mark = AddSplitText(row, "+" + staged, left, 0f, 70f, rowHeight, 18, PendingGreen, TextAnchor.MiddleLeft);
            mark.fontStyle = FontStyle.Bold;
        }

        /// <summary>
        /// Dims a footer button's label when it cannot do anything right now.
        /// </summary>
        /// <param name="button">Button to restyle.</param>
        /// <param name="enabledLook">False for the muted look.</param>
        private static void SetButtonLook(GameObject button, bool enabledLook)
        {
            Text text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.color = enabledLook ? GUIManager.Instance.ValheimOrange : SplitMuted;
            }
        }

        /// <summary>
        /// Moves "Pick a class." above the class button grid, centered on the panel, while no class is shown.
        /// Otherwise restores the description to the portrait layout set by <see cref="LayoutClassHeader"/>.
        /// </summary>
        /// <param name="prompt">True when the Class tab shows "Pick a class." because no class is saved or pending.</param>
        private void PlaceClassPrompt(bool prompt)
        {
            if (description == null)
            {
                return;
            }

            RectTransform rect = description.rectTransform;
            if (prompt)
            {
                // Between the status line (bottom about -116 from the top) and the first button row (top about -133).
                rect.anchorMin = new Vector2(0.5f, 1f);
                rect.anchorMax = new Vector2(0.5f, 1f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(0f, -124f);
                rect.sizeDelta = new Vector2(620f, 26f);
                description.alignment = TextAnchor.MiddleCenter;
            }
        }

        /// <summary>
        /// Sizes and places the class portrait and description. Once a class is accepted the class list is
        /// hidden, so both move up into that space and the portrait grows, keeping its 2:1 aspect ratio.
        /// </summary>
        /// <param name="locked">True when the Class tab shows an accepted class without the class list.</param>
        private void LayoutClassHeader(bool locked)
        {
            if (portrait != null)
            {
                RectTransform rect = portrait.rectTransform;
                // Locked view: the 400-wide portrait starts on the left edge of the left skill column (-240 - 450/2 = -465).
                rect.anchoredPosition = locked ? new Vector2(-265f, 176f) : new Vector2(-340f, 120f);
                rect.sizeDelta = locked ? new Vector2(400f, 200f) : new Vector2(280f, 140f);
            }

            if (description != null)
            {
                RectTransform rect = description.rectTransform;
                // Undo the top-anchored "Pick a class." placement before positioning the description.
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                description.alignment = TextAnchor.UpperLeft;
                // Locked view: description sits right of the portrait (portrait right edge -65, 18 padding)
                // and ends on the right edge of the right skill column (240 + 450/2 = 465). Top matches the portrait top.
                rect.anchoredPosition = locked ? new Vector2(209f, 176f) : new Vector2(140f, 120f);
                rect.sizeDelta = locked ? new Vector2(512f, 200f) : new Vector2(620f, 130f);
            }
        }

        private void AddStepButton(Transform row, string label, float rightOffset, float size, bool enabledLook, UnityEngine.Events.UnityAction action)
        {
            GameObject button = GUIManager.Instance.CreateButton(
                label,
                row,
                new Vector2(1f, 0.5f),
                new Vector2(1f, 0.5f),
                new Vector2(rightOffset, 0f),
                size,
                size);
            button.name = "vc-step";
            RectTransform rect = button.GetComponent<RectTransform>();
            rect.pivot = new Vector2(0.5f, 0.5f);
            if (action != null)
            {
                button.GetComponent<Button>().onClick.AddListener(action);
            }

            Text text = button.GetComponentInChildren<Text>();
            if (text != null)
            {
                text.fontSize = 24;
                text.resizeTextForBestFit = false;
                text.alignment = TextAnchor.MiddleCenter;
                text.color = enabledLook ? GUIManager.Instance.ValheimOrange : SplitMuted;
            }

            if (!enabledLook)
            {
                Image image = button.GetComponent<Image>();
                if (image != null)
                {
                    image.color = new Color(0.7f, 0.7f, 0.7f, 1f);
                }
            }
        }

        private void AddSplitIcon(Transform parent, Texture2D texture, float size, float left)
        {
            AddSplitIcon(parent, texture, size, left, -1f);
        }

        /// <summary>
        /// Places a stat icon on the left side of a row or panel.
        /// </summary>
        /// <param name="parent">Transform the icon is placed under.</param>
        /// <param name="texture">Icon texture.</param>
        /// <param name="size">Icon width and height.</param>
        /// <param name="left">Distance from the parent's left edge.</param>
        /// <param name="top">Distance from the parent's top edge, or a negative value to center vertically.</param>
        private void AddSplitIcon(Transform parent, Texture2D texture, float size, float left, float top)
        {
            GameObject go = new GameObject("vc-stat-icon", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            if (top < 0f)
            {
                rect.anchorMin = new Vector2(0f, 0.5f);
                rect.anchorMax = new Vector2(0f, 0.5f);
                rect.pivot = new Vector2(0f, 0.5f);
                rect.anchoredPosition = new Vector2(left, 0f);
            }
            else
            {
                rect.anchorMin = new Vector2(0f, 1f);
                rect.anchorMax = new Vector2(0f, 1f);
                rect.pivot = new Vector2(0f, 1f);
                rect.anchoredPosition = new Vector2(left, -top);
            }

            rect.sizeDelta = new Vector2(size, size);
            RawImage image = go.GetComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
        }

        private Text AddSplitText(Transform parent, string label, float left, float y, float width, float height, int size, Color color, TextAnchor align)
        {
            Text text = AddPanelText(parent, label, left, 0f, width, height, size, color, align, true);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(left, y);
            return text;
        }

        /// <summary>
        /// Adds a text label positioned from the top-left corner of its parent.
        /// </summary>
        /// <param name="parent">Transform the label is placed under.</param>
        /// <param name="label">Text to show.</param>
        /// <param name="left">Distance from the parent's left edge.</param>
        /// <param name="top">Distance from the parent's top edge.</param>
        /// <param name="width">Label width.</param>
        /// <param name="height">Label height.</param>
        /// <param name="size">Font size.</param>
        /// <param name="color">Text color.</param>
        /// <param name="align">Text alignment.</param>
        /// <param name="bold">True for the bold Averia face.</param>
        /// <returns>The created text.</returns>
        private Text AddPanelText(Transform parent, string label, float left, float top, float width, float height, int size, Color color, TextAnchor align, bool bold)
        {
            GameObject go = GUIManager.Instance.CreateText(
                label ?? string.Empty,
                parent,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(left, -top),
                bold ? GUIManager.Instance.AveriaSerifBold : GUIManager.Instance.AveriaSerifBold,
                size,
                color,
                true,
                Color.black,
                width,
                height,
                false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(left, -top);
            Text text = go.GetComponent<Text>();
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.alignment = align;
            text.raycastTarget = false;
            text.supportRichText = true;
            return text;
        }

        private void AddPanelRule(Transform parent, float top, float width)
        {
            GameObject go = new GameObject("vc-rule", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(18f, -top);
            rect.sizeDelta = new Vector2(width, 2f);
            Image image = go.GetComponent<Image>();
            image.color = new Color(0.79f, 0.54f, 0.21f, 0.6f);
            image.raycastTarget = false;
        }

        /// <summary>
        /// Creates a vertical scroll area with a clipped viewport and a top-anchored content holder.
        /// </summary>
        /// <param name="parent">Transform the scroll area is placed under.</param>
        /// <param name="position">Position of the scroll area relative to the parent's center.</param>
        /// <param name="size">Viewport width and height.</param>
        /// <param name="contentHeight">Height of the scrolling content.</param>
        /// <param name="normalized">Vertical scroll position to restore, 1 at the top.</param>
        /// <param name="content">Receives the content holder that rows are placed in.</param>
        /// <returns>The scroll rect.</returns>
        private ScrollRect MakeSplitScroll(Transform parent, Vector2 position, Vector2 size, float contentHeight, float normalized, out RectTransform content)
        {
            GameObject root = new GameObject("vc-scroll", typeof(RectTransform), typeof(Image), typeof(RectMask2D), typeof(ScrollRect));
            root.transform.SetParent(parent, false);
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
            Image bg = root.GetComponent<Image>();
            bg.color = new Color(0f, 0f, 0f, 0.01f);

            GameObject holder = new GameObject("vc-scroll-content", typeof(RectTransform));
            holder.transform.SetParent(root.transform, false);
            content = holder.GetComponent<RectTransform>();
            content.anchorMin = new Vector2(0f, 1f);
            content.anchorMax = new Vector2(1f, 1f);
            content.pivot = new Vector2(0.5f, 1f);
            content.anchoredPosition = Vector2.zero;
            content.sizeDelta = new Vector2(0f, contentHeight);

            ScrollRect scroll = root.GetComponent<ScrollRect>();
            scroll.content = content;
            scroll.viewport = rect;
            scroll.horizontal = false;
            scroll.vertical = contentHeight > size.y + 0.5f;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 30f;
            scroll.inertia = true;
            Canvas.ForceUpdateCanvases();
            scroll.verticalNormalizedPosition = Mathf.Clamp01(normalized);
            return scroll;
        }

        /// <summary>
        /// Adds a thin vertical scrollbar on the right edge of a split-view scroll area.
        /// </summary>
        /// <param name="scroll">Scroll area to attach the scrollbar to.</param>
        /// <param name="height">Scrollbar height.</param>
        private void AddSplitScrollbar(ScrollRect scroll, float height)
        {
            GameObject bar = new GameObject("vc-scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
            bar.transform.SetParent(scroll.transform, false);
            RectTransform rect = bar.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(1f, 0f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-2f, 0f);
            rect.sizeDelta = new Vector2(8f, -4f);
            Image back = bar.GetComponent<Image>();
            back.color = new Color(0f, 0f, 0f, 0.45f);

            GameObject area = new GameObject("Sliding Area", typeof(RectTransform));
            area.transform.SetParent(bar.transform, false);
            RectTransform areaRect = area.GetComponent<RectTransform>();
            areaRect.anchorMin = Vector2.zero;
            areaRect.anchorMax = Vector2.one;
            areaRect.offsetMin = new Vector2(1f, 1f);
            areaRect.offsetMax = new Vector2(-1f, -1f);

            GameObject handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(area.transform, false);
            RectTransform handleRect = handle.GetComponent<RectTransform>();
            handleRect.anchorMin = Vector2.zero;
            handleRect.anchorMax = Vector2.one;
            handleRect.offsetMin = Vector2.zero;
            handleRect.offsetMax = Vector2.zero;
            Image handleImage = handle.GetComponent<Image>();
            handleImage.color = new Color(0.85f, 0.58f, 0.24f, 0.95f);

            Scrollbar scrollbar = bar.GetComponent<Scrollbar>();
            scrollbar.handleRect = handleRect;
            scrollbar.targetGraphic = handleImage;
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scroll.verticalScrollbar = scrollbar;
            scroll.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
        }

        private void RememberScroll()
        {
            if (secondaryScroll != null)
            {
                secondaryScrollPos = secondaryScroll.verticalNormalizedPosition;
            }

            secondaryScroll = null;
            if (bonusScroll != null)
            {
                bonusScrollPos = bonusScroll.verticalNormalizedPosition;
            }

            bonusScroll = null;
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


        /// <summary>
        /// Draws the 4th F8 panel (Settings) with 0%-200% sliders and direct numeric input boxes
        /// for the local player's own class ability SFX volume and other players' class ability SFX volume.
        /// </summary>
        private void ShowSettings()
        {
            const float width = 940f;
            const float height = 600f;
            GameObject frame = GUIManager.Instance.CreateButton(
                string.Empty,
                panel.transform,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                new Vector2(0f, -24f),
                width,
                height);
            frame.name = "vc-row";
            rows.Add(frame);

            Button frameButton = frame.GetComponent<Button>();
            if (frameButton != null)
            {
                frameButton.transition = Selectable.Transition.None;
                frameButton.interactable = false;
            }

            Image frameImage = frame.GetComponent<Image>();
            if (frameImage != null)
            {
                frameImage.color = new Color(0.92f, 0.92f, 0.92f, 1f);
            }

            Text frameText = frame.GetComponentInChildren<Text>();
            if (frameText != null)
            {
                frameText.text = string.Empty;
            }

            Transform t = frame.transform;
            float inner = width - 64f;
            float top = 20f;

            AddPanelText(t, "Settings", 32f, top, inner, 34f, 24, GUIManager.Instance.ValheimOrange, TextAnchor.MiddleLeft, true);
            top += 36f;
            AddPanelText(t, "Adjust sound effect volume for class abilities and spells (0% - 200%).", 32f, top, inner, 24f, 15, SplitLabel, TextAnchor.MiddleLeft, false);
            top += 28f;
            AddPanelRule(t, top, inner);
            top += 16f;

            AddVolumeSettingRow(
                t,
                32f,
                top,
                inner,
                "Your Class Ability SFX Volume",
                "Sound effects played by your own class abilities and spells.",
                ClassAudio.SelfVolumePercent,
                value => ClassAudio.SelfVolumePercent = value);

            top += 128f;
            AddPanelRule(t, top, inner);
            top += 16f;

            AddVolumeSettingRow(
                t,
                32f,
                top,
                inner,
                "Other Players' Class Ability SFX Volume",
                "Sound effects played by other players' class abilities and spells.",
                ClassAudio.OthersVolumePercent,
                value => ClassAudio.OthersVolumePercent = value);

            top += 128f;
            AddPanelRule(t, top, inner);
            top += 16f;

            AddVolumeSettingRow(
                t,
                32f,
                top,
                inner,
                "Bard Music Volume",
                "Music from your own Bard songs and from other Bards (0% - 100%).",
                Mathf.RoundToInt(ClassAudio.BardMusicVolume * 100f),
                value => ClassAudio.BardMusicVolume = value / 100f,
                100);

            top += 136f;
            GameObject resetBtn = GUIManager.Instance.CreateButton(
                "Reset to 100%",
                t,
                new Vector2(0f, 1f),
                new Vector2(0f, 1f),
                new Vector2(32f, -top),
                170f,
                34f);
            RectTransform resetRect = resetBtn.GetComponent<RectTransform>();
            resetRect.pivot = new Vector2(0f, 1f);
            resetBtn.GetComponent<Button>().onClick.AddListener(() =>
            {
                ClassAudio.SelfVolumePercent = ClassAudio.DefaultPercent;
                ClassAudio.OthersVolumePercent = ClassAudio.DefaultPercent;
                ClassAudio.BardMusicVolume = 1f;
                Refresh();
            });
        }

        private void AddVolumeSettingRow(
            Transform parent,
            float left,
            float top,
            float width,
            string title,
            string subtitle,
            int initialValue,
            Action<int> onChanged,
            int max = ClassAudio.MaxPercent)
        {
            AddPanelText(parent, title, left, top, width, 28f, 19, new Color(1f, 0.94f, 0.80f, 1f), TextAnchor.MiddleLeft, true);
            AddPanelText(parent, subtitle, left, top + 28f, width, 22f, 14, SplitLabel, TextAnchor.MiddleLeft, false);

            float controlTop = top + 64f;
            float sliderWidth = width - 160f;
            Slider slider = MakeSettingsSlider(parent, left, controlTop, sliderWidth, 28f, ClassAudio.MinPercent, max, initialValue);
            InputField input = MakeSettingsNumberInput(parent, left + sliderWidth + 24f, controlTop - 4f, 86f, 36f, initialValue.ToString());
            AddPanelText(parent, "%", left + sliderWidth + 116f, controlTop - 2f, 30f, 32f, 18, SplitGold, TextAnchor.MiddleLeft, true);

            // Range markers under the slider (0%, 100%, 200%).
            AddPanelText(parent, "0%", left, controlTop + 32f, 60f, 20f, 13, SplitMuted, TextAnchor.MiddleLeft, false);
            AddPanelText(parent, (max / 2) + "%", left + (sliderWidth * 0.5f) - 35f, controlTop + 32f, 70f, 20f, 13, SplitLabel, TextAnchor.MiddleCenter, false);
            AddPanelText(parent, max + "%", left + sliderWidth - 60f, controlTop + 32f, 60f, 20f, 13, SplitMuted, TextAnchor.MiddleRight, false);

            settingsInputs.Add(input);

            bool syncing = false;
            slider.onValueChanged.AddListener(raw =>
            {
                if (syncing)
                {
                    return;
                }

                syncing = true;
                int val = Mathf.Clamp(Mathf.RoundToInt(raw), ClassAudio.MinPercent, max);
                onChanged(val);
                string text = val.ToString();
                if (input.text != text)
                {
                    input.text = text;
                }

                syncing = false;
            });

            input.onValueChanged.AddListener(raw =>
            {
                if (syncing || string.IsNullOrEmpty(raw))
                {
                    return;
                }

                int parsed;
                if (!int.TryParse(raw, out parsed))
                {
                    return;
                }

                syncing = true;
                int val = Mathf.Clamp(parsed, ClassAudio.MinPercent, max);
                onChanged(val);
                if (Mathf.RoundToInt(slider.value) != val)
                {
                    slider.value = val;
                }

                syncing = false;
            });

            input.onEndEdit.AddListener(raw =>
            {
                if (syncing)
                {
                    return;
                }

                syncing = true;
                int parsed;
                int val = int.TryParse(raw, out parsed)
                    ? Mathf.Clamp(parsed, ClassAudio.MinPercent, max)
                    : Mathf.Clamp(Mathf.RoundToInt(slider.value), ClassAudio.MinPercent, max);
                onChanged(val);
                slider.value = val;
                input.text = val.ToString();
                syncing = false;
            });
        }

        private static Slider MakeSettingsSlider(Transform parent, float left, float top, float width, float height, int min, int max, int current)
        {
            GameObject root = new GameObject("vc-slider", typeof(RectTransform), typeof(Slider));
            root.transform.SetParent(parent, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 1f);
            rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(left, -top);
            rt.sizeDelta = new Vector2(width, height);

            // Track background
            GameObject bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
            bg.transform.SetParent(root.transform, false);
            RectTransform bgRt = bg.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0f, 0.32f);
            bgRt.anchorMax = new Vector2(1f, 0.68f);
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            bg.GetComponent<Image>().color = new Color(0.14f, 0.12f, 0.10f, 0.95f);

            // 100% center tick mark
            GameObject tick = new GameObject("CenterTick", typeof(RectTransform), typeof(Image));
            tick.transform.SetParent(root.transform, false);
            RectTransform tickRt = tick.GetComponent<RectTransform>();
            tickRt.anchorMin = new Vector2(0.5f, 0.18f);
            tickRt.anchorMax = new Vector2(0.5f, 0.82f);
            tickRt.sizeDelta = new Vector2(2f, 0f);
            tickRt.anchoredPosition = Vector2.zero;
            Image tickImg = tick.GetComponent<Image>();
            tickImg.color = new Color(0.85f, 0.76f, 0.63f, 0.65f);
            tickImg.raycastTarget = false;

            // Fill area
            GameObject fillArea = new GameObject("Fill Area", typeof(RectTransform));
            fillArea.transform.SetParent(root.transform, false);
            RectTransform fillAreaRt = fillArea.GetComponent<RectTransform>();
            fillAreaRt.anchorMin = new Vector2(0f, 0.32f);
            fillAreaRt.anchorMax = new Vector2(1f, 0.68f);
            fillAreaRt.offsetMin = Vector2.zero;
            fillAreaRt.offsetMax = Vector2.zero;

            GameObject fill = new GameObject("Fill", typeof(RectTransform), typeof(Image));
            fill.transform.SetParent(fillArea.transform, false);
            RectTransform fillRt = fill.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = Vector2.zero;
            fillRt.offsetMax = Vector2.zero;
            fill.GetComponent<Image>().color = GUIManager.Instance.ValheimOrange;

            // Handle slide area
            GameObject handleArea = new GameObject("Handle Slide Area", typeof(RectTransform));
            handleArea.transform.SetParent(root.transform, false);
            RectTransform handleAreaRt = handleArea.GetComponent<RectTransform>();
            handleAreaRt.anchorMin = Vector2.zero;
            handleAreaRt.anchorMax = Vector2.one;
            handleAreaRt.offsetMin = new Vector2(5f, 0f);
            handleAreaRt.offsetMax = new Vector2(-5f, 0f);

            GameObject handle = new GameObject("Handle", typeof(RectTransform), typeof(Image));
            handle.transform.SetParent(handleArea.transform, false);
            RectTransform handleRt = handle.GetComponent<RectTransform>();
            handleRt.sizeDelta = new Vector2(10f, 16f);
            Image handleImg = handle.GetComponent<Image>();
            handleImg.color = new Color(1f, 0.90f, 0.70f, 1f);

            Slider slider = root.GetComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = handleRt;
            slider.targetGraphic = handleImg;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = min;
            slider.maxValue = max;
            slider.wholeNumbers = true;
            slider.value = Mathf.Clamp(current, min, max);
            return slider;
        }

        private static InputField MakeSettingsNumberInput(Transform parent, float left, float top, float width, float height, string initialText)
        {
            GameObject border = new GameObject("vc-input-border", typeof(RectTransform), typeof(Image));
            border.transform.SetParent(parent, false);
            RectTransform borderRt = border.GetComponent<RectTransform>();
            borderRt.anchorMin = new Vector2(0f, 1f);
            borderRt.anchorMax = new Vector2(0f, 1f);
            borderRt.pivot = new Vector2(0f, 1f);
            borderRt.anchoredPosition = new Vector2(left, -top);
            borderRt.sizeDelta = new Vector2(width, height);
            border.GetComponent<Image>().color = new Color(0.55f, 0.44f, 0.30f, 0.95f);

            GameObject box = new GameObject("vc-input", typeof(RectTransform), typeof(Image), typeof(InputField));
            box.transform.SetParent(border.transform, false);
            RectTransform boxRt = box.GetComponent<RectTransform>();
            boxRt.anchorMin = Vector2.zero;
            boxRt.anchorMax = Vector2.one;
            boxRt.offsetMin = new Vector2(2f, 2f);
            boxRt.offsetMax = new Vector2(-2f, -2f);
            Image boxImg = box.GetComponent<Image>();
            boxImg.color = new Color(0.11f, 0.10f, 0.09f, 0.98f);

            GameObject textGo = new GameObject("Text", typeof(RectTransform), typeof(Text));
            textGo.transform.SetParent(box.transform, false);
            RectTransform textRt = textGo.GetComponent<RectTransform>();
            textRt.anchorMin = Vector2.zero;
            textRt.anchorMax = Vector2.one;
            textRt.offsetMin = new Vector2(6f, 2f);
            textRt.offsetMax = new Vector2(-6f, -2f);
            Text text = textGo.GetComponent<Text>();
            text.font = GUIManager.Instance.AveriaSerifBold;
            text.fontSize = 18;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color(1f, 0.96f, 0.86f, 1f);
            text.supportRichText = false;

            InputField input = box.GetComponent<InputField>();
            input.targetGraphic = boxImg;
            input.textComponent = text;
            input.contentType = InputField.ContentType.IntegerNumber;
            input.characterLimit = 3;
            input.selectionColor = new Color(0.95f, 0.55f, 0.15f, 0.45f);
            input.caretColor = new Color(1f, 0.86f, 0.55f, 1f);
            input.text = initialText;
            return input;
        }

        private void ClearRows()
        {
            RememberScroll();
            settingsInputs.Clear();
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
