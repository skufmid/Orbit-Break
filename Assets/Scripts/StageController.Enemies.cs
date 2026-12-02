using UnityEngine;

public partial class StageController
{
    class Enemy
    {
        public bool shooter, drone, world2, chaser, airborne, stationary; public float airSpeed, jumpCooldown; public float theta, y, vy, speed, shootTimer, walkPhase; public int dir, hp; public Platform plat; public Transform t, legL, legR;
        // laser drone: state 0 = move/ready, 1 = warning line, 2 = beam active; direction and origin locked at warning start
        public int laserState, laserDir; public bool laserVertical; public float laserLen, laserTimer, laserCooldown, laserTheta, laserY; public Transform beam, hull;
        // shield soldier: shieldSide = theta side the shield covers (+1/-1); turnTimer > 0 = amber flash after a flip
        public bool shield, smart, shieldHold; public int shieldSide; public float turnTimer; public Transform shieldT; public Material shieldMat;
        // platform breaker: breakTarget = neighbour platform being smashed (tell running while breakTimer > 0)
        public bool breaker; public Platform breakTarget; public int breakPhase; public float breakTimer, breakCooldown; public Transform arm; // phase 0 rush to edge, 1 wind-up, 2 swing
    }

    const float WalkerModelScale = 0.4f; // 3.2-unit spider -> ~1.3, the old box walker's size
    const float WalkerAnimSpeed = 1.5f;

