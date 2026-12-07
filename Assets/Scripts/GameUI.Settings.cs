using System;
using UnityEngine;
using UnityEngine.UI;

// Settings window (opened from the start and pause screens). Tabs are rows in BuildSettings: a later tab replaces
// its null builder with a method that adds rows via SettingsRow.
public partial class GameUI
{
    static readonly Color TabOn = new Color(0.075f, 0.588f, 0.910f, 1f), TabOff = new Color(0.059f, 0.090f, 0.165f, 0.85f);

    GameObject settingsO;
    readonly System.Collections.Generic.List<GameObject> confirms = new System.Collections.Generic.List<GameObject>();
    Text resText, fpsText;
    Image[] vsyncImgs;
    bool settingsOpen;
    int settingsTab;
    Image[] tabImgs, langImgs;
    Text[] tabTexts;
    GameObject[] tabPages;

    void BuildSettings(Transform root)
    {
        var card = Overlay(root, "SettingsOverlay", out settingsO, 560);
        Badge(card, "SETTINGS", C(0x38bdf8));
        Title(card, "Settings");

        string[] names = { "General", "Graphics", "Sound", "Keys" };
        Action<Transform>[] builders = { BuildGeneralTab, BuildGraphicsTab, null, null }; // null = "Coming soon" placeholder
        tabImgs = new Image[names.Length]; tabTexts = new Text[names.Length]; tabPages = new GameObject[names.Length];

        var tabRow = Node("Tabs", card);
        Layout<HorizontalLayoutGroup>(tabRow.gameObject, 6, 0, 0, TextAnchor.MiddleCenter, true);
        Size(tabRow.gameObject, -1, 40);
        Pad(card, 12);
        var pages = Node("Pages", card);
        Size(pages.gameObject, -1, 340);

        for (int i = 0; i < names.Length; i++)
        {
            int k = i;
            var b = MakeButton(tabRow, "Tab" + i, names[i], TabOff, C(0xe2e8f0), 14, () => SelectTab(k));
            Size(b.gameObject, -1, 40);
            b.GetComponent<LayoutElement>().flexibleWidth = 1f;
            tabImgs[i] = (Image)b.targetGraphic; tabTexts[i] = b.GetComponentInChildren<Text>();

            var page = Node("Page" + i, pages);
            Layout<VerticalLayoutGroup>(page.gameObject, 10, 4, 4, TextAnchor.UpperLeft, true);
            if (builders[i] != null) builders[i](page);
            else Size(Label(page, "Coming soon", 16, C(0x94a3b8), FontStyle.Bold, TextAnchor.MiddleCenter).gameObject, -1, 200);
            tabPages[i] = page.gameObject;
        }

        Pad(card, 16);
        var close = MakeButton(card, "SettingsClose", "Close", C(0x0f172a, 0.85f), C(0xe2e8f0), 14, CloseSettings);
        Size(close.gameObject, -1, 44);
        settingsO.SetActive(false);
    }

    // One row: a label on the left, a container on the right for the controls.
    RectTransform SettingsRow(Transform page, string en)
    {
        var row = Node("Row", page);
        Panel(row, C(0x1e293b, 0.55f), 12, true, C(0x94a3b8, 0.15f));
        Layout<HorizontalLayoutGroup>(row.gameObject, 10, 12, 0, TextAnchor.MiddleLeft);
        Size(row.gameObject, -1, 48);
        var l = Label(row, en, 14, C(0xe2e8f0), FontStyle.Bold);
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
        langImgs = new Image[langs.Length];
        for (int i = 0; i < langs.Length; i++)
        {
            int k = i;
            var b = MakeButton(right, "Lang" + i, langs[i], TabOff, C(0xf8fafc), 14, () => Loc.Set((Lang)k));
            Size(b.gameObject, 100, 36);
            langImgs[i] = (Image)b.targetGraphic;
        }

        ResetRow(page, "Reset general settings", "Reset general settings? The language goes back to English.", Loc.ResetGeneral);
    }

