using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Port of the HTML overlay UI (#hud, boss hud, warning, banner, modals, touch buttons). Built in code at startup.
// No radar (dropped by decision). Text uses legacy UI.Text with an OS font because the default font has no Korean.
public class GameUI : MonoBehaviour
{
    const string BestKey = "orbit_breaker_best";
    static Color C(int rgb, float a = 1f) => GameConstants.Hex(rgb, a);

    Font font;
    Sprite round, ring, heart, square;
    Texture2D radial;
    GameManager gm; PlayerController player; StageController sc;

    Image[] hearts = new Image[GameConstants.MaxHp];
    Text scoreT, stageT, enemiesT, exitT, muteT, bossLabel, bossHpT, bannerT, finalReason, finalScore, finalBest;
    GameObject warning, banner, bossHud, startO, pauseO, overO;
    RectTransform bossFill;
    RawImage flash;
    float flashT;
    int lastHp = -1, lastScore = -1, lastEnemies = -1; string lastStage, lastExit;
    GameState shown = (GameState)(-1);

    void Awake()
    {
        TouchInput.Clear();
        font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Segoe UI Symbol" }, 16);
        MakeSprites();
        if (FindFirstObjectByType<EventSystem>() == null)
        {
            var es = new GameObject("EventSystem");
            es.AddComponent<EventSystem>();
            es.AddComponent<InputSystemUIInputModule>();
        }
        BuildUI();
    }

    void Start()
    {
        gm = GameManager.Instance; player = PlayerController.Instance; sc = StageController.Instance; // Start: all Awakes have run
        if (player != null) player.Damaged += _ => flashT = 0.16f;
        gm.GameOver += OnGameOver;
    }

    void OnDestroy() { if (gm != null) gm.GameOver -= OnGameOver; }

    // ---------- per-frame ----------

    void Update()
    {
        if (gm == null) return;
        var kb = Keyboard.current;
        if (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.pKey.wasPressedThisFrame)) TogglePause();

        if (gm.State != shown)
        {
            shown = gm.State;
            startO.SetActive(shown == GameState.Start);
            pauseO.SetActive(shown == GameState.Paused);
            overO.SetActive(shown == GameState.GameOver);
            if (shown != GameState.Playing) TouchInput.Clear();
        }

        if (player != null && player.Hp != lastHp)
        {
            lastHp = player.Hp;
            for (int i = 0; i < hearts.Length; i++)
            {
                bool lost = i >= lastHp;
                hearts[i].color = lost ? C(0x475569, 0.2f) : C(0xf43f5e);
                hearts[i].transform.localScale = Vector3.one * (lost ? 0.85f : 1f);
            }
        }
        if (gm.Score != lastScore) scoreT.text = (lastScore = gm.Score).ToString();
        if (sc != null)
        {
            if (sc.StageLabel != lastStage) stageT.text = lastStage = sc.StageLabel;
            if (sc.EnemiesRemaining != lastEnemies) enemiesT.text = (lastEnemies = sc.EnemiesRemaining).ToString();
            string exit = sc.IsBossStage ? "보스전" : sc.ExitOpen ? "열림" : "닫힘";
            if (exit != lastExit)
            {
                lastExit = exit;
                exitT.text = exit;
                exitT.color = sc.IsBossStage ? C(0xf43f5e) : sc.ExitOpen ? C(0x10b981) : C(0x94a3b8);
            }
            bool boss = sc.BossActive;
            if (bossHud.activeSelf != boss) bossHud.SetActive(boss);
            if (boss)
            {
                bossLabel.text = $"STAGE {sc.StageLabel}";
                bossHpT.text = $"{sc.BossHp} / {sc.BossMaxHp}";
                bossFill.anchorMax = new Vector2(Mathf.Clamp01(sc.BossHp / (float)sc.BossMaxHp), 1f);
            }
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

    // SelfDanger is stamped with the frame number by PlayerProjectile.Update, so read it after all Updates.
    void LateUpdate()
    {
        if (gm == null) return;
        bool danger = PlayerProjectile.SelfDanger && gm.State == GameState.Playing;
        if (warning.activeSelf != danger) warning.SetActive(danger);
    }

    // ---------- actions ----------

    void TogglePause()
    {
        if (gm.State == GameState.Playing) gm.State = GameState.Paused;
        else if (gm.State == GameState.Paused) gm.State = GameState.Playing;
    }

    static bool DebugOn => Application.isEditor || Debug.isDebugBuild;
    int debugStage = 1;
    Text debugStageT;

    void StartGame()
    {
        if (gm.State != GameState.Start) return;
        if (DebugOn && debugStage != 1) StageController.Instance.JumpToStage(debugStage);
        gm.State = GameState.Playing;
    }

    void ShiftDebugStage(int d)
    {
        debugStage = Mathf.Clamp(debugStage + d, 1, GameConstants.DebugMaxStage);
        var i = GameManager.GetStageInfo(debugStage);
        debugStageT.text = "스테이지  " + (i.isBoss ? i.label + " BOSS" : i.label);
    }

    void Restart()
    {
        GameManager.SkipStart = true;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void ToggleMute()
    {
        SoundFX.Muted = !SoundFX.Muted;
        muteT.text = SoundFX.Muted ? "♪ 음소거" : "♪ 소리";
    }

    void OnGameOver(string reason)
    {
        int best = PlayerPrefs.GetInt(BestKey, 0);
        if (gm.Score > best) { best = gm.Score; PlayerPrefs.SetInt(BestKey, best); PlayerPrefs.Save(); }
        finalReason.text = reason;
        finalScore.text = gm.Score.ToString();
        finalBest.text = $"{best} (Stage {GameManager.GetStageInfo(gm.Stage).label})";
    }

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
        // heart: implicit curve (x^2+y^2-1)^3 - x^2 y^3 <= 0
        heart = MakeSprite(64, (x, y) =>
        {
            float u = (x - 32f) / 22f, v = (y - 30f) / 22f;
            float a = u * u + v * v - 1f;
            return a * a * a - u * u * v * v * v <= 0f ? 1f : 0f;
        }, false);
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
        t.font = font; t.text = text; t.fontSize = size; t.color = col; t.fontStyle = style; t.alignment = align;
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

    Button MakeButton(Transform parent, string name, string text, Color bg, Color fg, int fontSize, UnityEngine.Events.UnityAction onClick, bool border = true)
    {
        var rt = Node(name, parent);
        var img = Panel(rt, bg, 10, border, C(0x94a3b8, 0.3f));
        img.raycastTarget = true;
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img;
        b.colors = new ColorBlock { normalColor = Color.white, highlightedColor = new Color(1.25f, 1.25f, 1.25f), pressedColor = new Color(0.8f, 0.8f, 0.8f), selectedColor = Color.white, disabledColor = Color.gray, colorMultiplier = 1f, fadeDuration = 0.08f };
        b.onClick.AddListener(onClick);
        var t = Label(rt, text, fontSize, fg, FontStyle.Bold, TextAnchor.MiddleCenter);
        var tr = (RectTransform)t.transform; tr.offsetMin = new Vector2(12, 6); tr.offsetMax = new Vector2(-12, -6);
        return b;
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
        warning = Pill(root, "SelfWarning", -96, C(0xf59e0b, 0.9f), "⚠ 내 투사체가 뒤에서 다가옵니다!", C(0x0f172a), 13, out _);
        banner = Pill(root, "StageBanner", -132, C(0x10b981, 0.92f), "", C(0x06281e), 13, out bannerT);
        BuildBossHud(root);
        BuildTouch(root);
        BuildOverlays(root);
        warning.SetActive(false); banner.SetActive(false); bossHud.SetActive(false);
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
        var panel = Rt("HudPanel", root, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -12), Vector2.zero);
        Panel(panel, C(0x0a101e, 0.72f), 12, true, C(0x38bdf8, 0.25f));
        Layout<HorizontalLayoutGroup>(panel.gameObject, 16, 14, 10);
        Fit(panel.gameObject);

        var hp = Node("Hp", panel);
        Layout<VerticalLayoutGroup>(hp.gameObject, 4);
        Label(hp, "체력", 11, C(0x94a3b8), FontStyle.Bold);
        var row = Node("Hearts", hp);
        Layout<HorizontalLayoutGroup>(row.gameObject, 5);
        for (int i = 0; i < hearts.Length; i++)
        {
            var h = Node("Heart", row);
            hearts[i] = h.gameObject.AddComponent<Image>(); hearts[i].sprite = heart; hearts[i].raycastTarget = false;
            Size(h.gameObject, 18, 16);
        }
        scoreT = Stat(panel, "점수", "0");
        stageT = Stat(panel, "스테이지", "1-1");
        enemiesT = Stat(panel, "남은 적", "0");
        exitT = Stat(panel, "출구", "닫힘", 15);

        var actions = Rt("HudActions", root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-16, -12), Vector2.zero);
        Layout<HorizontalLayoutGroup>(actions.gameObject, 8);
        Fit(actions.gameObject);
        var pause = MakeButton(actions, "PauseBtn", "II 일시정지", C(0x0f172a, 0.85f), C(0xe2e8f0), 13, TogglePause);
        var mute = MakeButton(actions, "MuteBtn", "♪ 소리", C(0x0f172a, 0.85f), C(0xe2e8f0), 13, ToggleMute);
        muteT = mute.GetComponentInChildren<Text>();
        Size(pause.gameObject, 110, 36); Size(mute.gameObject, 96, 36);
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

    void BuildTouch(Transform root)
    {
        var left = Rt("TouchLeft", root, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(16, 18), Vector2.zero);
        Layout<HorizontalLayoutGroup>(left.gameObject, 10, 0, 0, TextAnchor.LowerLeft); Fit(left.gameObject);
        Touch(left, "◀", 58, 16, C(0x0f172a, 0.7f), C(0x94a3b8, 0.35f), C(0xf8fafc), v => TouchInput.Left = v);
        Touch(left, "▼", 58, 16, C(0x0f172a, 0.7f), C(0x94a3b8, 0.35f), C(0xf8fafc), v => TouchInput.Down = v);
        Touch(left, "▶", 58, 16, C(0x0f172a, 0.7f), C(0x94a3b8, 0.35f), C(0xf8fafc), v => TouchInput.Right = v);
        var right = Rt("TouchRight", root, new Vector2(1, 0), new Vector2(1, 0), new Vector2(1, 0), new Vector2(-16, 18), Vector2.zero);
        Layout<HorizontalLayoutGroup>(right.gameObject, 10, 0, 0, TextAnchor.LowerRight); Fit(right.gameObject);
        Touch(right, "발사", 68, 34, C(0xf59e0b, 0.25f), C(0xfbbf24, 0.6f), C(0xfde68a), v => TouchInput.Shoot = v, 14);
        Touch(right, "점프", 64, 32, C(0x0ea5e9, 0.25f), C(0x38bdf8, 0.55f), C(0xf8fafc), v => { if (v) TouchInput.QueueJump(); }, 14);
    }

    void Touch(Transform parent, string text, float size, float radius, Color bg, Color border, Color fg, Action<bool> set, int fs = 18)
    {
        var rt = Node("Touch " + text, parent);
        var img = Panel(rt, bg, radius, true, border);
        img.raycastTarget = true;
        Size(rt.gameObject, size, size);
        Label(rt, text, fs, fg, FontStyle.Bold, TextAnchor.MiddleCenter);
        rt.gameObject.AddComponent<TouchButton>().Init(img, bg, Color.Lerp(bg, C(0x38bdf8), 0.45f), set);
    }

    void BuildOverlays(Transform root)
    {
        // start
        Transform card = Overlay(root, "StartOverlay", out startO);
        Badge(card, "3D CYLINDRICAL RUN & GUN", C(0x38bdf8));
        Title(card, "ORBIT BREAKER");
        Para(card, "거대한 원기둥 외벽 플랫폼 위를 달리며 적을 처치하세요. 단, 당신이 쏜 거대 에너지탄은 원기둥을 한 바퀴 돌아 다시 당신을 노립니다!");
        var grid = Node("Rules", card);
        var g = grid.gameObject.AddComponent<GridLayoutGroup>();
        g.cellSize = new Vector2(207, 104); g.spacing = new Vector2(10, 10); g.constraint = GridLayoutGroup.Constraint.FixedColumnCount; g.constraintCount = 2;
        Rule(grid, "원기둥 플랫폼 & 중력", "세워진 원기둥 표면 위의 플랫폼을 밟고 이동·점프하며 아래 방향 중력을 받습니다.", 0x38bdf8);
        Rule(grid, "크고 느린 자폭형 탄환", "탄환이 크고 느리게 원기둥을 돕니다. 피하지 않으면 돌아온 내 탄환에 맞습니다!", 0xfbbf24);
        Rule(grid, "1.5바퀴 후 소멸", "투사체는 원기둥을 약 1.5바퀴(540°) 돌면 서서히 흐려지다가 사라집니다.", 0x38bdf8);
        // the HTML's radar card is dropped together with the radar; this one points at the on-screen warning instead
        Rule(grid, "경고 표시 활용", "뒤에서 내 탄환이 다가오면 화면 상단에 경고가 뜹니다. 이동·점프로 미리 피하세요.", 0x38bdf8);
        Pad(card, 22);
        if (DebugOn)
        {
            var row = Node("DebugStage", card);
            Layout<HorizontalLayoutGroup>(row.gameObject, 8, 0, 0, TextAnchor.MiddleCenter);
            Size(row.gameObject, -1, 40);
            var minus = MakeButton(row, "StageMinus", "−", C(0x0f172a, 0.85f), C(0xe2e8f0), 18, () => ShiftDebugStage(-1));
            Size(minus.gameObject, 48, 40);
            debugStageT = Label(row, "", 15, C(0xfbbf24), FontStyle.Bold, TextAnchor.MiddleCenter);
            Size(debugStageT.gameObject, 200, 40);
            var plus = MakeButton(row, "StagePlus", "+", C(0x0f172a, 0.85f), C(0xe2e8f0), 18, () => ShiftDebugStage(1));
            Size(plus.gameObject, 48, 40);
            ShiftDebugStage(0);
            Pad(card, 10);
        }
        PrimaryButton(card, "게임 시작", StartGame);
        Pad(card, 14);
        string k(string s) => $"<color=#f8fafc><b>{s}</b></color>";
        Label(card, $"{k("A D")} / {k("← →")} 이동     {k("W")} / {k("Space")} 점프     {k("S")} / {k("↓")} 내려가기     {k("J")} / {k("Z")} / {k("Click")} 발사     {k("Esc")} 일시정지",
            12, C(0x94a3b8), FontStyle.Normal, TextAnchor.MiddleCenter);

        // pause
        card = Overlay(root, "PauseOverlay", out pauseO);
        Badge(card, "PAUSED", C(0x38bdf8));
        Title(card, "일시정지");
        Para(card, "잠시 숨을 고르세요. 원기둥 위의 탄환들은 멈춰 있습니다.");
        PrimaryButton(card, "계속하기", TogglePause);
        Pad(card, 10);
        var rb = MakeButton(card, "RestartFromPause", "처음부터 다시하기", C(0x0f172a, 0.85f), C(0xe2e8f0), 14, Restart);
        Size(rb.gameObject, -1, 44);

        // game over
        card = Overlay(root, "GameOverOverlay", out overO);
        Badge(card, "GAME OVER", C(0xf43f5e));
        Title(card, "작전 실패");
        finalReason = Para(card, "원기둥 위에서 체력을 모두 소진했습니다.");
        var res = Node("Results", card);
        var gl = res.gameObject.AddComponent<GridLayoutGroup>();
        gl.cellSize = new Vector2(207, 84); gl.spacing = new Vector2(10, 10); gl.constraint = GridLayoutGroup.Constraint.FixedColumnCount; gl.constraintCount = 2;
        finalScore = Result(res, "최종 점수", C(0xf8fafc));
        finalBest = Result(res, "최고 기록 / 웨이브", C(0x38bdf8));
        Pad(card, 20);
        PrimaryButton(card, "다시 도전", Restart);

        startO.SetActive(false); pauseO.SetActive(false); overO.SetActive(false);
    }

    Transform Overlay(Transform root, string name, out GameObject go)
    {
        var rt = Node(name, root);
        Panel(rt, C(0x060a14, 0.82f), 0).raycastTarget = true; // blocks clicks to the game
        go = rt.gameObject;
        var card = Rt("Card", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(480, 0));
        Panel(card, C(0x0d1426, 0.98f), 20, true, C(0x38bdf8, 0.35f));
        Layout<VerticalLayoutGroup>(card.gameObject, 0, 28, 28, TextAnchor.UpperCenter, true);
        Fit(card.gameObject, false, true);
        return card;
    }

    void Badge(Transform card, string text, Color col)
    {
        var holder = Node("BadgeRow", card);
        Layout<HorizontalLayoutGroup>(holder.gameObject, 0, 0, 0, TextAnchor.MiddleCenter);
        var pill = Node("Badge", holder);
        Panel(pill, new Color(col.r, col.g, col.b, 0.12f), 12, true, new Color(col.r, col.g, col.b, 0.35f));
        Layout<HorizontalLayoutGroup>(pill.gameObject, 0, 12, 4, TextAnchor.MiddleCenter);
        Label(pill, text, 11, col, FontStyle.Bold, TextAnchor.MiddleCenter).horizontalOverflow = HorizontalWrapMode.Overflow;
        Size(pill.gameObject, -1, 24); Size(holder.gameObject, -1, 24);
        Pad(card, 12);
    }

    void Title(Transform card, string text)
    {
        Label(card, text, 30, C(0xbfe9fb), FontStyle.Bold, TextAnchor.MiddleCenter);
        Pad(card, 10);
    }

    Text Para(Transform card, string text)
    {
        var t = Label(card, text, 14, C(0xcbd5e1), FontStyle.Normal, TextAnchor.MiddleCenter);
        Pad(card, 18);
        return t;
    }

    void Rule(Transform grid, string title, string body, int col)
    {
        var rt = Node("Rule", grid);
        Panel(rt, C(0x1e293b, 0.55f), 12, true, C(0x94a3b8, 0.15f));
        var t = Label(rt, $"<b><color=#{col:x6}>{title}</color></b>\n{body}", 12, C(0xcbd5e1), FontStyle.Normal, TextAnchor.UpperLeft);
        var tr = (RectTransform)t.transform; tr.offsetMin = new Vector2(12, 10); tr.offsetMax = new Vector2(-12, -10);
    }

    Text Result(Transform grid, string title, Color col)
    {
        var rt = Node("Result", grid);
        Panel(rt, C(0x1e293b, 0.55f), 12, true, C(0x94a3b8, 0.15f));
        var l = Label(rt, title, 12, C(0x38bdf8), FontStyle.Bold, TextAnchor.UpperLeft);
        var lr = (RectTransform)l.transform; lr.offsetMin = new Vector2(12, 10); lr.offsetMax = new Vector2(-12, -10);
        var v = Label(rt, "0", 18, col, FontStyle.Bold, TextAnchor.LowerLeft);
        var vr = (RectTransform)v.transform; vr.offsetMin = new Vector2(12, 10); vr.offsetMax = new Vector2(-12, -10);
        return v;
    }

    void PrimaryButton(Transform card, string text, UnityEngine.Events.UnityAction onClick)
    {
        var b = MakeButton(card, "Primary " + text, text, C(0x1396e8), Color.white, 16, onClick, false);
        Size(b.gameObject, -1, 48);
    }
}

// Holdable on-screen button: pointer down = pressed, up / exit = released.
public class TouchButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    Image img; Color idle, active; Action<bool> set; bool held;

    public void Init(Image i, Color idleCol, Color activeCol, Action<bool> setter) { img = i; idle = idleCol; active = activeCol; set = setter; }
    public void OnPointerDown(PointerEventData e) => Set(true);
    public void OnPointerUp(PointerEventData e) => Set(false);
    public void OnPointerExit(PointerEventData e) => Set(false);
    void OnDisable() => Set(false);

    void Set(bool v)
    {
        if (held == v) return;
        held = v;
        set(v);
        img.color = v ? active : idle;
        transform.localScale = Vector3.one * (v ? 0.94f : 1f);
    }
}
