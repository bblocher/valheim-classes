using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Gameplay;

namespace ValheimClasses.UI
{
    /// <summary>
    /// The world blurred and darkened behind the health and eitr bars. The spell book opens above it.
    /// It also drives meditation each frame, so losing the screen always ends the meditation.
    /// </summary>
    public sealed class MeditationScreen : MonoBehaviour
    {
        private const float BarWidth = 676f;
        private const float BarHeight = 26f;
        private const float FadeInSeconds = 0.7f;
        private const float FadeOutSeconds = 0.25f;

        // Above the game's own HUD, and just under the canvas the spell book is drawn on.
        private const int SortingOrder = 1999;

        /// <summary>
        /// Share of the screen height, from the bottom, that the health and eitr bars use.
        /// </summary>
        public const float BarShare = 80f / 1080f;

        // The blurred view passes about two thirds of its brightness, roughly a quarter more than the earlier
        // little-under-half dimming, as the eye sees it in gamma or linear color space.
        private static readonly Color ViewTint = new Color(0.74f, 0.74f, 0.78f, 1f);
        private static readonly Color Haze = new Color(0.08f, 0.09f, 0.16f, 0.13f);
        private static readonly Color Dim = new Color(0.02f, 0.02f, 0.05f, 0.38f);

        private static Sprite white;
        private static Sprite vignette;
        private CanvasGroup group;
        private RawImage view;
        private Image veil;
        private MeditationBlur blur;
        private float fade;
        private bool closing;
        private Player player;
        private RectTransform healthFill;
        private RectTransform healthTrail;
        private RectTransform eitrFill;
        private Text healthText;
        private Text eitrText;
        private float trail = -1f;

        /// <summary>
        /// Builds the screen for one meditation. It starts clear and fades in.
        /// </summary>
        /// <param name="player">The local player who is meditating.</param>
        /// <returns>The screen that is now showing.</returns>
        public static MeditationScreen Open(Player player)
        {
            GameObject root = new GameObject("vc-meditation", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(CanvasGroup));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = SortingOrder;
            CanvasScaler scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 1f;
            MeditationScreen screen = root.AddComponent<MeditationScreen>();
            screen.player = player;
            screen.group = root.GetComponent<CanvasGroup>();
            screen.group.alpha = 0f;
            screen.group.interactable = false;
            screen.group.blocksRaycasts = false;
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
        /// Fades the screen away and then removes it.
        /// </summary>
        public void Close()
        {
            closing = true;
        }

        private void Update()
        {
            if (closing)
            {
                fade -= Time.unscaledDeltaTime / FadeOutSeconds;
                if (fade <= 0f)
                {
                    Destroy(gameObject);
                    return;
                }

                group.alpha = Mathf.SmoothStep(0f, 1f, fade);
                return;
            }

            fade = Mathf.Clamp01(fade + (Time.unscaledDeltaTime / FadeInSeconds));
            group.alpha = Mathf.SmoothStep(0f, 1f, fade);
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
            ShowView();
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
        }

        private void ShowView()
        {
            if (view == null)
            {
                return;
            }

            RenderTexture picture = blur != null ? blur.Picture : null;
            view.texture = picture;
            view.enabled = picture != null;
            if (veil != null)
            {
                // Without a blurred picture, the veil alone dims the live view instead of blacking it out.
                veil.color = picture != null ? Haze : Dim;
            }
        }

        private void OnDisable()
        {
            Meditation.Lost(this);
        }

        private void OnDestroy()
        {
            if (blur != null)
            {
                Destroy(blur);
                blur = null;
            }

            Meditation.Lost(this);
        }

        private void OnApplicationQuit()
        {
            Meditation.End();
        }

        private void Build()
        {
            // Nothing opaque goes under or over the view: the world has to stay visible through every layer.
            BuildView();

            // A thin indigo wash lifts the darkest parts, so a night scene never reads as solid black.
            veil = Box("veil", transform, Haze).GetComponent<Image>();
            Stretch(veil.rectTransform);
            RectTransform edge = Box("vignette", transform, Color.black);
            edge.GetComponent<Image>().sprite = Vignette();
            Stretch(edge);

            RectTransform healthBack = Bar("health", 56f);
            healthTrail = Fill(healthBack, new Color(0.95f, 0.75f, 0.35f, 1f));
            healthFill = Fill(healthBack, new Color(0.72f, 0.08f, 0.06f, 1f));
            healthText = Label(healthBack, BarWidth, BarHeight, 18, TextAnchor.MiddleCenter);

            RectTransform eitrBack = Bar("eitr", 24f);
            eitrFill = Fill(eitrBack, new Color(0.36f, 0.3f, 0.88f, 1f));
            eitrText = Label(eitrBack, BarWidth, BarHeight, 18, TextAnchor.MiddleCenter);
        }

        private void BuildView()
        {
            GameObject go = new GameObject("view", typeof(RectTransform), typeof(RawImage));
            go.transform.SetParent(transform, false);
            Stretch(go.GetComponent<RectTransform>());
            view = go.GetComponent<RawImage>();
            view.raycastTarget = false;
            view.color = ViewTint;
            view.enabled = false;

            // The main world camera shares its object with GameCamera. The sky camera has already drawn into its frame.
            if (GameCamera.instance != null && GameCamera.instance.GetComponent<Camera>() != null)
            {
                blur = GameCamera.instance.gameObject.AddComponent<MeditationBlur>();
            }
        }

        private static void Stretch(RectTransform rect)
        {
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
        }

        // Clear in the middle, darker toward the corners.
        private static Sprite Vignette()
        {
            if (vignette != null)
            {
                return vignette;
            }

            const int size = 128;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;
            Color[] pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = ((x + 0.5f) / size * 2f) - 1f;
                    float dy = ((y + 0.5f) / size * 2f) - 1f;
                    float t = Mathf.Clamp01((Mathf.Sqrt((dx * dx) + (dy * dy)) - 0.35f) / 0.9f);
                    pixels[(y * size) + x] = new Color(1f, 1f, 1f, Mathf.SmoothStep(0f, 1f, t) * 0.46f);
                }
            }

            texture.SetPixels(pixels);
            texture.Apply();
            vignette = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), size);
            return vignette;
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
