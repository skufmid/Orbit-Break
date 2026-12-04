using System;
using UnityEngine;

public enum GameState { Start, Playing, Paused, GameOver }

public struct StageInfo
{
    public int world, sub;
    public string label;
    public bool isBoss;
}

// Global game state; GameUI drives the menus.
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    public int Stage = 1; // "wave" in the HTML
    public int Score;
    public GameState State = GameState.Start;

    public event Action<string> GameOver; // reason text

    public static StageInfo GetStageInfo(int w)
    {
        if (w == GameConstants.TestStage) return new StageInfo { world = 1, sub = 0, label = "TEST" };
        const int N = GameConstants.StagesPerWorld;
        int world = (w - 1) / N + 1, sub = (w - 1) % N + 1;
        return new StageInfo { world = world, sub = sub, label = $"{world}-{sub}", isBoss = sub == N };
    }

    public static float Dt => Mathf.Min(GameConstants.MaxDt, Time.deltaTime);
    public static bool IsPlaying => Instance != null && Instance.State == GameState.Playing && !CameraFollow.IntroActive; // the stage-start camera intro freezes the game

    void Awake()
    {
        Instance = this;
        State = GameState.Start;
    }

#if UNITY_EDITOR
    // Scripts recompiled during Play (hot reload) wipe every static Instance and Awake never reruns, so the game can't go on.
    void OnEnable()
    {
        if (Instance != null) return;
        Debug.LogWarning("[OrbitBreaker] 플레이 중에 스크립트가 다시 컴파일되어 플레이를 멈춥니다. 다시 Play 하세요.");
        UnityEditor.EditorApplication.isPlaying = false;
    }
#endif

    void Update() => SoundFX.UpdateBgm(State);

    public void EndGame(string reason)
    {
        if (State == GameState.GameOver) return;
        State = GameState.GameOver;
        Debug.Log($"[OrbitBreaker] GAME OVER: {reason} (score {Score}, stage {GetStageInfo(Stage).label})");
        GameOver?.Invoke(reason);
    }
}
