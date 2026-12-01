using System.Collections.Generic;
using UnityEngine;

// Phase 2 of the HTML port: spawnWave, enemies, boss AI, enemy bolts / boss missiles, spawnExplosion particles,
// golden key + door (buildPlatforms tail) and advanceToNextStage. Steps 3, 3.5, 5, 6, 7 of updateGame.
// Player-shot vs enemy/boss hits live in ProjectileHits (called from PlayerProjectile, step 4).
public class StageController : MonoBehaviour
{
    public static StageController Instance { get; private set; }

    // Read-only state for the HUD (phase 3). Changed fires wherever the HTML calls updateHUD().
    public event System.Action Changed;
    public bool IsBossStage => GameManager.GetStageInfo(CurrentStage).isBoss;
    public string StageLabel { get { var i = GameManager.GetStageInfo(CurrentStage); return i.isBoss ? i.label + " BOSS" : i.label; } }
    public int EnemiesRemaining => boss != null ? 1 : enemies.Count;
    public bool HasKey { get; private set; }
    public bool BossActive => boss != null;
    public int BossHp => boss != null ? boss.hp : 0;
    public int BossMaxHp => boss != null ? boss.maxHp : 0;
    public string BannerText => HasKey ? "🔑 열쇠 획득! 맨 아래 문으로 돌아가 다음 스테이지로 이동하세요" : null;

    class Enemy { public bool shooter; public float theta, y, vy, speed, shootTimer, walkPhase; public int dir, hp; public Platform plat; public Transform t, legL, legR; }
    class Boss { public float theta, y, vy, speed, stateTimer, jumpTimer, attackElapsed, walkPhase; public bool onGround = true, attacking; public int dir = -1, hp, maxHp, attackFired, firstFloor = 1; public Transform t, legL, legR; public Material core; }
    class Shot { public float theta, y, speed, life; public int dir; public bool missile; public Transform t; }
    class Particle { public Transform t; public Material mat; public Vector3 v; public float life; }

    readonly List<Enemy> enemies = new List<Enemy>();
    readonly List<Shot> shots = new List<Shot>();
    readonly List<Particle> particles = new List<Particle>();
    Boss boss;
    float bossClearTimer;

    Transform entityRoot, fxRoot, stageRoot, key;
    Material doorTrim, doorPortal, boltMat, missileMat, tipMat;
    float keyTheta, keyY;

    static int CurrentStage => GameManager.Instance != null ? GameManager.Instance.Stage : 1;

    void Awake()
    {
        Instance = this;
        entityRoot = new GameObject("Entities").transform;
        fxRoot = new GameObject("Particles").transform;
        stageRoot = new GameObject("DoorAndKey").transform;
        boltMat = Build.Unlit(GameConstants.Hex(0xe879f9));
        missileMat = Build.Unlit(GameConstants.Hex(0xf43f5e));
        tipMat = Build.Unlit(GameConstants.Hex(0xfef08a));
    }

    void Start()
    {
        if (World.Instance.Platforms.Count == 0) World.Instance.BuildPlatforms(CurrentStage);
        BuildDoorAndKey();
        SpawnWave(CurrentStage);
    }

    // ---------- Stage building ----------

    // Tail of buildPlatforms: door at theta 0 on the ground, key on the first top-tier platform. None on boss stages.
    void BuildDoorAndKey()
    {
        foreach (Transform c in stageRoot) Destroy(c.gameObject);
        key = null;
        doorTrim = doorPortal = null;
        if (IsBossStage) return;

        var door = new GameObject("Door").transform;
        door.SetParent(stageRoot, false);
        door.SetPositionAndRotation(CylMath.CylToWorld(0f, 0f, CylMath.PlayRadius - 0.15f), Quaternion.LookRotation(CylMath.Outward(0f)));
        var frame = Build.Lit(GameConstants.Hex(0x0f172a), 0.3f, 0.7f);
        doorTrim = Build.Unlit(GameConstants.Hex(0x64748b));
        doorPortal = Build.UnlitTransparent(GameConstants.Hex(0x334155, 0.35f));
        Build.Prim(PrimitiveType.Cube, door, new Vector3(-0.62f, 1.0f, 0), new Vector3(0.18f, 2.0f, 0.36f), frame, "PostL");
        Build.Prim(PrimitiveType.Cube, door, new Vector3(0.62f, 1.0f, 0), new Vector3(0.18f, 2.0f, 0.36f), frame, "PostR");
        Build.Prim(PrimitiveType.Cube, door, new Vector3(0, 2.05f, 0), new Vector3(1.42f, 0.22f, 0.4f), doorTrim, "Arch");
        Build.Prim(PrimitiveType.Cube, door, new Vector3(0, 0.98f, 0), new Vector3(1.06f, 1.9f, 0.02f), doorPortal, "Portal");

        var plat = World.Instance.TopTierPlatforms[0];
        keyTheta = CylMath.CellToTheta(plat.startCell + plat.lengthCells / 2); // middle whole cell
        keyY = plat.y + 0.85f;
        key = new GameObject("Key").transform;
        key.SetParent(stageRoot, false);
        key.position = CylMath.CylToWorld(keyTheta, keyY);
        var gold = Build.Unlit(GameConstants.Hex(0xfbbf24));
        var upright = Quaternion.Euler(90f, 0f, 0f); // Build.Torus lies flat; Three's torus stands in XY
        Build.MeshObject("Bow", key, Build.Torus(0.24f, 0.07f, 8, 18), gold).transform.SetLocalPositionAndRotation(new Vector3(0, 0.28f, 0), upright);
        Build.Prim(PrimitiveType.Cube, key, new Vector3(0, -0.08f, 0), new Vector3(0.1f, 0.48f, 0.1f), gold, "Shaft");
        Build.Prim(PrimitiveType.Cube, key, new Vector3(0.12f, -0.26f, 0), new Vector3(0.2f, 0.08f, 0.1f), gold, "Tooth1");
        Build.Prim(PrimitiveType.Cube, key, new Vector3(0.1f, -0.14f, 0), new Vector3(0.16f, 0.08f, 0.1f), gold, "Tooth2");
        Build.MeshObject("Halo", key, Build.Torus(0.52f, 0.03f, 6, 24), Build.UnlitTransparent(GameConstants.Hex(0xfef08a, 0.7f))).transform.localRotation = upright;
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
            int maxHp = 10 + (info.world - 1) * 5;
            boss = new Boss { theta = Mathf.PI, hp = maxHp, maxHp = maxHp, speed = CylMath.Rad(GameConstants.BossSpeed + (info.world - 1) * GameConstants.BossSpeedPerWorld), stateTimer = 3.0f, jumpTimer = 0.8f };
            BuildBossMesh(boss);
            Changed?.Invoke();
            return;
        }

