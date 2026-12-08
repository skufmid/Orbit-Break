using System;
using UnityEngine;

// Title OPTIONS screen: the very same Options window as in game (GameUI in options-only mode: General, Graphics, Sound,
// Controls, BACK / APPLY), drawn on its own canvas over the title. Keeps the interface TitleMenu uses
// (Create / Open / IsOpen / onClosed); BACK, Esc or the Cancel / Menu key close it and call onClosed.
public class OptionsMenu : MonoBehaviour
{
    GameUI window;

    public bool IsOpen => window != null && window.OptionsOpen;

    public static OptionsMenu Create(Transform root, Sprite square, Action onClosed)
    {
        var go = new GameObject("Options", typeof(RectTransform));
        go.transform.SetParent(root, false);
        var m = go.AddComponent<OptionsMenu>();
        m.window = GameUI.CreateOptionsWindow(onClosed); // a scene root: its own screen-overlay canvas, not nested in the title's
        return m;
    }

    public void Open() => window.OpenOptions();
}
