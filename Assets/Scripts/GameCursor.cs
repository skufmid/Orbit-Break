using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The in-game mouse cursor (UI_png_v2/mouse), drawn as a UI image over everything instead of the system cursor, so it
// scales with the game like the HUD. Lives across scenes (title and game):
//   arrow (CURSOR_Pointer)       title, menus, end screens, and over any UI element
//   blue crosshair (CURSOR_Aim)  while playing
//   red crosshair (CURSOR_AimEnemy) while playing with the mouse over an enemy or boss
public class GameCursor : MonoBehaviour
{
    const float Scale = 0.42f; // UI units per sprite px: the crosshair (68 px visible) is about 29 units across
    static GameCursor instance;

    RectTransform canvasRt, rt;
    Image img;
    Sprite pointer, aim, aimEnemy;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (instance != null) return;
        var go = new GameObject("GameCursor");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GameCursor>();
    }

    void Awake()
    {
        var cgo = new GameObject("Cursor Canvas", typeof(Canvas), typeof(CanvasScaler));
        cgo.transform.SetParent(transform, false);
        var canvas = cgo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 32000; // above every window
        var scaler = cgo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1280, 720); scaler.matchWidthOrHeight = 0.5f;
        canvasRt = (RectTransform)cgo.transform;

        var go = new GameObject("Cursor", typeof(RectTransform));
        go.transform.SetParent(cgo.transform, false);
        rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        img = go.AddComponent<Image>();
        img.raycastTarget = false; // never blocks a click

        pointer = Resources.Load<Sprite>("UIKit/CURSOR_Pointer");
        aim = Resources.Load<Sprite>("UIKit/CURSOR_Aim");
        aimEnemy = Resources.Load<Sprite>("UIKit/CURSOR_AimEnemy");
        Cursor.visible = pointer == null; // keep the system cursor if the art is missing
    }

    void OnApplicationFocus(bool focus) { if (focus && pointer != null) Cursor.visible = false; }

    void OnDestroy() { if (instance == this) { instance = null; Cursor.visible = true; } }

    void LateUpdate()
    {
        var mouse = Mouse.current;
        if (mouse == null || pointer == null) { img.enabled = false; return; }
        Vector2 screen = mouse.position.ReadValue();

        // which cursor
        var gm = GameManager.Instance;
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool playing = gm != null && gm.State == GameState.Playing && !overUi;
        Sprite s = pointer;
        if (playing)
        {
            var sc = StageController.Instance; var cam = Camera.main;
            s = sc != null && cam != null && sc.EnemyAtScreen(cam, screen) ? aimEnemy : aim;
        }
        if (img.sprite != s)
        {
            img.sprite = s;
            rt.sizeDelta = new Vector2(s.rect.width, s.rect.height) * Scale;
            // the click point: the arrow's tip (12, 13 px from its top-left), the crosshair's centre
            rt.pivot = s == pointer ? new Vector2(12f / s.rect.width, 1f - 13f / s.rect.height) : new Vector2(0.5f, 0.5f);
        }
        img.enabled = true;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screen, null, out var local);
        rt.anchoredPosition = local;
    }
}
