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
    bool introAppeared;   // the player's materialise has started
    bool introSound;      // SoundFX.StageArrive played (GameTuning.StageStartLead before the materialise)
    float shakeT, shakeTime, shakeAmp; // screen shake: time left, its length, strength (world units)

    // A short screen shake (the view jitters sideways / up-down, fading out over `time`); a stronger one in progress wins.
    public static void Shake(float amp, float time)
    {
        if (instance == null) return;
        if (instance.shakeT > 0f && instance.shakeAmp * instance.shakeT / instance.shakeTime >= amp) return;
        instance.shakeAmp = amp; instance.shakeTime = instance.shakeT = time;
    }

    // True while the stage-start intro (exit -> player start -> player appears) runs; GameManager.IsPlaying is false meanwhile.
    public static bool IntroActive => instance != null && instance.introT >= 0f;

    // Start the intro for the current stage (after a stage start or advance; not after a heart restart). The camera opens
    // on the exit (boss stages without one: the boss) with the player not there yet, pans to the player's start and the
    // player materialises; with nothing to show it just materialises.
    public static void PlayIntro()
    {
        var p = PlayerController.Instance;
        if (instance == null || p == null || StageController.Instance == null) return;
        var d = OrbitFXKit.OrbitFXDissolve.On(p.gameObject);
        d.Restore(); // a teleport's dissolve-out may still hold the materials
        if (!StageController.Instance.IntroTarget(out instance.introTheta, out instance.introY)) { SoundFX.StageArrive(); Appear(p); return; }
        d.SetAmount(1f); // not there yet
        Snap();
        instance.introT = 0f;
        instance.introAppeared = false;
        instance.introSound = false;
    }

    // The player materialises at its start: the teleport flash and the dissolve run backwards (IntroAppearTime).
    static void Appear(PlayerController p)
    {
        OrbitFXKit.OrbitFX.Spawn(OrbitFXKit.OrbitFX.DoorTeleport, CylMath.CylToWorld(p.Theta, p.Y), Quaternion.LookRotation(CylMath.Outward(p.Theta)));
        OrbitFXKit.OrbitFXDissolve.On(p.gameObject).DissolveIn(GameTuning.I.IntroAppearTime);
    }

    // Camera feet position during the intro: hold on the exit (IntroHoldTime), pan to the player's start (IntroPanTime),
    // the player materialises (IntroAppearTime), then play. A click / fire press skips: the player is simply there.
    void UpdateIntro(PlayerController p)
    {
        if (GameManager.Instance.State != GameState.Playing) return; // paused: hold
        var g = GameTuning.I;
        introT += Time.unscaledDeltaTime;
        bool skip = introT > 0.1f && KeyBindings.Pressed(GameAction.Fire); // the fire input skips the intro
        float arrive = g.IntroHoldTime + g.IntroPanTime;
        if (!skip && !introSound && introT >= arrive - g.StageStartLead) { introSound = true; SoundFX.StageArrive(); }
        if (skip) OrbitFXKit.OrbitFXDissolve.On(p.gameObject).Restore();
        else if (!introAppeared && introT >= arrive) { introAppeared = true; Appear(p); }
        if (skip || introT >= arrive + g.IntroAppearTime) { introT = -1f; p.HoldFire = skip; Snap(); return; }
        // 1 = on the target: hold, then ease back to the player
        float k = introT < g.IntroHoldTime ? 1f : 1f - Mathf.Min(1f, (introT - g.IntroHoldTime) / g.IntroPanTime);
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
        if (shakeT > 0f) // after aiming: the whole view shifts, it doesn't swing
        {
            if (GameManager.IsPlaying) shakeT -= Time.deltaTime;
            float a = shakeAmp * Mathf.Max(0f, shakeT / shakeTime), t = Time.time * 38f;
            transform.position += (transform.right * (Mathf.PerlinNoise(t, 0.3f) - 0.5f) + transform.up * (Mathf.PerlinNoise(0.7f, t) - 0.5f)) * 2f * a;
        }
    }
}
