using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// 1-1 control hint (GameUI makes it on its canvas, under the banners and menus): W A S D keycaps and a mouse cap (left click = fire)
// and a SPACE bar under them (jump) float above the player while stage 1-1 is being played (hidden during the start intro, pause, game over and the exit walk-in).
// The caps are dark (KEYCAP_Dark; the mouse dark with its left button outlined blue, MOUSE_LeftOutline) and light up blue once pressed (KEYCAP_Blue; the mouse's left button fills blue, MOUSE_LeftBlue);
// the arrow keys and J / Z / Enter count as the same moves (Space lights only the SPACE bar, W / Up only W). Once all six are blue the hint fades out and stays gone for the rest of the session (a restart reloads Main, these statics stay).
// It runs after CameraFollow (execution order), so it is placed with this frame's camera and does not trail the running player.
[DefaultExecutionOrder(100)]
public class KeyHint : MonoBehaviour
{
    const float Cap = 34f;             // visible keycap size, canvas units (1280x720 reference)
    const float Gap = 5f;              // between keycaps
    const float MouseGap = 14f;        // between D and the mouse
    const float MouseH = 2f * Cap + Gap; // the mouse body is as tall as the two key rows
    // png size / visible body size (the rest is glow): KEYCAP_Dark 90 of 128 px, KEYCAP_Blue 91 of 139, MOUSE_* 92 x 136 of 132 x 176
    const float DarkArt = 128f / 90f, BlueArt = 139f / 91f;
    static readonly Vector2 MouseArt = new Vector2(132f, 176f) * (MouseH / 136f);
    const float MouseW = 92f * MouseH / 136f;
    // SPACE bar: as wide as the A S D row; SPACEBAR_Dark body 402 x 98 of 440 x 136 px, SPACEBAR_Blue 403 x 99 of 451 x 147
    const float SpaceW = 3f * Cap + 2f * Gap, SpaceH = SpaceW * 98f / 402f, SpaceLift = 1.5f;
    static readonly Vector2 SpaceDarkArt = new Vector2(440f, 136f) * (SpaceW / 402f), SpaceBlueArt = new Vector2(451f, 147f) * (SpaceW / 403f);
    const float FaceLift = 1.75f;      // the cap's face (above its bottom bar) is centred this far above the png's centre
    const float AboveFeet = 2.4f;      // world units from the player's feet up to the hint's bottom edge
    const float FadeIn = 0.25f, Hold = 0.35f, FadeOut = 0.4f, PopTime = 0.15f;
    static readonly Color MarkIdle = new Color(0.72f, 0.86f, 1f), MarkLit = Color.white; // letter on a dark / blue cap

    static readonly bool[] pressed = new bool[6]; // W, A, S, D, fire, Space
    static bool done;                             // all six pressed: not made again this session

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { System.Array.Clear(pressed, 0, pressed.Length); done = false; } // domain reload may be off

    RectTransform canvasRt, rt;
    CanvasGroup group;
    readonly Image[] caps = new Image[6];
    readonly Graphic[] marks = new Graphic[6];
    readonly float[] pop = new float[6];
    Sprite capDark, capBlue, mouseDark, mouseBlue, spaceDark, spaceBlue;
    float doneT = -1f; // >= 0: seconds since the last of the six keys was pressed

    public static void Create(RectTransform canvas)
    {
        if (done) return;
        new GameObject("KeyHint", typeof(RectTransform), typeof(CanvasGroup)).AddComponent<KeyHint>().Build(canvas);
    }

