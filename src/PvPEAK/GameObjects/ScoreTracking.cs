using System;
using System.Collections.Generic;
using System.Linq;
using Photon.Pun;
using PvPEAK.Model;
using UnityEngine;
using Zorro.Core;

namespace PvPEAK.GameObjects;

internal sealed class ScoreTracking : MonoBehaviour
{
    private readonly HashSet<string> _announcedFinishers = new(StringComparer.Ordinal);
    private int _announcedLevel = int.MinValue;
    private double _nextPublish;

    internal void CampfireLit(Campfire fire, bool updateSegment)
    {
        if (!updateSegment || !Plugin.ItsPvPEAK || !PhotonNetwork.IsMasterClient || !PhotonNetwork.InRoom || !fire)
            return;
        var transport = Plugin.ScoreTransport;
        if (transport == null) return;
        var match = transport.Match ?? new ScoreMatch();
        int segment = (int)fire.advanceToSegment;

        if (match.CurrentLevel != null)
        {
            if (match.CurrentTargetSegment != segment) return;
            if (PhotonNetwork.Time - match.CurrentStartTime!.Value < ScoreMatch.LevelLimitSeconds)
                Sample(match, fire);
            match.CloseLevel();
            LogLastLevel(match);
            transport.Publish(match);
        }

        if (match.History.Count > 0 && segment <= match.History[match.History.Count - 1].LevelNumber)
            return;

        var next = Plugin.CampfireList.Where(c => c && (int)c.advanceToSegment > segment)
            .OrderBy(c => (int)c.advanceToSegment).FirstOrDefault();
        var mountain = Singleton<MountainProgressHandler>.Instance;
        var peakPoint = mountain && mountain.progressPoints != null && mountain.progressPoints.Length > 0
            ? mountain.progressPoints[mountain.progressPoints.Length - 1].transform : null;
        if (!next && !peakPoint)
        {
            Plugin.Logger.LogWarning("Scoring: cannot locate the next campfire or the peak.");
            return;
        }

        var rosters = new Dictionary<string, IEnumerable<string>>(StringComparer.Ordinal);
        foreach (var entry in Plugin.teamTracker.teams)
        {
            var ids = entry.Value.players.Where(IsConnected).ToArray();
            if (ids.Length > 0)
                rosters[ColorUtility.ToHtmlStringRGBA(entry.Key)] = ids;
        }
        if (rosters.Count == 0)
        {
            Plugin.Logger.LogWarning("Scoring: cannot start level because no teams are available.");
            return;
        }

        var config = Plugin.ConfigurationHandler;
        int levelIndex = match.History.Count;
        double multiplier = config.GetLevelValue(config.LevelMultipliers, levelIndex, next ? 1f : 3f, last: !next);
        double parSeconds = config.GetLevelValue(config.LevelParSeconds, levelIndex, config.DefaultParSeconds.Value);
        try
        {
            match.StartLevel(segment, rosters, multiplier, parSeconds,
                config.FirstFinishBase.Value, config.SupportMaximum.Value, config.SimultaneousFinishSeconds.Value,
                PhotonNetwork.Time, next ? (int)next.advanceToSegment : -1, fire.transform.position.y,
                next ? next.transform.position.y : peakPoint!.position.y);
            transport.Publish(match);
        }
        catch (ArgumentException error)
        {
            Plugin.Logger.LogWarning($"Scoring: level was not started: {error.Message}");
        }
    }

    private void FixedUpdate()
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;
        var transport = Plugin.ScoreTransport;
        if (transport?.Match == null && Plugin.IsAfterAwake && Plugin.teamTracker.Count > 0)
        {
            // The beach fire may start lit and therefore never send Light_Rpc.
            var beach = Plugin.CampfireList.FirstOrDefault(c => c && c.transform.parent &&
                c.transform.parent.name.IndexOf("wings", StringComparison.OrdinalIgnoreCase) >= 0);
            if (beach && Plugin.CampfireList.Any(c => c && (int)c.advanceToSegment > (int)beach.advanceToSegment))
                CampfireLit(beach, true);
        }
        var match = transport?.Match;
        if (match == null)
        {
            _announcedFinishers.Clear();
            _announcedLevel = int.MinValue;
            return;
        }
        if (match.CurrentLevel == null || match.CurrentTargetSegment == null) return;
        var target = match.CurrentTargetSegment == -1 ? null :
            Plugin.CampfireList.FirstOrDefault(c => c && (int)c.advanceToSegment == match.CurrentTargetSegment);
        if (match.CurrentTargetSegment != -1 && !target) return;

