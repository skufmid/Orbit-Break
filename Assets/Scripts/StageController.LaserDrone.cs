using UnityEngine;

public partial class StageController
{
    // Look: Prefabs/LaserDrone (AI Drone model, Idle clip loops). Hull is raised to LaserEmitY above its tier (bobs).
    // e.y stays the tier height so hit boxes and tier checks are unchanged.
    void BuildLaserDroneMesh(Enemy e)
    {
        e.t = Build.Spawn("LaserDrone", entityRoot);
        e.hull = Build.Child(e.t, "Hull");
        e.hull.localPosition = Vector3.up * GameTuning.I.LaserEmitY;
        var anim = e.hull.GetComponentInChildren<Animation>();
        if (anim == null || anim["Idle"] == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'LaserDrone'에 Idle 클립이 있는 Animation이 없습니다.");
        anim.Play("Idle");
        anim["Idle"].time = Random.value * anim["Idle"].length; // desync drones
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    // Laser drone: flies the shortest way round the ring at a fixed hover height (no gravity, gaps don't matter).
    // Same tier -> approach to (range - 2) cells and fire a horizontal beam of `range` cells;
    // other tier -> follow horizontally and fire up/down when on the player's column and within range.
    void UpdateLaserDrone(Enemy e, PlayerController player, float dt)
    {
        float R = GameTuning.I.LaserRange;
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
                if (!World.Instance.WallBlocks(next, e.y + GameTuning.I.LaserEmitY - 0.4f, 0.8f)) e.theta = next; // hovers at a wall
            }
            dx = CylMath.AngleDiff(player.Theta, e.theta) * CylMath.PlayRadius;
            bool inRange = sameTier
                ? Mathf.Abs(dx) <= R - 2f + 0.05f
                : Mathf.Abs(dx) <= GameTuning.I.LaserAlignCells && Mathf.Abs(dy) <= R;
            if (inRange && e.laserCooldown <= 0f)
            {
                e.laserState = 1;
                e.laserTimer = GameTuning.I.LaserWarnTime;
                e.laserVertical = !sameTier;
                e.laserDir = sameTier ? e.dir : (dy >= 0f ? 1 : -1);
                e.laserTheta = e.theta;
                e.laserY = e.y + GameTuning.I.LaserEmitY;
                // A wall cuts the line (warning and beam); it still fires into the wall.
                e.laserLen = Mathf.Max(0.05f, World.Instance.RayToWall(e.laserTheta, e.laserY, e.laserDir, e.laserVertical, GameTuning.I.LaserRange));
                e.beam = BuildBeam(e, 0.06f, warnMat);
            }
        }
        else
        {
            e.laserTimer -= dt;
            if (e.laserState == 1 && e.laserTimer <= 0f)
            {
                Destroy(e.beam.gameObject);
                e.beam = BuildBeam(e, GameTuning.I.LaserThickness, beamMat);
                e.laserState = 2;
                e.laserTimer = GameTuning.I.LaserActiveTime;
                SoundFX.Shoot(e.theta, e.y);
            }
            else if (e.laserState == 2)
            {
                if (LaserHitsPlayer(e, player)) player.Damage("Hit by a laser drone's beam.");
                if (e.laserTimer <= 0f)
                {
                    Destroy(e.beam.gameObject);
                    e.beam = null;
                    e.laserState = 0;
                    e.laserCooldown = GameTuning.I.LaserCooldown;
                }
            }
        }

        e.walkPhase += dt;
        e.hull.localPosition = Vector3.up * (GameTuning.I.LaserEmitY + Mathf.Sin(e.walkPhase * 4f) * 0.06f);
        // Holds position while attacking (the beam is parented to it).
        if (e.laserState == 0) e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("You ran out of health colliding with an enemy.");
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
        float half = GameTuning.I.LaserThickness * 0.5f;
        float bodyLo = p.Y, bodyHi = p.Y + GameTuning.I.PlayerHeight;
        float playerHalf = CylMath.Arc(GameTuning.I.PlayerHalfAng);
        if (e.laserVertical)
        {
            float lo = Mathf.Min(e.laserY, e.laserY + e.laserDir * R), hi = Mathf.Max(e.laserY, e.laserY + e.laserDir * R);
            return Mathf.Abs(CylMath.AngleDiff(p.Theta, e.laserTheta)) < CylMath.Rad(half) + playerHalf && bodyHi >= lo && bodyLo <= hi;
        }
        float along = CylMath.AngleDiff(p.Theta, e.laserTheta) * e.laserDir;
        return along >= -playerHalf && along <= CylMath.Rad(R) + playerHalf && bodyHi >= e.laserY - half && bodyLo <= e.laserY + half;
    }
}
