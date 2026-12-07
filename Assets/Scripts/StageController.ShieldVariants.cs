using UnityEngine;

// Two more ShieldBot soldiers (tinted prefabs ShieldAbsorb / ShieldCharge).
// Absorb: standing still, it soaks up the first shot that hits it from any side, then spins for AbsorbSpinTime. While it
// spins it can't be hurt: shots that meet its shield are soaked up too (up to AbsorbMaxStored kept), shots that meet its back
// just burst on it (not stored).
// It stops facing a random side and fires every kept shot back that way as enemy bolts, then waits for the next hit.
// Charge: stands facing the player with its shield (blocks shots from the front, like the other shield soldiers). When the
// player is on its tier within ChargeRange it winds up, charges along its platform and shoves the player away on contact
// (no damage; the danger is being pushed off the platform). Touching it at any time also shoves the player away.
public partial class StageController
{
    void SpawnShieldVariant(Platform p, float theta, int dir, bool charge)
    {
        var e = new Enemy
        {
            absorb = !charge, charger = charge, theta = theta, y = p.y, plat = p, dir = dir, shieldSide = dir,
            hp = charge ? GameTuning.I.ChargeHp : GameTuning.I.AbsorbHp,
        };
        BuildShieldSoldierMesh(e, charge ? "ShieldCharge" : "ShieldAbsorb");
        enemies.Add(e);
    }

    // Absorb shield: does it soak up this shot? (Then the caller destroys the shot.)
    bool AbsorbCatches(Enemy e, PlayerProjectile pr)
    {
        if (!e.absorb) return false;
        bool idle = e.state == 0;
        if (e.state == 2) return false; // releasing: hittable
        if (e.state == 1 && !(pr.Dir != 0 && -pr.Dir == e.shieldSide)) return true; // spinning, hit on the back: no damage, not stored
        e.stored = Mathf.Min(e.stored + 1, GameTuning.I.AbsorbMaxStored);
        if (idle) { e.state = 1; e.stateTimer = GameTuning.I.AbsorbSpinTime; e.spinAngle = e.shieldSide > 0 ? 0f : 180f; }
        return true;
    }

    void UpdateAbsorbShield(Enemy e, PlayerController player, float dt)
    {
        var g = GameTuning.I;
        Quaternion rot = CylMath.Facing(e.theta, e.shieldSide);
        if (e.state == 1)
        {
            e.spinAngle = Mathf.Repeat(e.spinAngle + g.AbsorbSpinSpeed * dt, 360f);
            e.shieldSide = Mathf.Cos(e.spinAngle * Mathf.Deg2Rad) >= 0f ? 1 : -1; // angle 0 = facing +theta
            rot = CylMath.Facing(e.theta, 1) * Quaternion.Euler(0f, e.spinAngle, 0f);
            if ((e.stateTimer -= dt) <= 0f)
            {
                e.shieldSide = Random.value < 0.5f ? -1 : 1; // stops facing a random side
                rot = CylMath.Facing(e.theta, e.shieldSide);
                e.state = 2; e.stateTimer = 0f;
            }
        }
        else if (e.state == 2 && (e.stateTimer -= dt) <= 0f)
        {
            if (e.stored > 0)
            {
                e.stored--;
                var t = Build.Spawn("EnemyBolt", entityRoot);
                AddShot(new Shot { theta = CylMath.WrapAngle(e.theta + e.shieldSide * CylMath.Arc(0.15f)), y = e.y + 0.85f, dir = e.shieldSide, speed = CylMath.Rad(g.AbsorbBoltSpeed), life = g.EnemyBoltLife, t = t });
                SpawnExplosion(e.theta + e.shieldSide * CylMath.Arc(0.15f), e.y + 0.85f, 0xc084fc, 8);
                e.stateTimer = g.AbsorbReleaseInterval;
            }
            else e.state = 0;
        }
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), rot);
        // Holding shots: the shield glows purple.
        e.shieldMat.color = e.stored > 0 ? GameConstants.Hex(0xc084fc) : e.shieldColor;

        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("You ran out of health colliding with an enemy.");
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
