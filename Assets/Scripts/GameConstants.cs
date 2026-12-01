using UnityEngine;

// All tuning numbers from orbit_breaker.html, in one place.
public static class GameConstants
{
    // Grid: 1 cell = 1 unit. The walk circle (PlayRadius) is a whole number of cells; radii derive from it (CylMath).
    public const int DefaultCells = 36;
    public static int StageCells(int stage) => DefaultCells; // per-stage circumference hook
    public const float WalkOffset = 0.72f;    // PlayRadius - cylinder radius (HTML)
    public const float HtmlPlayRadius = 6.72f; // HTML walk radius; hit sizes in HTML radians are converted via CylMath.Arc
    public const float TierSpacing = 2f;      // cells between platform tiers
    public const float CylHeight = 24.0f;
    public const float Gravity = -62.0f;
    public const float FallGravity = -124.0f;
    public const float JumpVel = 18.0f;     // peak v^2/(2*62) = 2.61: clears one 2-cell tier, not two
    public const float BossJumpVel = 14.8f; // peak 1.77: stays below the first tier (HTML: 2.2 vs 2.5)
    // Horizontal speeds in cells/s (converted to rad/s with CylMath.Rad)
    public const float PlayerSpeed = 14f;                // HTML 2.05 rad/s = 13.78 u/s
    public const float WalkerSpeed = 3.5f;               // HTML 0.5 rad/s base; x(0.75 + min(0.6, stage*0.08)), shooter x0.75
    public const float BossSpeed = 5.75f;                // HTML 0.85 rad/s = 5.71 u/s
    public const float BossSpeedPerWorld = 0.75f;        // HTML +0.1 rad/s = 0.67 u/s
    // Laser drone (third enemy type; one per normal stage; flies around the whole ring, ignores platform gaps)
    public const float LaserRange = 5f;          // cells, horizontal and vertical
    public const float LaserDroneSpeed = 2.5f;   // cells/s
    public const int LaserDroneHp = 2;
    public const float LaserWarnTime = 0.6f;     // red warning line before the beam
    public const float LaserActiveTime = 0.25f;  // beam damages while active
    public const float LaserCooldown = 1.5f;
    public const float LaserThickness = 0.3f;
    public const float LaserAlignCells = 0.25f;  // "same X" tolerance for the vertical laser
    public const float LaserEmitY = 0.7f;        // hover height: hull centre and beam above the drone's tier (no gravity)
    public const float PlayerHeight = 1.35f;
    public const float PlayerHalfAng = 0.085f;

    public const float ProjRadius = 0.68f;
    public const float ProjSpeed = PlayerSpeed * 1.05f;   // cells/s
    public const float EnemyProjSpeed = ProjSpeed * 0.5f; // cells/s
    public const float ProjMaxRev = 1.5f;
    public const float ProjMaxAngle = ProjMaxRev * Mathf.PI * 2f;
    public const float ProjFadeStart = 1.15f * Mathf.PI * 2f;
    public const float ProjArmAngle = 0.42f; // HTML radians, use via CylMath.Arc
    public const float ShootCooldown = 0.55f;

    public const int MaxHp = 5;
    public const float InvulnTime = 1.2f;
    public const float JumpBufferTime = 0.14f;
    public const float FireBufferTime = 0.14f; // fire pressed in the air is kept this long and fires on landing
    public const float CoyoteTime = 0.11f;
    public const float DropTime = 0.22f;

    // Camera: pulled back far enough that CamVisibleCells of the walk ring face it (a cylinder shows < Cells/2),
    // with the FOV narrowed so the frame at the player keeps a fixed height (near-orthographic, ok to distort).
    public const float CamVisibleCells = 16f;
    public const float CamHalfHeight = 5.0f;   // half frame height at the player's depth (HTML: 6.72 at 52 deg / 13.78)
    public const float CamPitch = 0.16f;       // camera height above the player per unit of depth (HTML 2.2 / 13.78)
    public const float CamFrameCenter = 1.5f;  // frame centre above the player's feet
    public const float FogAtPlayer = 0.248f;   // exp2 fog density x camera-player distance (HTML 0.018 x 13.78)
    public const float MaxDt = 0.05f;

    // Colours (hex from the HTML)
    public static Color Hex(int rgb, float a = 1f) =>
        new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);
}
