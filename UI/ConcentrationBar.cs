using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Gameplay;

namespace ValheimClasses.UI
{
    /// <summary>
    /// A purple concentration meter drawn on the HUD, vertical, with the brain at the top.
    /// Its length matches the blocking bar, and it sits just to the right of the bar that is visible when blocking.
    /// It is its own bar, not a copy of the stagger bar, so the stagger bar's hidden animation cannot hide it.
    /// The fill is the concentration meter, from 0 to 100. It is shown once any concentration has been added.
    /// When the meter reaches 100, every concentration spell the player has cast ends.
    /// </summary>
    public sealed class ConcentrationBar
    {
        private static readonly Color Purple = new Color(0.62f, 0.22f, 0.86f, 1f);
        private const float BarWidth = 160f;
        private const float BarHeight = 18f;
        private const float BrainSize = 24f;
        private const float BrainGap = 2f;
        private const float BesideGap = 4f;
        private GameObject root;
        private RectTransform fill;
        private RectTransform back;
        private RectTransform brain;
        private bool broke;
        private bool haveBlockPose;
        private float cachedLength;
        private float cachedThickness;
        private Vector3 cachedLocal;

        /// <summary>
        /// Keeps the concentration meter vertical beside the blocking bar, shown once any concentration has been added.
        /// </summary>
        public void Tick()
        {
            Player player = Player.m_localPlayer;
            Hud hud = Hud.instance;
            if (player == null || hud == null || hud.m_rootObject == null)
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

            Concentration.Tick(player);
            float meter = Concentration.Meter(player);
            bool show = !player.IsDead() && meter > 0f;
            root.SetActive(show);
            if (!show)
            {
                broke = false;
                return;
            }

            Place(hud);
            float amount = Mathf.Clamp01(meter / Concentration.MeterMax);
            if (fill != null)
            {
                fill.anchorMax = new Vector2(1f, amount);
            }

            if (amount >= 0.999f)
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
            root = new GameObject("vc-concentration", typeof(RectTransform));
            root.transform.SetParent(hud.m_rootObject.transform, false);
            RectTransform rect = root.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.5f);
            rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.sizeDelta = new Vector2(BrainSize, BarWidth + BrainSize + BrainGap);

            Image backImage = MakeImage(root.transform, "back", White(), new Color(0.08f, 0.05f, 0.1f, 0.85f));
            back = backImage.rectTransform;
            back.anchorMin = new Vector2(0.5f, 0f);
            back.anchorMax = new Vector2(0.5f, 0f);
            back.pivot = new Vector2(0.5f, 0f);
            back.anchoredPosition = Vector2.zero;
            back.sizeDelta = new Vector2(BarHeight, BarWidth);

            Image fillImage = MakeImage(back, "fill", White(), Purple);
            fill = fillImage.rectTransform;
            fill.anchorMin = Vector2.zero;
            fill.anchorMax = new Vector2(1f, 0f);
            fill.offsetMin = new Vector2(2f, 2f);
            fill.offsetMax = new Vector2(-2f, -2f);
            fill.pivot = new Vector2(0.5f, 0f);

            Image brainImage = MakeImage(root.transform, "brain", Brain(), Color.white);
            brainImage.preserveAspect = true;
            brain = brainImage.rectTransform;
            brain.anchorMin = new Vector2(0.5f, 1f);
            brain.anchorMax = new Vector2(0.5f, 1f);
            brain.pivot = new Vector2(0.5f, 1f);
            brain.anchoredPosition = Vector2.zero;
            brain.sizeDelta = new Vector2(BrainSize, BrainSize);

            root.transform.SetAsLastSibling();
            Place(hud);
        }

        private static Image MakeImage(Transform parent, string name, Sprite sprite, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            Image image = go.AddComponent<Image>();
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private void Place(Hud hud)
        {
            RectTransform copy = root.transform as RectTransform;
            RectTransform parent = root.transform.parent as RectTransform;
            if (copy == null || parent == null)
            {
                return;
            }

            copy.anchorMin = new Vector2(0.5f, 0.5f);
            copy.anchorMax = new Vector2(0.5f, 0.5f);
            copy.pivot = new Vector2(0f, 0.5f);
            copy.localScale = Vector3.one;
            copy.localRotation = Quaternion.identity;

            RectTransform block = BlockingBar(hud);
            float length = BarWidth;
            float thickness = BarHeight;
            Vector3 local = Vector3.zero;
            bool blockShown = block != null && block.lossyScale.sqrMagnitude >= 0.0001f;
            if (block != null && blockShown)
            {
                Vector3[] corners = new Vector3[4];
                block.GetWorldCorners(corners);
                Vector3 bottomLeft = parent.InverseTransformPoint(corners[0]);
                Vector3 topLeft = parent.InverseTransformPoint(corners[1]);
                Vector3 topRight = parent.InverseTransformPoint(corners[2]);
                Vector3 bottomRight = parent.InverseTransformPoint(corners[3]);
                float width = Vector3.Distance(bottomLeft, bottomRight);
                float height = Vector3.Distance(bottomLeft, topLeft);
                length = Mathf.Max(width, height);
                thickness = Mathf.Min(width, height);
                if (length < 8f)
                {
                    length = 80f;
                }

                if (thickness < 4f)
                {
                    thickness = BarHeight;
                }

                RectTransform visible = hud.m_staggerAnimator != null ? hud.m_staggerAnimator.transform as RectTransform : block;
                if (visible == null)
                {
                    visible = block;
                }

                Vector3[] visibleCorners = new Vector3[4];
                visible.GetWorldCorners(visibleCorners);
                float right = float.MinValue;
                float minY = float.MaxValue;
                float maxY = float.MinValue;
                for (int i = 0; i < visibleCorners.Length; i++)
                {
                    Vector3 point = parent.InverseTransformPoint(visibleCorners[i]);
                    if (point.x > right)
                    {
                        right = point.x;
                    }

                    if (point.y < minY)
                    {
                        minY = point.y;
                    }

                    if (point.y > maxY)
                    {
                        maxY = point.y;
                    }
                }

                local = new Vector3(right + BesideGap, (minY + maxY) * 0.5f, 0f);
                cachedLength = length;
                cachedThickness = thickness;
                cachedLocal = local;
                haveBlockPose = true;
            }

            if (haveBlockPose)
            {
                length = cachedLength;
                thickness = cachedThickness;
                local = cachedLocal;
            }

            float rootWidth = Mathf.Max(thickness, BrainSize);
            float rootHeight = length + BrainGap + BrainSize;
            copy.sizeDelta = new Vector2(rootWidth, rootHeight);
            if (back != null)
            {
                back.sizeDelta = new Vector2(thickness, length);
            }

            copy.position = parent.TransformPoint(local);
        }

        private static RectTransform BlockingBar(Hud hud)
        {
            if (hud == null)
            {
                return null;
            }

            if (hud.m_staggerProgress != null)
            {
                return hud.m_staggerProgress.transform as RectTransform;
            }

            if (hud.m_staggerAnimator != null)
            {
                return hud.m_staggerAnimator.transform as RectTransform;
            }

            return null;
        }

        private static bool OnScreen(RectTransform rect)
        {
            if (rect == null || !rect.gameObject.activeInHierarchy)
            {
                return false;
            }

            Vector3[] corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector3 mid = (corners[0] + corners[2]) * 0.5f;
            Vector2 screen = RectTransformUtility.WorldToScreenPoint(null, mid);
            return screen.x > 8f && screen.y > 8f && screen.x < Screen.width - 8f && screen.y < Screen.height - 8f && rect.lossyScale.sqrMagnitude > 0.0001f;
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
