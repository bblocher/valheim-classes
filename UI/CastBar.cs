using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Gameplay;
using ValheimClasses.State;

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
        private RectTransform trackRect;
        private readonly System.Collections.Generic.List<RawImage> paws = new System.Collections.Generic.List<RawImage>();
        private const int PawCount = 12;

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
                && !Gameplay.Meditation.Active
                && (SkillCast.Casting(player, out name, out fraction, out left) || Rescue.Channel(player, out name, out fraction, out left) || RevivalAid.Channel(player, out name, out fraction, out left));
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
            ShowPaws(SkillCast.CastingPaws(player), fraction);
            title.text = name;
            time.text = left >= 10f ? Mathf.Ceil(left).ToString("0") : left.ToString("0.0");
        }

        // Beastlord casts show wolf paw prints that walk from the left end of the bar toward the right as the cast fills.
        private void ShowPaws(bool beastlord, float fraction)
        {
            if (beastlord && paws.Count == 0 && trackRect != null)
            {
                Texture2D paw = PawTexture();
                for (int i = 0; i < PawCount; i++)
                {
                    GameObject go = new GameObject("paw", typeof(RectTransform));
                    go.transform.SetParent(trackRect, false);
                    RawImage image = go.AddComponent<RawImage>();
                    image.texture = paw;
                    image.raycastTarget = false;
                    RectTransform rect = image.rectTransform;
                    rect.anchorMin = new Vector2((i + 0.5f) / PawCount, 0.5f);
                    rect.anchorMax = rect.anchorMin;
                    rect.pivot = new Vector2(0.5f, 0.5f);
                    rect.sizeDelta = new Vector2(26f, 26f);
                    // The art has its toes up; turn them toward the end of the bar, the way the trail walks.
                    rect.localRotation = Quaternion.Euler(0f, 0f, -90f);
                    // Alternate left and right paws, the right ones a little higher, like a walking trail.
                    rect.anchoredPosition = new Vector2(0f, (i % 2 == 0) ? -7f : 7f);
                    paws.Add(image);
                }

                time.transform.SetAsLastSibling();
            }

            float step = 1f / PawCount;
            for (int i = 0; i < paws.Count; i++)
            {
                RawImage paw = paws[i];
                if (paw == null)
                {
                    continue;
                }

                paw.gameObject.SetActive(beastlord);
                if (!beastlord)
                {
                    continue;
                }

                float at = (i + 0.5f) * step;
                float alpha = 0f;
                if (fraction >= at)
                {
                    // The newest print is brightest, older prints fade but stay visible.
                    float behind = (fraction - at) / step;
                    alpha = Mathf.Lerp(1f, 0.45f, Mathf.Clamp01(behind / 4f));
                }
                else if (fraction > at - step)
                {
                    alpha = 0.25f * Mathf.Clamp01((fraction - (at - step)) / step);
                }

                paw.color = new Color(0.36f, 0.2f, 0.08f, alpha);
            }

            if (beastlord)
            {
                fill.color = new Color(0.95f, 0.78f, 0.28f, 0.55f);
            }
            else
            {
                fill.color = new Color(0.95f, 0.78f, 0.28f, 0.98f);
            }
        }

        private static Texture2D pawTexture;

        private static Texture2D PawTexture()
        {
            if (pawTexture != null)
            {
                return pawTexture;
            }

            const int size = 48;
            pawTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            pawTexture.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float px = (x + 0.5f) / size;
                    float py = (y + 0.5f) / size;
                    float a = Ellipse(px, py, 0.5f, 0.34f, 0.30f, 0.22f);
                    a = Mathf.Max(a, Ellipse(px, py, 0.20f, 0.66f, 0.09f, 0.11f));
                    a = Mathf.Max(a, Ellipse(px, py, 0.40f, 0.78f, 0.09f, 0.12f));
                    a = Mathf.Max(a, Ellipse(px, py, 0.60f, 0.78f, 0.09f, 0.12f));
                    a = Mathf.Max(a, Ellipse(px, py, 0.80f, 0.66f, 0.09f, 0.11f));
                    pawTexture.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            pawTexture.Apply();
            return pawTexture;
        }

        private static float Ellipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            float d = Mathf.Sqrt((dx * dx) + (dy * dy));
            return Mathf.Clamp01((1f - d) * 6f);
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
            trackRect = track.rectTransform;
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