        var plats = World.Instance.Platforms;
        var player = PlayerController.Instance;
        int count = 4 + wave * 2;
        int shooterTarget = Mathf.Max(1, Mathf.FloorToInt(count * 0.3f + 0.5f)); // Math.round
        for (int i = 0; i < count; i++)
        {
            var p = plats[1 + (i % (plats.Count - 1))]; // index 0 is the ground ring
            float arcLen = p.isFullRing ? Mathf.PI * 2f : CylMath.WrapAngle(p.thetaEnd - p.thetaStart);
            float theta = CylMath.WrapAngle(p.thetaStart + arcLen * (0.25f + 0.5f * ((i * 0.618f) % 1f)));
            if (Mathf.Abs(CylMath.AngleDiff(theta, player.Theta)) < CylMath.Arc(0.7f) && Mathf.Abs(p.y - player.Y) < 1.5f)
                theta = CylMath.WrapAngle(theta + Mathf.PI);

            bool shooter = i < shooterTarget;
            var e = new Enemy
            {
                shooter = shooter, theta = theta, y = p.y, dir = i % 2 == 0 ? 1 : -1,
                speed = CylMath.Rad(GameConstants.WalkerSpeed * (0.75f + Mathf.Min(0.6f, wave * 0.08f)) * (shooter ? 0.75f : 1f)),
                hp = shooter ? 2 : 1, plat = p,
                shootTimer = 1.5f + Random.value * 2.0f, walkPhase = Random.value * 6f,
            };
            BuildEnemyMesh(e);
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
        AddShot(new Shot { theta = CylMath.WrapAngle(e.theta + dir * CylMath.Arc(0.15f)), y = e.y + 0.85f, dir = dir, speed = CylMath.Rad(GameConstants.EnemyProjSpeed), life = 3.4f, t = t });
    }

