using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Catalog;
using ValheimClasses.Gameplay;
using ValheimClasses.State;

namespace ValheimClasses.UI
{
    /// <summary>
    /// A black screen above every other canvas, with its own copy of the health bar, eitr bar, and skill bar.
    /// It also drives meditation each frame, so losing the screen always ends the meditation.
    /// </summary>
    public sealed class MeditationScreen : MonoBehaviour
    {
        private const float SlotSize = 64f;
        private const float SlotGap = 4f;
        private const float BarWidth = (SlotSize * BarLayout.Slots) + (SlotGap * (BarLayout.Slots - 1));
        private const float BarHeight = 26f;

        private readonly List<SkillDef> skills = new List<SkillDef>();
        private readonly List<Image> sweeps = new List<Image>();
        private static Sprite white;
        private Player player;
        private RectTransform healthFill;
        private RectTransform healthTrail;
        private RectTransform eitrFill;
        private Text healthText;
        private Text eitrText;
        private float trail = -1f;

        /// <summary>
        /// Builds the black screen for one meditation.
        /// </summary>
        /// <param name="player">The local player who is meditating.</param>
        /// <returns>The screen that is now showing.</returns>
        public static MeditationScreen Open(Player player)
        {
            GameObject root = new GameObject("vc-meditation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 32000;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            MeditationScreen screen = root.AddComponent<MeditationScreen>();
            screen.player = player;
            try
            {
                screen.Build();
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes could not draw the whole meditation screen: " + ex.Message);
            }

            return screen;
        }

        /// <summary>
        /// Removes the black screen.
        /// </summary>
        public void Close()
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        private void Update()
        {
            try
            {
                Meditation.Tick(Time.deltaTime);
            }
            catch (System.Exception ex)
            {
                Debug.LogWarning("Valheim Classes ended meditation after an error: " + ex.Message);
                Meditation.End();
            }
        }

        private void LateUpdate()
        {
            Meditation.HoldSilence();
            if (player == null || healthFill == null || eitrFill == null)
            {
                return;
            }

            float health = player.GetHealth();
            float maxHealth = player.GetMaxHealth();
            float share = maxHealth > 0f ? Mathf.Clamp01(health / maxHealth) : 0f;
            trail = trail < share ? share : Mathf.MoveTowards(trail, share, Time.unscaledDeltaTime * 0.25f);
            SetShare(healthTrail, trail);
            SetShare(healthFill, share);
            healthText.text = Mathf.CeilToInt(health) + " / " + Mathf.CeilToInt(maxHealth);

            float eitr = player.GetEitr();
            float maxEitr = player.GetMaxEitr();
            SetShare(eitrFill, maxEitr > 0f ? Mathf.Clamp01(eitr / maxEitr) : 0f);
            eitrText.text = Mathf.FloorToInt(eitr) + " / " + Mathf.CeilToInt(maxEitr);

            for (int i = 0; i < sweeps.Count; i++)
            {
                if (sweeps[i] == null)
                {
                    continue;
                }

                float fraction = skills[i] == null ? 0f : SkillCast.CooldownFraction(player, skills[i]);
                sweeps[i].enabled = fraction > 0.02f;
                sweeps[i].fillAmount = fraction;
            }
        }

        private void OnDisable()
        {
            Meditation.Lost(this);
        }

        private void OnDestroy()
        {
            Meditation.Lost(this);
        }

        private void OnApplicationQuit()
        {
            Meditation.End();
        }

        private void Build()
        {
            RectTransform black = Box("black", transform, Color.black);
            black.anchorMin = Vector2.zero;
            black.anchorMax = Vector2.one;
            black.offsetMin = Vector2.zero;
            black.offsetMax = Vector2.zero;

            RectTransform healthBack = Bar("health", 200f);
            healthTrail = Fill(healthBack, new Color(0.95f, 0.75f, 0.35f, 1f));
            healthFill = Fill(healthBack, new Color(0.72f, 0.08f, 0.06f, 1f));
            healthText = Label(healthBack, BarWidth, BarHeight, 18, TextAnchor.MiddleCenter);

            RectTransform eitrBack = Bar("eitr", 168f);
            eitrFill = Fill(eitrBack, new Color(0.36f, 0.3f, 0.88f, 1f));
            eitrText = Label(eitrBack, BarWidth, BarHeight, 18, TextAnchor.MiddleCenter);

            BuildSkills();
        }

        private void BuildSkills()
        {
            string classId = ClassSave.GetClassId(player);
            if (string.IsNullOrEmpty(classId))
            {
                return;
            }

            int level = Progress.GetLevel(player);
            string[] laid = BarLayout.Read(player, classId);
            float left = -BarWidth * 0.5f;
            for (int i = 0; i < BarLayout.Slots; i++)
            {
                string buttonId = i < laid.Length ? laid[i] : string.Empty;
                SkillDef skill = string.IsNullOrEmpty(buttonId) ? null : SkillMath.Shown(classId, level, buttonId);
                bool meditate = skill != null && skill.Op == "meditate";
                Color edge = meditate ? new Color(0.95f, 0.75f, 0.3f, 1f) : new Color(0.3f, 0.24f, 0.16f, 1f);
                RectTransform frame = Box("slot", transform, edge);
                Place(frame, left + (i * (SlotSize + SlotGap)) + (SlotSize * 0.5f), 90f, SlotSize, SlotSize);
                RectTransform inner = Box("back", frame, new Color(0.08f, 0.06f, 0.04f, 1f));
                Inset(inner, 3f);

                Image sweep = null;
                if (skill != null)
                {
                    GameObject mark = new GameObject("icon", typeof(RectTransform), typeof(RawImage));
                    mark.transform.SetParent(frame, false);
                    Inset(mark.GetComponent<RectTransform>(), 6f);
                    RawImage icon = mark.GetComponent<RawImage>();
                    icon.texture = SkillIcons.For(skill);
                    icon.raycastTarget = false;

                    RectTransform cover = Box("cooldown", frame, new Color(0.45f, 0.44f, 0.42f, 0.54f));
                    Inset(cover, 6f);
                    sweep = cover.GetComponent<Image>();
                    sweep.type = Image.Type.Filled;
                    sweep.fillMethod = Image.FillMethod.Radial360;
                    sweep.fillOrigin = (int)Image.Origin360.Top;
                    sweep.enabled = false;
                }

                Text key = Label(frame, SlotSize - 8f, SlotSize - 4f, 15, TextAnchor.UpperLeft);
                key.text = i == 9 ? "0" : (i + 1).ToString();
                skills.Add(skill);
                sweeps.Add(sweep);
            }
        }

        private RectTransform Bar(string name, float height)
        {
            RectTransform back = Box(name, transform, new Color(0.14f, 0.11f, 0.08f, 1f));
            Place(back, 0f, height, BarWidth, BarHeight);
            return back;
        }

        private static RectTransform Fill(RectTransform back, Color color)
        {
            RectTransform track = back.Find("track") as RectTransform;
            if (track == null)
            {
                track = new GameObject("track", typeof(RectTransform)).GetComponent<RectTransform>();
                track.SetParent(back, false);
                Inset(track, 3f);
            }

            RectTransform fill = Box("fill", track, color);
            Inset(fill, 0f);
            return fill;
        }

        private static void SetShare(RectTransform fill, float share)
        {
            fill.anchorMax = new Vector2(share, 1f);
        }

        private static RectTransform Box(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            Image image = go.GetComponent<Image>();
            image.sprite = White();
            image.color = color;
            image.raycastTarget = false;
            return go.GetComponent<RectTransform>();
        }

        private static void Inset(RectTransform rect, float edge)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(edge, edge);
            rect.offsetMax = new Vector2(-edge, -edge);
        }

        private static void Place(RectTransform rect, float x, float y, float width, float height)
        {
            rect.anchorMin = new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f, 0f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(width, height);
            rect.anchoredPosition = new Vector2(x, y);
        }

        private static Text Label(RectTransform parent, float width, float height, int size, TextAnchor anchor)
        {
            GameObject go = GUIManager.Instance.CreateText(
                string.Empty,
                parent,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                GUIManager.Instance.AveriaSerifBold,
                size,
                new Color(1f, 0.95f, 0.8f, 1f),
                true,
                Color.black,
                width,
                height,
                false);
            Text text = go.GetComponent<Text>();
            text.alignment = anchor;
            text.raycastTarget = false;
            return text;
        }

        private static Sprite White()
        {
            if (white != null)
            {
                return white;
            }

            Texture2D texture = Texture2D.whiteTexture;
            white = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), texture.width);
            return white;
        }
    }
}
