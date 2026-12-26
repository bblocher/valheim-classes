using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Seats the iron helmet on Bones. On a skeleton's head joint it sinks into the skull and faces sideways,
    /// so it is lifted, slid forward, and turned a quarter counter-clockwise, seen from above. Runs on every client that draws him.
    /// </summary>
    [HarmonyPatch(typeof(VisEquipment), "SetHelmetEquipped")]
    internal static class BonesHelmetFit
    {
        private const float Lift = 0.08f;
        private const float Forward = 0.05f;
        private const float Turn = -90f;

        private static void Postfix(VisEquipment __instance, int hash, bool __result)
        {
            if (!__result || hash == 0 || __instance.m_helmet == null || __instance.m_helmet.childCount == 0)
            {
                return;
            }

            ZNetView view = __instance.GetComponent<ZNetView>();
            if (view == null || !view.IsValid() || !view.GetZDO().GetBool(PetService.BonesKey, false))
            {
                return;
            }

            // The helmet just put on is the newest child of the head joint.
            Transform helmet = __instance.m_helmet.GetChild(__instance.m_helmet.childCount - 1);
            Vector3 up = __instance.transform.up;
            helmet.rotation = Quaternion.AngleAxis(Turn, up) * helmet.rotation;
            helmet.position += up * (Lift * __instance.transform.lossyScale.y);
            helmet.position += __instance.transform.forward * (Forward * __instance.transform.lossyScale.z);
        }
    }
}
