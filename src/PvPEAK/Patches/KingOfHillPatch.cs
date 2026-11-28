using HarmonyLib;
using UnityEngine;

namespace PvPEAK.Patches;

[HarmonyPatch]
internal static class KingOfHillPatch
{
    [HarmonyPatch(typeof(CharacterInput), nameof(CharacterInput.Sample))]
    [HarmonyPostfix]
    private static void LockMovement(CharacterInput __instance)
    {
        Character local = Character.localCharacter;
        if (local && ReferenceEquals(local.input, __instance) &&
            (Plugin.KingOfHill?.MovementLocked == true || Plugin.HillSettingsMenu?.IsOpen == true))
        {
            __instance.movementInput = Vector2.zero;
            __instance.jumpWasPressed = false;
            __instance.jumpIsPressed = false;
            __instance.sprintIsPressed = false;
            __instance.sprintWasPressed = false;
            __instance.sprintToggleWasPressed = false;
            __instance.usePrimaryIsPressed = false;
            __instance.usePrimaryWasPressed = false;
            __instance.useSecondaryIsPressed = false;
            __instance.useSecondaryWasPressed = false;
        }
    }

    [HarmonyPatch(typeof(AirportCheckInKiosk), nameof(AirportCheckInKiosk.GetInteractionText))]
    [HarmonyPostfix]
    private static void KioskText(ref string __result)
    {
        if (Plugin.KingOfHill?.Active == true) __result = "Завершить Царя горы";
    }

    [HarmonyPatch(typeof(AirportCheckInKiosk), nameof(AirportCheckInKiosk.Interact_CastFinished))]
    [HarmonyPrefix]
    private static bool KioskFinish(Character interactor)
    {
        if (Plugin.KingOfHill?.Active != true) return true;
        if (interactor && interactor.IsLocal) Plugin.KingOfHill.RequestStop();
        return false;
    }
}