        double elapsed = Math.Max(0, PhotonNetwork.Time - match.CurrentStartTime!.Value);
        bool closed = match.CloseIfExpired(elapsed);
        if (!closed) Sample(match, target);
        bool somebodyArrived = !closed && AnnounceNewFinishers(match);
        if (closed || somebodyArrived || PhotonNetwork.Time >= _nextPublish)
        {
            if (closed) LogLastLevel(match);
            transport!.Publish(match);
            _nextPublish = PhotonNetwork.Time + 0.5;
        }
    }

    private bool AnnounceNewFinishers(ScoreMatch match)
    {
        int levelNumber = match.CurrentLevelNumber ?? int.MinValue;
        if (levelNumber != _announcedLevel)
        {
            _announcedFinishers.Clear();
            _announcedLevel = levelNumber;
        }
        if (match.CurrentLevel == null) return false;

        bool added = false;
        foreach (var team in match.CurrentLevel.Teams.Values)
        foreach (var player in team.Players)
        {
            if (!player.Value.HasFinished || !_announcedFinishers.Add(player.Key))
                continue;
            added = true;
            Plugin.Logger.LogInfo($"Scoring: {PlayerName(player.Key)} reached the campfire.");
        }
        return added;
    }

    internal static string PlayerName(string userId)
    {
        if (Plugin.player_mapping.TryGetValue(userId, out Player player) && player && player.character &&
            !string.IsNullOrWhiteSpace(player.character.characterName))
            return player.character.characterName;
        var room = PhotonNetwork.CurrentRoom;
        if (room != null)
        {
            foreach (var participant in room.Players.Values)
                if (participant.UserId == userId && !string.IsNullOrWhiteSpace(participant.NickName))
                    return participant.NickName;
        }
        return "Игрок";
    }

    private static void Sample(ScoreMatch match, Campfire? target)
    {
        var level = match.CurrentLevel!;
        double elapsed = Math.Max(0, Math.Min(ScoreMatch.LevelLimitSeconds, PhotonNetwork.Time - match.CurrentStartTime!.Value));
        float height = match.CurrentEndHeight - match.CurrentStartHeight;
        var characters = PlayerHandler.GetAllPlayerCharacters();
        foreach (var team in level.Teams.Values)
        foreach (var entry in team.Players)
        {
            bool connected = IsConnected(entry.Key);
            level.SetConnected(entry.Key, connected);
            if (!connected) continue;
            var character = characters.FirstOrDefault(c => c && c.photonView && c.photonView.Owner != null && c.photonView.Owner.UserId == entry.Key);
            if (!character || character.data == null) continue;
            if (height > 0.01f)
                level.RecordProgress(entry.Key, (character.Center.y - match.CurrentStartHeight) / height, elapsed);
            var mountain = Singleton<MountainProgressHandler>.Instance;
            bool reached = target
                ? Vector3.Distance(character.Center, target.transform.position) <= target.moraleBoostRadius
                : mountain && mountain.IsAtPeak(character.Center);
            if (!character.data.dead && reached && !entry.Value.HasFinished && level.RecordFinish(entry.Key, elapsed))
                Plugin.AutoCampfire?.RecordFinish(match, entry.Key);
        }
    }

    private static bool IsConnected(string playerId) => PhotonNetwork.CurrentRoom != null &&
        PhotonNetwork.CurrentRoom.Players.Values.Any(player => player.UserId == playerId && !player.IsInactive);

    internal void FinishGame()
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient) return;
        var transport = Plugin.ScoreTransport;
        var match = transport?.Match;
        if (match == null || match.IsFinished) return;
        if (match.CurrentLevel != null)
        {
            if (match.CurrentTargetSegment == -1 && PhotonNetwork.Time - match.CurrentStartTime!.Value < ScoreMatch.LevelLimitSeconds)
                Sample(match, null);
            match.CloseLevel();
            LogLastLevel(match);
        }
        match.Finish();
        foreach (string winner in match.GetWinningTeams())
            Plugin.Logger.LogInfo($"Scoring: winner team #{winner}, total={match.Totals[winner]:F2}");
        transport!.Publish(match);
    }

    private static void LogLastLevel(ScoreMatch match)
    {
        var level = match.History[match.History.Count - 1];
        foreach (var entry in level.Teams)
            Plugin.Logger.LogInfo($"Scoring: level {level.LevelNumber}, team #{entry.Key}: first={entry.Value.FirstFinish:F2}, support={entry.Value.Support:F2}, total={entry.Value.Total:F2}");
    }
}
