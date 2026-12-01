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
        int world = (w - 1) / 4 + 1, sub = (w - 1) % 4 + 1;
        return new StageInfo { world = world, sub = sub, label = $"{world}-{sub}", isBoss = sub == 4 };
    }

    public static float Dt => Mathf.Min(GameConstants.MaxDt, Time.deltaTime);
    public static bool IsPlaying => Instance == null || Instance.State == GameState.Playing;

    void Awake()
    {
        Instance = this;
        State = GameState.Start;
    }

    public void EndGame(string reason)
    {
        if (State == GameState.GameOver) return;
        State = GameState.GameOver;
        Debug.Log($"[OrbitBreaker] GAME OVER: {reason} (score {Score}, stage {GetStageInfo(Stage).label})");
        GameOver?.Invoke(reason);
    }
}
