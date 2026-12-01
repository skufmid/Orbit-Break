using UnityEngine;

public partial class StageController
{
    class Enemy
    {
        public bool shooter, drone, world2; public float theta, y, vy, speed, shootTimer, walkPhase; public int dir, hp; public Platform plat; public Transform t, legL, legR;
        // laser drone: state 0 = move/ready, 1 = warning line, 2 = beam active; direction and origin locked at warning start
        public int laserState, laserDir; public bool laserVertical; public float laserTimer, laserCooldown, laserTheta, laserY; public Transform beam, hull;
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

    void FireEnemyBolt(Enemy e)
    {
        int dir = CylMath.AngleDiff(PlayerController.Instance.Theta, e.theta) >= 0f ? 1 : -1;
        var t = Build.Prim(PrimitiveType.Sphere, entityRoot, Vector3.zero, Vector3.one * 0.36f, boltMat, "EnemyBolt").transform;
        AddShot(new Shot { theta = CylMath.WrapAngle(e.theta + dir * CylMath.Arc(0.15f)), y = e.y + 0.85f, dir = dir, speed = CylMath.Rad(e.world2 ? GameConstants.Shooter2BoltSpeed : GameConstants.Shooter1BoltSpeed), life = GameConstants.EnemyBoltLife, t = t });
    }

    static bool TouchesPlayer(float theta, float y, PlayerController p) =>
        Mathf.Abs(CylMath.AngleDiff(p.Theta, theta)) < CylMath.Arc(GameConstants.EnemyContactArc) && Mathf.Abs(p.Y - y) < GameConstants.EnemyContactY;

    void UpdateWalker(Enemy e, PlayerController player, World world, float dt)
    {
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
                e.shootTimer = (e.world2 ? GameConstants.Shooter2FireInterval : GameConstants.Shooter1FireInterval) + Random.value * GameConstants.ShooterFireRand;
                if (Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(GameConstants.ShooterFireRangeArc) && Mathf.Abs(player.Y - e.y) < GameConstants.ShooterFireRangeY) FireEnemyBolt(e);
            }
        }

        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
    }
}
