using System;
using HarmonyLib;
using UnityEngine;

namespace PvPEAK.Patches;

[HarmonyPatch(typeof(CharacterAfflictions), nameof(CharacterAfflictions.statusSum), MethodType.Getter)]
internal static class ConductStaminaPatch
{
    [HarmonyPostfix]
    private static void Postfix(CharacterAfflictions __instance, ref float __result)
    {
        __result += Plugin.Conduct?.Penalty(__instance.character) ?? 0f;
    }
}

// Reuse the game's bar segment and its layout/animation for the new status.
[HarmonyPatch]
internal static class ConductBarPatch
{
    [HarmonyPatch(typeof(StaminaBar), nameof(StaminaBar.Start))]
    [HarmonyPostfix]
    private static void Start(StaminaBar __instance)
    {
        if (__instance.afflictions == null || __instance.afflictions.Length == 0) return;
        BarAffliction source = __instance.afflictions[0];
        if (!source || !source.icon) return;
        var copy = UnityEngine.Object.Instantiate(source.gameObject, source.transform.parent);
        copy.name = "PvPEAK Conduct";
        var segment = copy.GetComponent<BarAffliction>();
        var marker = copy.AddComponent<ConductBarSegment>();
        marker.CreateIcon(segment);
        Array.Resize(ref __instance.afflictions, __instance.afflictions.Length + 1);
        __instance.afflictions[__instance.afflictions.Length - 1] = segment;
        var owner = __instance.gameObject.AddComponent<ConductBarOwner>();
        owner.Segment = segment;
    }

    [HarmonyPatch(typeof(StaminaBar), nameof(StaminaBar.Update))]
    [HarmonyPrefix]
    private static void Update(StaminaBar __instance)
    {
        var owner = __instance.GetComponent<ConductBarOwner>();
        if (owner && owner.Segment)
            SetSize(owner.Segment, __instance);
    }

    [HarmonyPatch(typeof(BarAffliction), nameof(BarAffliction.ChangeAffliction))]
    [HarmonyPrefix]
    private static bool ChangeAffliction(BarAffliction __instance, StaminaBar bar)
    {
        if (!__instance.GetComponent<ConductBarSegment>()) return true;
        SetSize(__instance, bar);
        return false;
    }

    private static void SetSize(BarAffliction segment, StaminaBar bar)
    {
        Character observed = Character.observedCharacter;
        float penalty = observed ? Plugin.Conduct?.Penalty(observed) ?? 0f : 0f;
        segment.size = penalty > 0f ? Mathf.Max(bar.minAfflictionWidth, bar.fullBar.sizeDelta.x * penalty) : 0f;
        if (segment.gameObject.activeSelf != (penalty > 0f))
            segment.gameObject.SetActive(penalty > 0f);
    }
}

internal sealed class ConductBarOwner : MonoBehaviour
{
    internal BarAffliction? Segment;
}

internal sealed class ConductBarSegment : MonoBehaviour
{
    private Texture2D? _texture;
    private Sprite? _sprite;

    internal void CreateIcon(BarAffliction segment)
    {
        // A small brain silhouette, rendered in the same tint as the native status icons.
        string[] pixels = {
            "....###..###....", "...#####.####...", "..##..#####.##..", ".##....##....##.",
            ".##.##.##.##.##.", "##..##.##.##..##", "##.###.##.###.##", "##....####....##",
            "##.##.####.##.##", ".#.##..##..##.#.", ".##....##....##.", "..##.######.##..",
            "...###.##.###...", ".....######.....", "......####......", "................"
        };
        _texture = new Texture2D(16, 16, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
        for (int y = 0; y < 16; y++)
            for (int x = 0; x < 16; x++)
                _texture.SetPixel(x, 15 - y, pixels[y][x] == '#' ? Color.white : Color.clear);
        _texture.Apply();
        _sprite = Sprite.Create(_texture, new Rect(0, 0, 16, 16), new Vector2(0.5f, 0.5f));
        segment.icon.sprite = _sprite;
    }

    private void OnDestroy()
    {
        if (_sprite) Destroy(_sprite);
        if (_texture) Destroy(_texture);
    }
}
