using System.Collections.Generic;
using UnityEngine;

// Platform breaker: patrols its platform; when the player stands on the neighbouring platform of the same tier it walks to
// the end of its platform facing it, raises the hammer (BreakerTellTime) and slams it down; the target (blinking since the
// decision) breaks on impact - even if the player already left.
// Smashed platforms vanish (not landable, everything on them falls) and come back PlatformRespawnTime later.
// Platforms are one-way (land from above only), so a platform reappearing can never trap anyone inside it.
public partial class StageController
{
    readonly List<(Platform p, float t)> smashed = new List<(Platform, float)>();

    void SpawnBreaker(Platform p, float theta, int dir)
    {
        var e = new Enemy
        {
            breaker = true, theta = theta, y = p.y, plat = p, dir = dir,
            hp = GameConstants.BreakerHp, speed = CylMath.Rad(GameConstants.BreakerSpeed),
        };
        BuildBreakerMesh(e);
        enemies.Add(e);
    }

    // Stocky brown-amber body, grey helmet with an orange visor, and a big hammer on a shoulder pivot (e.arm).
    void BuildBreakerMesh(Enemy e)
    {
        e.t = new GameObject("PlatformBreaker").transform;
        e.t.SetParent(entityRoot, false);
        var body = Build.Lit(GameConstants.Hex(0xb45309), 0.45f, 0.4f);
        var dark = Build.Lit(GameConstants.Hex(0x1e293b));
        var steel = Build.Lit(GameConstants.Hex(0x94a3b8), 0.3f, 0.8f);
        var visor = Build.Unlit(GameConstants.Hex(0xfb923c));
        e.legL = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.2f, -0.14f), new Vector3(0.24f, 0.4f, 0.22f), dark, "LegL").transform;
        e.legR = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.2f, 0.14f), new Vector3(0.24f, 0.4f, 0.22f), dark, "LegR").transform;
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.78f, 0), new Vector3(0.6f, 0.76f, 0.66f), body, "Body");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 1.32f, 0), new Vector3(0.42f, 0.34f, 0.44f), steel, "Helmet");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 1.32f, 0.12f), new Vector3(0.44f, 0.1f, 0.26f), visor, "Visor");
        e.arm = new GameObject("HammerArm").transform;
        e.arm.SetParent(e.t, false);
        e.arm.localPosition = new Vector3(0.38f, 1.0f, 0f); // outward side, shoulder height
        Build.Prim(PrimitiveType.Cube, e.arm, new Vector3(0, 0, 0.45f), new Vector3(0.08f, 0.08f, 0.9f), dark, "Handle");
        Build.Prim(PrimitiveType.Cube, e.arm, new Vector3(0, 0, 0.95f), new Vector3(0.34f, 0.34f, 0.24f), steel, "Head");
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    // The player's platform if they stand on the next platform left or right of the breaker's, same tier; else null.
    static Platform BreakTargetFor(Enemy e, PlayerController player, World world, out int side)
    {
        side = 0;
        if (e.plat == null || e.plat.isFullRing || !player.OnGround || Mathf.Abs(player.Y - e.plat.y) > 0.1f) return null;
        var standing = PlatformAt(world, player.Theta, player.Y);
        if (standing == null || standing == e.plat || standing.isFullRing) return null;
        foreach (int d in new[] { 1, -1 })
            if (NeighbourOnTier(world.Platforms, e.plat, d) == standing) { side = d; return standing; }
        return null;
    }

    // Next platform of the same tier beyond `own` in direction `side` (+1/-1); smashed ones still count.
    public static Platform NeighbourOnTier(List<Platform> plats, Platform own, int side)
    {
        Platform best = null; float bestAhead = float.MaxValue;
        foreach (var p in plats)
        {
            if (p == own || p.isFullRing || Mathf.Abs(p.y - own.y) > 0.1f) continue;
            float ahead = CylMath.WrapAngle(side * ((side > 0 ? p.thetaStart : p.thetaEnd) - (side > 0 ? own.thetaEnd : own.thetaStart)));
            if (ahead < bestAhead) { bestAhead = ahead; best = p; }
        }
        return best;
    }

    void UpdateBreaker(Enemy e, PlayerController player, World world, float dt)
    {
        if (e.breakCooldown > 0f) e.breakCooldown -= dt;
        if (e.breakTarget != null)
        {
            // Committed: rush to the platform end facing the target, wind up, swing; the target breaks on impact.
            e.breakTarget.mesh.SetActive(Mathf.Repeat(Time.time * 10f, 1f) < 0.6f);
            const float Low = 50f, Up = -70f, Down = 80f; // hammer pitch: carried, raised, slammed
            if (e.breakPhase == 0)
            {
                float edge = e.dir > 0 ? e.plat.thetaEnd - CylMath.Rad(0.5f) : e.plat.thetaStart + CylMath.Rad(0.5f);
                float toEdge = CylMath.AngleDiff(edge, e.theta) * e.dir; // > 0: edge still ahead
                e.arm.localRotation = Quaternion.Euler(Low, 0f, 0f);
                if (toEdge > 0f && !e.stationary && !world.WallBlocks(CylMath.WrapAngle(e.theta + e.dir * CylMath.Rad(0.1f)), e.y)) { e.theta = CylMath.WrapAngle(e.theta + e.dir * Mathf.Min(CylMath.Rad(GameConstants.BreakerRushSpeed) * dt, toEdge)); AnimateBreakerLegs(e, dt * 1.6f); }
                else { e.breakPhase = 1; e.breakTimer = GameConstants.BreakerTellTime; }
            }
            else if (e.breakPhase == 1)
            {
                e.breakTimer -= dt;
                e.arm.localRotation = Quaternion.Euler(Mathf.Lerp(Up, Low, e.breakTimer / GameConstants.BreakerTellTime), 0f, 0f);
                if (e.breakTimer <= 0f) { e.breakPhase = 2; e.breakTimer = GameConstants.BreakerSwingTime; }
            }
            else
            {
                e.breakTimer -= dt;
                e.arm.localRotation = Quaternion.Euler(Mathf.Lerp(Down, Up, e.breakTimer / GameConstants.BreakerSwingTime), 0f, 0f);
                if (e.breakTimer <= 0f)
                {
                    float hit = e.dir > 0 ? e.breakTarget.thetaStart : e.breakTarget.thetaEnd; // target's near edge
                    SpawnExplosion(hit, e.y + 0.2f, 0xfbbf24, 12);
                    SmashPlatform(e.breakTarget);
                    e.breakTarget = null;
                    e.breakCooldown = GameConstants.BreakerCooldown;
                }
            }
        }
        else
        {
            float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
            if ((e.plat != null && !e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) || (e.speed > 0f && world.WallBlocks(next, e.y))) e.dir *= -1;
            else e.theta = next;
            if (!e.stationary) AnimateBreakerLegs(e, dt);
            e.arm.localRotation = Quaternion.Euler(50f, 0f, 0f); // hammer carried low in front

            int side = 0;
            var target = e.breakCooldown <= 0f ? BreakTargetFor(e, player, world, out side) : null;
            if (target != null)
            {
                e.breakTarget = target;
                e.breakPhase = 0;
                e.dir = side; // walk toward the target's side
            }
        }

        if (world.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, false, out var landedOn) && landedOn != null) e.plat = landedOn;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
    }

    static void AnimateBreakerLegs(Enemy e, float dt)
    {
        e.walkPhase += dt * 10f;
        float swing = Mathf.Sin(e.walkPhase) * 0.45f * Mathf.Rad2Deg;
        e.legL.localRotation = Quaternion.Euler(swing, 0, 0);
        e.legR.localRotation = Quaternion.Euler(-swing, 0, 0);
    }

    void SmashPlatform(Platform p)
    {
        p.broken = true;
        p.mesh.SetActive(false);
        smashed.Add((p, GameConstants.PlatformRespawnTime));
        for (int k = 0; k < p.lengthCells; k += 2) SpawnExplosion(CylMath.CellToTheta(p.startCell + k), p.y, 0x94a3b8, 8);
        SoundFX.EnemyHit();
    }

    void UpdateSmashedPlatforms(float dt)
    {
        for (int i = smashed.Count - 1; i >= 0; i--)
        {
            var (p, t) = smashed[i];
            if ((t -= dt) > 0f) { smashed[i] = (p, t); continue; }
            p.broken = false;
            p.mesh.SetActive(true);
            smashed.RemoveAt(i);
        }
    }

    // A breaker killed mid-tell must not leave its target hidden by the blink.
    static void CancelBreak(Enemy e)
    {
        if (e.breakTarget != null && !e.breakTarget.broken) e.breakTarget.mesh.SetActive(true);
    }
}
