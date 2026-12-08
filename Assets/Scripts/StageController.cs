using System.Collections.Generic;
using UnityEngine;

// Port of the HTML's spawnWave, enemies, boss AI, enemy bolts / boss missiles, spawnExplosion particles,
// exit door (grey until the key that appears after every enemy dies is taken; StageController.Key) and advanceToNextStage. Steps 3, 3.5, 5, 6, 7 of updateGame.
// Player-shot vs enemy/boss hits live in ProjectileHits (called from PlayerProjectile, step 4).
public partial class StageController : MonoBehaviour
{
    public static StageController Instance { get; private set; }

    // Read-only state for the HUD.
    public bool IsBossStage => GameManager.GetStageInfo(CurrentStage).isBoss;
    public string StageLabel { get { var i = GameManager.GetStageInfo(CurrentStage); return i.isBoss ? i.label + " BOSS" : i.label; } }
    public int EnemiesRemaining => boss != null ? 1 : enemies.Count;
    public bool ExitOpen { get; private set; }
    // Where the stage-start camera intro looks: the exit door, else the boss (boss stages), else nowhere.
    public bool IntroTarget(out float theta, out float y)
    {
        if (exitDoor != null) { theta = exitTheta; y = exitY; return true; }
        var b = boss != null ? (boss.theta, boss.y) : king != null ? (king.theta, king.y) : (0f, -1f);
        (theta, y) = b;
        return y >= 0f;
    }
    public bool BossActive => boss != null || king != null;
    public bool FlyingBossActive => boss != null && boss.flying;
    public bool GroundBossActive => boss != null && !boss.flying;
    public int BossHp => boss != null ? boss.hp : king != null ? king.hp : 0;
    public int BossMaxHp => boss != null ? boss.maxHp : king != null ? kingMaxHp : 0;
    public string BannerText => heartTimer > 0f ? Loc.T("The heart broke — restarting the stage") : lockedMsgTimer > 0f ? Loc.T("Defeat all enemies and get the key.") : ExitOpen ? Loc.T("The door is open! Head to the exit.")
        : KeyState == KeyStage.Appeared ? Loc.T("Key appeared! Grab it to open the door.") : null;
    // The aim cursor (GameCursor): is an enemy or the boss drawn under this screen point? Each one counts as a circle
    // around its body's middle, as big as it is drawn (its height on screen x 0.6), at least 18 px. Only the side of
    // the tower facing the camera counts (an enemy behind the tower is hidden).
    public bool EnemyAtScreen(Camera cam, Vector2 screen)
    {
        bool Near(Transform t, float theta, float height)
        {
            if (t == null) return false;
            if (Vector3.Dot(CylMath.Outward(theta), cam.transform.position - t.position) <= 0f) return false; // behind the tower
            var feet = cam.WorldToScreenPoint(t.position);
            var mid = cam.WorldToScreenPoint(t.position + Vector3.up * height * 0.5f);
            var top = cam.WorldToScreenPoint(t.position + Vector3.up * height);
            if (mid.z <= 0f) return false;
            float r = Mathf.Max(18f, Vector2.Distance(feet, top) * 0.6f);
            return ((Vector2)mid - screen).sqrMagnitude < r * r;
        }
        foreach (var e in enemies) if (Near(e.t, e.theta, 1.2f)) return true;
        if (king != null && Near(king.t, king.theta, 1.6f)) return true;
        if (boss != null && Near(boss.t, boss.theta, 2.4f)) return true;
        return false;
    }

    // the HUD notice for the same moments (GameUI draws Locked / ExitOpen / KeyAppeared as the notice card, Heart as a banner)
    public enum Notice { None, Heart, Locked, ExitOpen, KeyAppeared }
    public Notice CurrentNotice => heartTimer > 0f ? Notice.Heart : lockedMsgTimer > 0f ? Notice.Locked
        : ExitOpen ? (doorWalk || teleportTimer > 0f ? Notice.None : Notice.ExitOpen) // the player reached the door: done
        : KeyState == KeyStage.Appeared ? Notice.KeyAppeared : Notice.None;
    float heartTimer;               // > 0: a heart broke, the stage restarts when it runs out
    float lockedMsgTimer;           // > 0: "locked door" banner showing (set when the player walks up to the locked door)
    bool atLockedDoor;              // player stood at the locked door last frame (the banner shows once per arrival)
    int stageStartScore; // restored by a heart restart

