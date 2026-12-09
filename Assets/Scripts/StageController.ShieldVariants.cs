using UnityEngine;

// Two more ShieldBot soldiers (tinted prefabs ShieldAbsorb / ShieldCharge).
// Reflect (LevelEnemyType.ShieldAbsorb, kept for old levels): turns its shield to the side a shot is coming from like the
// Smart soldier (ShieldSmartTurnLead), and a shot meeting the shield is sent straight back: the same projectile, reversed
// (PlayerProjectile.Reflect), so it can come back at the player like any returning shot. The shield thrusts out toward that
// side for ReflectPoseTime. Shots on its back hurt it.
// Charge: stands facing the player with its shield (blocks shots from the front, like the other shield soldiers). When the
// player is on its tier within ChargeRange it winds up, charges along its platform and shoves the player away on contact
// (no damage; the danger is being pushed off the platform). Touching it at any time also shoves the player away.
// Push (LevelEnemyType.ShieldPush, blue prefab ShieldPush): keeps walking with its shield in front (PushWalkSpeed): toward
// the player when they are on its tier, else back and forth along its platform (turning at its ends and at walls), playing the model's Walk clip (Idle while it waits). Touching
// it never hurts: the player is slid PushCells away over PushTime (pushed off the platform if that is where it leads).
public partial class StageController
{
    void SpawnShieldVariant(Platform p, float theta, int dir, bool charge)
    {
        var e = new Enemy
        {
            absorb = !charge, smart = !charge, charger = charge, theta = theta, y = p.y, plat = p, dir = dir, shieldSide = dir,
            hp = charge ? GameTuning.I.ChargeHp : GameTuning.I.AbsorbHp,
        };
        BuildShieldSoldierMesh(e, charge ? "ShieldCharge" : "ShieldAbsorb");
        enemies.Add(e);
    }

    // Reflect shield: a horizontal shot meeting its shield bounces back (same projectile); true = reflected, the caller skips it.
    bool ShieldReflects(Enemy e, PlayerProjectile pr)
    {
        if (!e.absorb || pr.Dir == 0 || -pr.Dir != e.shieldSide) return false;
        pr.Reflect();
        pr.HitTargets.Add(e); // leaving through its body must not count as a hit on its back
        StartShieldThrust(e, GameTuning.I.ReflectPoseTime, GameTuning.I.ReflectPush);
        e.turnTimer = GameTuning.I.ShieldTurnFlash; // the shield flashes (UpdateShieldSoldier)
        ShotHitFx(pr.Theta, pr.Y, -pr.Dir, 0, GameConstants.Hex(0x93c5fd));
        SoundFX.ShieldBlock(e.theta, e.y);
        return true;
    }

    void UpdateChargeShield(Enemy e, PlayerController player, World world, float dt)
    {
        var g = GameTuning.I;
        float toPlayer = CylMath.AngleDiff(player.Theta, e.theta);
        bool sameTier = Mathf.Abs(player.Y - e.y) < 1f;
        if (e.cooldown > 0f) e.cooldown -= dt;
        if (e.state == 0)
        {
            if (Mathf.Abs(toPlayer) > 0.01f) e.shieldSide = toPlayer > 0f ? 1 : -1; // faces the player
            if (sameTier && e.cooldown <= 0f && Mathf.Abs(toPlayer) <= CylMath.Rad(g.ChargeRange)) { e.state = 1; e.stateTimer = g.ChargeTellTime; e.thrustT = 0f; SoundFX.ShieldCharge(e.theta, e.y); } // the wind-up cuts a block thrust short; the sound holds the tell, then the dash
        }
        else if (e.state == 1 && (e.stateTimer -= dt) <= 0f) { e.state = 2; e.chargeLeft = CylMath.Rad(g.ChargeDistance); }
        else if (e.state == 2)
        {
            float step = CylMath.Rad(g.ChargeSpeed) * dt;
            float next = CylMath.WrapAngle(e.theta + e.shieldSide * step);
            bool stop = (e.chargeLeft -= step) <= 0f || world.WallBlocks(next, e.y)
                || (!e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false));
            if (!stop) e.theta = next;
            if (stop || TouchesPlayer(e.theta, e.y, player)) { e.state = 0; e.cooldown = g.ChargeCooldown; }
        }

