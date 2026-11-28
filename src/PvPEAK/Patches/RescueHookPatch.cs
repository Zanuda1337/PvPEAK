using HarmonyLib;
using UnityEngine;

namespace PvPEAK.Patches;

[HarmonyPatch(typeof(RescueHook), nameof(RescueHook.GetHit))]
internal static class RescueHookPatch
{
    [HarmonyPostfix]
    private static void Postfix(RescueHook __instance, ref RaycastHit __result)
    {
        if (!Plugin.ItsPvPEAK || !__result.collider ||
            !CharacterRagdoll.TryGetCharacterFromCollider(__result.collider, out Character target) || !target)
            return;

        Character holder = __instance.item.holderCharacter;
        if (!holder || !holder.player || !target.player || !holder.player.view || !target.player.view)
            return;

        var holderTeam = Plugin.teamTracker.GetPlayerTeam(holder.player);
        var targetTeam = Plugin.teamTracker.GetPlayerTeam(target.player);
        if (holderTeam == null || targetTeam == null || holderTeam == targetTeam ||
            (Utility.DistanceToCampfire(target.Center, out _) > Plugin.ConfigurationHandler.ItemSafeDistance &&
             Utility.DistanceToCampfire(holder.Center, out _) > Plugin.ConfigurationHandler.ItemSafeDistance))
            return;

        __instance.item.raycastingCharacter = false;
        __result = default;
    }
}
