using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Left/Right on a selected Options row: what it steps (a stepper's value, a slider by 5, a toggle).
public class OptRowKeys : MonoBehaviour { public Action<int> step; }

// Options window (opened from the start and pause screens), built from the UI kit to the "Options ... - In game"
// mockups. Everything is placed in General-mockup pixels (MX/MY map them onto the panel), so the screen reads like the
// picture. Every tab is a column of rows in the General design: rows start at y 345, 56 px apart (closer when a tab has
// more rows), the last one is the tab's RESET. All changes are pending until APPLY; BACK discards them.
public partial class GameUI
{
    GameObject settingsO;
    readonly List<GameObject> confirms = new List<GameObject>();
    readonly List<Action> optRefresh = new List<Action>(); // re-draw each control from the pending values
    bool settingsOpen;
    int settingsTab;
    KitHover[] tabKH;
    GameObject[] tabPages;
    Selectable[] tabFirst, tabLast;  // a tab's first row (selected when it opens) and its last control

    // pending values: loaded from the live settings when the window opens, written by APPLY
    Lang optLang;
    int optRes, optFps; bool optVsync;
    bool optHitFlash, optHitSquash, optPlayerSquash, optJumpDust, optRecoil; // game feel (General tab)
    int optBgm, optSfx, optUi, optSteps; bool optMuteBg;
    int[][] optKeys;                    // KeyBindings lists per GameAction

    // rebinding: the action waiting for a key, the frame it started (that frame's Enter/click is not the new key)
    GameAction? capturing;
    int captureFrame;
    GameObject captureBlock;            // swallows clicks on the window while a key is being captured
    readonly List<KeySlot> keySlots = new List<KeySlot>();
    class KeyArt { public RectTransform rt; public Image img, icon; public Text text; }
    class KeySlot { public GameAction action; public OptRow row; public KeyArt[] keys; public Text tag; public bool active; }

    float optScale, optTitleBottom;     // mockup px -> UI units, and the title plate's visible bottom (from the panel top)

    // Mockup "Options General - In game": title plate visible bottom at y 219, bottom plate visible top at y 668,
    // panel centre at x 622.5. Positions are centres, measured from the panel's top (y) and centre (x).
    float MX(float px) => (px - 622.5f) * optScale;
    float MY(float px) => optTitleBottom + (px - 219f) * optScale;
    static RectTransform At(string name, Transform parent, float x, float y, float w, float h) =>
        Rt(name, parent, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(x, -y), new Vector2(w, h));

    // ---------- window ----------

    void BuildSettings(Transform root)
    {
        KitPanel(root, "SettingsOverlay", out settingsO, "OPTIONS", 660, out _);
        var panel = settingsO.transform.Find("Panel");
        settingsGroup = settingsO.AddComponent<CanvasGroup>();
        blurImg = Node("BlurBackdrop", settingsO.transform).gameObject.AddComponent<RawImage>(); // over the dim, under the window
        blurImg.transform.SetAsFirstSibling();
        blurImg.raycastTarget = false; blurImg.color = BlurTint; blurImg.enabled = false;
        optScale = KitPanelSpace(660, out optTitleBottom, out _) / (668f - 219f);

        // tabs: 145 x 37 px, from x 297 to 950, centred on y 265.5
        string[] names = { "GENERAL", "GRAPHICS", "SOUND", "CONTROLS" };
        Action<Transform>[] builders = { BuildGeneralTab, BuildGraphicsTab, BuildSoundTab, BuildControlsTab };
        tabKH = new KitHover[names.Length]; tabPages = new GameObject[names.Length]; tabFirst = new Selectable[names.Length]; tabLast = new Selectable[names.Length];
        float tabW = 145 * optScale, tabH = 37 * optScale, tabStep = (950f - 297f - 4 * 145f) / 3f + 145f; // equal gaps
        for (int i = 0; i < names.Length; i++)
        {
            int k = i;
            // TAB_* art: the visible tab is 296 x 76 of the 376 x 156 sprite
            var tb = At("Tab" + i, panel, MX(297 + 72.5f + i * tabStep), MY(265.5f), tabW * 376f / 296f, tabH * 156f / 76f);
            var img = KitImage(tb, "TAB_Default", true);
            var b = tb.gameObject.AddComponent<Button>();
            tb.gameObject.AddComponent<CursorTarget>(); // box button: the cursor turns into the crosshair over it
            b.targetGraphic = img; b.transition = Selectable.Transition.None; b.onClick.AddListener(() => { SoundFX.UiClick(); SelectTab(k); });
            b.navigation = new Navigation { mode = Navigation.Mode.Horizontal };
            var t = UseBold(OptText(tb, names[i], 12, KitText, TextAnchor.MiddleCenter, 0.12f)); // tab names: Bold
            var kh = tb.gameObject.AddComponent<KitHover>();
            kh.img = img; kh.text = t; kh.selectOnHover = true;
            tabKH[i] = kh;
        }
        // divider under the tabs (y 306, x 290..955)
        Panel(At("Divider", panel, MX(622.5f), MY(306), 665 * optScale, 1), C(0x38bdf8, 0.22f), 0);

        for (int i = 0; i < names.Length; i++)
        {
            var page = Rt("Page" + i, panel, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            optPage = i;
            builders[i](page);
            tabPages[i] = page.gameObject;
        }

        // BACK / APPLY: 194 x 42 px, centres x 511 / 735, y 623
        OptButton(panel, "BackBtn", "BACK", CloseSettings, MX(511), MY(623), false);
        var apply = OptButton(panel, "ApplyBtn", "APPLY", ApplyOptions, MX(735), MY(623), false); // like BACK: lit only on hover / selection
        foreach (var last in tabLast) { var n = last.navigation; n.selectOnDown = apply; last.navigation = n; } // Down from a tab's RESET


        captureBlock = Node("CaptureBlock", settingsO.transform).gameObject;
        var blk = captureBlock.AddComponent<Image>(); blk.color = new Color(0, 0, 0, 0); blk.raycastTarget = true;
        captureBlock.SetActive(false);
        optKeys = KeyBindings.GetAll();

        settingsO.SetActive(false);
    }

    // ---------- tabs ----------

    void BuildGeneralTab(Transform page)
    {
        var rows = new OptRows(this, page, 7);
        var row = rows.Row("LANGUAGE", d => StepLang(d));
        Stepper(row, () => optLang == Lang.Ko ? "한국어" : "ENGLISH", () => (int)optLang, () => Enum.GetValues(typeof(Lang)).Length, StepLang);
        // game feel effects (FeelSettings), each on / off
        Toggle(rows.Row("HIT FLASH", d => optHitFlash = d > 0), () => optHitFlash, v => optHitFlash = v);
        Toggle(rows.Row("HIT SQUASH", d => optHitSquash = d > 0), () => optHitSquash, v => optHitSquash = v);
        Toggle(rows.Row("PLAYER SQUASH", d => optPlayerSquash = d > 0), () => optPlayerSquash, v => optPlayerSquash = v);
        Toggle(rows.Row("JUMP DUST", d => optJumpDust = d > 0), () => optJumpDust, v => optJumpDust = v);
        Toggle(rows.Row("GUN RECOIL", d => optRecoil = d > 0), () => optRecoil, v => optRecoil = v);
        rows.Reset("RESET GENERAL SETTINGS", "Reset general settings? The language goes back to English and every effect turns on.",
            () => { Loc.ResetGeneral(); optLang = Loc.Current; FeelSettings.ResetAll(); LoadFeelPending(); });
    }

    void BuildGraphicsTab(Transform page)
    {
        var rows = new OptRows(this, page, 4);
        Action<int> res = d => optRes = Mathf.Clamp(optRes + d, 0, GraphicsSettings.Resolutions.Count - 1);
        Stepper(rows.Row("RESOLUTION", res), () => { var r = GraphicsSettings.Resolutions[optRes]; return r.x + " x " + r.y; },
            () => optRes, () => GraphicsSettings.Resolutions.Count, res);
        Action<int> fps = d => optFps = Mathf.Clamp(optFps + d, 0, GraphicsSettings.FpsOptions.Length - 1);
        Stepper(rows.Row("FRAME RATE", fps), () => { int f = GraphicsSettings.FpsOptions[optFps]; return f < 0 ? Loc.T("UNLIMITED") : f + " FPS"; },
            () => optFps, () => GraphicsSettings.FpsOptions.Length, fps);
        Toggle(rows.Row("V-SYNC", d => optVsync = d > 0), () => optVsync, v => optVsync = v);
        rows.Reset("RESET GRAPHICS", "Reset graphics settings? Resolution goes back to the display's, no frame limit, VSync on.",
            () => { GraphicsSettings.ResetAll(); LoadGraphicsPending(); });
    }

    void BuildSoundTab(Transform page)
    {
        var rows = new OptRows(this, page, 6);
        Slider(rows.Row("BGM", d => optBgm = Mathf.Clamp(optBgm + 5 * d, 0, 100)), () => optBgm, v => optBgm = v);
        Slider(rows.Row("SFX", d => optSfx = Mathf.Clamp(optSfx + 5 * d, 0, 100)), () => optSfx, v => optSfx = v);
        Slider(rows.Row("UI SOUND", d => optUi = Mathf.Clamp(optUi + 5 * d, 0, 100)), () => optUi, v => optUi = v);
        Slider(rows.Row("FOOTSTEPS", d => optSteps = Mathf.Clamp(optSteps + 5 * d, 0, 100)), () => optSteps, v => optSteps = v);
        Toggle(rows.Row("MUTE IN BACKGROUND", d => optMuteBg = d > 0), () => optMuteBg, v => optMuteBg = v);
        rows.Reset("RESET SOUND", "Reset sound settings? Volumes go back to BGM 70, SFX 85, UI 60, footsteps 50, mute in background on.",
            () => { SoundSettings.ResetAll(); LoadSoundPending(); });
    }

    // Controls: one key slot per GameAction. Click a row (or Enter on it) and press the new key or mouse button; Esc
    // cancels. A key already used by another action swaps with it. RESET puts back the original keys.
    void BuildControlsTab(Transform page)
    {
        var rows = new OptRows(this, page, 7);
        string[] labels = { "MOVE LEFT", "MOVE RIGHT", "JUMP", "DROP DOWN", "FIRE", "CANCEL / MENU" };
        for (int i = 0; i < labels.Length; i++)
        {
            var a = (GameAction)i;
            var row = rows.Row(labels[i], null);
            row.rt.GetComponent<Button>().onClick.AddListener(() => { SoundFX.UiClick(); BeginCapture(a); });
            KeySlotFor(row, a);
        }
        rows.Reset("RESET KEY BINDINGS", "Reset key bindings to the defaults?", () => { KeyBindings.ResetAll(); optKeys = KeyBindings.GetAll(); });
    }

    // ---------- rows ----------

    int optPage; // the tab being built

    // A tab's column of rows, General style: centres from y 345, 56 px apart, or closer so that the last (the RESET row)
    // sits at y 569 at most (12 px above BACK / APPLY); the frame is 42 px high, less when the rows are closer.
    class OptRows
    {
        readonly GameUI ui; readonly Transform page; readonly float pitch, frameH; int next; Selectable prev;
        public OptRows(GameUI ui, Transform page, int count)
        {
            this.ui = ui; this.page = page;
            pitch = count <= 1 ? 56f : Mathf.Min(56f, (569f - 345f) / (count - 1));
            frameH = Mathf.Min(42f, pitch - 4f);
        }
        float NextY() => 345f + pitch * next++;

        // A selectable row: ROW_Default (an underline), ROW_Select when hovered or selected. step = Left/Right on it.
        public OptRow Row(string label, Action<int> step)
        {
            float cy = NextY();
            var r = ui.RowFrame(page, cy, frameH);
            ui.OptLabel(r, label, 335, cy, C(0xe2eef8));
            if (step != null) r.gameObject.AddComponent<OptRowKeys>().step = d => { step(d); ui.RefreshSettingsVisual(); };
            Link(r.GetComponent<Selectable>());
            return new OptRow { rt = r, cy = cy, frameH = frameH };
        }

        // The RESET row: a dim label and a small RESET button that asks first (confirm box over the page).
        public void Reset(string label, string question, Action onYes)
        {
            float cy = NextY();
            ui.OptLabel(At("ResetRow", page, ui.MX(623), ui.MY(cy), 1, 1), label, 335, cy, C(0x7f97ad));
            Link(ui.ResetButton(page, cy, question, onYes));
        }

        void Link(Selectable s)
        {
            if (prev == null) ui.tabFirst[ui.optPage] = s;
            else
            {
                var n = prev.navigation; n.selectOnDown = s; prev.navigation = n;
                var m = s.navigation; m.selectOnUp = prev; s.navigation = m;
            }
            prev = s;
            ui.tabLast[ui.optPage] = s;
        }
    }

    struct OptRow { public RectTransform rt; public float cy, frameH; }

    // A child of a row, placed at mockup (px, py) like everything else.
    RectTransform In(OptRow row, string name, float px, float py, float w, float h) => In(row.rt, row.cy, name, px, py, w, h);
    RectTransform In(RectTransform row, float rowCy, string name, float px, float py, float w, float h) =>
        Rt(name, row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(MX(px) - MX(623), MY(rowCy) - MY(py)), new Vector2(w, h));

    // Row frame: visible 650 px wide (x 298..948), frameH high, centred on y cy. ROW art: frame 84 px high, 40 px margins.
    RectTransform RowFrame(Transform page, float cy, float frameH)
    {
        float visW = 650 * optScale, visH = frameH * optScale, m = 84f / visH;
        var row = At("Row", page, MX(623), MY(cy), visW + 80f / m, visH + 80f / m);
        var img = KitImage(row, "ROW_Default", true);
        img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = m;
        var b = row.gameObject.AddComponent<Button>();
        b.targetGraphic = img; b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.Explicit };
        var kh = row.gameObject.AddComponent<KitHover>();
        kh.img = img; kh.normal = K("ROW_Default"); kh.hover = K("ROW_Select"); kh.selectOnHover = true;
        return row;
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

    // A left-aligned option label whose text starts at mockup x px, centred on mockup y py (parent: a row centred on py).
    Text OptLabel(RectTransform row, string text, float px, float py, Color col) =>
        UseBold(OptText(In(row, py, "Label", px + 160, py, 320 * optScale, 12), text, 12, col, TextAnchor.MiddleLeft, 0.12f));

    // ---------- controls ----------

    // "< value >" with ticks under the value: one per choice (up to 5), else three (first / middle / last position).
    void Stepper(OptRow row, Func<string> text, Func<int> index, Func<int> count, Action<int> step)
    {
        OptArrow(row, "ARROW_Left", 617, () => { step(-1); RefreshSettingsVisual(); });
        OptArrow(row, "ARROW_Right", 925, () => { step(1); RefreshSettingsVisual(); });
        var v = UseBold(OptText(In(row, "Value", 772, row.cy - 2, 220, 12), "", 12, C(0xe2eef8), TextAnchor.MiddleCenter, 0.12f));
        var ticks = new Image[5];
        float tw = 14 * optScale, gap = 3 * optScale;
        for (int i = 0; i < ticks.Length; i++) ticks[i] = KitImage(In(row, "Tick" + i, 773, row.cy + 9.5f, tw, 3 * optScale), "UL_TICK_OFF");
        optRefresh.Add(() =>
        {
            v.text = text();
            int n = count(), at = index(), shown = n <= 5 ? n : 3, lit = n <= 5 ? at : at <= 0 ? 0 : at >= n - 1 ? 2 : 1;
            float x0 = -(shown * tw + (shown - 1) * gap) / 2 + tw / 2;
            for (int i = 0; i < ticks.Length; i++)
            {
                ticks[i].gameObject.SetActive(i < shown);
                var p = ticks[i].rectTransform.anchoredPosition; p.x = MX(773) - MX(623) + x0 + i * (tw + gap); ticks[i].rectTransform.anchoredPosition = p;
                ticks[i].sprite = K(i == lit ? "UL_TICK_ON" : "UL_TICK_OFF");
            }
        });
    }

    // < > arrow: ARROW art, visible triangle 12 x 14 px (26 x 34 of the 56 x 64 sprite).
    void OptArrow(OptRow row, string sprite, float px, UnityAction onClick)
    {
        var rt = In(row, sprite, px, row.cy - 1, 12 * optScale * 56f / 26f, 14 * optScale * 64f / 34f);
        var img = KitImage(rt, sprite, true);
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img; b.onClick.AddListener(onClick); b.onClick.AddListener(SoundFX.UiClick);
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.colors = new ColorBlock { normalColor = KitSky, highlightedColor = Color.white, pressedColor = new Color(0.6f, 0.7f, 0.8f), selectedColor = KitSky, disabledColor = Color.gray, colorMultiplier = 1f, fadeDuration = 0.08f };
    }

    // OFF | ON: two TOGGLE boxes, 57 x 26 px each, ending at x 931; the chosen one is TOGGLE_On.
    void Toggle(OptRow row, Func<bool> get, Action<bool> set)
    {
        var imgs = new Image[2]; var texts = new Text[2];
        float w = 57 * optScale, h = 26 * optScale;
        for (int i = 0; i < 2; i++)
        {
            bool on = i == 1;
            // TOGGLE art: box 118 x 58 of the 196 x 136 sprite
            var rt = In(row, on ? "On" : "Off", on ? 902.5f : 844f, row.cy, w * 196f / 118f, h * 136f / 58f);
            imgs[i] = KitImage(rt, "TOGGLE_Off", true);
            var b = rt.gameObject.AddComponent<Button>();
            rt.gameObject.AddComponent<CursorTarget>(); // box button: the cursor turns into the crosshair over it
            b.targetGraphic = imgs[i]; b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => { SoundFX.UiClick(); set(on); RefreshSettingsVisual(); });
            texts[i] = UseBold(OptText(rt, on ? "ON" : "OFF", 10, KitText, TextAnchor.MiddleCenter, 0.12f));
        }
        optRefresh.Add(() =>
        {
            bool v = get();
            for (int i = 0; i < 2; i++)
            {
                bool lit = (i == 1) == v;
                imgs[i].sprite = K(lit ? "TOGGLE_On" : "TOGGLE_Off");
                texts[i].color = lit ? Color.white : C(0x7f97ad);
            }
        });
    }

    // Volume bar: 20 segments (x 607..864, 11 x 13.6 px each), the value right-aligned at x 931. A click on segment i
    // sets (i + 1) * 5; clicking the first one again when it is the only one lit sets 0.
    void Slider(OptRow row, Func<int> get, Action<int> set)
    {
        var segs = new Image[20];
        float sw = 11 * optScale, sh = 13.6f * optScale, pitch = (864f - 607f - 11f) / 19f;
        for (int i = 0; i < segs.Length; i++)
        {
            int k = i;
            // SLIDER_Seg art: box 20 x 24 of the 52 x 56 sprite
            var rt = In(row, "Seg" + i, 607 + 5.5f + i * pitch, row.cy, sw * 52f / 20f, sh * 56f / 24f);
            segs[i] = KitImage(rt, "SLIDER_Seg_Off", true);
            var b = rt.gameObject.AddComponent<Button>();
            b.targetGraphic = segs[i]; b.transition = Selectable.Transition.None;
            b.navigation = new Navigation { mode = Navigation.Mode.None };
            b.onClick.AddListener(() => { SoundFX.UiClick(); set(k == 0 && get() == 5 ? 0 : (k + 1) * 5); RefreshSettingsVisual(); });
        }
        var v = UseBold(OptText(In(row, "Value", 901, row.cy, 60 * optScale, 12), "", 12, C(0xe2eef8), TextAnchor.MiddleRight, 0.06f));
        optRefresh.Add(() =>
        {
            int val = get();
            for (int i = 0; i < segs.Length; i++) segs[i].sprite = K((i + 1) * 5 <= val ? "SLIDER_Seg_On" : "SLIDER_Seg_Off");
            v.text = val.ToString();
        });
    }

    // Key slot (UI_png_v2/Tutorial art), right edge at x 926, about 30 px high; it shows the action's first input
    // (JUMP: its first two, e.g. SPACE  W, 6 px apart):
    //   a letter or digit, or an arrow icon: the square key (TUT_Key)
    //   SPACE, ESC, ENTER, ... and "PRESS A KEY": the wide key (TUT_Space), 9-sliced to the text
    //   the left mouse button: the mouse with its left button lit (TUT_MouseLeft); right / middle: TUT_Mouse + RMB / MMB
    // The selected row's (or the capturing) keys use the Active art.
    void KeySlotFor(OptRow row, GameAction a)
    {
        var slot = new KeySlot { action = a, row = row, keys = new KeyArt[2] };
        for (int i = 0; i < slot.keys.Length; i++)
        {
            var k = new KeyArt { rt = In(row, "Key" + i, 926 - 16, row.cy, 10, 10) };
            k.img = KitImage(k.rt, "TUT_Key");
            var ic = Rt("Icon", k.rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.one * 10);
            k.icon = KitImage(ic, "ICON_key_left");
            k.text = UseBold(OptText(k.rt, "", 9, C(0x7dd3fc), TextAnchor.MiddleCenter, 0.12f));
            slot.keys[i] = k;
        }
        slot.tag = UseBold(OptText(In(row, "Tag", 860, row.cy, 40, 12), "", 9, C(0x7f97ad), TextAnchor.MiddleRight, 0.15f));
        keySlots.Add(slot);
        optRefresh.Add(() => DrawKeySlot(slot));
    }

    void DrawKeySlot(KeySlot s)
    {
        bool wait = capturing == s.action, on = s.active || wait;
        var list = optKeys[(int)s.action];
        int n = wait ? 1 : s.action == GameAction.Jump ? Mathf.Min(2, list.Length) : 1;
        string tag = null;
        float right = 926; // mockup px: keys are laid right to left, the last one on the right edge
        for (int i = s.keys.Length - 1; i >= 0; i--)
        {
            bool shown = i < n;
            s.keys[i].rt.gameObject.SetActive(shown);
            if (!shown) continue;
            string t = null;
            float w = DrawKey(s.keys[i], s.row, wait ? int.MinValue : list[i], on, right, ref t);
            if (t != null) tag = t;
            right -= w + 6;
        }
        s.tag.text = tag ?? "";
        var tp = s.tag.rectTransform.parent as RectTransform; // the tag ends 6 px left of the keys
        var q = tp.anchoredPosition; q.x = MX(right - 20) - MX(623); tp.anchoredPosition = q;
    }

    // One key at right edge `right` (mockup px); code int.MinValue = "PRESS A KEY". Returns its visible width.
    float DrawKey(KeyArt a, OptRow row, int code, bool on, float right, ref string tag)
    {
        bool wait = code == int.MinValue;
        string icon = null, text = null;
        if (wait) text = Loc.T("PRESS A KEY");
        else KeyBindings.Describe(code, out icon, out text, out tag);
        bool mouse = !wait && code < 0;
        bool square = !mouse && (icon != null || (text != null && text.Length <= 2));
        float visH = Mathf.Min(30f, row.frameH - 4f); // the key's visible height, mockup px
        float wPx, k;                                  // visible width (mockup px); art px -> mockup px
        Vector2 artPx;                                 // the sprite's full size, art px
        string sprite;
        if (mouse)
        {
            bool left = code == KeyBindings.MouseLeft;
            sprite = left ? "TUT_MouseLeft" : "TUT_Mouse";
            if (left) tag = null; // the lit left button says it
            float h = Mathf.Min(visH * 1.15f, row.frameH); k = h / 136f; wPx = 92 * k; artPx = new Vector2(132, 176);
            a.img.type = Image.Type.Simple;
        }
        else if (square)
        {
            sprite = on ? "TUT_KeyActive" : "TUT_Key";
            k = visH / (on ? 91f : 90f); wPx = visH; artPx = on ? new Vector2(139, 139) : new Vector2(128, 128);
            a.img.type = Image.Type.Simple;
        }
        else
        {
            sprite = on ? "TUT_SpaceActive" : "TUT_Space";
            k = visH / (on ? 99f : 98f); wPx = Mathf.Max(54, 22 + text.Length * 8.5f);
            float margin = on ? 48 : 38; // art px around the visible key, both sides together
            artPx = new Vector2(wPx / k + margin, on ? 147 : 136);
            a.img.type = Image.Type.Sliced; a.img.pixelsPerUnitMultiplier = 1f / (k * optScale);
        }
        a.img.sprite = K(sprite);
        a.rt.sizeDelta = artPx * k * optScale;
        var p = a.rt.anchoredPosition; p.x = MX(right - wPx / 2) - MX(623); a.rt.anchoredPosition = p;

        bool showIcon = icon != null && !mouse;
        a.icon.gameObject.SetActive(showIcon);
        if (showIcon)
        {
            a.icon.sprite = K(icon); a.icon.color = on ? Color.white : C(0x7dd3fc);
            a.icon.rectTransform.sizeDelta = Vector2.one * visH * 0.75f * optScale;
        }
        a.text.gameObject.SetActive(!showIcon && !mouse);
        a.text.text = text ?? "";
        a.text.color = on ? Color.white : C(0x7dd3fc);
        return wPx;
    }

    void BeginCapture(GameAction a)
    {
        capturing = a; captureFrame = Time.frameCount;
        if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = false; // arrow keys are candidates now
        captureBlock.SetActive(true);
        RefreshSettingsVisual();
    }

    void EndCapture()
    {
        if (capturing == null) return;
        capturing = null;
        if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = true;
        captureBlock.SetActive(false);
        RefreshSettingsVisual();
    }

    // The new input for action a (pending): it replaces a's list; an action that had it gets a's old list (swap).
    void AssignKey(GameAction a, int code)
    {
        var old = optKeys[(int)a];
        for (int b = 0; b < optKeys.Length; b++)
            if (b != (int)a && Array.IndexOf(optKeys[b], code) >= 0) optKeys[b] = old;
        optKeys[(int)a] = new[] { code };
    }

    // RESET: SMALLBTN visible 116 x 28 px centred on x 874; opens a Yes/No box over the page.
    Selectable ResetButton(Transform page, float cy, string question, Action onYes)
    {
        float bw = 116 * optScale, bh = 28 * optScale, bm = 62f / bh; // SMALLBTN: box 62 px high, 39 px margins
        var rb = At("ResetBtn", page, MX(874), MY(cy), bw + 78f / bm, bh + 78f / bm);
        var rimg = KitImage(rb, "SMALLBTN_Default", true);
        rimg.type = Image.Type.Sliced; rimg.pixelsPerUnitMultiplier = bm;
        var reset = rb.gameObject.AddComponent<Button>();
        rb.gameObject.AddComponent<CursorTarget>(); // box button: the cursor turns into the crosshair over it
        reset.targetGraphic = rimg; reset.transition = Selectable.Transition.None;
        reset.navigation = new Navigation { mode = Navigation.Mode.Explicit };
        var rt = OptText(rb, "RESET", 10, KitText, TextAnchor.MiddleCenter, 0.15f);
        var rkh = rb.gameObject.AddComponent<KitHover>();
        rkh.img = rimg; rkh.normal = K("SMALLBTN_Default"); rkh.hover = K("SMALLBTN_Hover"); rkh.text = rt;
        rkh.textNormal = KitText; rkh.textHover = Color.white; rkh.selectOnHover = true;

        var box = At("ResetConfirm", page, 0, MY(cy + 70), 560 * optScale, 100 * optScale);
        // over the rows below it: 5 above the window's own canvas. A fixed 5 put it under the title's Options canvas (100),
        // so it showed but every click (YES / NO) went to the window behind it.
        var host = page.GetComponentInParent<Canvas>();
        var boxCanvas = box.gameObject.AddComponent<Canvas>();
        boxCanvas.overrideSorting = true;
        boxCanvas.sortingOrder = (host != null ? host.rootCanvas.sortingOrder : 0) + 5;
        box.gameObject.AddComponent<GraphicRaycaster>();
        Panel(box, C(0x0a1a2a, 0.97f), 8, true, C(0xf43f5e, 0.4f));
        Layout<VerticalLayoutGroup>(box.gameObject, 8, 14, 10, TextAnchor.MiddleCenter, true);
        UseBold(Label(box, question, 12, C(0xcbd5e1), FontStyle.Normal, TextAnchor.MiddleCenter));
        var yn = Node("YesNo", box);
        Layout<HorizontalLayoutGroup>(yn.gameObject, 10, 0, 0, TextAnchor.MiddleCenter);
        Size(yn.gameObject, -1, 34);
        var go = box.gameObject;
        SmallBtn(yn, "ResetYes", "Yes", () =>
        {
            go.SetActive(false); // closes even if the reset itself fails
            try { onYes(); } catch (Exception ex) { Debug.LogException(ex); }
            RefreshSettingsVisual();
        }, 100, 34, 13);
        SmallBtn(yn, "ResetNo", "No", () => go.SetActive(false), 100, 34, 13);
        confirms.Add(go);
        go.SetActive(false);
        reset.onClick.AddListener(() => go.SetActive(true));
        return reset;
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
        rt.gameObject.AddComponent<CursorTarget>(); // box button: the cursor turns into the crosshair over it
        b.targetGraphic = img; b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.Automatic };
        b.onClick.AddListener(onClick);
        b.onClick.AddListener(SoundFX.UiClick);
        var t = OptText(rt, text, 14, primary ? Color.white : KitText, TextAnchor.MiddleCenter, 0.15f);
        var kh = rt.gameObject.AddComponent<KitHover>();
        kh.img = img; kh.normal = K(normal); kh.hover = K("BTN_Hover"); kh.text = t;
        kh.textNormal = primary ? Color.white : KitText; kh.textHover = Color.white; kh.selectOnHover = true;
        return b;
    }

    // ---------- pending values ----------

    void StepLang(int d)
    {
        int n = Enum.GetValues(typeof(Lang)).Length;
        optLang = (Lang)(((int)optLang + d + n) % n);
    }

    void LoadGraphicsPending()
    {
        optRes = Mathf.Max(0, GraphicsSettings.Resolutions.IndexOf(GraphicsSettings.Res));
        optFps = Mathf.Max(0, Array.IndexOf(GraphicsSettings.FpsOptions, GraphicsSettings.Fps));
        optVsync = GraphicsSettings.VSync;
    }

    void LoadFeelPending()
    {
        optHitFlash = FeelSettings.HitFlash; optHitSquash = FeelSettings.HitSquash; optPlayerSquash = FeelSettings.PlayerSquash;
        optJumpDust = FeelSettings.JumpDust; optRecoil = FeelSettings.GunRecoil;
    }

    void LoadSoundPending()
    {
        optBgm = SoundSettings.Bgm; optSfx = SoundSettings.Sfx; optUi = SoundSettings.Ui; optSteps = SoundSettings.Footsteps;
        optMuteBg = SoundSettings.MuteInBackground;
    }

    // APPLY: commit every tab's pending values (the window stays open).
    void ApplyOptions()
    {
        SoundFX.UiConfirm();
        if (GraphicsSettings.Resolutions.Count > 0)
            GraphicsSettings.Apply(GraphicsSettings.Resolutions[optRes], GraphicsSettings.FpsOptions[optFps], optVsync);
        SoundSettings.Set(optBgm, optSfx, optUi, optSteps, optMuteBg);
        FeelSettings.Set(optHitFlash, optHitSquash, optPlayerSquash, optJumpDust, optRecoil);
        KeyBindings.Set(optKeys);
        if (optLang != Loc.Current) Loc.Set(optLang); // Loc.Changed -> RefreshLoc re-translates everything
        RefreshSettingsVisual();
    }

    // Every frame while the window is open. Returns true while a key is being captured (that input is used up here).
    bool OptionsUpdate(Keyboard kb)
    {
        var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
        foreach (var s in keySlots) // the selected row's key turns Active
        {
            bool act = capturing == s.action || (sel != null && sel == s.row.rt.gameObject);
            if (act != s.active) { s.active = act; DrawKeySlot(s); }
        }
        if (capturing != null)
        {
            if (Time.frameCount > captureFrame)
            {
                var code = KeyBindings.PressedNow(out bool cancel);
                if (cancel) EndCapture();
                else if (code != null) { AssignKey(capturing.Value, code.Value); EndCapture(); SoundFX.UiKey(); }
            }
            return true;
        }
        // Left/Right on a selected row step it
        var keys = sel != null ? sel.GetComponent<OptRowKeys>() : null;
        if (kb != null && keys != null && keys.step != null)
        {
            if (kb.leftArrowKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame) keys.step(-1);
            else if (kb.rightArrowKey.wasPressedThisFrame || kb.dKey.wasPressedThisFrame) keys.step(1);
        }
        return false;
    }

    void SelectTab(int i)
    {
        EndCapture();
        settingsTab = i;
        foreach (var c in confirms) c.SetActive(false);
        RefreshSettingsVisual();
        if (EventSystem.current != null && tabFirst[i] != null) EventSystem.current.SetSelectedGameObject(tabFirst[i].gameObject);
    }

    // ---------- blurred backdrop (in game) ----------
    // Opening Options in game: the window is hidden for one frame while the screen (game + HUD, the pause card and the
    // cursor already gone) is captured at the end of that frame; the capture is shrunk to 1/BlurScale (two bilinear halvings
    // per step), blurred with BlurPasses horizontal + vertical Gaussian passes of growing spread (Resources/Shaders/OrbitBlur)
    // and shown full screen behind the window, darkened (BlurTint). The game is paused meanwhile, so a still picture is all
    // it needs. Freed on close. Without the shader it falls back to plain down/up scaling.
    CanvasGroup settingsGroup;
    RawImage blurImg;
    RenderTexture blurRt;
    const int BlurDown = 5, BlurUp = 3;   // fallback chain only
    const int BlurScale = 4, BlurPasses = 4;
    static readonly Color BlurTint = new Color(0.5f, 0.55f, 0.63f, 1f);
    static Material blurMat;

    System.Collections.IEnumerator CaptureBlur()
    {
        settingsGroup.alpha = 0f;
        GameCursor.Hidden = true;
        yield return new WaitForEndOfFrame();
        if (settingsOpen)
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            FreeBlur();
            blurRt = BlurTexture(shot);
            Destroy(shot);
            blurImg.texture = blurRt; blurImg.enabled = true;
        }
        settingsGroup.alpha = 1f;
        GameCursor.Hidden = false;
    }

    static RenderTexture BlurTexture(Texture src)
    {
        if (blurMat == null) { var sh = Resources.Load<Shader>("Shaders/OrbitBlur"); if (sh != null && sh.isSupported) blurMat = new Material(sh); }
        if (blurMat != null) return GaussianBlur(src);
        int w = src.width, h = src.height;
        var steps = new List<RenderTexture>();
        Texture cur = src;
        for (int i = 0; i < BlurDown && w > 8 && h > 8; i++)
        {
            w /= 2; h /= 2;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            Graphics.Blit(cur, rt);
            steps.Add(rt); cur = rt;
        }
        for (int i = 0; i < BlurUp; i++)
        {
            w *= 2; h *= 2;
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
            rt.filterMode = FilterMode.Bilinear;
            Graphics.Blit(cur, rt);
            steps.Add(rt); cur = rt;
        }
        var result = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear };
        Graphics.Blit(cur, result);
        foreach (var rt in steps) RenderTexture.ReleaseTemporary(rt);
        return result;
    }

    static RenderTexture GaussianBlur(Texture src)
    {
        int w = Mathf.Max(1, src.width / BlurScale), h = Mathf.Max(1, src.height / BlurScale);
        var half = RenderTexture.GetTemporary(Mathf.Max(1, src.width / 2), Mathf.Max(1, src.height / 2), 0, RenderTextureFormat.ARGB32);
        half.filterMode = FilterMode.Bilinear;
        Graphics.Blit(src, half);
        var a = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
        var b = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32);
        b.filterMode = FilterMode.Bilinear; b.wrapMode = TextureWrapMode.Clamp;
        Graphics.Blit(half, a);
        RenderTexture.ReleaseTemporary(half);
        for (int i = 0; i < BlurPasses; i++)
        {
            float spread = 1f + i;
            blurMat.SetVector("_Dir", new Vector4(spread, 0f, 0f, 0f)); Graphics.Blit(a, b, blurMat);
            blurMat.SetVector("_Dir", new Vector4(0f, spread, 0f, 0f)); Graphics.Blit(b, a, blurMat);
        }
        RenderTexture.ReleaseTemporary(b);
        return a;
    }

    void FreeBlur()
    {
        if (blurImg != null) { blurImg.texture = null; blurImg.enabled = false; }
        if (blurRt != null) { blurRt.Release(); Destroy(blurRt); blurRt = null; }
    }

    void OpenSettings()
    {
        settingsOpen = true;
        if (!optionsOnly) { startO.SetActive(false); pauseO.SetActive(false); } // the settings window replaces the menu it was opened from
        settingsO.SetActive(true);
        if (!optionsOnly) StartCoroutine(CaptureBlur()); // in game: a blurred picture of the game behind the window
        optLang = Loc.Current; LoadGraphicsPending(); LoadSoundPending(); LoadFeelPending(); optKeys = KeyBindings.GetAll(); // pending changes start from the live settings
        SelectTab(0);
    }

    void CloseSettings()
    {
        if (!settingsOpen) return;
        SoundFX.UiCancel(); // BACK, Esc or the Menu key
        EndCapture();
        settingsOpen = false;
        settingsO.SetActive(false);
        FreeBlur();
        if (optionsOnly) { onOptionsClosed?.Invoke(); return; }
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
        foreach (var r in optRefresh) r();
    }

    // Language changed (or reset): re-apply every translated text.
    void RefreshLoc()
    {
        foreach (var (t, ko) in tr) if (t != null && Loc.Has(ko)) t.text = Loc.T(ko);
        if (!optionsOnly) // the Title's options window has no HUD or game texts
        {
        PlaceStageDivider(); // "STAGE" changed width with the language
        shownNotice = (StageController.Notice)(-1); // Update redraws the notice in the new language
        if (gm != null && gm.State == GameState.GameOver && lastReason != null) finalReason.text = Loc.T(lastReason);
        if (debugStageT != null) ShiftDebugStage(0);
        }
        RefreshSettingsVisual();
    }
}
