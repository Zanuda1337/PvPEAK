using System.Collections;
using HarmonyLib;
using UnityEngine;
using Zorro.Core;

namespace PvPEAK.Patches;

// Some level loaders skip the beach-start callback that normally schedules this item.
[HarmonyPatch]
internal static class GrappleModeStartPatch
{
    private static bool _challengeItemScheduled;

    internal static void Reset() => _challengeItemScheduled = false;

    [HarmonyPatch(typeof(Character), nameof(Character.TestSpawnChallengeItems))]
    [HarmonyPrefix]
    private static bool AvoidDuplicateChallengeItem(Character __instance)
    {
        return !Plugin.ItsPvPEAK || !__instance || !__instance.IsLocal || !_challengeItemScheduled ||
            RunSettings.GetValue(RunSettings.SETTINGTYPE.GrappleMode, false) != 1;
    }

    [HarmonyPatch(typeof(Character), nameof(Character.TestSpawnChallengeItems))]
    [HarmonyPostfix]
    private static void ChallengeItemsScheduled(Character __instance)
    {
        if (__instance && __instance.IsLocal && RunSettings.GetValue(RunSettings.SETTINGTYPE.GrappleMode, false) == 1)
            _challengeItemScheduled = true;
    }

    [HarmonyPatch(typeof(Character), "Start")]
    [HarmonyPostfix]
    private static void CharacterStarted(Character __instance)
    {
        if (__instance && __instance.IsLocal)
            __instance.StartCoroutine(EnsureChallengeItem(__instance));
    }

    private static IEnumerator EnsureChallengeItem(Character character)
    {
        float started = Time.realtimeSinceStartup;
        var wait = new WaitForSecondsRealtime(0.5f);
        while (character && Time.realtimeSinceStartup - started < 60f)
        {
            if (_challengeItemScheduled) yield break;
            if (Plugin.ItsPvPEAK && Plugin.IsAfterAwake && GameUtils.instance &&
                RunSettings.GetValue(RunSettings.SETTINGTYPE.GrappleMode, false) == 1 &&
                character.IsLocal && character.player && character.data != null && character.refs != null && character.refs.items)
            {
                var database = SingletonAsset<ItemDatabase>.Instance;
                if (database && ItemDatabase.TryGetItem(RunSettings.GRAPPLE_MODE_ITEM, out Item prefab) && prefab)
                {
                    if (character.player.HasInAnySlot(prefab.itemID) || character.data.currentItem && character.data.currentItem.itemID == prefab.itemID)
                    {
                        _challengeItemScheduled = true;
                        yield break;
                    }

                    // Give PEAK's own beach coroutine time to schedule and equip the item first.
                    if (Time.realtimeSinceStartup - started >= 6f && character.data.isGrounded &&
                        character.data.passedOutOnTheBeach <= 0 && !character.warping && !character.data.currentItem)
                    {
                        character.TestSpawnChallengeItems();
                        Plugin.Logger.LogInfo("Scheduled the missing grapple-mode item using PEAK's normal startup routine.");
                        yield break;
                    }
                }
            }
            yield return wait;
        }
    }
}
