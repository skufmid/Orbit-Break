using System.Collections.Generic;
using UnityEngine;

// Phase 2 of the HTML port: spawnWave, enemies, boss AI, enemy bolts / boss missiles, spawnExplosion particles,
// exit door (opens on the top tier once every enemy is dead) and advanceToNextStage. Steps 3, 3.5, 5, 6, 7 of updateGame.
// Player-shot vs enemy/boss hits live in ProjectileHits (called from PlayerProjectile, step 4).
public class StageController : MonoBehaviour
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

    class Enemy
    {
        public bool shooter, drone; public float theta, y, vy, speed, shootTimer, walkPhase; public int dir, hp; public Platform plat; public Transform t, legL, legR;
        // laser drone: state 0 = move/ready, 1 = warning line, 2 = beam active; direction and origin locked at warning start
        public int laserState, laserDir; public bool laserVertical; public float laserTimer, laserCooldown, laserTheta, laserY; public Transform beam, hull;
    }
    class Boss { public float theta, y, vy, speed, stateTimer, jumpTimer, attackElapsed, walkPhase; public bool onGround = true, attacking; public int dir = -1, hp, maxHp, attackFired, firstFloor = 1; public Transform t, legL, legR; public Material core; }
    class Shot { public float theta, y, speed, life; public int dir; public bool missile; public Transform t; }
    class Particle { public Transform t; public Material mat; public Vector3 v; public float life; }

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

    // createEnemyMesh. Three local (x=facing, y, z=outward) -> Unity local (z, y, x), as in PlayerController.
    void BuildEnemyMesh(Enemy e)
    {
        e.t = new GameObject(e.shooter ? "Shooter" : "Walker").transform;
        e.t.SetParent(entityRoot, false);
        var body = Build.Lit(GameConstants.Hex(e.shooter ? 0xc026d3 : 0xf43f5e), 0.35f, 0.5f);
        var eye = Build.Unlit(GameConstants.Hex(0xfef08a));
        var dark = Build.Lit(GameConstants.Hex(0x1e293b));
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.65f, 0), new Vector3(0.5f, 0.75f, 0.62f), body, "Body");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 1.18f, 0), new Vector3(0.46f, 0.4f, 0.5f), body, "Head");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 1.18f, 0.18f), new Vector3(0.36f, 0.14f, 0.26f), eye, "Eye");
        e.legL = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0.12f, 0.16f, -0.12f), new Vector3(0.22f, 0.32f, 0.22f), dark, "LegL").transform;
        e.legR = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(-0.12f, 0.16f, 0.12f), new Vector3(0.22f, 0.32f, 0.22f), dark, "LegR").transform;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    // Orange drone: hull centred at LaserEmitY above its tier (bobs), red front lens, emitters top and bottom,
    // two rotors front/back (legL/legR spin). e.y stays the tier height so hit boxes and tier checks are unchanged.
    void BuildLaserDroneMesh(Enemy e)
    {
        e.t = new GameObject("LaserDrone").transform;
        e.t.SetParent(entityRoot, false);
        e.hull = new GameObject("Hull").transform;
        e.hull.SetParent(e.t, false);
        e.hull.localPosition = Vector3.up * GameConstants.LaserEmitY;
        var body = Build.Lit(GameConstants.Hex(0xea580c), 0.35f, 0.55f);
        var dark = Build.Lit(GameConstants.Hex(0x1e293b));
        var lens = Build.Unlit(GameConstants.Hex(0xef4444));
        Build.Prim(PrimitiveType.Cube, e.hull, Vector3.zero, new Vector3(0.7f, 0.34f, 0.75f), body, "Body");
        Build.Prim(PrimitiveType.Sphere, e.hull, new Vector3(0, 0, 0.4f), new Vector3(0.28f, 0.22f, 0.14f), lens, "Lens");
        Build.Prim(PrimitiveType.Sphere, e.hull, new Vector3(0, 0.2f, 0), Vector3.one * 0.18f, lens, "EmitterTop");
        Build.Prim(PrimitiveType.Sphere, e.hull, new Vector3(0, -0.2f, 0), Vector3.one * 0.18f, lens, "EmitterBottom");
        Build.Prim(PrimitiveType.Cube, e.hull, new Vector3(0, 0.2f, 0), new Vector3(0.08f, 0.06f, 1.3f), dark, "Arm");
        foreach (float z in new[] { -0.62f, 0.62f })
            Build.Prim(PrimitiveType.Cylinder, e.hull, new Vector3(0, 0.25f, z), new Vector3(0.08f, 0.05f, 0.08f), dark, "RotorHub");
        e.legL = Build.Prim(PrimitiveType.Cube, e.hull, new Vector3(0, 0.29f, -0.62f), new Vector3(0.6f, 0.02f, 0.08f), dark, "RotorL").transform;
        e.legR = Build.Prim(PrimitiveType.Cube, e.hull, new Vector3(0, 0.29f, 0.62f), new Vector3(0.6f, 0.02f, 0.08f), dark, "RotorR").transform;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    // createBossMesh. Boss always uses rotation.y = theta (no flip) -> Facing(theta, +1); same axis mapping.
    void BuildBossMesh(Boss b)
    {
        b.t = new GameObject("Boss").transform;
        b.t.SetParent(entityRoot, false);
        var armor = Build.Lit(GameConstants.Hex(0x9f1239), 0.3f, 0.65f);
        var dark = Build.Lit(GameConstants.Hex(0x0f172a), 0.45f, 0.7f);
        var pod = Build.Lit(GameConstants.Hex(0xf43f5e), 0.35f, 0.6f);
        b.core = Build.Unlit(GameConstants.Hex(0xfef08a));
        b.legL = Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 0.5f, -0.42f), new Vector3(0.52f, 1.0f, 0.46f), dark, "LegL").transform;
        b.legR = Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 0.5f, 0.42f), new Vector3(0.52f, 1.0f, 0.46f), dark, "LegR").transform;
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.8f, 0), new Vector3(0.95f, 1.6f, 1.45f), armor, "LowerBody");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f, -0.92f), new Vector3(0.5f, 0.45f, 0.42f), pod, "Pod1L");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f, 0.92f), new Vector3(0.5f, 0.45f, 0.42f), pod, "Pod1R");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 3.45f, 0), new Vector3(1.0f, 1.7f, 1.65f), dark, "UpperBody");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f + GameConstants.TierSpacing, -1.02f), new Vector3(0.52f, 0.48f, 0.46f), pod, "Pod2L");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f + GameConstants.TierSpacing, 1.02f), new Vector3(0.52f, 0.48f, 0.46f), pod, "Pod2R");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 4.64f, 0), new Vector3(0.85f, 0.72f, 1.0f), armor, "Head");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 4.66f, 0), new Vector3(0.88f, 0.22f, 0.75f), b.core, "Visor");
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
    }

    // ---------- Shots & particles ----------

    void FireEnemyBolt(Enemy e)
    {
        int dir = CylMath.AngleDiff(PlayerController.Instance.Theta, e.theta) >= 0f ? 1 : -1;
        var t = Build.Prim(PrimitiveType.Sphere, entityRoot, Vector3.zero, Vector3.one * 0.36f, boltMat, "EnemyBolt").transform;
        AddShot(new Shot { theta = CylMath.WrapAngle(e.theta + dir * CylMath.Arc(0.15f)), y = e.y + 0.85f, dir = dir, speed = CylMath.Rad(GameConstants.EnemyProjSpeed), life = GameConstants.EnemyBoltLife, t = t });
    }

    void FireBossMissile(float theta, float y, int dir)
    {
        var t = new GameObject("BossMissile").transform;
        t.SetParent(entityRoot, false);
        Build.Prim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.24f, 0.24f, 0.55f), missileMat, "Body");
        Build.Prim(PrimitiveType.Cube, t, new Vector3(0, 0, 0.32f), new Vector3(0.18f, 0.18f, 0.2f), tipMat, "Tip");
        AddShot(new Shot { theta = CylMath.WrapAngle(theta + dir * CylMath.Arc(0.22f)), y = y, dir = dir, speed = CylMath.Rad(GameConstants.EnemyProjSpeed), life = GameConstants.BossMissileLife, missile = true, t = t });
    }

    void AddShot(Shot s)
    {
        s.t.SetPositionAndRotation(CylMath.CylToWorld(s.theta, s.y), CylMath.Facing(s.theta, s.dir));
        shots.Add(s);
    }

    public static void SpawnExplosion(float theta, float y, int colorHex = 0xf59e0b, int count = 14)
    {
        var sc = Instance;
        if (sc == null) return;
        var origin = CylMath.CylToWorld(theta, y);
        for (int i = 0; i < count; i++)
        {
            var mat = Build.UnlitTransparent(GameConstants.Hex(colorHex));
            var t = Build.Prim(PrimitiveType.Cube, sc.fxRoot, origin, Vector3.one * 0.16f, mat, "Particle").transform;
            sc.particles.Add(new Particle
            {
                t = t, mat = mat, life = 0.45f + Random.value * 0.25f,
                v = new Vector3((Random.value - 0.5f) * 9f, (Random.value - 0.2f) * 9f, (Random.value - 0.5f) * 9f),
            });
        }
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
            float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
            if (e.plat != null && !e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) e.dir *= -1;
            else e.theta = next;

            world.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, false, out _);
            e.walkPhase += dt * 10f;
            e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
            float swing = Mathf.Sin(e.walkPhase) * 0.45f * Mathf.Rad2Deg;
            e.legL.localRotation = Quaternion.Euler(swing, 0, 0);
            e.legR.localRotation = Quaternion.Euler(-swing, 0, 0);

            if (e.shooter)
            {
                e.shootTimer -= dt;
                if (e.shootTimer <= 0f)
                {
                    e.shootTimer = GameConstants.ShooterFireInterval + Random.value * GameConstants.ShooterFireRand;
                    if (Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(GameConstants.ShooterFireRangeArc) && Mathf.Abs(player.Y - e.y) < GameConstants.ShooterFireRangeY) FireEnemyBolt(e);
                }
            }

            if (TouchesPlayer(e.theta, e.y, player))
                player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
        }

        // 3.5 Boss
        if (boss != null) UpdateBoss(boss, player, world, dt);

        // 5. Enemy bolts & boss missiles
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            s.theta = CylMath.WrapAngle(s.theta + s.dir * s.speed * dt);
            s.life -= dt;
            if (s.life <= 0f) { Destroy(s.t.gameObject); shots.RemoveAt(i); continue; }
            s.t.position = CylMath.CylToWorld(s.theta, s.y);
            if (s.missile) s.t.rotation = CylMath.Facing(s.theta, s.dir);
            if (Mathf.Abs(CylMath.AngleDiff(s.theta, player.Theta)) < CylMath.Arc(GameConstants.EnemyShotHitArc) && Mathf.Abs(s.y - (player.Y + 0.65f)) < GameConstants.EnemyShotHitHalfY)
            {
                Destroy(s.t.gameObject);
                shots.RemoveAt(i);
                player.Damage("적의 에너지탄에 피격되었습니다.");
            }
        }

        // 6. Particles
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            var pt = particles[i];
            pt.life -= dt;
            if (pt.life <= 0f) { Destroy(pt.t.gameObject); Destroy(pt.mat); particles.RemoveAt(i); continue; }
            pt.t.position += pt.v * dt;
            pt.v.y -= 14f * dt;
            var c = pt.mat.color; c.a = pt.life / 0.7f; pt.mat.color = c;
        }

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

    // Laser drone: flies the shortest way round the ring at a fixed hover height (no gravity, gaps don't matter).
    // Same tier -> approach to (range - 2) cells and fire a horizontal beam of `range` cells;
    // other tier -> follow horizontally and fire up/down when on the player's column and within range.
    void UpdateLaserDrone(Enemy e, PlayerController player, float dt)
    {
        const float R = GameConstants.LaserRange;
        float dx = CylMath.AngleDiff(player.Theta, e.theta) * CylMath.PlayRadius; // cells, + = player to the right
        float dy = player.Y - e.y;
        bool sameTier = Mathf.Abs(dy) < GameConstants.TierSpacing * 0.5f;

        if (e.laserState == 0)
        {
            if (e.laserCooldown > 0f) e.laserCooldown -= dt;
            e.dir = dx >= 0f ? 1 : -1;
            float stopAt = sameTier ? R - 2f : 0f;
            if (Mathf.Abs(dx) > stopAt)
                e.theta = CylMath.WrapAngle(e.theta + e.dir * Mathf.Min(e.speed * dt, CylMath.Rad(Mathf.Abs(dx) - stopAt)));
            dx = CylMath.AngleDiff(player.Theta, e.theta) * CylMath.PlayRadius;
            bool inRange = sameTier
                ? Mathf.Abs(dx) <= R - 2f + 0.05f
                : Mathf.Abs(dx) <= GameConstants.LaserAlignCells && Mathf.Abs(dy) <= R;
            if (inRange && e.laserCooldown <= 0f)
            {
                e.laserState = 1;
                e.laserTimer = GameConstants.LaserWarnTime;
                e.laserVertical = !sameTier;
                e.laserDir = sameTier ? e.dir : (dy >= 0f ? 1 : -1);
                e.laserTheta = e.theta;
                e.laserY = e.y + GameConstants.LaserEmitY;
                e.beam = BuildBeam(e, 0.06f, warnMat);
            }
        }
        else
        {
            e.laserTimer -= dt;
            if (e.laserState == 1 && e.laserTimer <= 0f)
            {
                Destroy(e.beam.gameObject);
                e.beam = BuildBeam(e, GameConstants.LaserThickness, beamMat);
                e.laserState = 2;
                e.laserTimer = GameConstants.LaserActiveTime;
                SoundFX.Shoot();
            }
            else if (e.laserState == 2)
            {
                if (LaserHitsPlayer(e, player)) player.Damage("레이저 드론의 레이저에 피격되었습니다.");
                if (e.laserTimer <= 0f)
                {
                    Destroy(e.beam.gameObject);
                    e.beam = null;
                    e.laserState = 0;
                    e.laserCooldown = GameConstants.LaserCooldown;
                }
            }
        }

        e.walkPhase += dt;
        e.hull.localPosition = Vector3.up * (GameConstants.LaserEmitY + Mathf.Sin(e.walkPhase * 4f) * 0.06f);
        e.legL.Rotate(0f, 1440f * dt, 0f, Space.Self);
        e.legR.Rotate(0f, -1440f * dt, 0f, Space.Self);
        // Holds position while attacking (the beam is parented to it).
        if (e.laserState == 0) e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
    }

    static bool TouchesPlayer(float theta, float y, PlayerController p) =>
        Mathf.Abs(CylMath.AngleDiff(p.Theta, theta)) < CylMath.Arc(GameConstants.EnemyContactArc) && Mathf.Abs(p.Y - y) < GameConstants.EnemyContactY;

    // Warning line or beam along the locked path: vertical = one bar (passes through platforms), horizontal = arc segments.
    Transform BuildBeam(Enemy e, float thick, Material mat)
    {
        const float R = GameConstants.LaserRange;
        var root = new GameObject("Laser").transform;
        if (e.laserVertical)
        {
            var c = Build.Prim(PrimitiveType.Cube, root, Vector3.zero, new Vector3(thick, R, thick), mat).transform;
            c.SetPositionAndRotation(CylMath.CylToWorld(e.laserTheta, e.laserY + e.laserDir * R * 0.5f), CylMath.Facing(e.laserTheta, 1));
        }
        else
        {
            const int N = 10;
            for (int i = 0; i < N; i++)
            {
                float th = e.laserTheta + e.laserDir * CylMath.Rad(R * (i + 0.5f) / N);
                var c = Build.Prim(PrimitiveType.Cube, root, Vector3.zero, new Vector3(thick, thick, R / N * 1.02f), mat).transform;
                c.SetPositionAndRotation(CylMath.CylToWorld(th, e.laserY), CylMath.Facing(th, 1));
            }
        }
        root.SetParent(e.t, true);
        return root;
    }

    static bool LaserHitsPlayer(Enemy e, PlayerController p)
    {
        const float R = GameConstants.LaserRange;
        float half = GameConstants.LaserThickness * 0.5f;
        float bodyLo = p.Y, bodyHi = p.Y + GameConstants.PlayerHeight;
        float playerHalf = CylMath.Arc(GameConstants.PlayerHalfAng);
        if (e.laserVertical)
        {
            float lo = Mathf.Min(e.laserY, e.laserY + e.laserDir * R), hi = Mathf.Max(e.laserY, e.laserY + e.laserDir * R);
            return Mathf.Abs(CylMath.AngleDiff(p.Theta, e.laserTheta)) < CylMath.Rad(half) + playerHalf && bodyHi >= lo && bodyLo <= hi;
        }
        float along = CylMath.AngleDiff(p.Theta, e.laserTheta) * e.laserDir;
        return along >= -playerHalf && along <= CylMath.Rad(R) + playerHalf && bodyHi >= e.laserY - half && bodyLo <= e.laserY + half;
    }

    void UpdateBoss(Boss b, PlayerController player, World world, float dt)
    {
        if (!b.attacking)
        {
            b.dir = CylMath.AngleDiff(player.Theta, b.theta) >= 0f ? 1 : -1;
            b.theta = CylMath.WrapAngle(b.theta + b.dir * b.speed * dt);
            b.walkPhase += dt * 8f;

            b.jumpTimer -= dt;
            if (b.jumpTimer <= 0f && b.onGround)
            {
                b.vy = GameConstants.BossJumpVel;
                b.onGround = false;
                b.jumpTimer = GameConstants.BossJumpInterval + Random.value * GameConstants.BossJumpRand;
                SoundFX.Jump();
            }

            b.stateTimer -= dt;
            if (b.stateTimer <= 0f)
            {
                b.attacking = true;
                b.attackElapsed = 0f;
                b.attackFired = 0;
                b.firstFloor = Random.value < 0.5f ? 1 : 2;
            }
        }
        else
        {
            // Stopped: fire one random floor both ways, wait 1.2s, then the other floor.
            b.walkPhase = 0f;
            b.attackElapsed += dt;
            // Upper missile flies one tier above the lower one (HTML 3.55 = 1.15 + its 2.4 gap, now TierSpacing).
            float upper = GameConstants.BossMissileLowY + GameConstants.TierSpacing;
            float y1 = b.y + (b.firstFloor == 1 ? GameConstants.BossMissileLowY : upper);
            float y2 = b.y + (b.firstFloor == 1 ? upper : GameConstants.BossMissileLowY);
            if (b.attackFired == 0 && b.attackElapsed >= GameConstants.BossVolley1Time)
            {
                b.attackFired = 1;
                FireBossMissile(b.theta, y1, -1);
                FireBossMissile(b.theta, y1, 1);
                SoundFX.Shoot();
            }
            else if (b.attackFired == 1 && b.attackElapsed >= GameConstants.BossVolley2Time)
            {
                b.attackFired = 2;
                FireBossMissile(b.theta, y2, -1);
                FireBossMissile(b.theta, y2, 1);
                SoundFX.Shoot();
            }
            if (b.attackElapsed >= GameConstants.BossAttackEnd)
            {
                b.attacking = false;
                b.stateTimer = GameConstants.BossAttackInterval + Random.value * GameConstants.BossAttackRand;
            }
        }

        b.onGround = world.ResolveVertical(b.theta, ref b.y, ref b.vy, b.y, dt, false, out _);
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
        float swing = Mathf.Sin(b.walkPhase) * 0.4f * Mathf.Rad2Deg;
        b.legL.localRotation = Quaternion.Euler(swing, 0, 0);
        b.legR.localRotation = Quaternion.Euler(-swing, 0, 0);
        b.core.color = GameConstants.Hex(b.attacking ? 0xf43f5e : 0xfef08a);

        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) < CylMath.Arc(GameConstants.BossContactArc) && player.Y >= b.y - GameConstants.BossContactBottom && player.Y <= b.y + GameConstants.BossContactTop)
            player.Damage("보스와 충돌해 체력을 모두 소진했습니다.");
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
