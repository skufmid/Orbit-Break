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
            hp = GameTuning.I.ShieldHp,
        };
        BuildShieldSoldierMesh(e, e.smart ? "ShieldSoldierSmart" : "ShieldSoldierIdle");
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

    // Look: Prefabs/ShieldSoldierIdle / ShieldSoldierSmart / ShieldAbsorb / ShieldCharge / ShieldPush (ShieldBot model, shield held in
    // front in its Idle clip). The code turns the soldier to face its shield side; the reflect soldier flashes its shield amber when it sends a shot back.
    void BuildShieldSoldierMesh(Enemy e, string prefab)
    {
        e.t = Build.Spawn(prefab, entityRoot);
        e.t.localScale = Vector3.one * GameTuning.I.ShieldSoldierScale; // look only; hit/contact unchanged
        e.shieldT = Build.Child(e.t, "Model/Mon_ShieldBot_Shield");
        e.shieldT.localScale *= GameTuning.I.ShieldScale;
        // The shield mesh is skinned to this bone (moving the renderer's own transform shows nothing); the clips pose it every frame.
        e.spineBone = Build.Child(e.t, "Model/Mon_ShieldBot_Rig/root/pelvis/spine");
        e.armBone = Build.Child(e.spineBone, "upperarm_L");
        e.shieldBone = Build.Child(e.armBone, "forearm_L/shield");
        e.shieldMat = e.shieldT.GetComponent<Renderer>().material;
        e.shieldColor = e.shieldMat.color;
        var anim = Build.Child(e.t, "Model").GetComponent<Animation>();
        if (anim == null || anim["Idle"] == null) throw new MissingReferenceException("[OrbitBreaker] 방패병 프리팹에 Idle 클립이 있는 Animation이 없습니다.");
        anim.Play("Idle");
        anim["Idle"].time = Random.value * anim["Idle"].length; // desync soldiers
        PlaceShieldSoldier(e);
    }

    // Idle soldier -> Smart (behaviour and the Smart prefab's look), e.g. falling off its broken platform. Its side, HP and
    // position stay; the old model goes (and its cached hit-flash renderers with it).
    void BecomeSmart(Enemy e)
    {
        e.smart = true;
        e.thrustT = 0f;
        hitFeels.Remove(e);
        Destroy(e.t.gameObject);
        BuildShieldSoldierMesh(e, "ShieldSoldierSmart");
    }

    // Faces the shield side (the shield is in front of the model), so e.dir only matters for Smart's own bookkeeping.
    void PlaceShieldSoldier(Enemy e) =>
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.shieldSide));

    // A shot moving +theta arrives on the soldier's -theta side.
    // A vertical shot (Dir 0, after a mirror) comes from above/below and is never blocked.
    static bool ShieldBlocks(Enemy e, PlayerProjectile pr) => (e.shield || e.charger || e.pusher) && -pr.Dir == e.shieldSide;

    // Block / reflect pose: the shield thrusts out toward its side by `push` and swells, easing back over `time`.
    static void StartShieldThrust(Enemy e, float time, float push) { e.thrustT = e.thrustTime = time; e.thrustPush = push; }

    static void ShieldThrust(Enemy e, float dt) { if (e.thrustT > 0f) e.thrustT -= dt; }

    // After the Animation component has posed the bones for this frame: push the shield bone out on top of the clip's pose.
    void LateUpdate()
    {
        foreach (var e in enemies)
        {
            if (e.shieldBone == null || e.thrustT <= 0f) continue;
            ShieldThrustPose(e.t, e.spineBone, e.armBone, e.shieldBone, Mathf.Clamp01(e.thrustT / e.thrustTime), e.thrustPush);
        }
    }

    // Push-block pose at strength f (0..1) on top of the clip's pose, in the soldier's frame (root forward = shield side):
    // the spine leans forward ShieldThrustLean degrees (arms and shield go with it), the shield arm swings (and its shoulder drives forward) so the shield
    // comes ShieldThrustCenter of the way to the body's centre line and `push` further forward, and the shield swells 1.3x.
    public static void ShieldThrustPose(Transform root, Transform spine, Transform arm, Transform shield, float f, float push)
    {
        var g = GameTuning.I;
        spine.rotation = Quaternion.AngleAxis(g.ShieldThrustLean * f, root.right) * spine.rotation; // +angle about right tips the top forward
        Vector3 side = Vector3.Dot(shield.position - spine.position, root.right) * root.right;
        Vector3 target = shield.position - side * (g.ShieldThrustCenter * f) + root.forward * (push * f);
        Quaternion facing = shield.rotation; // leaned with the body; the arm's swing must not twist it
        arm.rotation = Quaternion.FromToRotation(shield.position - arm.position, target - arm.position) * arm.rotation; // the forearm follows
        arm.position += target - shield.position; // the arm is nearly straight: what the swing can't reach, the shoulder drives forward
        shield.rotation = facing;
        shield.localScale *= 1f + 0.3f * f;
    }

    // Seconds until the soonest player shot on the hit band of a body with feet at y reaches it from each theta side
    // (minus = arriving on the -theta side, i.e. moving +theta). Shots wrap the ring, so distance is measured along travel.
    static void ShotArrivals(Enemy e, float y, out float minus, out float plus)
    {
        minus = plus = float.MaxValue;
        float speed = CylMath.Rad(GameTuning.I.ProjSpeed);
        foreach (var pr in PlayerProjectile.All)
        {
            if (pr.HitTargets.Contains(e) || pr.Dir == 0) continue; // already hit it (piercing shots never hit twice) / vertical: shields ignore it
            if (Mathf.Abs(pr.Y - (y + GameTuning.I.EnemyHitCenterY)) >= GameTuning.I.ProjRadius + GameTuning.I.EnemyHitHalfY) continue;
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
            ShotArrivals(e, e.y, out float minus, out float plus);
            bool m = minus <= GameTuning.I.ShieldSmartTurnLead, pl = plus <= GameTuning.I.ShieldSmartTurnLead;
            float toPlayer = CylMath.AngleDiff(player.Theta, e.theta);
            // Once shots were due from both sides, hold until the open side is clear, so blocking the first one never turns it.
            if (m && pl) e.shieldHold = true; else if (!(e.shieldSide < 0 ? pl : m)) e.shieldHold = false;
            int want = e.shieldHold ? e.shieldSide : m ? -1 : pl ? 1 : Mathf.Abs(toPlayer) > 0.01f ? (toPlayer > 0f ? 1 : -1) : e.shieldSide;
            if (want != e.shieldSide) { e.shieldSide = want; SoundFX.ShieldTurn(e.theta, e.y); } // turning has no flash
            e.dir = e.shieldSide; // faces its shield
        }

        // Falls when nothing holds it (its yellow platform broke, 2-2); a plain (Idle) soldier turns Smart the moment it drops.
        if (World.Instance.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, null, out var landedOn)) { if (landedOn != null) e.plat = landedOn; }
        else if (!e.smart) BecomeSmart(e);

        PlaceShieldSoldier(e);
        ShieldThrust(e, dt);
        // Reflect soldier: the shield flashes amber for ShieldTurnFlash after it sends a shot back (ShieldReflects).
        if (e.turnTimer > 0f) e.turnTimer -= dt;
        e.shieldMat.color = e.turnTimer > 0f ? GameConstants.Hex(0xfbbf24) : e.shieldColor;

        if (TouchesPlayer(e.theta, e.y, player)) ContactHit(e, player);
    }
}
