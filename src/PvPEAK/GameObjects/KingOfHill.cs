using System;
using System.Collections.Generic;
using System.Linq;
using ExitGames.Client.Photon;
using Newtonsoft.Json;
using Photon.Pun;
using Photon.Realtime;
using PvPEAK.Model;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;
using Portningsbolaget.Platforms;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace PvPEAK.GameObjects;

// The room owner owns the clock and teleports. Each client reports its own
// ground/climbing state, which is not reliably available on remote characters.
internal sealed class KingOfHill : MonoBehaviourPunCallbacks, IOnEventCallback
{
    private const string RoomKey = "PvPEAK.Hill.v1";
    private const string ReadyKey = "PvPEAK.HillReady.v1";
    private const string PresenceKey = "PvPEAK.HillPresence.v1";
    private const byte StopEvent = 174;
    private const double StatusInterval = 0.2;
    private const double MaxStatusAge = 1.5;
    private State? _state;
    private double _nextTick, _nextPresence, _lastTick, _nextPublish, _nextReady;
    private float _nextHud;
    private string _lastReady = "";
    private string _waitingReason = "";
    private string _localStatusMatch = "";
    private int _localStatusRound;
    private double _localStatusTime;
    private bool _localInside, _localStanding;
    private bool _stopPending;
    private GameObject? _hud;
    private TextMeshProUGUI? _message;
    private readonly Dictionary<int, Row> _rows = new();

    private sealed class Row
    {
        public GameObject Root = null!;
        public RawImage Avatar = null!;
        public Image Progress = null!;
        public TextMeshProUGUI Name = null!;
        public bool AvatarRequested;
    }

    private sealed class State
    {
        public string Id { get; set; } = "";
        public int Round { get; set; }
        public string Phase { get; set; } = "waiting";
        public int TargetSeconds { get; set; }
        public double Deadline { get; set; }
        public int Winner { get; set; }
        public List<int> Players { get; set; } = new();
        public Dictionary<int, double> Scores { get; set; } = new();
    }

    internal bool Active => PhotonNetwork.InRoom && SceneManager.GetActiveScene().name == HillArena.Scene && _state != null;
    internal bool MovementLocked => Active && (_state!.Phase == "waiting" || _state.Phase == "winner" ||
        (_state.Phase == "countdown" && PhotonNetwork.Time < _state.Deadline));

    private void Update()
    {
        if (!PhotonNetwork.InRoom || SceneManager.GetActiveScene().name != HillArena.Scene) return;
        if (_stopPending && PhotonNetwork.IsMasterClient && PhotonNetwork.Time >= _nextPublish)
        {
            _nextPublish = PhotonNetwork.Time + 1;
            Publish();
        }
        if (_state == null && !_stopPending) ReadRoom();
        if (PhotonNetwork.IsMasterClient && Plugin.ItsPvPEAK &&
            _state == null && Keyboard.current?.f9Key.wasPressedThisFrame == true &&
            Plugin.HillSettingsMenu?.IsOpen != true && Character.localCharacter && Character.localCharacter.CanDoInput())
            Begin();
        else if (PhotonNetwork.IsMasterClient && Active && _state!.Phase == "waiting" &&
            Keyboard.current?.f9Key.wasPressedThisFrame == true && Plugin.HillSettingsMenu?.IsOpen != true &&
            Character.localCharacter && Character.localCharacter.CanDoInput())
        {
            Stop();
        }
        if (Time.unscaledTime >= _nextHud)
        {
            _nextHud = Time.unscaledTime + 0.2f;
            UpdateHud();
        }
        if (!Active) return;
        SendLocalStatus();
        if (PhotonNetwork.IsMasterClient && PhotonNetwork.Time >= _nextTick)
        {
            _nextTick = PhotonNetwork.Time + StatusInterval;
            UpdateMaster();
        }
    }

    private void Begin()
    {
        _state = new State { Id = Guid.NewGuid().ToString("N"), TargetSeconds = Math.Max(1, Math.Min(5, Plugin.ConfigurationHandler.HillMinutes.Value)) * 60 };
        NewRound();
    }

