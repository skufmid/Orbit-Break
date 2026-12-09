using UnityEngine;

public partial class StageController
{
    class Boss { public float theta, y, vy, speed, stateTimer, attackElapsed, walkPhase, hoverY, chargeLeft; public bool onGround = true, attacking, flying, charging, nextCharge = true; public int dir = -1, hp, maxHp, attackFired; public Transform t, head; public Animation anim; public Material core; public Color coreIdle; public float stepLeft, turnCd, dashFrom, dashTo; public int stepFoot, lastDir, hitsSince; public string stepClip; public float stepPhase = -1f; }

    // Looks: Prefabs/Boss (CubeGolem model: Walk, Attack3_Stomp = charge tell, Run = charge, Attack1_Punch = missiles; its eye material
    // M_GolemEye glows red while attacking; the FBX's own materials otherwise)
    // or Prefabs/BossFlying (jets; its Visor glows red).
    void BuildBossMesh(Boss b)
    {
        b.t = Build.Spawn(b.flying ? "BossFlying" : "Boss", entityRoot);
        if (b.flying) b.core = Build.OwnMaterial(b.t, "Visor");
        else
        {
            b.anim = b.t.GetComponentInChildren<Animation>();
            if (b.anim == null || b.anim["Walk"] == null || b.anim["Attack1_Punch"] == null || b.anim["Attack3_Stomp"] == null || b.anim["Run"] == null)
                throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Boss'에 Walk·Run·Attack1_Punch·Attack3_Stomp 클립이 있는 Animation이 없습니다.");
            b.anim.Play("Walk");
            b.head = System.Array.Find(b.t.GetComponentsInChildren<Transform>(), x => x.name == "head"); // CubeGolem head bone: missiles leave from the face
            b.core = System.Array.Find(Build.Child(b.t, "Model").GetComponentInChildren<Renderer>().materials, m => m.name.StartsWith("M_GolemEye"));
            if (b.core == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Boss' 모델에 M_GolemEye(눈) 머티리얼이 없습니다.");
        }
        b.coreIdle = b.core.color;
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, 1));
    }

    // Ground boss: walks toward the player, then alternates two attacks: a fast charge (stomp tell, then a dash through the
    // player's spot along the ring, stopping a little past it or at a wall) and a missile volley (mildly homing, toward the player).
    // Its body smashes any yellow platform it overlaps (respawns like any smashed platform).
    void UpdateBoss(Boss b, PlayerController player, World world, float dt)
    {
        if (b.flying) { UpdateFlyingBoss(b, player, dt); return; }
        var g = GameTuning.I;
        int toward = CylMath.AngleDiff(player.Theta, b.theta) >= 0f ? 1 : -1;
        if (b.turnCd > 0f) b.turnCd -= dt;
        string clip = "Walk";
        // BossShotsChargeCount or more player shots out: it charges at once (no stomp) and the charge smashes every one of them
        if (!BossRunning(b) && LivePlayerShots() >= g.BossShotsChargeCount)
        {
            b.attacking = true; b.charging = true; b.nextCharge = false; // the next attack is the missiles
            b.attackElapsed = g.BossChargeTell; b.attackFired = 0; b.hitsSince = 0; FaceToward(b, toward);
            ClearPlayerShots(true);
        }
        if (!b.attacking)
        {
            FaceToward(b, toward);
            float nextB = CylMath.WrapAngle(b.theta + b.dir * b.speed * dt);
            if (!world.WallBlocks(nextB, b.y, g.BossContactTop)) b.theta = nextB;
            b.stateTimer -= dt;
            if (b.stateTimer <= 0f) StartBossAttack(b, player);
        }
        else if (b.charging)
        {
            b.attackElapsed += dt;
            if (b.attackElapsed < g.BossChargeTell) { FaceToward(b, toward); clip = "Attack3_Stomp"; } // tell: stands and stomps, eye red
            else if (b.attackFired == 2) // dash ended: slides on, slowing down (ease-out), same locked direction
            {
                clip = b.anim["Idle"] != null ? "Idle" : "Walk"; // feet planted while the body skids: reads as a slide, not more running
                float T = Mathf.Max(g.BossChargeSlideTime, 0.01f);
                float u0 = 1f - b.chargeLeft / T; b.chargeLeft -= dt; float u1 = Mathf.Min(1f - b.chargeLeft / T, 1f);
                // distance covered = D * (1 - (1-u)^k); k picked so the start speed equals the dash speed (sheds most speed early, then creeps)
                float k = Mathf.Max(g.BossChargeSpeed * T / Mathf.Max(g.BossChargeSlide, 0.01f), 1f);
                float stepS = g.BossChargeSlide * (Mathf.Pow(1f - u0, k) - Mathf.Pow(1f - u1, k));
                float next = CylMath.WrapAngle(b.theta + b.dir * CylMath.Rad(stepS));
                bool blocked = world.WallBlocks(next, b.y, g.BossContactTop);
                if (!blocked) b.theta = next;
                if (blocked || b.chargeLeft <= 0f) { b.attackFired = 3; b.chargeLeft = g.BossChargeRecover; }
            }
            else if (b.attackFired == 3) // after the slide: stands still, facing the dash direction (no turning)
            {
                clip = b.anim["Idle"] != null ? "Idle" : "Walk";
                b.chargeLeft -= dt; // reused as the recovery timer
                if (b.chargeLeft <= 0f) EndBossAttack(b);
            }
            else // dash: direction locked at the end of the tell, never turns toward the player
            {
                clip = "Run";
                if (b.attackFired == 0) // locks the direction and the distance: through the player's spot + overshoot
                {
                    b.attackFired = 1;
                    b.chargeLeft = ChargeDistance(b, player);
                }
                float stepC = Mathf.Min(g.BossChargeSpeed * dt, b.chargeLeft);
                float next = CylMath.WrapAngle(b.theta + b.dir * CylMath.Rad(stepC));
                bool blocked = world.WallBlocks(next, b.y, g.BossContactTop);
                if (!blocked) b.theta = next;
                b.chargeLeft -= stepC;
                if (blocked) { b.attackFired = 3; b.chargeLeft = g.BossChargeRecover; } // a wall: no slide
                else if (b.chargeLeft <= 0f) { b.attackFired = 2; b.chargeLeft = g.BossChargeSlideTime; BossFootDustFx(b, true); } // both feet dig in as the slide starts
            }
        }
        else
        {
            b.attackElapsed += dt;
            FaceToward(b, toward);
            clip = "Attack1_Punch";
            int n = g.BossMissileCount;
            if (b.attackFired < n && b.attackElapsed >= g.BossMissileTell + b.attackFired * g.BossMissileGap)
            {
                b.attackFired++;
                float fth = b.theta, fy = b.y + g.BossMissileY;
                if (b.head != null) { var hp = b.head.position; fth = Mathf.Atan2(hp.x, -hp.z); fy = hp.y; } // from the face (animated head bone)
                // the player more than BossMissileBackRange cells away: the middle missile goes round the other way (from behind)
                bool back = b.attackFired == (n + 1) / 2 && Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) * CylMath.PlayRadius > g.BossMissileBackRange;
                FireBossMissile(fth, fy, back ? -b.dir : b.dir, player, b.attackFired - 1);
                SoundFX.BossMissileLaunch(b.attackFired - 1, fth, fy);
            }
            if (b.attackElapsed >= g.BossMissileTell + (n - 1) * g.BossMissileGap + g.BossMissileRecover) EndBossAttack(b);
        }

        float thetaBefore = Mathf.Atan2(b.t.position.x, -b.t.position.z); // last frame's spot (same convention as the head bone)
        bool wasAir = !b.onGround;
        b.onGround = world.ResolveVertical(b.theta, ref b.y, ref b.vy, b.y, dt, null, out _);
        if (b.onGround) // footstep dust: one foot every ~1.1 cells covered, both on landing / turning round
        {
            if (wasAir || (b.lastDir != 0 && b.dir != b.lastDir)) { BossFootDustFx(b, true); b.stepLeft = 1.1f; }
            b.stepLeft -= Mathf.Abs(CylMath.AngleDiff(b.theta, thetaBefore)) * CylMath.PlayRadius;
            if (b.stepLeft <= 0f) { BossFootDustFx(b, false); b.stepLeft = 1.1f; }
        }
        b.lastDir = b.dir;
        b.t.SetPositionAndRotation(CylMath.CylToWorld(b.theta, b.y), CylMath.Facing(b.theta, b.dir));
        b.anim.CrossFade(clip, 0.15f);
        // Footsteps on the Walk / Run feet (not while it skids on Idle after a charge, nor in the stomp tell).
        if (FootLanded(b.anim, clip, clip == "Walk" ? BossWalkSteps : clip == "Run" ? BossRunSteps : null, 0f, ref b.stepClip, ref b.stepPhase))
            SoundFX.BossStep(b.theta, b.y);
        b.core.color = b.attacking ? GameConstants.Hex(0xf43f5e) : b.coreIdle;
        BossChargeWarn(b, player, world, dt);

        float half = CylMath.Arc(g.BossContactArc); // (yellow platforms it passes break in UpdateBreakConditions)

        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) < half && player.Y >= b.y - g.BossContactBottom && player.Y <= b.y + g.BossContactTop)
        {
            bool open = player.Invuln <= 0f;
            player.Damage("You ran out of health colliding with the boss.");
            if (open && player.Invuln > 0f) BossKnock(player, b.theta, b.dir); // walking or charging; missiles don't knock
        }
    }

    // Turns to face the player at most once per BossTurnInterval: with the player right above it (top tier) the side flipped
    // every frame or two, so it spun on the spot and its missiles flipped sides with it.
    static void FaceToward(Boss b, int toward)
    {
        if (toward == b.dir || b.turnCd > 0f) return;
        b.dir = toward;
        b.turnCd = GameTuning.I.BossTurnInterval;
    }

    // Dash length (cells): BossChargeLaps laps of the ring (1.5 = one and a half; walls still stop it). BossChargeLaps 0: the
    // old rule, through the player's spot + overshoot, times BossChargeDistanceScale, at most BossChargeMaxCells.
    static float ChargeDistance(Boss b, PlayerController player)
    {
        var g = GameTuning.I;
        if (g.BossChargeLaps > 0f) return g.BossChargeLaps * CylMath.Cells;
        return Mathf.Min((Mathf.Abs(CylMath.AngleDiff(player.Theta, b.theta)) * CylMath.PlayRadius + g.BossChargeOvershoot) * g.BossChargeDistanceScale, g.BossChargeMaxCells);
    }

    // Charge warning: the floor strip it will run over (dash + slide, cut at the first wall) glows red, like the king spider's
    // lap warning (same colour, fade-in, pulse, opacity). During the stomp tell it follows the way it faces; from the dash on
    // the strip stays where the dash started; gone when it stops.
    GameObject bossWarn; Material bossWarnMat; float bossWarnT, bossWarnA = float.NaN, bossWarnB = float.NaN;

    void BossChargeWarn(Boss b, PlayerController player, World world, float dt)
    {
        var g = GameTuning.I;
        bool tell = b.attacking && b.charging && b.attackFired == 0, run = b.attacking && b.charging && (b.attackFired == 1 || b.attackFired == 2);
        if (!tell && !run) { BossChargeWarnOff(); return; }
        if (tell || b.dashTo == b.dashFrom)
        {
            // the tell: the dash it would make now; the dash's first frame: what is left of it (locked from then on)
            float len = (tell ? ChargeDistance(b, player) : b.chargeLeft) + g.BossChargeSlide;
            float end = b.theta, step = CylMath.Rad(0.25f);
            for (float d = 0f; d < len; d += 0.25f)
            {
                float next = end + b.dir * step;
                if (world.WallBlocks(CylMath.WrapAngle(next), b.y, g.BossContactTop)) break;
                end = next;
            }
            b.dashFrom = b.theta; b.dashTo = end;
            if (run) b.dashTo += b.dir * 1e-5f; // locked: dashFrom != dashTo from now until the dash ends
        }
        float half = CylMath.Arc(g.BossContactArc);
        float a = Mathf.Min(b.dashFrom, b.dashTo) - half, bb = Mathf.Max(b.dashFrom, b.dashTo) + half; // the body's width at both ends
        if (bb - a > Mathf.PI * 2f) { a = b.dashFrom; bb = a + Mathf.PI * 2f; } // a lap or more: the whole floor ring, once (no doubled red)
        if (bossWarn == null || Mathf.Abs(a - bossWarnA) > 0.005f || Mathf.Abs(bb - bossWarnB) > 0.005f)
        {
            if (bossWarn != null) { Destroy(bossWarn.GetComponent<MeshFilter>().sharedMesh); Destroy(bossWarn); }
            if (bossWarnMat == null) { bossWarnMat = Build.UnlitTransparent(GameConstants.Hex(0xef4444, 0f)); bossWarnT = 0f; }
            float y = b.y + g.KingLapWarnHeight, r0 = CylMath.CylRadius, r1 = r0 + 1.3f;
            var v = new System.Collections.Generic.List<Vector3>(); var tris = new System.Collections.Generic.List<int>();
            WarnStrip(v, tris, a, bb, t => CylMath.CylToWorld(t, y, r0), t => CylMath.CylToWorld(t, y, r1), t => Vector3.up);
            bossWarn = Build.MeshObject("BossChargeWarn", entityRoot, WarnMesh(v, tris), bossWarnMat);
            bossWarnA = a; bossWarnB = bb;
        }
        bossWarnT += dt;
        float pulse = 0.75f + 0.25f * Mathf.Sin(bossWarnT * Mathf.PI * 2f * g.KingLapWarnPulse);
        var c = bossWarnMat.color; c.a = g.KingLapWarnAlpha * Mathf.Clamp01(bossWarnT / g.KingLapWarnFadeIn) * pulse;
        bossWarnMat.color = c;
    }

    void BossChargeWarnOff()
    {
        if (bossWarn != null) { Destroy(bossWarn.GetComponent<MeshFilter>().sharedMesh); Destroy(bossWarn); bossWarn = null; }
        if (bossWarnMat != null) { Destroy(bossWarnMat); bossWarnMat = null; }
        bossWarnA = bossWarnB = float.NaN;
        if (boss != null) boss.dashFrom = boss.dashTo = 0f;
    }

    // The next attack: charge and missiles take turns, but with the player up on tier BossMissileOnlyTier or higher it fires
    // missiles instead of charging (a floor dash can't reach them); the skipped charge comes next time.
    static void StartBossAttack(Boss b, PlayerController player)
    {
        var g = GameTuning.I;
        bool high = player != null && player.Y >= g.BossMissileOnlyTier * GameConstants.TierSpacing - 0.1f;
        b.attacking = true; b.attackElapsed = 0f; b.attackFired = 0; b.hitsSince = 0;
        if (b.nextCharge && high) { b.charging = false; } // missiles now, still owes the charge
        else { b.charging = b.nextCharge; b.nextCharge = !b.nextCharge; }
    }

    // Each hit that lands while it walks, slides after a dash or stands after one counts; more than BossHitsToSkip of them and
    // it cuts that short and starts its next attack at once (a stomp tell or the missiles: those it finishes).
    void BossHitCounted(Boss b)
    {
        bool open = !b.attacking || (b.charging && b.attackFired >= 2);
        if (b.flying || !open) return;
        if (++b.hitsSince <= GameTuning.I.BossHitsToSkip) return;
        b.chargeLeft = 0f;
        StartBossAttack(b, PlayerController.Instance);
    }

    // Dashing: player shots can't hurt it (they shatter on it). The slide after it can be hit (it just skids, standing).
    static bool BossDashing(Boss b) => b.attacking && b.charging && b.attackFired == 1;
    // Dashing or sliding: no new shot-triggered charge on top of it.
    static bool BossRunning(Boss b) => b.attacking && b.charging && (b.attackFired == 1 || b.attackFired == 2);

    static int LivePlayerShots()
    {
        int n = 0;
        foreach (var pr in PlayerProjectile.All) if (pr != null && pr.enabled) n++;
        return n;
    }

    // Every player shot on the map goes (sparks where it was if `fx`).
    void ClearPlayerShots(bool fx)
    {
        foreach (var pr in PlayerProjectile.All.ToArray())
        {
            if (pr == null || !pr.enabled) continue;
            if (fx) ShotHitFx(pr.Theta, pr.Y, pr.Dir, pr.VDir, GameConstants.Hex(0x93c5fd));
            pr.enabled = false;
            Destroy(pr.gameObject);
        }
    }

    // A boss died: no shot of anyone's is left flying (player shots, enemy bolts, missiles, bombs).
    void ClearAllShots()
    {
        ClearPlayerShots(false);
        foreach (var s in shots) Destroy(s.t.gameObject);
        shots.Clear();
    }

    static void EndBossAttack(Boss b)
    {
        b.attacking = false;
        b.stateTimer = GameTuning.I.BossAttackInterval + Random.value * GameTuning.I.BossAttackRand;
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
                SoundFX.Shoot(b.theta, b.y);
            }
            else if (b.attackFired == 1 && b.attackElapsed >= GameTuning.I.BombVolley2Time)
            {
                b.attackFired = 2;
                foreach (float c in new[] { -spread / 2f, spread / 2f }) DropBomb(b.theta + CylMath.Rad(c), b.y);
                SoundFX.Shoot(b.theta, b.y);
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
            player.Damage("You ran out of health colliding with the boss.");
    }

    // Falls straight down from under the boss; bursts on the first platform (or the ground) it reaches.
    void DropBomb(float theta, float y)
    {
        var t = Build.Spawn("BossBomb", entityRoot);
        AddShot(new Shot { theta = CylMath.WrapAngle(theta), y = y - 0.3f, dir = 1, speed = GameTuning.I.BombSpeed, life = 10f, bomb = true, t = t });
    }

    // CubeGolem feet (30 fps clips): Walk (1.33 s loop) down at 0.27 s and 0.93 s, Run (0.73 s loop) at 0.13 s and 0.50 s.
    static readonly float[] BossWalkSteps = { 0.2025f, 0.6975f }, BossRunSteps = { 0.177f, 0.682f };

    // Flies in a straight line at the player's chest as they are at launch, going round the ring in `dir` (the player above the
    // boss: nearly straight up; the back missile: the long way round). BossMissileSpeed along that line, for BossMissileLife s.
    // n: its place in the volley (0, 1, 2): picks its flying sound.
    void FireBossMissile(float theta, float y, int dir, PlayerController player, int n)
    {
        var g = GameTuning.I;
        var t = Build.Spawn("BossMissile", entityRoot);
        theta = CylMath.WrapAngle(theta + dir * CylMath.Arc(0.22f));
        float across = Mathf.Repeat(CylMath.AngleDiff(player.Theta, theta) * dir, Mathf.PI * 2f) * CylMath.PlayRadius; // cells to go in `dir`
        float up = player.Y + 0.65f - y, len = Mathf.Sqrt(across * across + up * up);
        float h = len > 0.01f ? across / len : 1f, v = len > 0.01f ? up / len : 0f;
        AddShot(new Shot { theta = theta, y = y, dir = dir, speed = CylMath.Rad(g.BossMissileSpeed * h), vy = g.BossMissileSpeed * v, life = g.BossMissileLife, missile = true, t = t, fly = SoundFX.BossMissileLoop(n, theta, y) });
    }
}