    readonly List<Enemy> enemies = new List<Enemy>();
    readonly List<Shot> shots = new List<Shot>();
    readonly List<Particle> particles = new List<Particle>();
    Boss boss;
    float bossClearTimer;

    Transform entityRoot, fxRoot, stageRoot, exitDoor;
    Material doorPortal, warnMat, beamMat;
    Color doorPortalColor;
    float exitTheta, exitY;

    static int CurrentStage => GameManager.Instance != null ? GameManager.Instance.Stage : 1;

    void Awake()
    {
        Instance = this;
        entityRoot = new GameObject("Entities").transform;
        fxRoot = new GameObject("Particles").transform;
        OrbitFXKit.OrbitFX.Root = new GameObject("OrbitFXRoot").transform; // every OrbitFX effect; cleared by RebuildStage
        stageRoot = new GameObject("Exit").transform;
        warnMat = Build.UnlitTransparent(GameConstants.Hex(0xef4444, 0.6f));
        beamMat = Build.Unlit(GameConstants.Hex(0xff3b3b));
    }

    void Start()
    {
        if (World.Instance.Platforms.Count == 0) World.Instance.BuildPlatforms(CurrentStage);
        if (LevelData.Load(CurrentStage) != null) PlacePlayerAtStart();
        BuildExit();
        SpawnWave(CurrentStage);
        RememberStageStart();
    }

    void RememberStageStart()
    {
        heartTimer = 0f;
        stageStartScore = GameManager.Instance != null ? GameManager.Instance.Score : 0;
    }

    // A heart was hit by the player's shot: shatter it, cost the player 1 HP (0 = game over), freeze the stage behind a banner,
    // then restart it (HeartRestartUpdate).
    public void BreakHeart(Heart h)
    {
        if (heartTimer > 0f) return;
        SpawnExplosion(h.theta, h.y, 0xec4899, 26);
        SoundFX.WaveClear();
        Destroy(h.t.gameObject);
        h.t = null;
        heartTimer = GameTuning.I.HeartRestartDelay;
        foreach (var pr in PlayerProjectile.All) { pr.enabled = false; Destroy(pr.gameObject); }
        foreach (var s in shots) Destroy(s.t.gameObject);
        shots.Clear();
        var player = PlayerController.Instance;
        player.Invuln = 0f; // the heart always costs its 1 HP, even right after another hit
        player.Damage("The heart was broken!", GameTuning.I.HeartBreakDamage);
        if (player.Hp <= 0) heartTimer = 0f; // game over instead of a restart
    }

    void HeartRestartUpdate(float dt)
    {
        // enemies, shots and contact damage are all paused while the banner is up
        heartTimer -= dt;
        if (heartTimer > 0f) return;
        GameManager.Instance.Score = stageStartScore;
        foreach (var pr in PlayerProjectile.All) { pr.enabled = false; Destroy(pr.gameObject); }
        RebuildStage();
    }

    // ---------- Stage building ----------

