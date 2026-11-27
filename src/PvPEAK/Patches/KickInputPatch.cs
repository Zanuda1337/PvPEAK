using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine.InputSystem;

namespace PvPEAK.Patches;

// Replace only the kick branch's input; the separate reach branch keeps the game's input.
[HarmonyPatch(typeof(CharacterGrabbing), nameof(CharacterGrabbing.Update))]
internal static class KickInputPatch
{
    private static bool IsKickRequested(Character character)
    {
        if (!character || !character.CanDoInput() || character.data.currentItem != null)
            return false;

        var keyboard = Keyboard.current;
        var key = Plugin.ConfigurationHandler.KickKey.Value;
        if (keyboard == null || key <= Key.None || key > Key.MediaForward || !keyboard[key].isPressed)
            return false;

        return !Plugin.ConfigurationHandler.DisableKickAtCampfire.Value ||
            Utility.DistanceToCampfire(character.Center, out _) > Plugin.ConfigurationHandler.ItemSafeDistance;
    }

    private static bool UseKickBranch(CharacterGrabbing grabbing)
    {
        if (!Plugin.ItsPvPEAK)
            return grabbing.isKickMode;

        // Keep the native kick timer running until the animation state resets.
        return grabbing.character.data.isKicking || IsKickRequested(grabbing.character);
    }

    private static float KickInputTime(CharacterData data)
    {
        if (!Plugin.ItsPvPEAK)
            return data.sincePressReach;

        Character character = Character.localCharacter;
        return character && IsKickRequested(character) ? 0f : float.PositiveInfinity;
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var kickMode = AccessTools.PropertyGetter(typeof(CharacterGrabbing), nameof(CharacterGrabbing.isKickMode));
        var reachTime = AccessTools.Field(typeof(CharacterData), nameof(CharacterData.sincePressReach));
        var modeCalls = code.Where(instruction => instruction.Calls(kickMode)).ToList();
        var reachReads = code.Where(instruction => instruction.LoadsField(reachTime)).ToList();
        if (modeCalls.Count != 1 || reachReads.Count != 2 ||
            code.IndexOf(modeCalls[0]) > code.IndexOf(reachReads[0]))
            throw new InvalidOperationException("CharacterGrabbing.Update has changed; cannot safely remap kick input.");

        modeCalls[0].opcode = OpCodes.Call;
        modeCalls[0].operand = AccessTools.Method(typeof(KickInputPatch), nameof(UseKickBranch));
        reachReads[0].opcode = OpCodes.Call;
        reachReads[0].operand = AccessTools.Method(typeof(KickInputPatch), nameof(KickInputTime));
        return code;
    }
}
