using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Peak.Afflictions;
using PvPEAK.GameObjects;
using UnityEngine;

namespace PvPEAK.Patches;

[HarmonyPatch(typeof(Character), nameof(Character.ReviveCharacter))]
internal static class ConductRevivePatch
{
    [HarmonyPrefix]
    private static void Prefix(Character __instance, out bool __state)
    {
        __state = Plugin.ItsPvPEAK && __instance && __instance.IsLocal &&
            __instance.data != null && __instance.data.dead;
    }

    [HarmonyPostfix]
    private static void Postfix(Character __instance, bool __state)
    {
        if (__state && __instance && __instance.data != null && !__instance.data.dead)
            Plugin.Conduct?.Revived(__instance);
    }
}

[HarmonyPatch(typeof(RescueHook), nameof(RescueHook.Fire))]
internal static class ConductHookPatch
{
    [HarmonyPrefix]
    private static void Prefix(RescueHook __instance, out Character? __state)
    {
        __state = null;
        if (!__instance.item) return;
        Character holder = __instance.item.holderCharacter;
        if (!Plugin.ItsPvPEAK || !holder || !holder.IsLocal || !Conduct.HasFinished(holder) || __instance.SOMETHING_BROKE)
            return;
        RaycastHit hit = __instance.GetHit(out _);
        if (hit.collider && CharacterRagdoll.TryGetCharacterFromCollider(hit.collider, out Character target) && target)
            __state = target;
    }

    [HarmonyPostfix]
    private static void Postfix(RescueHook __instance, Character? __state)
    {
        if (__state)
            Plugin.Conduct?.Offence(__instance.item.holderCharacter, __state!);
    }
}

[HarmonyPatch]
internal static class ConductKickPatch
{
    [HarmonyTargetMethod]
    private static MethodBase TargetMethod()
    {
        var closure = typeof(CharacterGrabbing).GetNestedTypes(BindingFlags.NonPublic)
            .Single(type => type.Name.Contains("DisplayClass") && type.GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Any(method => method.Name.Contains("KickRoutine")));
        var iterator = closure.GetNestedTypes(BindingFlags.NonPublic)
            .Single(type => type.Name.Contains("KickRoutine"));
        return AccessTools.Method(iterator, "MoveNext");
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var fall = AccessTools.Method(typeof(Character), nameof(Character.Fall), new[] { typeof(float), typeof(float) });
        var calls = code.Where(instruction => instruction.Calls(fall)).ToList();
        if (calls.Count != 1)
            throw new InvalidOperationException("Kick routine changed; cannot identify the actual hit.");
        calls[0].opcode = OpCodes.Call;
        calls[0].operand = AccessTools.Method(typeof(ConductKickPatch), nameof(FallFromKick));
        return code;
    }

    private static void FallFromKick(Character target, float duration, float extra)
    {
        target.Fall(duration, extra);
        Plugin.Conduct?.Offence(Character.localCharacter, target);
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.FeedItem))]
internal static class ConductHelpPatch
{
    [HarmonyPostfix]
    private static void Postfix(Character __instance, Item item)
    {
        if (!Plugin.ItsPvPEAK || !item || !item.trueHolderCharacter || !item.trueHolderCharacter.IsLocal || !IsHelpful(item))
            return;
        Plugin.Conduct?.Help(item.trueHolderCharacter, __instance);
    }

    private static bool IsHelpful(Item item)
    {
        foreach (ItemActionBase action in item.GetComponents<ItemActionBase>())
        {
            if (!action || !action.isActiveAndEnabled) continue;
            if (action is Action_RestoreHunger food && food.restorationAmount > 0 ||
                action is Action_ModifyStatus status && status.changeAmount < 0 ||
                action is Action_ClearAllStatus || action is Peak.Action_HealingGem)
                return true;
            if (action is Action_ApplyAffliction apply && apply.affliction != null &&
                (IsHealing(apply.affliction) || (apply.extraAfflictions != null && apply.extraAfflictions.Any(IsHealing))))
                return true;
        }
        return false;
    }

    private static bool IsHealing(Affliction affliction) => affliction != null &&
        (affliction is Affliction_HealAll || affliction is Affliction_ClearAllStatus ||
         affliction is Affliction_AdjustStatus status && status.statusAmount < 0 ||
         affliction is Affliction_AdjustStatusOverTime overTime && overTime.statusPerSecond < 0);
}
