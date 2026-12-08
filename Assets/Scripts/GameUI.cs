using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Port of the HTML overlay UI (#hud, boss hud, banner, modals). Built in code at startup on the KitUI base (kit font, widgets,
// settings window). No radar (dropped by decision).
public partial class GameUI : KitUI
{
    const string BestKey = "orbit_breaker_best_stage";

    // HUD key icons (Assets/Art/UI/Key), set on the Game object in Main.unity: not appeared / appeared / taken.
    public Texture2D KeyLocked, KeyAppeared, KeyCollected;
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
    string lastReason;

    void Awake()
    {
        if (KeyLocked == null || KeyAppeared == null || KeyCollected == null)
            throw new MissingReferenceException("[OrbitBreaker] GameUI에 열쇠 아이콘(Assets/Art/UI/Key)이 지정되지 않았습니다.");
        InitKit();
        MakeRadial();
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
            string exit = sc.ExitOpen ? "OPEN" : sc.IsBossStage ? "BOSS" : "LOCKED"; // boss stages: no key, the door appears open
            if (exit != lastExit)
            {
                lastExit = exit;
                exitT.text = Loc.T(exit);
                exitT.color = sc.ExitOpen ? C(0x10b981) : sc.IsBossStage ? C(0xf43f5e) : C(0x94a3b8);
            }
            bool boss = sc.BossActive;
            if (bossHud.activeSelf != boss) bossHud.SetActive(boss);
            if (boss)
            {
                bossLabel.text = $"STAGE {sc.StageLabel}";
                bossHpT.text = $"{sc.BossHp} / {sc.BossMaxHp}";
                bossFill.anchorMax = new Vector2(Mathf.Clamp01(sc.BossHp / (float)sc.BossMaxHp), 1f);
            }
            if (keyStat.activeSelf == sc.IsBossStage) keyStat.SetActive(!sc.IsBossStage);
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

    // Pause > TITLE SCREEN: back to the Title scene (the run is dropped; the BGM keeps playing, back at full volume there).
    void GoToTitle() => SceneManager.LoadScene(TitleFlow.TitleScene);

    // ---------- settings window (KitUI.Settings) ----------

    protected override void OnSettingsOpened() { startO.SetActive(false); pauseO.SetActive(false); }

    protected override void OnSettingsClosed()
    {
        startO.SetActive(shown == GameState.Start); pauseO.SetActive(shown == GameState.Paused);
        SelectFirst();
        if (player != null) player.HoldFire = true; // a click that closed the window must not fire the first shot
    }

    // Language changed (or reset): re-apply every translated text.
    void RefreshLoc()
    {
        RelabelAll();
        muteT.text = Loc.T(SoundFX.Muted ? "♪ Muted" : "♪ Sound");
        lastExit = null; // Update rebuilds the exit text
        if (gm != null && gm.State == GameState.GameOver && lastReason != null) finalReason.text = Loc.T(lastReason);
        if (debugStageT != null) ShiftDebugStage(0);
        RefreshSettingsVisual();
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

    // red edge vignette for the damage flash
    void MakeRadial()
    {
        radial = new Texture2D(128, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float t = Mathf.Sqrt((x - 63.5f) * (x - 63.5f) + (y - 63.5f) * (y - 63.5f)) / (64f * 1.4142f);
                radial.SetPixel(x, y, new Color(244 / 255f, 63 / 255f, 94 / 255f, 0.55f * Mathf.Clamp01((t - 0.4f) / 0.6f)));
            }
        radial.Apply();
    }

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
        Transform root = MakeCanvas("UI Canvas");

        flash = Node("DamageFlash", root).gameObject.AddComponent<RawImage>();
        flash.texture = radial; flash.raycastTarget = false; flash.color = new Color(1, 1, 1, 0);

        BuildHud(root);
        canvasRt = (RectTransform)root;
        KeyHint.Create(canvasRt); // 1-1: W A S D + fire keycaps over the player until each has been pressed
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
        resumeBtn = KitBtn(card, "ResumeBtn", "RESUME", TogglePause, 310, 66);
        KitBtn(card, "RestartBtn", "RESTART", Restart, 310, 66);
        KitBtn(card, "OptionsBtn", "OPTIONS", OpenSettings, 310, 66);
        KitBtn(card, "TitleBtn", "TITLE SCREEN", GoToTitle, 310, 66);
        KitBtn(card, "ExitBtn", "EXIT|menu", ExitGame, 310, 66);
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