    // A "reset" row whose button opens an inline Yes/No box under it; Yes runs onYes.
    void ResetRow(Transform page, string rowLabel, string question, Action onYes)
    {
        var right = SettingsRow(page, rowLabel);
        var box = Node("ResetConfirm", page);
        var rb = MakeButton(right, "Reset", "Reset", C(0x0f172a, 0.85f), C(0xfda4af), 14, () => box.gameObject.SetActive(true));
        Size(rb.gameObject, 100, 36);
        Panel(box, C(0x1e293b, 0.55f), 12, true, C(0xf43f5e, 0.4f));
        Layout<VerticalLayoutGroup>(box.gameObject, 8, 14, 12, TextAnchor.UpperCenter, true);
        Label(box, question, 13, C(0xcbd5e1), FontStyle.Normal, TextAnchor.MiddleCenter);
        var yn = Node("YesNo", box);
        Layout<HorizontalLayoutGroup>(yn.gameObject, 10, 0, 0, TextAnchor.MiddleCenter);
        Size(yn.gameObject, -1, 38);
        var yes = MakeButton(yn, "ResetYes", "Yes", C(0xe11d48), Color.white, 14, () => { onYes(); box.gameObject.SetActive(false); RefreshSettingsVisual(); });
        var no = MakeButton(yn, "ResetNo", "No", C(0x0f172a, 0.85f), C(0xe2e8f0), 14, () => box.gameObject.SetActive(false));
        Size(yes.gameObject, 100, 36); Size(no.gameObject, 100, 36);
        confirms.Add(box.gameObject);
        box.gameObject.SetActive(false);
    }

    // "< value >" stepper in a row's controls; returns the value label.
    Text Stepper(Transform right, Action<int> step)
    {
        var l = MakeButton(right, "Prev", "<", TabOff, C(0xf8fafc), 14, () => { step(-1); RefreshSettingsVisual(); });
        var v = Label(right, "", 14, C(0xf8fafc), FontStyle.Bold, TextAnchor.MiddleCenter);
        var r = MakeButton(right, "Next", ">", TabOff, C(0xf8fafc), 14, () => { step(1); RefreshSettingsVisual(); });
        Size(l.gameObject, 36, 36); Size(v.gameObject, 110, 36); Size(r.gameObject, 36, 36);
        return v;
    }

    void BuildGraphicsTab(Transform page)
    {
        resText = Stepper(SettingsRow(page, "Resolution"), GraphicsSettings.StepRes);
        fpsText = Stepper(SettingsRow(page, "Frame limit (VSync off)"), GraphicsSettings.StepFps);

        var right = SettingsRow(page, "VSync");
        string[] opts = { "Off", "On" };
        vsyncImgs = new Image[2];
        for (int i = 0; i < 2; i++)
        {
            bool on = i == 1;
            var b = MakeButton(right, "VSync" + opts[i], opts[i], TabOff, C(0xf8fafc), 14, () => { GraphicsSettings.SetVSync(on); RefreshSettingsVisual(); });
            Size(b.gameObject, 70, 36);
            vsyncImgs[i] = (Image)b.targetGraphic;
        }

        ResetRow(page, "Reset graphics settings", "Reset graphics settings? Resolution goes back to the display's, no frame limit, VSync on.", GraphicsSettings.ResetAll);
    }

    void SelectTab(int i) { settingsTab = i; RefreshSettingsVisual(); }

    void OpenSettings()
    {
        settingsOpen = true;
        settingsO.SetActive(true);
        foreach (var c in confirms) c.SetActive(false);
        SelectTab(0);
    }

    void CloseSettings()
    {
        if (!settingsOpen) return;
        settingsOpen = false;
        settingsO.SetActive(false);
        if (player != null) player.HoldFire = true; // a click that closed the window must not fire the first shot
    }

    void RefreshSettingsVisual()
    {
        for (int i = 0; i < tabPages.Length; i++)
        {
            tabImgs[i].color = i == settingsTab ? TabOn : TabOff;
            tabTexts[i].color = i == settingsTab ? Color.white : C(0xe2e8f0);
            tabPages[i].SetActive(i == settingsTab);
        }
        resText.text = GraphicsSettings.Res.x + " x " + GraphicsSettings.Res.y;
        fpsText.text = GraphicsSettings.Fps < 0 ? Loc.T("Unlimited") : GraphicsSettings.Fps.ToString();
        vsyncImgs[0].color = GraphicsSettings.VSync ? TabOff : TabOn; vsyncImgs[1].color = GraphicsSettings.VSync ? TabOn : TabOff;
        for (int i = 0; i < langImgs.Length; i++) langImgs[i].color = (int)Loc.Current == i ? TabOn : TabOff;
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
