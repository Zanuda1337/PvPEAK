using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PvPEAK.Model;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace PvPEAK.GameObjects;

internal sealed class ScoreDisplay : MonoBehaviour
{
    private readonly Dictionary<string, double> _previousTotals = new(StringComparer.Ordinal);
    private readonly StringBuilder _text = new();
    private Dictionary<string, double> _baseTotals = new(StringComparer.Ordinal);
    private Dictionary<string, double> _currentTotals = new(StringComparer.Ordinal);
    private int _historyCount;
    private float _showUntil;
    private float _addUntil;
    private TextMeshProUGUI? _scores;
    private TextMeshProUGUI? _winners;
    private GUIManager? _gui;
    private readonly List<TMP_SubMeshUI> _scoreSubMeshes = new();
    private readonly List<TMP_SubMeshUI> _winnerSubMeshes = new();
    private string? _scoreText;
    private string? _winnerText;
    private bool _scoresWereActive;
    private bool _winnersWereActive;
    private bool _reportedWaitingForScore;
    private enum DisplayMode { Simple, Advanced, Off }
    private DisplayMode _mode = DisplayMode.Simple;

    private void Update()
    {
        var keyboard = Keyboard.current;
        var character = Character.localCharacter;
        if (Plugin.ItsPvPEAK && character && GUIManager.instance && character.CanDoInput() && keyboard != null && keyboard.uKey.wasPressedThisFrame)
            _mode = (DisplayMode)(((int)_mode + 1) % 3);

        var match = Plugin.ScoreTransport?.Match;
        if (!Plugin.ItsPvPEAK || match == null)
        {
            if (Plugin.ItsPvPEAK && Plugin.IsAfterAwake && !_reportedWaitingForScore)
            {
                Plugin.Logger.LogInfo("Score display is waiting for the match state from the host.");
                _reportedWaitingForScore = true;
            }
            if (!Plugin.ItsPvPEAK) _reportedWaitingForScore = false;
            _historyCount = 0;
            _previousTotals.Clear();
            _showUntil = 0;
            return;
        }
        _reportedWaitingForScore = false;

        if (match.History.Count == _historyCount) return;

        _baseTotals = new Dictionary<string, double>(_previousTotals, StringComparer.Ordinal);
        _currentTotals = new Dictionary<string, double>(match.Totals, StringComparer.Ordinal);
        _previousTotals.Clear();
        foreach (var entry in _currentTotals) _previousTotals.Add(entry.Key, entry.Value);
        _historyCount = match.History.Count;
        _addUntil = Time.unscaledTime + 5f;
        _showUntil = Time.unscaledTime + 10f;
    }

    private void LateUpdate()
    {
        if (!EnsureLabels())
            return;

        var match = Plugin.ScoreTransport?.Match;
        bool showScores = Plugin.ItsPvPEAK && match != null;
        string scores = showScores && _mode != DisplayMode.Off
            ? (_mode == DisplayMode.Advanced ? BuildDetails(match!) : BuildScores(match!)) : "";
        _scores!.fontSize = _mode == DisplayMode.Advanced ? 21f : 28f;
        string winners = Plugin.ItsPvPEAK && match != null ? BuildWinners(match) : "";
        Apply(_scores!, scores, ref _scoreText, ref _scoresWereActive, _scoreSubMeshes);
        Apply(_winners!, winners, ref _winnerText, ref _winnersWereActive, _winnerSubMeshes);
    }

    // Keep the labels active. Deactivating a TextMeshPro object clears its renderer,
    // and the next activation leaves it culled, so the scoreboard never comes back.
    private static void Apply(TextMeshProUGUI label, string value, ref string? cache, ref bool wasActive,
        List<TMP_SubMeshUI> subMeshes)
    {
        if (!label.gameObject.activeSelf)
            label.gameObject.SetActive(true);
        bool changed = cache != value || label.text != value;
        if (changed)
        {
            label.text = value;
            cache = value;
        }
        bool active = label.isActiveAndEnabled;
        if (label.canvasRenderer != null)
            label.canvasRenderer.cull = false;
        if (active && (changed || !wasActive))
        {
            label.ForceMeshUpdate(true);
            label.GetComponentsInChildren(true, subMeshes);
        }
        wasActive = active;
        // TMP renders fallback-font characters in separate submeshes. Unculling only the
        // main renderer can leave digits or player-name glyphs hidden after a HUD transition.
        foreach (var subMesh in subMeshes)
            if (subMesh && subMesh.isActiveAndEnabled && subMesh.canvasRenderer != null)
                subMesh.canvasRenderer.cull = false;
    }

