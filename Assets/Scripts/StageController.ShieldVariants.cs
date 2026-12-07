using UnityEngine;

// Two more ShieldBot soldiers (tinted prefabs ShieldAbsorb / ShieldCharge).
// Reflect (LevelEnemyType.ShieldAbsorb, kept for old levels): turns its shield to the side a shot is coming from like the
// Smart soldier (ShieldSmartTurnLead), and a shot meeting the shield is sent straight back: the same projectile, reversed
// (PlayerProjectile.Reflect), so it can come back at the player like any returning shot. The shield thrusts out toward that
// side for ReflectPoseTime. Shots on its back hurt it.
// Charge: stands facing the player with its shield (blocks shots from the front, like the other shield soldiers). When the
// player is on its tier within ChargeRange it winds up, charges along its platform and shoves the player away on contact
// (no damage; the danger is being pushed off the platform). Touching it at any time also shoves the player away.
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
        e.stateTimer = GameTuning.I.ReflectPoseTime;
        ShotHitFx(pr.Theta, pr.Y, -pr.Dir, 0, GameConstants.Hex(0x93c5fd));
        SoundFX.EnemyHit();
        return true;
    }

    void UpdateReflectShield(Enemy e, PlayerController player, float dt)
    {
        UpdateShieldSoldier(e, player, dt); // smart turning, placement, amber turn flash, contact damage
        // Thrust: the shield pushes out toward its side and swells, easing back over ReflectPoseTime.
        var g = GameTuning.I;
        float f = e.stateTimer > 0f ? (e.stateTimer -= dt) / g.ReflectPoseTime : 0f;
        f = Mathf.Clamp01(f);
        e.shieldT.localScale = e.shieldScale0 * (1f + 0.3f * f);
        e.shieldT.localPosition = e.shieldPos0 + e.shieldT.parent.InverseTransformVector(CylMath.Tangent(e.theta) * e.shieldSide * g.ReflectPush * f);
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
            if (sameTier && e.cooldown <= 0f && Mathf.Abs(toPlayer) <= CylMath.Rad(g.ChargeRange)) { e.state = 1; e.stateTimer = g.ChargeTellTime; }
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
            SoundFX.EnemyHit();
        }

        PlaceShieldSoldier(e);
        e.shieldMat.color = e.state >= 1 ? GameConstants.Hex(0xfbbf24) : e.shieldColor; // amber while winding up and charging
    }
}