    // Exit door on the middle whole cell of the first top-tier platform; grey and locked until the key is taken. Boss stages
    // too (the key appears where the boss died); a boss level without an exit gets one on the ground opposite the player's start.
    void BuildExit()
    {
        foreach (Transform c in stageRoot) Destroy(c.gameObject);
        exitDoor = null;
        doorPortal = null;
        keyItem = null;
        KeyState = KeyStage.Hidden;
        lastKillSet = false;
        ExitOpen = false; doorWalk = false;
        lockedMsgTimer = 0f; atLockedDoor = false;

        var level = LevelData.Load(CurrentStage);
        if (level != null && level.exitCell < 0 && IsBossStage)
        {
            exitTheta = CylMath.WrapAngle(CylMath.CellToTheta(level.playerCell) + Mathf.PI);
            exitY = 0f;
        }
        else if (level != null)
        {
            if (level.exitCell < 0) return;
            exitTheta = CylMath.CellToTheta(level.exitCell);
            exitY = level.exitTier * GameConstants.TierSpacing;
        }
        else
        {
            var plat = World.Instance.TopTierPlatforms[0];
            exitTheta = CylMath.CellToTheta(plat.startCell + plat.lengthCells / 2);
            exitY = plat.y;
        }
        exitDoor = Build.Spawn("ExitDoor", stageRoot);
        exitDoor.SetPositionAndRotation(CylMath.CylToWorld(exitTheta, exitY, CylMath.PlayRadius - GameTuning.I.DoorInset), Quaternion.LookRotation(CylMath.Outward(exitTheta)));
        doorPortal = Build.OwnMaterial(exitDoor, "Portal");
        LockDoor();
        doorPortalColor = doorPortal.color;
    }

    void SpawnWave(int wave)
    {
        foreach (var e in enemies) { CancelBreak(e); Destroy(e.t.gameObject); }
        enemies.Clear();
        riders.Clear();
        king = null;
        KingLapWarnOff();
        if (boss != null) { Destroy(boss.t.gameObject); boss = null; }
        bossClearTimer = 0f;

        var info = GameManager.GetStageInfo(wave);
        var level = LevelData.Load(wave);
        if (level != null) { SpawnFromLevel(level, info); return; }
        if (info.isBoss)
        {
            SpawnBoss(Mathf.PI, 0f, info);
            return;
        }

        var plats = World.Instance.Platforms;
        var player = PlayerController.Instance;
        foreach (var (pi, theta, kind, dir) in FormulaEnemies(wave, plats, player.Theta, player.Y))
            SpawnBasic(kind, theta, plats[pi], dir, info.world >= 2);
        // Extra shield soldier on the first tier-3 platform (index 1 + 4 + 4; unused by the loop above in 1-1/1-2).
        if (FormulaHasShield(info))
        {
            var sp = plats[9];
            RemoveShieldSideNeighbour(sp, GameConstants.ShieldStartSide);
            SpawnShieldSoldier(sp, info.sub == 2, CylMath.CellToTheta(sp.startCell + sp.lengthCells / 2), GameConstants.ShieldStartSide, GameConstants.ShieldStartSide);
        }
        // Extra platform breaker on the second tier-1 platform, every normal stage from 1-3.
        if (wave >= GameConstants.BreakerFirstStage) SpawnBreaker(plats[2], CylMath.CellToTheta(plats[2].startCell + plats[2].lengthCells / 2), 1, FormulaBreakerTargets(plats, plats[2]));
    }

    public static bool FormulaHasShield(StageInfo info) => info.world == 1 && info.sub <= 2;

    // Formula wave of a normal stage: (platform index, theta, kind 0 walker / 1 shooter / 2 laser drone, dir).
    public static List<(int plat, float theta, int kind, int dir)> FormulaEnemies(int wave, List<Platform> plats, float playerTheta, float playerY)
    {
        var list = new List<(int, float, int, int)>();
        int count = GameConstants.EnemyBaseCount + wave * GameConstants.EnemiesPerStage;
        int shooterTarget = Mathf.Max(1, Mathf.FloorToInt(count * GameConstants.ShooterRatio + 0.5f)); // Math.round
        for (int i = 0; i < count; i++)
        {
            int pi = 1 + (i % (plats.Count - 1)); // index 0 is the ground ring
            var p = plats[pi];
            float arcLen = p.isFullRing ? Mathf.PI * 2f : CylMath.WrapAngle(p.thetaEnd - p.thetaStart);
            float theta = CylMath.WrapAngle(p.thetaStart + arcLen * (0.25f + 0.5f * ((i * 0.618f) % 1f)));
            if (Mathf.Abs(CylMath.AngleDiff(theta, playerTheta)) < CylMath.Arc(GameConstants.SpawnSafeArc) && Mathf.Abs(p.y - playerY) < GameConstants.SpawnSafeY)
                theta = CylMath.WrapAngle(theta + Mathf.PI);
            bool shooter = i < shooterTarget;
            bool drone = i == count - 1 && !shooter; // one laser drone per normal stage, replacing the last walker; hovers at its spawn tier
            list.Add((pi, theta, shooter ? 1 : drone ? 2 : 0, i % 2 == 0 ? 1 : -1));
        }
        return list;
    }

