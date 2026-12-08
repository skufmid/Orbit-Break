using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Orbit Breaker/Level Editor: paints a stage's LevelData (Assets/Resources/Levels/Stage_W-N.asset) on the unrolled cylinder,
// like the Figma template, and draws it as the real cylinder in the Scene view while the window is open.
public class LevelEditorWindow : EditorWindow
{
    const string Dir = "Assets/Resources/Levels";
    const float Cell = 24f, Left = 54f, Top = 20f;
    const int WrapCols = 4, MaxTier = 5, Rows = (MaxTier + 1) * 2; // 12 rows like the Figma template
    enum Tool { Select, Platform, Erase, PlayerStart, Exit, Enemy, Mirror, Wall, Heart, Ramp, Spike }
    static readonly string[] ToolNames = { "선택·이동", "플랫폼 칠하기", "지우기", "플레이어 시작", "출구", "적 놓기", "거울", "벽", "하트", "경사로", "가시" };
    const int SelPlayer = -2, SelExit = -3, SelNone = -1, SelMirror0 = -100; // mirror i is selected as SelMirror0 - i
    static int SelMirror(int i) => SelMirror0 - i;
    int MirrorSel => selected <= SelMirror0 && selected > SelWall0 ? SelMirror0 - selected : -1;
    const int SelWall0 = -1000; // wall i is selected as SelWall0 - i
    static int SelWall(int i) => SelWall0 - i;
    int WallSel => selected <= SelWall0 && selected > SelHeart0 ? SelWall0 - selected : -1;
    const int SelHeart0 = -2000; // heart i is selected as SelHeart0 - i
    static int SelHeart(int i) => SelHeart0 - i;
    int HeartSel => selected <= SelHeart0 && selected > SelPlat0 ? SelHeart0 - selected : -1;
    const int SelPlat0 = -3000; // platform i (level.platforms index) is selected as SelPlat0 - i
    int PlatSel => selected <= SelPlat0 && selected > SelRamp0 ? SelPlat0 - selected : -1;
    const int SelRamp0 = -100000; // ramp i is selected as SelRamp0 - i
    int RampSel => selected <= SelRamp0 && selected > SelSpike0 ? SelRamp0 - selected : -1;
    const int SelSpike0 = -200000; // spike i is selected as SelSpike0 - i
    static int SelSpike(int i) => SelSpike0 - i;
    int SpikeSel => selected <= SelSpike0 ? SelSpike0 - selected : -1;
    int hitRow; // grid row (cell height) under the last mouse event; walls are placed by row, everything else by tier

    int stage = 1, target = 2; // target: stage for copy/move
    LevelData level;
    Tool tool = Tool.Platform;
    LevelEnemyType enemyType = LevelEnemyType.Walker;
    bool mirrorSlash = true; // orientation for new mirrors
    int rampDir = 1, rampLen = 4; // new ramps
    int selected = SelNone;
    bool paintOn; // platform drag: painting (true) or erasing (false), decided by the first cell
    readonly LevelPlatform brush = new LevelPlatform(); // kind of platform the paint tool lays (normal, yellow or moving)
    bool pickTargets; // selected breaker: grid clicks toggle its target platforms
    Vector2 scroll;

    [MenuItem("Orbit Breaker/Level Editor")]
    static void Open() => GetWindow<LevelEditorWindow>("Level Editor");

    void OnEnable()
    {
        SceneView.duringSceneGui += OnScene;
        Undo.undoRedoPerformed += OnUndo;
        Load();
    }

    void OnDisable()
    {
        SceneView.duringSceneGui -= OnScene;
        Undo.undoRedoPerformed -= OnUndo;
        SceneView.RepaintAll();
    }

    void OnUndo() { Repaint(); SceneView.RepaintAll(); }

    static string AssetPath(int stage) => $"{Dir}/Stage_{GameManager.GetStageInfo(stage).label}.asset";
    static StageInfo Info(int stage) => GameManager.GetStageInfo(stage);

    // Copy/move target: one step in `dir`, hopping over the current stage; stays put at the ends.
    int StepTarget(int dir)
    {
        int t = target + dir;
        if (t == stage) t += dir;
        return t >= GameConstants.TestStage && t <= GameConstants.DebugMaxStage ? t : target;
    }

    void Load()
    {
        target = stage < GameConstants.DebugMaxStage ? stage + 1 : stage - 1; // default target after a stage switch
        level = AssetDatabase.LoadAssetAtPath<LevelData>(AssetPath(stage));
        selected = SelNone;
        Repaint();
        SceneView.RepaintAll();
    }

    // ---------- Assets ----------

    public static LevelData Export(int stage, bool ask)
    {
        string path = AssetPath(stage);
        var existing = AssetDatabase.LoadAssetAtPath<LevelData>(path);
        if (existing != null && ask && !EditorUtility.DisplayDialog("수식에서 내보내기", $"{Info(stage).label} 에셋을 지금 수식 배치로 덮어씁니다. (Ctrl+Z로 되돌릴 수 있음)", "덮어쓰기", "취소"))
            return existing;
        var d = LevelData.FromFormula(stage);
        return Save(path, d, existing);
    }

    static LevelData Save(string path, LevelData d, LevelData existing)
    {
        Directory.CreateDirectory(Dir);
        d.name = Path.GetFileNameWithoutExtension(path);
        if (existing != null)
        {
            Undo.RecordObject(existing, "Export level");
            EditorUtility.CopySerialized(d, existing);
            DestroyImmediate(d);
            EditorUtility.SetDirty(existing);
            d = existing;
        }
        else AssetDatabase.CreateAsset(d, path);
        AssetDatabase.SaveAssets();
        return d;
    }

    // Copy (or move) this stage's layout to stage `to`: overwrites its asset if there is one (content undoable), a move sends
    // the source asset to the trash so that stage is built from the formula again. Saves only the assets it touches.
    // Returns the confirmation text it shows (ask = false runs without the dialog, for tests).
    public string CopyTo(int to, bool move, bool ask)
    {
        StageInfo from = Info(stage), dst = Info(to);
        string dstPath = AssetPath(to), srcPath = AssetPath(stage);
        var existing = AssetDatabase.LoadAssetAtPath<LevelData>(dstPath);
        var clone = Instantiate(level);
        clone.name = Path.GetFileNameWithoutExtension(dstPath);

        string msg = $"{from.label} 배치를 {dst.label}(으)로 {(move ? "옮깁니다" : "복사합니다")}.";
        if (existing != null) msg += $"\n\n{dst.label} 에셋이 이미 있습니다. 그 내용을 덮어씁니다(이 창에서 Ctrl+Z로 내용은 되돌릴 수 있음).";
        if (move) msg += $"\n\n{from.label} 에셋은 휴지통으로 옮겨지고, {from.label}은(는) 다시 수식으로 만들어집니다.";
        var warn = Validate(clone, dst);
        if (warn.Count > 0) msg += $"\n\n{dst.label} 기준 경고 (막지는 않음):\n- " + string.Join("\n- ", warn);
        if (ask && !EditorUtility.DisplayDialog(move ? "스테이지 옮기기" : "스테이지 복사", msg, move ? "옮기기" : (existing != null ? "덮어쓰기" : "복사"), "취소"))
        {
            DestroyImmediate(clone);
            return msg;
        }

        if (existing != null)
        {
            Undo.RecordObject(existing, "Copy level");
            EditorUtility.CopySerialized(clone, existing);
            DestroyImmediate(clone);
            EditorUtility.SetDirty(existing);
            AssetDatabase.SaveAssetIfDirty(existing);
        }
        else
        {
            Directory.CreateDirectory(Dir);
            AssetDatabase.CreateAsset(clone, dstPath);
            AssetDatabase.SaveAssetIfDirty(clone);
        }
        if (move) AssetDatabase.MoveAssetToTrash(srcPath);
        stage = to;
        Load();
        return msg;
    }

    LevelData CreateBlank()
    {
        var d = CreateInstance<LevelData>();
        d.cells = GameConstants.StageCells(stage);
        if (Info(stage).isBoss) d.enemies.Add(new LevelEnemy { type = LevelEnemyType.Boss, cell = d.cells / 2 });
        return Save(AssetPath(stage), d, null);
    }

