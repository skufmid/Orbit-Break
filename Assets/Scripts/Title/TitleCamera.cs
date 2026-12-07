using UnityEngine;

// Title camera: a three-quarter view of the character, framed so the character sits in the right 60% of the screen
// (menu and logo own the left 40%). Motion is subtle: a slow sway plus a small share of the character's run and jump.
[RequireComponent(typeof(Camera))]
public class TitleCamera : MonoBehaviour
{
    public float Fov = 28f;
    public float Distance = 5.9f;
    [Tooltip("옆모습(0)에서 정면 쪽으로 돌린 각도")] public float AzimuthDeg = 26f;
    [Tooltip("바라보는 높이 (발 기준, 가슴 쪽)")] public float FocusHeight = 0.95f;
    public float CameraLift = 0.25f;
    [Tooltip("캐릭터를 놓을 화면 가로 위치 (-1 왼쪽 .. 1 오른쪽). 0.46 ≈ 오른쪽 60% 영역의 한가운데(총구가 화면 끝에 닿지 않는 위치)")] public float CharacterNdcX = 0.46f;
    [Tooltip("캐릭터가 홈 위치에서 벗어났을 때 카메라가 따라가는 비율 (지금은 캐릭터가 제자리라 영향 없음)")] public float Follow = 0.22f;
    public float SwayDeg = 1.4f, SwayPeriod = 16f, DollyAmount = 0.12f;
    public Color BackColor = new Color32(0x05, 0x0a, 0x1c, 255);

    Camera cam;

    void Awake()
    {
        cam = GetComponent<Camera>();
        cam.fieldOfView = Fov;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 100f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = BackColor;
    }

    void LateUpdate()
    {
        var ch = TitleCharacter.Instance;
        float xo = ch != null ? ch.XOff : 0f, yo = ch != null ? ch.YOff : 0f;
        float t = Time.time, w = 2f * Mathf.PI / SwayPeriod;

        float az = (AzimuthDeg + Mathf.Sin(t * w) * SwayDeg) * Mathf.Deg2Rad;
        float dist = Distance + Mathf.Sin(t * w * 0.7f + 1.3f) * DollyAmount;
        Vector3 home = CylMath.CylToWorld(0f, 0f);
        Vector3 focus = home + CylMath.Tangent(0f) * (xo * Follow) + Vector3.up * (FocusHeight + yo * Follow);
        Vector3 fromFocus = CylMath.Outward(0f) * Mathf.Cos(az) - CylMath.Tangent(0f) * Mathf.Sin(az);

        cam.fieldOfView = Fov;
        transform.position = focus + fromFocus * dist + Vector3.up * CameraLift;
        transform.LookAt(focus);
        // Aim to the left of the character so it lands at CharacterNdcX; uses the live aspect, so any window shape keeps the 40/60 split.
        float halfW = Mathf.Tan(Fov * 0.5f * Mathf.Deg2Rad) * cam.aspect * dist;
        transform.LookAt(focus - transform.right * (CharacterNdcX * halfW));
    }
}
