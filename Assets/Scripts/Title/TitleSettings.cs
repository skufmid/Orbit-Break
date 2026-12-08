using System;
using UnityEngine;
using UnityEngine.InputSystem;

// Title OPTIONS: the in-game settings window (KitUI.Settings: General / Graphics / Sound / Keys, same look and behaviour) on its
// own overlay canvas above the title menu. TitleMenu hides its column while it is open; Esc or CLOSE closes it.
public class TitleSettings : KitUI
{
    Action onClosed;

    public bool IsOpen => settingsOpen;

    public static TitleSettings Create(Transform parent, Action onClosed)
    {
        var go = new GameObject("TitleSettings");
        go.transform.SetParent(parent, false);
        var s = go.AddComponent<TitleSettings>(); // Awake builds the window
        s.onClosed = onClosed;
        return s;
    }

    void Awake()
    {
        InitKit();
        BuildSettings(MakeCanvas("Title Settings Canvas", 10)); // above the title canvas
        Loc.Changed += OnLanguage;
    }

    void OnDestroy() => Loc.Changed -= OnLanguage;

    void OnLanguage() { RelabelAll(); RefreshSettingsVisual(); }

    public void Open() => OpenSettings();

    protected override void OnSettingsClosed() => onClosed?.Invoke();

    void Update()
    {
        var kb = Keyboard.current;
        if (settingsOpen && kb != null && kb.escapeKey.wasPressedThisFrame) CloseSettings();
    }
}
