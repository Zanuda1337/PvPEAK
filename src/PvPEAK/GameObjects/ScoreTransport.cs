using System;
using ExitGames.Client.Photon;
using Newtonsoft.Json;
using Photon.Pun;
using Photon.Realtime;
using PvPEAK.Model;
using UnityEngine;

namespace PvPEAK.GameObjects;

// Room properties retain the last published snapshot for late joins and host migration.
internal sealed class ScoreTransport : MonoBehaviourPunCallbacks, IOnEventCallback
{
    private const string PropertyName = "PvPEAK.Score.v1";
    private const byte ScoreEventCode = 173;
    private const int MaximumSnapshotCharacters = 60000;
    private static readonly JsonSerializerSettings JsonSettings = new()
    {
        TypeNameHandling = TypeNameHandling.None,
        MaxDepth = 32
    };

    internal ScoreMatch? Match { get; private set; }
    internal event Action? Changed;

    // Only the master can publish; callers retain ownership of the local match.
    internal bool Publish(ScoreMatch match)
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient)
            return false;
        string json = JsonConvert.SerializeObject(ScoreSnapshot.Capture(match), JsonSettings);
        if (json.Length > MaximumSnapshotCharacters)
        {
            Plugin.Logger.LogError("Score snapshot exceeds the room property size limit.");
            return false;
        }
        if (!PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { [PropertyName] = json }))
            return false;
        // Room properties can arrive late. The event delivers the same snapshot as soon as someone scores.
        PhotonNetwork.RaiseEvent(ScoreEventCode, json, new RaiseEventOptions { Receivers = ReceiverGroup.Others }, SendOptions.SendReliable);
        Match = match;
        Changed?.Invoke();
        return true;
    }

    internal void ClearLocal() => Match = null;

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (!PhotonNetwork.IsMasterClient && propertiesThatChanged.ContainsKey(PropertyName))
            Read(propertiesThatChanged[PropertyName]);
    }

    public void OnEvent(EventData photonEvent)
    {
        if (!PhotonNetwork.IsMasterClient && photonEvent.Code == ScoreEventCode)
            Read(photonEvent.CustomData);
    }

    public override void OnJoinedRoom() => ReadCurrentRoom();

    public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient)
    {
        // A new master resumes from the last room-confirmed snapshot.
        if (PhotonNetwork.IsMasterClient)
            ReadCurrentRoom();
    }

    public override void OnLeftRoom() => ClearLocal();

    private void ReadCurrentRoom()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(PropertyName, out object value))
            Read(value);
    }

    private void Read(object? value)
    {
        if (value is not string json || json.Length > MaximumSnapshotCharacters)
            return;
        try
        {
            var snapshot = JsonConvert.DeserializeObject<ScoreSnapshot>(json, JsonSettings);
            if (snapshot == null) return;
            Match = snapshot.Restore();
            Changed?.Invoke();
        }
        catch (Exception error) when (error is JsonException || error is ArgumentException ||
            error is InvalidOperationException || error is NullReferenceException)
        {
            Plugin.Logger.LogWarning($"Ignoring invalid score snapshot: {error.Message}");
        }
    }
}