    void FireBossMissile(float theta, float y, int dir)
    {
        var t = new GameObject("BossMissile").transform;
        t.SetParent(entityRoot, false);
        Build.Prim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.24f, 0.24f, 0.55f), missileMat, "Body");
        Build.Prim(PrimitiveType.Cube, t, new Vector3(0, 0, 0.32f), new Vector3(0.18f, 0.18f, 0.2f), tipMat, "Tip");
        AddShot(new Shot { theta = CylMath.WrapAngle(theta + dir * CylMath.Arc(0.22f)), y = y, dir = dir, speed = CylMath.Rad(GameConstants.EnemyProjSpeed), life = 4.2f, missile = true, t = t });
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
            if (Mathf.Abs(CylMath.AngleDiff(pr.Theta, e.theta)) < CylMath.Arc(0.19f) && Mathf.Abs(pr.Y - (e.y + 0.65f)) < GameConstants.ProjRadius + 0.55f)
            {
                pr.HitTargets.Add(e);
                e.hp -= 1;
                SoundFX.EnemyHit();
                SpawnExplosion(pr.Theta, pr.Y, 0xf43f5e, 16);
                if (e.hp <= 0)
                {
                    Destroy(e.t.gameObject);
                    enemies.RemoveAt(j);
                    AddScore(e.shooter ? 150 : 100);
                }
                hitAny = true;
            }
        }

        if (boss != null && !pr.HitTargets.Contains(boss)
            && Mathf.Abs(CylMath.AngleDiff(pr.Theta, boss.theta)) < CylMath.Arc(0.28f) && pr.Y >= boss.y - 0.4f && pr.Y <= boss.y + 5.2f)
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
                AddScore(1000);
                SoundFX.WaveClear();
                bossClearTimer = 1.3f;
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
                    e.shootTimer = 2.4f + Random.value * 1.4f;
                    if (Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(1.3f) && Mathf.Abs(player.Y - e.y) < 3.0f) FireEnemyBolt(e);
                }
            }

            if (Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(0.13f) && Mathf.Abs(player.Y - e.y) < 0.95f)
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
            if (Mathf.Abs(CylMath.AngleDiff(s.theta, player.Theta)) < CylMath.Arc(0.12f) && Mathf.Abs(s.y - (player.Y + 0.65f)) < 0.65f)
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

        // 7. Boss clear timer, key pickup, door
        if (bossClearTimer > 0f)
        {
            bossClearTimer -= dt;
            if (bossClearTimer <= 0f) { AdvanceToNextStage(); return; }
        }

        if (key != null)
        {
            key.Rotate(0f, dt * 2.6f * Mathf.Rad2Deg, 0f, Space.World);
            key.position = CylMath.CylToWorld(keyTheta, keyY + Mathf.Sin(Time.time * 4f) * 0.15f);
            if (Mathf.Abs(CylMath.AngleDiff(player.Theta, keyTheta)) < CylMath.Arc(0.24f) && Mathf.Abs(player.Y + 0.7f - keyY) < 1.15f)
            {
                Destroy(key.gameObject);
                key = null;
                HasKey = true;
                SoundFX.KeyPickup();
                SpawnExplosion(keyTheta, keyY, 0xfbbf24, 20);
                Changed?.Invoke();
            }
        }

        if (doorTrim != null)
        {
            if (HasKey)
            {
                doorTrim.color = GameConstants.Hex(0x10b981);
                doorPortal.color = GameConstants.Hex(0x34d399, 0.65f + 0.3f * Mathf.Sin(Time.time * 6f));
                if (Mathf.Abs(CylMath.AngleDiff(player.Theta, 0f)) < CylMath.Arc(0.22f) && Mathf.Abs(player.Y) < 1.15f) { AdvanceToNextStage(); return; }
            }
            else
            {
                doorTrim.color = GameConstants.Hex(0x64748b);
                doorPortal.color = GameConstants.Hex(0x334155, 0.3f);
            }
        }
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
                b.jumpTimer = 1.1f + Random.value * 0.6f;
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
            float upper = 1.15f + GameConstants.TierSpacing;
            float y1 = b.y + (b.firstFloor == 1 ? 1.15f : upper);
            float y2 = b.y + (b.firstFloor == 1 ? upper : 1.15f);
            if (b.attackFired == 0 && b.attackElapsed >= 0.25f)
            {
                b.attackFired = 1;
                FireBossMissile(b.theta, y1, -1);
                FireBossMissile(b.theta, y1, 1);
                SoundFX.Shoot();
            }
            else if (b.attackFired == 1 && b.attackElapsed >= 1.45f)
            {
                b.attackFired = 2;
                FireBossMissile(b.theta, y2, -1);
                FireBossMissile(b.theta, y2, 1);
                SoundFX.Shoot();
            }
            if (b.attackElapsed >= 1.85f)
            {
                b.attacking = false;
                b.stateTimer = 3.0f + Random.value * 1.0f;
            }
        }

        b.onGround = world.ResolveVertical(b.theta, ref b.y, ref b.vy, b.y, dt, false, out _);
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
        float swing = Mathf.Sin(b.walkPhase) * 0.4f * Mathf.Rad2Deg;
        b.legL.localRotation = Quaternion.Euler(swing, 0, 0);
        b.legR.localRotation = Quaternion.Euler(-swing, 0, 0);
        b.core.color = GameConstants.Hex(b.attacking ? 0xf43f5e : 0xfef08a);

        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) < CylMath.Arc(0.22f) && player.Y >= b.y - 0.5f && player.Y <= b.y + 4.9f)
            player.Damage("보스와 충돌해 체력을 모두 소진했습니다.");
    }

    // ---------- advanceToNextStage ----------

    public void AdvanceToNextStage()
    {
        var gm = GameManager.Instance;
        var player = PlayerController.Instance;
        gm.Stage += 1;
        gm.Score += 300;
        HasKey = false;
        if (player.Hp < GameConstants.MaxHp) player.Heal(1);
        SoundFX.WaveClear();
        // HTML uses stageDoor.theta/y here, which is null after a boss (TypeError soft-lock); the door is always at theta 0, y 0.
        SpawnExplosion(0f, 1.0f, 0x10b981, 22);

        foreach (var pr in PlayerProjectile.All) { pr.enabled = false; Destroy(pr.gameObject); }
        foreach (var s in shots) Destroy(s.t.gameObject);
        shots.Clear();

        player.ResetPosition(0.5f);
        World.Instance.BuildPlatforms(gm.Stage);
        BuildDoorAndKey();
        SpawnWave(gm.Stage);
        Changed?.Invoke();
    }
}
