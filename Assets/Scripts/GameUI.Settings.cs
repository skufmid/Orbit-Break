using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Options window (opened from the start and pause screens), built from the UI kit to the "Options General - In game"
// mockup. Everything is placed in mockup pixels (MX/MY map them onto the panel), so the screen reads like the picture.
// General is the reference tab: changes are pending until APPLY, BACK discards them. A later tab replaces its null
// builder (Graphics still uses the older row layout and applies at once).
public partial class GameUI
{
    GameObject settingsO;
    readonly System.Collections.Generic.List<GameObject> confirms = new System.Collections.Generic.List<GameObject>();
    bool settingsOpen;
    int settingsTab;
    float setW; // content width of the settings panel
    KitHover[] tabKH;
    GameObject[] tabPages;
    Text resText, fpsText;
    Image vsyncImg;
    Text vsyncT;
    Selectable settingsClose; // the control selected when the window opens (the Language row)

    // General tab
    Lang optLang;                       // pending language, applied by APPLY
    Text langValT;
    Image[] langTicks;
    GameObject resetConfirm;
    Selectable langRow;
    float optScale, optTitleBottom;     // mockup px -> UI units, and the title plate's visible bottom (from the panel top)

    // Mockup "Options General - In game": title plate visible bottom at y 219, bottom plate visible top at y 668,
    // panel centre at x 622.5. Positions are centres, measured from the panel's top (y) and centre (x).
    float MX(float px) => (px - 622.5f) * optScale;
    float MY(float px) => optTitleBottom + (px - 219f) * optScale;
    static RectTransform At(string name, Transform parent, float x, float y, float w, float h) =>
        Rt(name, parent, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(x, -y), new Vector2(w, h));

    void BuildSettings(Transform root)
    {
        KitPanel(root, "SettingsOverlay", out settingsO, "OPTIONS", 660, out setW);
        var panel = settingsO.transform.Find("Panel");
        optScale = KitPanelSpace(660, out optTitleBottom, out _) / (668f - 219f);
        setW = 650 * optScale;

        // tabs: 145 x 37 px, from x 297 to 950, centred on y 265.5
        string[] names = { "GENERAL", "GRAPHICS", "SOUND", "CONTROLS" };
        Action<Transform>[] builders = { BuildGeneralTab, BuildGraphicsTab, null, null }; // null = "Coming soon" placeholder
        tabKH = new KitHover[names.Length]; tabPages = new GameObject[names.Length];
        float tabW = 145 * optScale, tabH = 37 * optScale, tabStep = (950f - 297f - 4 * 145f) / 3f + 145f; // equal gaps between the four tabs
        for (int i = 0; i < names.Length; i++)
        {
            int k = i;
            // TAB_* art: the visible tab is 296 x 76 of the 376 x 156 sprite
            var tb = At("Tab" + i, panel, MX(297 + 72.5f + i * tabStep), MY(265.5f), tabW * 376f / 296f, tabH * 156f / 76f);
            var img = KitImage(tb, "TAB_Default", true);
            var b = tb.gameObject.AddComponent<Button>();
            b.targetGraphic = img; b.transition = Selectable.Transition.None; b.onClick.AddListener(() => SelectTab(k));
            var t = OptText(tb, names[i], 12, KitText, TextAnchor.MiddleCenter, 0.12f);
            var kh = tb.gameObject.AddComponent<KitHover>();
            kh.img = img; kh.text = t; kh.selectOnHover = true;
            tabKH[i] = kh;
        }
        // divider under the tabs (y 306, x 290..955)
        Panel(At("Divider", panel, MX(622.5f), MY(306), 665 * optScale, 1), C(0x38bdf8, 0.22f), 0);

        for (int i = 0; i < names.Length; i++)
        {
            var page = Rt("Page" + i, panel, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            if (i == 0) BuildGeneralTab(page);
            else
            {
                // older tabs: a column of SettingsRow rows under the divider
                var rows = At("Rows", page, 0, (MY(322) + MY(580)) / 2, setW, MY(580) - MY(322));
                Layout<VerticalLayoutGroup>(rows.gameObject, 6, 0, 0, TextAnchor.UpperLeft, true);
                if (builders[i] != null) builders[i](rows);
                else Size(Label(rows, "Coming soon", 16, C(0x94a3b8), FontStyle.Bold, TextAnchor.MiddleCenter).gameObject, -1, 200);
            }
            tabPages[i] = page.gameObject;
        }

        // BACK / APPLY: 194 x 42 px, centres x 511 / 735, y 623
        var back = OptButton(panel, "BackBtn", "BACK", CloseSettings, MX(511), MY(623), false);
        var apply = OptButton(panel, "ApplyBtn", "APPLY", ApplyOptions, MX(735), MY(623), true);
        back.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnRight = apply, selectOnUp = langRow };
        apply.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnLeft = back, selectOnUp = langRow };
        var ln = langRow.navigation; ln.selectOnDown = apply; langRow.navigation = ln;

