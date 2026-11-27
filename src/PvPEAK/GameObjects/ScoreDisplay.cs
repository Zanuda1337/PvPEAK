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
    private bool _visible = true;
    private TextMeshProUGUI? _scores;
    private TextMeshProUGUI? _winners;
    private string _scoreText = "";
    private string _winnerText = "";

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
        if (keyboard != null && key > Key.None && key <= Key.MediaForward && keyboard[key].wasPressedThisFrame)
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

    private void LateUpdate()
    {
        if (!EnsureLabels())
            return;

        var match = Plugin.ScoreTransport?.Match;
        bool showScores = Plugin.ItsPvPEAK && _visible && match != null;
        string scores = showScores ? BuildScores(match!) : "";
        string winners = Plugin.ItsPvPEAK && match != null ? BuildWinners(match) : "";
        Apply(_scores!, scores, ref _scoreText);
        Apply(_winners!, winners, ref _winnerText);
    }

    // Keep the labels active. Deactivating a TextMeshPro object clears its renderer,
    // and the next activation leaves it culled, so the scoreboard never comes back.
    private static void Apply(TextMeshProUGUI label, string value, ref string cache)
    {
        if (!label.gameObject.activeSelf)
            label.gameObject.SetActive(true);
        if (cache != value)
        {
            label.text = value;
            cache = value;
            label.ForceMeshUpdate(true);
        }
        if (label.canvasRenderer != null)
            label.canvasRenderer.cull = false;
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
        if (_scores && _winners)
            return true;

        GUIManager gui = GUIManager.instance;
        if (!gui || !gui.interactNameText || gui.interactNameText.font == null || !gui.hudCanvas)
            return false;

        Transform parent = gui.hudCanvasGroup != null ? gui.hudCanvasGroup.transform : gui.hudCanvas.transform;
        TMP_FontAsset font = gui.interactNameText.font.HasCharacter('Б', true)
            ? gui.interactNameText.font
            : FontWithCyrillic(gui.interactNameText.font);
        Material shadow = ShadowMaterial(font);
        _scores = CreateLabel(parent, "PvPEAK Scores", font, shadow, 28f, TextAlignmentOptions.TopLeft,
            new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -80f), new Vector2(760f, 700f));
        _winners = CreateLabel(parent, "PvPEAK Winners", font, shadow, 40f, TextAlignmentOptions.Center,
            new Vector2(0.5f, 0.75f), new Vector2(0.5f, 0.75f), Vector2.zero, new Vector2(1200f, 240f));
        return true;
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, TMP_FontAsset font, Material shadow,
        float size, TextAlignmentOptions alignment, Vector2 anchorMin, Vector2 anchorMax, Vector2 position, Vector2 sizeDelta)
    {
        var obj = new GameObject(name);
        obj.transform.SetParent(parent, false);
        var label = obj.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontMaterial = shadow;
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

    private static Material ShadowMaterial(TMP_FontAsset font)
    {
        string shadowName = font.name + " Shadow";
        Material[] materials = Resources.FindObjectsOfTypeAll<Material>();
        foreach (Material material in materials)
        {
            if (material && material.name == shadowName)
                return material;
        }

        var copy = new Material(font.material) { name = shadowName };
        copy.EnableKeyword("UNDERLAY_ON");
        if (copy.HasProperty("_UnderlayColor"))
        {
            copy.SetColor("_UnderlayColor", new Color(0f, 0f, 0f, 0.9f));
            copy.SetFloat("_UnderlayOffsetX", 0.55f);
            copy.SetFloat("_UnderlayOffsetY", -0.55f);
            copy.SetFloat("_UnderlayDilate", 0.2f);
            copy.SetFloat("_UnderlaySoftness", 0.08f);
        }
        return copy;
    }

    private static TMP_FontAsset FontWithCyrillic(TMP_FontAsset fallback)
    {
        TMP_FontAsset? pangolin = null;
        foreach (TMP_FontAsset font in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
        {
            if (!font || !font.HasCharacter('Б', true))
                continue;
            if (font.name.Contains("Pangolin"))
                pangolin = font;
            else if (pangolin == null)
                pangolin = font;
        }
        return pangolin != null ? pangolin : fallback;
    }

    private static string ColorHex(string colorId) =>
        ColorUtility.TryParseHtmlString("#" + colorId, out Color color) ? ColorUtility.ToHtmlStringRGB(color) : "FFFFFF";

    private static string Sanitize(string value) =>
        value.Replace("<", "").Replace(">", "").Replace("\n", " ").Replace("\r", "");
}
