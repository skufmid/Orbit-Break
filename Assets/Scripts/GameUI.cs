using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Port of the HTML overlay UI (#hud, boss hud, banner, modals). Built in code at startup.
// No radar (dropped by decision). Text uses legacy UI.Text with an OS font because the default font has no Korean.
public partial class GameUI : MonoBehaviour
{
    const string BestKey = "orbit_breaker_best_stage";
    const float HudDrop = 30; // every top-edge HUD element (panels, stage plate / boss bar) sits this much lower

    // HUD key icons (Assets/Art/UI/Key), set on the Game object in Main.unity: not appeared / appeared / taken.
    public Texture2D KeyLocked, KeyAppeared, KeyCollected;
    static Color C(int rgb, float a = 1f) => GameConstants.Hex(rgb, a);

    Font font;      // Orbitron Black: titles, the stage plate, big numbers, menu buttons (the default for Label)
    Font fontBold;  // Orbitron Bold: captions, messages, Options rows / values / tabs, HUD panel titles

    // switch a label to Orbitron Bold (the lighter face for captions and explanatory text)
    Text UseBold(Text t)
    {
        if (fontBold != null) t.font = fontBold;
        return t;
    }
    Sprite round, ring, square;
    Texture2D radial;
    GameManager gm; PlayerController player; StageController sc;

    Image[] hpOn;   // HP cells: the lit cell over its empty one
    GameObject enemyCount; // under the battery: an enemy head and "× N" enemies left
    Image enemyHead;
    Text enemyCountT, enemyCrossT; // the number and the "×" between the head and it
    int shownLeft = -1;
    int hpPer;
    Button startBtn, resumeBtn;
    Text stageT, bossTitle, bannerT, noticeTitle, finalReason, finalStage, finalBest;
    GameObject banner, notice, bossHud, startO, pauseO, overO, successO, stagePlate;
    Text successStage, successBest;
    RectTransform bossFill, bossTrail, bossShine, bossHighlight, bossEdge, bossHead;
    float bossShown = 1f, bossTrailF = 1f, bossTrailHold; // HP fraction drawn, the damage trail's fraction, its hold before it drains
    int bossWorld = -1;
    RawImage flash;
    RectTransform keyArrow, canvasRt;
    float flashT;
    int lastHp = -1; string lastStage;
    GameState shown = (GameState)(-1);
    readonly System.Collections.Generic.List<(Text t, string ko)> tr = new System.Collections.Generic.List<(Text, string)>(); // every Label with its Korean source text
    string lastReason;

    // Options-only mode: the Title scene borrows this window (OptionsMenu). Only the canvas and the Options window are
    // built; there is no game, HUD or menu, and closing the window calls onOptionsClosed.
    bool optionsOnly;
    Action onOptionsClosed;
    static bool optionsOnlyNext; // read by Awake, which runs inside AddComponent

    public static GameUI CreateOptionsWindow(Action onClosed)
    {
        optionsOnlyNext = true;
        var go = new GameObject("OptionsWindow");
        var ui = go.AddComponent<GameUI>();
        ui.onOptionsClosed = onClosed;
        return ui;
    }
    public bool OptionsOpen => settingsOpen;
    public void OpenOptions() => OpenSettings();

    void Awake()
    {
        optionsOnly = optionsOnlyNext; optionsOnlyNext = false;
        if (!optionsOnly && (KeyLocked == null || KeyAppeared == null || KeyCollected == null))
            throw new MissingReferenceException("[OrbitBreaker] GameUI에 열쇠 아이콘(Assets/Art/UI/Key)이 지정되지 않았습니다.");
        font = Resources.Load<Font>("UIKit/Fonts/Orbitron-Black") ?? Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Segoe UI Symbol" }, 16);
        fontBold = Resources.Load<Font>("UIKit/Fonts/Orbitron-Bold") ?? font;
        MakeSprites();
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }
        if (optionsOnly) BuildOptionsOnly(); else BuildUI();
        Loc.Changed += RefreshLoc;
    }

    void BuildOptionsOnly()
    {
        var cgo = new GameObject("Options Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 100; // over the title's own UI
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = 0.5f;
        canvasRt = (RectTransform)cgo.transform;
        BuildSettings(cgo.transform);
    }

    void Start()
    {
        if (optionsOnly) return;
        gm = GameManager.Instance; player = PlayerController.Instance; sc = StageController.Instance; // Start: all Awakes have run
        if (player != null) player.Damaged += _ => flashT = 0.16f;
        gm.GameOver += OnGameOver;
        gm.Won += OnWon;
    }

    void OnDestroy() { Loc.Changed -= RefreshLoc; if (gm != null) { gm.GameOver -= OnGameOver; gm.Won -= OnWon; } }

    // ---------- per-frame ----------

    void Update()
    {
        var kb = Keyboard.current;
        if (optionsOnly)
        {
            if (settingsOpen && !OptionsUpdate(kb) && ((kb != null && kb.escapeKey.wasPressedThisFrame) || KeyBindings.Pressed(GameAction.Menu, false))) CloseSettings();
            if (settingsOpen) KeepMenuSelection(kb);
            return;
        }
        if (gm == null) return;
        TitleFlow.TryAutoStart(); // RESTART / TRY AGAIN hand-off: into play before the start card could show
        if (settingsOpen && OptionsUpdate(kb)) { } // capturing a new key: it gets every key this frame (Esc cancels it)
        else if (settingsOpen && ((kb != null && kb.escapeKey.wasPressedThisFrame) || KeyBindings.Pressed(GameAction.Menu, false))) CloseSettings();
        else if (!settingsOpen && KeyBindings.Pressed(GameAction.Menu, false)) TogglePause(); // CANCEL / MENU (Esc, P by default)
        // The editor's fullscreen Game view takes Esc for itself (it leaves fullscreen and the game never gets the key), so
        // the window changing size mid-play (leaving or entering fullscreen, a resize) opens the pause menu as Esc would.
        var screen = new Vector2Int(Screen.width, Screen.height);
        if (screen != lastScreen)
        {
            if (lastScreen != Vector2Int.zero && gm.State == GameState.Playing && !settingsOpen) gm.State = GameState.Paused;
            lastScreen = screen;
        }

        if (gm.State != shown)
        {
            shown = gm.State;
            startO.SetActive(shown == GameState.Start);
            pauseO.SetActive(shown == GameState.Paused);
            overO.SetActive(shown == GameState.GameOver);
            successO.SetActive(shown == GameState.Cleared);
            if (!settingsOpen) SelectFirst();
        }
        if (gm.State != GameState.Playing || settingsOpen) KeepMenuSelection(kb);
        // a selected button must not react to Space/Enter while playing (Space is jump)
        if (gm.State == GameState.Playing && EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            EventSystem.current.SetSelectedGameObject(null);

        if (player != null && player.Hp != lastHp)
        {
            lastHp = player.Hp;
            int lit = 0;
            for (int i = 0; i < hpOn.Length; i++) if (lastHp > i * hpPer) lit++;
            var cell = K(lit <= 2 ? "BAT_Cell_Low" : "BAT_Cell_On"); // two cells or fewer left: red
            for (int i = 0; i < hpOn.Length; i++) { hpOn[i].enabled = i < lit; hpOn[i].sprite = cell; }
        }
        if (sc != null)
        {
            if (sc.StageLabel != lastStage) { stageT.text = (lastStage = sc.StageLabel).Replace("-", " - "); PlaceStageDivider(); } // "1 - 1", as on the plate art
            if (stagePlate.activeSelf == sc.IsBossStage) stagePlate.SetActive(!sc.IsBossStage); // boss stages: no stage plate
            if (enemyCount.activeSelf == sc.IsBossStage) enemyCount.SetActive(!sc.IsBossStage); // boss stages: no enemy count
            if (!sc.IsBossStage) UpdateEnemyIcons(sc.EnemiesRemaining);
            // boss stages: the boss bar sits where the stage plate is, the whole stage long (empty once the boss is down)
            bool boss = sc.IsBossStage;
            if (bossHud.activeSelf != boss) { bossHud.SetActive(boss); bossShown = bossTrailF = 1f; bossTrailHold = 0f; }
            if (boss) UpdateBossHud(sc.BossActive && sc.BossMaxHp > 0 ? Mathf.Clamp01(sc.BossHp / (float)sc.BossMaxHp) : sc.BossActive ? 1f : 0f);
            UpdateKeyArrow();
            var n = sc.CurrentNotice;
            string b = n == StageController.Notice.Heart ? sc.BannerText : null; // the heart message keeps the old banner
            if (banner.activeSelf != (b != null)) banner.SetActive(b != null);
            if (b != null && bannerT.text != b) bannerT.text = b;
            ShowNotice(gm.State == GameState.Playing ? n : StageController.Notice.None); // no notice over menus / end screens
        }
        UpdateLapPops();
        // damage flash: full for ~0.16s, then fades out
        flashT -= Time.unscaledDeltaTime;
        var fc = flash.color;
        fc.a = flashT > 0f ? 1f : Mathf.MoveTowards(fc.a, 0f, Time.unscaledDeltaTime / 0.12f);
        flash.color = fc;
    }


    // Key marker: the chevrons pointing down above the key when it is on screen, else on the screen edge pointing at it.
    void UpdateKeyArrow()
    {
        var cam = Camera.main;
        bool show = sc.KeyItemActive && cam != null && player != null;
        if (keyArrow.gameObject.activeSelf != show) keyArrow.gameObject.SetActive(show);
        if (!show) return;

        Vector2 size = canvasRt.rect.size;
        const float m = 36f; // edge margin (canvas units)
        float diff = CylMath.AngleDiff(sc.KeyItemTheta, player.Theta);
        Vector3 sp = cam.WorldToScreenPoint(sc.KeyItemShown); // bobbing with the key
        Vector2 target = new Vector2(sp.x / Screen.width * size.x, sp.y / Screen.height * size.y);
        bool behind = Mathf.Abs(diff) > Mathf.PI * 0.5f || sp.z <= 0f; // past the cylinder's silhouette
        if (behind) target = new Vector2(diff > 0f ? size.x + 100f : -100f, Mathf.Clamp(target.y, m, size.y - m));

        Vector2 pos = new Vector2(Mathf.Clamp(target.x, m, size.x - m), Mathf.Clamp(target.y, m, size.y - m));
        Vector2 dir;
        if (pos == target) { pos.y = Mathf.Min(pos.y + 40f, size.y - m); dir = Vector2.down; } // on screen: hover above the item
        else dir = (target - pos).normalized;
        keyArrow.anchoredPosition = pos;
        keyArrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg); // the art points right
    }

    // ---------- actions ----------

    Vector2Int lastScreen; // window size last frame (zero before the first)
    GameObject lastSelected;

    // The mouse leaving a menu button deselects it (KitHover), and a click on the background does too; with nothing
    // selected the arrow keys / Enter did nothing. Now the first such key brings the selection back: the button last
    // selected if it is still on screen in this menu, else the menu's first keyboard-reachable button.
    void KeepMenuSelection(Keyboard kb)
    {
        var es = EventSystem.current;
        if (es == null || !es.sendNavigationEvents) return; // Options > Controls is capturing a new key: arrows are candidates
        var cur = es.currentSelectedGameObject;
        if (cur != null) { lastSelected = cur; return; }
        var pad = Gamepad.current;
        bool key = (kb != null && (kb.upArrowKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame
                || kb.rightArrowKey.wasPressedThisFrame || kb.wKey.wasPressedThisFrame || kb.sKey.wasPressedThisFrame || kb.aKey.wasPressedThisFrame
                || kb.dKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.tabKey.wasPressedThisFrame))
            || (pad != null && (pad.dpad.up.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame || pad.dpad.left.wasPressedThisFrame
                || pad.dpad.right.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame));
        if (!key) return;
        GameObject menu = settingsOpen ? settingsO : optionsOnly ? null
            : shown == GameState.Start ? startO : shown == GameState.Paused ? pauseO : shown == GameState.GameOver ? overO : shown == GameState.Cleared ? successO : null;
        if (menu == null || !menu.activeInHierarchy) return;
        GameObject pick = lastSelected != null && lastSelected.activeInHierarchy && lastSelected.transform.IsChildOf(menu.transform) ? lastSelected : null;
        if (pick == null)
            foreach (var s in menu.GetComponentsInChildren<Selectable>())
                if (s.IsInteractable() && s.navigation.mode != Navigation.Mode.None) { pick = s.gameObject; break; }
        if (pick != null) es.SetSelectedGameObject(pick);
    }

    void TogglePause()
    {
        if (gm.State == GameState.Playing) gm.State = GameState.Paused;
        else if (gm.State == GameState.Paused) gm.State = GameState.Playing;
    }

    static bool DebugOn => GameConstants.ShowTestStagePicker;
    static int debugStage = 1; // static: survives the scene reload on restart
    Text debugStageT;

    void StartGame()
    {
        if (gm.State != GameState.Start) return;
        SoundFX.UiConfirm();
        if (DebugOn && debugStage != 1) StageController.Instance.JumpToStage(debugStage);
        GameManager.ResetRunTime(); // Main's own start card: a new run (from the picked stage, when testing)
        gm.State = GameState.Playing;
        CameraFollow.PlayIntro();
    }

    void ShiftDebugStage(int d)
    {
        debugStage = Mathf.Clamp(debugStage + d, GameConstants.TestStage, GameConstants.DebugMaxStage);
        var i = GameManager.GetStageInfo(debugStage);
        debugStageT.text = Loc.T("STAGE") + "  " + (i.isBoss ? i.label + " BOSS" : i.label);
    }

    // keyboard/gamepad: the menu opens with its first button selected (not game over: mashed jump keys would restart at once)
    void SelectFirst()
    {
        if (EventSystem.current == null) return;
        var b = shown == GameState.Start ? startBtn : shown == GameState.Paused ? resumeBtn : null;
        EventSystem.current.SetSelectedGameObject(b != null ? b.gameObject : null);
    }

    // A web page cannot close its tab: Application.Quit only stopped the game (a frozen frame until reload), so the web build
    // has no EXIT button (MAIN MENU goes to the title).
    public static bool CanQuit => Application.platform != RuntimePlatform.WebGLPlayer;

    void ExitGame()
    {
        if (!CanQuit) { MainMenu(); return; }
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // TRY AGAIN (game over): a death always sends the run back to the start: Main again, straight into play at 1-1, full HP;
    // no start card, so no stage picker. The total clock keeps running (failed runs count), the one-go clock starts over.
    // TRY AGAIN after the final clear (SUCCESS): a whole new run, both clocks from 0.
    void Restart() => TitleFlow.LoadMainAndStart(1, true);
    void RestartFromFirst() => TitleFlow.LoadMainAndStart(1);

    void ReloadScene() => SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);

    // GAME OVER stands out from the other (sky-blue) panels: its title in red (no glow).
    void GameOverTitle(GameObject panel) => panel.transform.Find("Panel/TitlePlate").GetComponentInChildren<Text>().color = C(0xff4d5e);

    // the best stage reached so far, updated with the current one
    int SaveBest()
    {
        int best = PlayerPrefs.GetInt(BestKey, 0);
        if (gm.Stage > best) { best = gm.Stage; PlayerPrefs.SetInt(BestKey, best); PlayerPrefs.Save(); }
        return best;
    }

    void OnWon()
    {
        int best = SaveBest();
        // the two clear times (the stage cleared and the best stage are the final one anyway)
        successStage.text = GameManager.FormatTime(GameManager.CleanRunTime);
        successBest.text = GameManager.FormatTime(GameManager.RunTime);
    }

    // MAIN MENU: back to the Title scene when the build has it, else Main's own start screen.
    void MainMenu()
    {
        if (Application.CanStreamedLevelBeLoaded(TitleFlow.TitleScene)) SceneManager.LoadScene(TitleFlow.TitleScene);
        else ReloadScene(); // Main's own start screen
    }

    void OnGameOver(string reason)
    {
        SoundFX.GameOver();
        int best = SaveBest();
        lastReason = reason;
        finalReason.text = Loc.T(reason);
        finalStage.text = StageText(gm.Stage);
        finalBest.text = StageText(best);
    }

    static string StageText(int stage) => GameManager.GetStageInfo(stage).label.Replace("-", " - ");

    // ---------- sprites ----------

    void MakeSprites()
    {
        // circle with 9-slice border: panels of any radius scale the corner via pixelsPerUnitMultiplier
        round = MakeSprite(64, (x, y) => Mathf.Clamp01(32f - Mathf.Sqrt((x + 0.5f - 32f) * (x + 0.5f - 32f) + (y + 0.5f - 32f) * (y + 0.5f - 32f)) + 0.5f), true);
        ring = MakeSprite(64, (x, y) =>
        {
            float d = Mathf.Sqrt((x + 0.5f - 32f) * (x + 0.5f - 32f) + (y + 0.5f - 32f) * (y + 0.5f - 32f));
            return Mathf.Clamp01(32f - d + 0.5f) * Mathf.Clamp01(d - 29f + 0.5f);
        }, true);
        square = MakeSprite(4, (x, y) => 1f, false);
        radial = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float t = Mathf.Sqrt((x - 63.5f) * (x - 63.5f) + (y - 63.5f) * (y - 63.5f)) / (64f * 1.4142f);
                radial.SetPixel(x, y, new Color(244 / 255f, 63 / 255f, 94 / 255f, 0.55f * Mathf.Clamp01((t - 0.4f) / 0.6f)));
            }
        radial.Apply();
    }

    static Sprite MakeSprite(int size, Func<int, int, float> alpha, bool sliced)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++) tex.SetPixel(x, y, new Color(1, 1, 1, alpha(x, y)));
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, sliced ? new Vector4(31, 31, 31, 31) : Vector4.zero);
    }

    // ---------- widget helpers ----------

    static RectTransform Rt(string name, Transform parent, Vector2 aMin, Vector2 aMax, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = aMin; rt.anchorMax = aMax; rt.pivot = pivot;
        rt.anchoredPosition = pos; rt.sizeDelta = size;
        return rt;
    }

    // child of a layout group / full-stretch child
    static RectTransform Node(string name, Transform parent) => Rt(name, parent, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

    Image Panel(RectTransform rt, Color col, float radius = 12f, bool border = false, Color? borderCol = null)
    {
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = radius > 0f ? round : square;
        img.type = radius > 0f ? Image.Type.Sliced : Image.Type.Simple;
        img.pixelsPerUnitMultiplier = radius > 0f ? 31f / radius : 1f;
        img.color = col;
        img.raycastTarget = false;
        if (border && radius > 0f)
        {
            // 1px ring child (an Outline component would stack translucent copies and brighten the fill)
            var b = Node("Border", rt);
            b.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            var bi = b.gameObject.AddComponent<Image>();
            bi.sprite = ring; bi.type = Image.Type.Sliced; bi.pixelsPerUnitMultiplier = img.pixelsPerUnitMultiplier;
            bi.color = borderCol ?? C(0x38bdf8, 0.3f); bi.raycastTarget = false;
        }
        return img;
    }

    Text Label(Transform parent, string text, int size, Color col, FontStyle style = FontStyle.Normal, TextAnchor align = TextAnchor.MiddleLeft)
    {
        var t = Node("Text", parent).gameObject.AddComponent<Text>();
        t.font = font; t.text = Loc.T(text); tr.Add((t, text)); t.fontSize = size; t.color = col; t.fontStyle = style == FontStyle.Bold ? FontStyle.Normal : style == FontStyle.BoldAndItalic ? FontStyle.Italic : style; t.alignment = align; // the font is Orbitron Black: Bold would add faux bold on top
        t.horizontalOverflow = HorizontalWrapMode.Wrap; t.verticalOverflow = VerticalWrapMode.Overflow;
        t.supportRichText = true; t.raycastTarget = false; t.lineSpacing = 1.15f;
        return t;
    }

    static T Layout<T>(GameObject go, int spacing, int pad = 0, int padV = 0, TextAnchor anchor = TextAnchor.UpperLeft, bool expandW = false) where T : HorizontalOrVerticalLayoutGroup
    {
        var l = go.AddComponent<T>();
        l.spacing = spacing; l.padding = new RectOffset(pad, pad, padV, padV); l.childAlignment = anchor;
        l.childControlWidth = l.childControlHeight = true; l.childForceExpandWidth = expandW; l.childForceExpandHeight = false;
        return l;
    }

    static void Fit(GameObject go, bool h = true, bool v = true)
    {
        var f = go.AddComponent<ContentSizeFitter>();
        f.horizontalFit = h ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
        f.verticalFit = v ? ContentSizeFitter.FitMode.PreferredSize : ContentSizeFitter.FitMode.Unconstrained;
    }

    static void Size(GameObject go, float w, float h)
    {
        var le = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
        if (w >= 0) le.preferredWidth = w;
        if (h >= 0) le.preferredHeight = h;
    }

    static void Pad(Transform parent, float h) => Size(Node("Pad", parent).gameObject, -1, h);

    // ---------- construction ----------

    void BuildUI()
    {
        var cgo = new GameObject("UI Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        cgo.transform.SetParent(transform, false);
        cgo.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = 0.5f;
        Transform root = cgo.transform;

        flash = Node("DamageFlash", root).gameObject.AddComponent<RawImage>();
        flash.texture = radial; flash.raycastTarget = false; flash.color = new Color(1, 1, 1, 0);

        BuildHud(root);
        canvasRt = (RectTransform)root;
        KeyHint.Create(canvasRt); // 1-1 control hint over the player (under the menus built after it)
        // key marker (UI_png_v2/key KEYMARK_Chevron_Right): the gold double chevron, art pointing right; it turns toward
        // the key. Pivot on the chevrons' middle (x 88.5 of 192 px), so it turns in place.
        keyArrow = Rt("KeyArrow", root, Vector2.zero, Vector2.zero, new Vector2(88.5f / 192f, 0.5f), Vector2.zero, new Vector2(56, 56));
        KitImage(keyArrow, "KEYMARK_Chevron");
        keyArrow.gameObject.SetActive(false);
        banner = Pill(root, "StageBanner", -132, C(0x10b981, 0.92f), "", C(0x06281e), 13, out bannerT);
        BuildBossHud(root);
        BuildOverlays(root);
        BuildSettings(root); // last: drawn over the start and pause screens
        BuildNotice(root);
        notice.transform.SetSiblingIndex(banner.transform.GetSiblingIndex() + 1); // with the HUD, under the menus and windows
        banner.SetActive(false); bossHud.SetActive(false); notice.SetActive(false);
    }

    GameObject Pill(Transform root, string name, float top, Color bg, string text, Color fg, int size, out Text label)
    {
        var rt = Rt(name, root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, top), Vector2.zero);
        Panel(rt, bg, 14);
        Layout<HorizontalLayoutGroup>(rt.gameObject, 0, 14, 5, TextAnchor.MiddleCenter);
        Fit(rt.gameObject);
        label = Label(rt, text, size, fg, FontStyle.Bold, TextAnchor.MiddleCenter);
        Size(label.gameObject, -1, 22);
        label.horizontalOverflow = HorizontalWrapMode.Overflow;
        return rt.gameObject;
    }

    void BuildHud(Transform root)
    {
        // top left: the HP battery (UI_png_v2/battery), as tall as the stage plate, and under it the enemies left
        // health: one cell per EnemyDamage hit points (a hit takes one cell)
        hpPer = Mathf.Max(1, GameTuning.I.EnemyDamage);
        int cells = Mathf.Clamp(Mathf.CeilToInt(GameTuning.I.MaxHp / (float)hpPer), 1, 20);
        hpOn = new Image[cells];
        BuildBattery(root, cells);
        BuildEnemyCount(root);

        BuildStagePlate(root);

        // no top-right PAUSE / SOUND buttons: pause with Esc / P (CANCEL / MENU), sound volumes in Options
    }

    // Stage plate, top centre (UI_png_v2/stage): the plate with its inner frame, "STAGE | 1 - 1", and a line ending in a
    // diamond on each side. Laid out in the plate sprite's pixels (556 x 196, visible box 36..520 x 36..160); S = UI units
    // per sprite px, so the visible plate is 484 x 124 px = 194 x 50 units, its top 10 units below the screen edge.
    void BuildStagePlate(Transform root)
    {
        const float S = 0.4f, W = 556, H = 196;
        var plate = Rt("StagePlate", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10 - HudDrop + 36 * S), new Vector2(W * S, H * S));
        KitImage(plate, "STAGE_Plate");
        stagePlate = plate.gameObject; // hidden on boss stages (they get their own UI)
        // a child centred on plate sprite px (x, y from the top-left), w x h sprite px
        Func<string, float, float, float, float, RectTransform> part = (name, x, y, w, h) =>
            Rt(name, plate, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((x - W / 2) * S, (H / 2 - y) * S), new Vector2(w * S, h * S));
        KitImage(part("Inner", W / 2, H / 2, 458, 98), "STAGE_Inner");
        stageDivider = part("Divider", 233, H / 2, 3, 56); // moved between the two texts by PlaceStageDivider
        KitImage(stageDivider, "STAGE_Divider");
        // sides: the line's visible end 12 px from the plate, the diamond centred on the line's outer end
        for (int side = -1; side <= 1; side += 2)
        {
            float lineX = W / 2 + side * (W / 2 - 36 + 12 + 56), diaX = W / 2 + side * (W / 2 - 36 + 12 + 112 + 2);
            KitImage(part(side < 0 ? "LineL" : "LineR", lineX, H / 2, 136, 27), "STAGE_SideLine");
            KitImage(part(side < 0 ? "DiamondL" : "DiamondR", diaX, H / 2, 47, 47), "STAGE_Diamond");
        }
        // "STAGE": wide-spaced sky caps from x 80; the value: big, centred between the divider and the inner frame's right side
        var cap = stageCap = Label(part("StageCap", 80 + 70, H / 2, 140, 20), "STAGE", 11, C(0x7dd3fc), FontStyle.Bold, TextAnchor.MiddleLeft);
        cap.horizontalOverflow = HorizontalWrapMode.Overflow;
        cap.gameObject.AddComponent<KitLetterSpacing>().Em = 0.3f;
        cap.gameObject.AddComponent<KitTextCenter>();
        stageT = Label(part("StageValue", 374, H / 2, 250, 50), "1 - 1", 20, C(0xe0f2fe), FontStyle.Bold, TextAnchor.MiddleCenter);
        stageT.horizontalOverflow = HorizontalWrapMode.Overflow;
        stageT.gameObject.AddComponent<KitLetterSpacing>().Em = 0.06f;
        stageT.gameObject.AddComponent<KitTextCenter>().fitWidth = true; // "2 - 5 BOSS" shrinks to fit
        var glow = stageT.gameObject.AddComponent<Outline>(); // the mockup's soft sky glow around the numbers
        glow.effectColor = C(0x38bdf8, 0.35f); glow.effectDistance = new Vector2(1.2f, -1.2f);
    }

    // ---------- boss bar (UI_png_v2/boss, mockup "Boss HP Bar") ----------
    // Laid out in mockup pixels: the bar frame's visible box is x 53..1060, y 117..180 there, at K = 0.6155 mockup px per
    // sprite px. BU = UI units per mockup px: the frame is 520 units wide; the label marks' top (mockup y 80) sits 10
    // units below the screen edge, where the stage plate is on normal stages.
    const float BK = 0.6155f, BU = 0.5165f, BossCx = 556.5f, BossTop = 80f;
    const float FillL = 74f, FillMax = 971f; // the HP fill's visible left edge and full width (mockup px)

    RectTransform BossPart(string name, string sprite, float mx, float my, float wPx, float hPx)
    {
        var rt = Rt(name, bossHud.transform, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f),
            new Vector2((mx - BossCx) * BU, -(my - BossTop) * BU), new Vector2(wPx * BK * BU, hPx * BK * BU));
        if (sprite != null) KitImage(rt, sprite);
        return rt;
    }

    // place a part by its mockup left edge, width, centre y and height (mockup px)
    static void BossSpan(RectTransform rt, float left, float w, float my, float h)
    {
        rt.anchoredPosition = new Vector2((left + w / 2 - BossCx) * BU, -(my - BossTop) * BU);
        rt.sizeDelta = new Vector2(Mathf.Max(0f, w) * BU, h * BU);
    }

    // Called when the key is picked up (StageController.Key). The HUD has no key slot now (the old stats panel is gone);
    // kept as the hook for the key / exit notice UI.
    public static void FlashKey() { }

    // ---------- HUD top-left ----------
    // The HUD rows are as tall as the stage plate's visible box (124 px x 0.4 = 49.6 units), tops level with the
    // plate's. PanelH / HU: that height in the old Ltop panel's px (the notice card is sized from it); the notice
    // card sits where the Enemies panel was, 20 units under the HP row.
    const float PanelH = 150, HU = 49.6f / PanelH;
    const float HpTop = 10 + HudDrop, NoticeTop = HpTop + PanelH * HU + 20;

    // ---------- HP battery (UI_png_v2/battery) ----------
    // BAT_Frame (157 x 84 px): body 11..137 x 11..65 (its nub out to 146), a 2 px border, so the inside is
    // 13..135 x 13..63 (122 x 50 px). The body is 49.6 units tall (the HUD row), top-left at (16, HpTop).
    // Cells (42 x 60 px art, the cell 11..31 x 11..49): 9-sliced so the rounded corners keep their shape; they fill
    // the inside with one gap all round, between cells and to the border alike (5 cells: 20 px wide, as drawn).
    const float BatFU = PanelH * HU / 54f, BatGap = 22f / 6f;

    void BuildBattery(Transform root, int cells)
    {
        var bat = Rt("HpBattery", root, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1),
            new Vector2(16 - 11 * BatFU, -(HpTop - 11 * BatFU)), new Vector2(157 * BatFU, 84 * BatFU));
        KitImage(bat, "BAT_Frame");
        float w = (122 - (cells + 1) * BatGap) / cells, h = 50 - 2 * BatGap;
        for (int i = 0; i < cells; i++)
        {
            float x = 13 + BatGap + i * (w + BatGap) - 11, y = 13 + BatGap - 11;
            BatPart(bat, "CellOff" + i, "BAT_Cell_Off", x, y, w + 22, h + 22);
            hpOn[i] = BatPart(bat, "CellOn" + i, "BAT_Cell_On", x, y, w + 22, h + 22);
        }
    }

    static Image BatPart(RectTransform bat, string name, string sprite, float x, float y, float w, float h)
    {
        var i = KitImage(Rt(name, bat, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x * BatFU, -y * BatFU), new Vector2(w * BatFU, h * BatFU)), sprite);
        i.type = Image.Type.Sliced; i.pixelsPerUnitMultiplier = 1f / BatFU;
        return i;
    }

    // Enemies left, under the battery where the Enemies panel was: one head (HUD_EnemyAlive, grey HUD_EnemyDefeated at
    // 0: the Ltop heads with a thin (2.2 px) #3E9FD0 outline baked in) and "× N". A 49.6-unit row 10 units under the
    // battery, spanning the battery body: the head's outline (from x 7 of 112 px) at the body's left edge, the
    // count's ink ending at its right edge (before the nub), the "×" midway (equal gaps to the head and the
    // number). The head's art (100 of 112 px tall, from y 5) is
    // 39.5 units tall (0.8 of the row).
    const float HeadK = PanelH * HU * 86f / 108f / 100f; // UI units per head art px

    void BuildEnemyCount(Transform root)
    {
        float cy = HpTop + PanelH * HU + 10 + PanelH * HU / 2, x0 = 16, k = HeadK;
        var rt = Rt("EnemyCount", root, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, Vector2.zero);
        enemyCount = rt.gameObject;
        enemyHead = KitImage(Rt("Head", rt, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(x0 - 7 * k, -(cy - 55 * k)), new Vector2(112 * k, 112 * k)), "HUD_EnemyAlive");
        enemyCountT = CountLabel(rt, "Count", "", cy);
        enemyCrossT = CountLabel(rt, "Cross", "×", cy);
    }

    Text CountLabel(RectTransform parent, string name, string text, float cy)
    {
        var t = UseBold(Label(Rt(name, parent, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -cy), new Vector2(200, 40)),
            text, 22, C(0xbae6fd), FontStyle.Bold, TextAnchor.MiddleCenter));
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.gameObject.AddComponent<KitTextCenter>();
        return t;
    }

    void UpdateEnemyIcons(int left)
    {
        if (left == shownLeft) return;
        shownLeft = left;
        enemyHead.sprite = K(left > 0 ? "HUD_EnemyAlive" : "HUD_EnemyDefeated");
        enemyCountT.text = left.ToString();
        if (InkSpan(enemyCountT, 0f, out float numMin, out float numMax) && InkSpan(enemyCrossT, 0f, out float xMin, out float xMax))
        {
            float right = 16 + 126 * BatFU + 0.7f, numLeft = right - (numMax - numMin); // the number's ink ends on the body's right edge (its glyph box runs ~0.7 past the ink)
            float headRight = 16 + 101 * HeadK;                                    // the head's outline: 101 px wide from x 7
            float crossLeft = (headRight + numLeft - (xMax - xMin)) / 2;           // equal gaps either side of the ×
            var n = enemyCountT.rectTransform; n.anchoredPosition = new Vector2(numLeft - numMin, n.anchoredPosition.y);
            var c = enemyCrossT.rectTransform; c.anchoredPosition = new Vector2(crossLeft - xMin, c.anchoredPosition.y);
        }
    }

    // ---------- notice card (UI_png_v2/key, mockups "Notice - Exit Open / Key Appeared / Locked") ----------
    // NoticeTop down and 49.6 units tall (as the HUD row), centred. Laid out in mockup px from the card body's
    // top-left (mockup 64, 84; body 948 x 110); NU = UI units per mockup px. The background (NOTICE_Bg) is
    // 9-sliced at NS = UI units per sprite px, so its corner accents, notch and stripes keep their shape.
    const float NU = PanelH * HU / 110f, NS = NU * 0.759f, NB = NU * 0.78f; // NB: UI units per badge / icon sprite px
    Image noticeBadge, noticeIcon;
    StageController.Notice shownNotice = (StageController.Notice)(-1);

    RectTransform NoticePart(string name, float mx, float my, float w, float h) =>
        Rt(name, notice.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0.5f, 0.5f), new Vector2((mx - 64) * NU, -(my - 84) * NU), new Vector2(w, h));

    void BuildNotice(Transform root)
    {
        float top = NoticeTop;
        notice = Rt("Notice", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -top), new Vector2(948 * NU, 110 * NU)).gameObject;
        var bg = Rt("Bg", notice.transform, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(-39 * NS, 47 * NS), new Vector2(948 * NU + 77 * NS, 110 * NU + 95 * NS));
        var bi = KitImage(bg, "NOTICE_Bg");
        bi.type = Image.Type.Sliced; bi.pixelsPerUnitMultiplier = 1f / NS;
        noticeBadge = KitImage(NoticePart("Badge", 129, 139, 128 * NB, 136 * NB), "NOTICE_Badge_Exit");
        noticeIcon = KitImage(NoticePart("Icon", 129, 139, 72 * NB, 72 * NB), "NOTICE_IconExit");
        Panel(NoticePart("Divider", 184.5f, 139, 1, 62 * NU), C(0x214a64), 0);
        // the title alone, one short line on the card's middle (the longer message line under it was dropped)
        noticeTitle = UseBold(Label(NoticePart("Title", 210 + 385, 139, 770 * NU, 16), "", 12, Color.white, FontStyle.Bold, TextAnchor.MiddleLeft));
        noticeTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        noticeTitle.gameObject.AddComponent<KitLetterSpacing>().Em = 0.25f;
        noticeTitle.gameObject.AddComponent<KitTextCenter>().fitWidth = true;
    }

    // Locked / ExitOpen / KeyAppeared: the card with that badge, icon, colour and text; anything else hides it.
    void ShowNotice(StageController.Notice n)
    {
        if (n == shownNotice) return;
        shownNotice = n;
        string badge, icon, title; Color col;
        switch (n)
        {
            case StageController.Notice.ExitOpen: badge = "NOTICE_Badge_Exit"; icon = "NOTICE_IconExit"; col = C(0x3bd68f); title = "EXIT OPEN"; break;
            case StageController.Notice.KeyAppeared: badge = "NOTICE_Badge_Key"; icon = "NOTICE_IconKey"; col = C(0xf2b53a); title = "KEY APPEARED"; break;
            case StageController.Notice.Locked: badge = "NOTICE_Badge_Locked"; icon = "NOTICE_IconLock"; col = C(0xe8404f); title = "LOCKED|notice"; break;
            case StageController.Notice.Cleared: badge = "NOTICE_Badge_Exit"; icon = "NOTICE_IconExit"; col = C(0xf2b53a); title = "CLEAR|notice"; break; // last boss down: the door ends the run
            default: notice.SetActive(false); return;
        }
        noticeBadge.sprite = K(badge);
        noticeIcon.sprite = K(icon); noticeIcon.color = col;
        noticeTitle.text = Loc.T(title); noticeTitle.color = col;
        if (n == StageController.Notice.Cleared) noticeTitle.text += "   " + GameManager.FormatTime(GameManager.RunTime); // the run's clear time (stopped at the kill)
        notice.SetActive(true);
    }

    Text stageCap;
    RectTransform stageDivider;

    // "STAGE | 1 - 3" spread evenly across the plate's inner frame: four equal gaps, inner frame -> STAGE -> divider ->
    // number -> inner frame. The inner frame (STAGE_Inner, 458 px at the plate's 0.4) has 3 px edge lines, so its
    // inside is 452 px. Each text is measured by its drawn glyphs (the generator's glyph boxes plus the letter
    // spacing KitLetterSpacing adds), not its advance width, so Hangul's wider side bearings do not skew it. Reruns
    // when the stage or the language changes.
    void PlaceStageDivider()
    {
        if (stageCap == null || stageDivider == null) return;
        var capRt = (RectTransform)stageCap.rectTransform.parent; var valRt = (RectTransform)stageT.rectTransform.parent; // the text fills its part
        float inner = 452 * 0.4f, divW = stageDivider.sizeDelta.x;
        if (!InkSpan(stageCap, 0.3f, out float capMin, out float capMax) || !InkSpan(stageT, 0.06f, out float valMin, out float valMax)) return;
        float capW = capMax - capMin, valW = valMax - valMin;
        float gap = Mathf.Max(4f, (inner - capW - divW - valW) / 4f);
        float x = -inner / 2 + gap; // the plate's centre is x 0
        var p = capRt.anchoredPosition; p.x = x - capMin; capRt.anchoredPosition = p;   // the ink starts at x
        x += capW + gap;
        p = stageDivider.anchoredPosition; p.x = x + divW / 2; stageDivider.anchoredPosition = p;
        x += divW + gap;
        p = valRt.anchoredPosition; p.x = x - valMin; valRt.anchoredPosition = p;
    }

    // The horizontal extent of a label's glyphs, in its own units (relative to its rect's centre), after
    // KitLetterSpacing (step em x font size per glyph, laid out from the left for left-aligned text, centred otherwise).
    static bool InkSpan(Text t, float em, out float min, out float max)
    {
        min = max = 0f;
        var gen = new TextGenerator();
        var size = t.rectTransform.rect.size;
        if (!gen.Populate(t.text, t.GetGenerationSettings(size))) return false;
        var v = gen.verts; float ppu = t.pixelsPerUnit;
        float lo = float.MaxValue, hi = float.MinValue; int quads = 0;
        for (int i = 0; i + 3 < v.Count; i += 4)
        {
            float a = Mathf.Min(v[i].position.x, v[i + 2].position.x), b = Mathf.Max(v[i].position.x, v[i + 2].position.x);
            if (b - a < 0.01f) continue; // spaces
            lo = Mathf.Min(lo, a); hi = Mathf.Max(hi, b); quads++;
        }
        if (quads == 0) return false;
        lo /= ppu; hi /= ppu;
        float spread = em * t.fontSize * (quads - 1);
        bool left = (int)t.alignment % 3 == 0;
        min = left ? lo : lo - spread / 2;
        max = left ? hi + spread : hi + spread / 2;
        return true;
    }

    void BuildBossHud(Transform root)
    {
        bossHud = Rt("BossHud", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -10 - HudDrop), new Vector2(1060 * BU, 115 * BU)).gameObject;

        BossPart("Frame", "BOSS_Frame", 40.7f + 1677 * BK / 2, 104.7f + 143 * BK / 2, 1677, 143);
        BossPart("Track", "BOSS_Track", 560.5f, 147.5f, 1587, 60);
        // trail and fill: 9-sliced so only their slanted ends keep their shape while the length follows the HP
        bossTrail = BossPart("Trail", "BOSS_Trail", FillL, 148, 162, 52);
        bossFill = BossPart("Fill", "BOSS_Fill", FillL, 148, 894, 116);
        foreach (var rt in new[] { bossTrail, bossFill })
        {
            var img = rt.GetComponent<Image>();
            img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f / (BK * BU);
        }
        bossEdge = BossPart("BottomEdge", "BOSS_Edge", FillL, 162, 813, 8);
        bossShine = BossPart("Shine", "BOSS_Shine", FillL, 148, 830, 52);
        bossHighlight = BossPart("Highlight", "BOSS_Highlight", FillL, 135, 776, 4);
        bossHead = BossPart("Head", "BOSS_Head", FillL, 147, 65, 105);
        BossPart("AccentTL", "BOSS_AccentTL", 104.1f, 135.7f, 167, 92);
        BossPart("AccentBR", "BOSS_AccentBR", 1010.2f, 163.7f, 165, 82);
        // phase line under the bar, ticks at 25 / 50 / 75 %
        BossPart("Baseline", "BOSS_Baseline", 557, 190, 1592, 2);
        for (int i = 1; i <= 3; i++) BossPart("Tick" + i * 25, "BOSS_Tick", 67 + 980 * i / 4f, 190, 15, 26);
        // label: ‖ STAGE n BOSS ———————▪   and three stripes on the right
        BossPart("Mark", "BOSS_Mark", 55, 89, 34, 56);
        BossPart("MarkDim", "BOSS_MarkDim", 63, 89, 6, 32);
        BossPart("Line", "BOSS_Line", 540, 89, 520, 2);
        BossPart("LineEnd", "BOSS_LineEnd", 703, 89, 10, 10);
        string[] stripes = { "BOSS_Stripe", "BOSS_Stripe1", "BOSS_Stripe2" };
        for (int i = 0; i < 3; i++) BossPart("Stripe" + i, stripes[i], 985 + 12 * i, 100, 26, 14);
        var title = BossPart("Title", null, 82 + 200, 89, 400 / (BK), 20 / BK); // a 400 x 20 mockup px box from x 82
        bossTitle = Label(title, "STAGE 1 BOSS", 13, C(0xffe4e6), FontStyle.Bold, TextAnchor.MiddleLeft);
        bossTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
        bossTitle.gameObject.AddComponent<KitLetterSpacing>().Em = 0.2f;
        bossTitle.gameObject.AddComponent<KitTextCenter>();
        var glow = bossTitle.gameObject.AddComponent<Outline>(); // the mockup's red glow
        glow.effectColor = C(0xf43f5e, 0.45f); glow.effectDistance = new Vector2(1.2f, -1.2f);
        UpdateBossHud(1f);
    }

    // f: boss HP fraction. The fill (with its shine, highlight, bottom edge and the white head) follows it at once;
    // the lighter damage trail behind it holds for a moment after a hit, then drains down to it.
    void UpdateBossHud(float f)
    {
        int world = sc != null ? GameManager.GetStageInfo(GameManager.Instance.Stage).world : 1;
        if (world != bossWorld) { bossWorld = world; bossTitle.text = $"{Loc.T("STAGE")} {world} {Loc.T("BOSS")}"; }

        if (f < bossShown) bossTrailHold = 0.35f;
        bossShown = f;
        if (bossTrailF < f) bossTrailF = f;
        else if ((bossTrailHold -= Time.deltaTime) <= 0f) bossTrailF = Mathf.MoveTowards(bossTrailF, f, 0.6f * Time.deltaTime);

        float w = FillMax * f; // visible fill width, mockup px
        bool any = w > 1f;
        foreach (var rt in new[] { bossFill, bossShine, bossHighlight, bossEdge, bossHead }) if (rt.gameObject.activeSelf != any) rt.gameObject.SetActive(any);
        if (any)
        {
            float m = 32 * BK; // the fill sprite's transparent margin
            BossSpan(bossFill, FillL - m, w + 65 * BK, 148, 116 * BK);
            BossSpan(bossShine, FillL, w, 148, 52 * BK);
            BossSpan(bossHighlight, FillL + 18, w - 30, 135, 4 * BK);
            BossSpan(bossEdge, FillL, w - 16, 162, 8 * BK);
            BossSpan(bossHead, FillL + w - 6 - 65 * BK / 2, 65 * BK, 147, 105 * BK);
        }
        float trailW = FillMax * (bossTrailF - f);
        bool trail = trailW > 1f;
        if (bossTrail.gameObject.activeSelf != trail) bossTrail.gameObject.SetActive(trail);
        if (trail) BossSpan(bossTrail, FillL + w - 20, trailW + 30, 148, 52 * BK);
    }

    void BuildOverlays(Transform root)
    {
        float cw;
        // start
        var card = KitPanel(root, "StartOverlay", out startO, "ORBIT BREAKER", 660, out cw);
        Label(card, "3D CYLINDRICAL RUN & GUN", 12, C(0x7dd3fc), FontStyle.Bold, TextAnchor.MiddleCenter).horizontalOverflow = HorizontalWrapMode.Overflow;
        Pad(card, 14);
        if (DebugOn)
        {
            var cap = Label(card, "TEMP TEST · STAGE SELECT", 11, C(0x94a3b8), FontStyle.Bold, TextAnchor.MiddleCenter);
            cap.name = "TestStageCaption";
            Size(cap.gameObject, cw, 16);
            var row = Node("DebugStage", card);
            Layout<HorizontalLayoutGroup>(row.gameObject, 8, 0, 0, TextAnchor.MiddleCenter);
            Size(row.gameObject, cw, 40);
            SmallBtn(row, "StageMinus", "−", () => ShiftDebugStage(-1), 56, 36, 16);
            debugStageT = Label(row, "", 14, C(0xfbbf24), FontStyle.Bold, TextAnchor.MiddleCenter);
            Size(debugStageT.gameObject, 200, 40);
            SmallBtn(row, "StagePlus", "+", () => ShiftDebugStage(1), 56, 36, 16);
#if UNITY_EDITOR
            // Level Editor's "Play this stage" presets the picker for the next Play.
            int pick = UnityEditor.SessionState.GetInt("OrbitBreaker.PlayStage", -1);
            if (pick >= GameConstants.TestStage) { debugStage = pick; UnityEditor.SessionState.EraseInt("OrbitBreaker.PlayStage"); }
#endif
            ShiftDebugStage(0);
            Pad(card, 8);
        }
        startBtn = KitBtn(card, "StartBtn", "START GAME", StartGame, 360, 77);
        KitBtn(card, "OptionsBtn", "OPTIONS", OpenSettings, 360, 77);

        // pause
        card = KitPanel(root, "PauseOverlay", out pauseO, "PAUSE", 660, out cw);
        resumeBtn = KitBtn(card, "ResumeBtn", "RESUME", TogglePause, 360, 77);
        KitBtn(card, "OptionsBtn", "OPTIONS", OpenSettings, 360, 77);
        KitBtn(card, "MainMenuBtn", "MAIN MENU", MainMenu, 360, 77); // back to the title
        KitBtn(card, "ExitBtn", "EXIT|menu", ExitGame, 360, 77).gameObject.SetActive(CanQuit); // web: no EXIT
        {
            // equal gaps between the visible shapes: title plate, the buttons (RESUME, OPTIONS, MAIN MENU, EXIT; no EXIT on
            // the web; no RESTART at all), bottom plate.
            // The buttons are BTN_Default drawn whole at 77 high: 40 transparent px above and below the box, of 196.
            int n = CanQuit ? 4 : 3;
            float free = KitPanelSpace(660, out float tb, out _), m = 77 * 40f / 196f, g = (free - n * (77 - 2 * m)) / (n + 1f);
            var crt = (RectTransform)card;
            crt.offsetMax = new Vector2(crt.offsetMax.x, -(tb + g - m));
            card.GetComponent<VerticalLayoutGroup>().spacing = g - 2 * m;
        }

        // game over
        card = KitPanel(root, "GameOverOverlay", out overO, "GAME OVER", 660, out cw);
        GameOverTitle(overO);
        // cards are 500 wide (as in the mockup), centred in the panel; content starts just under the title plate
        var cardRt = (RectTransform)card;
        cw = 500;
        // Four equal gaps: title plate -> cause card -> results -> TRY AGAIN -> bottom plate, measured between the visible
        // shapes (the plate/button sprites have transparent margins, in sprite px: TITLE_Plate 42 below its box in 240,
        // BOTTOM_Plate 39 above in 144, BTN 40 above and below in 196 at the 2.45 slice used here).
        // cards: 18 above the caption caps (11) and under the text; result cards: 16 gap, then the stage number (21);
        // the cause card: a wider 22 gap, then the reason (16). Heights are exactly that, so the screen's equal gaps
        // are measured between the visible cards.
        const float Cap = KitTextCenter.CapHeight, CardPad = 18, ResultGap = 16, CauseGap = 22;
        const float ResultsH = 2 * CardPad + 11 * Cap + ResultGap + 21 * Cap, CauseH = 2 * CardPad + 11 * Cap + CauseGap + 16 * Cap;
        const float BtnH = 80, BtnSlice = 2.45f;
        float btnM = 40f / BtnSlice;
        float gap = (KitPanelSpace(660, out float titleBottom, out _) - CauseH - ResultsH - (BtnH - 2 * btnM)) / 4f;
        cardRt.offsetMin = new Vector2((660 - cw) / 2, cardRt.offsetMin.y); cardRt.offsetMax = new Vector2(-(660 - cw) / 2, -(titleBottom + gap));
        var cause = InfoCard(card, "Cause");
        // card text: every label's box is exactly its cap height and its letters are centred in it (KitTextCenter), and the
        // block is centred in the card, so the space above the caption equals the space below the reason
        Layout<VerticalLayoutGroup>(cause.gameObject, (int)CauseGap, 18, (int)CardPad, TextAnchor.MiddleLeft, true);
        Size(cause.gameObject, cw, CauseH);
        Caption(cause, "CAUSE OF DEATH");
        // always one line: size 16 with a touch of tracking; a longer reason is scaled down to the card width (fitWidth)
        finalReason = UseBold(CapLabel(cause, "You ran out of health on the cylinder.", 16, C(0xf8fafc), 0.04f));
        finalReason.GetComponent<KitTextCenter>().fitWidth = true;
        Pad(card, gap);
        var res = Node("Results", card);
        Layout<HorizontalLayoutGroup>(res.gameObject, 18, 0, 0, TextAnchor.UpperCenter, true);
        Size(res.gameObject, cw, ResultsH);
        finalStage = Result(res, "STAGE REACHED");
        finalBest = Result(res, "BEST STAGE");
        Pad(card, gap - btnM); // the button sprite's own top margin makes up the rest
        // TRY AGAIN: the kit button 9-sliced into a long, thin bar (notch kept at the top right), as in the mockup
        var retry = KitBtn(card, "TryAgainBtn", "TRY AGAIN", Restart, 400, BtnH, 22);
        var retryImg = (Image)retry.targetGraphic;
        retryImg.type = Image.Type.Sliced; retryImg.pixelsPerUnitMultiplier = BtnSlice;
        foreach (Transform a in retry.transform) if (a.name.StartsWith("Arrow")) a.localScale = Vector3.zero; // no side arrows on this one

        // title a little smaller (fits between the plate's dot marks); the bottom plate's three dots stay all dim
        var go = overO.transform.Find("Panel");
        go.Find("TitlePlate").GetComponentInChildren<Text>().fontSize = 26;

        BuildSuccess(root);

        startO.SetActive(false); pauseO.SetActive(false); overO.SetActive(false); successO.SetActive(false);
    }

    // Free height inside a KitPanel of width w between the visible title plate (its box ends 42 px above the bottom of
    // its 240 px sprite) and the visible bottom plate (its box starts 39 px below the top of its 144 px sprite).
    // titleBottom: from the panel top to the plate's visible bottom; plateTop: from the panel bottom to the bottom plate's visible top.
    static float KitPanelSpace(float w, out float titleBottom, out float plateTop)
    {
        float k = w / 1644f, h = w * 1164f / 1644f, plateH = 0.2f * w * 144f / 380f; // same numbers as KitPanel
        titleBottom = (62 + 120 - 42) * k;
        plateTop = 64 * k + plateH / 2 - plateH * 39f / 144f;
        return h - titleBottom - plateTop;
    }

    // SUCCESS (mockup "Success - In game"): STAGE CLEARED / BEST STAGE cards, TRY AGAIN and MAIN MENU. Placed in mockup
    // pixels, mapped like the Options window: title plate visible bottom y 203, bottom plate visible top y 607, centre x 561.5.
    void BuildSuccess(Transform root)
    {
        KitPanel(root, "SuccessOverlay", out successO, "SUCCESS", 660, out _);
        var panel = successO.transform.Find("Panel");
        float k = KitPanelSpace(660, out float tb, out _) / (607f - 203f);
        Func<float, float> X = px => (px - 561.5f) * k, Y = py => tb + (py - 203f) * k;

        // cards: 261 x 95 px at x 292 / 570, y 265
        // left: the one-go time (failed tries of a stage left out), right: the total, every retry included
        successStage = Result(At("CleanTimeCard", panel, X(292 + 130.5f), Y(312.5f), 261 * k, 95 * k), "ONE-GO TIME", "TIME");
        successBest = Result(At("TotalTimeCard", panel, X(570 + 130.5f), Y(312.5f), 261 * k, 95 * k), "TOTAL TIME", "TIME");

        // buttons: visible 366 x 50 px at x 379, y 408 / 474 (the kit button, 9-sliced, notch kept)
        float visW = 366 * k, visH = 50 * k, m = 118f / visH; // BTN box 118 px high, 39 px margins
        string[] names = { "TRY AGAIN", "MAIN MENU" };
        UnityEngine.Events.UnityAction[] acts = { RestartFromFirst, MainMenu };
        float[] ys = { 433, 499 };
        for (int i = 0; i < 2; i++)
        {
            var slot = At(names[i] == "TRY AGAIN" ? "TryAgain" : "MainMenu", panel, X(562), Y(ys[i]), visW + 78f / m, visH + 78f / m);
            var b = KitBtn(slot, slot.name + "Btn", names[i], acts[i], -1, -1, 17);
            var img = (Image)b.targetGraphic;
            img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = m;
            foreach (Transform a in b.transform) if (a.name.StartsWith("Arrow")) a.localScale = Vector3.zero; // no side arrows here
        }

        var go = successO.transform.Find("Panel");
        go.Find("TitlePlate").GetComponentInChildren<Text>().fontSize = 26;
    }

    // "STAGE   1 - 1" box; returns the value label.
    Text Result(Transform row, string title, string unit = "STAGE")
    {
        var rt = InfoCard(row, "Result");
        Layout<VerticalLayoutGroup>(rt.gameObject, 16, 18, 18, TextAnchor.MiddleLeft, true); // text block centred, like the cause card
        Caption(rt, title);
        var line = Node("Line", rt);
        Layout<HorizontalLayoutGroup>(line.gameObject, 20, 0, 0, TextAnchor.LowerLeft); // cap-height boxes, bottoms aligned: STAGE sits on the number's baseline
        UseBold(CapLabel(line, unit, 12, C(0x94a3b8), 0.2f));
        return CapLabel(line, "1 - 1", 21, C(0xf8fafc), 0.06f);
    }

    // One-line label whose layout box is exactly its cap height, letters centred in it: stacked in a layout, the gaps
    // between such labels and around them are the real visible gaps.
    Text CapLabel(Transform parent, string text, int size, Color col, float tracking)
    {
        var t = Label(parent, text, size, col, FontStyle.Bold, TextAnchor.MiddleLeft);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        if (tracking != 0f) t.gameObject.AddComponent<KitLetterSpacing>().Em = tracking;
        t.gameObject.AddComponent<KitTextCenter>();
        Size(t.gameObject, -1, KitTextCenter.CapHeight * size);
        return t;
    }

    // Game-over info box: an octagon frame, all four corners cut, thin sky border, dark navy fill. Drawn from the kit's
    // BOTTOM_Plate (copied as CARD_Frame, 9-slice borders set in UiKitImport) with its centre - the dots - left out and
    // refilled with the plate's own navy. The frame is a child that overhangs the card by the sprite's transparent margin,
    // so the card's rect is exactly the visible box.
    const float CardSlice = 1.8f; // sprite px per UI unit: a ~9.5 unit corner cut, as in the mockup
    RectTransform InfoCard(Transform parent, string name)
    {
        var rt = Node(name, parent);
        var frame = Node("Frame", rt);
        frame.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        frame.offsetMin = new Vector2(-40f, -48f) / CardSlice; frame.offsetMax = new Vector2(40f, 39f) / CardSlice; // margins: 40 l/r, 48 bottom, 39 top (px)
        var img = KitImage(frame, "CARD_Frame");
        img.type = Image.Type.Sliced; img.fillCenter = false; img.pixelsPerUnitMultiplier = CardSlice;
        img.color = Color.white; // colours are baked into CARD_Frame.png: fill #0A1A2A, border #38607E (mockup)
        var fill = Node("Fill", frame);
        var b = K("CARD_Frame").border; // l, b, r, t
        fill.offsetMin = new Vector2(b.x, b.y) / CardSlice; fill.offsetMax = -new Vector2(b.z, b.w) / CardSlice;
        var fi = fill.gameObject.AddComponent<Image>();
        fi.color = C(0x0a1a2a); fi.raycastTarget = false; // same fill as the frame sprite
        return rt;
    }

    // Small caption: a sky tick, then wide-spaced pale-blue caps ("| CAUSE OF DEATH").
    Text Caption(Transform parent, string text)
    {
        var row = Node("Caption", parent);
        Layout<HorizontalLayoutGroup>(row.gameObject, 6, 0, 0, TextAnchor.MiddleLeft);
        var tick = Node("Tick", row);
        KitImage(tick, "TICK"); // UI_png_v2 "Title top tick", stood upright as a bar
        Size(tick.gameObject, 3, KitTextCenter.CapHeight * 11); // tick as tall as the caps
        return UseBold(CapLabel(row, text, 11, C(0x7dd3fc, 0.9f), 0.22f));
    }
}
