using System.Collections.Generic;
using UnityEngine;

// Phase 2 of the HTML port: spawnWave, enemies, boss AI, enemy bolts / boss missiles, spawnExplosion particles,
// exit door (opens on the top tier once every enemy is dead) and advanceToNextStage. Steps 3, 3.5, 5, 6, 7 of updateGame.
// Player-shot vs enemy/boss hits live in ProjectileHits (called from PlayerProjectile, step 4).
public partial class StageController : MonoBehaviour
{
    public static StageController Instance { get; private set; }

    // Read-only state for the HUD (phase 3). Changed fires wherever the HTML calls updateHUD().
    public event System.Action Changed;
    public bool IsBossStage => GameManager.GetStageInfo(CurrentStage).isBoss;
    public string StageLabel { get { var i = GameManager.GetStageInfo(CurrentStage); return i.isBoss ? i.label + " BOSS" : i.label; } }
    public int EnemiesRemaining => boss != null ? 1 : enemies.Count;
    public bool ExitOpen { get; private set; }
    public bool BossActive => boss != null;
    public int BossHp => boss != null ? boss.hp : 0;
    public int BossMaxHp => boss != null ? boss.maxHp : 0;
    public string BannerText => ExitOpen ? "출구가 열렸습니다! 맨 위 층의 출구로 들어가세요" : null;

    readonly List<Enemy> enemies = new List<Enemy>();
    readonly List<Shot> shots = new List<Shot>();
    readonly List<Particle> particles = new List<Particle>();
    Boss boss;
    float bossClearTimer;

    Transform entityRoot, fxRoot, stageRoot, exitDoor;
    Material doorPortal, boltMat, missileMat, tipMat, warnMat, beamMat;
    float exitTheta, exitY;

    static int CurrentStage => GameManager.Instance != null ? GameManager.Instance.Stage : 1;

    void Awake()
    {
        Instance = this;
        entityRoot = new GameObject("Entities").transform;
        fxRoot = new GameObject("Particles").transform;
        stageRoot = new GameObject("Exit").transform;
        boltMat = Build.Unlit(GameConstants.Hex(0xe879f9));
        missileMat = Build.Unlit(GameConstants.Hex(0xf43f5e));
        tipMat = Build.Unlit(GameConstants.Hex(0xfef08a));
        warnMat = Build.UnlitTransparent(GameConstants.Hex(0xef4444, 0.6f));
        beamMat = Build.Unlit(GameConstants.Hex(0xff3b3b));
    }

    void Start()
    {
        if (World.Instance.Platforms.Count == 0) World.Instance.BuildPlatforms(CurrentStage);
        BuildExit();
        SpawnWave(CurrentStage);
    }

    // ---------- Stage building ----------

    // Exit door on the middle whole cell of the first top-tier platform; hidden until every enemy is dead. None on boss stages.
    void BuildExit()
    {
        foreach (Transform c in stageRoot) Destroy(c.gameObject);
        exitDoor = null;
        doorPortal = null;
        ExitOpen = false;
        if (IsBossStage) return;

        var plat = World.Instance.TopTierPlatforms[0];
        exitTheta = CylMath.CellToTheta(plat.startCell + plat.lengthCells / 2);
        exitY = plat.y;
        exitDoor = new GameObject("ExitDoor").transform;
        exitDoor.SetParent(stageRoot, false);
        exitDoor.SetPositionAndRotation(CylMath.CylToWorld(exitTheta, exitY, CylMath.PlayRadius - 0.15f), Quaternion.LookRotation(CylMath.Outward(exitTheta)));
        var frame = Build.Lit(GameConstants.Hex(0x0f172a), 0.3f, 0.7f);
        var trim = Build.Unlit(GameConstants.Hex(0x10b981));
        doorPortal = Build.UnlitTransparent(GameConstants.Hex(0x34d399, 0.65f));
        Build.Prim(PrimitiveType.Cube, exitDoor, new Vector3(-0.62f, 1.0f, 0), new Vector3(0.18f, 2.0f, 0.36f), frame, "PostL");
        Build.Prim(PrimitiveType.Cube, exitDoor, new Vector3(0.62f, 1.0f, 0), new Vector3(0.18f, 2.0f, 0.36f), frame, "PostR");
        Build.Prim(PrimitiveType.Cube, exitDoor, new Vector3(0, 2.05f, 0), new Vector3(1.42f, 0.22f, 0.4f), trim, "Arch");
        Build.Prim(PrimitiveType.Cube, exitDoor, new Vector3(0, 0.98f, 0), new Vector3(1.06f, 1.9f, 0.02f), doorPortal, "Portal");
        exitDoor.gameObject.SetActive(false);
    }