        // bottom plate: middle dot lit (this is the second of the menu screens' three dots)
        var plate = (RectTransform)panel.Find("BottomPlate");
        var dot = Rt("ActiveDot", plate, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0, 4f / 144f * plate.sizeDelta.y), Vector2.one * (18f / 380f * plate.sizeDelta.x));
        Panel(dot, C(0xe0f2fe), dot.sizeDelta.x * 0.5f);

        settingsO.SetActive(false);
    }

    // One-line label for the Options screen: tracking, letters centred in its box.
    Text OptText(Transform parent, string text, int size, Color col, TextAnchor align, float tracking)
    {
        var t = Label(parent, text, size, col, FontStyle.Bold, align);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        if (tracking != 0f) t.gameObject.AddComponent<KitLetterSpacing>().Em = tracking;
        t.gameObject.AddComponent<KitTextCenter>();
        return t;
    }

    // A left-aligned option label whose text starts at mockup x px, centred on mockup y py.
    Text OptLabel(Transform parent, string text, float px, float py, Color col)
    {
        var rt = At("Label", parent, MX(px) + 150, MY(py), 300, 12);
        return OptText(rt, text, 12, col, TextAnchor.MiddleLeft, 0.12f);
    }

    // BACK / APPLY: the kit button 9-sliced to a visible 194 x 42 px; APPLY uses the filled BTN_Primary.
    Button OptButton(Transform panel, string name, string text, UnityAction onClick, float x, float y, bool primary)
    {
        float visW = 194 * optScale, visH = 42 * optScale;
        string normal = primary ? "BTN_Primary" : "BTN_Default";
        float boxPx = primary ? 119f : 118f, marginPx = primary ? 40f : 39f, m = boxPx / visH; // sprite box height / margin, in px
        var rt = At(name, panel, x, y, visW + 2 * marginPx / m, visH + 2 * marginPx / m);
        var img = KitImage(rt, normal, true);
        img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = m;
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img; b.transition = Selectable.Transition.None;
        b.onClick.AddListener(onClick);
        var t = OptText(rt, text, 14, primary ? Color.white : KitText, TextAnchor.MiddleCenter, 0.15f);
        var kh = rt.gameObject.AddComponent<KitHover>();
        kh.img = img; kh.normal = K(normal); kh.hover = K("BTN_Hover"); kh.text = t;
        kh.textNormal = primary ? Color.white : KitText; kh.textHover = Color.white; kh.selectOnHover = true;
        return b;
    }

    // One row (ROW_Default, ROW_Hover on hover): a label on the left, a container on the right for the controls.
    RectTransform SettingsRow(Transform page, string en)
    {
        var row = Node("Row", page);
        var img = KitImage(row, "ROW_Default", true);
        img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 164f / 44f;
        var kh = row.gameObject.AddComponent<KitHover>();
        kh.img = img; kh.normal = K("ROW_Default"); kh.hover = K("ROW_Hover");
        Layout<HorizontalLayoutGroup>(row.gameObject, 10, 34, 0, TextAnchor.MiddleLeft);
        Size(row.gameObject, -1, 44);
        var l = Label(row, en, 13, C(0xe2e8f0), FontStyle.Bold);
        Size(l.gameObject, -1, -1);
        l.GetComponent<LayoutElement>().flexibleWidth = 1f;
        var right = Node("Controls", row);
        Layout<HorizontalLayoutGroup>(right.gameObject, 8, 0, 0, TextAnchor.MiddleRight);
        return right;
    }

    // General tab, as in the mockup: the Language row (< ENGLISH >, one tick per language under the value) and
    // "RESET GENERAL SETTINGS" with a small RESET button that asks first.
    void BuildGeneralTab(Transform page)
    {
        // Language row: visible frame 650 x 42 px (x 298..948, y 324..366). ROW art: frame 84 px high, 40 px margins.
        float visW = 650 * optScale, visH = 42 * optScale, m = 84f / visH;
        var row = At("LanguageRow", page, MX(623), MY(345), visW + 80f / m, visH + 80f / m);
        var img = KitImage(row, "ROW_Default", true);
        img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = m;
        var rowBtn = row.gameObject.AddComponent<Button>();
        rowBtn.targetGraphic = img; rowBtn.transition = Selectable.Transition.None;
        rowBtn.navigation = new Navigation { mode = Navigation.Mode.Explicit };
        langRow = rowBtn; settingsClose = rowBtn;
        var kh = row.gameObject.AddComponent<KitHover>();
        kh.img = img; kh.normal = K("ROW_Default"); kh.hover = K("ROW_Select"); kh.selectOnHover = true;

        OptLabel(page, "LANGUAGE", 335, 345, C(0xe2eef8));
        OptArrow(page, "ARROW_Left", MX(617), MY(344), () => StepLang(-1));
        OptArrow(page, "ARROW_Right", MX(925), MY(344), () => StepLang(1));
        langValT = OptText(At("LangValue", page, MX(772), MY(343), 220, 12), "", 12, C(0xe2eef8), TextAnchor.MiddleCenter, 0.12f);
        int n = Enum.GetValues(typeof(Lang)).Length;
        langTicks = new Image[n];
        float tw = 14 * optScale, gapT = 3 * optScale, x0 = MX(773) - (n * tw + (n - 1) * gapT) / 2 + tw / 2;
        for (int i = 0; i < n; i++) langTicks[i] = KitImage(At("Tick" + i, page, x0 + i * (tw + gapT), MY(354.5f), tw, 3 * optScale), "UL_TICK_OFF");

        // reset row: label at x 335, RESET button visible 116 x 28 px centred on x 874, y 401
        OptLabel(page, "RESET GENERAL SETTINGS", 335, 401, C(0x7f97ad));
        float bw = 116 * optScale, bh = 28 * optScale, bm = 62f / bh; // SMALLBTN: box 62 px high, 39 px margins
        var rb = At("ResetBtn", page, MX(874), MY(401), bw + 78f / bm, bh + 78f / bm);
        var rimg = KitImage(rb, "SMALLBTN_Default", true);
        rimg.type = Image.Type.Sliced; rimg.pixelsPerUnitMultiplier = bm;
        var reset = rb.gameObject.AddComponent<Button>();
        reset.targetGraphic = rimg; reset.transition = Selectable.Transition.None;
        reset.onClick.AddListener(() => resetConfirm.SetActive(true));
        var rt = OptText(rb, "RESET", 10, KitText, TextAnchor.MiddleCenter, 0.15f);
        var rkh = rb.gameObject.AddComponent<KitHover>();
        rkh.img = rimg; rkh.normal = K("SMALLBTN_Default"); rkh.hover = K("SMALLBTN_Hover"); rkh.text = rt;
        rkh.textNormal = KitText; rkh.textHover = Color.white; rkh.selectOnHover = true;
        reset.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = langRow };
        var ln = langRow.navigation; ln.selectOnDown = reset; langRow.navigation = ln;

        // the confirm box under it
        var box = At("ResetConfirm", page, 0, MY(475), 560 * optScale, 100 * optScale);
        Panel(box, C(0x0a1a2a, 0.95f), 8, true, C(0xf43f5e, 0.4f));
        Layout<VerticalLayoutGroup>(box.gameObject, 8, 14, 10, TextAnchor.MiddleCenter, true);
        Label(box, "Reset general settings? The language goes back to English.", 12, C(0xcbd5e1), FontStyle.Normal, TextAnchor.MiddleCenter);
        var yn = Node("YesNo", box);
        Layout<HorizontalLayoutGroup>(yn.gameObject, 10, 0, 0, TextAnchor.MiddleCenter);
        Size(yn.gameObject, -1, 34);
        SmallBtn(yn, "ResetYes", "Yes", () => { Loc.ResetGeneral(); optLang = Loc.Current; resetConfirm.SetActive(false); RefreshSettingsVisual(); }, 100, 34, 13);
        SmallBtn(yn, "ResetNo", "No", () => resetConfirm.SetActive(false), 100, 34, 13);
        resetConfirm = box.gameObject;
        confirms.Add(resetConfirm);
        resetConfirm.SetActive(false);
    }

    // < > arrows of a stepper: ARROW art, visible triangle 12 x 14 px (26 x 34 of the 56 x 64 sprite).
    void OptArrow(Transform parent, string sprite, float x, float y, UnityAction onClick)
    {
        var rt = At(sprite, parent, x, y, 12 * optScale * 56f / 26f, 14 * optScale * 64f / 34f);
        var img = KitImage(rt, sprite, true);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img; b.onClick.AddListener(onClick);
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.colors = new ColorBlock { normalColor = KitSky, highlightedColor = Color.white, pressedColor = new Color(0.6f, 0.7f, 0.8f), selectedColor = KitSky, disabledColor = Color.gray, colorMultiplier = 1f, fadeDuration = 0.08f };
    }

    void StepLang(int d)
    {
        int n = Enum.GetValues(typeof(Lang)).Length;
        optLang = (Lang)(((int)optLang + d + n) % n);
        RefreshSettingsVisual();
    }

    // APPLY: commit the pending General settings (the window stays open).
    void ApplyOptions()
    {
        if (optLang != Loc.Current) Loc.Set(optLang); // Loc.Changed -> RefreshLoc re-translates everything
        RefreshSettingsVisual();
    }

    // Left/Right on the selected Language row step the language (the row has no left/right neighbours).
    void OptionsKeys(Keyboard kb)
    {
        if (kb == null || EventSystem.current == null || langRow == null || EventSystem.current.currentSelectedGameObject != langRow.gameObject) return;
        if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) StepLang(-1);
        else if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) StepLang(1);
    }

    // A "reset" row whose button opens an inline Yes/No box under it; Yes runs onYes.
    void ResetRow(Transform page, string rowLabel, string question, Action onYes)
    {
        var right = SettingsRow(page, rowLabel);
        var box = Node("ResetConfirm", page);
        var rb = SmallBtn(right, "Reset", "Reset", () => box.gameObject.SetActive(true), 104, 34, 13);
        rb.GetComponent<KitHover>().textNormal = C(0xfda4af);
        Panel(box, C(0x1e293b, 0.55f), 10, true, C(0xf43f5e, 0.4f));
        Layout<VerticalLayoutGroup>(box.gameObject, 8, 14, 10, TextAnchor.UpperCenter, true);
        Label(box, question, 12, C(0xcbd5e1), FontStyle.Normal, TextAnchor.MiddleCenter);
        var yn = Node("YesNo", box);
        Layout<HorizontalLayoutGroup>(yn.gameObject, 10, 0, 0, TextAnchor.MiddleCenter);
        Size(yn.gameObject, -1, 38);
        SmallBtn(yn, "ResetYes", "Yes", () => { onYes(); box.gameObject.SetActive(false); RefreshSettingsVisual(); }, 100, 34, 13);
        SmallBtn(yn, "ResetNo", "No", () => box.gameObject.SetActive(false), 100, 34, 13);
        confirms.Add(box.gameObject);
        box.gameObject.SetActive(false);
    }

    Button ArrowBtn(Transform parent, string sprite, UnityAction onClick)
    {
        var rt = Node("Arrow", parent);
        var img = KitImage(rt, sprite, true);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img; b.onClick.AddListener(onClick);
        b.colors = new ColorBlock { normalColor = KitSky, highlightedColor = Color.white, pressedColor = new Color(0.6f, 0.7f, 0.8f), selectedColor = Color.white, disabledColor = Color.gray, colorMultiplier = 1f, fadeDuration = 0.08f };
        Size(rt.gameObject, 26, 30);
        return b;
    }

    // "< value >" stepper in a row's controls; returns the value label.
    Text Stepper(Transform right, Action<int> step)
    {
        ArrowBtn(right, "ARROW_Left", () => { step(-1); RefreshSettingsVisual(); });
        var v = Label(right, "", 13, C(0xf8fafc), FontStyle.Bold, TextAnchor.MiddleCenter);
        Size(v.gameObject, 120, 34);
        ArrowBtn(right, "ARROW_Right", () => { step(1); RefreshSettingsVisual(); });
        return v;
    }

    void BuildGraphicsTab(Transform page)
    {
        resText = Stepper(SettingsRow(page, "Resolution"), GraphicsSettings.StepRes);
        fpsText = Stepper(SettingsRow(page, "Frame limit (VSync off)"), GraphicsSettings.StepFps);

        var right = SettingsRow(page, "VSync");
        var tg = Node("Toggle", right);
        vsyncImg = KitImage(tg, "TOGGLE_On", true);
        var tb = tg.gameObject.AddComponent<Button>();
        tb.targetGraphic = vsyncImg; tb.transition = Selectable.Transition.None;
        tb.onClick.AddListener(() => { GraphicsSettings.SetVSync(!GraphicsSettings.VSync); RefreshSettingsVisual(); });
        Size(tg.gameObject, 62, 42);
        vsyncT = Label(tg, "On", 12, Color.white, FontStyle.Bold, TextAnchor.MiddleCenter);

        ResetRow(page, "Reset graphics settings", "Reset graphics settings? Resolution goes back to the display's, no frame limit, VSync on.", GraphicsSettings.ResetAll);
    }

    void SelectTab(int i) { settingsTab = i; RefreshSettingsVisual(); }

    void OpenSettings()
    {
        settingsOpen = true;
        startO.SetActive(false); pauseO.SetActive(false); // the settings window replaces the menu it was opened from
        settingsO.SetActive(true);
        foreach (var c in confirms) c.SetActive(false);
        optLang = Loc.Current; // pending changes start from the live settings
        SelectTab(0);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(settingsClose.gameObject);
    }

    void CloseSettings()
    {
        if (!settingsOpen) return;
        settingsOpen = false;
        settingsO.SetActive(false);
        startO.SetActive(shown == GameState.Start); pauseO.SetActive(shown == GameState.Paused);
        SelectFirst();
        if (player != null) player.HoldFire = true; // a click that closed the window must not fire the first shot
    }

    void RefreshSettingsVisual()
    {
        for (int i = 0; i < tabPages.Length; i++)
        {
            bool on = i == settingsTab;
            var kh = tabKH[i];
            kh.normal = K(on ? "TAB_Active" : "TAB_Default"); kh.hover = K(on ? "TAB_Active" : "TAB_Hover");
            kh.textNormal = on ? Color.white : KitText; kh.textHover = Color.white;
            kh.Refresh();
            tabPages[i].SetActive(on);
        }
        resText.text = GraphicsSettings.Res.x + " x " + GraphicsSettings.Res.y;
        fpsText.text = GraphicsSettings.Fps < 0 ? Loc.T("Unlimited") : GraphicsSettings.Fps.ToString();
        vsyncImg.sprite = K(GraphicsSettings.VSync ? "TOGGLE_On" : "TOGGLE_Off");
        vsyncT.text = Loc.T(GraphicsSettings.VSync ? "On" : "Off");
        langValT.text = optLang == Lang.Ko ? "한국어" : "ENGLISH";
        for (int i = 0; i < langTicks.Length; i++) langTicks[i].sprite = K(i == (int)optLang ? "UL_TICK_ON" : "UL_TICK_OFF");
    }

    // Language changed (or reset): re-apply every translated text.
    void RefreshLoc()
    {
        foreach (var (t, ko) in tr) if (t != null && Loc.Has(ko)) t.text = Loc.T(ko);
        muteT.text = Loc.T(SoundFX.Muted ? "♪ Muted" : "♪ Sound");
        lastExit = null; // Update rebuilds the exit text
        if (gm != null && gm.State == GameState.GameOver && lastReason != null) finalReason.text = Loc.T(lastReason);
        if (debugStageT != null) ShiftDebugStage(0);
        RefreshSettingsVisual();
    }
}
