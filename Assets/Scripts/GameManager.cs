using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public enum GameState { Start, Playing, Paused, GameOver }

public struct StageInfo
{
    public int world, sub;
    public string label;
    public bool isBoss;
}

// Global game state. Phase 2 (enemies/stages/boss) and phase 3 (HUD/menus/audio) hook in here.
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public int Stage = 1; // "wave" in the HTML
    public int Score;
    public GameState State = GameState.Playing; // phase 3 adds the start overlay and sets Start here

    public event Action<string> GameOver; // reason text

    public static StageInfo GetStageInfo(int w)
    {
        int world = (w - 1) / 4 + 1, sub = (w - 1) % 4 + 1;
        return new StageInfo { world = world, sub = sub, label = $"{world}-{sub}", isBoss = sub == 4 };
    }

    public static float Dt => Mathf.Min(GameConstants.MaxDt, Time.deltaTime);
    public static bool IsPlaying => Instance == null || Instance.State == GameState.Playing;

    void Awake() => Instance = this;

    public void EndGame(string reason)
    {
        if (State == GameState.GameOver) return;
        State = GameState.GameOver;
        Debug.Log($"[OrbitBreaker] GAME OVER: {reason} (score {Score}, stage {GetStageInfo(Stage).label})");
        GameOver?.Invoke(reason);
    }

    void Update()
    {
        // shortcut: placeholder restart until phase 3 adds the game-over overlay.
        if (State == GameState.GameOver && Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame)
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // shortcut: placeholder HUD (HP + self-warning) until the real uGUI HUD in phase 3.
    void OnGUI()
    {
        var p = PlayerController.Instance;
        if (p == null) return;
        var sc = StageController.Instance;
        GUI.Label(new Rect(16, 12, 400, 24), $"HP {p.Hp}/{GameConstants.MaxHp}   STAGE {(sc != null ? sc.StageLabel : GetStageInfo(Stage).label)}   SCORE {Score}");
        if (sc != null)
        {
            string keyText = sc.IsBossStage ? "보스전" : sc.HasKey ? "획득!" : "미획득";
            GUI.Label(new Rect(16, 34, 600, 24), $"ENEMIES {sc.EnemiesRemaining}   KEY {keyText}" + (sc.BossActive ? $"   BOSS HP {sc.BossHp}/{sc.BossMaxHp}" : ""));
            if (sc.BannerText != null)
                GUI.Box(new Rect(Screen.width / 2f - 260, 132, 520, 30), sc.BannerText);
        }
        if (PlayerProjectile.SelfDanger)
        {
            var style = new GUIStyle(GUI.skin.box) { fontSize = 16, fontStyle = FontStyle.Bold };
            style.normal.textColor = GameConstants.Hex(0xf59e0b);
            GUI.Box(new Rect(Screen.width / 2f - 170, 96, 340, 30), "⚠ 내 투사체가 뒤에서 다가옵니다!", style);
        }
        if (State == GameState.GameOver)
            GUI.Box(new Rect(Screen.width / 2f - 120, Screen.height / 2f - 20, 240, 40), "GAME OVER — press R");
    }
}
