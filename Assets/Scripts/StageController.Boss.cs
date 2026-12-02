using UnityEngine;

public partial class StageController
{
    class Boss { public float theta, y, vy, speed, stateTimer, jumpTimer, attackElapsed, walkPhase, hoverY; public bool onGround = true, attacking, flying; public int dir = -1, hp, maxHp, attackFired, firstFloor = 1; public Transform t, legL, legR; public Material core; }

    // createBossMesh. Boss always uses rotation.y = theta (no flip) -> Facing(theta, +1); same axis mapping.
    void BuildBossMesh(Boss b)
    {
        b.t = new GameObject("Boss").transform;
        b.t.SetParent(entityRoot, false);
        var armor = Build.Lit(GameConstants.Hex(0x9f1239), 0.3f, 0.65f);
        var dark = Build.Lit(GameConstants.Hex(0x0f172a), 0.45f, 0.7f);
        var pod = Build.Lit(GameConstants.Hex(0xf43f5e), 0.35f, 0.6f);
        b.core = Build.Unlit(GameConstants.Hex(0xfef08a));
        b.legL = Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 0.5f, -0.42f), new Vector3(0.52f, 1.0f, 0.46f), dark, "LegL").transform;
        b.legR = Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 0.5f, 0.42f), new Vector3(0.52f, 1.0f, 0.46f), dark, "LegR").transform;
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.8f, 0), new Vector3(0.95f, 1.6f, 1.45f), armor, "LowerBody");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f, -0.92f), new Vector3(0.5f, 0.45f, 0.42f), pod, "Pod1L");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f, 0.92f), new Vector3(0.5f, 0.45f, 0.42f), pod, "Pod1R");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 3.45f, 0), new Vector3(1.0f, 1.7f, 1.65f), dark, "UpperBody");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f + GameConstants.TierSpacing, -1.02f), new Vector3(0.52f, 0.48f, 0.46f), pod, "Pod2L");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 1.15f + GameConstants.TierSpacing, 1.02f), new Vector3(0.52f, 0.48f, 0.46f), pod, "Pod2R");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 4.64f, 0), new Vector3(0.85f, 0.72f, 1.0f), armor, "Head");
        Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, 4.66f, 0), new Vector3(0.88f, 0.22f, 0.75f), b.core, "Visor");
        if (b.flying) // jet flames under both feet
        {
            var flame = Build.Unlit(GameConstants.Hex(0xf97316));
            var glow = Build.UnlitTransparent(GameConstants.Hex(0xfbbf24, 0.45f));
            foreach (float z in new[] { -0.42f, 0.42f })
            {
                Build.Prim(PrimitiveType.Cube, b.t, new Vector3(0, -0.15f, z), new Vector3(0.34f, 0.3f, 0.3f), flame, "Jet");
                Build.Prim(PrimitiveType.Sphere, b.t, new Vector3(0, -0.4f, z), new Vector3(0.45f, 0.7f, 0.45f), glow, "JetGlow");
            }
        }
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
    }

    void UpdateBoss(Boss b, PlayerController player, World world, float dt)
    {
        if (b.flying) { UpdateFlyingBoss(b, player, dt); return; }
        if (!b.attacking)
        {
            b.dir = CylMath.AngleDiff(player.Theta, b.theta) >= 0f ? 1 : -1;
            float nextB = CylMath.WrapAngle(b.theta + b.dir * b.speed * dt);
            if (!world.WallBlocks(nextB, b.y, GameConstants.BossContactTop)) b.theta = nextB;
            b.walkPhase += dt * 8f;

            b.jumpTimer -= dt;
            if (b.jumpTimer <= 0f && b.onGround)
            {
                b.vy = GameConstants.BossJumpVel;
                b.onGround = false;
                b.jumpTimer = GameConstants.BossJumpInterval + Random.value * GameConstants.BossJumpRand;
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
            b.walkPhase = 0f;
            b.attackElapsed += dt;
            // Upper missile flies one tier above the lower one (HTML 3.55 = 1.15 + its 2.4 gap, now TierSpacing).
            float upper = GameConstants.BossMissileLowY + GameConstants.TierSpacing;
            float y1 = b.y + (b.firstFloor == 1 ? GameConstants.BossMissileLowY : upper);
            float y2 = b.y + (b.firstFloor == 1 ? upper : GameConstants.BossMissileLowY);
            if (b.attackFired == 0 && b.attackElapsed >= GameConstants.BossVolley1Time)
            {
                b.attackFired = 1;
                FireBossMissile(b.theta, y1, -1);
                FireBossMissile(b.theta, y1, 1);
                SoundFX.Shoot();
            }
            else if (b.attackFired == 1 && b.attackElapsed >= GameConstants.BossVolley2Time)
            {
                b.attackFired = 2;
                FireBossMissile(b.theta, y2, -1);
                FireBossMissile(b.theta, y2, 1);
                SoundFX.Shoot();
            }
            if (b.attackElapsed >= GameConstants.BossAttackEnd)
            {
                b.attacking = false;
                b.stateTimer = GameConstants.BossAttackInterval + Random.value * GameConstants.BossAttackRand;
            }
        }

        b.onGround = world.ResolveVertical(b.theta, ref b.y, ref b.vy, b.y, dt, false, out _);
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
        float swing = Mathf.Sin(b.walkPhase) * 0.4f * Mathf.Rad2Deg;
        b.legL.localRotation = Quaternion.Euler(swing, 0, 0);
        b.legR.localRotation = Quaternion.Euler(-swing, 0, 0);
        b.core.color = GameConstants.Hex(b.attacking ? 0xf43f5e : 0xfef08a);

        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) < CylMath.Arc(GameConstants.BossContactArc) && player.Y >= b.y - GameConstants.BossContactBottom && player.Y <= b.y + GameConstants.BossContactTop)
            player.Damage("보스와 충돌해 체력을 모두 소진했습니다.");
    }

    // Flying boss (2-4): hovers at its tier, drifts toward the player at FlyBossSpeed, stops to drop two volleys of bombs.
    void UpdateFlyingBoss(Boss b, PlayerController player, float dt)
    {
        if (!b.attacking)
        {
            float step = CylMath.Rad(GameConstants.FlyBossSpeed) * dt;
            float nextF = CylMath.WrapAngle(b.theta + Mathf.Clamp(CylMath.AngleDiff(player.Theta, b.theta), -step, step));
            if (!World.Instance.WallBlocks(nextF, b.y, GameConstants.BossContactTop)) b.theta = nextF;
            b.stateTimer -= dt;
            if (b.stateTimer <= 0f) { b.attacking = true; b.attackElapsed = 0f; b.attackFired = 0; }
        }
        else
        {
            b.attackElapsed += dt;
            float spread = GameConstants.BombSpreadCells;
            if (b.attackFired == 0 && b.attackElapsed >= GameConstants.BombVolley1Time)
            {
                b.attackFired = 1;
                foreach (float c in new[] { -spread, 0f, spread }) DropBomb(b.theta + CylMath.Rad(c), b.y);
                SoundFX.Shoot();
            }
            else if (b.attackFired == 1 && b.attackElapsed >= GameConstants.BombVolley2Time)
            {
                b.attackFired = 2;
                foreach (float c in new[] { -spread / 2f, spread / 2f }) DropBomb(b.theta + CylMath.Rad(c), b.y);
                SoundFX.Shoot();
            }
            if (b.attackElapsed >= GameConstants.BossAttackEnd)
            {
                b.attacking = false;
                b.stateTimer = GameConstants.BossAttackInterval + Random.value * GameConstants.BossAttackRand;
            }
        }
        b.walkPhase += dt * 3f;
        b.y = b.hoverY + Mathf.Sin(b.walkPhase) * GameConstants.FlyBossBob;
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
        b.core.color = GameConstants.Hex(b.attacking ? 0xf43f5e : 0xfef08a);
        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) < CylMath.Arc(GameConstants.BossContactArc) && player.Y >= b.y - GameConstants.BossContactBottom && player.Y <= b.y + GameConstants.BossContactTop)
            player.Damage("보스와 충돌해 체력을 모두 소진했습니다.");
    }

    // Falls straight down from under the boss; bursts on the first platform (or the ground) it reaches.
    void DropBomb(float theta, float y)
    {
        var t = new GameObject("BossBomb").transform;
        t.SetParent(entityRoot, false);
        Build.Prim(PrimitiveType.Sphere, t, Vector3.zero, Vector3.one * 0.42f, missileMat, "Body");
        Build.Prim(PrimitiveType.Cube, t, new Vector3(0, 0.26f, 0), new Vector3(0.14f, 0.16f, 0.14f), tipMat, "Fuse");
        AddShot(new Shot { theta = CylMath.WrapAngle(theta), y = y - 0.3f, dir = 1, speed = GameConstants.BombSpeed, life = 10f, bomb = true, t = t });
    }

    void FireBossMissile(float theta, float y, int dir)
    {
        var t = new GameObject("BossMissile").transform;
        t.SetParent(entityRoot, false);
        Build.Prim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.24f, 0.24f, 0.55f), missileMat, "Body");
        Build.Prim(PrimitiveType.Cube, t, new Vector3(0, 0, 0.32f), new Vector3(0.18f, 0.18f, 0.2f), tipMat, "Tip");
        AddShot(new Shot { theta = CylMath.WrapAngle(theta + dir * CylMath.Arc(0.22f)), y = y, dir = dir, speed = CylMath.Rad(GameConstants.BossMissileSpeed), life = GameConstants.BossMissileLife, missile = true, t = t });
    }
}
