using HarmonyLib;
using UnityEngine;

namespace ValheimClasses.Gameplay
{
    // Marks a Wizard Spire. Nothing damages it; its builder can still take it down with the hammer.
    internal sealed class WizardSpireUnbreakable : MonoBehaviour
    {
    }

    [HarmonyPatch(typeof(WearNTear), nameof(WearNTear.ApplyDamage))]
    internal static class WizardSpireDamagePatch
    {
        private static bool Prefix(WearNTear __instance, ref bool __result)
        {
            if (__instance.GetComponent<WizardSpireUnbreakable>() == null)
            {
                return true;
            }

            __result = false;
            return false;
        }
    }
}
