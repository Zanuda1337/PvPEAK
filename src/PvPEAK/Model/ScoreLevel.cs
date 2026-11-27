using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace PvPEAK.Model;

// Pure level state; all elapsed times must come from the same authoritative clock.
internal sealed class ScoreLevel
{
    private readonly Dictionary<string, LevelProgress> _teams = new(StringComparer.Ordinal);
    private readonly ReadOnlyDictionary<string, LevelProgress> _readOnlyTeams;
    private readonly double _multiplier;
    private readonly double _parSeconds;
    private readonly double _firstBase;
    private readonly double _supportMaximum;
    private readonly double _tieWindow;

    public IReadOnlyDictionary<string, LevelProgress> Teams => _readOnlyTeams;
    public bool IsClosed { get; private set; }
    internal double Multiplier => _multiplier;
    internal double ParSeconds => _parSeconds;
    internal double FirstBase => _firstBase;
    internal double SupportMaximum => _supportMaximum;
    internal double TieWindow => _tieWindow;

    public ScoreLevel(IDictionary<string, IEnumerable<string>> rosters, double multiplier,
        double parSeconds, double firstBase, double supportMaximum, double tieWindow)
    {
        if (rosters == null || rosters.Count == 0)
            throw new ArgumentException("A level must contain at least one team.", nameof(rosters));
        if (double.IsNaN(tieWindow) || double.IsInfinity(tieWindow) || tieWindow < 0)
            throw new ArgumentOutOfRangeException(nameof(tieWindow));

        var allPlayers = new HashSet<string>(StringComparer.Ordinal);
        foreach (var roster in rosters)
        {
            if (string.IsNullOrWhiteSpace(roster.Key))
                throw new ArgumentException("A team ID cannot be empty.", nameof(rosters));
            var team = new LevelProgress(roster.Value);
            foreach (string player in team.Players.Keys)
                if (!allPlayers.Add(player))
                    throw new ArgumentException("A player cannot belong to multiple teams on one level.", nameof(rosters));
            _teams.Add(roster.Key, team);
        }

        // Validate scoring settings before accepting the level.
        LevelScoring.Calculate(_teams.Values.First(), multiplier, parSeconds, firstBase, supportMaximum);
        _multiplier = multiplier;
        _parSeconds = parSeconds;
        _firstBase = firstBase;
        _supportMaximum = supportMaximum;
        _tieWindow = tieWindow;
        _readOnlyTeams = new ReadOnlyDictionary<string, LevelProgress>(_teams);
    }

    public bool SetConnected(string playerId, bool connected) =>
        !IsClosed && FindPlayerTeam(playerId)?.SetConnected(playerId, connected) == true;

    public bool RecordProgress(string playerId, float height, double elapsedSeconds) =>
        !IsClosed && FindPlayerTeam(playerId)?.RecordProgress(playerId, height, elapsedSeconds) == true;

    public bool RecordFinish(string playerId, double elapsedSeconds) =>
        !IsClosed && FindPlayerTeam(playerId)?.RecordFinish(playerId, elapsedSeconds) == true;

    public IReadOnlyDictionary<string, LevelScore> GetScores()
    {
        var scores = new Dictionary<string, LevelScore>(StringComparer.Ordinal);
        // Anchor each tie group to its earliest finisher, avoiding chained ties.
        var ordered = _teams.Where(entry => entry.Value.FirstFinishTime.HasValue)
            .OrderBy(entry => entry.Value.FirstFinishTime!.Value).ThenBy(entry => entry.Key, StringComparer.Ordinal);
        double groupTime = double.NegativeInfinity;
        foreach (var entry in ordered)
        {
            double finishTime = entry.Value.FirstFinishTime!.Value;
            if (finishTime - groupTime > _tieWindow)
                groupTime = finishTime;

            var score = LevelScoring.Calculate(entry.Value, _multiplier, _parSeconds, _firstBase, _supportMaximum, groupTime);
            bool allReached = entry.Value.Players.Values.All(player => player.HasFinished);
            scores.Add(entry.Key, IsClosed || allReached ? score : new LevelScore(score.FirstFinish, 0));
        }

        foreach (var entry in _teams)
            if (!scores.ContainsKey(entry.Key))
                scores.Add(entry.Key, new LevelScore(0, 0));
        return new ReadOnlyDictionary<string, LevelScore>(scores);
    }

    public void Close()
    {
        if (IsClosed) return;
        IsClosed = true;
        foreach (var team in _teams.Values)
            team.Close();
    }

    private LevelProgress? FindPlayerTeam(string playerId) =>
        _teams.Values.FirstOrDefault(team => team.Players.ContainsKey(playerId));
}