    // Walker (0), shooter (1), laser drone (2), backward shooter (3) or two-way shooter (4) standing/hovering on p.
    void SpawnBasic(int kind, float theta, Platform p, int dir, bool w2)
    {
        bool shooter = kind == 1 || kind == 3 || kind == 4, drone = kind == 2;
        var e = new Enemy
        {
            shooter = shooter, back = kind == 3, both = kind == 4, drone = drone, world2 = w2, chaser = w2 && !shooter && !drone, theta = theta, y = p.y, dir = dir,
            speed = CylMath.Rad(shooter ? (w2 ? GameTuning.I.Shooter2Speed : GameTuning.I.Shooter1Speed) : (w2 ? GameTuning.I.Walker2Speed : GameTuning.I.Walker1Speed)),
            hp = drone ? GameTuning.I.LaserDroneHp : shooter ? (w2 ? GameTuning.I.Shooter2Hp : GameTuning.I.Shooter1Hp) : (w2 ? GameTuning.I.Walker2Hp : GameTuning.I.Walker1Hp), plat = p,
            shootTimer = GameTuning.I.ShooterFirstShotMin + Random.value * GameTuning.I.ShooterFirstShotRand, walkPhase = Random.value * 6f,
        };
        if (drone) { e.speed = CylMath.Rad(GameTuning.I.LaserDroneSpeed); BuildLaserDroneMesh(e); }
        else BuildEnemyMesh(e);
        enemies.Add(e);
    }

    // y > 0 (a LevelData boss on tier >= 1): flying boss hovering at y.
    void SpawnBoss(float theta, float y, StageInfo info)
    {
        int bossHp = GameTuning.I.BossBaseHp + GameTuning.I.BossHpPerWorld * (info.world - 1);
        boss = new Boss { theta = theta, y = y, hoverY = y, flying = y > 0f, hp = bossHp, maxHp = bossHp, speed = CylMath.Rad(GameTuning.I.BossSpeed), stateTimer = GameTuning.I.BossFirstAttackDelay };
        BuildBossMesh(boss);
    }

