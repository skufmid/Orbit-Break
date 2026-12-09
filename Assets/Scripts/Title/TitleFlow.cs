using UnityEngine;
using UnityEngine.SceneManagement;

// Title -> Main hand-off. Nothing in Main.unity or the game scripts changes: when START is pressed the title registers a
// one-shot sceneLoaded hook, which drops a MainAutoStart object into Main. That object does what GameUI.StartGame does
// (State = Playing + camera intro) before GameUI's first Update, so Main's own "게임 시작" card never shows.
public static class TitleFlow
{
    public const string MainScene = "Main";
    public const string TitleScene = "Title";

    static bool hooked;
    static int autoStage; // > 0: Main must start straight into play at this stage (no start card, no stage picker)

    // stage: where play starts (RESTART / TRY AGAIN pass the current one; the title's START, 1-1).
    // retry: after a game over (TRY AGAIN): the total clock goes on, the failed run is dropped from the one-go time.
    public static void LoadMainAndStart(int stage = 1, bool retry = false)
    {
        autoStage = Mathf.Max(1, stage);
        if (!retry) GameManager.ResetRunTime(); // a new run (START, SUCCESS > TRY AGAIN)
        else GameManager.RetryRun();
        if (!hooked) { SceneManager.sceneLoaded += OnLoaded; hooked = true; }
        SceneManager.LoadScene(MainScene);
    }

    // Called by MainAutoStart and by GameUI.Update before it shows any card, so whichever runs first that frame starts play
    // and the start card (with its test stage picker) never shows, not even for a frame.
    public static void TryAutoStart()
    {
        var gm = GameManager.Instance;
        if (autoStage <= 0 || gm == null || gm.State != GameState.Start || StageController.Instance == null) return;
        int stage = autoStage;
        autoStage = 0;
        if (stage != 1) StageController.Instance.JumpToStage(stage);
        gm.State = GameState.Playing; // same as GameUI.StartGame (without the debug stage picker)
        CameraFollow.PlayIntro();
    }

    static void OnLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != MainScene) return; // some other scene: keep waiting for Main
        SceneManager.sceneLoaded -= OnLoaded;
        hooked = false;
        new GameObject("TitleAutoStart").AddComponent<MainAutoStart>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { hooked = false; autoStage = 0; } // domain reload may be off
}

// Lives one frame inside Main. Every Awake/Start of the scene has run by its first Update (GameManager.Awake set State = Start,
// StageController.Start built the stage and placed the player, CameraFollow.Awake registered itself); running before GameUI.Update
// (execution order) means GameUI never sees GameState.Start, so the start card is never shown.
[DefaultExecutionOrder(-1000)]
public class MainAutoStart : MonoBehaviour
{
    void Update()
    {
        TitleFlow.TryAutoStart();
        Destroy(gameObject);
    }
}
