using UnityEngine;

// Shield soldier: a shield on one theta side blocks every player shot arriving from that side (the shot is destroyed).
// Both stand still. Idle keeps its side. Smart covers the player's side, but turns to a side a shot will reach within
// ShieldSmartTurnLead seconds (and keeps its side when shots are due from both sides).
public partial class StageController
{
    void SpawnShieldSoldier(Platform p, bool smart, float theta, int dir, int side)
    {
        var e = new Enemy
        {
            shield = true, smart = smart, theta = theta, y = p.y, plat = p, dir = dir, shieldSide = side,
            hp = GameConstants.ShieldHp,
        };
        BuildShieldSoldierMesh(e);
        enemies.Add(e);
    }

    // Removes the same-tier platform next to the soldier's on its (initial) shield side, so the player has to come at it
    // from the open side. Called after the wave's index-based spawns, which never use a tier-3 platform in 1-1/1-2.
    static void RemoveShieldSideNeighbour(Platform own, int side)
    {
        var best = NeighbourOnTier(World.Instance.Platforms, own, side);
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
    // A vertical shot (Dir 0, after a mirror) comes from above/below and is never blocked.
    static bool ShieldBlocks(Enemy e, PlayerProjectile pr) => e.shield && -pr.Dir == e.shieldSide;

    // Seconds until the soonest player shot on the soldier's hit band reaches it from each theta side
    // (minus = arriving on the -theta side, i.e. moving +theta). Shots wrap the ring, so distance is measured along travel.
    static void ShieldArrivals(Enemy e, out float minus, out float plus)
    {
        minus = plus = float.MaxValue;
        float speed = CylMath.Rad(GameConstants.ProjSpeed);
        foreach (var pr in PlayerProjectile.All)
        {
            if (pr.HitTargets.Contains(e) || pr.Dir == 0) continue; // already hit it (piercing shots never hit twice) / vertical: shields ignore it
            if (Mathf.Abs(pr.Y - (e.y + GameConstants.EnemyHitCenterY)) >= GameConstants.ProjRadius + GameConstants.EnemyHitHalfY) continue;
            float t = Mathf.Repeat(CylMath.AngleDiff(e.theta, pr.Theta) * pr.Dir, Mathf.PI * 2f) / speed;
            if (pr.Dir > 0) minus = Mathf.Min(minus, t); else plus = Mathf.Min(plus, t);
        }
    }

    void UpdateShieldSoldier(Enemy e, PlayerController player, float dt)
    {
        if (e.smart)
        {
            // Stands still. Covers a side a shot will reach within ShieldSmartTurnLead; with shots due from both sides it
            // keeps its side; otherwise it covers the player's side (shortest way round).
            ShieldArrivals(e, out float minus, out float plus);
            bool m = minus <= GameConstants.ShieldSmartTurnLead, pl = plus <= GameConstants.ShieldSmartTurnLead;
            float toPlayer = CylMath.AngleDiff(player.Theta, e.theta);
            // Once shots were due from both sides, hold until the open side is clear, so blocking the first one never turns it.
            if (m && pl) e.shieldHold = true; else if (!(e.shieldSide < 0 ? pl : m)) e.shieldHold = false;
            int want = e.shieldHold ? e.shieldSide : m ? -1 : pl ? 1 : Mathf.Abs(toPlayer) > 0.01f ? (toPlayer > 0f ? 1 : -1) : e.shieldSide;
            if (want != e.shieldSide) { e.shieldSide = want; e.turnTimer = GameConstants.ShieldTurnFlash; }
            e.dir = e.shieldSide; // faces its shield
            e.turnTimer -= dt;
        }

        PlaceShieldSoldier(e);
        // Turning tell: the shield flashes amber right after it flips.
        e.shieldMat.color = GameConstants.Hex(e.turnTimer > 0f ? 0xfbbf24 : 0x3b82f6);

        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
    }
}
