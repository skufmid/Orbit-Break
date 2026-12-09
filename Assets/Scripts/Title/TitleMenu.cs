using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Title UI (Screen Space - Overlay, so it never interferes with the 3D camera): logo + START / OPTIONS / EXIT on the left.
// Built in code from the art in Assets/Resources/UI/Title (drawn at half its pixel size on the 1280x720 reference canvas).
public class TitleMenu : MonoBehaviour
{
    static Color C(int rgb, float a = 1f) => GameConstants.Hex(rgb, a);

    Sprite square;
    OptionsMenu options; // OPTIONS = the in-game Options window (GameUI options-only mode)
    GameObject column; // logo + START/OPTIONS/EXIT, hidden while the options screen is open
    Image fade;
    Button startBtn, optionsBtn;
    bool starting;
    readonly List<(Button b, Image plate, Text t, GameObject arrow)> menu = new List<(Button, Image, Text, GameObject)>();
    Sprite btnDefault, btnHover;
    GameObject hovered; // button under the mouse pointer
    bool keyNav;        // arrow keys used since the mouse last moved: the keyboard selection is shown instead

    const float ArtScale = 0.5f;
    static readonly Color TextIdle = new Color(0.73f, 0.9f, 0.99f), TextOn = Color.white;

    void Awake()
    {
        var tex = Texture2D.whiteTexture;
        square = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f));
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }
        Build();
    }

    void Start() => EventSystem.current.SetSelectedGameObject(startBtn.gameObject); // keyboard: arrows + Enter work from the start

    void OnDestroy() { if (square != null) Destroy(square); }

    void Update()
    {
        // hover look (plate, white label, arrow) only on the button under the mouse; after arrow-key input, on the keyboard selection
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (mouse != null && mouse.delta.ReadValue().sqrMagnitude > 0f) keyNav = false;
        if (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame)) keyNav = true;
        var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        var lit = keyNav ? sel : hovered;
        foreach (var m in menu)
        {
            bool on = lit == m.b.gameObject;
            m.t.color = on ? TextOn : TextIdle;
            if (m.arrow.activeSelf != on) m.arrow.SetActive(on);
            var sp = on ? btnHover : btnDefault;
            if (sp != null && m.plate.sprite != sp) m.plate.sprite = sp;
        }

        SoundFX.UpdateBgm(GameState.Start); // the BGM starts on the title (full volume, also after Pause > TITLE SCREEN)

        if (kb == null || starting) return;
        if (options.IsOpen) return; // the options screen handles its own keys (Cancel closes it)
        // keep a selection so arrow keys keep working after a mouse click on the background
        if (EventSystem.current.currentSelectedGameObject == null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame))
            EventSystem.current.SetSelectedGameObject(startBtn.gameObject);
    }

    // ---------- actions ----------

    void OnStart()
    {
        if (starting) return;
        SoundFX.UiConfirm();
        starting = true;
        StartCoroutine(StartRoutine());
    }

    IEnumerator StartRoutine()
    {
        for (float t = 0f; t < 0.4f; t += Time.unscaledDeltaTime)
        {
            fade.color = new Color(0f, 0f, 0f, t / 0.4f);
            yield return null;
        }
        fade.color = Color.black;
        TitleFlow.LoadMainAndStart();
    }

    void OpenOptions()
    {
        if (starting) return;
        column.SetActive(false);
        hovered = null; // the pointer-exit event may not arrive for a hidden button
        options.Open();
    }

    void OnOptionsClosed()
    {
        column.SetActive(true);
        EventSystem.current.SetSelectedGameObject(optionsBtn.gameObject);
    }

    void OnExit()
    {
        if (starting) return;
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------- layout ----------

    void Build()
    {
        var cgo = new GameObject("Title Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280, 720);
        scaler.matchWidthOrHeight = 0.5f;
        Transform root = cgo.transform;

        // left scrim art: dark on the left, fading out to the right, so the logo reads over the wall texture
        var scrim = Node("LeftScrim", root);
        scrim.anchorMin = Vector2.zero; scrim.anchorMax = new Vector2(0f, 1f); scrim.pivot = new Vector2(0f, 0.5f);
        scrim.offsetMin = scrim.offsetMax = Vector2.zero;
        var scrimImg = scrim.gameObject.AddComponent<Image>();
        scrimImg.sprite = Spr("Left scrim"); scrimImg.raycastTarget = false; scrimImg.enabled = scrimImg.sprite != null;
        var arf = scrim.gameObject.AddComponent<AspectRatioFitter>();
        arf.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth; arf.aspectRatio = 1520f / 1600f;

        // column: left edge at 80, vertically centred. Positions below are the visible (non-glow) top-left of each piece,
        // in canvas units from the column's top-left.
        var col = Node("Column", root);
        column = col.gameObject;
        col.anchorMin = col.anchorMax = new Vector2(0f, 0.5f); col.pivot = new Vector2(0f, 0.5f);
        col.anchoredPosition = new Vector2(80f, 0f); col.sizeDelta = new Vector2(460f, 500f); // content spans y -10..507

        // spacing follows the title mock-up (BREAKER fixed at 105)
        Place(col, "Title top mark", 12, 12, 0, -10);
        Place(col, "Title top tick", 0, 0, 48, -11);
        Place(col, "Title top tick-1", 0, 0, 56, -11);
        Place(col, "ORBIT", 44, 44, 0, 17);
        Place(col, "BREAKER", 48, 48, 0, 105);
        Place(col, "Title underline", 16, 16, 0, 188);
        for (int i = 0; i < 6; i++) Place(col, i == 0 ? "Underline tick" : "Underline tick-" + i, 0, 0, 318 + i * 14, 202);
        Place(col, "Underline end", 12, 12, 434, 190);

        startBtn = MenuButton(col, "START GAME", 244, OnStart);
        optionsBtn = MenuButton(col, "OPTIONS", 346, OpenOptions);
        if (GameUI.CanQuit) MenuButton(col, "EXIT|menu", 448, OnExit); // "|menu": 종료 (quit), not the exit door's 출구. Web: none (a page cannot quit)

        options = OptionsMenu.Create(root, square, OnOptionsClosed);

        // full-screen fade used when leaving for Main (drawn last = on top)
        fade = Node("Fade", root).gameObject.AddComponent<Image>();
        Stretch(fade.rectTransform, 0f, 0f, 1f, 1f);
        fade.sprite = square; fade.color = new Color(0f, 0f, 0f, 0f); fade.raycastTarget = false;
    }

    // ---------- widgets ----------

    RectTransform Node(string name, Transform parent)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        return rt;
    }

    static void Stretch(RectTransform rt, float x0, float y0, float x1, float y1)
    {
        rt.anchorMin = new Vector2(x0, y0); rt.anchorMax = new Vector2(x1, y1);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    static Sprite Spr(string n) => Resources.Load<Sprite>("UI/Title/" + n);

    // art piece at half size; (solidX, solidY) = where the visible part starts inside the png (past its glow margin)
    Image Place(RectTransform parent, string sprite, float solidX, float solidY, float x, float y)
    {
        var rt = Node(sprite, parent);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Spr(sprite); img.raycastTarget = false;
        if (img.sprite == null) { img.enabled = false; return img; }
        rt.sizeDelta = img.sprite.rect.size * ArtScale;
        rt.anchoredPosition = new Vector2(x - solidX * ArtScale, -(y - solidY * ArtScale));
        return img;
    }

    // rect = the visible plate (421x59); the plate art (glow, hover corner brackets) is a centred child that reaches past it
    Button MenuButton(RectTransform parent, string text, float y, UnityEngine.Events.UnityAction onClick)
    {
        var rt = Node(text.Split('|')[0], parent);
        rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f); rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(0f, -y); rt.sizeDelta = new Vector2(421f, 59f);

        var plate = Node("Plate", rt);
        plate.anchorMin = plate.anchorMax = plate.pivot = new Vector2(0.5f, 0.5f);
        plate.sizeDelta = new Vector2(922f, 198f) * ArtScale;
        var img = plate.gameObject.AddComponent<Image>();
        if (btnDefault == null) { btnDefault = Spr("BTN_Default"); btnHover = Spr("BTN_Hover"); }
        img.sprite = btnDefault; img.raycastTarget = false; // the glow margin must not count as "over the button"

        // invisible hit area = the visible plate only
        var hit = rt.gameObject.AddComponent<Image>();
        hit.sprite = square; hit.color = new Color(0f, 0f, 0f, 0f);

        var b = rt.gameObject.AddComponent<Button>();
        rt.gameObject.AddComponent<CursorTarget>(); // box button: the cursor turns into the crosshair over it
        b.targetGraphic = hit;
        b.transition = Selectable.Transition.None; // Update swaps the plate art: hover only while the pointer is over the button
        b.onClick.AddListener(onClick);
        b.onClick.AddListener(SoundFX.UiClick); // after the handler: its confirm wins (one menu sound per frame)
        var et = rt.gameObject.AddComponent<EventTrigger>();
        var enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
        enter.callback.AddListener(_ => { SoundFX.UiHover(); hovered = rt.gameObject; keyNav = false; if (!starting) EventSystem.current.SetSelectedGameObject(rt.gameObject); });
        et.triggers.Add(enter);
        var exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
        exit.callback.AddListener(_ => { if (hovered == rt.gameObject) hovered = null; });
        et.triggers.Add(exit);

        // arrow left of the label, shown only in the hover look
        var ar = Node("Arrow", rt);
        ar.anchorMin = ar.anchorMax = new Vector2(0f, 0.5f); ar.pivot = new Vector2(0.5f, 0.5f);
        ar.anchoredPosition = new Vector2(34f, 0f); ar.sizeDelta = new Vector2(56f, 64f) * ArtScale;
        var arImg = ar.gameObject.AddComponent<Image>();
        arImg.sprite = Spr("ARROW_Right"); arImg.raycastTarget = false; arImg.enabled = arImg.sprite != null;
        ar.gameObject.SetActive(false);

        var label = Node("Text", rt);
        Stretch(label, 0f, 0f, 1f, 1f);
        label.offsetMin = new Vector2(62f, 0f);
        var t = label.gameObject.AddComponent<Text>();
        UIFonts.Apply(t, text, true);
        t.fontSize = 22; t.color = TextIdle; t.alignment = TextAnchor.MiddleLeft; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.gameObject.AddComponent<LetterSpacing>().spacing = 4f;
        t.gameObject.AddComponent<KitTextCenter>(); // letters optically centred on the plate (BTN art is symmetric top/bottom)

        menu.Add((b, img, t, ar.gameObject));
        return b;
    }
}