    void Build(RectTransform canvas)
    {
        canvasRt = canvas;
        rt = (RectTransform)transform;
        rt.SetParent(canvas, false);
        rt.anchorMin = rt.anchorMax = Vector2.zero; rt.pivot = new Vector2(0.5f, 0f); // placed by its bottom centre
        rt.sizeDelta = new Vector2(3f * Cap + 2f * Gap + MouseGap + MouseW, SpaceH + Gap + MouseH);
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f; group.blocksRaycasts = false; group.interactable = false; // never in the way of a click (fire)

        capDark = Resources.Load<Sprite>("UIKit/KEYCAP_Dark"); capBlue = Resources.Load<Sprite>("UIKit/KEYCAP_Blue");
        mouseDark = Resources.Load<Sprite>("UIKit/MOUSE_LeftOutline"); // dark, the left button outlined blue (which one to click)
        mouseBlue = Resources.Load<Sprite>("UIKit/MOUSE_LeftBlue"); // clicked: the left button filled blue
        spaceDark = Resources.Load<Sprite>("UIKit/SPACEBAR_Dark"); spaceBlue = Resources.Load<Sprite>("UIKit/SPACEBAR_Blue");
        var font = Resources.Load<Font>("UIKit/Fonts/Orbitron-Bold");
        // centres from the bottom-left: the SPACE bar, the A S D row above it, W over S, then the mouse (as tall as the W and
        // A S D rows) after a wider gap
        float c = Cap * 0.5f, step = Cap + Gap, row = SpaceH + Gap + c;
        Vector2[] at = { new Vector2(c + step, row + step), new Vector2(c, row), new Vector2(c + step, row), new Vector2(c + 2f * step, row),
            new Vector2(3f * Cap + 2f * Gap + MouseGap + MouseW * 0.5f, SpaceH + Gap + MouseH * 0.5f), new Vector2(SpaceW * 0.5f, SpaceH * 0.5f) };
        string[] letters = { "W", "A", "S", "D", null, "SPACE" };
        for (int i = 0; i < 6; i++)
        {
            var cap = Node(letters[i] ?? "Fire", rt, Vector2.zero, at[i], Vector2.zero); // size set by Paint (the two states' pngs differ)
            caps[i] = cap.gameObject.AddComponent<Image>();
            caps[i].raycastTarget = false;
            if (letters[i] != null)
            {
                bool bar = i == 5;
                var t = Node("Label", cap, new Vector2(0.5f, 0.5f), new Vector2(0f, bar ? SpaceLift : FaceLift), bar ? new Vector2(SpaceW, SpaceH) : Vector2.one * Cap).gameObject.AddComponent<Text>();
                t.font = font; t.text = letters[i]; t.fontSize = bar ? 11 : 17; t.fontStyle = FontStyle.Bold; t.alignment = TextAnchor.MiddleCenter;
                t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow; t.raycastTarget = false;
                marks[i] = t;
            }
            Paint(i);
        }
    }

    static RectTransform Node(string name, Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var r = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = anchor;
        r.anchoredPosition = pos; r.sizeDelta = size;
        return r;
    }

    void Paint(int i)
    {
        bool lit = pressed[i];
        if (i == 4) { caps[i].sprite = lit ? mouseBlue : mouseDark; caps[i].rectTransform.sizeDelta = MouseArt; return; }
        if (i == 5) { caps[i].sprite = lit ? spaceBlue : spaceDark; caps[i].rectTransform.sizeDelta = lit ? SpaceBlueArt : SpaceDarkArt; }
        else { caps[i].sprite = lit ? capBlue : capDark; caps[i].rectTransform.sizeDelta = Vector2.one * (Cap * (lit ? BlueArt : DarkArt)); }
        marks[i].color = lit ? MarkLit : MarkIdle;
    }

    void LateUpdate()
    {
        var gm = GameManager.Instance; var p = PlayerController.Instance; var cam = Camera.main;
        bool show = gm != null && p != null && cam != null && gm.Stage == 1 && GameManager.IsPlaying && !p.Frozen;
        float dt = Time.unscaledDeltaTime;
        if (doneT >= 0f)
        {
            doneT += dt;
            if (!show || doneT >= Hold + FadeOut) { Destroy(gameObject); return; }
            group.alpha = Mathf.Min(group.alpha, 1f - Mathf.Clamp01((doneT - Hold) / FadeOut));
        }
        else if (!show) { group.alpha = 0f; return; }
        else
        {
            ReadKeys();
            group.alpha = Mathf.Min(1f, group.alpha + dt / FadeIn);
        }

        for (int i = 0; i < pop.Length; i++)
        {
            if (pop[i] <= 0f) continue;
            pop[i] = Mathf.Max(0f, pop[i] - dt);
            caps[i].rectTransform.localScale = Vector3.one * (1f - 0.15f * pop[i] / PopTime); // a cap just pressed dips and springs back
        }

        // above the player's head; screen pixels -> canvas units as for GameUI's key arrow
        Vector3 sp = cam.WorldToScreenPoint(CylMath.CylToWorld(p.Theta, p.Y + AboveFeet));
        Vector2 size = canvasRt.rect.size;
        rt.anchoredPosition = new Vector2(sp.x / Screen.width * size.x, sp.y / Screen.height * size.y);
    }

    // Same keys as PlayerController: a cap lights up blue the first time its move is used.
    void ReadKeys()
    {
        var kb = Keyboard.current; var mouse = Mouse.current;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(); // a click on a HUD button is not a shot
        Press(0, kb != null && (kb.wKey.isPressed || kb.upArrowKey.isPressed));
        Press(1, kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed));
        Press(2, kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed));
        Press(3, kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed));
        Press(4, (mouse != null && mouse.leftButton.isPressed && !overUi) || (kb != null && (kb.jKey.isPressed || kb.zKey.isPressed || kb.enterKey.isPressed)));
        Press(5, kb != null && kb.spaceKey.isPressed);
        if (System.Array.TrueForAll(pressed, k => k)) { done = true; doneT = 0f; }
    }

    void Press(int i, bool down)
    {
        if (!down || pressed[i]) return;
        pressed[i] = true;
        pop[i] = PopTime;
        Paint(i);
    }
}