    // LevelData asset: every enemy as placed. No platform is removed for shields (the asset already leaves it out).
    void SpawnFromLevel(LevelData level, StageInfo info)
    {
        var world = World.Instance;
        foreach (var le in level.enemies)
        {
            float theta = CylMath.CellToTheta(le.cell), y = le.tier * GameConstants.TierSpacing;
            var p = PlatformAt(world, theta, y);
            if (p == null) // a drone may hover over a gap; anything else falls to the ground
            {
                p = world.Platforms[0];
                if (le.type != LevelEnemyType.LaserDrone && le.type != LevelEnemyType.Boss) y = 0f; // a boss above tier 0 flies
            }
            int dir = le.dir >= 0 ? 1 : -1, before = enemies.Count;
            switch (le.type)
            {
                case LevelEnemyType.Boss: if (boss == null) SpawnBoss(theta, y, info); break;
                case LevelEnemyType.ShieldIdle:
                case LevelEnemyType.ShieldSmart: SpawnShieldSoldier(p, le.type == LevelEnemyType.ShieldSmart, theta, dir, le.shieldSide >= 0 ? 1 : -1); break;
                case LevelEnemyType.Breaker: SpawnBreaker(p, theta, dir, BreakerTargets(le, world)); break;
                case LevelEnemyType.Spider: SpawnSpider(p, theta, dir); break;
                case LevelEnemyType.KingSpider: if (king == null) SpawnKingSpider(p, theta, dir); break;
                case LevelEnemyType.ShieldAbsorb: SpawnShieldVariant(p, theta, dir, false); break;
                case LevelEnemyType.ShieldCharge: SpawnShieldVariant(p, theta, dir, true); break;
                default: // Walker 0, Shooter 1, LaserDrone 2, ShooterBack, ShooterBoth
                    SpawnBasic(le.type == LevelEnemyType.ShooterBack ? 3 : le.type == LevelEnemyType.ShooterBoth ? 4 : (int)le.type, theta, p, dir, info.world >= 2);
                    var b = enemies[enemies.Count - 1];
                    b.y = y;
                    if (le.type == LevelEnemyType.Walker) b.chaser = le.tierHop; // the asset decides, not the world number
                    break;
            }
            if (le.stationary && LevelEnemy.CanBeStationary(le.type)) MakeStationary(enemies[enemies.Count - 1]);
            if (enemies.Count > before && p.breakable) riders.Add((p, enemies[enemies.Count - 1])); // yellow rule: breaks once these all die
        }
    }

    // Level option: no sideways movement (speed 0 stops patrol and drone flight; chasing and the breaker's walk check the flag).
    static void MakeStationary(Enemy e)
    {
        e.stationary = true;
        e.speed = 0f;
        var anim = e.t.GetComponentInChildren<Animation>(); // walker spider: idle instead of walking on the spot
        if (anim != null && anim["Idle"] != null) anim.Play("Idle");
    }

    // ---------- Player shot hits (piercing; each shot hits each enemy/boss once) ----------

    // Returns true when a shield blocked the shot; the caller destroys it.
    public bool ProjectileHits(PlayerProjectile pr)
    {
        int dmg = GameTuning.I.PlayerShotDamage;
        for (int j = enemies.Count - 1; j >= 0; j--)
        {
            var e = enemies[j];
            if (pr.HitTargets.Contains(e)) continue;
            if (e.spider && e.state == 1) continue; // climbing to the ceiling = already dodging (it can still be hit dropping)
            if (Mathf.Abs(CylMath.AngleDiff(pr.Theta, e.theta)) < CylMath.Arc(GameTuning.I.EnemyHitArc * e.hitScale) && Mathf.Abs(pr.Y - (e.y + GameTuning.I.EnemyHitCenterY * e.hitScale)) < GameTuning.I.ProjRadius + GameTuning.I.EnemyHitHalfY * e.hitScale)
            {
                if (ShieldBlocks(e, pr))
                {
                    if (!e.charger || e.state == 0) StartShieldThrust(e, GameTuning.I.BlockPoseTime, GameTuning.I.BlockPush); // not over a charger's wind-up / charge
                    ShotHitFx(pr.Theta, pr.Y, pr.Dir, pr.VDir, GameConstants.Hex(0x93c5fd)); return true;
                }
                if (ShieldReflects(e, pr)) continue; // bounced back: the same shot flies on
                pr.HitTargets.Add(e);
                e.hp -= dmg;
                SoundFX.EnemyHit();
                ShotHitFx(pr.Theta, pr.Y, pr.Dir, pr.VDir, ShotColor);
                if (e.hp <= 0)
                {
                    CancelBreak(e);
                    EnemyDeathFx(e);
                    Destroy(e.t.gameObject);
                    enemies.RemoveAt(j);
                    lastKillTheta = e.theta; lastKillY = e.y; lastKillSet = true; // the key appears here when this was the last one
                    if (e == king) { KingSpiderDied(e); continue; }
                    AddScore(e.spider ? GameTuning.I.ScoreSpider : e.absorb ? GameTuning.I.ScoreAbsorb : e.charger ? GameTuning.I.ScoreCharge : e.breaker ? GameTuning.I.ScoreBreaker : e.shield ? GameTuning.I.ScoreShield : e.drone ? GameTuning.I.ScoreLaserDrone : e.both ? GameTuning.I.ScoreShooterBoth : e.shooter ? GameTuning.I.ScoreShooter : GameTuning.I.ScoreWalker); // a laser beam is parented to the drone and dies with it
                }
            }
        }

        if (boss != null && !pr.HitTargets.Contains(boss) && (!boss.flying || pr.VDir != 0) // a flying boss is hurt only by mirror-reflected vertical shots
            && Mathf.Abs(CylMath.AngleDiff(pr.Theta, boss.theta)) < CylMath.Arc(GameTuning.I.BossHitArc) && pr.Y >= boss.y - GameTuning.I.BossHitBottom && pr.Y <= boss.y + GameTuning.I.BossHitTop)
        {
            pr.HitTargets.Add(boss);
            boss.hp -= dmg;
            SoundFX.EnemyHit();
            ShotHitFx(pr.Theta, pr.Y, pr.Dir, pr.VDir, ShotColor);
            if (boss.hp <= 0)
            {
                lastKillTheta = boss.theta; lastKillY = boss.y; lastKillSet = true; // the key appears where it died
                BossDeathFx(boss); // destroys (or dissolves, then destroys) the body
                boss = null;
                AddScore(GameTuning.I.ScoreBoss);
                SoundFX.WaveClear();
                if (exitDoor == null) bossClearTimer = GameTuning.I.BossClearDelay; // no door: straight on as before
            }
        }
        return false;
    }