    void SpawnWave(int wave)
    {
        foreach (var e in enemies) Destroy(e.t.gameObject);
        enemies.Clear();
        if (boss != null) { Destroy(boss.t.gameObject); boss = null; }
        bossClearTimer = 0f;

        var info = GameManager.GetStageInfo(wave);
        if (info.isBoss)
        {
            int maxHp = GameConstants.BossBaseHp + (info.world - 1) * GameConstants.BossHpPerWorld;
            boss = new Boss { theta = Mathf.PI, hp = maxHp, maxHp = maxHp, speed = CylMath.Rad(GameConstants.BossSpeed + (info.world - 1) * GameConstants.BossSpeedPerWorld), stateTimer = GameConstants.BossFirstAttackDelay, jumpTimer = GameConstants.BossFirstJumpDelay };
            BuildBossMesh(boss);
            Changed?.Invoke();
            return;
        }

        var plats = World.Instance.Platforms;
        var player = PlayerController.Instance;
        int count = GameConstants.EnemyBaseCount + wave * GameConstants.EnemiesPerStage;
        int shooterTarget = Mathf.Max(1, Mathf.FloorToInt(count * GameConstants.ShooterRatio + 0.5f)); // Math.round
        for (int i = 0; i < count; i++)
        {
            var p = plats[1 + (i % (plats.Count - 1))]; // index 0 is the ground ring
            float arcLen = p.isFullRing ? Mathf.PI * 2f : CylMath.WrapAngle(p.thetaEnd - p.thetaStart);
            float theta = CylMath.WrapAngle(p.thetaStart + arcLen * (0.25f + 0.5f * ((i * 0.618f) % 1f)));
            if (Mathf.Abs(CylMath.AngleDiff(theta, player.Theta)) < CylMath.Arc(GameConstants.SpawnSafeArc) && Mathf.Abs(p.y - player.Y) < GameConstants.SpawnSafeY)
                theta = CylMath.WrapAngle(theta + Mathf.PI);

            bool shooter = i < shooterTarget;
            bool drone = i == count - 1 && !shooter; // one laser drone per normal stage, replacing the last walker; hovers at its spawn tier
            var e = new Enemy
            {
                shooter = shooter, drone = drone, theta = theta, y = p.y, dir = i % 2 == 0 ? 1 : -1,
                speed = CylMath.Rad(GameConstants.WalkerSpeed * (GameConstants.WalkerSpeedBaseMult + Mathf.Min(GameConstants.WalkerSpeedStageMax, wave * GameConstants.WalkerSpeedPerStage)) * (shooter ? GameConstants.ShooterSpeedMult : 1f)),
                hp = drone ? GameConstants.LaserDroneHp : shooter ? GameConstants.ShooterHp : GameConstants.WalkerHp, plat = p,
                shootTimer = GameConstants.ShooterFirstShotMin + Random.value * GameConstants.ShooterFirstShotRand, walkPhase = Random.value * 6f,
            };
            if (drone) { e.speed = CylMath.Rad(GameConstants.LaserDroneSpeed); BuildLaserDroneMesh(e); }
            else BuildEnemyMesh(e);
            enemies.Add(e);
        }
        Changed?.Invoke();
    }

    // ---------- Player shot hits (piercing; each shot hits each enemy/boss once) ----------