    // createEnemyMesh.Three local (x=facing, y, z=outward) -> Unity local (z, y, x), as in PlayerController.
    void BuildEnemyMesh(Enemy e)
    {
        e.t = new GameObject(e.shooter ? "Shooter" : "Walker").transform;
        e.t.SetParent(entityRoot, false);
        var body = Build.Lit(GameConstants.Hex(e.shooter ? 0xc026d3 : 0xf43f5e), 0.35f, 0.5f);
        var eye = Build.Unlit(GameConstants.Hex(0xfef08a));
        var dark = Build.Lit(GameConstants.Hex(0x1e293b));
        if (!e.shooter)
        {
            // Walker = AI Spider model (monster.blend), recoloured to the walker palette; its legs come from the Walk clip.
            var spider = Instantiate(Resources.Load<GameObject>("Models/Monster/Mon_AISpider"), e.t, false).transform;
            spider.localScale = Vector3.one * WalkerModelScale;
            spider.localRotation = Quaternion.Euler(0f, 180f, 0f); // model's face (Blender -Y) imports as -Z; the walker faces +Z
            foreach (var r in spider.GetComponentsInChildren<Renderer>())
                r.sharedMaterials = System.Array.ConvertAll(r.sharedMaterials, m => m.name.Contains("Glow") ? eye : m.name.Contains("Void") ? dark : body);
            var anim = spider.GetComponent<Animation>();
            anim["Walk"].speed = WalkerAnimSpeed;
            anim.Play("Walk");
            anim["Walk"].time = e.walkPhase; // desync walkers
            e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
            return;
        }
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.65f, 0), new Vector3(0.5f, 0.75f, 0.62f), body, "Body");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 1.18f, 0), new Vector3(0.46f, 0.4f, 0.5f), body, "Head");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 1.18f, 0.18f), new Vector3(0.36f, 0.14f, 0.26f), eye, "Eye");
        e.legL = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0.12f, 0.16f, -0.12f), new Vector3(0.22f, 0.32f, 0.22f), dark, "LegL").transform;
        e.legR = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(-0.12f, 0.16f, 0.12f), new Vector3(0.22f, 0.32f, 0.22f), dark, "LegR").transform;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    void FireEnemyBolt(Enemy e)
    {
        int dir = CylMath.AngleDiff(PlayerController.Instance.Theta, e.theta) >= 0f ? 1 : -1;
        var t = Build.Prim(PrimitiveType.Sphere, entityRoot, Vector3.zero, Vector3.one * 0.36f, boltMat, "EnemyBolt").transform;
        AddShot(new Shot { theta = CylMath.WrapAngle(e.theta + dir * CylMath.Arc(0.15f)), y = e.y + 0.85f, dir = dir, speed = CylMath.Rad(e.world2 ? GameConstants.Shooter2BoltSpeed : GameConstants.Shooter1BoltSpeed), life = GameConstants.EnemyBoltLife, t = t });
    }

    // World 2+ walker: chase the player, hop one tier up/down toward them, jump gaps on its own tier.
    void MoveChaser(Enemy e, PlayerController player, World world, float dt)
    {
        const float H = GameConstants.TierSpacing;
        if (e.jumpCooldown > 0f) e.jumpCooldown -= dt;
        float prevY = e.y;
        if (e.airborne)
        {
            float nextAir = CylMath.WrapAngle(e.theta + e.dir * e.airSpeed * dt);
            if (world.WallBlocks(nextAir, e.y)) e.airSpeed = 0f; else e.theta = nextAir; // hit a wall mid-jump: drop straight down
        }
        else
        {
            float dx = CylMath.AngleDiff(player.Theta, e.theta) * CylMath.PlayRadius; // cells, + = player to the right
            int tierDiff = Mathf.RoundToInt((player.Y - e.y) / H);
            bool ready = e.jumpCooldown <= 0f && player.OnGround;
            if (Mathf.Abs(dx) > 0.3f) e.dir = dx > 0f ? 1 : -1;
            if (ready && tierDiff == 1 && PlatformAt(world, e.theta, e.y + H) != null)
                Jump(e, 0f); // straight up; platforms are one-way so it lands on the tier above
            else if (ready && tierDiff == -1 && !e.plat.isFullRing && PlatformAt(world, e.theta, e.y - H) != null)
            {
                e.y -= 0.1f; e.vy = 0f; e.airSpeed = 0f; e.airborne = true; // drop through to the tier below
                prevY = e.y;
            }
            else if (Mathf.Abs(dx) > 0.3f)
            {
                float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
                if (world.WallBlocks(next, e.y)) { } // waits at a wall
                else if (e.plat.isFullRing || CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) e.theta = next;
                else if (e.jumpCooldown <= 0f && Mathf.Abs(dx) >= GameConstants.ChaserGapJumpCells)
                {
                    var target = NextPlatformOnTier(world, e);
                    if (target != null)
                    {
                        // Land one cell inside the near edge of the next platform.
                        float land = e.dir > 0 ? target.thetaStart + CylMath.Rad(1f) : target.thetaEnd - CylMath.Rad(1f);
                        float ahead = CylMath.WrapAngle(e.dir * (land - e.theta));
                        Jump(e, ahead / JumpAirTime);
                    }
                }
                // else: wait at the edge
            }
        }

        bool landed = world.ResolveVertical(e.theta, ref e.y, ref e.vy, prevY, dt, false, out var plat);
        if (landed)
        {
            if (e.airborne) { e.airborne = false; e.airSpeed = 0f; e.jumpCooldown = GameConstants.ChaserJumpCooldown; }
            e.plat = plat;
        }
        else e.airborne = true;
    }

    // Time in the air for a JumpVel jump that lands at its take-off height.
    static readonly float JumpAirTime = GameConstants.JumpVel / -GameConstants.Gravity
        + Mathf.Sqrt(GameConstants.JumpVel * GameConstants.JumpVel / -GameConstants.Gravity / -GameConstants.FallGravity);

    static void Jump(Enemy e, float airSpeed)
    {
        e.vy = GameConstants.JumpVel; e.airSpeed = airSpeed; e.airborne = true;
    }

    static Platform PlatformAt(World world, float theta, float y)
    {
        foreach (var p in world.Platforms)
            if (!p.broken && Mathf.Abs(p.y - y) < 0.1f && CylMath.IsAngleInArc(theta, p.thetaStart, p.thetaEnd, p.isFullRing)) return p;
        return null;
    }

    // Nearest other platform on the enemy's tier in its facing direction.
    static Platform NextPlatformOnTier(World world, Enemy e)
    {
        Platform best = null; float bestAhead = float.MaxValue;
        foreach (var p in world.Platforms)
        {
            if (p == e.plat || p.isFullRing || p.broken || Mathf.Abs(p.y - e.plat.y) > 0.1f) continue;
            float ahead = CylMath.WrapAngle(e.dir * ((e.dir > 0 ? p.thetaStart : p.thetaEnd) - e.theta));
            if (ahead < bestAhead) { bestAhead = ahead; best = p; }
        }
        return best;
    }

    static bool TouchesPlayer(float theta, float y, PlayerController p) =>
        Mathf.Abs(CylMath.AngleDiff(p.Theta, theta)) < CylMath.Arc(GameConstants.EnemyContactArc) && Mathf.Abs(p.Y - y) < GameConstants.EnemyContactY;

    void UpdateWalker(Enemy e, PlayerController player, World world, float dt)
    {
        if (e.chaser && !e.stationary) MoveChaser(e, player, world, dt);
        else
        {
            if (e.stationary) e.dir = CylMath.AngleDiff(player.Theta, e.theta) >= 0f ? 1 : -1; // stands and faces the player
            float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
            if ((e.plat != null && !e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) || (e.speed > 0f && world.WallBlocks(next, e.y))) e.dir *= -1; // turns at edges and walls
            else e.theta = next;
            if (world.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, false, out var landedOn) && landedOn != null) e.plat = landedOn; // falls with a smashed platform
        }
        if (!e.stationary) e.walkPhase += dt * 10f;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (e.legL != null) // shooter only; the walker model animates its own legs
        {
            float swing = Mathf.Sin(e.walkPhase) * 0.45f * Mathf.Rad2Deg;
            e.legL.localRotation = Quaternion.Euler(swing, 0, 0);
            e.legR.localRotation = Quaternion.Euler(-swing, 0, 0);
        }

        if (e.shooter)
        {
            e.shootTimer -= dt;
            if (e.shootTimer <= 0f)
            {
                e.shootTimer = (e.world2 ? GameConstants.Shooter2FireInterval : GameConstants.Shooter1FireInterval) + Random.value * GameConstants.ShooterFireRand;
                if (Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(GameConstants.ShooterFireRangeArc) && Mathf.Abs(player.Y - e.y) < GameConstants.ShooterFireRangeY) FireEnemyBolt(e);
            }
        }

        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
    }
}
