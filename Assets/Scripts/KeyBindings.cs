using UnityEngine;
using UnityEngine.InputSystem;

// Rebindable controls (Options > Controls). Each action has a list of inputs; any of them works. The defaults are the
// game's original keys (several per action); rebinding an action in Options replaces its list with the one chosen input.
// An input is a code: >= 0 is an Input System Key, MouseLeft/Right/Middle are the mouse buttons. Saved in PlayerPrefs.
public enum GameAction { MoveLeft, MoveRight, Jump, DropDown, Fire, Menu }

public static class KeyBindings
{
    public const int MouseLeft = -1, MouseRight = -2, MouseMiddle = -3;
    public static readonly int Count = System.Enum.GetValues(typeof(GameAction)).Length;
    const string PrefKey = "orbit_keys_";

    // first entry = the one Options shows (A / D / SPACE / S, as on the controls art); the others work too
    static readonly int[][] Defaults =
    {
        new[] { (int)Key.A, (int)Key.LeftArrow },
        new[] { (int)Key.D, (int)Key.RightArrow },
        new[] { (int)Key.Space, (int)Key.W, (int)Key.UpArrow },
        new[] { (int)Key.S, (int)Key.DownArrow },
        new[] { MouseLeft, (int)Key.J, (int)Key.Z, (int)Key.Enter },
        new[] { (int)Key.Escape, (int)Key.P },
    };

    static int[][] binds;
    static int[][] Binds { get { if (binds == null) Load(); return binds; } }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => binds = null; // domain reload may be off

    static void Load()
    {
        binds = new int[Count][];
        for (int i = 0; i < Count; i++)
        {
            binds[i] = Defaults[i];
            var s = PlayerPrefs.GetString(PrefKey + i, "");
            if (s.Length == 0) continue;
            var parts = s.Split(',');
            var list = new int[parts.Length];
            bool ok = true;
            for (int k = 0; k < parts.Length && ok; k++) ok = int.TryParse(parts[k], out list[k]);
            if (ok && list.Length > 0) binds[i] = list;
        }
    }

    // a copy of every action's list (Options edits it, then Set writes it back)
    public static int[][] GetAll()
    {
        var c = new int[Count][];
        for (int i = 0; i < Count; i++) c[i] = (int[])Binds[i].Clone();
        return c;
    }

    public static void Set(int[][] all)
    {
        binds = new int[Count][];
        for (int i = 0; i < Count; i++)
        {
            binds[i] = (int[])all[i].Clone();
            if (IsDefault(i, binds[i])) PlayerPrefs.DeleteKey(PrefKey + i);
            else PlayerPrefs.SetString(PrefKey + i, string.Join(",", binds[i]));
        }
        PlayerPrefs.Save();
    }

    public static int[][] DefaultsCopy()
    {
        var c = new int[Count][];
        for (int i = 0; i < Count; i++) c[i] = (int[])Defaults[i].Clone();
        return c;
    }

    public static void ResetAll() => Set(Defaults);

    public static bool IsDefault(int action, int[] list)
    {
        var d = Defaults[action];
        if (list.Length != d.Length) return false;
        for (int i = 0; i < d.Length; i++) if (list[i] != d[i]) return false;
        return true;
    }

    // ---------- queries ----------

    public static bool Held(GameAction a, bool allowMouse = true) => Any(a, allowMouse, false);
    public static bool Pressed(GameAction a, bool allowMouse = true) => Any(a, allowMouse, true);

    static bool Any(GameAction a, bool allowMouse, bool edge)
    {
        foreach (var code in Binds[(int)a])
            if ((code >= 0 || allowMouse) && Check(code, edge)) return true;
        return false;
    }

    static bool Check(int code, bool edge)
    {
        if (code >= 0)
        {
            var kb = Keyboard.current;
            if (kb == null || code == (int)Key.None) return false;
            var k = kb[(Key)code];
            return edge ? k.wasPressedThisFrame : k.isPressed;
        }
        var m = Mouse.current;
        if (m == null) return false;
        var b = code == MouseLeft ? m.leftButton : code == MouseRight ? m.rightButton : m.middleButton;
        return edge ? b.wasPressedThisFrame : b.isPressed;
    }

    // The input pressed this frame, for rebinding: a key (Escape excluded: it cancels) or a mouse button; null if none.
    public static int? PressedNow(out bool cancel)
    {
        cancel = false;
        var kb = Keyboard.current;
        if (kb != null)
        {
            if (kb.escapeKey.wasPressedThisFrame) { cancel = true; return null; }
            foreach (var k in kb.allKeys)
                if (k != null && k.wasPressedThisFrame && k.keyCode != Key.None) return (int)k.keyCode;
        }
        var m = Mouse.current;
        if (m != null)
        {
            if (m.leftButton.wasPressedThisFrame) return MouseLeft;
            if (m.rightButton.wasPressedThisFrame) return MouseRight;
            if (m.middleButton.wasPressedThisFrame) return MouseMiddle;
        }
        return null;
    }

    // ---------- labels ----------

    // How Options shows an input: an icon sprite name (arrows, mouse) or short text; mouse buttons also get LMB/RMB/MMB.
    public static void Describe(int code, out string icon, out string text, out string mouseTag)
    {
        icon = null; text = null; mouseTag = null;
        switch (code)
        {
            case MouseLeft: icon = "ICON_mouse_left"; mouseTag = "LMB"; return;
            case MouseRight: icon = "ICON_mouse_left"; mouseTag = "RMB"; return;
            case MouseMiddle: icon = "ICON_mouse_left"; mouseTag = "MMB"; return;
        }
        var key = (Key)code;
        switch (key)
        {
            case Key.LeftArrow: icon = "ICON_key_left"; return;
            case Key.RightArrow: icon = "ICON_key_right"; return;
            case Key.UpArrow: icon = "ICON_key_up"; return;
            case Key.DownArrow: icon = "ICON_key_down"; return;
            case Key.Space: text = "SPACE"; return;
            case Key.Enter: case Key.NumpadEnter: text = "ENTER"; return;
            case Key.Escape: text = "ESC"; return;
            case Key.Backspace: text = "BKSP"; return;
            case Key.Tab: text = "TAB"; return;
            case Key.LeftShift: case Key.RightShift: text = "SHIFT"; return;
            case Key.LeftCtrl: case Key.RightCtrl: text = "CTRL"; return;
            case Key.LeftAlt: case Key.RightAlt: text = "ALT"; return;
        }
        if (key >= Key.Digit1 && key <= Key.Digit0) { text = key == Key.Digit0 ? "0" : ((int)(key - Key.Digit1) + 1).ToString(); return; }
        var kb = Keyboard.current;
        string name = kb != null ? kb[key].displayName : null;
        text = string.IsNullOrEmpty(name) ? key.ToString() : name;
        text = text.ToUpperInvariant();
        if (text.Length > 6) text = text.Substring(0, 6);
    }
}
