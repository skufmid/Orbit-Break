using UnityEngine;

// Smooth camera orbit around the cylinder (camTheta/camY from the HTML's updateGame + updateCamera).
[RequireComponent(typeof(Camera))]
public class CameraFollow : MonoBehaviour
{
    static CameraFollow instance;
    float camTheta, camY; // camY smooths the player's feet height
    float flyMix;         // 0..1: framing for a flying boss (higher, wider)
    Camera cam;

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
    }

    void LateUpdate()
    {
        var p = PlayerController.Instance;
        if (p != null && GameManager.IsPlaying)
        {
            float dt = GameManager.Dt;
            camTheta = CylMath.WrapAngle(camTheta + CylMath.AngleDiff(p.Theta, camTheta) * Mathf.Min(1f, dt * 8.5f));
            camY += (p.Y - camY) * Mathf.Min(1f, dt * 6.5f);
        }
        // Derived from the cell count each frame (stages may change it): distance, height, aim and FOV.
        float dist = CylMath.CamDistance, depth = CylMath.CamDepth;
        float height = GameTuning.I.CamPitch * depth;
        bool fly = StageController.Instance != null && StageController.Instance.FlyingBossActive;
        flyMix += ((fly ? 1f : 0f) - flyMix) * Mathf.Min(1f, Time.unscaledDeltaTime * 3f);
        float center = Mathf.Lerp(GameTuning.I.CamFrameCenter, GameTuning.I.FlyBossCamCenter, flyMix);
        // Normal framing is fixed so tiers 0-4 stay in view; the flying-boss framing still follows the player.
        float feetY = GameTuning.I.CamFixedCenterY > 0f ? Mathf.Lerp(GameTuning.I.CamFixedCenterY - GameTuning.I.CamFrameCenter, camY, flyMix) : camY;
        cam.fieldOfView = 2f * Mathf.Atan(Mathf.Lerp(GameTuning.I.CamHalfHeight, GameTuning.I.FlyBossCamHalfHeight, flyMix) / depth) * Mathf.Rad2Deg;
        transform.position = CylMath.CylToWorld(camTheta, feetY + height, dist);
        // Aim so the line of sight passes `center` above the feet at the player's depth.
        transform.LookAt(new Vector3(0f, feetY + height - (height - center) * dist / depth, 0f));
    }
}
