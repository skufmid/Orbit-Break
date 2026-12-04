using UnityEngine;

// Fixed numbers: grid, level geometry and formula-level layout. Changing these would break the level assets or the grid,
// so they are not in the Inspector. Gameplay-feel numbers (speeds, HP, timers, hit sizes, scores...) are in GameTuning.
public static class GameConstants
{
    // Grid: 1 cell = 1 unit. The walk circle (PlayRadius) is a whole number of cells; the playfield radii derive from it (CylMath).
    // Only the tower mesh stays the 36-cell size (CylMath.TowerRadius): a bigger stage leaves a gap between tower and platforms.
    public const int DefaultCells = 36;
    public static int StageCells(int stage) => DefaultCells; // per-stage circumference hook
    public const float WalkOffset = 0.72f;    // PlayRadius - cylinder radius (HTML)
    public const float HtmlPlayRadius = 6.72f; // HTML walk radius; hit sizes in HTML radians are converted via CylMath.Arc
    public const float TierSpacing = 2f;      // cells between platform tiers
    public const float CylHeight = 24.0f;
    public const float ShotHeight = 0.78f;   // shot centre above the shooter's feet; mirrors and hearts sit this high above their tier
    public const float MirrorCatch = 0.5f;   // cells: a shot within this of a mirror's centre line (across its travel) bounces
    // Wall (LevelData only): solid block one cell wide and one cell tall (stack them for taller walls). Stops every shot and
    // laser, and bodies sideways; its top can be stood on and it bumps heads from below.
    public const float BodyHalfCells = 0.3f;    // half width of a player/enemy body against a wall
    public const float BodyHeight = 1.35f;      // head height for bumping a wall from below
    public const float RampSnap = 0.35f;        // a standing player follows a ramp surface up to this far above/below its feet

    // Formula stages (no LevelData asset) and the editor's export of them
    public const int ShieldStartSide = -1;        // shield starts on -theta (left); that side's same-tier neighbour platform is removed
    public const int StagesPerWorld = 5;          // X-1..X-4 normal, X-5 boss
    public const int BreakerFirstStage = 3;       // 1-3
    public const int EnemyBaseCount = 4;
    public const int EnemiesPerStage = 2;
    public const float ShooterRatio = 0.3f;
    public const float SpawnSafeArc = 0.7f;       // HTML radians: a formula enemy this close to the player moves half a lap
    public const float SpawnSafeY = 1.5f;

    public const float MaxDt = 0.05f;
    public const int TestStage = 0;      // "TEST" (Levels/Stage_TEST): only via the start-screen picker / Level Editor; clearing it goes to 1-1
    public const int DebugMaxStage = 50; // start-screen debug stage picker upper bound
    public const bool ShowTestStagePicker = true; // TEMPORARY test feature: stage picker on the start screen in all builds. Set false for release.

    // Colours (hex from the HTML)
    public static Color Hex(int rgb, float a = 1f) =>
        new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, a);
}
