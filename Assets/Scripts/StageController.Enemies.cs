using UnityEngine;

public partial class StageController
{
    class Enemy
    {
        public bool shooter, drone, world2, chaser, airborne, stationary; public float airSpeed, jumpCooldown; public float theta, y, vy, speed, shootTimer, walkPhase; public int dir, hp; public Platform plat; public Transform t, legL, legR;
        // laser drone: state 0 = move/ready, 1 = warning line, 2 = beam active; direction and origin locked at warning start
        public int laserState, laserDir; public bool laserVertical; public float laserLen, laserTimer, laserCooldown, laserTheta, laserY; public Transform beam, hull;
        // shield soldier: shieldSide = theta side the shield covers (+1/-1); turnTimer > 0 = amber flash after a reflect (reflect soldier)
        public bool shield, smart, shieldHold; public int shieldSide; public float turnTimer; public Transform shieldT; public Material shieldMat; public Color shieldColor; public Transform shieldBone, spineBone, armBone; public float thrustT, thrustTime, thrustPush;
        // platform breaker: breakTargets = the normal platforms it may smash (level editor), breakTarget = the one being smashed
        public bool breaker, breakOwn /* smashing its own platform (the player is on it) */; public System.Collections.Generic.List<Platform> breakTargets; public Platform breakTarget; public int breakPhase; public float breakTimer, breakCooldown; // phase 0 rush to edge, 1 wind-up, 2 swing
        public GameObject breakWarn; public Material breakWarnMat; public float breakWarnT; // red warning over breakTarget
        // back: shooter that fires away from the player. hitScale: hit/contact box size (king spider)
        // spider (state 0 walk, 1 climb, 2 hang, 3 drop; lift = height above baseY), absorb shield (state 0 idle, 1 spin,
        // 2 release; stored = shots held), charge shield (state 0 watch, 1 wind-up, 2 charge; chargeLeft = rad left)
        public bool spider, kingSpider, absorb, charger, pusher, back, both, kingUp; public float kingHop, kingSwitchT; /* king: wants the ceiling level; obstacle hop: > 0 riding a tier-1 platform, < 0 hanging under a tier-3 one */ public float hitScale = 1f; public int state, stored, kingLapTier /* floor lap: 0 = stays on the floor, 1 = runs over tier-1 platforms */; public float baseY, lift, stateTimer, spinAngle, cooldown, chargeLeft, clingCooldown /* spider: > 0 = just landed, can't cling yet */; public Animation anim;
        public string stepClip; public float stepPhase = -1f; public int kingMove; // footsteps (FootLanded); king: 0 on a level, 1 climbing, 3 dropping
        public Platform ceil; public float hopTell; public int hopDir; public int kingAttack, shotsLeft; // king attack: 0 none, 1 getting down, 2 lap tell, 3 lap charge, 4 big shots // spider: platform it clings under; king spider: crouch before a tier hop (dir +1 up / -1 down)
    }