    // ---------- GUI ----------

    void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("스테이지", GUILayout.Width(52));
            if (GUILayout.Button("−", GUILayout.Width(24)) && stage > GameConstants.TestStage) { stage--; Load(); } // 1-1 − = TEST
            var info = Info(stage);
            GUILayout.Label(info.label + (info.isBoss ? " BOSS" : ""), EditorStyles.boldLabel, GUILayout.Width(70));
            if (GUILayout.Button("+", GUILayout.Width(24)) && stage < GameConstants.DebugMaxStage) { stage++; Load(); }
            GUILayout.Space(8);
            if (level != null)
            {
                if (GUILayout.Button("저장", GUILayout.Width(50))) AssetDatabase.SaveAssets();
                if (GUILayout.Button("▶ 이 스테이지 플레이", GUILayout.Width(130))) PlayStage();
                if (GUILayout.Button("Scene 뷰로 보기", GUILayout.Width(110))) FrameScene();
                if (GUILayout.Button("수식에서 다시 내보내기", GUILayout.Width(140))) { level = Export(stage, true); OnUndo(); }
                if (GUILayout.Button("에셋 삭제(수식으로)", GUILayout.Width(120))
                    && EditorUtility.DisplayDialog("에셋 삭제", $"{info.label} 에셋을 휴지통으로 옮깁니다. 이 스테이지는 다시 수식으로 만들어집니다.", "삭제", "취소"))
                { AssetDatabase.MoveAssetToTrash(AssetPath(stage)); Load(); }
            }
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("1-1~1-5 수식에서 내보내기", GUILayout.Width(170))
                && EditorUtility.DisplayDialog("수식에서 내보내기", "1-1~1-5 에셋을 지금 수식 배치로 만듭니다(있으면 덮어씀).", "만들기", "취소"))
            { for (int s = 1; s <= GameConstants.StagesPerWorld; s++) Export(s, false); Load(); }
        }

        if (level == null)
        {
            EditorGUILayout.HelpBox($"{Info(stage).label} 에셋이 없습니다. 지금은 수식으로 만들어집니다.\n{AssetPath(stage)}", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("수식에서 내보내기 (현재 배치로 시작)")) { level = Export(stage, false); OnUndo(); }
                if (GUILayout.Button("빈 스테이지 만들기")) { level = CreateBlank(); OnUndo(); }
            }
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("다른 스테이지로", GUILayout.Width(90));
            if (GUILayout.Button("−", GUILayout.Width(24))) target = StepTarget(-1);
            GUILayout.Label(Info(target).label + (Info(target).isBoss ? " BOSS" : "") + (AssetDatabase.LoadAssetAtPath<LevelData>(AssetPath(target)) != null ? " (에셋 있음)" : ""), GUILayout.Width(120));
            if (GUILayout.Button("+", GUILayout.Width(24))) target = StepTarget(1);
            using (new EditorGUI.DisabledScope(target == stage))
            {
                if (GUILayout.Button("복사…", GUILayout.Width(60))) CopyTo(target, false, true);
                if (GUILayout.Button("옮기기…", GUILayout.Width(60))) CopyTo(target, true, true);
            }
            GUILayout.FlexibleSpace();
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            tool =(Tool)GUILayout.Toolbar((int)tool, ToolNames);
            if (tool == Tool.Enemy) enemyType = (LevelEnemyType)EditorGUILayout.EnumPopup(enemyType, GUILayout.Width(100));
            if (tool == Tool.Platform) KindFields(brush, true);
            if (tool == Tool.Ramp)
            {
                if (GUILayout.Button(rampDir > 0 ? "새 경사로: 오른쪽으로 오름 ↗" : "새 경사로: 왼쪽으로 오름 ↖", GUILayout.Width(170))) rampDir = -rampDir;
                GUILayout.Label("길이", GUILayout.Width(28));
                rampLen = Mathf.Clamp(EditorGUILayout.IntField(rampLen, GUILayout.Width(30)), 1, 12);
            }
            if (tool == Tool.Mirror && GUILayout.Button(mirrorSlash ? "새 거울: /" : "새 거울: \\", GUILayout.Width(80))) mirrorSlash = !mirrorSlash;
            EditorGUI.BeginChangeCheck();
            GUILayout.Label("둘레(칸)", GUILayout.Width(52));
            int cells = EditorGUILayout.IntField(level.cells, GUILayout.Width(40));
            if (EditorGUI.EndChangeCheck()) { Record("Cells"); level.cells = Mathf.Clamp(cells, 12, 120); }
        }
        EditorGUILayout.LabelField("왼쪽 클릭: 도구 사용 · 끌기: 칠하기/이동 · 오른쪽 클릭: 그 칸 지우기 · Ctrl+Z 되돌리기. 오른쪽 흐린 띠 = 0번 칸부터 다시(이음매). 거울: 빈 칸 클릭 = 놓기, 거울 클릭 = / ↔ \\ 바꾸기.", EditorStyles.miniLabel);

        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.Height(Top + Rows * Cell + 24));
        var rect = GUILayoutUtility.GetRect(Left + (level.cells + WrapCols) * Cell + 8, Top + Rows * Cell + 6);
        DrawGrid(rect);
        HandleMouse(rect);
        EditorGUILayout.EndScrollView();

        DrawInspector();
        DrawValidation();
    }

    void Record(string what)
    {
        Undo.RecordObject(level, "Level " + what);
        EditorUtility.SetDirty(level);
        SceneView.RepaintAll();
    }

    static Color C(int hex, float a = 1f) => GameConstants.Hex(hex, a);

    // Grid geometry: column c spans x [c, c+1) cells (its number = cell centre); height h is a line, tier t sits on h = 2t.
    float X(Rect r, int col) => r.x + Left + col * Cell;
    float Y(Rect r, float h) => r.y + Top + (Rows - h) * Cell;

    void DrawGrid(Rect r)
    {
        int n = level.cells;
        EditorGUI.DrawRect(new Rect(r.x + Left, Y(r, Rows), (n + WrapCols) * Cell, Rows * Cell), C(0x0b1220));
        var small = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = C(0x94a3b8) } };
        for (int c = 0; c < n + WrapCols; c++)
        {
            EditorGUI.DrawRect(new Rect(X(r, c), Y(r, Rows), 1, Rows * Cell), C(0x334155, c % 6 == 0 ? 0.9f : 0.35f));
            GUI.Label(new Rect(X(r, c), r.y, Cell, Top), (c % n).ToString(), small);
        }
        for (int h = 0; h <= Rows; h++)
        {
            bool tierLine = h % 2 == 0;
            EditorGUI.DrawRect(new Rect(X(r, 0), Y(r, h), (n + WrapCols) * Cell, 1), C(tierLine ? 0x64748b : 0x334155, tierLine ? 0.9f : 0.35f));
            if (tierLine) GUI.Label(new Rect(r.x, Y(r, h) - 9, Left - 4, 18), h == 0 ? "바닥 y0" : $"{h / 2}층 y{h}", small);
        }

        for (int pass = 0; pass < 2; pass++) // 0: the ring, 1: the faded wrap strip (columns 0..WrapCols-1 again)
        {
            float a = pass == 0 ? 1f : 0.35f;
            int Col(int c) => pass == 0 ? c : c + n;
            bool Show(int c) => pass == 0 || c < WrapCols;

            EditorGUI.DrawRect(new Rect(X(r, pass == 0 ? 0 : n), Y(r, 0), (pass == 0 ? n : WrapCols) * Cell, 5), C(0x0ea5e9, a)); // ground ring
            foreach (var p in level.platforms)
                for (int k = 0; k < p.length; k++)
                {
                    int c = level.Wrap(p.start + k);
                    if (!Show(c)) continue;
                    var pr = new Rect(X(r, Col(c)), Y(r, p.tier * 2), Cell, Cell * 0.4f);
                    EditorGUI.DrawRect(pr, C(p.ceiling ? 0x0b1020 : p.breakable ? 0xca8a04 : 0x1e293b, a));
                    EditorGUI.DrawRect(new Rect(pr.x, p.ceiling ? pr.yMax - 3 : pr.y, pr.width, 3), C(p.ceiling ? 0xf97316 : p.breakable ? 0xfde047 : p.moving ? MoverRim : 0x38bdf8, a)); // ceiling: rim on its underside
                    if (pass == 0 && selected == SelPlat0 - level.platforms.IndexOf(p)) EditorGUI.DrawRect(new Rect(pr.x, pr.yMax - 2, pr.width, 2), Color.white);
                }
            foreach (var p in level.platforms) // moving: faint copy at the far end of its trip, and a line along the trip
            {
                if (!p.moving || p.moveCells == 0) continue;
                bool around = p.moveAxis == MoveAxis.Around;
                for (int k = 0; k < p.length; k++)
                {
                    int c = level.Wrap(p.start + k + (around ? p.moveCells : 0));
                    if (!Show(c)) continue;
                    var gr = new Rect(X(r, Col(c)), Y(r, p.tier * 2 + (around ? 0 : p.moveCells)), Cell, Cell * 0.4f);
                    EditorGUI.DrawRect(gr, C(MoverRim, 0.25f * a));
                    EditorGUI.DrawRect(new Rect(gr.x, gr.y, gr.width, 2), C(MoverRim, 0.6f * a));
                }
                if (pass != 0 || Event.current.type != EventType.Repaint) continue;
                Handles.color = C(MoverRim, 0.9f);
                float midX = X(r, p.start) + p.length * Cell * 0.5f, y0 = Y(r, p.tier * 2) + Cell * 0.2f;
                if (around) // left to right across the grid; a trip over the seam draws as two pieces
                {
                    int from = Mathf.Min(p.start, p.start + p.moveCells), to = Mathf.Max(p.start, p.start + p.moveCells);
                    for (int c = from; c < to; c++)
                    {
                        float x = X(r, level.Wrap(c)) + p.length * Cell * 0.5f;
                        Handles.DrawAAPolyLine(3f, new Vector3(x, y0), new Vector3(x + Cell, y0));
                    }
                }
                else Handles.DrawAAPolyLine(3f, new Vector3(midX, y0), new Vector3(midX, Y(r, p.tier * 2 + p.moveCells) + Cell * 0.2f));
            }
            for (int i = 0; i < level.ramps.Count; i++) // slope band from the low end (tier floor) to the high end (tier + 1)
            {
                var rp = level.ramps[i];
                if (Event.current.type != EventType.Repaint) continue;
                Handles.color = selected == SelRamp0 - i ? Color.white : C(0x38bdf8, a);
                for (int k = 0; k < rp.length; k++)
                {
                    int c = level.Wrap(rp.start + k);
                    if (!Show(c)) continue;
                    float f0 = (float)k / rp.length, f1 = (float)(k + 1) / rp.length;
                    if (rp.dir < 0) { f0 = 1f - f0; f1 = 1f - f1; }
                    float h0 = rp.tier * 2 + 2 * f0, h1 = rp.tier * 2 + 2 * f1, x0 = X(r, Col(c));
                    Handles.DrawAAConvexPolygon(new Vector3(x0, Y(r, h0)), new Vector3(x0 + Cell, Y(r, h1)), new Vector3(x0 + Cell, Y(r, h1) + Cell * 0.3f), new Vector3(x0, Y(r, h0) + Cell * 0.3f));
                }
            }
            for (int i = 0; i < level.spikes.Count; i++)
            {
                var sp = level.spikes[i];
                if (Show(sp.cell)) Piece(r, Col(sp.cell), sp.tier, 1, 1, C(0xef4444, a), "▲▲", selected == SelSpike(i));
            }
            for (int i = 0; i < level.hearts.Count; i++)
            {
                var h = level.hearts[i];
                if (Show(h.cell)) Piece(r, Col(h.cell), h.tier, 1, 1, C(0xdb2777, a), "♥", selected == SelHeart(i));
            }
            for (int i = 0; i < level.walls.Count; i++) // violet 1-cell block with a bright frame
            {
                var w = level.walls[i];
                if (!Show(w.cell)) continue;
                var wr = PieceRow(r, Col(w.cell), w.row, 1, 1, C(0x1e1b4b, a), "벽", selected == SelWall(i));
                foreach (var e in new[] { new Rect(wr.x, wr.y, 2, wr.height), new Rect(wr.xMax - 2, wr.y, 2, wr.height), new Rect(wr.x, wr.y, wr.width, 2), new Rect(wr.x, wr.yMax - 2, wr.width, 2) })
                    EditorGUI.DrawRect(e, C(0xa78bfa, a));
            }
            for (int i = 0; i < level.mirrors.Count; i++)
            {
                var m = level.mirrors[i];
                if (!Show(m.cell)) continue;
                var mr = Piece(r, Col(m.cell), m.tier, 1, 1, C(0x164e63, a), "", selected == SelMirror(i));
                if (Event.current.type == EventType.Repaint)
                {
                    Handles.color = C(0x67e8f9, a);
                    Handles.DrawAAPolyLine(4f, new Vector3(mr.x, m.slash ? mr.yMax : mr.y), new Vector3(mr.xMax, m.slash ? mr.y : mr.yMax));
                }
            }
            if (level.exitCell >= 0 && Show(level.exitCell))
                Piece(r, Col(level.exitCell), level.exitTier, 1, 2, C(0x10b981, a), "EX", selected == SelExit);
            if (Show(level.playerCell))
                Piece(r, Col(level.playerCell), level.playerTier, 1, 1, C(0x38bdf8, a), "P", selected == SelPlayer);
            for (int i = 0; i < level.enemies.Count; i++)
            {
                var e = level.enemies[i];
                if (!Show(e.cell)) continue;
                bool boss = e.type == LevelEnemyType.Boss;
                string arrow = boss ? "" : e.dir > 0 ? "›" : "‹";
                var pr = Piece(r, Col(e.cell) - (boss ? 1 : 0), e.tier, boss ? 3 : 1, boss ? 5 : 1, EnemyColor(e.type, a), Short(e.type) + arrow, selected == i);
                if (e.stationary && LevelEnemy.CanBeStationary(e.type)) // pin: white dot with a dark ring, top-right corner
                {
                    EditorGUI.DrawRect(new Rect(pr.xMax - 8, pr.y - 2, 10, 10), C(0x0f172a, a));
                    EditorGUI.DrawRect(new Rect(pr.xMax - 6, pr.y, 6, 6), C(0xffffff, a));
                }
                if (e.tierHop && !e.stationary && e.type == LevelEnemyType.Walker) // tier hop: yellow up-tick, top-left corner
                {
                    EditorGUI.DrawRect(new Rect(pr.x - 2, pr.y - 2, 10, 10), C(0x0f172a, a));
                    EditorGUI.DrawRect(new Rect(pr.x, pr.y, 6, 6), C(0xfde047, a));
                }
                if (e.type == LevelEnemyType.ShieldIdle || e.type == LevelEnemyType.ShieldSmart) // shield slab on its side
                    EditorGUI.DrawRect(new Rect(e.shieldSide < 0 ? pr.x : pr.xMax - 4, pr.y, 4, pr.height), C(0x3b82f6, a));
            }
        }
        if (Event.current.type == EventType.Repaint) // breaker -> its target platforms: orange links (red = no normal platform there)
            for (int i = 0; i < level.enemies.Count; i++)
            {
                var e = level.enemies[i];
                if (e.type != LevelEnemyType.Breaker) continue;
                bool sel = selected == i;
                var from = new Vector3(X(r, e.cell) + Cell * 0.5f, Y(r, e.tier * 2 + 0.5f));
                foreach (var t in e.breakTargets)
                {
                    var lp = KindAt(t.y, t.x);
                    bool ok = lp != null && !lp.breakable;
                    Handles.color = C(ok ? 0xf97316 : 0xef4444, sel ? 0.95f : 0.4f);
                    var to = ok ? new Vector3(X(r, lp.start) + lp.length * Cell * 0.5f, Y(r, lp.tier * 2) + Cell * 0.2f) : new Vector3(X(r, t.x) + Cell * 0.5f, Y(r, t.y * 2) + Cell * 0.2f);
                    Handles.DrawAAPolyLine(sel ? 3f : 2f, from, to);
                    if (sel && ok)
                        for (int k = 0; k < lp.length; k++)
                            Handles.DrawSolidRectangleWithOutline(new Rect(X(r, level.Wrap(lp.start + k)), Y(r, lp.tier * 2), Cell, Cell * 0.4f), Color.clear, C(0xf97316));
                }
            }
    }

    Rect Piece(Rect r, int col, int tier, int w, int h, Color color, string text, bool sel) => PieceRow(r, col, tier * 2, w, h, color, text, sel);

    Rect PieceRow(Rect r, int col, int row, int w, int h, Color color, string text, bool sel)
    {
        var pr = new Rect(X(r, col) + 2, Y(r, row + h) + 2, w * Cell - 4, h * Cell - 4);
        if (sel) EditorGUI.DrawRect(new Rect(pr.x - 2, pr.y - 2, pr.width + 4, pr.height + 4), Color.white);
        EditorGUI.DrawRect(pr, color);
        var st = new GUIStyle(EditorStyles.miniBoldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white }, fontSize = 9 };
        GUI.Label(pr, text, st);
        return pr;
    }

    static Color EnemyColor(LevelEnemyType t, float a = 1f) => C(t switch
    {
        LevelEnemyType.Walker => 0xf43f5e,
        LevelEnemyType.Shooter => 0xc026d3,
        LevelEnemyType.LaserDrone => 0xea580c,
        LevelEnemyType.ShieldIdle => 0x64748b,
        LevelEnemyType.ShieldSmart => 0x0f766e,
        LevelEnemyType.Breaker => 0xb45309,
        LevelEnemyType.Spider => 0x7c3aed,
        LevelEnemyType.ShieldAbsorb => 0xa855f7,
        LevelEnemyType.ShieldCharge => 0xdc2626,
        LevelEnemyType.ShooterBack => 0x0891b2,
        LevelEnemyType.KingSpider => 0x581c87,
        LevelEnemyType.ShooterBoth => 0x65a30d,
        LevelEnemyType.ShieldPush => 0x1d4ed8,
        _ => 0x9f1239,
    }, a);

    static string Short(LevelEnemyType t) => t switch
    {
        LevelEnemyType.Walker => "W", LevelEnemyType.Shooter => "S", LevelEnemyType.LaserDrone => "D",
        LevelEnemyType.ShieldIdle => "Si", LevelEnemyType.ShieldSmart => "Ss", LevelEnemyType.Breaker => "Br",
        LevelEnemyType.Spider => "Sp", LevelEnemyType.ShieldAbsorb => "Sr", LevelEnemyType.ShieldCharge => "Sc",
        LevelEnemyType.ShooterBack => "Sb", LevelEnemyType.KingSpider => "왕", LevelEnemyType.ShooterBoth => "S2", LevelEnemyType.ShieldPush => "Sw", _ => "BOSS",
    };

    // ---------- Mouse ----------

    bool CellAt(Rect r, Vector2 m, out int col, out int tier)
    {
        float fx = (m.x - r.x - Left) / Cell, fh = Rows - (m.y - r.y - Top) / Cell;
        col = Mathf.FloorToInt(fx); tier = Mathf.FloorToInt(fh / 2f); hitRow = Mathf.Clamp(Mathf.FloorToInt(fh), 0, Rows - 1);
        if (fx < 0 || col >= level.cells + WrapCols || fh < 0 || fh > Rows) return false;
        col = level.Wrap(col); tier = Mathf.Clamp(tier, 0, MaxTier);
        return true;
    }

    int EnemyAt(int col, int tier) => level.enemies.FindIndex(e => e.tier == tier && (e.type == LevelEnemyType.Boss ? Mathf.Abs(Delta(col, e.cell)) <= 1 : e.cell == col));
    int Delta(int a, int b) { int d = level.Wrap(a - b); return d > level.cells / 2 ? d - level.cells : d; }

    int WallAt(int col, int row) => level.walls.FindIndex(w => w.cell == col && w.row == row);
    int HeartAt(int col, int tier) => level.hearts.FindIndex(h => h.cell == col && h.tier == tier);
    int SpikeAt(int col, int tier) => level.spikes.FindIndex(p => p.cell == col && p.tier == tier);
    int MirrorAt(int col, int tier) => level.mirrors.FindIndex(m => m.cell == col && m.tier == tier);
    int RampAt(int col, int tier) => level.ramps.FindIndex(p => p.tier == tier && level.Wrap(col - p.start) < p.length);

    int ItemAt(int col, int tier)
    {
        int i = EnemyAt(col, tier);
        if (i >= 0) return i;
        int mi = MirrorAt(col, tier);
        if (mi >= 0) return SelMirror(mi);
        int wi = WallAt(col, hitRow);
        if (wi >= 0) return SelWall(wi);
        int hi = HeartAt(col, tier);
        if (hi >= 0) return SelHeart(hi);
        int si = SpikeAt(col, tier);
        if (si >= 0) return SelSpike(si);
        if (level.exitCell == col && level.exitTier == tier) return SelExit;
        if (level.playerCell == col && level.playerTier == tier) return SelPlayer;
        int ri = RampAt(col, tier);
        if (ri >= 0) return SelRamp0 - ri;
        int pi = tier > 0 ? level.platforms.FindIndex(p => p.tier == tier && level.Wrap(col - p.start) < p.length) : -1;
        return pi >= 0 ? SelPlat0 - pi : SelNone;
    }

    void HandleMouse(Rect r) => HandleMouseAt(r, Event.current);

    void HandleMouseAt(Rect r, Event ev)
    {
        if (ev.type != EventType.MouseDown && ev.type != EventType.MouseDrag) return;
        if (!CellAt(r, ev.mousePosition, out int col, out int tier)) return;
        bool down = ev.type == EventType.MouseDown;
        if (down) Undo.IncrementCurrentGroup();
        if (pickTargets && ev.button == 0 && SelBreaker() != null)
        {
            if (down) ToggleBreakTarget(SelBreaker(), col, tier);
            ev.Use(); Repaint(); return;
        }

        if (ev.button == 1) { if (down) EraseAt(col, tier); }
        else if (ev.button == 0)
            switch (tool)
            {
                case Tool.Select:
                    if (down) selected = ItemAt(col, tier);
                    else MoveSelected(col, tier);
                    break;
                case Tool.Platform:
                    if (tier == 0) break;
                    var here = KindAt(tier, col);
                    if (down) paintOn = here == null || !here.SameKind(brush); // a cell of another kind is repainted
                    if (paintOn ? here == null || !here.SameKind(brush) : here != null) { Record("Paint"); SetPlatformCell(tier, col, paintOn ? brush : null); selected = SelNone; }
                    break;
                case Tool.Erase:
                    if (down) EraseAt(col, tier);
                    else if (tier > 0 && KindAt(tier, col) != null) { Record("Erase"); SetPlatformCell(tier, col, null); selected = SelNone; }
                    break;
                case Tool.PlayerStart: Record("Player start"); level.playerCell = col; level.playerTier = tier; selected = SelPlayer; break;
                case Tool.Exit: Record("Exit"); level.exitCell = col; level.exitTier = tier; selected = SelExit; break;
                case Tool.Wall:
                    if (!down) break;
                    int wi = WallAt(col, hitRow);
                    if (wi < 0) { Record("Add wall"); level.walls.Add(new LevelWall { cell = col, row = hitRow }); wi = level.walls.Count - 1; }
                    selected = SelWall(wi);
                    break;
                case Tool.Heart:
                    if (!down) break;
                    int hi = HeartAt(col, tier);
                    if (hi < 0) { Record("Add heart"); level.hearts.Add(new LevelHeart { cell = col, tier = tier }); hi = level.hearts.Count - 1; }
                    selected = SelHeart(hi);
                    break;
                case Tool.Spike:
                    if (!down) break;
                    int spi = SpikeAt(col, tier);
                    if (spi < 0) { Record("Add spike"); level.spikes.Add(new LevelSpike { cell = col, tier = tier }); spi = level.spikes.Count - 1; }
                    selected = SelSpike(spi);
                    break;
                case Tool.Ramp:
                    if (!down || tier >= MaxTier) break;
                    int ri = RampAt(col, tier);
                    if (ri < 0) { Record("Add ramp"); level.ramps.Add(new LevelRamp { tier = tier, start = col, length = rampLen, dir = rampDir }); ri = level.ramps.Count - 1; }
                    selected = SelRamp0 - ri;
                    break;
                case Tool.Mirror:
                    if (!down) break;
                    int mi = MirrorAt(col, tier);
                    if (mi >= 0) { Record("Flip mirror"); level.mirrors[mi].slash = !level.mirrors[mi].slash; }
                    else { Record("Add mirror"); level.mirrors.Add(new LevelMirror { cell = col, tier = tier, slash = mirrorSlash }); mi = level.mirrors.Count - 1; }
                    selected = SelMirror(mi);
                    break;
                case Tool.Enemy:
                    if (!down) break;
                    selected = EnemyAt(col, tier);
                    if (selected < 0)
                    {
                        Record("Add enemy");
                        level.enemies.Add(new LevelEnemy { type = enemyType, cell = col, tier = tier, dir = 1, shieldSide = -1 });
                        selected = level.enemies.Count - 1;
                    }
                    break;
            }
        ev.Use();
        Repaint();
    }

    LevelEnemy SelBreaker() => selected >= 0 && selected < level.enemies.Count && level.enemies[selected].type == LevelEnemyType.Breaker ? level.enemies[selected] : null;

    // Pick mode: clicking a normal platform adds it to / removes it from the breaker's targets (floor, yellow and its own: ignored).
    void ToggleBreakTarget(LevelEnemy br, int col, int tier)
    {
        var p = KindAt(tier, col);
        if (p == null || p.breakable || p.ceiling || (p.tier == br.tier && level.Wrap(br.cell - p.start) < p.length)) return;
        Record("Breaker target");
        if (br.breakTargets.RemoveAll(t => t.y == p.tier && level.Wrap(t.x - p.start) < p.length) == 0) br.breakTargets.Add(new Vector2Int(col, tier));
    }

    void MoveSelected(int col, int tier)
    {
        if (selected == SelNone || PlatSel >= 0) return; // platforms are repainted, not dragged
        Record("Move");
        if (selected == SelPlayer) { level.playerCell = col; level.playerTier = tier; }
        else if (selected == SelExit) { level.exitCell = col; level.exitTier = tier; }
        else if (MirrorSel >= 0) { level.mirrors[MirrorSel].cell = col; level.mirrors[MirrorSel].tier = tier; }
        else if (WallSel >= 0) { if (WallAt(col, hitRow) < 0) { level.walls[WallSel].cell = col; level.walls[WallSel].row = hitRow; } }
        else if (HeartSel >= 0) { level.hearts[HeartSel].cell = col; level.hearts[HeartSel].tier = tier; }
        else if (SpikeSel >= 0) { if (SpikeAt(col, tier) < 0) { level.spikes[SpikeSel].cell = col; level.spikes[SpikeSel].tier = tier; } }
        else if (RampSel >= 0) { if (tier < MaxTier) { level.ramps[RampSel].start = col; level.ramps[RampSel].tier = tier; } }
        else { level.enemies[selected].cell = col; level.enemies[selected].tier = tier; }
    }

    void EraseAt(int col, int tier)
    {
        int i = EnemyAt(col, tier);
        Record("Erase");
        int mi = MirrorAt(col, tier);
        if (i >= 0) { level.enemies.RemoveAt(i); selected = SelNone; }
        else if (mi >= 0) { level.mirrors.RemoveAt(mi); selected = SelNone; }
        else if (WallAt(col, hitRow) >= 0) { level.walls.RemoveAt(WallAt(col, hitRow)); selected = SelNone; }
        else if (HeartAt(col, tier) >= 0) { level.hearts.RemoveAt(HeartAt(col, tier)); selected = SelNone; }
        else if (SpikeAt(col, tier) >= 0) { level.spikes.RemoveAt(SpikeAt(col, tier)); selected = SelNone; }
        else if (level.exitCell == col && level.exitTier == tier) level.exitCell = -1;
        else if (RampAt(col, tier) >= 0) { level.ramps.RemoveAt(RampAt(col, tier)); selected = SelNone; }
        else if (tier > 0) { SetPlatformCell(tier, col, null); selected = SelNone; }
    }

    LevelPlatform KindAt(int tier, int col) => tier > 0 ? level.platforms.Find(p => p.tier == tier && level.Wrap(col - p.start) < p.length) : null;

    // Rebuilds the tier's platforms from its cells: consecutive cells of the same kind (normal / yellow / moving) = one
    // platform, runs may cross the seam. kind null = no platform on that cell.
    void SetPlatformCell(int tier, int col, LevelPlatform kind)
    {
        int n = level.cells;
        var cells = new LevelPlatform[n];
        foreach (var p in level.platforms)
            if (p.tier == tier) for (int k = 0; k < p.length; k++) cells[level.Wrap(p.start + k)] = p;
        cells[col] = kind;
        bool Same(LevelPlatform x, LevelPlatform y) => x != null && y != null && x.SameKind(y);
        LevelPlatform Run(LevelPlatform k, int start, int len) { var p = new LevelPlatform { tier = tier, start = start, length = len }; p.CopyKind(k); return p; }
        level.platforms.RemoveAll(p => p.tier == tier);
        if (System.Array.TrueForAll(cells, c => Same(c, cells[0]))) { level.platforms.Add(Run(cells[0], 0, n)); return; }
        for (int c = 0; c < n; c++)
        {
            if (cells[c] == null || Same(cells[level.Wrap(c - 1)], cells[c])) continue;
            int len = 0;
            while (len < n && Same(cells[level.Wrap(c + len)], cells[c])) len++;
            level.platforms.Add(Run(cells[c], c, len));
        }
        level.platforms.Sort((a, b) => a.tier != b.tier ? a.tier.CompareTo(b.tier) : a.start.CompareTo(b.start));
    }

    // Moving / yellow toggles (yellow platforms all break by the same fixed rules). inline: one toolbar row (paint brush), else inspector rows.
    const int MoverRim = 0x2dd4bf; // GameTuning.MovingPlatformRim's default
    static readonly string[] AxisNames = { "좌우 (링을 따라)", "위아래" };

    bool KindFields(LevelPlatform k, bool inline)
    {
        EditorGUI.BeginChangeCheck();
        bool ceil = inline ? GUILayout.Toggle(k.ceiling, new GUIContent("천장", "밑에서 점프하면 머리가 닿고 올라설 수 없음. 거미·왕거미가 매달림"), GUILayout.Width(50)) : EditorGUILayout.Toggle(new GUIContent("천장", "밑에서 점프하면 머리가 닿고 올라설 수 없음(위에서도 못 섬). 거미·왕거미가 매달림"), k.ceiling);
        bool mov = false, brk = false; // a ceiling never moves or breaks
        if (!ceil)
        {
            mov = inline ? GUILayout.Toggle(k.moving, "움직임", GUILayout.Width(60)) : EditorGUILayout.Toggle("움직이는 플랫폼", k.moving);
            if (!mov) brk = inline ? GUILayout.Toggle(k.breakable, "노란 플랫폼 (부서짐)", GUILayout.Width(130)) : EditorGUILayout.Toggle("노란 플랫폼 (부서짐)", k.breakable);
        }
        if (brk && !inline) EditorGUILayout.LabelField("부서지는 경우", "플레이어가 밟으면 1초 뒤 / 위에서 시작한 적이 모두 죽으면 / 보스가 지나가면 (4초 뒤 복구)", EditorStyles.wordWrappedMiniLabel);
        var axis = k.moveAxis; int cells = k.moveCells; float speed = k.moveSpeed, phase = k.movePhase;
        if (mov)
        {
            if (inline)
            {
                axis = (MoveAxis)EditorGUILayout.Popup((int)k.moveAxis, AxisNames, GUILayout.Width(100));
                GUILayout.Label("거리", GUILayout.Width(26)); cells = EditorGUILayout.IntField(k.moveCells, GUILayout.Width(30));
                GUILayout.Label("칸/초", GUILayout.Width(32)); speed = EditorGUILayout.FloatField(k.moveSpeed, GUILayout.Width(34));
                GUILayout.Label("시작", GUILayout.Width(26)); phase = EditorGUILayout.Slider(k.movePhase, 0f, 1f, GUILayout.Width(110));
            }
            else
            {
                axis = (MoveAxis)EditorGUILayout.Popup("움직이는 방향", (int)k.moveAxis, AxisNames);
                cells = EditorGUILayout.IntField(axis == MoveAxis.Around ? "거리 (칸, +오른쪽 / -왼쪽)" : "거리 (칸, +위 / -아래, 2칸 = 1층)", k.moveCells);
                speed = EditorGUILayout.FloatField("속도 (칸/초)", k.moveSpeed);
                phase = EditorGUILayout.Slider("시작 위치 (0 그린 자리 → 0.5 반대 끝)", k.movePhase, 0f, 1f);
            }
            speed = Mathf.Max(0.1f, speed);
        }
        if (!EditorGUI.EndChangeCheck()) return false;
        if (!inline) Record("Edit platform");
        k.breakable = brk; k.ceiling = ceil;
        k.moving = mov; k.moveAxis = axis; k.moveCells = cells; k.moveSpeed = speed; k.movePhase = phase;
        return true;
    }

    // ---------- Inspector & validation ----------

    void DrawInspector()
    {
        EditorGUILayout.Space(4);
        if (MirrorSel >= level.mirrors.Count || WallSel >= level.walls.Count || HeartSel >= level.hearts.Count || PlatSel >= level.platforms.Count || RampSel >= level.ramps.Count || SpikeSel >= level.spikes.Count) selected = SelNone; // undo removed it
        if (SelBreaker() == null) pickTargets = false;
        if (RampSel >= 0)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var rp = level.ramps[RampSel];
                EditorGUILayout.LabelField("경사로 (플레이어가 걸어서 한 층 오르내림. 적·탄은 지나감)", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                int c = EditorGUILayout.IntField("시작 칸", rp.start);
                int t = EditorGUILayout.IntSlider("아래쪽 층", rp.tier, 0, MaxTier - 1);
                int len = EditorGUILayout.IntSlider("길이(칸)", rp.length, 1, 12);
                int d = EditorGUILayout.Popup("오르는 방향", rp.dir > 0 ? 1 : 0, new[] { "왼쪽으로 오름 (-1)", "오른쪽으로 오름 (+1)" }) == 1 ? 1 : -1;
                if (EditorGUI.EndChangeCheck()) { Record("Edit ramp"); rp.start = level.Wrap(c); rp.tier = t; rp.length = len; rp.dir = d; }
                if (GUILayout.Button("이 경사로 삭제", GUILayout.Width(100))) { Record("Delete ramp"); level.ramps.RemoveAt(RampSel); selected = SelNone; }
            }
            return;
        }
        if (PlatSel >= 0)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var pl = level.platforms[PlatSel];
                EditorGUILayout.LabelField($"플랫폼 {pl.tier}층 {pl.start}~{level.Wrap(pl.start + pl.length - 1)}칸 (노란 플랫폼만 부서지고 4초 뒤 다시 생김)", EditorStyles.boldLabel);
                if (KindFields(pl, false)) { SetPlatformCell(pl.tier, pl.start, pl); selected = SelNone; } // merge with same-kind neighbours
            }
            return;
        }
        if (SpikeSel >= 0)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var sp = level.spikes[SpikeSel];
                EditorGUILayout.LabelField($"가시 (닿으면 체력 -{GameTuning.I.SpikeDamage}, 안 부서짐. 노란·움직이는 플랫폼 위면 같이 부서지고 같이 움직임)", EditorStyles.boldLabel);
                if (sp.tier > 0 && KindAt(sp.tier, sp.cell) == null) EditorGUILayout.HelpBox("이 칸엔 플랫폼이 없어 가시가 공중에 뜹니다.", MessageType.Warning);
                EditorGUI.BeginChangeCheck();
                int c = EditorGUILayout.IntField("칸", sp.cell);
                int t = EditorGUILayout.IntSlider("층", sp.tier, 0, MaxTier);
                if (EditorGUI.EndChangeCheck()) { Record("Edit spike"); sp.cell = level.Wrap(c); sp.tier = t; }
                if (GUILayout.Button("이 가시 삭제", GUILayout.Width(90))) { Record("Delete spike"); level.spikes.RemoveAt(SpikeSel); selected = SelNone; }
            }
            return;
        }
        if (HeartSel >= 0)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var h = level.hearts[HeartSel];
                EditorGUILayout.LabelField("하트 (내 탄에 맞으면 부서지고 스테이지가 처음부터 다시 시작)", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                int c = EditorGUILayout.IntField("칸", h.cell);
                int t = EditorGUILayout.IntSlider("층", h.tier, 0, MaxTier);
                if (EditorGUI.EndChangeCheck()) { Record("Edit heart"); h.cell = level.Wrap(c); h.tier = t; }
                if (GUILayout.Button("이 하트 삭제", GUILayout.Width(90))) { Record("Delete heart"); level.hearts.RemoveAt(HeartSel); selected = SelNone; }
            }
            return;
        }
        if (WallSel >= 0)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var w = level.walls[WallSel];
                EditorGUILayout.LabelField("벽 1칸 (레이저·모든 탄·이동을 막음, 위에 설 수 있음, 파괴 불가, 쌓아서 높게)", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                int c = EditorGUILayout.IntField("칸", w.cell);
                int row = EditorGUILayout.IntSlider("높이 줄 (0 = 바닥, 2 = 1층 바닥)", w.row, 0, Rows - 1);
                if (EditorGUI.EndChangeCheck()) { Record("Edit wall"); w.cell = level.Wrap(c); w.row = row; }
                if (GUILayout.Button("이 벽 삭제", GUILayout.Width(90))) { Record("Delete wall"); level.walls.RemoveAt(WallSel); selected = SelNone; }
            }
            return;
        }
        if (MirrorSel >= 0)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var m = level.mirrors[MirrorSel];
                EditorGUILayout.LabelField("거울 (내 탄만 45°로 반사, 통과 가능·파괴 불가)", EditorStyles.boldLabel);
                EditorGUI.BeginChangeCheck();
                int c = EditorGUILayout.IntField("칸", m.cell);
                int t = EditorGUILayout.IntSlider("층", m.tier, 0, MaxTier);
                bool sl = EditorGUILayout.Popup("방향", m.slash ? 0 : 1, new[] { "/  (오른쪽→위, 왼쪽→아래)", "\\  (오른쪽→아래, 왼쪽→위)" }) == 0;
                if (EditorGUI.EndChangeCheck()) { Record("Edit mirror"); m.cell = level.Wrap(c); m.tier = t; m.slash = sl; }
                if (GUILayout.Button("이 거울 삭제", GUILayout.Width(90))) { Record("Delete mirror"); level.mirrors.RemoveAt(MirrorSel); selected = SelNone; }
            }
            return;
        }
        if (selected == SelNone || selected >= level.enemies.Count) { EditorGUILayout.LabelField("선택 없음 (선택·이동 도구로 조각을 클릭)", EditorStyles.miniLabel); return; }
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUI.BeginChangeCheck();
            if (selected == SelPlayer || selected == SelExit)
            {
                bool p = selected == SelPlayer;
                EditorGUILayout.LabelField(p ? "플레이어 시작" : "출구 (적을 모두 처치하면 나타남)", EditorStyles.boldLabel);
                int c = EditorGUILayout.IntField("칸", p ? level.playerCell : level.exitCell);
                int t = EditorGUILayout.IntSlider("층", p ? level.playerTier : level.exitTier, 0, MaxTier);
                if (EditorGUI.EndChangeCheck())
                {
                    Record("Edit");
                    if (p) { level.playerCell = level.Wrap(c); level.playerTier = t; }
                    else { level.exitCell = level.Wrap(c); level.exitTier = t; }
                }
                return;
            }
            var e = level.enemies[selected];
            var type = (LevelEnemyType)EditorGUILayout.EnumPopup("적 종류", e.type);
            int cell = EditorGUILayout.IntField("칸", e.cell);
            int tier = EditorGUILayout.IntSlider(e.type == LevelEnemyType.Boss ? "층 (1 이상 = 공중 보스)" : "층", e.tier, 0, MaxTier);
            if (type == LevelEnemyType.Boss && tier > 0)
                EditorGUILayout.LabelField("공중 보스", $"높이 {tier * GameConstants.TierSpacing}에 떠서 천천히 따라오며 폭탄을 떨어뜨림. 거울로 위로 꺾인 탄에만 맞음", EditorStyles.wordWrappedMiniLabel);
            int dir = EditorGUILayout.Popup("처음 방향", e.dir > 0 ? 1 : 0, new[] { "‹ 왼쪽 (-1)", "오른쪽 › (+1)" }) == 1 ? 1 : -1;
            bool still = e.stationary;
            if (LevelEnemy.CanBeStationary(type))
                still = EditorGUILayout.Toggle(new GUIContent("이동 안 함", type == LevelEnemyType.Breaker ? "걷지 않고 제자리에서 대상 플랫폼을 내려침" : "옆으로 움직이지 않음(공격·낙하는 그대로)"), e.stationary);
            bool hop = e.tierHop;
            if (type == LevelEnemyType.Walker)
                using (new EditorGUI.DisabledScope(still))
                    hop = EditorGUILayout.Toggle(new GUIContent("층 이동 (점프·내려가기)", "켜면 플레이어를 따라가며 한 층 위로 점프·아래로 뚫고 내려감. 끄면 자기 플랫폼 순찰. '이동 안 함'이 우선"), e.tierHop);
            int side = e.shieldSide;
            if (type == LevelEnemyType.ShieldIdle)
                side = EditorGUILayout.Popup("방패 쪽", e.shieldSide > 0 ? 1 : 0, new[] { "왼쪽 (-1)", "오른쪽 (+1)" }) == 1 ? 1 : -1;
            else if (type == LevelEnemyType.ShieldSmart)
                EditorGUILayout.LabelField("방패 쪽", "자동 (플레이어 쪽, 공격 2초 전 돌림)");
            else if (type == LevelEnemyType.ShieldAbsorb)
                EditorGUILayout.LabelField("반사 방패병", "방패 쪽 자동(오는 탄 쪽으로 돎). 방패에 맞은 탄을 그대로 되받아침, 등은 맞음", EditorStyles.wordWrappedMiniLabel);
            else if (type == LevelEnemyType.ShieldPush)
                EditorGUILayout.LabelField("미는 방패병", "자기 플랫폼을 걸으며(같은 층에 플레이어가 있으면 그쪽으로) 방패로 앞 탄을 막음. 닿으면 피해 없이 6칸 밀어냄. '처음 방향' = 처음 걷는 쪽", EditorStyles.wordWrappedMiniLabel);
            if (EditorGUI.EndChangeCheck())
            {
                Record("Edit enemy");
                e.type = type; e.cell = level.Wrap(cell); e.tier = tier; e.dir = dir; e.shieldSide = side; e.stationary = still; e.tierHop = hop;
            }
            if (e.type == LevelEnemyType.Breaker)
            {
                pickTargets = GUILayout.Toggle(pickTargets, pickTargets ? "부술 플랫폼 지정 중 — 격자에서 보통 플랫폼 클릭 = 넣기/빼기 (끄려면 다시 클릭)" : "부술 플랫폼 지정하기", "Button");
                EditorGUILayout.LabelField("부술 플랫폼", e.breakTargets.Count == 0 ? "없음 (아무것도 안 부숨)" : string.Join(", ", e.breakTargets.ConvertAll(t => $"{t.y}층 {t.x}칸")), EditorStyles.wordWrappedMiniLabel);
                if (e.breakTargets.Count > 0 && GUILayout.Button("모두 빼기", GUILayout.Width(90))) { Record("Breaker targets"); e.breakTargets.Clear(); }
            }
            if (GUILayout.Button("이 적 삭제", GUILayout.Width(90))) { Record("Delete enemy"); level.enemies.RemoveAt(selected); selected = SelNone; }
        }
    }

    void DrawValidation()
    {
        var msgs = Validate(level, Info(stage));
        if (msgs.Count == 0) EditorGUILayout.HelpBox("문제 없음", MessageType.None);
        else EditorGUILayout.HelpBox(string.Join("\n", msgs), MessageType.Warning);
    }

    public static List<string> Validate(LevelData d, StageInfo info)
    {
        var m = new List<string>();
        if (!info.isBoss && d.exitCell < 0) m.Add("출구가 없습니다.");
        if (d.exitCell >= 0 && !d.HasPlatformCell(d.exitTier, d.exitCell)) m.Add($"출구({d.exitCell}칸 {d.exitTier}층) 밑에 플랫폼이 없습니다.");
        if (info.isBoss && d.exitCell >= 0) m.Add("보스 스테이지에는 출구가 쓰이지 않습니다.");
        if (!d.HasPlatformCell(d.playerTier, d.playerCell)) m.Add($"플레이어 시작({d.playerCell}칸 {d.playerTier}층) 밑에 플랫폼이 없습니다.");
        bool hasBoss = d.enemies.Exists(e => e.type == LevelEnemyType.Boss || e.type == LevelEnemyType.KingSpider);
        if (info.isBoss && !hasBoss) m.Add("보스가 없습니다.");
        if (!info.isBoss && hasBoss) m.Add("보스는 보스 스테이지(W-5)에서만 처치 후 다음 스테이지로 넘어갑니다.");
        if (!info.isBoss && d.enemies.Count == 0) m.Add("적이 없어 시작하자마자 출구가 열립니다.");
        foreach (var e in d.enemies)
            if (e.type != LevelEnemyType.LaserDrone && !(e.type == LevelEnemyType.Boss && e.tier > 0) && !d.HasPlatformCell(e.tier, e.cell)) m.Add($"{e.type} {e.cell}칸 {e.tier}층: 밑에 플랫폼이 없어 떨어집니다.");
        for (int i = 0; i < d.enemies.Count; i++)
            for (int j = i + 1; j < d.enemies.Count; j++)
                if (d.enemies[i].cell == d.enemies[j].cell && d.enemies[i].tier == d.enemies[j].tier)
                    m.Add($"{d.enemies[i].cell}칸 {d.enemies[i].tier}층에 적이 겹쳐 있습니다 ({d.enemies[i].type}, {d.enemies[j].type}) — 격자에는 하나만 보입니다.");
        int top = 0;
        foreach (var p in d.platforms) top = Mathf.Max(top, p.tier);
        var flyer = d.enemies.Find(e => e.type == LevelEnemyType.Boss && e.tier > 0);
        if (flyer != null)
        {
            if (top * GameConstants.TierSpacing + GameConstants.ShotHeight + GameTuning.I.ProjRadius > flyer.tier * GameConstants.TierSpacing - GameTuning.I.BossHitBottom)
                m.Add($"공중 보스({flyer.tier}층)가 {top}층에서 쏜 가로 탄 높이와 겹칩니다. 판정상 가로 탄은 막혀 있지만 눈으로는 맞는 것처럼 보입니다.");
            if (!d.mirrors.Exists(mi => d.HasPlatformCell(mi.tier, mi.cell))) m.Add("공중 보스는 거울로 위로 꺾은 탄에만 맞는데, 밀 수 있는(플랫폼 위) 거울이 없습니다.");
        }
        foreach (var e in d.enemies)
        {
            if (e.type != LevelEnemyType.Breaker) continue;
            if (e.tier == 0 || !d.HasPlatformCell(e.tier, e.cell)) m.Add($"지면 파괴병 {e.cell}칸 {e.tier}층: 플랫폼 위가 아니라(바닥) 아무것도 못 부숩니다.");
            else if (e.breakTargets.Count == 0) m.Add($"지면 파괴병 {e.cell}칸 {e.tier}층: 부술 플랫폼이 지정되지 않아 아무것도 못 부숩니다.");
            foreach (var t in e.breakTargets)
            {
                var tp = d.platforms.Find(p => p.tier == t.y && d.Wrap(t.x - p.start) < p.length);
                if (tp == null || tp.breakable || tp.ceiling) m.Add($"지면 파괴병 {e.cell}칸 {e.tier}층: 대상 {t.y}층 {t.x}칸에 보통 플랫폼이 없어 무시됩니다.");
            }
        }
        foreach (var p in d.platforms)
            if (p.moving)
            {
                if (p.moveCells == 0) m.Add($"움직이는 플랫폼 {p.tier}층 {p.start}칸: 거리가 0이라 움직이지 않습니다.");
                if (p.moveAxis == MoveAxis.Vertical && p.tier * 2 + p.moveCells < 2) m.Add($"움직이는 플랫폼 {p.tier}층 {p.start}칸: 1층 아래로 내려갑니다(바닥과 겹침).");
                if (d.exitCell >= 0 && p.tier == d.exitTier && d.Wrap(d.exitCell - p.start) < p.length) m.Add($"출구가 움직이는 플랫폼({p.tier}층 {p.start}칸) 위에 있습니다. 출구는 따라 움직이지 않습니다.");
            }
        foreach (var rp in d.ramps)
        {
            int high = rp.dir > 0 ? d.Wrap(rp.start + rp.length) : d.Wrap(rp.start - 1);
            if (!d.HasPlatformCell(rp.tier + 1, high)) m.Add($"경사로 {rp.tier}층 {rp.start}칸: 높은 쪽 끝 다음 칸({high}칸 {rp.tier + 1}층)에 플랫폼이 없어 올라가서 설 곳이 없습니다.");
        }
        for (int t = 1; t < top; t++)
            if (!d.platforms.Exists(p => p.tier == t && !p.ceiling)) m.Add($"{t}층에 플랫폼이 없어 그 위층으로 올라갈 수 없습니다 (점프는 한 층만).");
        return m;
    }

    // ---------- Play / Scene preview ----------

    void PlayStage()
    {
        AssetDatabase.SaveAssets();
        SessionState.SetInt("OrbitBreaker.PlayStage", stage); // GameUI presets the test stage picker; press 게임 시작
        EditorApplication.isPlaying = true;
    }

    void FrameScene()
    {
        var sv = SceneView.lastActiveSceneView;
        if (sv == null) return;
        float R = level.cells / (Mathf.PI * 2f);
        sv.LookAt(new Vector3(0, 5f, 0), Quaternion.Euler(25f, 0f, 0f), R + 7f);
        sv.Repaint();
    }

    static Vector3 Cyl(float theta, float y, float r) => new Vector3(Mathf.Sin(theta) * r, y, -Mathf.Cos(theta) * r);

    void OnScene(SceneView sv)
    {
        if (level == null || EditorApplication.isPlayingOrWillChangePlaymode || Event.current.type != EventType.Repaint) return;
        int n = level.cells;
        float R = n / (Mathf.PI * 2f), cylR = R - GameConstants.WalkOffset, outR = cylR + 1.35f;
        float towerR = GameConstants.DefaultCells / (Mathf.PI * 2f) - GameConstants.WalkOffset; // the tower mesh is always this size
        float Th(float cell) => cell * Mathf.PI * 2f / n;
        Handles.zTest = UnityEngine.Rendering.CompareFunction.LessEqual;

        Handles.color = C(0x334155, 0.6f);
        for (int t = 0; t <= MaxTier; t++) Handles.DrawWireDisc(Vector3.up * t * 2f, Vector3.up, towerR);
        if (cylR > towerR + 0.01f) for (int t = 0; t <= MaxTier; t++) Handles.DrawWireDisc(Vector3.up * t * 2f, Vector3.up, cylR); // back edge of the ring (gap inside)
        for (int c = 0; c < n; c += 6) Handles.DrawLine(Cyl(Th(c - 0.5f), 0, towerR), Cyl(Th(c - 0.5f), MaxTier * 2f, towerR));
        Handles.color = C(0x0ea5e9);
        Handles.DrawWireDisc(Vector3.zero, Vector3.up, outR);
        var lbl = new GUIStyle(EditorStyles.miniBoldLabel) { normal = { textColor = Color.white } };
        for (int c = 0; c < n; c += 6) Handles.Label(Cyl(Th(c), 0f, outR + 0.3f), c.ToString(), lbl);

        foreach (var p in level.platforms)
        {
            float y = p.tier * GameConstants.TierSpacing;
            int seg = Mathf.Max(2, p.length * 2);
            var rim = new Vector3[seg + 1];
            for (int i = 0; i < seg; i++)
            {
                float a0 = Th(p.start - 0.5f + p.length * (float)i / seg), a1 = Th(p.start - 0.5f + p.length * (float)(i + 1) / seg);
                Handles.color = C(p.ceiling ? 0x0b1020 : p.breakable ? 0xca8a04 : 0x1e293b, 0.95f);
                Handles.DrawAAConvexPolygon(Cyl(a0, y, cylR), Cyl(a0, y, outR), Cyl(a1, y, outR), Cyl(a1, y, cylR));
                rim[i] = Cyl(a0, y + 0.02f, outR); rim[i + 1] = Cyl(a1, y + 0.02f, outR);
            }
            Handles.color = C(p.ceiling ? 0xf97316 : p.breakable ? 0xfde047 : p.moving ? MoverRim : 0x38bdf8);
            Handles.DrawAAPolyLine(4f, rim);
        }

        Handles.color = C(0x38bdf8);
        foreach (var rp in level.ramps) // slope line on the platform rim
        {
            var pts = new Vector3[rp.length * 2 + 1];
            for (int i = 0; i < pts.Length; i++)
            {
                float f = (float)i / (pts.Length - 1);
                pts[i] = Cyl(Th(rp.start - 0.5f + rp.length * f), rp.tier * GameConstants.TierSpacing + GameConstants.TierSpacing * (rp.dir > 0 ? f : 1f - f), outR);
            }
            Handles.DrawAAPolyLine(5f, pts);
        }

        void Mark(int cell, int tier, Color col, float size, float lift, string text)
        {
            var pos = Cyl(Th(cell), tier * GameConstants.TierSpacing + lift, R);
            Handles.color = col;
            Handles.CubeHandleCap(0, pos, Quaternion.LookRotation(Cyl(Th(cell), 0, 1)), size, EventType.Repaint);
            Handles.Label(pos + Vector3.up * (size * 0.5f + 0.4f), text, lbl);
        }
        Handles.color = C(0xa78bfa);
        foreach (var w in level.walls) // outline of the block on the walk line
        {
            float y0 = w.row, y1 = w.row + 1;
            Vector3 a0 = Cyl(Th(w.cell - 0.5f), y0, R), a1 = Cyl(Th(w.cell + 0.5f), y0, R), b0 = Cyl(Th(w.cell - 0.5f), y1, R), b1 = Cyl(Th(w.cell + 0.5f), y1, R);
            Handles.DrawAAPolyLine(5f, a0, a1, b1, b0, a0);
            Handles.Label((a0 + b1) / 2f, "벽", lbl);
        }
        Handles.color = C(0x67e8f9);
        foreach (var m in level.mirrors) // diagonal across its cell, centred at shot height
        {
            float y = m.tier * GameConstants.TierSpacing + GameConstants.ShotHeight;
            Handles.DrawAAPolyLine(6f, Cyl(Th(m.cell - 0.5f), y + (m.slash ? -0.5f : 0.5f), R), Cyl(Th(m.cell + 0.5f), y + (m.slash ? 0.5f : -0.5f), R));
        }
        foreach (var sp in level.spikes) Mark(sp.cell, sp.tier, C(0xef4444), 0.5f, 0.25f, "가시");
        foreach (var h in level.hearts) Mark(h.cell, h.tier, C(0xec4899), 0.6f * GameTuning.I.HeartScale, GameConstants.ShotHeight, "♥");
        if (level.exitCell >= 0) Mark(level.exitCell, level.exitTier, C(0x10b981), 1.0f, 1f, "EXIT");
        Mark(level.playerCell, level.playerTier, C(0x38bdf8), 0.7f, 0.5f, "START");
        foreach (var e in level.enemies)
            Mark(e.cell, e.tier, EnemyColor(e.type), e.type == LevelEnemyType.Boss ? 2.2f : 0.7f, e.type == LevelEnemyType.Boss ? 1.6f : 0.5f, Short(e.type) + (e.stationary && LevelEnemy.CanBeStationary(e.type) ? " 고정" : e.tierHop && e.type == LevelEnemyType.Walker ? " 층이동" : ""));
    }
}
