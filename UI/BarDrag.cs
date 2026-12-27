using System.Collections.Generic;
using Jotunn.Managers;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using ValheimClasses.State;

namespace ValheimClasses.UI
{
    /// <summary>
    /// Marks one of the ten slots on the class page.
    /// </summary>
    public sealed class BarSlotTag : MonoBehaviour
    {
        public int Slot;
        public string ClassId;
    }

    /// <summary>
    /// Drags a skill from the list or from a slot. Dropping a slot off the bar clears it.
    /// </summary>
    public sealed class BarDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        public string ButtonId;
        public string ClassId;
        public int FromSlot = -1;
        public bool Placeable;
        public string Blocked;
        public Texture2D Icon;

        private GameObject ghost;
        private bool dragging;

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (!Placeable || string.IsNullOrEmpty(ButtonId) || GUIManager.CustomGUIFront == null)
            {
                if (!string.IsNullOrEmpty(Blocked) && Player.m_localPlayer != null)
                {
                    Player.m_localPlayer.Message(MessageHud.MessageType.Center, Blocked);
                }

                return;
            }

            dragging = true;
            ghost = new GameObject("vc-drag", typeof(RectTransform), typeof(RawImage));
            ghost.transform.SetParent(GUIManager.CustomGUIFront.transform, false);
            RectTransform rect = ghost.GetComponent<RectTransform>();
            rect.sizeDelta = new Vector2(48f, 48f);
            RawImage image = ghost.GetComponent<RawImage>();
            image.texture = Icon;
            image.raycastTarget = false;
            image.color = new Color(1f, 1f, 1f, 0.9f);
            Move(eventData);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!dragging)
            {
                return;
            }

            Move(eventData);
        }

        private void OnDisable()
        {
            // A book closed in the middle of a drag sends no end of drag, so drop the floating icon here.
            if (ghost != null)
            {
                Destroy(ghost);
                ghost = null;
            }

            dragging = false;
        }

        /// <summary>
        /// Drops the dragged skill on a slot, or clears the slot it was dragged off.
        /// </summary>
        /// <param name="eventData">The pointer that was dragging.</param>
        public void OnEndDrag(PointerEventData eventData)
        {
            if (ghost != null)
            {
                Destroy(ghost);
                ghost = null;
            }

            if (!dragging)
            {
                return;
            }

            dragging = false;
            Player player = Player.m_localPlayer;
            if (player == null)
            {
                return;
            }

            BarSlotTag tag = Hit(eventData);
            if (tag != null && tag.ClassId == ClassId)
            {
                if (FromSlot >= 0)
                {
                    if (tag.Slot != FromSlot)
                    {
                        BarLayout.Swap(player, ClassId, FromSlot, tag.Slot);
                    }
                }
                else
                {
                    BarLayout.Place(player, ClassId, tag.Slot, ButtonId);
                }

                return;
            }

            if (FromSlot >= 0)
            {
                BarLayout.Clear(player, ClassId, FromSlot);
            }
        }

        private void Move(PointerEventData eventData)
        {
            if (ghost == null || GUIManager.CustomGUIFront == null)
            {
                return;
            }

            RectTransform parent = GUIManager.CustomGUIFront.GetComponent<RectTransform>();
            Canvas canvas = parent.GetComponentInParent<Canvas>();
            Camera cam = null;
            if (canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                cam = canvas.worldCamera;
            }

            Vector2 local;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, eventData.position, cam, out local))
            {
                ghost.GetComponent<RectTransform>().anchoredPosition = local;
            }
        }

        private static BarSlotTag Hit(PointerEventData eventData)
        {
            if (EventSystem.current == null)
            {
                return null;
            }

            List<RaycastResult> hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(eventData, hits);
            for (int i = 0; i < hits.Count; i++)
            {
                Transform walk = hits[i].gameObject.transform;
                while (walk != null)
                {
                    BarSlotTag tag = walk.GetComponent<BarSlotTag>();
                    if (tag != null)
                    {
                        return tag;
                    }

                    walk = walk.parent;
                }
            }

            return null;
        }
    }
}
