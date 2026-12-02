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
    public const float PlayerSpeed = 13f;
    public const float BossSpeed = 6f;                   // same in every world
    // Laser drone (third enemy type; one per normal stage; flies around the whole ring, ignores platform gaps)
    public const float LaserRange = 5f;          // cells, horizontal and vertical
    public const float LaserDroneSpeed = 5f;     // cells/s
    public const int LaserDroneHp = 4;
    public const float LaserWarnTime = 0.6f;     // red warning line before the beam
    public const float LaserActiveTime = 0.25f;  // beam damages while active
    public const float LaserCooldown = 1.65f;    // warn + active + cooldown = 2.5 s per attack
    public const float LaserThickness = 0.3f;
    public const float LaserAlignCells = 0.25f;  // "same X" tolerance for the vertical laser
    public const float LaserEmitY = 0.7f;        // hover height: hull centre and beam above the drone's tier (no gravity)
    // Shield soldier (Idle in 1-1, Smart in 1-2): blocks every player shot arriving on its shield side
    public const int ShieldHp = 4;
    public const int ShieldStartSide = -1;        // shield starts on -theta (left); that side's same-tier neighbour platform is removed
    public const float ShieldSmartTurnLead = 2f;  // Smart turns to a side a player shot will reach within this many seconds
    public const float ShieldTurnFlash = 0.25f;   // shield flashes amber this long after it flips
    public const int ScoreShield = 200;
    // Platform breaker (one per normal stage from 1-3): smashes the same-tier neighbour platform the player stands on
    public const int BreakerHp = 6;
    public const float BreakerSpeed = 2.5f;       // cells/s, patrols its platform
    public const float BreakerRushSpeed = 4f;     // cells/s, walking to the platform end before a smash
    public const float BreakerTellTime = 0.8f;    // wind-up at the edge: hammer rises, target platform blinks (blinks from the decision on)
    public const float BreakerSwingTime = 0.15f;  // hammer slams down; the target breaks on impact
    public const float BreakerCooldown = 3f;      // after a smash, before it can start another
    public const float PlatformRespawnTime = 5f;  // a smashed platform comes back after this
    public const int BreakerFirstStage = 3;       // 1-3
    public const int ScoreBreaker = 200;
    // Enemies & stage scaling
    // Walker / shooter stats per world (World2 values also apply to later worlds). Speeds in cells/s.
    public const int Walker1Hp = 2;
    public const int Walker2Hp = 3;
    public const float Walker1Speed = 3f;
    public const float Walker2Speed = 3f;
    public const int Shooter1Hp = 4;
    public const int Shooter2Hp = 4;
    public const float Shooter1Speed = 2f;
    public const float Shooter2Speed = 3f;
    public const float Shooter1BoltSpeed = 5f;
    public const float Shooter2BoltSpeed = 5.5f;
    public const float Shooter1FireInterval = 2.3f; // + ShooterFireRand -> one shot every 3 s on average
    public const float Shooter2FireInterval = 3.3f; // -> every 4 s on average
    public const int BossBaseHp = 30, BossHpPerWorld = 10; // boss hp = base + perWorld * (world - 1)
    public const int EnemyDamage = 2;              // every enemy hit (contact, bolt, missile, laser)
    public const int PlayerShotDamage = 2;         // player's shot vs enemies, boss and the player
    // World 2+ walkers chase the player: hop one tier up/down toward them, and jump the gap to the next
    // platform on their tier when they reach an edge with the player at least ChaserGapJumpCells away.
    public const float ChaserGapJumpCells = 2f;
    public const float ChaserJumpCooldown = 1f; // after landing
    // Power item: once per stage. Normal stages: on an enemy's cell on tiers 2-3 (heights 4/6, "3rd-4th floor" counting
    // the ground as the 1st) within PowerViewCells of the player. Boss stages: 5-6 cells sideways from the player.
    public const float PowerSpawnDelay = 5f;       // after the stage starts (play time)
    public const float PowerBlinkAfter = 5f;       // after spawning
    public const float PowerVanishAfterBlink = 10f;
    public const float PowerRespawnDelay = 5f;     // after a missed item vanishes
    public const float PowerEndBlink = 2f;         // player aura blinks for the last seconds of power
    public const float PowerDuration = 10f;
    public const int PowerShotMult = 2;            // player's shot damage x2
    public const int PowerDamageTaken = 1;         // every hit (enemy or own returning shot) deals 1
    public const int PowerTierMin = 2, PowerTierMax = 3;
    public const float PowerViewCells = CamVisibleCells / 2f; // cells left/right of the player that are on screen
    public const int PowerBossMinCells = 5, PowerBossMaxCells = 6;
    public const float PowerPickupCells = 0.7f, PowerPickupY = 1.0f;
    public const int EnemyBaseCount = 4;
    public const int EnemiesPerStage = 2;
    public const float ShooterRatio = 0.3f;
    public const int ScoreWalker = 100;
    public const int ScoreShooter = 150;
    public const int ScoreLaserDrone = 200;
    public const int ScoreBoss = 1000;
    public const int ScoreStageClear = 300;
    public const int StageClearHeal = 2;
    // Enemy / boss timing
    public const float EnemyBoltLife = 3.4f;
    public const float BossMissileLife = 4.2f;
    public const float BossMissileSpeed = 7f;   // cells/s
    public const float ShooterFirstShotMin = 1.5f;
    public const float ShooterFirstShotRand = 2.0f;
    public const float ShooterFireRand = 1.4f;
    public const float ShooterFireRangeArc = 1.3f;  // HTML radians, use via CylMath.Arc
    public const float ShooterFireRangeY = 3.0f;
    public const float BossFirstAttackDelay = 3.0f;
    public const float BossFirstJumpDelay = 0.8f;
    public const float BossJumpInterval = 1.1f;
    public const float BossJumpRand = 0.6f;
    public const float BossVolley1Time = 0.25f;
    public const float BossVolley2Time = 1.45f;
    public const float BossAttackEnd = 1.85f;
    public const float BossAttackInterval = 3.0f;
    public const float BossAttackRand = 1.0f;
    public const float BossMissileLowY = 1.15f;     // lower missile height above the boss's feet
    public const float BossClearDelay = 1.3f;
    // Hit boxes (arcs are HTML radians, use via CylMath.Arc)
    public const float EnemyHitArc = 0.19f;
    public const float EnemyHitCenterY = 0.65f;
    public const float EnemyHitHalfY = 0.55f;
    public const float BossHitArc = 0.28f;
    public const float BossHitBottom = 0.4f;
    public const float BossHitTop = 5.2f;
    public const float EnemyContactArc = 0.13f;
    public const float EnemyContactY = 0.95f;
    public const float BossContactArc = 0.22f;
    public const float BossContactBottom = 0.5f;
    public const float BossContactTop = 4.9f;
    public const float EnemyShotHitArc = 0.12f;
    public const float EnemyShotHitHalfY = 0.65f;
    public const float ExitEnterArc = 0.22f;
    public const float ExitEnterY = 1.15f;
    public const float SpawnSafeArc = 0.7f;
    public const float SpawnSafeY = 1.5f;
    public const float PlayerHeight = 1.35f;
    public const float PlayerHalfAng = 0.085f;

    public const float ProjRadius = 0.68f;
    public const float ProjSpeed = 14f;   // cells/s
    public const float ProjMaxRev = 1.5f;
    public const float ProjMaxAngle = ProjMaxRev * Mathf.PI * 2f;
    public const float ProjFadeStart = 1.15f * Mathf.PI * 2f;
    public const float ProjArmAngle = 0.42f; // HTML radians, use via CylMath.Arc; counted again from each mirror bounce
    public const float ShotHeight = 0.78f;   // shot centre above the shooter's feet; a mirror's centre sits this high above its tier
    // Wall (LevelData only): solid block one cell wide and one cell tall (stack them for taller walls). Stops every shot and
    // laser, and bodies sideways; its top can be stood on and it bumps heads from below.
    public const float BodyHalfCells = 0.3f;    // half width of a player/enemy body against a wall
    public const float BodyHeight = 1.35f;      // head height for bumping a wall from below
    public const float HeartScale = 1.3f;                 // heart crystal size (mesh and hit)
    public const float HeartRadius = 0.4f * HeartScale;   // cells, crystal body around its centre
    public const float HeartShotRadius = 0.35f;           // player shot's core; centres closer than both radii hit (< 1 cell, so a shot in the next column misses)
    public const int HeartBreakDamage = 1;          // HP lost when a heart breaks (kept through the restart)
    public const float HeartRestartDelay = 1.5f; // banner time between a broken heart and the stage restart
    public const float MirrorCatch = 0.5f;   // cells: a shot within this of a mirror's centre line (across its travel) bounces
    // Pushable mirrors (those standing on a platform or the ground; floating ones are fixed and pass-through)
    public const float MirrorPushSpeed = 7f;     // cells/s while the player walks into it (player walks 13)
    public const float MirrorContact = 0.8f;     // cells between player and mirror centres when touching
    public const float MirrorSnapSpeed = 4f;     // cells/s: a released mirror slides to the nearest whole cell
    // Flying boss (a boss placed on tier >= 1 in a LevelData asset, 2-4): hovers, tracks slowly, drops bombs, only
    // vertical (mirror-reflected) shots hurt it.
    public const float FlyBossSpeed = 2f;        // cells/s
    public const float FlyBossBob = 0.2f;        // hover bob amplitude
    public const float BombSpeed = 6f;           // cells/s straight down
    public const float BombVolley1Time = 0.45f;  // bombs at -2, 0, +2 cells
    public const float BombVolley2Time = 1.25f;  // bombs at -1, +1 cells
    public const float BombSpreadCells = 2f;
    public const float FlyBossCamCenter = 5f;     // camera frame centre above the player's feet while a flying boss is up
    public const float FlyBossCamHalfHeight = 6.5f;
    public const float ShootCooldown = 0.55f;

    public const int MaxHp = 10;
    public const int DebugMaxStage = 40; // start-screen debug stage picker upper bound
    public const bool ShowTestStagePicker = true; // TEMPORARY test feature: stage picker on the start screen in all builds. Set false for release.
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
