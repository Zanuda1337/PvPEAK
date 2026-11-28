using System.Collections.Generic;
using Photon.Pun;
using PvPEAK.Model;
using TMPro;
using UnityEngine;

namespace PvPEAK.GameObjects;

// Safe-zone status and foreign-item owner, drawn with the game's interaction prompt.
[DefaultExecutionOrder(1000)]
internal sealed class ZonePrompts : MonoBehaviour
{
    private const string SafeZoneText = "Безопасная зона";
    private const string ConductWarningText = "Неспортивное поведение будет наказано";
    private static readonly Color ConductWarningColor = new(1f, 0.3f, 0.12f);
    private static readonly RaycastHit[] Hits = new RaycastHit[32];

    private TextMeshProUGUI? _safeZone;
    private Color _safeZoneColor;
    private bool _forcedPrompt;

    private void LateUpdate()
    {
        UpdateSafeZone();
        UpdateOwnerPrompt();
    }

    private void UpdateSafeZone()
    {
        if (!EnsureSafeZone())
            return;

        bool inSafeZone = InSafeZone();
        bool warning = !inSafeZone && Plugin.ItsPvPEAK && Plugin.IsAfterAwake && Conduct.HasFinished(Character.localCharacter);
        bool show = inSafeZone || warning;
        if (_safeZone!.gameObject.activeSelf != show)
            _safeZone.gameObject.SetActive(show);
        if (show)
        {
            _safeZone.text = warning ? ConductWarningText : SafeZoneText;
            _safeZone.color = warning ? ConductWarningColor : _safeZoneColor;
        }
    }

    private static bool InSafeZone()
    {
        if (!Plugin.ItsPvPEAK || !Plugin.IsAfterAwake)
            return false;
        Character character = Character.localCharacter;
        if (!character)
            return false;
        return Utility.DistanceToCampfire(character.Center, out _) <= Plugin.ConfigurationHandler.ItemSafeDistance;
    }

    private bool EnsureSafeZone()
    {
        if (_safeZone)
            return true;

        GUIManager gui = GUIManager.instance;
        if (!gui || !gui.interactNameText || gui.interactNameText.font == null || !gui.hudCanvas)
            return false;

        Transform parent = gui.hudCanvasGroup != null ? gui.hudCanvasGroup.transform : gui.hudCanvas.transform;
        var label = new GameObject("PvPEAK Safe Zone");
        label.transform.SetParent(parent, false);
        _safeZone = label.AddComponent<TextMeshProUGUI>();
        TextMeshProUGUI source = gui.interactNameText;
        _safeZone.font = source.font;
        _safeZone.fontSharedMaterial = source.fontSharedMaterial;
        _safeZone.fontStyle = source.fontStyle;
        _safeZone.color = source.color;
        _safeZoneColor = source.color;
        _safeZone.alignment = TextAlignmentOptions.Center;
        _safeZone.raycastTarget = false;
        _safeZone.richText = false;
        _safeZone.overflowMode = TextOverflowModes.Overflow;
        _safeZone.enableAutoSizing = source.enableAutoSizing;
        _safeZone.fontSizeMin = source.fontSizeMin;
        _safeZone.fontSizeMax = source.fontSizeMax > 0f ? source.fontSizeMax : 42f;
        _safeZone.fontSize = source.fontSize > 0f ? source.fontSize : 36f;
        if (!_safeZone.font.HasCharacter('Б', true))
        {
            _safeZone.font = FontWithCyrillic(source.font);
            _safeZone.fontSharedMaterial = _safeZone.font.material;
        }

        RectTransform rect = _safeZone.rectTransform;
        rect.anchorMin = new Vector2(0.5f, 0.5f);
        rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = new Vector2(0f, 150f);
        rect.sizeDelta = new Vector2(900f, 80f);
        label.SetActive(false);
        return true;
    }

    internal static TMP_FontAsset FontWithCyrillic(TMP_FontAsset fallback)
    {
        TMP_FontAsset[] fonts = Resources.FindObjectsOfTypeAll<TMP_FontAsset>();
        TMP_FontAsset? pangolin = null;
        foreach (TMP_FontAsset font in fonts)
        {
            if (!font || !font.HasCharacter('Б', true))
                continue;
            if (font.name.Contains("Pangolin"))
                pangolin = font;
            else if (pangolin == null)
                pangolin = font;
        }
        return pangolin != null ? pangolin : fallback;
    }

