using Photon.Pun;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PvPEAK.GameObjects;

// Local host settings. The chosen duration is copied into the shared match at launch.
internal sealed class HillSettingsMenu : MonoBehaviour
{
    private GameObject? _panel;
    private TextMeshProUGUI? _text;
    private GUIManager? _gui;

    internal bool IsOpen { get; private set; }

    private void Update()
    {
        Character character = Character.localCharacter;
        bool available = Plugin.ItsPvPEAK && PhotonNetwork.InRoom && PhotonNetwork.IsMasterClient &&
            SceneManager.GetActiveScene().name == "Airport" && character && GUIManager.instance;
        if (!available) { Close(); return; }
        var keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (!character.CanDoInput()) { Close(); return; }
        if (keyboard.f3Key.wasPressedThisFrame)
        {
            if (IsOpen) Close();
            else if (EnsurePanel()) { IsOpen = true; _panel!.SetActive(true); Refresh(); }
        }
        if (!IsOpen) return;
        int delta = (keyboard.rightArrowKey.wasPressedThisFrame ? 1 : 0) -
            (keyboard.leftArrowKey.wasPressedThisFrame ? 1 : 0);
        if (delta == 0) return;
        var setting = Plugin.ConfigurationHandler.HillMinutes;
        setting.Value = ((setting.Value - 1 + delta + 5) % 5) + 1;
        Refresh();
    }

    private bool EnsurePanel()
    {
        GUIManager gui = GUIManager.instance;
        if (!gui || !gui.hudCanvas || !gui.interactNameText || !gui.interactNameText.font) return false;
        if (_panel && _gui == gui) return true;
        DestroyPanel();
        _gui = gui;
        _panel = new GameObject("PvPEAK settings", typeof(RectTransform), typeof(Image));
        _panel.transform.SetParent(gui.hudCanvasGroup ? gui.hudCanvasGroup.transform : gui.hudCanvas.transform, false);
        var rect = (RectTransform)_panel.transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(650, 210);
        Image background = _panel.GetComponent<Image>();
        background.color = new Color(0, 0, 0, 0.85f);
        background.raycastTarget = false;
        var textObject = new GameObject("Settings text", typeof(RectTransform), typeof(TextMeshProUGUI));
        textObject.transform.SetParent(_panel.transform, false);
        _text = textObject.GetComponent<TextMeshProUGUI>();
        _text.font = ZonePrompts.FontWithCyrillic(gui.interactNameText.font);
        _text.fontSharedMaterial = _text.font.material;
        _text.fontSize = 26;
        _text.alignment = TextAlignmentOptions.Center;
        _text.color = Color.white;
        _text.raycastTarget = false;
        RectTransform textRect = _text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = new Vector2(10, 10);
        textRect.offsetMax = new Vector2(-10, -10);
        return true;
    }

    private void Refresh()
    {
        if (_text)
            _text.text = $"Настройки PvPEAK\n\nЦарь горы:  <  {Plugin.ConfigurationHandler.HillMinutes.Value} мин  >\n\n← / → — изменить     F3 — закрыть\nПрименяется к следующему матчу";
    }

    internal void Close()
    {
        IsOpen = false;
        if (_panel) _panel.SetActive(false);
    }

    private void DestroyPanel()
    {
        if (_panel) Destroy(_panel);
        _panel = null;
        _text = null;
        _gui = null;
    }

    private void OnDestroy() => DestroyPanel();
}
