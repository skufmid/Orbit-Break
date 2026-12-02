using UnityEngine;

public partial class StageController
{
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
            {
                float next = CylMath.WrapAngle(e.theta + e.dir * Mathf.Min(e.speed * dt, CylMath.Rad(Mathf.Abs(dx) - stopAt)));
                if (!World.Instance.WallBlocks(next, e.y + GameConstants.LaserEmitY - 0.4f, 0.8f)) e.theta = next; // hovers at a wall
            }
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
                // A wall cuts the line (warning and beam); it still fires into the wall.
                e.laserLen = Mathf.Max(0.05f, World.Instance.RayToWall(e.laserTheta, e.laserY, e.laserDir, e.laserVertical, GameConstants.LaserRange));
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

    // Warning line or beam along the locked path: vertical = one bar (passes through platforms), horizontal = arc segments.
    Transform BuildBeam(Enemy e, float thick, Material mat)
    {
        float R = e.laserLen;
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
        float R = e.laserLen;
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
}
