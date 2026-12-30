using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Catalog;
using ValheimClasses.Gameplay;
using ValheimClasses.State;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Skill buttons that take the place of the item hotbar while the swap key is on.
    /// </summary>
    public sealed class SkillBar
    {
        private readonly List<GameObject> slots = new List<GameObject>();
        private readonly List<string> buttons = new List<string>();
        private readonly List<RawImage> icons = new List<RawImage>();
        private readonly List<Image> sweeps = new List<Image>();
        private static Sprite sweepSprite;
        private int shownLevel = -1;
        private int shownRevision = -1;
        private int shownLearnedRevision = -1;
        private string shownClass;
        private HotkeyBar vanilla;
        private Vector3 barOrigin;
        private Vector3 barStep;
        private Vector2 barSize;
        private bool barMeasured;

        public static bool Swapped { get; private set; }

        /// <summary>
        /// True when a menu, the inventory, or the chat box is not eating the keys.
        /// </summary>
        public static bool AcceptingKeys()
        {
            if (Console.IsVisible() || InventoryGui.IsVisible() || Menu.IsVisible() || TextInput.IsVisible() || ClassBook.AnyInputFocused)
            {
                return false;
            }

            return Chat.instance == null || !Chat.instance.IsChatDialogWindowVisible();
        }

        /// <summary>
        /// Swaps the item hotbar and the skill hotbar.
        /// </summary>
        public void ToggleSwap()
        {
            if (Meditation.Active)
            {
                return;
            }

            if (Swapped && InDruidForm())
            {
                Player shaped = Player.m_localPlayer;
                if (shaped != null)
                {
                    shaped.Message(MessageHud.MessageType.Center, "You cannot use the item bar while in druid form.");
                }

                return;
            }

            Swapped = !Swapped;
            EnforceVanilla();
            if (Player.m_localPlayer != null)
            {
                Player.m_localPlayer.Message(MessageHud.MessageType.Center, Swapped ? "Skill bar" : "Item bar");
            }
        }

        /// <summary>
        /// True while the local player is in a druid animal form.
        /// </summary>
        /// <returns>True when the local player has a shape status.</returns>
        public static bool InDruidForm()
        {
            Player player = Player.m_localPlayer;
            return player != null && Statuses.Find(player, "vc_shape") != null;
        }

        public void Tick(bool bookOpen)
        {
            if (!Swapped && InDruidForm())
            {
                Swapped = true;
            }

            EnforceVanilla();
            Player player = Player.m_localPlayer;

            // No playable bar while meditating. Only the Meditate key still works.
            if (Meditation.Active)
            {
                Hide();
                ReadMeditateKey(player);
                return;
            }

            bool show = Swapped
                && !bookOpen
                && player != null
                && GUIManager.CustomGUIFront != null
                && !string.IsNullOrEmpty(ClassSave.GetClassId());
            if (!show)
            {
                Hide();
                return;
            }

            string classId = ClassSave.GetClassId();
            int level = Progress.GetLevel(player);
            BarLayout.Ensure(player, classId);
            bool broken = slots.Count != BarLayout.Slots;
            for (int i = 0; i < slots.Count && !broken; i++)
            {
                if (slots[i] == null)
                {
                    broken = true;
                }
            }

            if (shownClass != classId || shownLevel != level || shownRevision != BarLayout.Revision || shownLearnedRevision != LearnedSkills.Revision || broken)
            {
                Rebuild(player);
            }
            else
            {
                Show();
            }

            ReadNumberKeys();
            Align();
            RefreshReadiness(player);
            RefreshIntervention(player, classId);
        }

        // Divine Intervention is a passive, so it has no bar slot. A Cleric who has it sees a small
        // phoenix marker just past the last skill slot: bright with "Ready" while it is available,
        // dimmed under a full cooldown sweep with "Spent" after it has saved them, until they rest.
        private GameObject intervention;
        private RawImage interventionIcon;
        private Image interventionSweep;
        private Text interventionLabel;

        private void RefreshIntervention(Player player, string classId)
        {
            bool show = player != null && classId == "cleric" && SkillMath.Stat(player, "cheatDeath") > 0f && slots.Count > 0 && slots[0] != null && slots[0].activeSelf && barMeasured;
            if (!show)
            {
                if (intervention != null)
                {
                    intervention.SetActive(false);
                }

                return;
            }

            if (intervention == null)
            {
                SkillDef row = null;
                foreach (SkillDef skill in SkillCatalog.All)
                {
                    if (skill.ClassId == "cleric" && skill.Button == "intervention")
                    {
                        row = skill;
                        break;
                    }
                }

                intervention = GUIManager.Instance.CreateButton(
                    string.Empty,
                    slots[0].transform.parent,
                    new Vector2(0.5f, 0.5f),
                    new Vector2(0.5f, 0.5f),
                    Vector2.zero,
                    70f,
                    48f);
                intervention.name = "vc-divine-intervention";
                Button button = intervention.GetComponent<Button>();
                if (button != null)
                {
                    button.interactable = false;
                    button.transition = Selectable.Transition.None;
                }

                LayoutElement layout = intervention.GetComponent<LayoutElement>();
                if (layout == null)
                {
                    layout = intervention.AddComponent<LayoutElement>();
                }

                layout.ignoreLayout = true;
                if (row != null)
                {
                    interventionIcon = AddMark(intervention, SkillIcons.For(row));
                }

                interventionSweep = AddSweep(intervention);
                Text text = intervention.GetComponentInChildren<Text>();
                if (text != null)
                {
                    text.text = string.Empty;
                }

                GameObject labelGo = new GameObject("vc-di-label", typeof(RectTransform), typeof(Text));
                labelGo.transform.SetParent(intervention.transform, false);
                RectTransform lr = labelGo.GetComponent<RectTransform>();
                lr.anchorMin = Vector2.zero;
                lr.anchorMax = Vector2.one;
                lr.offsetMin = new Vector2(2f, 2f);
                lr.offsetMax = new Vector2(-3f, -2f);
                interventionLabel = labelGo.GetComponent<Text>();
                interventionLabel.font = text != null ? text.font : interventionLabel.font;
                interventionLabel.fontSize = 13;
                interventionLabel.alignment = TextAnchor.LowerRight;
                interventionLabel.raycastTarget = false;
                Outline outline = labelGo.AddComponent<Outline>();
                outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
                outline.effectDistance = new Vector2(1.2f, -1.2f);
            }

            intervention.SetActive(true);
            RectTransform rect = intervention.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = barSize * 0.8f;
            rect.position = barOrigin + (barStep * slots.Count);

            bool spent = SaveSync.Read(player, "ValheimClasses.CheatDeath") == "1";
            if (interventionIcon != null)
            {
                interventionIcon.color = spent ? new Color(0.4f, 0.4f, 0.4f, 1f) : Color.white;
            }

            if (interventionSweep != null)
            {
                interventionSweep.enabled = spent;
                interventionSweep.fillAmount = spent ? 1f : 0f;
            }

            if (interventionLabel != null)
            {
                interventionLabel.text = spent ? "Spent" : "Ready";
                interventionLabel.color = spent ? new Color(0.85f, 0.6f, 0.55f, 1f) : new Color(1f, 0.95f, 0.8f, 1f);
            }
        }

        private void ReadNumberKeys()
        {
            if (!AcceptingKeys())
            {
                return;
            }

            for (int i = 0; i < buttons.Count && i < BarLayout.Slots; i++)
            {
                if (string.IsNullOrEmpty(buttons[i]))
                {
                    continue;
                }

                KeyCode key = i == 9 ? KeyCode.Alpha0 : (KeyCode)((int)KeyCode.Alpha1 + i);
                if (!Input.GetKeyDown(key))
                {
                    continue;
                }

                SkillCast.UseButton(Player.m_localPlayer, buttons[i]);
            }
        }

        // The open book holds back the game's text input, so AcceptingKeys cannot be used here.
        private static void ReadMeditateKey(Player player)
        {
            if (player == null || Console.IsVisible() || (Chat.instance != null && Chat.instance.HasFocus()))
            {
                return;
            }

            string classId = ClassSave.GetClassId();
            if (string.IsNullOrEmpty(classId))
            {
                return;
            }

            int level = Progress.GetLevel(player);
            string[] laid = BarLayout.Read(player, classId);
            for (int i = 0; i < laid.Length && i < BarLayout.Slots; i++)
            {
                KeyCode key = i == 9 ? KeyCode.Alpha0 : (KeyCode)((int)KeyCode.Alpha1 + i);
                if (string.IsNullOrEmpty(laid[i]) || !Input.GetKeyDown(key))
                {
                    continue;
                }

                SkillDef skill = SkillMath.Shown(player, classId, level, laid[i]);
                if (skill != null && skill.Op == "meditate")
                {
                    Meditation.End();
                    return;
                }
            }
        }

        private void EnforceVanilla()
        {
            if (vanilla == null)
            {
                if (!Swapped)
                {
                    return;
                }

                vanilla = Object.FindObjectOfType<HotkeyBar>();
            }

            if (vanilla == null)
            {
                return;
            }

            bool hotbarVisible = vanilla.gameObject.activeSelf;
            if (hotbarVisible || !barMeasured)
            {
                MeasureBar();
            }

            if (hotbarVisible == Swapped)
            {
                vanilla.gameObject.SetActive(!Swapped);
            }
        }

        /// <summary>
        /// Vanilla slots sit at local x = index * element space, starting at the hotbar pivot.
        /// Slots 9 and 0 continue that same step.
        /// </summary>
        private void MeasureBar()
        {
            if (vanilla == null)
            {
                return;
            }

            float space = vanilla.m_elementSpace > 1f ? vanilla.m_elementSpace : 70f;
            Vector3 origin = vanilla.transform.TransformPoint(Vector3.zero);
            Vector3 step = vanilla.transform.TransformPoint(new Vector3(space, 0f, 0f)) - origin;
            if (step.sqrMagnitude < 4f)
            {
                return;
            }

            barOrigin = origin;
            barStep = step;
            barSize = SlotSize(space);
            barMeasured = true;
        }

        private Vector2 SlotSize(float space)
        {
            for (int i = 0; i < vanilla.transform.childCount; i++)
            {
                RectTransform child = vanilla.transform.GetChild(i) as RectTransform;
                if (child == null)
                {
                    continue;
                }

                float width = child.rect.width;
                float height = child.rect.height;
                if (width > 24f && height > 24f && width < 180f && height < 180f)
                {
                    return new Vector2(width, height);
                }
            }

            return new Vector2(space - 6f, 64f);
        }

        private void Align()
        {
            if (!barMeasured)
            {
                MeasureBar();
            }

            if (!barMeasured)
            {
                return;
            }

            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] == null)
                {
                    continue;
                }

                RectTransform rect = slots[i].GetComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.sizeDelta = barSize;
                rect.position = barOrigin + (barStep * i);
            }
        }

        private void Hide()
        {
            if (intervention != null)
            {
                intervention.SetActive(false);
            }

            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].SetActive(false);
                }
            }
        }

        private void Show()
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null)
                {
                    slots[i].SetActive(true);
                }
            }
        }

        private void Rebuild(Player player)
        {
            Clear();
            shownClass = ClassSave.GetClassId();
            shownLevel = Progress.GetLevel(player);
            shownRevision = BarLayout.Revision;
            shownLearnedRevision = LearnedSkills.Revision;
            string[] laid = BarLayout.Read(player, shownClass);
            for (int i = 0; i < BarLayout.Slots; i++)
            {
                string buttonId = i < laid.Length ? laid[i] : string.Empty;
                string keyName = i == 9 ? "0" : (i + 1).ToString();
                SkillDef skill = string.IsNullOrEmpty(buttonId) ? null : SkillMath.Shown(player, shownClass, shownLevel, buttonId);
                GameObject button = GUIManager.Instance.CreateButton(
                    keyName,
                    GUIManager.CustomGUIFront.transform,
                    new Vector2(0.5f, 0f),
                    new Vector2(0.5f, 0f),
                    new Vector2(0f, 58f),
                    70f,
                    48f);
                PlaceOnItemBar(button);
                RawImage icon = null;
                if (skill != null)
                {
                    string castId = buttonId;
                    button.GetComponent<Button>().onClick.AddListener(() =>
                    {
                        SkillCast.UseButton(Player.m_localPlayer, castId);
                    });
                    icon = AddMark(button, SkillIcons.For(skill));
                }

                Image sweep = AddSweep(button);
                Text text = button.GetComponentInChildren<Text>();
                if (text != null)
                {
                    text.text = keyName;
                    text.fontSize = 15;
                    text.resizeTextForBestFit = false;
                    text.alignment = TextAnchor.UpperLeft;
                    text.color = new Color(1f, 0.95f, 0.8f, 1f);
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

                slots.Add(button);
                buttons.Add(skill == null ? string.Empty : buttonId);
                icons.Add(icon);
                sweeps.Add(sweep);
            }
        }

        private void RefreshReadiness(Player player)
        {
            for (int i = 0; i < buttons.Count; i++)
            {
                Image sweep = i < sweeps.Count ? sweeps[i] : null;
                RawImage icon = i < icons.Count ? icons[i] : null;
                if (string.IsNullOrEmpty(buttons[i]) || player == null)
                {
                    if (sweep != null)
                    {
                        sweep.enabled = false;
                    }

                    continue;
                }

                SkillDef skill = SkillMath.Shown(player, shownClass, shownLevel, buttons[i]);
                float fraction = skill == null ? 0f : SkillCast.CooldownFraction(player, skill);
                bool formed = skill != null && SkillCast.BlockedByForm(player, skill);
                bool aimed = skill == null || SkillCast.HasTarget(player, skill);
                if (icon != null)
                {
                    bool bashUnavailable = skill != null && skill.ClassId == "paladin" && skill.Button == "bash" && !aimed;
                    if (formed)
                    {
                        icon.color = new Color(0.32f, 0.32f, 0.32f, 0.85f);
                    }
                    else if (bashUnavailable)
                    {
                        icon.color = new Color(0.9f, 0.55f, 0.55f, 1f);
                    }
                    else if (fraction > 0f)
                    {
                        icon.color = new Color(0.68f, 0.68f, 0.68f, 1f);
                    }
                    else if (!aimed)
                    {
                        icon.color = new Color(0.9f, 0.55f, 0.55f, 1f);
                    }
                    else
                    {
                        icon.color = Color.white;
                    }
                }

                bool concentrationHeld = skill != null && skill.Op == "grim" && GrimPossession.IsActive(player);
                if (concentrationHeld && fraction > 0f && icon != null && !formed)
                {
                    icon.color = new Color(0.45f, 0.45f, 0.45f, 1f);
                }

                if (sweep != null)
                {
                    sweep.enabled = !formed && !concentrationHeld && fraction > 0.02f;
                    sweep.fillAmount = fraction;
                }
            }
        }

        /// <summary>
        /// Parents the skill slot beside the item hotbar. <see cref="Align"/> places it.
        /// </summary>
        /// <param name="button">The skill button just created.</param>
        private void PlaceOnItemBar(GameObject button)
        {
            if (vanilla == null)
            {
                vanilla = Object.FindObjectOfType<HotkeyBar>();
            }

            Transform parent = vanilla != null && vanilla.transform.parent != null
                ? vanilla.transform.parent
                : button.transform.parent;
            button.transform.SetParent(parent, false);
            LayoutElement layout = button.GetComponent<LayoutElement>();
            if (layout == null)
            {
                layout = button.AddComponent<LayoutElement>();
            }

            layout.ignoreLayout = true;
            Align();
        }

        private static RawImage AddMark(GameObject button, Texture2D texture)
        {
            GameObject go = new GameObject("vc-skill-icon", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(button.transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(7f, 7f);
            rect.offsetMax = new Vector2(-7f, -7f);
            RawImage image = go.GetComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            return image;
        }

        private static Image AddSweep(GameObject button)
        {
            GameObject go = new GameObject("vc-cooldown", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(button.transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(6f, 6f);
            rect.offsetMax = new Vector2(-6f, -6f);
            Image image = go.GetComponent<Image>();
            image.sprite = SweepSprite();
            image.type = Image.Type.Filled;
            image.fillMethod = Image.FillMethod.Radial360;
            image.fillOrigin = (int)Image.Origin360.Top;
            image.fillClockwise = true;
            image.fillAmount = 0f;
            image.color = new Color(0.45f, 0.44f, 0.42f, 0.54f);
            image.raycastTarget = false;
            image.enabled = false;
            return image;
        }

        private static Sprite SweepSprite()
        {
            if (sweepSprite != null)
            {
                return sweepSprite;
            }

            Texture2D texture = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[64];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            texture.SetPixels(pixels);
            texture.Apply();
            sweepSprite = Sprite.Create(texture, new Rect(0f, 0f, 8f, 8f), new Vector2(0.5f, 0.5f), 8f);
            return sweepSprite;
        }

        private void Clear()
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i] != null)
                {
                    Object.Destroy(slots[i]);
                }
            }

            slots.Clear();
            buttons.Clear();
            icons.Clear();
            sweeps.Clear();
        }
    }

    /// <summary>
    /// Keeps number keys on the skill bar from also using an item.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.UseHotbarItem))]
    public static class SkillBarHotkeyPatch
    {
        public static bool Prefix()
        {
            return !SkillBar.Swapped && !Meditation.Active;
        }
    }
}
