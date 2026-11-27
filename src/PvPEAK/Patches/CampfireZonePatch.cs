using BepInEx.Logging;
using HarmonyLib;
using Peak.Afflictions;
using PvPEAK.Model;
using Photon.Pun;
using Photon.Realtime;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using UnityEngine;
using static CharacterAfflictions;

namespace PvPEAK.Patches;
public class CampfireZonePatch
{
    //[HarmonyPatch(typeof(Campfire), nameof(RespawnChest.Interact_CastFinished))]
    //[HarmonyPrefix]
    //static bool Interact_CastFinishedPrefix(RespawnChest __instance, Character interactor)
    //{
    //    Plugin.touchedStatueTeam = Plugin.teamTracker.GetPlayerTeam(interactor.player);
    //    Plugin.StatueList.Add(__instance);
    //    return true;
    //}

    [HarmonyPatch(typeof(CharacterAfflictions), nameof(CharacterAfflictions.AddStatus))]
    [HarmonyPrefix]
    static bool AddStatusPrefix(CharacterAfflictions __instance, STATUSTYPE statusType, float amount, bool fromRPC = false, bool playEffects = true)
    {
        if (!Plugin.ItsPvPEAK) { return true; }
        if (!Plugin.IsAfterAwake) { return true; }
        Character character = __instance.character;
        if (!character) { return true; }
        float distance_to_fire = Utility.DistanceToCampfire(character.Center, out Campfire reference_fire);
        // Hunger must not increase while a scout waits near any campfire, lit or unlit.
        if (statusType == STATUSTYPE.Hunger && amount > 0 && distance_to_fire <= 15) { return false; }
        Team team = Plugin.teamTracker.GetPlayerTeam(character.player);
        if ( team == null ) { return true; }
        if (distance_to_fire > 15 || reference_fire.state != Campfire.FireState.Off) { return true; }
        foreach (string userId in team.players)
        {
            Photon.Realtime.Player photon_player = null;
            foreach (KeyValuePair<int, Photon.Realtime.Player> player in PhotonNetwork.CurrentRoom.Players)
            {
                if (player.Value.UserId == userId)
                {
                    photon_player = player.Value;
                    break;
                }
            }
            if (photon_player == null) { continue; }
            Character other_character = PlayerHandler.GetPlayerCharacter(photon_player);
            float other_distance_to_fire = Utility.DistanceToCampfire(other_character.Center, out Campfire other_fire);
            if (other_distance_to_fire > 15 || other_fire != reference_fire) {
                return true; }
        }
        return false;
    }

    private static MethodInfo? _reviveAtPosition;
    private static MethodInfo? _reviveCharacter;
    private static MethodInfo? _warpPlayer;

    [HarmonyPatch(typeof(Campfire), nameof(Campfire.Light_Rpc))]
    [HarmonyPostfix]
    static void LightRPCPostfix(Campfire __instance, bool updateSegment)
    {
        if (!Plugin.ItsPvPEAK) { return; }
        if (PhotonNetwork.IsMasterClient)
        {
            try
            {
                Plugin.ScoreTracking?.CampfireLit(__instance, updateSegment);
            }
            catch (Exception error)
            {
                Plugin.Logger.LogError($"Could not update scores at the campfire: {error}");
            }
        }
        // Light_Rpc already runs on every client. Revive locally instead of sending another RPC from inside it.
        ReviveDownedPlayers(__instance);
    }

    private static void ReviveDownedPlayers(Campfire campfire)
    {
        if (!campfire) return;
        _reviveAtPosition ??= AccessTools.Method(typeof(Character), "RPCA_ReviveAtPosition", new[] { typeof(Vector3), typeof(bool), typeof(int) });
        if (_reviveAtPosition == null)
        {
            Plugin.Logger.LogError("RPCA_ReviveAtPosition was not found; downed scouts were not revived.");
            return;
        }

        Vector3 position = campfire.transform.position + campfire.transform.up * 8f;
        var characters = new List<Character>(Character.AllCharacters);
        int revived = 0;
        foreach (Character character in characters)
        {
            if (!character || character.isBot || character.isScoutmaster || character.data == null)
                continue;
            if (!character.data.dead && !character.data.passedOut && !character.data.fullyPassedOut)
                continue;
            try
            {
                // -1 tells PEAK this is not a statue revive, so no biome is skipped.
                _reviveAtPosition.Invoke(character, new object[] { position, true, -1 });
                revived++;
            }
            catch (Exception error)
            {
                if (!TryReviveWithoutDroppingItems(character, position))
                    Plugin.Logger.LogError($"Could not revive {character.characterName}: {error.InnerException ?? error}");
                else
                    revived++;
            }
        }
        if (revived > 0)
            Plugin.Logger.LogInfo($"Revived {revived} scouts at {campfire.name}.");
    }

    // The game revive drops held items first. If that throws, still clear the downed state and move the scout.
    private static bool TryReviveWithoutDroppingItems(Character character, Vector3 position)
    {
        _reviveCharacter ??= AccessTools.Method(typeof(Character), "ReviveCharacter", new[] { typeof(bool) });
        _warpPlayer ??= AccessTools.Method(typeof(Character), "WarpPlayer", new[] { typeof(Vector3), typeof(bool) });
        if (_reviveCharacter == null || _warpPlayer == null)
            return false;
        try
        {
            _reviveCharacter.Invoke(character, new object[] { true });
            _warpPlayer.Invoke(character, new object[] { position, true });
            return true;
        }
        catch (Exception error)
        {
            Plugin.Logger.LogError($"Could not finish reviving {character.characterName}: {error.InnerException ?? error}");
            return false;
        }
    }

}
