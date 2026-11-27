using BepInEx.Logging;
using HarmonyLib;
using Photon.Pun;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Text;
using UnityEngine;
using static BingBongSpawnTool;
using static Zorro.ControllerSupport.Rumble.RumbleClip;

namespace PvPEAK.Patches;

public class StatuePatch
{

    
    [HarmonyPatch(typeof(RespawnChest), nameof(RespawnChest.Interact_CastFinished))]
    [HarmonyPrefix]
    static bool Interact_CastFinishedPrefix(RespawnChest __instance, Character interactor)
    {
        if (!Plugin.ItsPvPEAK) { return true; }
        //Plugin.touchedStatueTeam = Plugin.teamTracker.GetPlayerTeam(interactor.player);
        //Plugin.StatueList.Add(__instance);
        return true;
    }

    public static bool CheckSkipRespawn()
    {
        if (!Plugin.ItsPvPEAK)
        {
            return Ascents.canReviveDead;
        }
        return false;
    }

    [HarmonyPatch(typeof(RespawnChest), nameof(RespawnChest.SpawnItems))]
    [HarmonyTranspiler]
    static IEnumerable<CodeInstruction> SpawnItemsTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var reviveCheck = AccessTools.PropertyGetter(typeof(Ascents), nameof(Ascents.canReviveDead));
        var calls = code.Where(instruction => instruction.Calls(reviveCheck)).ToList();
        if (calls.Count != 1)
        {
            Plugin.Logger.LogWarning("Could not locate the statue revive check; leaving the original behavior unchanged.");
            return code;
        }

        // Recent PEAK versions already store and return the spawned items.
        calls[0].operand = AccessTools.Method(typeof(StatuePatch), nameof(CheckSkipRespawn));
        return code;
    }

    //[HarmonyPatch(typeof(RespawnChest), nameof(RespawnChest.SpawnItems))]
    //[HarmonyPrefix]
    //static bool SpawnItemsPrefix(RespawnChest __instance)
    //{
    //    UnlimitedLogger.GetInstance().DebugMessage(LogLevel.Info, DebugLogType.CampfireLogic, $"Spawn item prefix");
    //    if (!PhotonNetwork.IsMasterClient)
    //    {
    //        return false;
    //    }
    //    return true;
    //}


    [HarmonyPatch(typeof(RespawnChest), nameof(RespawnChest.SpawnItems))]
    [HarmonyPostfix]
    static void SpawnItemsPostfix(ref List<PhotonView> __result, RespawnChest __instance)
    {
        if (!Plugin.ItsPvPEAK) { return; }
        //if (__result != null)
        //{
        //    UnlimitedLogger.GetInstance().DebugMessage(LogLevel.Info, DebugLogType.CampfireLogic, $"Items Spawned: {__result.Count}");
        //    foreach (PhotonView view in __result)
        //    {
        //        Plugin.itemTracker.SetItemToTeam(view.GetComponent<Item>(), Plugin.touchedStatueTeam);
        //    }
        //}
    }




    [HarmonyPatch(typeof(RespawnChest), nameof(RespawnChest.GetInteractionText))]
    [HarmonyPostfix]
    static void GetInteractionTextPostfix(ref string __result, RespawnChest __instance)
    {
        if (!Plugin.ItsPvPEAK) { return; }
        __result = LocalizedText.GetText("TOUCH");
    }
}

