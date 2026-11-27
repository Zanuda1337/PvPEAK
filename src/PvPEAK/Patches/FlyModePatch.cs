using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PvPEAK.Patches;

// Development flight. It follows Fly Enabled in the BepInEx config and stays off unless that setting is true.
[HarmonyPatch]
internal static class FlyModePatch
{
    private static bool _gravityDisabled;

    private static bool IsActive()
    {
        return Plugin.ConfigurationHandler.FlyEnabled.Value;
    }

    [HarmonyPatch(typeof(Character), nameof(Character.CheckGravity))]
    [HarmonyPrefix]
    private static bool DisableGravity(Character __instance, ref bool __result)
    {
        if (!IsActive() || !__instance.IsLocal)
            return true;

        __result = false;
        return false;
    }

    [HarmonyPatch(typeof(Character), "FixedUpdate")]
    [HarmonyPostfix]
    private static void SuppressFall(Character __instance)
    {
        if (!IsActive() || !__instance.IsLocal)
            return;

        __instance.data.sinceGrounded = 0f;
        __instance.data.fallSeconds = 0f;
    }

    [HarmonyPatch(typeof(CharacterMovement), "FixedUpdate")]
    [HarmonyPostfix]
    private static void Fly(CharacterMovement __instance)
    {
        Character character = __instance.character;
        if (!character || !character.IsLocal || character.refs?.ragdoll == null)
            return;
        if (!IsActive())
        {
            if (_gravityDisabled)
                RestoreGravity(character);
            return;
        }
        _gravityDisabled = true;

        character.data.isGrounded = false;
        character.data.sinceGrounded = 0f;
        character.data.fallSeconds = 0f;

        Vector3 direction = character.data.lookDirection * character.input.movementInput.y
            + character.data.lookDirection_Right * character.input.movementInput.x;
        if (direction.sqrMagnitude > 1f)
            direction.Normalize();

        Keyboard? keyboard = Keyboard.current;
        bool fast = keyboard != null && (keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed);
        float speed = PositiveSpeed(fast ? Plugin.ConfigurationHandler.FastFlySpeed.Value : Plugin.ConfigurationHandler.FlySpeed.Value,
            fast ? 66f : 22f);
        Vector3 velocity = direction * speed;

        var parts = character.refs.ragdoll.partList;
        for (int i = 0; i < parts.Count; i++)
        {
            Rigidbody rig = parts[i].rig;
            if (!rig || rig.isKinematic)
                continue;

            rig.useGravity = false;
            rig.linearVelocity = velocity;
            rig.angularVelocity = Vector3.zero;
        }
    }

    private static void RestoreGravity(Character character)
    {
        _gravityDisabled = false;
        var parts = character.refs.ragdoll.partList;
        for (int i = 0; i < parts.Count; i++)
        {
            Rigidbody rig = parts[i].rig;
            if (!rig || rig.isKinematic)
                continue;
            rig.useGravity = true;
        }
    }

    private static float PositiveSpeed(float value, float fallback)
    {
        return value > 0f && !float.IsNaN(value) && !float.IsInfinity(value) ? value : fallback;
    }
}
