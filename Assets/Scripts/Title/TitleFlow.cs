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

    public static void LoadMainAndStart()
    {
        if (!hooked) { SceneManager.sceneLoaded += OnLoaded; hooked = true; }
        SceneManager.LoadScene(MainScene);
    }

    static void OnLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != MainScene) return; // some other scene: keep waiting for Main
        SceneManager.sceneLoaded -= OnLoaded;
        hooked = false;
        new GameObject("TitleAutoStart").AddComponent<MainAutoStart>();
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { hooked = false; } // domain reload may be off
}

// Lives one frame inside Main. Every Awake/Start of the scene has run by its first Update (GameManager.Awake set State = Start,
// StageController.Start built the stage and placed the player, CameraFollow.Awake registered itself); running before GameUI.Update
// (execution order) means GameUI never sees GameState.Start, so the start card is never shown.
[DefaultExecutionOrder(-1000)]
public class MainAutoStart : MonoBehaviour
{
    void Update()
    {
        var gm = GameManager.Instance;
        if (gm != null && gm.State == GameState.Start)
        {
            gm.State = GameState.Playing; // same two lines as GameUI.StartGame (without the editor-only debug stage picker)
            CameraFollow.PlayIntro();
        }
        Destroy(gameObject);
    }
}