    private string BuildScores(ScoreMatch match)
    {
        bool showLevelResult = Time.unscaledTime < _showUntil;
        var totals = showLevelResult ? _currentTotals : match.GetLiveTotals();
        if (totals.Count == 0) return "";

        _text.Clear();
        foreach (var entry in totals.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal))
        {
            _baseTotals.TryGetValue(entry.Key, out double previous);
            double delta = entry.Value - previous;
            string points = showLevelResult && Time.unscaledTime < _addUntil && delta > 0
                ? $"{previous:0.##} (+{delta:0.##})"
                : $"{entry.Value:0.##}";
            if (_text.Length > 0) _text.Append('\n');
            _text.Append("<color=#").Append(ColorHex(entry.Key)).Append('>');
            _text.Append(Sanitize(ScoreTeamNames.GetName(entry.Key))).Append(": ").Append(points);
            if (match.CurrentLevel != null && match.CurrentLevel.Teams.TryGetValue(entry.Key, out var progress))
            {
                foreach (var player in progress.Players
                    .Where(player => player.Value.HasFinished)
                    .OrderBy(player => player.Value.FinishTime ?? double.MaxValue)
                    .ThenBy(player => player.Key, StringComparer.Ordinal))
                {
                    _text.Append('\n').Append("  ").Append(Sanitize(ScoreTracking.PlayerName(player.Key)));
                }
            }
            _text.Append("</color>");
        }
        return _text.ToString();
    }

    private string BuildDetails(ScoreMatch match)
    {
        var level = match.CurrentLevel ?? match.LastCompletedLevel;
        var totals = match.GetLiveTotals();
        if (totals.Count == 0) return "";
        _text.Clear();
        if (level == null) return BuildScores(match);
        int number = match.CurrentLevelNumber ?? match.History[match.History.Count - 1].LevelNumber;
        _text.Append("Уровень ").Append(number).Append(" · множитель ×").Append(level.Multiplier.ToString("0.##"));
        if (level.IsClosed) _text.Append(" · завершён");
        var scores = level.GetScores();
        foreach (var entry in totals.OrderByDescending(entry => entry.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal))
        {
            _text.Append('\n').Append("<color=#").Append(ColorHex(entry.Key)).Append('>')
                .Append(Sanitize(ScoreTeamNames.GetName(entry.Key))).Append(": ").Append(entry.Value.ToString("0.##"));
            if (scores.TryGetValue(entry.Key, out var score) && level.Teams.TryGetValue(entry.Key, out var team))
            {
                _text.Append(" (+").Append(score.Total.ToString("0.##")).Append(" за уровень)");
                if (team.FirstFinisherId == null)
                    _text.Append("\n  Ожидается первый финиш");
                else
                {
                    double ownSpeed = 1 + Math.Max(0, (level.ParSeconds - team.FirstFinishTime!.Value) / level.ParSeconds) * 0.5;
                    double speed = level.FirstBase > 0 ? score.FirstFinish / (level.FirstBase * level.Multiplier) : ownSpeed;
                    _text.Append("\n  Первый финиш: ").Append(Sanitize(ScoreTracking.PlayerName(team.FirstFinisherId)))
                        .Append(" — ").Append(FormatTime(team.FirstFinishTime!.Value))
                        .Append("\n    База ").Append(level.FirstBase.ToString("0.##")).Append(" × уровень ")
                        .Append(level.Multiplier.ToString("0.##")).Append(" × скорость ").Append(speed.ToString("0.###"))
                        .Append(" = ").Append(score.FirstFinish.ToString("0.##"));
                    if (Math.Abs(speed - ownSpeed) > 0.000001)
                        _text.Append(" (общее время при одновременном финише)");
                    bool pending = !level.IsClosed && team.Players.Values.Any(player => !player.HasFinished);
                    double support = pending ? LevelScoring.Calculate(team, level.Multiplier, level.ParSeconds,
                        level.FirstBase, level.SupportMaximum).Support : score.Support;
                    _text.Append("\n  Бонус команды: ").Append(support.ToString("0.##"));
                    if (pending) _text.Append(" (предварительно)");
                    _text.Append(" · максимум ").Append((level.SupportMaximum * level.Multiplier).ToString("0.##"));
                }
                foreach (var player in team.Players.OrderBy(player => player.Key, StringComparer.Ordinal))
                {
                    if (team.Players.Count > 1 && player.Key == team.FirstFinisherId) continue;
                    _text.Append("\n    ").Append(Sanitize(ScoreTracking.PlayerName(player.Key))).Append(": ");
                    if (player.Value.HasProgress)
                        _text.Append((player.Value.MaxNormalizedHeight * 100).ToString("0.#")).Append("% · ");
                    if (player.Value.FinishTime is double finishTime)
                        _text.Append("финиш за ").Append(FormatTime(finishTime));
                    else
                        _text.Append("В пути");
                    if (!player.Value.IsConnected) _text.Append(" · отключён, вклад 0");
                }
            }
            _text.Append("</color>");
        }
        return _text.ToString();
    }

    private static string FormatTime(double seconds) => $"{(int)(seconds / 60)}:{(int)(seconds % 60):00}";

    private string BuildWinners(ScoreMatch match)
    {
        if (!match.IsFinished || match.Totals.Count == 0) return "";
        _text.Clear();
        foreach (string winner in match.GetWinningTeams())
        {
            if (_text.Length > 0) _text.Append('\n');
            _text.Append("<color=#").Append(ColorHex(winner)).Append(">Победители: ")
                .Append(Sanitize(ScoreTeamNames.GetName(winner))).Append("</color>");
        }
        return _text.ToString();
    }

    private bool EnsureLabels()
    {
        GUIManager gui = GUIManager.instance;
        if (!gui || !gui.hudCanvas || !gui.interactNameText || !gui.interactNameText.font)
            return false;
        if (_gui == gui && _scores && _winners)
            return true;

        DestroyLabels();
        Transform parent = gui.hudCanvasGroup != null ? gui.hudCanvasGroup.transform : gui.hudCanvas.transform;
        _scores = CreateLabel(parent, "PvPEAK Scores", gui.interactNameText, 28f, TextAlignmentOptions.TopLeft,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -80f), new Vector2(760f, 700f));
        _winners = CreateLabel(parent, "PvPEAK Winners", gui.interactNameText, 40f, TextAlignmentOptions.Center,
            new Vector2(0.5f, 0.75f), new Vector2(0.5f, 0.75f), Vector2.zero, new Vector2(1200f, 240f));
        _gui = gui;
        return true;
    }

    private void OnDestroy() => DestroyLabels();

    private void DestroyLabels()
    {
        if (_scores) Destroy(_scores.gameObject);
        if (_winners) Destroy(_winners.gameObject);
        _scores = null;
        _winners = null;
        _scoreSubMeshes.Clear();
        _winnerSubMeshes.Clear();
        _gui = null;
        _scoreText = null;
        _winnerText = null;
        _scoresWereActive = false;
        _winnersWereActive = false;
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, TextMeshProUGUI source,
        float size, TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 sizeDelta)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        var label = obj.AddComponent<TextMeshProUGUI>();
        label.font = source.font;
        label.fontSharedMaterial = source.fontSharedMaterial;
        label.fontStyle = source.fontStyle;
        if (!label.font.HasCharacter('Б', true))
        {
            label.font = ZonePrompts.FontWithCyrillic(source.font);
            label.fontSharedMaterial = label.font.material;
        }
        label.fontSize = size;
        label.alignment = alignment;
        label.color = Color.white;
        label.richText = true;
        label.raycastTarget = false;
        label.overflowMode = TextOverflowModes.Overflow;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = alignment == TextAlignmentOptions.Center ? new Vector2(0.5f, 0.5f) : new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = sizeDelta;
        return label;
    }

    private static string ColorHex(string colorId) =>
        ColorUtility.TryParseHtmlString("#" + colorId, out Color color) ? ColorUtility.ToHtmlStringRGB(color) : "FFFFFF";

    private static string Sanitize(string value) =>
        value.Replace("<", "").Replace(">", "").Replace("\n", " ").Replace("\r", "");
}
