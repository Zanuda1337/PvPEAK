using System;
using System.Collections.Generic;
using System.Linq;
using ExitGames.Client.Photon;
using Newtonsoft.Json;
using Photon.Pun;
using PhotonPlayer = Photon.Realtime.Player;
using TMPro;
using UnityEngine;

namespace PvPEAK.GameObjects;

// The master records arrivals and owns the deadline. Room properties retain both
// across late joins and a master switch; clients only render the shared deadline.
internal sealed class AutoCampfire : MonoBehaviourPunCallbacks
{
    private const string PropertyName = "PvPEAK.AutoCampfire.v1";
    private const double CountdownSeconds = 30;
    private State? _state;
    private TextMeshProUGUI? _label;
    private float _nextCheck;
    private bool _igniting;
    private bool _dirty;
    private readonly HashSet<string> _knownDead = new(StringComparer.Ordinal);
    private int _lastAlive = -1;
    private int _lastWaiting = -1;
    private int _lastUnknown = -1;

    private sealed class State
    {
        public int Target { get; set; }
        public double LevelStart { get; set; }
        public double Deadline { get; set; }
        public List<string> Finished { get; set; } = new();
        public List<string> Dead { get; set; } = new();
    }

    private void Update()
    {
        if (Plugin.ItsPvPEAK && PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient && Time.unscaledTime >= _nextCheck)
        {
            _nextCheck = Time.unscaledTime + 0.25f;
            if (_dirty) Publish();
            UpdateMaster();
        }
        UpdateLabel();
    }

    private void UpdateMaster()
    {
        var match = Plugin.ScoreTransport?.Match;
        if (match == null || !Plugin.IsAfterAwake || PlayerHandler.Instance == null)
            return;
        if (match.IsFinished)
        {
            Clear();
            return;
        }

        if (match.CurrentLevel != null && match.CurrentTargetSegment.HasValue && match.CurrentStartTime.HasValue)
        {
            int target = match.CurrentTargetSegment.Value;
            if (target < 0)
            {
                Clear();
                return;
            }
            if (_state == null || _state.Target != target || _state.LevelStart != match.CurrentStartTime.Value)
            {
                Campfire next = Plugin.CampfireList.FirstOrDefault(c => c && (int)c.advanceToSegment == target);
                if (next && (next.state != Campfire.FireState.Off || next.Lit))
                {
                    Clear();
                    return;
                }
                _state = new State { Target = target, LevelStart = match.CurrentStartTime.Value };
                _state.Dead.AddRange(_knownDead);
                _igniting = false;
                _lastAlive = _lastWaiting = _lastUnknown = -1;
                Publish();
            }
        }
        if (_state == null || _igniting) return;

        Campfire fire = Plugin.CampfireList.FirstOrDefault(c => c && (int)c.advanceToSegment == _state.Target);
        if (!fire) return;
        if (fire.state != Campfire.FireState.Off || fire.Lit)
        {
            Clear();
            return;
        }

        bool changed = false;
        if (match.CurrentLevel != null && match.CurrentTargetSegment == _state.Target &&
            match.CurrentStartTime == _state.LevelStart)
        {
            foreach (var team in match.CurrentLevel.Teams.Values)
            foreach (var entry in team.Players)
                if (entry.Value.HasFinished && !_state.Finished.Contains(entry.Key))
                {
                    _state.Finished.Add(entry.Key);
                    changed = true;
                }
        }
        bool allFinished = true;
        int alive = 0;
        int waiting = 0;
        int unknown = 0;
        foreach (PhotonPlayer player in PhotonNetwork.PlayerList)
        {
            if (player.IsInactive) continue;
            Character character = FindCharacter(player);
            if (string.IsNullOrEmpty(player.UserId))
            {
                allFinished = false;
                unknown++;
                continue;
            }
            if (!character || character.data == null)
            {
                if (!_state.Dead.Contains(player.UserId)) { allFinished = false; unknown++; }
                continue;
            }
            if (character.data.dead)
            {
                if (_knownDead.Add(player.UserId)) changed = true;
                if (!_state.Dead.Contains(player.UserId)) { _state.Dead.Add(player.UserId); changed = true; }
                continue;
            }
            if (_knownDead.Remove(player.UserId)) changed = true;
            if (_state.Dead.Remove(player.UserId)) changed = true;
            alive++;
            if (!_state.Finished.Contains(player.UserId) &&
                Vector3.Distance(character.Center, fire.transform.position) <= fire.moraleBoostRadius)
            {
                _state.Finished.Add(player.UserId);
                changed = true;
            }
            if (!_state.Finished.Contains(player.UserId)) { allFinished = false; waiting++; }
        }
        if (alive == 0) allFinished = false;
        if (_lastAlive != alive || _lastWaiting != waiting || _lastUnknown != unknown)
        {
            _lastAlive = alive;
            _lastWaiting = waiting;
            _lastUnknown = unknown;
            Plugin.Logger.LogInfo($"Automatic campfire: living={alive}, unfinished={waiting}, unknown={unknown}.");
        }

        if (allFinished && _state.Deadline <= 0)
        {
            _state.Deadline = PhotonNetwork.Time + CountdownSeconds;
            changed = true;
            Plugin.Logger.LogInfo("Automatic campfire countdown started: all living players have finished.");
        }
        else if (!allFinished && _state.Deadline > 0)
        {
            _state.Deadline = 0;
            changed = true;
            Plugin.Logger.LogInfo("Automatic campfire countdown cancelled: a living player has not finished.");
        }
        if (changed) Publish();
        if (allFinished && _state.Deadline > 0 && PhotonNetwork.Time >= _state.Deadline)
            Ignite(fire);
    }

