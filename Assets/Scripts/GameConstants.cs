using UnityEngine;

// All tuning numbers from orbit_breaker.html, in one place.
public static class GameConstants
{
    public const float CylRadius = 6.0f;
    public const float CylHeight = 24.0f;
    public const float PlayRadius = CylRadius + 0.72f; // where entities walk & shots orbit
    public const float Gravity = -62.0f;
    public const float FallGravity = -124.0f;
    public const float JumpVel = 18.9f;
    public const float PlayerSpeed = 2.05f; // rad/s around cylinder
    public const float PlayerHeight = 1.35f;
    public const float PlayerHalfAng = 0.085f;

    public const float ProjRadius = 0.68f;
    public const float ProjSpeed = PlayerSpeed * 1.05f;
    public const float EnemyProjSpeed = ProjSpeed * 0.5f;
    public const float ProjMaxRev = 1.5f;
    public const float ProjMaxAngle = ProjMaxRev * Mathf.PI * 2f;
    public const float ProjFadeStart = 1.15f * Mathf.PI * 2f;
    public const float ProjArmAngle = 0.42f;
    public const float ShootCooldown = 0.55f;

    public const int MaxHp = 5;
    public const float InvulnTime = 1.2f;
    public const float JumpBufferTime = 0.14f;
    public const float CoyoteTime = 0.11f;
    public const float DropTime = 0.22f;

    public const float CamDistance = CylRadius + 14.5f;
    public const float MaxDt = 0.05f;

    // Colours (hex from the HTML)
    public static Color Hex(int rgb, float a = 1f) =>
        new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);
}
