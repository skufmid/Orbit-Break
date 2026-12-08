using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// The mouse cursor (UI_png_v2/mouse), drawn as a UI image over everything instead of the system cursor, so it scales
// with the game like the HUD. Lives across scenes (title and game):
//   arrow (CURSOR_Pointer)           the default
//   blue crosshair (CURSOR_Aim)      over a box button marked CursorTarget (menu / window buttons, tabs, RESET,
//                                    OFF / ON, the top-right buttons, the title menu): not option rows, arrows or bars
//   red crosshair (CURSOR_AimEnemy)  over one with the left mouse button held
public class GameCursor : MonoBehaviour
{
    const float Scale = 0.34f; // UI units per sprite px: the crosshair (68 px visible) is about 23 units across
    static GameCursor instance;

    RectTransform canvasRt, rt;
    Image img;
    Sprite pointer, hover, press;
    PointerEventData probe;
    EventSystem probeOwner; // each scene has its own EventSystem
    readonly List<RaycastResult> hits = new List<RaycastResult>();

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
        Vector2 screen = mouse.position.ReadValue();

        Sprite s = pointer;
        if (OverClickable(screen)) s = mouse.leftButton.isPressed ? press : hover;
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

// Marks a box button (menu buttons, BACK / APPLY, tabs, RESET, OFF / ON, ...): the cursor shows the crosshair over it.
public class CursorTarget : MonoBehaviour { }