    // Looks: Prefabs/Walker (AI Spider model) and Prefabs/Shooter / ShooterBack / ShooterBoth (Wraith model); legs come from the Walk clip.
    void BuildEnemyMesh(Enemy e)
    {
        e.t = Build.Spawn(e.back ? "ShooterBack" : e.both ? "ShooterBoth" : e.shooter ? "Shooter" : "Walker", entityRoot);
        var anim = e.t.GetComponentInChildren<Animation>();
        if (anim == null || anim["Walk"] == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Walker'/'Shooter'에 Walk 클립이 있는 Animation이 없습니다.");
        anim["Walk"].speed = GameTuning.I.WalkerAnimSpeed;
        anim.Play("Walk");
        anim["Walk"].time = e.walkPhase; // desync walkers
        e.anim = anim;
        if (e.shooter)
            foreach (var c in new[] { "Attack2_PanelBarrage", "Attack3_Shriek" })
            {
                if (anim[c] == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 '{e.t.name}'에 {c} 클립이 없습니다.");
                anim[c].wrapMode = WrapMode.Once;
            }
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    // Backward shooter: turns its back to the player and fires the long way round the ring, to hit them from behind.
    // Two-way shooter: one bolt each way at once; the one fired away from the player comes round the ring from behind.
    void FireEnemyBolt(Enemy e)
    {
        var g = GameTuning.I;
        if (e.both)
        {
            foreach (int d in new[] { 1, -1 })
            {
                float th = CylMath.WrapAngle(e.theta + d * CylMath.Arc(0.15f));
                AddShot(new Shot { theta = th, y = e.y + 0.85f, dir = d, speed = CylMath.Rad(g.BothBoltSpeed), life = (CylMath.Cells + g.BothBoltRangeExtra) / g.BothBoltSpeed, t = Build.Spawn("EnemyBolt", entityRoot),
                    fly = SoundFX.ShooterBolt(th, e.y + 0.85f, d > 0) }); // one start sound for the pair
            }
            return;
        }
        int dir = CylMath.AngleDiff(PlayerController.Instance.Theta, e.theta) >= 0f ? 1 : -1;
        if (e.back) dir = -dir;
        if (e.stationary) { if (e.back) e.dir = dir; }
        else dir = e.dir; // a walking shooter fires the way it aimed at the start of its stop
        float speed = e.back ? g.BackBoltSpeed : e.world2 ? g.Shooter2BoltSpeed : g.Shooter1BoltSpeed;
        var t = Build.Spawn("EnemyBolt", entityRoot);
        float bth = CylMath.WrapAngle(e.theta + dir * CylMath.Arc(0.15f));
        AddShot(new Shot { theta = bth, y = e.y + 0.85f, dir = dir, speed = CylMath.Rad(speed), life = e.back ? g.BackBoltRangeCells / speed : g.EnemyBoltLife, t = t, fly = SoundFX.ShooterBolt(bth, e.y + 0.85f, true) });
    }

    // Fire clip (Wraith model): one-way shooters throw their panels forward (Attack2_PanelBarrage), the two-way one crouches
    // and bursts up (Attack3_Shriek). Sped up so its release point (ShooterClipRelease / BothClipRelease of the clip) lands
    // when the bolt leaves, `tell` seconds from now; tell 0 (stationary one-way shooter firing at once) starts at the release.
    // Back to Walk when it ends (UpdateWalker).
    static void PlayFireClip(Enemy e, float tell)
    {
        var g = GameTuning.I;
        string c = e.both ? "Attack3_Shriek" : "Attack2_PanelBarrage";
        var s = e.anim[c];
        float release = (e.both ? g.BothClipRelease : g.ShooterClipRelease) * s.length;
        s.speed = release / Mathf.Max(tell > 0f ? tell : g.ShooterFireTell, 0.05f);
        e.anim.CrossFade(c, 0.05f);
        s.time = tell > 0f ? 0f : release;
    }

    // World 2+ walker: chase the player, hop a tier up/down toward them (one tier per hop), jump gaps on its own tier.
    void MoveChaser(Enemy e, PlayerController player, World world, float dt)
    {
        const float H = GameConstants.TierSpacing;
        if (e.jumpCooldown > 0f) e.jumpCooldown -= dt;
        float prevY = e.y;
        if (e.airborne)
        {
            float nextAir = CylMath.WrapAngle(e.theta + e.dir * e.airSpeed * dt);
            if (world.WallBlocks(nextAir, e.y)) e.airSpeed = 0f; else e.theta = nextAir; // hit a wall mid-jump: drop straight down
        }
        else
        {
            float dx = CylMath.AngleDiff(player.Theta, e.theta) * CylMath.PlayRadius; // cells, + = player to the right
            int tierDiff = Mathf.RoundToInt((player.Y - e.y) / H);
            bool near = Mathf.Abs(dx) <= GameTuning.I.WalkerHopRangeCells; // farther: stays on its tier, stops at platform ends
            bool ready = near && e.jumpCooldown <= 0f && player.OnGround;
            if (Mathf.Abs(dx) > 0.3f) e.dir = dx > 0f ? 1 : -1;
            if (ready && tierDiff >= 1 && PlatformAt(world, e.theta, e.y + H) != null)
                Jump(e, 0f); // straight up; platforms are one-way so it lands on the tier above
            else if (ready && tierDiff <= -1 && !e.plat.isFullRing && (tierDiff < -1 || PlatformAt(world, e.theta, e.y - H) != null)) // 2+ tiers down: anything below will do
            {
                e.y -= 0.1f; e.vy = 0f; e.airSpeed = 0f; e.airborne = true; // drop through to the tier below
                prevY = e.y;
            }
            else if (Mathf.Abs(dx) > 0.3f)
            {
                float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
                if (world.WallBlocks(next, e.y)) { } // waits at a wall
                else if (e.plat.isFullRing || CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) e.theta = next;
                else if (near && e.jumpCooldown <= 0f && Mathf.Abs(dx) >= GameTuning.I.ChaserGapJumpCells)
                {
                    var target = NextPlatformOnTier(world, e);
                    if (target != null)
                    {
                        // Land one cell inside the near edge of the next platform.
                        float land = e.dir > 0 ? target.thetaStart + CylMath.Rad(1f) : target.thetaEnd - CylMath.Rad(1f);
                        float ahead = CylMath.WrapAngle(e.dir * (land - e.theta));
                        // only a gap the player could jump: the next platform may be most of a lap away (2-2: one other platform on the tier)
                        if (ahead * CylMath.PlayRadius <= GameTuning.I.PlayerSpeed * JumpAirTime) Jump(e, ahead / JumpAirTime);
                    }
                }
                // else: wait at the edge
            }
        }

        bool landed = world.ResolveVertical(e.theta, ref e.y, ref e.vy, prevY, dt, null, out var plat);
        if (landed)
        {
            if (e.airborne) { e.airborne = false; e.airSpeed = 0f; e.jumpCooldown = GameTuning.I.ChaserJumpCooldown; SoundFX.SpiderDrop(e.theta, e.y); }
            e.plat = plat;
        }
        else e.airborne = true;
    }

    // Time in the air for a JumpVel jump that lands at its take-off height.
    static float JumpAirTime => GameTuning.I.JumpVel / -GameTuning.I.Gravity
        + Mathf.Sqrt(GameTuning.I.JumpVel * GameTuning.I.JumpVel / -GameTuning.I.Gravity / -GameTuning.I.FallGravity);

    static void Jump(Enemy e, float airSpeed)
    {
        e.vy = GameTuning.I.JumpVel; e.airSpeed = airSpeed; e.airborne = true;
        SoundFX.SpiderLeap(e.theta, e.y);
    }

    static Platform PlatformAt(World world, float theta, float y)
    {
        foreach (var p in world.Platforms)
            if (!p.broken && Mathf.Abs(p.y - y) < 0.1f && CylMath.IsAngleInArc(theta, p.thetaStart, p.thetaEnd, p.isFullRing)) return p;
        return null;
    }

    // Nearest other platform on the enemy's tier in its facing direction.
    static Platform NextPlatformOnTier(World world, Enemy e)
    {
        Platform best = null; float bestAhead = float.MaxValue;
        foreach (var p in world.Platforms)
        {
            if (p == e.plat || p.isFullRing || p.broken || Mathf.Abs(p.y - e.plat.y) > 0.1f) continue;
            float ahead = CylMath.WrapAngle(e.dir * ((e.dir > 0 ? p.thetaStart : p.thetaEnd) - e.theta));
            if (ahead < bestAhead) { bestAhead = ahead; best = p; }
        }
        return best;
    }

    static bool TouchesPlayer(float theta, float y, PlayerController p) =>
        Mathf.Abs(CylMath.AngleDiff(p.Theta, theta)) < CylMath.Arc(GameTuning.I.EnemyContactArc) && Mathf.Abs(p.Y - y) < GameTuning.I.EnemyContactY;

    void UpdateWalker(Enemy e, PlayerController player, World world, float dt)
    {
        if (e.chaser && !e.stationary) MoveChaser(e, player, world, dt);
        else
        {
            if (e.stationary) e.dir = CylMath.AngleDiff(player.Theta, e.theta) >= 0f ? 1 : -1; // stands and faces the player
            float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
            if (e.shooter && (e.stateTimer > 0f || e.cooldown > 0f)) { } // shooting stop (wind-up / hold): stands still, no turning
            else if ((e.plat != null && !e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) || (e.speed > 0f && world.WallBlocks(next, e.y))) e.dir *= -1; // turns at edges and walls
            else e.theta = next;
            if (world.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, null, out var landedOn) && landedOn != null) e.plat = landedOn; // falls with a smashed platform
        }
        if (!e.stationary) e.walkPhase += dt * 10f;
        if (e.shooter && !e.anim.isPlaying) e.anim.CrossFade("Walk", 0.15f); // fire clip over
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));

        // Shooters fire from a stop: wind-up (ShooterFireTell, two-way: BothTell) -> shot -> hold (ShooterFireHold) -> walk on.
        // Stationary ones already stand, so they fire straight away as before (the two-way one still winds up).
        if (e.shooter && e.stateTimer > 0f)
        {
            e.stateTimer -= dt;
            if (e.stateTimer <= 0f) { FireEnemyBolt(e); if (!e.stationary) e.cooldown = GameTuning.I.ShooterFireHold; }
        }
        else if (e.shooter)
        {
            if (e.cooldown > 0f) e.cooldown -= dt;
            e.shootTimer -= dt;
            if (e.shootTimer <= 0f)
            {
                // a fixed interval, wherever the player is (no range check)
                e.shootTimer = (e.world2 ? GameTuning.I.Shooter2FireInterval : GameTuning.I.Shooter1FireInterval) + Random.value * GameTuning.I.ShooterFireRand;
                {
                    if (e.stationary && !e.both) { FireEnemyBolt(e); PlayFireClip(e, 0f); }
                    else
                    {
                        if (!e.stationary) { int toward = CylMath.AngleDiff(player.Theta, e.theta) >= 0f ? 1 : -1; e.dir = e.back ? -toward : toward; } // aims once, then holds that facing
                        e.stateTimer = e.both ? GameTuning.I.BothTell : GameTuning.I.ShooterFireTell;
                        PlayFireClip(e, e.stateTimer);
                        if (e.both) SpawnExplosion(e.theta, e.y + 0.85f, 0xa3e635, 6); // two-way tell: lime sparks
                    }
                }
            }
        }

        if (TouchesPlayer(e.theta, e.y, player)) ContactHit(e, player);
    }

