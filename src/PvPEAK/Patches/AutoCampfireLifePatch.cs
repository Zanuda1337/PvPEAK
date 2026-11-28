using HarmonyLib;

namespace PvPEAK.Patches;

[HarmonyPatch]
internal static class AutoCampfireLifePatch
{
    [HarmonyPatch(typeof(Character), nameof(Character.SetDead))]
    [HarmonyPostfix]
    private static void SetDead(Character __instance) => Plugin.AutoCampfire?.RecordLifeState(__instance, true);

    [HarmonyPatch(typeof(Character), nameof(Character.ReviveCharacter))]
    [HarmonyPostfix]
    private static void Revived(Character __instance) => Plugin.AutoCampfire?.RecordLifeState(__instance, false);
}
