using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Hides items worn on the back, together with their attached effects, while a player is in another form.
    /// Only the visual instances are deactivated; equipment state is untouched.
    /// </summary>
    internal sealed class FormBackItems
    {
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> LeftBack =
            AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_leftBackItemInstance");
        private static readonly AccessTools.FieldRef<VisEquipment, GameObject> RightBack =
            AccessTools.FieldRefAccess<VisEquipment, GameObject>("m_rightBackItemInstance");

        private readonly List<GameObject> hidden = new List<GameObject>();
        private VisEquipment vis;

        internal void Hide(Player player)
        {
            if (player == null)
            {
                return;
            }

            if (vis == null)
            {
                vis = player.GetComponentInChildren<VisEquipment>(true);
            }

            if (vis == null)
            {
                return;
            }

            hidden.RemoveAll(item => item == null);
            HideItem(LeftBack(vis));
            HideItem(RightBack(vis));
            HideAnchor(vis.m_backShield);
            HideAnchor(vis.m_backMelee);
            HideAnchor(vis.m_backTwohandedMelee);
            HideAnchor(vis.m_backBow);
            HideAnchor(vis.m_backTool);
            HideAnchor(vis.m_backAtgeir);
        }

        private void HideAnchor(Transform anchor)
        {
            if (anchor == null)
            {
                return;
            }

            for (int i = 0; i < anchor.childCount; i++)
            {
                GameObject child = anchor.GetChild(i).gameObject;
                // Attached item visuals are instantiated clones. Leave any skeleton bones under the anchor alone.
                if (child.name.EndsWith("(Clone)", System.StringComparison.Ordinal))
                {
                    HideItem(child);
                }
            }
        }

        private void HideItem(GameObject item)
        {
            if (item == null || !item.activeSelf)
            {
                return;
            }

            item.SetActive(false);
            if (!hidden.Contains(item))
            {
                hidden.Add(item);
            }
        }

        internal void Restore()
        {
            for (int i = 0; i < hidden.Count; i++)
            {
                if (hidden[i] != null)
                {
                    hidden[i].SetActive(true);
                }
            }

            hidden.Clear();
        }
    }
}
