using System.Collections.Generic;
using UnityEngine;

// Platform breaker: patrols its platform; when the player stands on the neighbouring platform of the same tier it walks to
// the end of its platform facing it, raises the hammer (BreakerTellTime) and slams it down; the target (blinking since the
// decision) breaks on impact - even if the player already left.
// Smashed platforms vanish (not landable, everything on them falls) and come back PlatformRespawnTime later.
// Platforms are one-way (land from above only), so a platform reappearing can never trap anyone inside it.
public partial class StageController
{
    readonly List<(Platform p, float t)> smashed = new List<(Platform, float)>();
    readonly List<(Platform p, Enemy e)> riders = new List<(Platform, Enemy)>(); // enemies that started on a yellow platform

    void SpawnBreaker(Platform p, float theta, int dir)
    {
        var e = new Enemy
        {
            breaker = true, theta = theta, y = p.y, plat = p, dir = dir,
            hp = GameTuning.I.BreakerHp, speed = CylMath.Rad(GameTuning.I.BreakerSpeed),
        };
        BuildBreakerMesh(e);
        enemies.Add(e);
    }

    // Look: Prefabs/PlatformBreaker (Phantom Halo model from monster.blend): Walk/Idle clips, and the code scrubs its Smash
    // clip so the raise fills the tell and the hammer lands exactly at the end of the swing.
    void BuildBreakerMesh(Enemy e)
    {
        e.t = Build.Spawn("PlatformBreaker", entityRoot);
        e.anim = Build.Child(e.t, "Model").GetComponent<Animation>();
        foreach (var clip in new[] { "Walk", "Idle", "Smash" })
            if (e.anim == null || e.anim[clip] == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 'PlatformBreaker'에 {clip} 클립이 있는 Animation이 없습니다.");
        e.anim["Walk"].time = Random.value * e.anim["Walk"].length; // desync breakers
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    // Smash clip (30 fps): hammer fully raised at frame 14, hits the ground at frame 18, recovers by frame 36.
    const float SmashRaised = 14f / 30f, SmashImpact = 18f / 30f;

    static void ScrubSmash(Enemy e, float time)
    {
        var st = e.anim["Smash"];
        if (!e.anim.IsPlaying("Smash")) e.anim.Play("Smash");
        st.speed = 0f;
        st.time = time;
    }

    // Walk while moving (speed = clip rate), Idle while standing; a finished smash plays out its recovery first.
    static void BreakerLocomotion(Enemy e, bool moving, float speed = 1f)
    {
        var smash = e.anim["Smash"];
        if (e.anim.IsPlaying("Smash") && smash.speed > 0f && smash.time < smash.length) return;
        string clip = moving ? "Walk" : "Idle";
        e.anim[clip].speed = speed;
        if (!e.anim.IsPlaying(clip)) e.anim.CrossFade(clip, 0.15f);
    }

    // The player's platform if they stand on the next platform left or right of the breaker's, same tier; else null.
    static Platform BreakTargetFor(Enemy e, PlayerController player, World world, out int side)
    {
        side = 0;
        if (e.plat == null || e.plat.isFullRing || !player.OnGround || Mathf.Abs(player.Y - e.plat.y) > 0.1f) return null;
        var standing = PlatformAt(world, player.Theta, player.Y);
        if (standing == null || standing == e.plat || standing.isFullRing || !standing.breakable) return null; // only yellow platforms break
        foreach (int d in new[] { 1, -1 })
            if (NeighbourOnTier(world.Platforms, e.plat, d) == standing) { side = d; return standing; }
        return null;
    }

    // Next platform of the same tier beyond `own` in direction `side` (+1/-1); smashed ones still count.
    public static Platform NeighbourOnTier(List<Platform> plats, Platform own, int side)
    {
        Platform best = null; float bestAhead = float.MaxValue;
        foreach (var p in plats)
        {
            if (p == own || p.isFullRing || Mathf.Abs(p.y - own.y) > 0.1f) continue;
            float ahead = CylMath.WrapAngle(side * ((side > 0 ? p.thetaStart : p.thetaEnd) - (side > 0 ? own.thetaEnd : own.thetaStart)));
            if (ahead < bestAhead) { bestAhead = ahead; best = p; }
        }
        return best;
    }

    void UpdateBreaker(Enemy e, PlayerController player, World world, float dt)
    {
        if (e.breakCooldown > 0f) e.breakCooldown -= dt;
        if (e.breakTarget != null)
        {
            // Committed: rush to the platform end facing the target, wind up, swing; the target breaks on impact.
            e.breakTarget.mesh.SetActive(Mathf.Repeat(Time.time * 10f, 1f) < 0.6f);
            if (e.breakPhase == 0)
            {
                float edge = e.dir > 0 ? e.plat.thetaEnd - CylMath.Rad(0.5f) : e.plat.thetaStart + CylMath.Rad(0.5f);
                float toEdge = CylMath.AngleDiff(edge, e.theta) * e.dir; // > 0: edge still ahead
                if (toEdge > 0f && !e.stationary && !world.WallBlocks(CylMath.WrapAngle(e.theta + e.dir * CylMath.Rad(0.1f)), e.y)) { e.theta = CylMath.WrapAngle(e.theta + e.dir * Mathf.Min(CylMath.Rad(GameTuning.I.BreakerRushSpeed) * dt, toEdge)); BreakerLocomotion(e, true, 1.6f); }
                else { e.breakPhase = 1; e.breakTimer = GameTuning.I.BreakerTellTime; }
            }
            else if (e.breakPhase == 1)
            {
                e.breakTimer -= dt;
                ScrubSmash(e, SmashRaised * (1f - e.breakTimer / GameTuning.I.BreakerTellTime));
                if (e.breakTimer <= 0f) { e.breakPhase = 2; e.breakTimer = GameTuning.I.BreakerSwingTime; }
            }
            else
            {
                e.breakTimer -= dt;
                ScrubSmash(e, Mathf.Lerp(SmashImpact, SmashRaised, Mathf.Max(0f, e.breakTimer) / GameTuning.I.BreakerSwingTime));
                if (e.breakTimer <= 0f)
                {
                    e.anim["Smash"].speed = 1f; // play the recovery from the impact frame
                    float hit = e.dir > 0 ? e.breakTarget.thetaStart : e.breakTarget.thetaEnd; // target's near edge
                    SpawnExplosion(hit, e.y + 0.2f, 0xfbbf24, 12);
                    SmashPlatform(e.breakTarget);
                    e.breakTarget = null;
                    e.breakCooldown = GameTuning.I.BreakerCooldown;
                }
            }
        }
        else
        {
            float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
            if ((e.plat != null && !e.plat.isFullRing && !CylMath.IsAngleInArc(next, e.plat.thetaStart, e.plat.thetaEnd, false)) || (e.speed > 0f && world.WallBlocks(next, e.y))) e.dir *= -1;
            else e.theta = next;
            BreakerLocomotion(e, !e.stationary);

            int side = 0;
            var target = e.breakCooldown <= 0f ? BreakTargetFor(e, player, world, out side) : null;
            if (target != null)
            {
                e.breakTarget = target;
                e.breakPhase = 0;
                e.dir = side; // walk toward the target's side
            }
        }

        if (world.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, null, out var landedOn) && landedOn != null) e.plat = landedOn;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("적과 충돌해 체력을 모두 소진했습니다.");
    }

    void SmashPlatform(Platform p)
    {
        if (p.broken) return; // a condition and a hammer on the same platform
        p.broken = true;
        p.mesh.SetActive(false);
        smashed.Add((p, GameTuning.I.PlatformRespawnTime));
        for (int k = 0; k < p.lengthCells; k += 2) SpawnExplosion(CylMath.CellToTheta(p.startCell + k), p.y, 0x94a3b8, 8);
        SoundFX.EnemyHit();
    }

    void UpdateSmashedPlatforms(float dt)
    {
        for (int i = smashed.Count - 1; i >= 0; i--)
        {
            var (p, t) = smashed[i];
            if ((t -= dt) > 0f) { smashed[i] = (p, t); continue; }
            p.broken = false;
            p.mesh.SetActive(true);
            smashed.RemoveAt(i);
        }
    }

    // Level conditions on yellow platforms (LevelPlatform.breakOn): each breaks once when its condition first holds.
    void UpdateBreakConditions()
    {
        foreach (var p in World.Instance.Platforms)
        {
            if (!p.breakable || p.breakOn == PlatformBreak.None) continue;
            if (p.breakOn == PlatformBreak.KingNear) { if (!p.broken && KingNear(p)) SmashPlatform(p); continue; } // every time it comes close
            if (p.breakFired) continue;
            bool now = p.breakOn == PlatformBreak.AllEnemiesDead ? enemies.Count == 0 && boss == null
                : p.breakOn == PlatformBreak.KeyTaken ? KeyState == KeyStage.Collected
                : p.breakOn == PlatformBreak.EnemiesOnItDead ? RidersDead(p)
                : stageTime >= p.breakAfter;
            if (!now) continue;
            p.breakFired = true;
            if (!p.broken) SmashPlatform(p);
        }
    }

    // The king spider within KingBreakRange cells of p's ends (or under / over it), and not standing on p itself.
    bool KingNear(Platform p)
    {
        if (king == null || (!king.airborne && king.plat == p && Mathf.Abs(king.y - p.y) < 0.05f)) return false;
        float d = CylMath.IsAngleInArc(king.theta, p.thetaStart, p.thetaEnd, p.isFullRing) ? 0f
            : Mathf.Min(Mathf.Abs(CylMath.AngleDiff(king.theta, p.thetaStart)), Mathf.Abs(CylMath.AngleDiff(king.theta, p.thetaEnd))) * CylMath.PlayRadius;
        return d <= GameTuning.I.KingBreakRange;
    }

    // Every enemy that started on p is dead (none started there: never).
    bool RidersDead(Platform p)
    {
        bool any = false;
        foreach (var (rp, e) in riders) if (rp == p) { any = true; if (enemies.Contains(e)) return false; }
        return any;
    }

    // A breaker killed mid-tell must not leave its target hidden by the blink.
    static void CancelBreak(Enemy e)
    {
        if (e.breakTarget != null && !e.breakTarget.broken) e.breakTarget.mesh.SetActive(true);
    }
}
