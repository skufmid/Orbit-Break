using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Settings window (opened from the start and pause screens), built from the UI kit. Tabs are rows in BuildSettings:
// a later tab replaces its null builder with a method that adds rows via SettingsRow.
public partial class GameUI
{
    GameObject settingsO;
    readonly System.Collections.Generic.List<GameObject> confirms = new System.Collections.Generic.List<GameObject>();
    bool settingsOpen;
    int settingsTab;
    float setW; // content width of the settings panel
    KitHover[] tabKH, langKH;
    GameObject[] tabPages;
    Text resText, fpsText;
    Image vsyncImg;
    Text vsyncT;
    Button settingsClose;

    void BuildSettings(Transform root)
    {
        var card = KitPanel(root, "SettingsOverlay", out settingsO, "SETTINGS", 780, out setW);

        string[] names = { "General", "Graphics", "Sound", "Keys" };
        Action<Transform>[] builders = { BuildGeneralTab, BuildGraphicsTab, null, null }; // null = "Coming soon" placeholder
        tabKH = new KitHover[names.Length]; tabPages = new GameObject[names.Length];

        var tabRow = Node("Tabs", card);
        Layout<HorizontalLayoutGroup>(tabRow.gameObject, 6, 0, 0, TextAnchor.MiddleCenter);
        Size(tabRow.gameObject, setW, 48);
        Pad(card, 8);
        var pages = Node("Pages", card);
        Size(pages.gameObject, setW, 292);

        for (int i = 0; i < names.Length; i++)
        {
            int k = i;
            var tb = Node("Tab" + i, tabRow);
            var img = KitImage(tb, "TAB_Default", true);
            var b = tb.gameObject.AddComponent<Button>();
            b.targetGraphic = img; b.transition = Selectable.Transition.None; b.onClick.AddListener(() => SelectTab(k));
            Size(tb.gameObject, 132, 48);
            var t = Label(tb, names[i], 13, KitText, FontStyle.Bold, TextAnchor.MiddleCenter);
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            var kh = tb.gameObject.AddComponent<KitHover>();
            kh.img = img; kh.text = t; kh.selectOnHover = true;
            tabKH[i] = kh;

            var page = Node("Page" + i, pages);
            Layout<VerticalLayoutGroup>(page.gameObject, 6, 0, 0, TextAnchor.UpperLeft, true);
            if (builders[i] != null) builders[i](page);
            else Size(Label(page, "Coming soon", 16, C(0x94a3b8), FontStyle.Bold, TextAnchor.MiddleCenter).gameObject, -1, 200);
            tabPages[i] = page.gameObject;
        }

        Pad(card, 8);
        settingsClose = KitBtn(card, "SettingsClose", "CLOSE", CloseSettings, 300, 64);
        settingsO.SetActive(false);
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

    void BuildGeneralTab(Transform page)
    {
        var right = SettingsRow(page, "Language");
        string[] langs = { "English", "한국어" };
        langKH = new KitHover[langs.Length];
        for (int i = 0; i < langs.Length; i++)
        {
            int k = i;
            var b = SmallBtn(right, "Lang" + i, langs[i], () => Loc.Set((Lang)k), 104, 34, 13);
            langKH[i] = b.GetComponent<KitHover>();
        }

        ResetRow(page, "Reset general settings", "Reset general settings? The language goes back to English.", Loc.ResetGeneral);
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
        for (int i = 0; i < langKH.Length; i++)
        {
            bool on = (int)Loc.Current == i;
            langKH[i].normal = K(on ? "SMALLBTN_Hover" : "SMALLBTN_Default");
            langKH[i].textNormal = on ? Color.white : KitText;
            langKH[i].Refresh();
        }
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
