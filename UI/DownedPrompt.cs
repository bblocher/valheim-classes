using Jotunn.Managers;
using UnityEngine;
using UnityEngine.UI;
using ValheimClasses.Gameplay;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Persistent on-screen prompt shown while the local player is downed, reminding them
    /// that teammates can drag their corpse or open their inventory and offering a hold-to-give-in bar.
    /// </summary>
    public sealed class DownedPrompt
    {
        private GameObject root;
        private Image fill;

        /// <summary>
        /// Shows the downed prompt while the local player is downed and updates the Give In hold bar.
        /// </summary>
        public void Tick()
        {
            if (GUIManager.CustomGUIFront == null)
            {
                return;
            }

            bool show = DownedBody.IsLocalDowned() && !Menu.IsVisible();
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
            if (fill != null)
            {
                fill.fillAmount = DownedBody.GiveInProgress;
            }
        }

        private void Build()
        {
            root = new GameObject("ValheimClassesDownedPrompt", typeof(RectTransform));
            root.transform.SetParent(GUIManager.CustomGUIFront.transform, false);
            RectTransform rt = root.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.22f);
            rt.anchorMax = rt.anchorMin;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.sizeDelta = new Vector2(640f, 146f);

            Image bg = root.AddComponent<Image>();
            bg.color = new Color(0.08f, 0.06f, 0.06f, 0.84f);
            bg.raycastTarget = false;

            Outline border = root.AddComponent<Outline>();
            border.effectColor = new Color(0.72f, 0.24f, 0.18f, 0.9f);
            border.effectDistance = new Vector2(1.5f, -1.5f);

            Font font = GUIManager.Instance.AveriaSerifBold ?? GUIManager.Instance.AveriaSerif ?? Resources.GetBuiltinResource<Font>("Arial.ttf");

            AddText(root.transform, "Title", "YOU ARE DOWNED", font, 22, new Color(0.96f, 0.42f, 0.34f, 1f), new Vector2(0f, 48f), new Vector2(610f, 30f));
            AddText(root.transform, "Hint", "Another player may press [E] to drag your corpse, or [Shift + E] to open your inventory.", font, 14, new Color(0.92f, 0.89f, 0.82f, 1f), new Vector2(0f, 10f), new Vector2(610f, 44f));
            AddText(root.transform, "Action", "Hold [Backspace] to Give In & Respawn", font, 15, new Color(1f, 0.84f, 0.55f, 1f), new Vector2(0f, -24f), new Vector2(610f, 22f));

            GameObject track = new GameObject("Track", typeof(RectTransform));
            track.transform.SetParent(root.transform, false);
            RectTransform trackRt = track.GetComponent<RectTransform>();
            trackRt.anchorMin = new Vector2(0.5f, 0.5f);
            trackRt.anchorMax = trackRt.anchorMin;
            trackRt.pivot = new Vector2(0.5f, 0.5f);
            trackRt.anchoredPosition = new Vector2(0f, -52f);
            trackRt.sizeDelta = new Vector2(360f, 12f);

            Image trackImg = track.AddComponent<Image>();
            trackImg.color = new Color(0.18f, 0.14f, 0.14f, 0.95f);
            trackImg.raycastTarget = false;

            GameObject bar = new GameObject("Fill", typeof(RectTransform));
            bar.transform.SetParent(track.transform, false);
            RectTransform barRt = bar.GetComponent<RectTransform>();
            barRt.anchorMin = Vector2.zero;
            barRt.anchorMax = Vector2.one;
            barRt.offsetMin = new Vector2(1f, 1f);
            barRt.offsetMax = new Vector2(-1f, -1f);

            fill = bar.AddComponent<Image>();
            fill.color = new Color(0.84f, 0.24f, 0.18f, 1f);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Horizontal;
            fill.fillOrigin = 0;
            fill.fillAmount = 0f;
            fill.raycastTarget = false;
        }

        private static void AddText(Transform parent, string name, string content, Font font, int size, Color color, Vector2 pos, Vector2 dims)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = rt.anchorMin;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = dims;

            Text text = go.AddComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = TextAnchor.MiddleCenter;
            text.text = content;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;

            Shadow shadow = go.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.8f);
            shadow.effectDistance = new Vector2(1f, -1f);
        }
    }
}
