using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.State;

namespace ValheimClasses.UI
{
    /// <summary>
    /// A thin experience bar centered on the bottom edge of the screen.
    /// </summary>
    public sealed class XpBar
    {
        private GameObject root;
        private Image fill;
        private Text label;
        private int shownLevel = -1;
        private int shownXp = -1;
        private int shownNeed = -1;

        /// <summary>
        /// Shows the local player's progress toward the next level.
        /// </summary>
        public void Tick()
        {
            if (GUIManager.CustomGUIFront == null)
            {
                return;
            }

            Player player = Player.m_localPlayer;
            bool show = player != null && !Menu.IsVisible() && !Gameplay.Meditation.Active;
            if (!show)
            {
                if (root != null)
                {
                    root.SetActive(false);
                }

                return;
            }

            if (root == null)
            {
                Build();
            }

            root.SetActive(true);
            int level = Progress.GetLevel(player);
            int xp = Progress.GetXp(player);
            int need = level >= 80 ? 1 : Progress.XpForNextLevel(level);
            if (level == shownLevel && xp == shownXp && need == shownNeed)
            {
                return;
            }

            shownLevel = level;
            shownXp = xp;
            shownNeed = need;
            if (level >= 80)
            {
                fill.fillAmount = 1f;
                label.text = "Level 80";
                return;
            }

            fill.fillAmount = need <= 0 ? 0f : Mathf.Clamp01(xp / (float)need);
            label.text = "Level " + level + "    " + xp + " / " + need;
        }

        private void Build()
        {
            root = new GameObject("vc-xp", typeof(RectTransform));
            root.transform.SetParent(GUIManager.CustomGUIFront.transform, false);
            Image back = root.AddComponent<Image>();
            back.sprite = White();
            back.color = new Color(0.08f, 0.06f, 0.04f, 0.88f);
            back.raycastTarget = false;

            GameObject bar = new GameObject("fill", typeof(RectTransform));
            bar.transform.SetParent(root.transform, false);
            RectTransform fillRect = bar.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = new Vector2(2f, 2f);
            fillRect.offsetMax = new Vector2(-2f, -2f);
            fill = bar.AddComponent<Image>();
            fill.sprite = White();
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.color = new Color(0.78f, 0.58f, 0.22f, 0.95f);
            fill.raycastTarget = false;
            fill.fillAmount = 0f;

            GameObject textGo = GUIManager.Instance.CreateText(
                string.Empty,
                root.transform,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                GUIManager.Instance.AveriaSerifBold,
                14,
                GUIManager.Instance.ValheimOrange,
                true,
                Color.black,
                640f,
                22f,
                false);
            label = textGo.GetComponent<Text>();
            label.alignment = TextAnchor.MiddleCenter;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            RectTransform labelRect = label.rectTransform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = Vector2.zero;
            labelRect.offsetMax = Vector2.zero;

            RectTransform rect = root.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.28f, 0f);
            rect.anchorMax = new Vector2(0.72f, 0f);
            rect.pivot = new Vector2(0.5f, 0f);
            rect.offsetMin = new Vector2(0f, 6f);
            rect.offsetMax = new Vector2(0f, 28f);
        }

        private static Sprite white;

        private static Sprite White()
        {
            if (white != null)
            {
                return white;
            }

            Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            texture.SetPixels(pixels);
            texture.Apply();
            white = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
            return white;
        }
    }
}