    internal void RecordFinish(PvPEAK.Model.ScoreMatch match, string playerId)
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || _state == null ||
            match.CurrentTargetSegment != _state.Target || match.CurrentStartTime != _state.LevelStart ||
            _state.Finished.Contains(playerId)) return;
        _state.Finished.Add(playerId);
        Publish();
    }

    internal void RecordLifeState(Character character, bool dead)
    {
        if (!Plugin.ItsPvPEAK || !PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || !character || !character.photonView)
            return;
        string? id = character.photonView.Owner?.UserId;
        if (string.IsNullOrEmpty(id)) return;
        if (dead) _knownDead.Add(id); else _knownDead.Remove(id);
        if (_state == null) return;
        bool changed = dead ? !_state.Dead.Contains(id) : _state.Dead.Contains(id);
        if (!changed) return;
        if (dead) _state.Dead.Add(id); else _state.Dead.Remove(id);
        Publish();
    }

    private void Ignite(Campfire fire)
    {
        if (!fire.view || fire.state != Campfire.FireState.Off || fire.Lit) return;
        _igniting = true;
        int index = 0;
        foreach (PhotonPlayer player in PhotonNetwork.PlayerList)
        {
            if (player.IsInactive) continue;
            Character character = FindCharacter(player);
            if (!character || character.data == null || !character.photonView) continue;
            if (character.data.dead || character.data.passedOut || character.data.fullyPassedOut)
            {
                // Send the game's revive to every client before the campfire RPC.
                // The owner must revive its own character, even when another client
                // has already updated its local copy.
                Vector3 revivePosition = fire.transform.position + fire.transform.up * 8f;
                character.photonView.RPC(nameof(Character.RPCA_ReviveAtPosition), RpcTarget.All, revivePosition, true, -1);
                continue;
            }
            if (Vector3.Distance(character.Center, fire.transform.position) <= fire.moraleBoostRadius)
                continue;
            float angle = index++ * 2.4f;
            float radius = Mathf.Min(2f, fire.moraleBoostRadius * 0.2f);
            Vector3 destination = fire.transform.position + fire.transform.up * 2f +
                new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius;
            character.photonView.RPC(nameof(Character.WarpPlayerRPC), RpcTarget.All, destination, true);
        }
        // Identical RPC and arguments to Campfire.Interact_CastFinished.
        fire.view.RPC(nameof(Campfire.Light_Rpc), RpcTarget.All, true, 0f);
        Clear();
    }

    private static Character FindCharacter(PhotonPlayer player)
    {
        Character character = PlayerHandler.GetPlayerCharacter(player);
        if (character) return character;
        return Character.AllCharacters.FirstOrDefault(candidate => candidate && candidate.photonView &&
            candidate.photonView.Owner != null && candidate.photonView.Owner.ActorNumber == player.ActorNumber);
    }

    private void Publish()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
            _dirty = !PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { [PropertyName] = _state == null ? "" : JsonConvert.SerializeObject(_state) });
    }

    private void Clear()
    {
        if (_state == null) return;
        _state = null;
        Publish();
    }

    internal void ResetState()
    {
        _state = null;
        _igniting = false;
        _knownDead.Clear();
        Publish();
    }

    public override void OnJoinedRoom() => ReadRoom();
    public override void OnLeftRoom() { _state = null; _igniting = false; _dirty = false; _knownDead.Clear(); }
    public override void OnMasterClientSwitched(PhotonPlayer newMasterClient) { _igniting = false; _dirty = false; ReadRoom(); }
    public override void OnRoomPropertiesUpdate(Hashtable changes)
    {
        if (!PhotonNetwork.IsMasterClient && changes.ContainsKey(PropertyName))
            Read(changes[PropertyName]);
    }

    private void ReadRoom()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(PropertyName, out object value))
            Read(value);
        else
            _state = null;
    }

    private void Read(object value)
    {
        if (value is not string json || json.Length > 30000) return;
        if (json.Length == 0) { _state = null; return; }
        try
        {
            State? state = JsonConvert.DeserializeObject<State>(json);
            if (state != null && state.Target >= 0 && state.Finished != null && state.Dead != null &&
                !double.IsNaN(state.LevelStart) && !double.IsInfinity(state.LevelStart) &&
                !double.IsNaN(state.Deadline) && !double.IsInfinity(state.Deadline))
            {
                _state = state;
                _knownDead.Clear();
                foreach (string id in state.Dead) _knownDead.Add(id);
            }
        }
        catch (JsonException error)
        {
            Plugin.Logger.LogWarning($"Ignoring invalid automatic campfire state: {error.Message}");
        }
    }

    private void UpdateLabel()
    {
        bool show = Plugin.ItsPvPEAK && PhotonNetwork.InRoom && _state != null && _state.Deadline > 0;
        if (!show && !_label) return;
        if (!_label && !CreateLabel()) return;
        string text = show ? $"Костёр зажжётся через: {Math.Max(0, (int)Math.Ceiling(_state!.Deadline - PhotonNetwork.Time))}" : "";
        if (_label!.text != text)
        {
            _label.text = text;
            _label.ForceMeshUpdate(true);
        }
        if (_label.canvasRenderer != null) _label.canvasRenderer.cull = false;
    }

    private bool CreateLabel()
    {
        GUIManager gui = GUIManager.instance;
        if (!gui || !gui.hudCanvas || !gui.interactNameText || !gui.interactNameText.font) return false;
        var gameObject = new GameObject("PvPEAK Auto Campfire Timer");
        gameObject.transform.SetParent(gui.hudCanvas.transform, false);
        _label = gameObject.AddComponent<TextMeshProUGUI>();
        var source = gui.interactNameText;
        _label.font = ZonePrompts.FontWithCyrillic(source.font);
        _label.fontSharedMaterial = _label.font.material;
        _label.color = source.color;
        _label.fontStyle = source.fontStyle;
        _label.alignment = TextAlignmentOptions.Center;
        _label.raycastTarget = false;
        _label.fontSize = source.fontSize > 0f ? source.fontSize : 36f;
        RectTransform rect = _label.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 1f);
        rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(0f, -80f);
        rect.sizeDelta = new Vector2(900f, 80f);
        return true;
    }
}