    // Contact damage. When it lands, a spider-bodied enemy (walker, spider) bites and a shield soldier strikes with its shield.
    static void ContactHit(Enemy e, PlayerController player)
    {
        int hp = player.Hp;
        player.Damage("You ran out of health colliding with an enemy.");
        if (player.Hp >= hp) return; // still invulnerable
        if (e.shield || e.absorb) SoundFX.ShieldAttack(e.theta, e.y);
        else if (!e.shooter) SoundFX.SpiderBite(e.theta, e.y);
    }

    // True when the playhead of `clip` crossed a foot contact (`steps`: fractions of the loop), `lead` seconds early, since
    // the last call. lastClip / phase: the clip and playhead seen last time (none: no step on that first frame).
    static bool FootLanded(Animation anim, string clip, float[] steps, float lead, ref string lastClip, ref float phase)
    {
        var s = steps != null && anim != null && anim.IsPlaying(clip) ? anim[clip] : null;
        if (s == null) { lastClip = null; return false; }
        float now = Mathf.Repeat(s.normalizedTime, 1f), was = phase;
        bool same = lastClip == clip;
        lastClip = clip; phase = now;
        if (!same || was == now) return false;
        float shift = lead * Mathf.Abs(s.speed) / Mathf.Max(s.length, 0.01f);
        foreach (float st in steps)
        {
            float c = Mathf.Repeat(st - shift, 1f);
            if (was < now ? c > was && c <= now : c > was || c <= now) return true; // was > now: the loop wrapped
        }
        return false;
    }
}