    static void AddScore(int n)
    {
        if (GameManager.Instance != null) GameManager.Instance.Score += n;
    }

    // ---------- Update (updateGame steps 3, 3.5, 5, 6, 7) ----------

    void Update()
    {
        if (!GameManager.IsPlaying) return;
        float dt = GameManager.Dt;
        var player = PlayerController.Instance;
        var world = World.Instance;
        if (heartTimer > 0f) { UpdateParticles(dt); HeartRestartUpdate(dt); return; } // stage frozen behind the restart banner
        if (teleportTimer > 0f) { UpdateParticles(dt); TeleportUpdate(dt); return; } // player dissolving into the open door

        // 3. Enemies
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            var e = enemies[i];
            if (e.plat is MovingPlatform ride && !e.airborne && Mathf.Abs(e.y - (ride.y - ride.dy)) < 0.05f) // standing on a moving platform: ride it
            {
                e.theta = CylMath.WrapAngle(e.theta + ride.dTheta); e.y += ride.dy; e.baseY += ride.dy;
            }
            if (e.drone) { UpdateLaserDrone(e, player, dt); continue; }
            if (e.kingSpider) { UpdateKingSpider(e, player, world, dt); KingFxUpdate(e); continue; }
            if (e.spider) { UpdateSpider(e, player, world, dt); continue; }
            if (e.absorb) { UpdateShieldSoldier(e, player, dt); continue; } // smart turning; the reflect thrust is in ShieldThrust
            if (e.charger) { UpdateChargeShield(e, player, world, dt); continue; }
            if (e.shield) { UpdateShieldSoldier(e, player, dt); continue; }
            if (e.breaker) { UpdateBreaker(e, player, world, dt); continue; }
            UpdateWalker(e, player, world, dt);
        }

        // 3.5 Boss
        if (boss != null) UpdateBoss(boss, player, world, dt);

        // 5. Enemy bolts & boss missiles
        UpdateShots(player, dt);

        // 6. Particles
        UpdateParticles(dt);
        UpdateSmashedPlatforms(dt);
        UpdateBreakConditions(player, dt);
        if (world.SpikeAt(player.Theta, player.Y) != null) player.Damage("Impaled by spikes.", GameTuning.I.SpikeDamage); // invuln frames as any hit

        // 7. Boss clear timer, key, exit door
        if (bossClearTimer > 0f)
        {
            bossClearTimer -= dt;
            if (bossClearTimer <= 0f) { AdvanceToNextStage(); return; }
        }

