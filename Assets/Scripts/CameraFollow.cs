using UnityEngine;

// Smooth camera orbit around the cylinder (camTheta/camY from the HTML's updateGame + updateCamera).
[RequireComponent(typeof(Camera))]
public class CameraFollow : MonoBehaviour
{
    static CameraFollow instance;
    float camTheta, camY = 2.2f;

    void Awake()
    {
        instance = this;
        var cam = GetComponent<Camera>();
        cam.fieldOfView = 52f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 150f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = GameConstants.Hex(0x060a14);
    }

    public static void Snap()
    {
        if (instance == null) return;
        instance.camTheta = PlayerController.Instance != null ? PlayerController.Instance.Theta : 0f;
        instance.camY = (PlayerController.Instance != null ? PlayerController.Instance.Y : 0f) + 2.2f;
    }

    void LateUpdate()
    {
        var p = PlayerController.Instance;
        if (p != null && GameManager.IsPlaying)
        {
            float dt = GameManager.Dt;
            camTheta = CylMath.WrapAngle(camTheta + CylMath.AngleDiff(p.Theta, camTheta) * Mathf.Min(1f, dt * 8.5f));
            camY += (p.Y + 2.2f - camY) * Mathf.Min(1f, dt * 6.5f);
        }
        transform.position = CylMath.CylToWorld(camTheta, camY, GameConstants.CamDistance);
        transform.LookAt(new Vector3(0f, camY - 0.9f, 0f));
    }

    public float CamTheta => camTheta; // radar rotates by this (phase 3)
}
