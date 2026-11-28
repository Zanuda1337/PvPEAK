using ExitGames.Client.Photon;
using Photon.Pun;
using Photon.Realtime;
using PvPEAK.Model;
using UnityEngine;

namespace PvPEAK.GameObjects;

// The current master publishes the room's permission; each scout toggles flight locally.
internal sealed class FlyPermissionSync : MonoBehaviourPunCallbacks
{
    internal const string PropertyName = "PvPEAK.FlyAllowed.v1";
    private float _nextCheck;

    internal static bool IsAllowed()
    {
        var room = PhotonNetwork.CurrentRoom;
        bool? roomSetting = room != null && room.CustomProperties.TryGetValue(PropertyName, out object value) && value is bool allowed
            ? allowed : null;
        return FlyPermission.IsAllowed(Plugin.ItsPvPEAK, PhotonNetwork.InRoom, PhotonNetwork.IsMasterClient,
            Plugin.ConfigurationHandler.FlyEnabled.Value, roomSetting);
    }

    private void Update()
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || Time.unscaledTime < _nextCheck)
            return;
        _nextCheck = Time.unscaledTime + 1f;

        bool allowed = Plugin.ConfigurationHandler.FlyEnabled.Value;
        var room = PhotonNetwork.CurrentRoom;
        if (room != null && (!room.CustomProperties.TryGetValue(PropertyName, out object current) ||
            current is not bool existing || existing != allowed))
            room.SetCustomProperties(new Hashtable { [PropertyName] = allowed });
    }

    public override void OnJoinedRoom() => _nextCheck = 0;
    public override void OnLeftRoom() => _nextCheck = 0;
    public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient) => _nextCheck = 0;
}