        if (exitDoor != null)
        {
            UpdateKey(player, dt);
            bool atDoor = Mathf.Abs(CylMath.AngleDiff(player.Theta, exitTheta)) < CylMath.Arc(GameTuning.I.ExitEnterArc) && Mathf.Abs(player.Y - exitY) < GameTuning.I.ExitEnterY;
            if (ExitOpen)
            {
                lockedMsgTimer = 0f;
                DoorRise(dt);
                { var c = doorPortalColor; c.a += 0.3f * Mathf.Sin(Time.time * 6f); doorPortal.color = c; }
                if (doorWalk) DoorWalkUpdate(player, dt);
                else if (player.OnGround && Mathf.Abs(CylMath.AngleDiff(player.Theta, exitTheta)) < CylMath.Arc(GameTuning.I.ExitAutoArc) && Mathf.Abs(player.Y - exitY) < GameTuning.I.ExitEnterY)
                { doorWalk = true; player.SetFrozen(true); } // walks itself in from here (DoorWalkUpdate)
            }
            else
            {
                if (atDoor && !atLockedDoor) lockedMsgTimer = GameTuning.I.LockedDoorMsgTime; // once per arrival
                if (lockedMsgTimer > 0f) lockedMsgTimer -= dt;
            }
            atLockedDoor = atDoor && !ExitOpen;
        }
    }

    // ---------- advanceToNextStage ----------

    public void AdvanceToNextStage()
    {
        var gm = GameManager.Instance;
        var player = PlayerController.Instance;
        if (gm.Stage >= GameTuning.I.FinalStage) // the last stage: the run ends here (SUCCESS screen), no next stage
        {
            gm.Score += GameTuning.I.ScoreStageClear;
            SoundFX.WaveClear();
            gm.Win();
            return;
        }
        gm.Stage += 1;
        gm.Score += GameTuning.I.ScoreStageClear;
        if (player.Hp < GameTuning.I.MaxHp) player.Heal(GameTuning.I.StageClearHeal);
        SoundFX.WaveClear();
        if (exitDoor != null) SpawnExplosion(exitTheta, exitY + 1.0f, 0x10b981, 22);

        RebuildStage();
        CameraFollow.PlayIntro();
    }

    // Debug start-screen stage picker: rebuild straight to `stage` with fresh score (HP is untouched).
    public void JumpToStage(int stage)
    {
        GameManager.Instance.Stage = stage;
        RebuildStage();
    }

    // Formula stages: theta 0, y 0.5 (as advanceToNextStage); LevelData: its player cell and tier. Needs the stage's CylMath.Cells.
    void PlacePlayerAtStart()
    {
        var level = LevelData.Load(CurrentStage);
        if (level == null) PlayerController.Instance.ResetPosition(0.5f);
        else PlayerController.Instance.ResetPosition(level.playerTier * GameConstants.TierSpacing + 0.5f, CylMath.CellToTheta(level.playerCell));
    }

    void RebuildStage()
    {
        int stage = GameManager.Instance.Stage;
        smashed.Clear(); // new Platform objects; old ones die with the rebuild
        // Previous stage's leftovers must not show during the intro (particles only update while playing).
        foreach (var pr in PlayerProjectile.All) { pr.enabled = false; Destroy(pr.gameObject); }
        foreach (var s in shots) Destroy(s.t.gameObject);
        shots.Clear();
        foreach (var pt in particles) { Destroy(pt.t.gameObject); Destroy(pt.mat); }
        particles.Clear();
        if (OrbitFXKit.OrbitFX.Root != null) foreach (Transform fx in OrbitFXKit.OrbitFX.Root) Destroy(fx.gameObject); // hit sparks, deaths, door / key / teleport / king fx...
        World.Instance.BuildPlatforms(stage);
        PlacePlayerAtStart();
        BuildExit();
        SpawnWave(stage);
        RememberStageStart();
    }
}
