using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The mouse cursor (UI_png_v2/mouse), drawn as a UI image over everything instead of the system cursor (always hidden; in play no cursor at all), so it scales
// with the game like the HUD. Lives across scenes (title and game):
//   arrow (CURSOR_Pointer)           the default
//   blue crosshair (CURSOR_Aim)      over a box button marked CursorTarget (menu / window buttons, tabs, RESET,
//                                    OFF / ON, the title menu): not option rows, arrows or bars
//   red crosshair (CURSOR_AimEnemy)  over one with the left mouse button held
// The crosshair slowly grows a little while hovering and springs down (overshooting) when clicked.
public class GameCursor : MonoBehaviour
{
    const float Scale = 0.34f;    // UI units per sprite px: the arrow
    const float AimScale = 0.55f; // the crosshairs, larger: 68 px visible = about 37 units across
    static GameCursor instance;
    public static bool Hidden; // not drawn (e.g. the frame a screenshot is taken for the Options backdrop)

    RectTransform canvasRt, rt;
    Image img;
    Sprite pointer, hover, press;
    PointerEventData probe;
    EventSystem probeOwner; // each scene has its own EventSystem
    readonly List<RaycastResult> hits = new List<RaycastResult>();
    float size = 1f, sizeVel, hoverTime; // the crosshair's scale: a spring toward the target below

    const float HoverGrow = 0.14f, HoverGrowTime = 1.2f; // hovering: grows by 14 % over 1.2 s
    const float PressSize = 0.8f;                        // held: snaps down to 80 %, overshooting (springy)
    const float Stiffness = 650f, Damping = 15f;         // underdamped: about 25 % overshoot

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
        img.raycastTarget = false; // never blocks a click (and never counts as the hovered element)

        pointer = Resources.Load<Sprite>("UIKit/CURSOR_Pointer");
        hover = Resources.Load<Sprite>("UIKit/CURSOR_Aim");
        press = Resources.Load<Sprite>("UIKit/CURSOR_AimEnemy");
        Cursor.visible = pointer == null; // keep the system cursor if the art is missing
    }

    void OnApplicationFocus(bool focus) { if (focus && pointer != null) Cursor.visible = false; }

    void OnDestroy() { if (instance == this) { instance = null; Cursor.visible = true; } }

    // the topmost UI element under the mouse belongs to an interactable box button (CursorTarget)
    bool OverClickable(Vector2 screen)
    {
        var es = EventSystem.current;
        if (es == null) return false;
        if (probe == null || probeOwner != es) { probe = new PointerEventData(es); probeOwner = es; }
        probe.position = screen;
        hits.Clear();
        es.RaycastAll(probe, hits);
        if (hits.Count == 0) return false;
        var target = hits[0].gameObject.GetComponentInParent<CursorTarget>();
        if (target == null) return false;
        var s = target.GetComponent<Selectable>();
        return s != null && s.IsInteractable() && s.isActiveAndEnabled;
    }

    void LateUpdate()
    {
        var mouse = Mouse.current;
        if (mouse == null || pointer == null) { img.enabled = false; return; }
        // The system cursor never shows: hidden every frame (the editor's Game view and a focus change can bring it back;
        // Awake / OnApplicationFocus alone missed that). The game's own cursor shows only in menus (pause / Esc settings,
        // start, game over, success, the title): in play there is no cursor at all.
        if (Cursor.visible) Cursor.visible = false;
        if (Hidden || (GameManager.Instance != null && GameManager.Instance.State == GameState.Playing)) { img.enabled = false; return; }
        Vector2 screen = mouse.position.ReadValue();

        Sprite s = pointer;
        if (OverClickable(screen)) s = mouse.leftButton.isPressed ? press : hover;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 1f / 30f); // menus run paused (timeScale 0)
        hoverTime = s == pointer ? 0f : hoverTime + dt;
        float target = s == pointer ? 1f : s == press ? PressSize : 1f + HoverGrow * Mathf.SmoothStep(0f, 1f, hoverTime / HoverGrowTime);
        if (s == pointer) { size = 1f; sizeVel = 0f; }
        else { sizeVel += (Stiffness * (target - size) - Damping * sizeVel) * dt; size += sizeVel * dt; }
        rt.localScale = new Vector3(size, size, 1f);
        if (img.sprite != s)
        {
            img.sprite = s;
            rt.sizeDelta = new Vector2(s.rect.width, s.rect.height) * (s == pointer ? Scale : AimScale);
            // the click point: the arrow's tip (12, 13 px from its top-left), the crosshair's centre
            rt.pivot = s == pointer ? new Vector2(12f / s.rect.width, 1f - 13f / s.rect.height) : new Vector2(0.5f, 0.5f);
        }
        img.enabled = true;

        RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRt, screen, null, out var local);
        rt.anchoredPosition = local;
    }
}

// Marks a box button (menu buttons, BACK / APPLY, tabs, RESET, OFF / ON, ...): the cursor shows the crosshair over it.
public class CursorTarget : MonoBehaviour { }