    public void ProjectileHits(PlayerProjectile pr)
    {
        bool hitAny = false;
        for (int j = enemies.Count - 1; j >= 0; j--)
        {
            var e = enemies[j];
            if (pr.HitTargets.Contains(e)) continue;
            if (Mathf.Abs(CylMath.AngleDiff(pr.Theta, e.theta)) < CylMath.Arc(GameConstants.EnemyHitArc) && Mathf.Abs(pr.Y - (e.y + GameConstants.EnemyHitCenterY)) < GameConstants.ProjRadius + GameConstants.EnemyHitHalfY)
            {
                pr.HitTargets.Add(e);
                e.hp -= 1;
                SoundFX.EnemyHit();
                SpawnExplosion(pr.Theta, pr.Y, 0xf43f5e, 16);
                if (e.hp <= 0)
                {
                    Destroy(e.t.gameObject);
                    enemies.RemoveAt(j);
                    AddScore(e.drone ? GameConstants.ScoreLaserDrone : e.shooter ? GameConstants.ScoreShooter : GameConstants.ScoreWalker); // a laser beam is parented to the drone and dies with it
                }
                hitAny = true;
            }
        }

        if (boss != null && !pr.HitTargets.Contains(boss)
            && Mathf.Abs(CylMath.AngleDiff(pr.Theta, boss.theta)) < CylMath.Arc(GameConstants.BossHitArc) && pr.Y >= boss.y - GameConstants.BossHitBottom && pr.Y <= boss.y + GameConstants.BossHitTop)
        {
            pr.HitTargets.Add(boss);
            boss.hp -= 1;
            SoundFX.EnemyHit();
            SpawnExplosion(pr.Theta, pr.Y, 0xf43f5e, 18);
            hitAny = true;
            if (boss.hp <= 0)
            {
                SpawnExplosion(boss.theta, boss.y + 1.5f, 0xfbbf24, 28);
                SpawnExplosion(boss.theta, boss.y + 3.5f, 0xf43f5e, 28);
                Destroy(boss.t.gameObject);
                boss = null;
                AddScore(GameConstants.ScoreBoss);
                SoundFX.WaveClear();
                bossClearTimer = GameConstants.BossClearDelay;
            }
        }

        if (hitAny) Changed?.Invoke();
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

        // 3. Enemies
        for (int i = enemies.Count - 1; i >= 0; i--)
        {
            var e = enemies[i];
            if (e.drone) { UpdateLaserDrone(e, player, dt); continue; }
            UpdateWalker(e, player, world, dt);
        }

        // 3.5 Boss
        if (boss != null) UpdateBoss(boss, player, world, dt);

        // 5. Enemy bolts & boss missiles
        UpdateShots(player, dt);

        // 6. Particles
        UpdateParticles(dt);

        // 7. Boss clear timer, exit door
        if (bossClearTimer > 0f)
        {
            bossClearTimer -= dt;
            if (bossClearTimer <= 0f) { AdvanceToNextStage(); return; }
        }

        if (exitDoor != null)
        {
            if (!ExitOpen && enemies.Count == 0)
            {
                ExitOpen = true;
                exitDoor.gameObject.SetActive(true);
                SoundFX.ExitOpened();
                SpawnExplosion(exitTheta, exitY + 1.0f, 0x10b981, 20);
                Changed?.Invoke();
            }
            if (ExitOpen)
            {
                doorPortal.color = GameConstants.Hex(0x34d399, 0.65f + 0.3f * Mathf.Sin(Time.time * 6f));
                if (Mathf.Abs(CylMath.AngleDiff(player.Theta, exitTheta)) < CylMath.Arc(GameConstants.ExitEnterArc) && Mathf.Abs(player.Y - exitY) < GameConstants.ExitEnterY) { AdvanceToNextStage(); return; }
            }
        }
    }

    // ---------- advanceToNextStage ----------

    public void AdvanceToNextStage()
    {
        var gm = GameManager.Instance;
        var player = PlayerController.Instance;
        gm.Stage += 1;
        gm.Score += GameConstants.ScoreStageClear;
        if (player.Hp < GameConstants.MaxHp) player.Heal(GameConstants.StageClearHeal);
        SoundFX.WaveClear();
        if (exitDoor != null) SpawnExplosion(exitTheta, exitY + 1.0f, 0x10b981, 22);

        foreach (var pr in PlayerProjectile.All) { pr.enabled = false; Destroy(pr.gameObject); }
        foreach (var s in shots) Destroy(s.t.gameObject);
        shots.Clear();

        player.ResetPosition(0.5f);
        World.Instance.BuildPlatforms(gm.Stage);
        BuildExit();
        SpawnWave(gm.Stage);
        Changed?.Invoke();
    }
}
