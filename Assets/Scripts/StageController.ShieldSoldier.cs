using UnityEngine;

// Shield soldier: a shield on one theta side blocks every player shot arriving from that side (the shot is destroyed).
// Idle keeps its side and stands still. Smart patrols its platform and, when a shot comes at its open side while the
// shielded side is clear, turns the shield there ShieldTurnDelay later (cancelled if both sides become threatened).
public partial class StageController
{
    void SpawnShieldSoldier(Platform p, bool smart)
    {
        float theta = CylMath.CellToTheta(p.startCell + p.lengthCells / 2);
        const int side = GameConstants.ShieldStartSide;
        RemoveShieldSideNeighbour(p, side);
        var e = new Enemy
        {
            shield = true, smart = smart, theta = theta, y = p.y, plat = p, dir = side, shieldSide = side,
            hp = GameConstants.ShieldHp, speed = CylMath.Rad(GameConstants.ShieldSmartSpeed),
        };
        BuildShieldSoldierMesh(e);
        enemies.Add(e);
    }

    // Removes the same-tier platform next to the soldier's on its (initial) shield side, so the player has to come at it
    // from the open side. Called after the wave's index-based spawns, which never use a tier-3 platform in 1-1/1-2.
    static void RemoveShieldSideNeighbour(Platform own, int side)
    {
        var best = NeighbourOnTier(World.Instance, own, side);
        if (best == null) return;
        World.Instance.Platforms.Remove(best);
        Destroy(best.mesh);
    }

    // Armoured soldier (Idle slate, Smart teal) with a tall blue shield slab on its shield side.
    void BuildShieldSoldierMesh(Enemy e)
    {
        e.t = new GameObject(e.smart ? "ShieldSoldierSmart" : "ShieldSoldierIdle").transform;
        e.t.SetParent(entityRoot, false);
        var body = Build.Lit(GameConstants.Hex(e.smart ? 0x0f766e : 0x64748b), 0.4f, 0.5f);
        var dark = Build.Lit(GameConstants.Hex(0x1e293b));
        var visor = Build.Unlit(GameConstants.Hex(e.smart ? 0x5eead4 : 0xfde68a));
        e.shieldMat = Build.Lit(GameConstants.Hex(0x3b82f6), 0.25f, 0.7f);
        e.legL = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.2f, -0.12f), new Vector3(0.22f, 0.4f, 0.2f), dark, "LegL").transform;
        e.legR = Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.2f, 0.12f), new Vector3(0.22f, 0.4f, 0.2f), dark, "LegR").transform;
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 0.75f, 0), new Vector3(0.5f, 0.7f, 0.55f), body, "Body");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0, 1.28f, 0), new Vector3(0.44f, 0.38f, 0.44f), dark, "Helmet");
        Build.Prim(PrimitiveType.Cube, e.t, new Vector3(0.06f, 1.3f, 0), new Vector3(0.4f, 0.1f, 0.46f), visor, "Visor");
        e.shieldT = Build.Prim(PrimitiveType.Cube, e.t, Vector3.zero, new Vector3(0.75f, 1.35f, 0.2f), e.shieldMat, "Shield").transform;
        PlaceShieldSoldier(e);
    }

    void PlaceShieldSoldier(Enemy e)
    {
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        e.shieldT.localPosition = new Vector3(0.1f, 0.72f, 0.42f * e.shieldSide * e.dir); // local +Z = facing dir
    }

    // A shot moving +theta arrives on the soldier's -theta side.
    static bool ShieldBlocks(Enemy e, PlayerProjectile pr) => e.shield && -pr.Dir == e.shieldSide;

    // Bit 1 = shot incoming on the -theta side, bit 2 = on the +theta side.
    int ShieldThreats(Enemy e)
    {
        int mask = 0;
        foreach (var pr in PlayerProjectile.All)
        {
            if (pr.HitTargets.Contains(e)) continue; // already hit it; piercing shots never hit twice
            if (Mathf.Abs(pr.Y - (e.y + GameConstants.EnemyHitCenterY)) >= GameConstants.ProjRadius + GameConstants.EnemyHitHalfY) continue;
            float ahead = CylMath.AngleDiff(e.theta, pr.Theta) * pr.Dir; // > 0: the soldier is ahead of the shot
            if (ahead > 0f && ahead <= CylMath.Rad(GameConstants.ShieldThreatCells)) mask |= pr.Dir > 0 ? 1 : 2;
        }
        return mask;
    }

    void UpdateShieldSoldier(Enemy e, PlayerController player, float dt)
    {
        if (e.smart)
        {
            float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
            if (!e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) e.dir *= -1;
            else e.theta = next;
            e.walkPhase += dt * 10f;
            float swing = Mathf.Sin(e.walkPhase) * 0.45f * Mathf.Rad2Deg;
            e.legL.localRotation = Quaternion.Euler(swing, 0, 0);
            e.legR.localRotation = Quaternion.Euler(-swing, 0, 0);

            int threats = ShieldThreats(e);
            // A shot just blocked still counts as an attack on the shielded side, so a two-sided volley never turns it.
            if (e.blockMemory > 0f) { e.blockMemory -= dt; threats |= e.shieldSide < 0 ? 1 : 2; }
            bool minus = (threats & 1) != 0, plus = (threats & 2) != 0;
            bool shieldedThreat = e.shieldSide < 0 ? minus : plus, openThreat = e.shieldSide < 0 ? plus : minus;
            if (e.turnTimer > 0f)
            {
                if (minus && plus) e.turnTimer = 0f; // attacked from both sides: keep the shield where it is
                else if ((e.turnTimer -= dt) <= 0f) e.shieldSide = e.turnTo;
            }
            else if (openThreat && !shieldedThreat)
            {
                e.turnTo = -e.shieldSide;
                e.turnTimer = GameConstants.ShieldTurnDelay;
            }
        }

        PlaceShieldSoldier(e);
        // Turning tell: the shield blinks amber during the delay.
        bool blink = e.turnTimer > 0f && Mathf.Repeat(Time.time * 8f, 1f) < 0.5f;
        e.shieldMat.color = GameConstants.Hex(blink ? 0xfbbf24 : 0x3b82f6);

        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
    }
}