        if (TouchesPlayer(e.theta, e.y, player) && !player.BeingPushed)
        {
            player.Push(Mathf.Abs(toPlayer) > 0.001f ? (toPlayer > 0f ? 1 : -1) : e.shieldSide, g.ChargePushCells, g.ChargePushTime);
            SpawnExplosion(player.Theta, player.Y + 0.8f, 0xfbbf24, 10);
            SoundFX.ShieldAttack(e.theta, e.y);
        }

        PlaceShieldSoldier(e);
        ShieldThrust(e, dt);
        e.shieldMat.color = e.state >= 1 ? GameConstants.Hex(0xfbbf24) : e.shieldColor; // amber while winding up and charging
    }

    void SpawnPushShield(Platform p, float theta, int dir)
    {
        var e = new Enemy { pusher = true, theta = theta, y = p.y, plat = p, dir = dir, shieldSide = dir, hp = GameTuning.I.PushHp };
        BuildShieldSoldierMesh(e, "ShieldPush");
        e.anim = Build.Child(e.t, "Model").GetComponent<Animation>();
        if (e.anim["Walk"] == null) throw new MissingReferenceException("[OrbitBreaker] 미는 방패병 프리팹에 Walk 클립이 없습니다.");
        e.anim["Walk"].wrapMode = WrapMode.Loop;
        e.anim["Walk"].speed = GameTuning.I.PushWalkAnimSpeed;
        e.anim.Play("Walk");
        enemies.Add(e);
    }

    // ShieldBot Walk (1.33 s loop at 30 fps): right foot down at 0.23 s, left at 0.87 s.
    static readonly float[] ShieldWalkSteps = { 0.175f, 0.65f };

    void UpdatePushShield(Enemy e, PlayerController player, World world, float dt)
    {
        var g = GameTuning.I;
        float toPlayer = CylMath.AngleDiff(player.Theta, e.theta);
        bool sameTier = Mathf.Abs(player.Y - e.y) < 1f;
        int side = e.shieldSide;
        if (sameTier && Mathf.Abs(toPlayer) > 0.01f) e.shieldSide = toPlayer > 0f ? 1 : -1; // heads for the player on its tier

        float next = CylMath.WrapAngle(e.theta + e.shieldSide * CylMath.Rad(g.PushWalkSpeed) * dt);
        bool blocked = world.WallBlocks(next, e.y) || (!e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false));
        if (!blocked) e.theta = next;
        else if (!sameTier) e.shieldSide = -e.shieldSide; // patrol: turn at the platform end / a wall (chasing: wait there)
        if (e.shieldSide != side) SoundFX.ShieldTurn(e.theta, e.y);
        e.dir = e.shieldSide;
        string clip = blocked ? "Idle" : "Walk"; // walks while it moves, stands (Idle) waiting at a platform end / wall
        if (!e.anim.IsPlaying(clip)) e.anim.CrossFade(clip, 0.2f);
        if (FootLanded(e.anim, clip, clip == "Walk" ? ShieldWalkSteps : null, SoundFX.ShieldStepLead, ref e.stepClip, ref e.stepPhase))
            SoundFX.ShieldStep(e.theta, e.y);

        if (TouchesPlayer(e.theta, e.y, player) && !player.BeingPushed)
        {
            player.Push(Mathf.Abs(toPlayer) > 0.001f ? (toPlayer > 0f ? 1 : -1) : e.shieldSide, g.PushCells, g.PushTime); // no damage
            StartShieldThrust(e, g.BlockPoseTime, g.BlockPush);
            SpawnExplosion(player.Theta, player.Y + 0.8f, 0x38bdf8, 10);
            SoundFX.ShieldAttack(e.theta, e.y);
        }

        PlaceShieldSoldier(e);
        ShieldThrust(e, dt);
    }
}
