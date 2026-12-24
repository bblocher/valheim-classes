using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Gameplay;

namespace ValheimClasses.UI
{
    /// <summary>
    /// A wide cast bar for every class. It replaces the old casting status icon.
    /// </summary>
    public sealed class CastBar
    {
        private GameObject root;
        private Image fill;
        private Text title;
        private Text time;

        /// <summary>
        /// Shows the local player's channel, and hides the bar when nothing is being cast.
        /// </summary>
        public void Tick()
        {
            if (GUIManager.CustomGUIFront == null)
            {
                return;
            }

            Player player = Player.m_localPlayer;
            string name = string.Empty;
            float fraction = 0f;
            float left = 0f;
            bool show = player != null
                && !Menu.IsVisible()
                && (SkillCast.Casting(player, out name, out fraction, out left) || Rescue.Channel(player, out name, out fraction, out left));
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
            fill.fillAmount = fraction;
            title.text = name;
            time.text = left >= 10f ? Mathf.Ceil(left).ToString("0") : left.ToString("0.0");
        }

        private void Build()
        {
            root = new GameObject("vc-cast", typeof(RectTransform));
            root.transform.SetParent(GUIManager.CustomGUIFront.transform, false);

            GameObject frameGo = new GameObject("frame", typeof(RectTransform));
            frameGo.transform.SetParent(root.transform, false);
            Image frame = frameGo.AddComponent<Image>();
            frame.sprite = White();
            frame.color = new Color(0.85f, 0.72f, 0.38f, 0.95f);
            frame.raycastTarget = false;
            RectTransform frameRect = frame.rectTransform;
            frameRect.anchorMin = new Vector2(0f, 0f);
            frameRect.anchorMax = new Vector2(1f, 0.62f);
            frameRect.offsetMin = Vector2.zero;
            frameRect.offsetMax = Vector2.zero;

            GameObject trackGo = new GameObject("track", typeof(RectTransform));
            trackGo.transform.SetParent(frameGo.transform, false);
            Image track = trackGo.AddComponent<Image>();
            track.sprite = White();
            track.color = new Color(0.05f, 0.04f, 0.03f, 0.94f);
            track.raycastTarget = false;
            RectTransform trackRect = track.rectTransform;
            trackRect.anchorMin = Vector2.zero;
            trackRect.anchorMax = Vector2.one;
            trackRect.offsetMin = new Vector2(3f, 3f);
            trackRect.offsetMax = new Vector2(-3f, -3f);

            GameObject fillGo = new GameObject("fill", typeof(RectTransform));
            fillGo.transform.SetParent(trackGo.transform, false);
            RectTransform fillRect = fillGo.GetComponent<RectTransform>();
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            fill = fillGo.AddComponent<Image>();
            fill.sprite = White();
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = (int)Image.OriginHorizontal.Left;
            fill.color = new Color(0.95f, 0.78f, 0.28f, 0.98f);
            fill.raycastTarget = false;
            fill.fillAmount = 0f;

            title = Label(root.transform, 22, TextAnchor.MiddleCenter);
            RectTransform titleRect = title.rectTransform;
            titleRect.anchorMin = new Vector2(0f, 0.62f);
            titleRect.anchorMax = new Vector2(1f, 1f);
            titleRect.offsetMin = Vector2.zero;
            titleRect.offsetMax = Vector2.zero;

            time = Label(trackGo.transform, 20, TextAnchor.MiddleCenter);
            RectTransform timeRect = time.rectTransform;
            timeRect.anchorMin = Vector2.zero;
            timeRect.anchorMax = Vector2.one;
            timeRect.offsetMin = Vector2.zero;
            timeRect.offsetMax = Vector2.zero;

            RectTransform rect = root.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.3f);
            rect.anchorMax = new Vector2(0.5f, 0.3f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(560f, 78f);
        }

        private static Text Label(Transform parent, int size, TextAnchor align)
        {
            GameObject textGo = GUIManager.Instance.CreateText(
                string.Empty,
                parent,
                new Vector2(0.5f, 0.5f),
                new Vector2(0.5f, 0.5f),
                Vector2.zero,
                GUIManager.Instance.AveriaSerifBold,
                size,
                Color.white,
                true,
                Color.black,
                540f,
                28f,
                false);
            Text label = textGo.GetComponent<Text>();
            label.alignment = align;
            label.raycastTarget = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            return label;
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
