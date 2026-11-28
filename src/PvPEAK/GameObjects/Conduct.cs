using System;
using System.Collections.Generic;
using ExitGames.Client.Photon;
using Photon.Pun;
using PvPEAK.Model;
using UnityEngine;

namespace PvPEAK.GameObjects;

// The player who performs an action owns their penalties. Photon properties make
// the same status visible to clients observing that player.
internal sealed class Conduct : MonoBehaviour
{
    private const string PropertyName = "PvPEAK.Conduct.v1";
    private const double Duration = 450;
    private const int MaximumStacks = 4;
    private readonly List<double> _expires = new();

    internal static bool HasFinished(Character character)
    {
        var level = Plugin.ScoreTransport?.Match?.CurrentLevel;
        string? id = character && character.photonView ? character.photonView.Owner?.UserId : null;
        if (level == null || string.IsNullOrEmpty(id)) return false;
        foreach (var team in level.Teams.Values)
            if (team.Players.TryGetValue(id, out var player))
                return player.HasFinished;
        return false;
    }

    internal static bool AreOpponents(Character actor, Character target)
    {
        if (!actor || !target || actor == target || !actor.player || !target.player ||
            !actor.player.view || !target.player.view || actor.player.view.Owner == null || target.player.view.Owner == null)
            return false;
        Team actorTeam = Plugin.teamTracker.GetPlayerTeam(actor.player);
        Team targetTeam = Plugin.teamTracker.GetPlayerTeam(target.player);
        return actorTeam != null && targetTeam != null && actorTeam != targetTeam;
    }

    internal void Offence(Character actor, Character target)
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !actor || !actor.IsLocal ||
            !HasFinished(actor) || !AreOpponents(actor, target)) return;
        Expire();
        if (_expires.Count >= MaximumStacks) return;
        _expires.Add(PhotonNetwork.Time + Duration);
        Publish();
    }

    internal void Help(Character actor, Character target)
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !actor || !actor.IsLocal ||
            HasFinished(actor) || !AreOpponents(actor, target)) return;
        Expire();
        if (_expires.Count == 0) return;
        _expires.RemoveAt(0);
        Publish();
    }

    internal void Revived(Character character)
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !character || !character.IsLocal)
            return;

        bool changed = Expire();
        if (_expires.Count > 1)
        {
            // Keep the oldest penalty and its original expiration time.
            _expires.RemoveRange(1, _expires.Count - 1);
            changed = true;
        }
        if (changed) Publish();
    }

    internal float Penalty(Character character)
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !character || !character.photonView) return 0f;
        if (character.IsLocal)
            return Mathf.Min(1f, _expires.Count * 0.33f);
        var owner = character.photonView.Owner;
        if (owner == null || !owner.CustomProperties.TryGetValue(PropertyName, out object value) || value is not double[] expires)
            return 0f;
        int count = 0;
        foreach (double expiry in expires)
            if (expiry > PhotonNetwork.Time) count++;
        return Mathf.Min(1f, count * 0.33f);
    }

    private void Update()
    {
        if (PhotonNetwork.InRoom && Expire()) Publish();
    }

    private bool Expire() => _expires.RemoveAll(expiry => expiry <= PhotonNetwork.Time) != 0;

    private void Publish()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.LocalPlayer != null)
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { [PropertyName] = _expires.ToArray() });
    }

    internal void ResetState()
    {
        _expires.Clear();
        Publish();
    }
}
