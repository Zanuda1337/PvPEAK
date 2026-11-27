using System;
using System.Collections.Generic;
using UnityEngine;
using Zorro.Core;

namespace PvPEAK.GameObjects;

internal static class ScoreTeamNames
{
    // PassportManager displays Customization.skins in this order.
    private static readonly string[] PaletteNames =
    {
        "Красные", "Оранжевые", "Жёлтые", "Салатовые", "Зелёные",
        "Бирюзовые", "Синие", "Фиолетовые", "Розовые"
    };

    private static Dictionary<string, string>? _names;

    internal static string GetName(string colorId)
    {
        if (_names == null)
        {
            var customization = Singleton<Customization>.Instance;
            if (customization && customization.skins != null)
            {
                var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < Math.Min(customization.skins.Length, PaletteNames.Length); i++)
                {
                    var option = customization.skins[i];
                    if (option)
                        names[ColorUtility.ToHtmlStringRGBA(option.color)] = PaletteNames[i];
                }
                if (names.Count > 0) _names = names;
            }
        }

        return _names != null && _names.TryGetValue(colorId, out var name) ? name : $"Команда #{colorId}";
    }
}
