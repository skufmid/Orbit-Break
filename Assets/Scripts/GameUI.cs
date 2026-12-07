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

    // HUD key icons (Assets/Art/UI/Key), set on the Game object in Main.unity: not appeared / appeared / taken.
    public Texture2D KeyLocked, KeyAppeared, KeyCollected;
    static Color C(int rgb, float a = 1f) => GameConstants.Hex(rgb, a);

    Font font;
    Sprite round, ring, square;
    Texture2D radial;
    GameManager gm; PlayerController player; StageController sc;

    Image[] hpCells;
    int hpPer;
    Button startBtn, resumeBtn;
    Text scoreT, stageT, enemiesT, exitT, muteT, bossLabel, bossHpT, bannerT, finalReason, finalStage, finalBest;
    GameObject banner, bossHud, startO, pauseO, overO;
    RectTransform bossFill;
    RawImage flash;
    RectTransform keyArrow, canvasRt;
    GameObject keyStat;
    RawImage keyIcon;
    static float keyPopT; // > 0: the key icon pops after a pick-up
    float flashT;
    int lastHp = -1, lastScore = -1, lastEnemies = -1; string lastStage, lastExit;
    GameState shown = (GameState)(-1);
    readonly System.Collections.Generic.List<(Text t, string ko)> tr = new System.Collections.Generic.List<(Text, string)>(); // every Label with its Korean source text
    string lastReason;

    void Awake()
    {
        if (KeyLocked == null || KeyAppeared == null || KeyCollected == null)
            throw new MissingReferenceException("[OrbitBreaker] GameUI에 열쇠 아이콘(Assets/Art/UI/Key)이 지정되지 않았습니다.");
        font = Resources.Load<Font>("UIKit/Fonts/Orbitron-Black") ?? Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Segoe UI Symbol" }, 16);
        MakeSprites();
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }
        BuildUI();
        Loc.Changed += RefreshLoc;
    }

    void Start()
    {
        gm = GameManager.Instance; player = PlayerController.Instance; sc = StageController.Instance; // Start: all Awakes have run
        if (player != null) player.Damaged += _ => flashT = 0.16f;
        gm.GameOver += OnGameOver;
    }

    void OnDestroy() { Loc.Changed -= RefreshLoc; if (gm != null) gm.GameOver -= OnGameOver; }

    // ---------- per-frame ----------

    void Update()
    {
        if (gm == null) return;
        var kb = Keyboard.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame) { if (settingsOpen) CloseSettings(); else TogglePause(); }
        else if (kb != null && kb.pKey.wasPressedThisFrame && !settingsOpen) TogglePause();

        if (gm.State != shown)
        {
            shown = gm.State;
            startO.SetActive(shown == GameState.Start);
            pauseO.SetActive(shown == GameState.Paused);
            overO.SetActive(shown == GameState.GameOver);
            if (!settingsOpen) SelectFirst();
        }
        // a selected button must not react to Space/Enter while playing (Space is jump)
        if (gm.State == GameState.Playing && EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null)
            EventSystem.current.SetSelectedGameObject(null);

        if (player != null && player.Hp != lastHp)
        {
            lastHp = player.Hp;
            for (int i = 0; i < hpCells.Length; i++) hpCells[i].sprite = K(lastHp > i * hpPer ? "HP_Cell_On" : "HP_Cell_Off");
        }
        if (gm.Score != lastScore) scoreT.text = (lastScore = gm.Score).ToString();
        if (sc != null)
        {
            if (sc.StageLabel != lastStage) stageT.text = lastStage = sc.StageLabel;
            if (sc.EnemiesRemaining != lastEnemies) enemiesT.text = (lastEnemies = sc.EnemiesRemaining).ToString();
            string exit = sc.ExitOpen ? "OPEN" : "LOCKED"; // boss stages have a door and key too
            if (exit != lastExit)
            {
                lastExit = exit;
                exitT.text = Loc.T(exit);
                exitT.color = sc.ExitOpen ? C(0x10b981) : C(0x94a3b8);
            }
            bool boss = sc.BossActive;
            if (bossHud.activeSelf != boss) bossHud.SetActive(boss);
            if (boss)
            {
                bossLabel.text = $"STAGE {sc.StageLabel}";
                bossHpT.text = $"{sc.BossHp} / {sc.BossMaxHp}";
                bossFill.anchorMax = new Vector2(Mathf.Clamp01(sc.BossHp / (float)sc.BossMaxHp), 1f);
            }
            if (!keyStat.activeSelf) keyStat.SetActive(true);
            var tex = sc.KeyState == StageController.KeyStage.Collected ? KeyCollected : sc.KeyState == StageController.KeyStage.Appeared ? KeyAppeared : KeyLocked;
            if (keyIcon.texture != tex) keyIcon.texture = tex;
            keyPopT -= Time.unscaledDeltaTime;
            keyIcon.rectTransform.localScale = Vector3.one * (1f + 0.6f * Mathf.Max(0f, keyPopT) / 0.5f);
            UpdateKeyArrow();
            string b = sc.BannerText;
            if (banner.activeSelf != (b != null)) banner.SetActive(b != null);
            if (b != null && bannerT.text != b) bannerT.text = b;
        }
        // damage flash: full for ~0.16s, then fades out
        flashT -= Time.unscaledDeltaTime;
        var fc = flash.color;
        fc.a = flashT > 0f ? 1f : Mathf.MoveTowards(fc.a, 0f, Time.unscaledDeltaTime / 0.12f);
        flash.color = fc;
    }

    public static void FlashKey() => keyPopT = 0.5f;

    // Key marker: a down arrow above the key when it is on screen, else an arrow on the screen edge pointing at it.
    void UpdateKeyArrow()
    {
        var cam = Camera.main;
        bool show = sc.KeyItemActive && cam != null && player != null;
        if (keyArrow.gameObject.activeSelf != show) keyArrow.gameObject.SetActive(show);
        if (!show) return;

        Vector2 size = canvasRt.rect.size;
        const float m = 36f; // edge margin (canvas units)
        float diff = CylMath.AngleDiff(sc.KeyItemTheta, player.Theta);
        Vector3 sp = cam.WorldToScreenPoint(sc.KeyItemWorld);
        Vector2 target = new Vector2(sp.x / Screen.width * size.x, sp.y / Screen.height * size.y);
        bool behind = Mathf.Abs(diff) > Mathf.PI * 0.5f || sp.z <= 0f; // past the cylinder's silhouette
        if (behind) target = new Vector2(diff > 0f ? size.x + 100f : -100f, Mathf.Clamp(target.y, m, size.y - m));

        Vector2 pos = new Vector2(Mathf.Clamp(target.x, m, size.x - m), Mathf.Clamp(target.y, m, size.y - m));
        Vector2 dir;
        if (pos == target) { pos.y = Mathf.Min(pos.y + 40f, size.y - m); dir = Vector2.down; } // on screen: hover above the item
        else dir = (target - pos).normalized;
        keyArrow.anchoredPosition = pos;
        keyArrow.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg + 90f); // the glyph points down
    }

    // ---------- actions ----------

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
        if (DebugOn && debugStage != 1) StageController.Instance.JumpToStage(debugStage);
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

    void ExitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void Restart()
    {
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void ToggleMute()
    {
        SoundFX.Muted = !SoundFX.Muted;
        muteT.text = Loc.T(SoundFX.Muted ? "♪ Muted" : "♪ Sound");
    }

    void OnGameOver(string reason)
    {
        int best = PlayerPrefs.GetInt(BestKey, 0);
        if (gm.Stage > best) { best = gm.Stage; PlayerPrefs.SetInt(BestKey, best); PlayerPrefs.Save(); }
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

    Text Stat(Transform parent, string label, string value, int valueSize = 18)
    {
        var rt = Node("Stat", parent);
        Layout<VerticalLayoutGroup>(rt.gameObject, 2);
        Label(rt, label, 11, C(0x94a3b8), FontStyle.Bold);
        return Label(rt, value, valueSize, C(0xf8fafc), FontStyle.Bold);
    }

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
        keyArrow = Rt("KeyArrow", root, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40, 40));
        Label(keyArrow, "▼", 30, C(0xfbbf24), FontStyle.Bold, TextAnchor.MiddleCenter);
        keyArrow.gameObject.SetActive(false);
        banner = Pill(root, "StageBanner", -132, C(0x10b981, 0.92f), "", C(0x06281e), 13, out bannerT);
        BuildBossHud(root);
        BuildOverlays(root);
        BuildSettings(root); // last: drawn over the start and pause screens
        banner.SetActive(false); bossHud.SetActive(false);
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
        var col = Rt("HudLeft", root, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -12), Vector2.zero);
        Layout<VerticalLayoutGroup>(col.gameObject, 6);
        Fit(col.gameObject);

        // health: one cell per EnemyDamage hit points (a hit takes one cell)
        hpPer = Mathf.Max(1, GameTuning.I.EnemyDamage);
        hpCells = new Image[Mathf.Clamp(Mathf.CeilToInt(GameTuning.I.MaxHp / (float)hpPer), 1, 20)];
        var hp = Node("HpPanel", col);
        Panel(hp, C(0x0a101e, 0.72f), 10, true, C(0x38bdf8, 0.35f));
        Layout<VerticalLayoutGroup>(hp.gameObject, 4, 12, 8);
        Label(hp, "HP", 11, C(0x7dd3fc), FontStyle.Bold);
        var cells = Node("Cells", hp);
        Layout<HorizontalLayoutGroup>(cells.gameObject, 3);
        for (int i = 0; i < hpCells.Length; i++)
        {
            var c = Node("Cell", cells);
            hpCells[i] = KitImage(c, "HP_Cell_On");
            Size(c.gameObject, 28, 18);
        }

        var stats = Node("StatsPanel", col);
        Panel(stats, C(0x0a101e, 0.72f), 10, true, C(0x38bdf8, 0.35f));
        Layout<HorizontalLayoutGroup>(stats.gameObject, 16, 12, 8);
        scoreT = Stat(stats, "SCORE", "0");
        enemiesT = Stat(stats, "ENEMIES", "0");
        exitT = Stat(stats, "EXIT", "LOCKED", 15);
        var key = Node("KeyStat", stats);
        Layout<VerticalLayoutGroup>(key.gameObject, 2);
        Label(key, "KEY", 11, C(0x7dd3fc), FontStyle.Bold);
        keyIcon = Node("KeyIcon", key).gameObject.AddComponent<RawImage>();
        keyIcon.raycastTarget = false;
        keyIcon.texture = KeyLocked;
        Size(keyIcon.gameObject, 26, 26);
        keyStat = key.gameObject;

        // stage plate, top centre
        var plate = Rt("StagePlate", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -6), new Vector2(210, 60));
        KitImage(plate, "TITLE_Plate");
        Layout<HorizontalLayoutGroup>(plate.gameObject, 8, 0, 0, TextAnchor.MiddleCenter);
        stageT = Label(plate, "1-1", 22, C(0xe0f2fe), FontStyle.Bold, TextAnchor.MiddleCenter);
        stageT.horizontalOverflow = HorizontalWrapMode.Overflow;
        Label(plate, "STAGE", 11, C(0x7dd3fc), FontStyle.Bold, TextAnchor.MiddleCenter).horizontalOverflow = HorizontalWrapMode.Overflow;

        var actions = Rt("HudActions", root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -12), Vector2.zero);
        Layout<HorizontalLayoutGroup>(actions.gameObject, 8);
        Fit(actions.gameObject);
        SmallBtn(actions, "PauseBtn", "II Pause", TogglePause, 124, 40, 12, false);
        var mute = SmallBtn(actions, "MuteBtn", "♪ Sound", ToggleMute, 112, 40, 12, false);
        muteT = mute.GetComponentInChildren<Text>();
    }

    void BuildBossHud(Transform root)
    {
        var rt = Rt("BossHud", root, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -108), new Vector2(340, 0));
        Panel(rt, C(0x0f172a, 0.88f), 12, true, C(0xf43f5e, 0.5f));
        Layout<VerticalLayoutGroup>(rt.gameObject, 5, 12, 8, TextAnchor.UpperLeft, true);
        Fit(rt.gameObject, false, true);
        bossHud = rt.gameObject;
        var top = Node("Row", rt);
        Layout<HorizontalLayoutGroup>(top.gameObject, 0, 0, 0, TextAnchor.UpperLeft, true);
        bossLabel = Label(top, "BOSS", 12, C(0xfda4af), FontStyle.Bold);
        bossHpT = Label(top, "10 / 10", 12, C(0xfda4af), FontStyle.Bold, TextAnchor.MiddleRight);
        var barBg = Node("Bar", rt);
        Panel(barBg, C(0x1e293b, 0.9f), 5);
        Size(barBg.gameObject, -1, 10);
        var fill = Rt("Fill", barBg, Vector2.zero, Vector2.one, new Vector2(0, 0.5f), Vector2.zero, Vector2.zero);
        Panel(fill, C(0xf43f5e), 5);
        bossFill = fill;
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
        KitBtn(card, "RestartBtn", "RESTART", Restart, 360, 77);
        KitBtn(card, "OptionsBtn", "OPTIONS", OpenSettings, 360, 77);
        KitBtn(card, "ExitBtn", "EXIT|menu", ExitGame, 360, 77);
        card.GetComponent<VerticalLayoutGroup>().spacing = -8;

        // game over
        card = KitPanel(root, "GameOverOverlay", out overO, "GAME OVER", 660, out cw);
        var cause = Node("Cause", card);
        Panel(cause, C(0x0b1626, 0.9f), 8, true, C(0x38bdf8, 0.35f));
        Layout<VerticalLayoutGroup>(cause.gameObject, 2, 22, 8, TextAnchor.MiddleLeft, true);
        Size(cause.gameObject, cw, 64);
        var bar = Rt("RedBar", cause, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(9, 0), new Vector2(7, 38));
        bar.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Panel(bar, C(0xe0414f), 0);
        Label(cause, "CAUSE OF DEATH", 11, C(0x7dd3fc), FontStyle.Bold);
        finalReason = Label(cause, "You ran out of health on the cylinder.", 14, C(0xf1f5f9), FontStyle.Bold);
        Pad(card, 12);
        var res = Node("Results", card);
        Layout<HorizontalLayoutGroup>(res.gameObject, 12, 0, 0, TextAnchor.UpperCenter, true);
        Size(res.gameObject, cw, 74);
        finalStage = Result(res, "STAGE REACHED");
        finalBest = Result(res, "BEST STAGE");
        Pad(card, 14);
        KitBtn(card, "TryAgainBtn", "TRY AGAIN", Restart, 300, 64);

        startO.SetActive(false); pauseO.SetActive(false); overO.SetActive(false);
    }

    // "STAGE   1 - 1" box; returns the value label.
    Text Result(Transform row, string title)
    {
        var rt = Node("Result", row);
        Panel(rt, C(0x0b1626, 0.9f), 8, true, C(0x38bdf8, 0.35f));
        Layout<VerticalLayoutGroup>(rt.gameObject, 6, 14, 8, TextAnchor.UpperLeft, true);
        Label(rt, title, 11, C(0x7dd3fc), FontStyle.Bold);
        var line = Node("Line", rt);
        Layout<HorizontalLayoutGroup>(line.gameObject, 12, 0, 0, TextAnchor.LowerLeft);
        var l = Label(line, "STAGE", 11, C(0x94a3b8), FontStyle.Bold, TextAnchor.LowerLeft);
        l.horizontalOverflow = HorizontalWrapMode.Overflow;
        var v = Label(line, "1 - 1", 22, C(0xf8fafc), FontStyle.Bold, TextAnchor.LowerLeft);
        v.horizontalOverflow = HorizontalWrapMode.Overflow;
        return v;
    }
}
