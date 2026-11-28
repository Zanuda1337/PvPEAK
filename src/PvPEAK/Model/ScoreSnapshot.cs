using System;
using System.Collections.Generic;
using System.Linq;

namespace PvPEAK.Model;

// DTOs deliberately contain no Unity objects or Photon player references.
internal sealed class ScoreSnapshot
{
    public int Version { get; set; } = 1;
    public bool IsFinished { get; set; }
    public List<CompletedLevelSnapshot> History { get; set; } = new();
    public ActiveLevelSnapshot? Active { get; set; }
    public ActiveLevelSnapshot? LastCompleted { get; set; }

    public static ScoreSnapshot Capture(ScoreMatch match)
    {
        var snapshot = new ScoreSnapshot { IsFinished = match.IsFinished };
        foreach (var level in match.History)
        {
            var completed = new CompletedLevelSnapshot { Number = level.LevelNumber };
            foreach (var entry in level.Teams)
                completed.Teams.Add(entry.Key, new TeamScoreSnapshot { First = entry.Value.FirstFinish, Support = entry.Value.Support });
            snapshot.History.Add(completed);
        }

        if (match.CurrentLevel is { } current && match.CurrentLevelNumber is int number)
            snapshot.Active = CaptureLevel(current, number, match.CurrentStartTime!.Value,
                match.CurrentTargetSegment, match.CurrentStartHeight, match.CurrentEndHeight);
        if (match.LastCompletedLevel is { } last && match.History.Count > 0)
            snapshot.LastCompleted = CaptureLevel(last, match.History[match.History.Count - 1].LevelNumber, 0, null, 0, 0);
        return snapshot;
    }

    private static ActiveLevelSnapshot CaptureLevel(ScoreLevel level, int number, double startTime,
        int? targetSegment, float startHeight, float endHeight)
    {
        var result = new ActiveLevelSnapshot
        {
            Number = number, StartTime = startTime, Multiplier = level.Multiplier, ParSeconds = level.ParSeconds,
            FirstBase = level.FirstBase, SupportMaximum = level.SupportMaximum, TieWindow = level.TieWindow,
            TargetSegment = targetSegment, StartHeight = startHeight, EndHeight = endHeight
        };
        foreach (var team in level.Teams)
        {
            var players = new Dictionary<string, PlayerScoreSnapshot>(StringComparer.Ordinal);
            foreach (var entry in team.Value.Players)
            {
                var player = entry.Value;
                players.Add(entry.Key, new PlayerScoreSnapshot
                {
                    Connected = player.IsConnected, HasProgress = player.HasProgress,
                    Height = player.MaxNormalizedHeight, HeightTime = player.TimeAtMaxHeight,
                    FinishTime = player.FinishTime
                });
            }
            result.Teams.Add(team.Key, players);
        }
        return result;
    }

    public ScoreMatch Restore()
    {
        if (Version != 1 || History == null)
            throw new ArgumentException("Unsupported or invalid score snapshot.");
        var match = new ScoreMatch();
        foreach (var level in History)
        {
            var scores = level.Teams.ToDictionary(entry => entry.Key,
                entry => new LevelScore(entry.Value.First, entry.Value.Support), StringComparer.Ordinal);
            match.RestoreCompletedLevel(level.Number, scores);
        }

        if (LastCompleted is { } last)
        {
            if (match.History.Count == 0 || match.History[match.History.Count - 1].LevelNumber != last.Number)
                throw new ArgumentException("Invalid completed level details.");
            var details = new ScoreMatch();
            RestoreLevel(details, last);
            details.CurrentLevel!.Close();
            match.LastCompletedLevel = details.CurrentLevel;
        }
        if (Active is { } active)
            RestoreLevel(match, active);
        if (IsFinished)
        {
            if (match.CurrentLevel != null) throw new ArgumentException("Finished score snapshot has an active level.");
            match.Finish();
        }
        return match;
    }
    private static void RestoreLevel(ScoreMatch match, ActiveLevelSnapshot active)
    {
        var rosters = active.Teams.ToDictionary(entry => entry.Key,
            entry => (IEnumerable<string>)entry.Value.Keys, StringComparer.Ordinal);
        match.StartLevel(active.Number, rosters, active.Multiplier, active.ParSeconds,
            active.FirstBase, active.SupportMaximum, active.TieWindow, active.StartTime,
            active.TargetSegment, active.StartHeight, active.EndHeight);
        foreach (var team in active.Teams.Values)
        foreach (var entry in team)
        {
            var player = entry.Value;
            if (player.HasProgress && !match.CurrentLevel!.RecordProgress(entry.Key, player.Height, player.HeightTime))
                throw new ArgumentException("Invalid player progress in score snapshot.");
            if (player.FinishTime.HasValue && !match.CurrentLevel!.RecordFinish(entry.Key, player.FinishTime.Value))
                throw new ArgumentException("Invalid finish in score snapshot.");
            match.CurrentLevel!.SetConnected(entry.Key, player.Connected);
        }
    }

}

internal sealed class CompletedLevelSnapshot
{
    public int Number { get; set; }
    public Dictionary<string, TeamScoreSnapshot> Teams { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class TeamScoreSnapshot
{
    public double First { get; set; }
    public double Support { get; set; }
}

internal sealed class ActiveLevelSnapshot
{
    public int Number { get; set; }
    public double StartTime { get; set; }
    public int? TargetSegment { get; set; }
    public float StartHeight { get; set; }
    public float EndHeight { get; set; }
    public double Multiplier { get; set; }
    public double ParSeconds { get; set; }
    public double FirstBase { get; set; }
    public double SupportMaximum { get; set; }
    public double TieWindow { get; set; }
    public Dictionary<string, Dictionary<string, PlayerScoreSnapshot>> Teams { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class PlayerScoreSnapshot
{
    public bool Connected { get; set; }
    public bool HasProgress { get; set; }
    public float Height { get; set; }
    public double HeightTime { get; set; }
    public double? FinishTime { get; set; }
}
