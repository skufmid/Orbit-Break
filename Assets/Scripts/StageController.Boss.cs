using UnityEngine;

public partial class StageController
{
    class Boss { public float theta, y, vy, speed, stateTimer, jumpTimer, attackElapsed, walkPhase, hoverY; public bool onGround = true, attacking, flying; public int dir = -1, hp, maxHp, attackFired, firstFloor = 1; public Transform t; public Animation anim; public Material core; public Color coreIdle; }

    // Looks: Prefabs/Boss (CubeGolem model: Walk clip, Attack1_Punch while firing; its eye material Boss_Core glows red while attacking)
    // or Prefabs/BossFlying (jets; its Visor glows red).
    void BuildBossMesh(Boss b)
    {
        b.t = Build.Spawn(b.flying ? "BossFlying" : "Boss", entityRoot);
        if (b.flying) b.core = Build.OwnMaterial(b.t, "Visor");
        else
        {
            b.anim = b.t.GetComponentInChildren<Animation>();
            if (b.anim == null || b.anim["Walk"] == null || b.anim["Attack1_Punch"] == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Boss'에 Walk·Attack1_Punch 클립이 있는 Animation이 없습니다.");
            b.anim.Play("Walk");
            b.core = System.Array.Find(Build.Child(b.t, "Model").GetComponentInChildren<Renderer>().materials, m => m.name.StartsWith("Boss_Core"));
            if (b.core == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Boss' 모델에 Boss_Core(눈) 머티리얼이 없습니다.");
        }
        b.coreIdle = b.core.color;
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
    }

    void UpdateBoss(Boss b, PlayerController player, World world, float dt)
    {
        if (b.flying) { UpdateFlyingBoss(b, player, dt); return; }
        if (!b.attacking)
        {
            b.dir = CylMath.AngleDiff(player.Theta, b.theta) >= 0f ? 1 : -1;
            float nextB = CylMath.WrapAngle(b.theta + b.dir * b.speed * dt);
            if (!world.WallBlocks(nextB, b.y, GameTuning.I.BossContactTop)) b.theta = nextB;

            b.jumpTimer -= dt;
            if (b.jumpTimer <= 0f && b.onGround)
            {
                b.vy = GameTuning.I.BossJumpVel;
                b.onGround = false;
                b.jumpTimer = GameTuning.I.BossJumpInterval + Random.value * GameTuning.I.BossJumpRand;
                SoundFX.Jump();
            }

            b.stateTimer -= dt;
            if (b.stateTimer <= 0f)
            {
                b.attacking = true;
                b.attackElapsed = 0f;
                b.attackFired = 0;
                b.firstFloor = Random.value < 0.5f ? 1 : 2;
            }
        }
        else
        {
            // Stopped: fire one random floor both ways, wait 1.2s, then the other floor.
            b.attackElapsed += dt;
            // Upper missile flies one tier above the lower one (HTML 3.55 = 1.15 + its 2.4 gap, now TierSpacing).
            float upper = GameTuning.I.BossMissileLowY + GameConstants.TierSpacing;
            float y1 = b.y + (b.firstFloor == 1 ? GameTuning.I.BossMissileLowY : upper);
            float y2 = b.y + (b.firstFloor == 1 ? upper : GameTuning.I.BossMissileLowY);
            if (b.attackFired == 0 && b.attackElapsed >= GameTuning.I.BossVolley1Time)
            {
                b.attackFired = 1;
                FireBossMissile(b.theta, y1, -1);
                FireBossMissile(b.theta, y1, 1);
                SoundFX.Shoot();
            }
            else if (b.attackFired == 1 && b.attackElapsed >= GameTuning.I.BossVolley2Time)
            {
                b.attackFired = 2;
                FireBossMissile(b.theta, y2, -1);
                FireBossMissile(b.theta, y2, 1);
                SoundFX.Shoot();
            }
            if (b.attackElapsed >= GameTuning.I.BossAttackEnd)
            {
                b.attacking = false;
                b.stateTimer = GameTuning.I.BossAttackInterval + Random.value * GameTuning.I.BossAttackRand;
            }
        }

        b.onGround = world.ResolveVertical(b.theta, ref b.y, ref b.vy, b.y, dt, null, out _);
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, b.dir));
        b.anim.CrossFade(b.attacking ? "Attack1_Punch" : "Walk", 0.15f);
        b.core.color = b.attacking ? GameConstants.Hex(0xf43f5e) : b.coreIdle;

        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) < CylMath.Arc(GameTuning.I.BossContactArc) && player.Y >= b.y - GameTuning.I.BossContactBottom && player.Y <= b.y + GameTuning.I.BossContactTop)
            player.Damage("보스와 충돌해 체력을 모두 소진했습니다.");
    }

    // Flying boss (2-5): hovers at its tier, drifts toward the player at FlyBossSpeed, stops to drop two volleys of bombs.
    void UpdateFlyingBoss(Boss b, PlayerController player, float dt)
    {
        if (!b.attacking)
        {
            float step = CylMath.Rad(GameTuning.I.FlyBossSpeed) * dt;
            float nextF = CylMath.WrapAngle(b.theta + Mathf.Clamp(CylMath.AngleDiff(player.Theta, b.theta), -step, step));
            if (!World.Instance.WallBlocks(nextF, b.y, GameTuning.I.BossContactTop)) b.theta = nextF;
            b.stateTimer -= dt;
            if (b.stateTimer <= 0f) { b.attacking = true; b.attackElapsed = 0f; b.attackFired = 0; }
        }
        else
        {
            b.attackElapsed += dt;
            float spread = GameTuning.I.BombSpreadCells;
            if (b.attackFired == 0 && b.attackElapsed >= GameTuning.I.BombVolley1Time)
            {
                b.attackFired = 1;
                foreach (float c in new[] { -spread, 0f, spread }) DropBomb(b.theta + CylMath.Rad(c), b.y);
                SoundFX.Shoot();
            }
            else if (b.attackFired == 1 && b.attackElapsed >= GameTuning.I.BombVolley2Time)
            {
                b.attackFired = 2;
                foreach (float c in new[] { -spread / 2f, spread / 2f }) DropBomb(b.theta + CylMath.Rad(c), b.y);
                SoundFX.Shoot();
            }
            if (b.attackElapsed >= GameTuning.I.BossAttackEnd)
            {
                b.attacking = false;
                b.stateTimer = GameTuning.I.BossAttackInterval + Random.value * GameTuning.I.BossAttackRand;
            }
        }
        b.walkPhase += dt * 3f;
        b.y = b.hoverY + Mathf.Sin(b.walkPhase) * GameTuning.I.FlyBossBob;
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
        b.core.color = b.attacking ? GameConstants.Hex(0xf43f5e) : b.coreIdle;
        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) < CylMath.Arc(GameTuning.I.BossContactArc) && player.Y >= b.y - GameTuning.I.BossContactBottom && player.Y <= b.y + GameTuning.I.BossContactTop)
            player.Damage("보스와 충돌해 체력을 모두 소진했습니다.");
    }

    // Falls straight down from under the boss; bursts on the first platform (or the ground) it reaches.
    void DropBomb(float theta, float y)
    {
        var t = Build.Spawn("BossBomb", entityRoot);
        AddShot(new Shot { theta = CylMath.WrapAngle(theta), y = y - 0.3f, dir = 1, speed = GameTuning.I.BombSpeed, life = 10f, bomb = true, t = t });
    }

    void FireBossMissile(float theta, float y, int dir)
    {
        var t = Build.Spawn("BossMissile", entityRoot);
        AddShot(new Shot { theta = CylMath.WrapAngle(theta + dir * CylMath.Arc(0.22f)), y = y, dir = dir, speed = CylMath.Rad(GameTuning.I.BossMissileSpeed), life = GameTuning.I.BossMissileLife, missile = true, t = t });
    }
}