    private void UpdateOwnerPrompt()
    {
        GUIManager gui = GUIManager.instance;
        Interaction interaction = Interaction.instance;
        Character local = Character.localCharacter;
        if (!Plugin.ItsPvPEAK || !Plugin.IsAfterAwake || !gui || !gui.interactNameText || interaction == null || !local ||
            !local.CanDoInput() || gui.windowBlockingInput)
        {
            HideForcedPrompt(gui);
            return;
        }

        if (interaction.currentHovered is Item hovered &&
            TryGetForeignOwner(hovered, local, out string owner, out Color color))
        {
            ShowPrompt(gui, hovered.GetItemName(), owner, color, keepActions: true);
            _forcedPrompt = false;
            return;
        }

        if (interaction.currentHovered == null && TryScanForeign(local, out owner, out color))
        {
            ShowPrompt(gui, null, owner, color, keepActions: false);
            _forcedPrompt = true;
            return;
        }

        HideForcedPrompt(gui);
    }

    private void ShowPrompt(GUIManager gui, string? itemTitle, string owner, Color color, bool keepActions)
    {
        gui.interactNameText.richText = true;
        color.a = 1f;
        string colored = "<color=#" + ColorUtility.ToHtmlStringRGB(color) + ">" + Sanitize(owner) + "</color>";
        string text = string.IsNullOrEmpty(itemTitle) ? colored : itemTitle + "  " + colored;
        if (gui.interactNameText.text != text)
            gui.interactNameText.text = text;
        gui.interactName.SetActive(true);
        SetActive(gui.interactPromptPrimary, keepActions);
        if (!keepActions)
        {
            SetActive(gui.interactPromptSecondary, false);
            SetActive(gui.interactPromptHold, false);
        }
    }

    private static void SetActive(GameObject? target, bool active)
    {
        if (target && target.activeSelf != active)
            target.SetActive(active);
    }

    private void HideForcedPrompt(GUIManager? gui)
    {
        if (!_forcedPrompt)
            return;
        _forcedPrompt = false;
        if (!gui || !gui.interactName)
            return;
        if (Interaction.instance != null && Interaction.instance.currentHovered != null)
            return;
        SetActive(gui.interactName, false);
        SetActive(gui.interactPromptPrimary, false);
        SetActive(gui.interactPromptSecondary, false);
        SetActive(gui.interactPromptHold, false);
    }

    private static bool TryScanForeign(Character local, out string label, out Color color)
    {
        label = "";
        color = Color.white;
        MainCamera camera = MainCamera.instance;
        Interaction interaction = Interaction.instance;
        if (!camera || interaction == null)
            return false;

        Vector3 origin = camera.transform.position;
        Vector3 forward = camera.transform.forward;
        int mask = HelperFunctions.GetMask(HelperFunctions.LayerType.AllPhysical);
        int count = Physics.RaycastNonAlloc(origin, forward, Hits, interaction.distance, mask, QueryTriggerInteraction.Collide);
        Aim aim = Classify(Hits, count, local, out label, out color);
        if (aim == Aim.Owner)
            return true;
        if (aim == Aim.Blocked)
            return false;

        float area = interaction.area;
        count = Physics.SphereCastNonAlloc(origin + forward * (area * 0.5f), area, forward, Hits, interaction.distance, mask, QueryTriggerInteraction.Collide);
        return Classify(Hits, count, local, out label, out color) == Aim.Owner;
    }

    private enum Aim { None, Owner, Blocked }

    private static Aim Classify(RaycastHit[] hits, int count, Character local, out string label, out Color color)
    {
        float ownerDistance = float.MaxValue;
        float blockerDistance = float.MaxValue;
        label = "";
        color = Color.white;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            if (!hit.collider || IsLocalBody(local, hit.collider))
                continue;
            if (TryDescribe(hit.collider, local, out string candidate, out Color candidateColor))
            {
                if (hit.distance < ownerDistance)
                {
                    ownerDistance = hit.distance;
                    label = candidate;
                    color = candidateColor;
                }
            }
            else if (!hit.collider.isTrigger && hit.distance < blockerDistance)
            {
                blockerDistance = hit.distance;
            }
        }

