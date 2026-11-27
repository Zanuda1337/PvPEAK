using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace PvPEAK.Model;

// Level rosters outlive TeamTracker's live membership, including disconnects.
internal sealed class LevelProgress
{
    private readonly Dictionary<string, PlayerLevelProgress> _players = new(StringComparer.Ordinal);
    private readonly ReadOnlyDictionary<string, PlayerLevelProgress> _readOnlyPlayers;

    public IReadOnlyDictionary<string, PlayerLevelProgress> Players => _readOnlyPlayers;
    public string? FirstFinisherId { get; private set; }
    public double? FirstFinishTime { get; private set; }
    public bool IsClosed { get; private set; }

    public LevelProgress(IEnumerable<string> playerIds)
    {
        foreach (string playerId in playerIds)
        {
            if (string.IsNullOrWhiteSpace(playerId) || _players.ContainsKey(playerId))
                throw new ArgumentException("Level roster contains an empty or duplicate player ID.", nameof(playerIds));
            _players.Add(playerId, new PlayerLevelProgress());
        }

        if (_players.Count == 0)
            throw new ArgumentException("A level roster must contain at least one player.", nameof(playerIds));
        _readOnlyPlayers = new ReadOnlyDictionary<string, PlayerLevelProgress>(_players);
    }

    public bool SetConnected(string playerId, bool connected)
    {
        if (IsClosed || !_players.TryGetValue(playerId, out var player))
            return false;
        player.IsConnected = connected;
        return true;
    }

    public bool RecordProgress(string playerId, float normalizedHeight, double elapsedSeconds)
    {
        if (IsClosed || !_players.TryGetValue(playerId, out var player) || !player.IsConnected ||
            float.IsNaN(normalizedHeight) || float.IsInfinity(normalizedHeight) ||
            double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
            return false;

        normalizedHeight = Math.Max(0f, Math.Min(1f, normalizedHeight));
        if (!player.HasProgress || normalizedHeight > player.MaxNormalizedHeight)
        {
            player.HasProgress = true;
            player.MaxNormalizedHeight = normalizedHeight;
            player.TimeAtMaxHeight = elapsedSeconds;
        }
        return true;
    }

    public bool RecordFinish(string playerId, double elapsedSeconds)
    {
        if (IsClosed || !_players.TryGetValue(playerId, out var player) || !player.IsConnected ||
            double.IsNaN(elapsedSeconds) || double.IsInfinity(elapsedSeconds) || elapsedSeconds < 0)
            return false;

        if (!player.HasFinished)
        {
            RecordProgress(playerId, 1f, elapsedSeconds);
            player.HasFinished = true;
            player.FinishTime = elapsedSeconds;
            if (FirstFinishTime == null || elapsedSeconds < FirstFinishTime ||
                (elapsedSeconds == FirstFinishTime && string.CompareOrdinal(playerId, FirstFinisherId) < 0))
            {
                FirstFinisherId = playerId;
                FirstFinishTime = elapsedSeconds;
            }
        }
        return true;
    }

    public void Close() => IsClosed = true;
}

internal sealed class PlayerLevelProgress
{
    public bool IsConnected { get; internal set; } = true;
    public bool HasProgress { get; internal set; }
    public float MaxNormalizedHeight { get; internal set; }
    public double TimeAtMaxHeight { get; internal set; }
    public bool HasFinished { get; internal set; }
    public double? FinishTime { get; internal set; }
}
