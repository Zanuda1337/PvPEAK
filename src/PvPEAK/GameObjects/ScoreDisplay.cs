using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PvPEAK.GameObjects;

internal sealed class ScoreDisplay : MonoBehaviour
{
    private readonly Dictionary<string, double> _previousTotals = new(StringComparer.Ordinal);
    private Dictionary<string, double> _baseTotals = new(StringComparer.Ordinal);
    private Dictionary<string, double> _currentTotals = new(StringComparer.Ordinal);
    private int _historyCount;
    private float _showUntil;
    private float _addUntil;
    private GUIStyle? _style;
    private GUIStyle? _winnerStyle;
    private bool _visible = true;

    private void Update()
    {
        var match = Plugin.ScoreTransport?.Match;
        if (!Plugin.ItsPvPEAK || match == null)
        {
            _historyCount = 0;
            _previousTotals.Clear();
            _showUntil = 0;
            return;
        }

        var keyboard = Keyboard.current;
        var key = Plugin.ConfigurationHandler.ScoreDisplayKey.Value;
        var character = Character.localCharacter;
        if (character && character.CanDoInput() && keyboard != null && key > Key.None && key <= Key.MediaForward &&
            keyboard[key].wasPressedThisFrame)
            _visible = !_visible;

        if (match.History.Count == _historyCount) return;

        _baseTotals = new Dictionary<string, double>(_previousTotals, StringComparer.Ordinal);
        _currentTotals = new Dictionary<string, double>(match.Totals, StringComparer.Ordinal);
        _previousTotals.Clear();
        foreach (var entry in _currentTotals) _previousTotals.Add(entry.Key, entry.Value);
        _historyCount = match.History.Count;
        _addUntil = Time.unscaledTime + 5f;
        _showUntil = Time.unscaledTime + 10f;
    }

    private void OnGUI()
    {
        var match = Plugin.ScoreTransport?.Match;
        if (Plugin.ItsPvPEAK && match != null && match.IsFinished && match.Totals.Count > 0)
        {
            _winnerStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 36, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            int winnerRow = 0;
            foreach (string winner in match.GetWinningTeams())
            {
                _winnerStyle.normal.textColor = ColorUtility.TryParseHtmlString("#" + winner, out Color color) ? color : Color.white;
                GUI.Label(new Rect(0, Screen.height * 0.25f + winnerRow * 48, Screen.width, 48), $"Победители: {ScoreTeamNames.GetName(winner)}", _winnerStyle);
                winnerRow++;
            }
        }
        if (!Plugin.ItsPvPEAK || match == null || !_visible) return;
        bool showLevelResult = Time.unscaledTime < _showUntil;
        var totals = showLevelResult ? _currentTotals : match.GetLiveTotals();
        if (totals.Count == 0) return;
        _style ??= new GUIStyle(GUI.skin.label) { fontSize = 24, fontStyle = FontStyle.Bold };
        int row = 0;
        foreach (var entry in totals.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal))
        {
            _baseTotals.TryGetValue(entry.Key, out double previous);
            double delta = entry.Value - previous;
            string points = showLevelResult && Time.unscaledTime < _addUntil && delta > 0
                ? $"{previous:0.##} (+{delta:0.##})"
                : $"{entry.Value:0.##}";
            _style.normal.textColor = ColorUtility.TryParseHtmlString("#" + entry.Key, out Color color) ? color : Color.white;
            GUI.Label(new Rect(30, 100 + row * 34, 600, 32), $"{ScoreTeamNames.GetName(entry.Key)}: {points}", _style);
            row++;
        }
    }
}