        if (label.Length > 0 && ownerDistance <= blockerDistance + 0.05f)
            return Aim.Owner;
        return blockerDistance < float.MaxValue ? Aim.Blocked : Aim.None;
    }

    private static bool IsLocalBody(Character local, Collider collider)
    {
        return local.refs != null && local.refs.ragdoll != null && local.refs.ragdoll.colliderList != null &&
            local.refs.ragdoll.colliderList.Contains(collider);
    }

    private static bool TryDescribe(Collider collider, Character local, out string label, out Color color)
    {
        if (Item.TryGetItemFromCollider(collider, out Item item) && IsVisibleItem(item, local))
            return TryGetForeignOwner(item, local, out label, out color);

        BackpackOnBackVisuals backpack = collider.GetComponentInParent<BackpackOnBackVisuals>();
        if (backpack && backpack.character)
            return TryForeignCharacter(backpack.character, local, out label, out color);

        Item parentItem = collider.GetComponentInParent<Item>();
        if (IsVisibleItem(parentItem, local))
            return TryGetForeignOwner(parentItem, local, out label, out color);

        label = "";
        color = Color.white;
        return false;
    }

    private static bool IsVisibleItem(Item item, Character local)
    {
        return item && item != local.data.currentItem && item.itemState != ItemState.InBackpack;
    }

    private static bool TryGetForeignOwner(Item item, Character local, out string label, out Color color)
    {
        Character holder = item.holderCharacter ?? item.lastHolderCharacter ?? item.lastThrownCharacter;
        if (holder)
            return TryForeignCharacter(holder, local, out label, out color);

        label = "";
        color = Color.white;
        if (!Plugin.itemTracker.TryGetOwningTeam(item, out Team? team) || team == null)
            return false;
        Team? localTeam = local.player != null ? Plugin.teamTracker.GetPlayerTeam(local.player) : null;
        if (team == null || team == localTeam)
            return false;
        label = JoinTeamNames(team);
        color = team.teamColor;
        return label.Length > 0;
    }

    private static bool TryForeignCharacter(Character owner, Character local, out string label, out Color color)
    {
        label = "";
        color = Color.white;
        if (!owner || owner == local || owner.player == null)
            return false;
        Team? ownerTeam = Plugin.teamTracker.GetPlayerTeam(owner.player);
        Team? localTeam = local.player != null ? Plugin.teamTracker.GetPlayerTeam(local.player) : null;
        if (ownerTeam == null || ownerTeam == localTeam)
            return false;
        label = OwnerName(owner);
        color = ownerTeam.teamColor;
        return label.Length > 0;
    }

    private static string JoinTeamNames(Team team)
    {
        string result = "";
        foreach (string userId in team.players)
        {
            string name = NameForUser(userId);
            if (string.IsNullOrWhiteSpace(name))
                continue;
            if (result.Length > 0)
                result += ", ";
            result += name;
        }
        return result;
    }

    private static string OwnerName(Character owner)
    {
        if (!string.IsNullOrWhiteSpace(owner.characterName))
            return owner.characterName;
        if (owner.photonView != null && owner.photonView.Owner != null)
            return owner.photonView.Owner.NickName;
        return "";
    }

    private static string NameForUser(string userId)
    {
        if (Plugin.player_mapping.TryGetValue(userId, out Player player) && player && player.character)
        {
            string name = OwnerName(player.character);
            if (!string.IsNullOrWhiteSpace(name))
                return name;
        }

        if (PhotonNetwork.CurrentRoom == null)
            return "";
        foreach (KeyValuePair<int, Photon.Realtime.Player> entry in PhotonNetwork.CurrentRoom.Players)
        {
            if (entry.Value.UserId == userId)
                return entry.Value.NickName;
        }
        return "";
    }

    private static string Sanitize(string name)
    {
        return name.Replace("<", "").Replace(">", "").Replace("\n", " ").Replace("\r", "");
    }
}
