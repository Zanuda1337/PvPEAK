using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PvPEAK.Model;

internal sealed class ScoreMatch
{
    public const double LevelLimitSeconds = 30 * 60;

    private readonly List<CompletedLevelScore> _history = new();
    private readonly ReadOnlyCollection<CompletedLevelScore> _readOnlyHistory;
    private readonly Dictionary<string, double> _totals = new(StringComparer.Ordinal);
    private readonly ReadOnlyDictionary<string, double> _readOnlyTotals;

    public ScoreLevel? CurrentLevel { get; private set; }
    public ScoreLevel? LastCompletedLevel { get; internal set; }
    public int? CurrentLevelNumber { get; private set; }
    public bool IsFinished { get; private set; }
    public double? CurrentStartTime { get; private set; }
    public int? CurrentTargetSegment { get; private set; }
    public float CurrentStartHeight { get; private set; }
    public float CurrentEndHeight { get; private set; }
    public IReadOnlyList<CompletedLevelScore> History => _readOnlyHistory;
    public IReadOnlyDictionary<string, double> Totals => _readOnlyTotals;

    public ScoreMatch()
    {
        _readOnlyHistory = _history.AsReadOnly();
        _readOnlyTotals = new ReadOnlyDictionary<string, double>(_totals);
    }

    public void StartLevel(int levelNumber, IDictionary<string, IEnumerable<string>> rosters,
        double multiplier, double parSeconds, double firstBase, double supportMaximum, double tieWindow, double startTime = 0,
        int? targetSegment = null, float startHeight = 0, float endHeight = 0)
    {
        if (IsFinished || CurrentLevel != null)
            throw new InvalidOperationException("Close the current level before starting another.");
        if (levelNumber < 0 || (_history.Count > 0 && levelNumber <= _history[_history.Count - 1].LevelNumber))
            throw new ArgumentOutOfRangeException(nameof(levelNumber), "Level numbers must increase.");
        if (double.IsNaN(startTime) || double.IsInfinity(startTime) || startTime < 0)
            throw new ArgumentOutOfRangeException(nameof(startTime));
        if (float.IsNaN(startHeight) || float.IsInfinity(startHeight) || float.IsNaN(endHeight) || float.IsInfinity(endHeight))
            throw new ArgumentOutOfRangeException(nameof(startHeight));

        CurrentLevel = new ScoreLevel(rosters, multiplier, parSeconds, firstBase, supportMaximum, tieWindow);
        CurrentLevelNumber = levelNumber;
        CurrentStartTime = startTime;
        CurrentTargetSegment = targetSegment;
        CurrentStartHeight = startHeight;
        CurrentEndHeight = endHeight;
    }

    public bool CloseIfExpired(double elapsedSeconds)
    {
        if (double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
            throw new ArgumentOutOfRangeException(nameof(elapsedSeconds));
        return elapsedSeconds >= LevelLimitSeconds && CloseLevel();
    }

    // The game may deliver both a timeout and a campfire event for the same level.
    public bool CloseLevel()
    {
        if (CurrentLevel == null || CurrentLevelNumber == null)
            return false;

        CurrentLevel.Close();
        LastCompletedLevel = CurrentLevel;
        var scores = new Dictionary<string, LevelScore>(CurrentLevel.GetScores(), StringComparer.Ordinal);
        foreach (var score in scores)
        {
            _totals.TryGetValue(score.Key, out double total);
            _totals[score.Key] = total + score.Value.Total;
        }
        _history.Add(new CompletedLevelScore(CurrentLevelNumber.Value, scores));
        CurrentLevel = null;
        CurrentLevelNumber = null;
        CurrentStartTime = null;
        CurrentTargetSegment = null;
        return true;
    }

    public void Finish()
    {
        if (IsFinished) return;
        CloseLevel();
        IsFinished = true;
    }

    // Include the current level for a live scoreboard without finalizing it.
    public IReadOnlyDictionary<string, double> GetLiveTotals()
    {
        var totals = new Dictionary<string, double>(_totals, StringComparer.Ordinal);
        if (CurrentLevel != null)
        {
            foreach (var score in CurrentLevel.GetScores())
            {
                totals.TryGetValue(score.Key, out double previous);
                totals[score.Key] = previous + score.Value.Total;
            }
        }
        return new ReadOnlyDictionary<string, double>(totals);
    }

    // Equality is exact in the model; any display rounding must be agreed separately.
    public IReadOnlyList<string> GetWinningTeams()
    {
        if (_totals.Count == 0) return Array.Empty<string>();
        double highest = _totals.Values.Max();
        return _totals.Where(entry => entry.Value == highest)
            .Select(entry => entry.Key).OrderBy(id => id, StringComparer.Ordinal).ToArray();
    }

    internal void RestoreCompletedLevel(int number, IDictionary<string, LevelScore> scores)
    {
        if (CurrentLevel != null || number < 0 || (_history.Count > 0 && number <= _history[_history.Count - 1].LevelNumber))
            throw new ArgumentException("Invalid completed level number.", nameof(number));
        foreach (var score in scores)
        {
            if (string.IsNullOrWhiteSpace(score.Key) || double.IsNaN(score.Value.Total) ||
                double.IsInfinity(score.Value.Total) || score.Value.FirstFinish < 0 || score.Value.Support < 0)
                throw new ArgumentException("Invalid completed level score.", nameof(scores));
            _totals.TryGetValue(score.Key, out double total);
            _totals[score.Key] = total + score.Value.Total;
        }
        _history.Add(new CompletedLevelScore(number, scores));
    }
}

internal sealed class CompletedLevelScore
{
    public int LevelNumber { get; }
    public IReadOnlyDictionary<string, LevelScore> Teams { get; }

    internal CompletedLevelScore(int levelNumber, IDictionary<string, LevelScore> teams)
    {
        LevelNumber = levelNumber;
        Teams = new ReadOnlyDictionary<string, LevelScore>(new Dictionary<string, LevelScore>(teams, StringComparer.Ordinal));
    }
}
