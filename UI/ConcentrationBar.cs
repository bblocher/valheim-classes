using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Gameplay;

namespace ValheimClasses.UI
{
    /// <summary>
    /// A copy of the blocking stagger bar, placed slightly to its right.
    /// The fill is purple and the shield is replaced by a brain.
    /// The fill is the concentration meter, from 0 to 100. The bar is hidden while the player is not concentrating.
    /// When the meter reaches 100, every concentration spell the player has cast ends.
    /// </summary>
    public sealed class ConcentrationBar
    {
        private static readonly Color Purple = new Color(0.62f, 0.22f, 0.86f, 1f);
        private GameObject root;
        private GuiBar bar;
        private bool broke;
        private bool posed;
        private Vector2 visiblePosition;
        private Vector3 visibleScale = Vector3.one;

        /// <summary>
        /// Keeps the concentration bar beside the blocking bar, hidden unless the player is concentrating.
        /// </summary>
        public void Tick()
        {
            Player player = Player.m_localPlayer;
            Hud hud = Hud.instance;
            if (player == null || hud == null || hud.m_staggerAnimator == null || hud.m_staggerProgress == null)
            {
                if (root != null)
                {
                    root.SetActive(false);
                }

                return;
            }

            if (root == null)
            {
                Build(hud);
            }

            if (root == null)
            {
                return;
            }

            bool concentrating = player != null && !player.IsDead() && Concentration.Any(player);
            root.SetActive(concentrating);
            Place(hud);
            if (!concentrating)
            {
                broke = false;
                return;
            }

            float fill = Mathf.Clamp01(Concentration.Meter(player) / Concentration.MeterMax);
            if (bar != null)
            {
                bar.SetValue(fill);
                bar.SetColor(Purple);
            }

            if (fill >= 0.999f)
            {
                if (!broke)
                {
                    broke = true;
                    Concentration.EndAll(player);
                }
            }
            else
            {
                broke = false;
            }
        }

        private void Build(Hud hud)
        {
            Transform source = hud.m_staggerAnimator.transform;
            root = Object.Instantiate(source.gameObject, source.parent);
            root.name = "vc-concentration";
            root.SetActive(true);

            Animator animator = root.GetComponent<Animator>();
            if (animator != null)
            {
                animator.enabled = true;
                animator.SetBool("Visible", true);
                animator.Update(0f);
                animator.enabled = false;
            }

            CanvasGroup[] groups = root.GetComponentsInChildren<CanvasGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                groups[i].alpha = 1f;
            }

            Transform[] parts = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < parts.Length; i++)
            {
                parts[i].gameObject.SetActive(true);
                if (parts[i].localScale.sqrMagnitude < 0.0001f)
                {
                    parts[i].localScale = Vector3.one;
                }
            }

            GuiBar sourceBar = hud.m_staggerProgress;
            string barName = sourceBar != null ? sourceBar.gameObject.name : string.Empty;
            GuiBar[] bars = root.GetComponentsInChildren<GuiBar>(true);
            for (int i = 0; i < bars.Length; i++)
            {
                if (bars[i].gameObject.name == barName || bar == null)
                {
                    bar = bars[i];
                }
            }

            Image fillImage = null;
            if (bar != null && bar.m_bar != null)
            {
                fillImage = bar.m_bar.GetComponent<Image>();
            }

            Sprite brain = Brain();
            Image[] images = root.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < images.Length; i++)
            {
                Image image = images[i];
                if (image == fillImage)
                {
                    image.sprite = White();
                    image.color = Purple;
                    continue;
                }

                if (image.sprite == null)
                {
                    continue;
                }

                string spriteName = image.sprite.name ?? string.Empty;
                bool shield = spriteName.IndexOf("shield", System.StringComparison.OrdinalIgnoreCase) >= 0;
                RectTransform rect = image.rectTransform;
                bool square = rect != null && Mathf.Abs(rect.rect.width - rect.rect.height) <= Mathf.Max(8f, rect.rect.width * 0.35f) && rect.rect.width <= 80f;
                if (shield || square)
                {
                    image.sprite = brain;
                    image.color = Color.white;
                    image.preserveAspect = true;
                }
            }

            if (bar != null)
            {
                bar.SetColor(Purple);
            }

            Place(hud);
        }

        private void Place(Hud hud)
        {
            RectTransform source = hud.m_staggerAnimator.transform as RectTransform;
            RectTransform copy = root.transform as RectTransform;
            if (source == null || copy == null)
            {
                return;
            }

            copy.anchorMin = source.anchorMin;
            copy.anchorMax = source.anchorMax;
            copy.pivot = source.pivot;
            copy.sizeDelta = source.sizeDelta;
            copy.localRotation = source.localRotation;
            if (!posed)
            {
                visiblePosition = copy.anchoredPosition;
                visibleScale = copy.localScale.sqrMagnitude < 0.0001f ? Vector3.one : copy.localScale;
                posed = true;
            }

            copy.localScale = visibleScale;
            float width = source.rect.width;
            if (width < 8f)
            {
                width = Mathf.Abs(source.sizeDelta.x);
            }

            if (width < 8f)
            {
                width = 80f;
            }

            copy.anchoredPosition = visiblePosition + new Vector2(width + 12f, 0f);
            CanvasGroup[] groups = root.GetComponentsInChildren<CanvasGroup>(true);
            for (int i = 0; i < groups.Length; i++)
            {
                groups[i].alpha = 1f;
            }
        }

        private static Sprite whiteSprite;

        private static Sprite White()
        {
            if (whiteSprite != null)
            {
                return whiteSprite;
            }

            Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
            {
                pixels[i] = Color.white;
            }

            texture.SetPixels(pixels);
            texture.Apply();
            whiteSprite = Sprite.Create(texture, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 100f);
            return whiteSprite;
        }

        private static Sprite brainSprite;

        private static Sprite Brain()
        {
            if (brainSprite != null)
            {
                return brainSprite;
            }

            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color clear = new Color(0f, 0f, 0f, 0f);
            Color flesh = new Color(0.86f, 0.55f, 0.78f, 1f);
            Color line = new Color(0.45f, 0.18f, 0.48f, 1f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float nx = (x + 0.5f) / size;
                    float ny = (y + 0.5f) / size;
                    bool left = InEllipse(nx, ny, 0.38f, 0.54f, 0.24f, 0.30f);
                    bool right = InEllipse(nx, ny, 0.62f, 0.54f, 0.24f, 0.30f);
                    bool stem = InEllipse(nx, ny, 0.50f, 0.28f, 0.08f, 0.12f);
                    bool inside = left || right || stem;
                    if (!inside)
                    {
                        texture.SetPixel(x, y, clear);
                        continue;
                    }

                    bool groove = Mathf.Abs(nx - 0.50f) < 0.025f && ny > 0.32f && ny < 0.78f;
                    bool fold = Mathf.Abs(Mathf.Sin((ny * 18f) + (nx * 6f))) < 0.12f && ny > 0.38f && ny < 0.76f;
                    texture.SetPixel(x, y, groove || fold ? line : flesh);
                }
            }

            texture.Apply();
            brainSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
            return brainSprite;
        }

        private static bool InEllipse(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx;
            float dy = (y - cy) / ry;
            return dx * dx + dy * dy <= 1f;
        }
    }
}
