using System;
using UnityEngine;

public enum GameState { Start, Playing, Paused, GameOver, Cleared } // Cleared: the final stage was cleared (SUCCESS screen)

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
    public event Action Won;              // the final stage (GameTuning.FinalStage) was cleared

    public static StageInfo GetStageInfo(int w)
    {
        if (w == GameConstants.TestStage) return new StageInfo { world = 1, sub = 0, label = "TEST" };
        const int N = GameConstants.StagesPerWorld;
        int world = (w - 1) / N + 1, sub = (w - 1) % N + 1;
        return new StageInfo { world = world, sub = sub, label = $"{world}-{sub}", isBoss = sub == N };
    }

    // Clear time: play time of the whole run, from 1-1 to the final boss's death (GameTuning.FinalStage, 2-5). Static so it
    // carries over a TRY AGAIN (Main reloaded at the same stage: the retries count); a run from 1-1 starts it at 0.
    // Counts while Playing only (not paused, not on a menu or the game-over screen), in real time (hit-stop doesn't slow it).
    // Two clocks: RunTime counts everything, retries included; CleanRunTime only what led to the clear, as if done in one
    // go: the time of the run that reached the end (a game over sends the run back to 1-1: RetryRun starts it over).
    public static float RunTime;
    public static bool RunTimeStopped;
    static float cleanTime, stageTime;
    public static float CleanRunTime => cleanTime + stageTime;
    public static void ResetRunTime() { RunTime = 0f; RunTimeStopped = false; cleanTime = stageTime = 0f; }
    public static void CommitStageTime() { cleanTime += stageTime; stageTime = 0f; }
    public static void RetryRun() { cleanTime = stageTime = 0f; RunTimeStopped = false; } // a death: back to 1-1, the one-go clock from 0
    public static string FormatTime(float t)
    {
        int cs = Mathf.FloorToInt(t * 100f), h = cs / 360000, m = cs / 6000 % 60, s = cs / 100 % 60, c = cs % 100;
        return h > 0 ? $"{h}:{m:00}:{s:00}.{c:00}" : $"{m:00}:{s:00}.{c:00}";
    }
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => ResetRunTime(); // domain reload may be off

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

    void Update()
    {
        if (State == GameState.Playing && !RunTimeStopped) { float d = Mathf.Min(Time.unscaledDeltaTime, 0.25f); RunTime += d; stageTime += d; }
        SoundFX.UpdateBgm(State);
        SoundFX.UpdateShotLoop(State == GameState.Playing ? PlayerProjectile.All : null);
    }

    public void EndGame(string reason)
    {
        if (State == GameState.GameOver || State == GameState.Cleared) return;
        State = GameState.GameOver;
        Debug.Log($"[OrbitBreaker] GAME OVER: {reason} (score {Score}, stage {GetStageInfo(Stage).label})");
        GameOver?.Invoke(reason);
    }

    // The final stage was cleared: the run ends with the SUCCESS screen.
    public void Win()
    {
        if (State == GameState.GameOver || State == GameState.Cleared) return;
        State = GameState.Cleared;
        Debug.Log($"[OrbitBreaker] SUCCESS (score {Score}, stage {GetStageInfo(Stage).label})");
        Won?.Invoke();
    }
}
