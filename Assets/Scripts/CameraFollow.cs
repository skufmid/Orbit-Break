using UnityEngine;
using UnityEngine.InputSystem;

// Smooth camera orbit around the cylinder (camTheta/camY from the HTML's updateGame + updateCamera).
[RequireComponent(typeof(Camera))]
public class CameraFollow : MonoBehaviour
{
    static CameraFollow instance;
    float camTheta, camY; // camY smooths the player's feet height
    float center, halfHeight, pitch; bool framed; // framing (screen centre above the feet, half height); eases to the stage's target
    Camera cam;
    float introT = -1f;   // >= 0: stage-start intro running (seconds in)
    float introTheta, introY; // where the intro looks (exit door / boss)

    // True while the stage-start intro (player -> exit -> player) runs; GameManager.IsPlaying is false meanwhile.
    public static bool IntroActive => instance != null && instance.introT >= 0f;

    // Start the intro for the current stage (after a stage start or advance; not after a heart restart).
    public static void PlayIntro()
    {
        if (instance == null || StageController.Instance == null || !StageController.Instance.IntroTarget(out instance.introTheta, out instance.introY)) return;
        Snap();
        instance.introT = 0f;
    }

    // Camera feet position during the intro; ends the intro (back on the player) when done or on a click / fire press.
    void UpdateIntro(PlayerController p)
    {
        if (GameManager.Instance.State != GameState.Playing) return; // paused: hold
        var g = GameTuning.I;
        introT += Time.unscaledDeltaTime;
        var kb = Keyboard.current; var mouse = Mouse.current;
        bool skip = introT > 0.1f && ((mouse != null && mouse.leftButton.wasPressedThisFrame) || (kb != null && (kb.jKey.wasPressedThisFrame || kb.zKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)));
        float total = 2f * g.IntroPanTime + g.IntroHoldTime;
        if (skip || introT >= total) { introT = -1f; p.HoldFire = skip; Snap(); return; }
        // 0..1 toward the target: ease out, hold, ease back
        float k = introT < g.IntroPanTime ? introT / g.IntroPanTime : introT < g.IntroPanTime + g.IntroHoldTime ? 1f : 1f - (introT - g.IntroPanTime - g.IntroHoldTime) / g.IntroPanTime;
        k = Mathf.SmoothStep(0f, 1f, k);
        camTheta = CylMath.WrapAngle(p.Theta + CylMath.AngleDiff(introTheta, p.Theta) * k);
        camY = Mathf.Lerp(p.Y, introY, k);
    }

    void Awake()
    {
        instance = this;
        cam = GetComponent<Camera>();
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 150f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = GameConstants.Hex(0x060a14);
    }

    public static void Snap()
    {
        if (instance == null) return;
        instance.camTheta = PlayerController.Instance != null ? PlayerController.Instance.Theta : 0f;
        instance.camY = PlayerController.Instance != null ? PlayerController.Instance.Y : 0f;
        instance.framed = false; // jump straight to this stage's framing
    }

    void LateUpdate()
    {
        var p = PlayerController.Instance;
        if (p != null && IntroActive) UpdateIntro(p);
        else if (p != null && GameManager.IsPlaying)
        {
            float dt = GameManager.Dt;
            camTheta = CylMath.WrapAngle(camTheta + CylMath.AngleDiff(p.Theta, camTheta) * Mathf.Min(1f, dt * 8.5f));
            camY += (p.Y - camY) * Mathf.Min(1f, dt * 6.5f);
        }
        // Derived from the cell count each frame (stages may change it): distance, height, aim and FOV.
        float dist = CylMath.CamDistance, depth = CylMath.CamDepth;
        var g = GameTuning.I; var sc = StageController.Instance;
        bool fly = sc != null && sc.FlyingBossActive, boss = sc != null && sc.BossActive; // boss stages frame higher and wider
        float tc = fly ? g.FlyBossCamCenter : boss ? g.BossCamCenter : g.CamFrameCenter, th = fly ? g.FlyBossCamHalfHeight : boss ? g.BossCamHalfHeight : g.CamHalfHeight;
        float k = framed ? Mathf.Min(1f, Time.unscaledDeltaTime * 3f) : 1f;
        float tp = sc != null && sc.GroundBossActive ? g.BossCamPitch : g.CamPitch; // ground boss: camera higher, looking down
        center += (tc - center) * k; halfHeight += (th - halfHeight) * k; pitch += (tp - pitch) * k; framed = true;
        float height = pitch * depth;
        float feetY = camY;
        cam.fieldOfView = 2f * Mathf.Atan(halfHeight / depth) * Mathf.Rad2Deg;
        transform.position = CylMath.CylToWorld(camTheta, feetY + height, dist);
        // Aim so the line of sight passes `center` above the feet at the player's depth.
        transform.LookAt(new Vector3(0f, feetY + height - (height - center) * dist / depth, 0f));
    }
}