    private void NewRound()
    {
        if (_state == null) return;
        _state.Round++;
        _state.Phase = "waiting";
        _state.Deadline = 0;
        _state.Winner = 0;
        _state.Players = PhotonNetwork.PlayerList.Where(p => !p.IsInactive).Select(p => p.ActorNumber).OrderBy(id => id).ToList();
        _state.Scores = _state.Players.ToDictionary(id => id, _ => 0d);
        _lastTick = PhotonNetwork.Time;
        _waitingReason = "";
        Plugin.Logger.LogInfo($"King of the Hill round {_state.Round}: waiting for {string.Join(", ", _state.Players)}.");
        Publish();
    }

    private void SendLocalStatus()
    {
        if (_state == null || PhotonNetwork.LocalPlayer == null) return;
        Character character = Character.localCharacter;
        string ready = _state.Id + ":" + _state.Round;
        if (_state.Phase == "waiting" && _state.Players.Contains(PhotonNetwork.LocalPlayer.ActorNumber) &&
            IsArenaCharacterReady(character) && PhotonNetwork.Time >= _nextReady &&
            (!PhotonNetwork.LocalPlayer.CustomProperties.TryGetValue(ReadyKey, out object received) || !Equals(received, ready)))
        {
            _nextReady = PhotonNetwork.Time + 2;
            if (PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { [ReadyKey] = ready }) && _lastReady != ready)
            {
                _lastReady = ready;
                Plugin.Logger.LogInfo($"King of the Hill: local player {PhotonNetwork.LocalPlayer.ActorNumber} sent ready for round {_state.Round}.");
            }
        }
        if (!IsArenaCharacterReady(character) || PhotonNetwork.Time < _nextPresence) return;
        _nextPresence = PhotonNetwork.Time + StatusInterval;
        var data = character.data;
        Vector3 center = character.Center;
        // Ground position is meaningful only while grounded. Otherwise use the
        // approximate feet position so climbers still contest the summit.
        float height = data.isGrounded ? data.groundPos.y : center.y - 0.8f;
        bool inside = !data.dead && HillArena.IsOnSummit(center.x, height, center.z);
        bool standing = inside && data.isGrounded && data.groundedFor >= 0.15f && !data.isClimbingAnything &&
            !data.carrier && data.fullyConscious && data.fallSeconds <= 0 && data.currentRagdollControll > 0.8f;
        _localStatusMatch = _state.Id;
        _localStatusRound = _state.Round;
        _localStatusTime = PhotonNetwork.Time;
        _localInside = inside;
        _localStanding = standing;
        PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable {
            [PresenceKey] = new object[] { _state.Id, _state.Round, PhotonNetwork.Time, inside, standing }
        });
    }

    private void UpdateMaster()
    {
        if (_state == null) return;
        double now = PhotonNetwork.Time;
        double delta = Math.Max(0, Math.Min(0.5, now - _lastTick));
        _lastTick = now;
        var connected = PhotonNetwork.PlayerList.Where(p => !p.IsInactive).OrderBy(p => p.ActorNumber).ToArray();
        var roster = connected.Select(p => p.ActorNumber).ToArray();
        if ((_state.Phase == "waiting" || _state.Phase == "countdown") && !_state.Players.SequenceEqual(roster))
        {
            NewRound();
            return;
        }
        if (_state.Phase == "waiting")
        {
            string ready = _state.Id + ":" + _state.Round;
            if (connected.Length == 0) { SetWaitingReason("нет игроков в комнате"); return; }
            var characters = new Character[connected.Length];
            for (int i = 0; i < connected.Length; i++)
            {
                var player = connected[i];
                Character character = player.IsLocal ? Character.localCharacter : FindCharacter(player);
                if (!character) { SetWaitingReason($"персонаж игрока {player.ActorNumber}"); return; }
                if (!IsArenaCharacterReady(character))
                { SetWaitingReason($"персонаж {player.ActorNumber}: {CharacterReadinessIssue(character)}"); return; }
                bool confirmed = player.CustomProperties.TryGetValue(ReadyKey, out object value) && Equals(value, ready);
                if (!HillRules.HasReadinessConfirmation(player.IsLocal, confirmed))
                { SetWaitingReason($"подтверждение игрока {player.ActorNumber}"); return; }
                characters[i] = character;
            }
            SetWaitingReason("");
            for (int i = 0; i < characters.Length; i++)
            {
                var point = HillArena.SpawnAt(i, characters.Length);
                Vector3 destination = new((float)point.X, (float)point.Y + 1f, (float)point.Z);
                Character character = characters[i];
                if (character.data.dead || character.data.passedOut || character.data.fullyPassedOut)
                    character.photonView.RPC(nameof(Character.RPCA_ReviveAtPosition), RpcTarget.All, destination, true, -1);
                else
                    character.photonView.RPC(nameof(Character.WarpPlayerRPC), RpcTarget.All, destination, true);
            }
            _state.Phase = "countdown";
            _state.Deadline = now + 5;
            Publish();
            return;
        }
        if (_state.Phase == "countdown")
        {
            if (now >= _state.Deadline) { _state.Phase = "playing"; _state.Deadline = 0; _lastTick = now; Publish(); }
            return;
        }
        if (_state.Phase == "winner")
        {
            if (now >= _state.Deadline) NewRound();
            return;
        }
        if (_state.Phase != "playing") return;
        foreach (var player in connected) if (!_state.Scores.ContainsKey(player.ActorNumber)) _state.Scores[player.ActorNumber] = 0;
        var presence = new List<HillRules.Presence>(connected.Length);
        foreach (var player in connected)
        {
            if (player.IsLocal)
            {
                bool known = _localStatusMatch == _state.Id && _localStatusRound == _state.Round && now - _localStatusTime <= MaxStatusAge;
                presence.Add(new HillRules.Presence(player.ActorNumber, known, _localInside, _localStanding));
                continue;
            }
            if (!player.CustomProperties.TryGetValue(PresenceKey, out object raw) || raw is not object[] report || report.Length != 5 ||
                report[0] is not string id || id != _state.Id || report[1] is not int round || round != _state.Round ||
                report[2] is not double time || now - time > MaxStatusAge || time > now + 1 || report[3] is not bool inside || report[4] is not bool standing)
            { presence.Add(new HillRules.Presence(player.ActorNumber, false, false, false)); continue; }
            presence.Add(new HillRules.Presence(player.ActorNumber, true, inside, standing));
        }
        int occupant = HillRules.Scorer(presence);
        if (occupant != 0)
        {
            _state.Scores[occupant] = Math.Min(_state.TargetSeconds, _state.Scores[occupant] + delta);
            if (_state.Scores[occupant] >= _state.TargetSeconds)
            {
                _state.Winner = occupant;
                _state.Phase = "winner";
                _state.Deadline = now + 5;
                Publish();
                return;
            }
        }
        if (now >= _nextPublish) { _nextPublish = now + 0.5; Publish(); }
    }

    private static Character FindCharacter(Photon.Realtime.Player player) => Character.AllCharacters.FirstOrDefault(c => c && c.photonView && c.photonView.OwnerActorNr == player.ActorNumber);

    // Character.IsInitialized also requires CharacterStats, which is disabled
    // in the airport. Check the components needed by the lobby round and warp.
    private static bool IsArenaCharacterReady(Character character) => character && character.started &&
        character.data != null && character.photonView && character.refs != null &&
        character.refs.ragdoll && character.refs.climbing;

    private static string CharacterReadinessIssue(Character character)
    {
        if (!character.started) return "запуск";
        if (character.data == null) return "данные";
        if (!character.photonView) return "сеть";
        if (character.refs == null) return "компоненты";
        if (!character.refs.ragdoll) return "физика";
        if (!character.refs.climbing) return "карабканье";
        return "загрузка";
    }

    private void Publish()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient)
            PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { [RoomKey] = _state == null ? "" : JsonConvert.SerializeObject(_state) });
    }

    internal void RequestStop()
    {
        if (!Active) return;
        if (PhotonNetwork.IsMasterClient) Stop();
        else PhotonNetwork.RaiseEvent(StopEvent, null, new RaiseEventOptions { Receivers = ReceiverGroup.MasterClient }, SendOptions.SendReliable);
    }

    public void OnEvent(EventData photonEvent)
    {
        if (photonEvent.Code == StopEvent && PhotonNetwork.IsMasterClient && Active && PhotonNetwork.CurrentRoom.GetPlayer(photonEvent.Sender) != null) Stop();
    }

    private void Stop() { _state = null; _stopPending = true; _waitingReason = ""; Publish(); }
    internal void ResetState() { _state = null; _lastReady = ""; _waitingReason = ""; _nextReady = 0; _lastTick = 0; _stopPending = false; DestroyHud(); }

    private void SetWaitingReason(string reason)
    {
        if (_waitingReason == reason) return;
        _waitingReason = reason;
        if (reason.Length > 0) Plugin.Logger.LogInfo($"King of the Hill waiting: {reason}.");
    }
    public override void OnLeftRoom() => ResetState();
    public override void OnJoinedRoom() => ReadRoom();
    public override void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient) { _stopPending = false; ReadRoom(); _lastTick = PhotonNetwork.Time; }
    public override void OnRoomPropertiesUpdate(Hashtable changes)
    {
        if (!changes.TryGetValue(RoomKey, out object value)) return;
        if (PhotonNetwork.IsMasterClient) { if (_stopPending && Equals(value, "")) _stopPending = false; }
        else Read(value);
    }
    private void ReadRoom()
    {
        if (PhotonNetwork.InRoom && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(RoomKey, out object value)) Read(value);
    }
    private void Read(object value)
    {
        if (value is not string json) return;
        if (json == "") { _state = null; return; }
        if (json.Length > 30000) return;
        try
        {
            State? next = JsonConvert.DeserializeObject<State>(json);
            if (next != null && next.Id.Length == 32 && next.Round > 0 && next.TargetSeconds >= 60 && next.TargetSeconds <= 300 &&
                next.Players != null && next.Scores != null && (next.Phase == "waiting" || next.Phase == "countdown" || next.Phase == "playing" || next.Phase == "winner"))
                _state = next;
        }
        catch (JsonException) { Plugin.Logger.LogWarning("Invalid King of the Hill state."); }
    }

    private void UpdateHud()
    {
        if (!Active) { if (_hud) _hud.SetActive(false); return; }
        GUIManager gui = GUIManager.instance;
        if (!gui || !gui.hudCanvas || !gui.interactNameText || !gui.interactNameText.font) return;
        if (!_hud)
        {
            _hud = new GameObject("PvPEAK King of the Hill HUD", typeof(RectTransform));
            _hud.transform.SetParent(gui.hudCanvasGroup ? gui.hudCanvasGroup.transform : gui.hudCanvas.transform, false);
            RectTransform root = (RectTransform)_hud.transform;
            root.anchorMin = root.anchorMax = root.pivot = new Vector2(0, 1);
            root.anchoredPosition = new Vector2(30, -70);
            root.sizeDelta = new Vector2(350, 800);
            _message = MakeText(root, gui.interactNameText, "Hill status", new Vector2(0, 0), new Vector2(700, 40), 24);
        }
        _hud.SetActive(true);
        if (_state == null) return;
        string winner = PhotonNetwork.CurrentRoom.GetPlayer(_state.Winner)?.NickName ?? "";
        _message!.text = _state.Phase switch {
            "waiting" => PhotonNetwork.IsMasterClient && _waitingReason.Length > 0
                ? $"Ожидание: {_waitingReason}\nF9 — отменить"
                : "Ожидание игроков...",
            "countdown" => $"Начало через: {Math.Max(0, (int)Math.Ceiling(_state.Deadline - PhotonNetwork.Time))}",
            "winner" => $"Победитель: {winner}",
            _ => "Царь горы"
        };
        var players = PhotonNetwork.PlayerList.Where(p => !p.IsInactive).OrderBy(p => p.ActorNumber).ToArray();
        var ids = new HashSet<int>(players.Select(p => p.ActorNumber));
        foreach (int id in _rows.Keys.Where(id => !ids.Contains(id)).ToArray())
        {
            if (_rows[id].Root) Destroy(_rows[id].Root);
            _rows.Remove(id);
        }
        for (int i = 0; i < players.Length; i++)
        {
            var player = players[i];
            if (!_rows.TryGetValue(player.ActorNumber, out Row row))
            {
                row = CreateRow(_hud.transform, gui.interactNameText);
                _rows.Add(player.ActorNumber, row);
            }
            ((RectTransform)row.Root.transform).anchoredPosition = new Vector2(0, -45 - i * 66);
            row.Name.text = player.NickName;
            _state.Scores.TryGetValue(player.ActorNumber, out double score);
            var fillRect = (RectTransform)row.Progress.transform;
            fillRect.anchorMax = new Vector2(Mathf.Clamp01((float)(score / _state.TargetSeconds)), 1);
            if (!row.AvatarRequested && player.CustomProperties.TryGetValue("UserID", out object userId) &&
                userId is string text && ulong.TryParse(text, out ulong steamId) && PlatformManager.Platform != null)
            {
                row.AvatarRequested = true;
                Row target = row;
                PlatformManager.Platform.GetAvatarAsync(steamId, texture => { if (target.Avatar && texture) target.Avatar.texture = texture; });
            }
        }
    }

    private static Row CreateRow(Transform parent, TextMeshProUGUI source)
    {
        var root = new GameObject("Hill player", typeof(RectTransform));
        root.transform.SetParent(parent, false);
        var rect = (RectTransform)root.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.sizeDelta = new Vector2(300, 60);
        var avatarObject = new GameObject("Avatar", typeof(RectTransform), typeof(RawImage));
        avatarObject.transform.SetParent(root.transform, false);
        var avatarRect = (RectTransform)avatarObject.transform;
        avatarRect.anchorMin = avatarRect.anchorMax = avatarRect.pivot = new Vector2(0, 1);
        avatarRect.sizeDelta = new Vector2(42, 42);
        var avatar = avatarObject.GetComponent<RawImage>();
        avatar.raycastTarget = false;
        avatar.uvRect = new Rect(0, 1, 1, -1);
        var background = new GameObject("Progress background", typeof(RectTransform), typeof(Image));
        background.transform.SetParent(root.transform, false);
        var bgRect = (RectTransform)background.transform;
        bgRect.anchorMin = bgRect.anchorMax = bgRect.pivot = new Vector2(0, 1);
        bgRect.anchoredPosition = new Vector2(0, -46);
        bgRect.sizeDelta = new Vector2(220, 10);
        var bg = background.GetComponent<Image>(); bg.color = new Color(0, 0, 0, 0.7f); bg.raycastTarget = false;
        var fillObject = new GameObject("Progress", typeof(RectTransform), typeof(Image));
        fillObject.transform.SetParent(background.transform, false);
        var fillRect = (RectTransform)fillObject.transform;
        fillRect.anchorMin = Vector2.zero; fillRect.anchorMax = Vector2.one; fillRect.offsetMin = fillRect.offsetMax = Vector2.zero;
        var fill = fillObject.GetComponent<Image>();
        fill.color = new Color(1, 0.8f, 0.1f); fill.raycastTarget = false;
        return new Row { Root = root, Avatar = avatar, Progress = fill,
            Name = MakeText(root.transform, source, "Name", new Vector2(50, -5), new Vector2(250, 35), 21) };
    }

    private static TextMeshProUGUI MakeText(Transform parent, TextMeshProUGUI source, string name, Vector2 position, Vector2 size, float fontSize)
    {
        var obj = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        obj.transform.SetParent(parent, false);
        var label = obj.GetComponent<TextMeshProUGUI>();
        label.font = ZonePrompts.FontWithCyrillic(source.font); label.fontSharedMaterial = label.font.material;
        label.fontSize = fontSize; label.color = Color.white; label.raycastTarget = false; label.richText = false;
        var rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = position; rect.sizeDelta = size;
        return label;
    }

    private void DestroyHud()
    {
        if (_hud) Destroy(_hud);
        _hud = null; _message = null; _rows.Clear();
    }

    private void OnDestroy() => DestroyHud();
}
