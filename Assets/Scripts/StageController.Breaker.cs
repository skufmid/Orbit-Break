using System.Collections.Generic;
using UnityEngine;

// Platform breaker: patrols its platform; when the player stands on one of its target platforms (normal platforms picked in
// the level editor; formula stages: the next platform left and right on its tier) it walks to the end of its platform on that
// side, raises the hammer (BreakerTellTime) and slams it down; the target (glowing red since the decision, BreakWarn) breaks on impact -
// even if the player already left. It never breaks yellow platforms or the floor.
// When the player stands on the breaker's own platform it smashes that one where it stands (no walk): the platform goes except
// the piece it stands on (BreakerOwnKeepCells wide, centred on it), and comes back BreakerOwnRespawnTime later.
// Yellow platforms break by fixed rules instead (UpdateBreakConditions): the player stands on one YellowStandTime s, all the
// enemies that started on it die, or a boss passes over / under / through it.
// Smashed platforms vanish (not landable, everything on them falls) and come back PlatformRespawnTime later.
// Platforms are one-way (land from above only), so a platform reappearing can never trap anyone inside it.
public partial class StageController
{
    readonly List<(Platform p, float t)> smashed = new List<(Platform, float)>();
    readonly List<(Platform stub, Platform whole)> stubs = new List<(Platform, Platform)>(); // the piece a breaker kept of its smashed own platform
    readonly List<(Platform p, Enemy e)> riders = new List<(Platform, Enemy)>(); // enemies that started on a yellow platform

    void SpawnBreaker(Platform p, float theta, int dir, List<Platform> targets)
    {
        targets.RemoveAll(t => t == null || t == p || t.isFullRing || t.breakable); // never the floor, its own or a yellow one
        var e = new Enemy
        {
            breaker = true, theta = theta, y = p.y, plat = p, dir = dir, breakTargets = targets,
            hp = GameTuning.I.BreakerHp, speed = CylMath.Rad(GameTuning.I.BreakerSpeed),
        };
        BuildBreakerMesh(e);
        enemies.Add(e);
    }

    // Level breaker: the platforms holding its target cells (LevelEnemy.breakTargets), each once.
    static List<Platform> BreakerTargets(LevelEnemy le, World world)
    {
        var list = new List<Platform>();
        if (le.breakTargets != null)
            foreach (var c in le.breakTargets)
            {
                var t = world.PlatformAtBase(CylMath.CellToTheta(c.x), c.y * GameConstants.TierSpacing);
                if (t != null && !list.Contains(t)) list.Add(t);
            }
        return list;
    }

    // Formula stages (no level asset): the next platform left and right of its own on the same tier (may be null / the same one).
    public static List<Platform> FormulaBreakerTargets(List<Platform> plats, Platform own) =>
        new List<Platform> { NeighbourOnTier(plats, own, 1), NeighbourOnTier(plats, own, -1) };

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

    // The player's platform if it is one of the breaker's targets (side = which end of its own platform faces it); else null.
    // A breaker on the floor has no platform end to stand at, so it never smashes.
    static Platform BreakTargetFor(Enemy e, PlayerController player, World world, out int side)
    {
        side = 0;
        if (e.plat == null || e.plat.isFullRing || e.breakTargets == null || e.breakTargets.Count == 0 || !player.OnGround) return null;
        var standing = PlatformAt(world, player.Theta, player.Y);
        if (standing == null || standing == e.plat || !e.breakTargets.Contains(standing)) return null;
        float mid = CylMath.WrapAngle(standing.thetaStart + CylMath.AngleDiff(standing.thetaEnd, standing.thetaStart) * 0.5f);
        side = CylMath.AngleDiff(mid, e.theta) >= 0f ? 1 : -1;
        return standing;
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
            BreakWarn(e, dt);
            if (e.breakPhase == 0 && e.breakOwn) { e.breakPhase = 1; e.breakTimer = GameTuning.I.BreakerTellTime; } // its own platform: swings where it stands
            else if (e.breakPhase == 0)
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
                    BreakWarnOff(e);
                    if (e.breakOwn) SmashOwnPlatform(e, world); else SmashPlatform(e.breakTarget, GameTuning.I.PlatformRespawnTime, true);
                    e.breakOwn = false;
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
            if (target == null && e.breakCooldown <= 0f && OnOwnPlatform(e, player, world))
            {
                e.breakTarget = e.plat; e.breakOwn = true; e.breakPhase = 0;
                e.dir = CylMath.AngleDiff(player.Theta, e.theta) >= 0f ? 1 : -1; // faces the player while it winds up
            }
            else if (target != null)
            {
                e.breakTarget = target;
                e.breakPhase = 0;
                e.dir = side; // walk toward the target's side
            }
        }

        if (world.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, null, out var landedOn) && landedOn != null) e.plat = landedOn;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (TouchesPlayer(e.theta, e.y, player))
            player.Damage("You ran out of health colliding with an enemy.");
    }

    // The player stands on the breaker's own (normal, fixed) platform.
    static bool OnOwnPlatform(Enemy e, PlayerController player, World world)
    {
        if (e.plat == null || e.plat.isFullRing || e.plat.breakable || e.plat is MovingPlatform || e.plat.broken || !player.OnGround) return false;
        return PlatformAt(world, player.Theta, player.Y) == e.plat;
    }

    // Own platform: it goes (everything on it falls) except the piece the breaker stands on - BreakerOwnKeepCells wide, centred
    // on it, never past the platform's ends - a stand-in platform until the whole one comes back BreakerOwnRespawnTime later.
    void SmashOwnPlatform(Enemy e, World world)
    {
        var whole = e.plat;
        if (whole == null || whole.broken) return;
        float arc = CylMath.WrapAngle(whole.thetaEnd - whole.thetaStart), at = CylMath.WrapAngle(e.theta - whole.thetaStart);
        float half = CylMath.Rad(GameTuning.I.BreakerOwnKeepCells * 0.5f);
        float lo = Mathf.Clamp(at - half, 0f, arc), hi = Mathf.Clamp(at + half, 0f, arc);
        SmashPlatform(whole, GameTuning.I.BreakerOwnRespawnTime, true);
        var stub = world.AddPlainPlatform(new Platform
        {
            y = whole.y, thickness = whole.thickness, startCell = whole.startCell, lengthCells = 1,
            thetaStart = CylMath.WrapAngle(whole.thetaStart + lo), thetaEnd = CylMath.WrapAngle(whole.thetaStart + hi),
        });
        stubs.Add((stub, whole));
        e.plat = stub;
    }

    void SmashPlatform(Platform p) => SmashPlatform(p, GameTuning.I.PlatformRespawnTime);

    void SmashPlatform(Platform p, float respawn, bool hammer = false) // hammer: a breaker smashed it (else the yellow rules)
    {
        if (p.broken) return; // two rules (or a rule and a hammer) on the same platform
        p.broken = true;
        p.fuse = 0f; // a countdown cut short by another rule: comes back without one
        p.mesh.SetActive(false);
        smashed.Add((p, respawn));
        var col = GameConstants.Hex(p.breakable ? 0xfde047 : 0x38bdf8); // yellow platform / normal (breaker target) rim colour
        for (int k = 0; k < p.lengthCells; k += 2)
        {
            float th = CylMath.CellToTheta(p.startCell + k);
            OrbitFXKit.OrbitFX.Spawn(OrbitFXKit.OrbitFX.PlatformBreak, CylMath.CylToWorld(th, p.y - 0.15f), FacingOut(th), col);
        }
        // from the platform's point nearest the player (its whole length breaks at once)
        var pl = PlayerController.Instance;
        float st = pl == null ? p.thetaStart
            : p.isFullRing || CylMath.IsAngleInArc(pl.Theta, p.thetaStart, p.thetaEnd, false) ? pl.Theta
            : Mathf.Abs(CylMath.AngleDiff(pl.Theta, p.thetaStart)) < Mathf.Abs(CylMath.AngleDiff(pl.Theta, p.thetaEnd)) ? p.thetaStart : p.thetaEnd;
        SoundFX.PlatformBreak(hammer, st, p.y);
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
            for (int k = stubs.Count - 1; k >= 0; k--) // the whole platform is back: the kept piece goes, whoever stood on it is on the whole one
            {
                if (stubs[k].whole != p) continue;
                var stub = stubs[k].stub;
                foreach (var en in enemies) if (en.plat == stub) en.plat = p;
                World.Instance.RemovePlatform(stub);
                stubs.RemoveAt(k);
            }
        }
    }

    // Yellow platforms, one rule set for all: each breaks (and comes back PlatformRespawnTime later) when
    // 1. YellowStandTime s after the player first touches it (it blinks meanwhile; leaving or landing again changes nothing),
    // 2. every enemy that started on it is dead (once; never if none started there),
    // 3. a boss (ground boss, flying boss, king spider) is over, under or in it (every time it passes).
    void UpdateBreakConditions(PlayerController player, float dt)
    {
        var world = World.Instance;
        var on = player.OnGround ? PlatformAt(world, player.Theta, player.Y) : null;
        if (on != null && on.breakable && on.fuse <= 0f) on.fuse = GameTuning.I.YellowStandTime; // a touch lights the fuse; it runs to the end
        foreach (var p in world.Platforms)
        {
            if (!p.breakable || p.broken) continue;
            if (p.fuse > 0f)
            {
                p.fuse -= dt;
                p.mesh.SetActive(Mathf.Repeat(p.fuse * 8f, 1f) < 0.6f); // blink while counting down
                if (p.fuse <= 0f) { SmashPlatform(p); continue; }
            }
            if (!p.breakFired && RidersDead(p)) { p.breakFired = true; SmashPlatform(p); }
            else if (BossPasses(p)) SmashPlatform(p);
        }
    }

    // A boss body horizontally over, under or in p, at any height. The king standing on p itself does not count.
    bool BossPasses(Platform p)
    {
        var g = GameTuning.I;
        if (boss != null && Overlaps(p, boss.theta, CylMath.Arc(g.BossContactArc))) return true;
        if (king == null || (!king.airborne && king.plat == p && Mathf.Abs(king.y - p.y) < 0.05f)) return false;
        return Overlaps(p, king.theta, CylMath.Arc(g.EnemyContactArc * king.hitScale));
    }

    static bool Overlaps(Platform p, float theta, float half) => CylMath.IsAngleInArc(theta, p.thetaStart, p.thetaEnd, p.isFullRing)
        || Mathf.Min(Mathf.Abs(CylMath.AngleDiff(theta, p.thetaStart)), Mathf.Abs(CylMath.AngleDiff(theta, p.thetaEnd))) < half;

    // Every enemy that started on p is dead (none started there: never).
    bool RidersDead(Platform p)
    {
        bool any = false;
        foreach (var (rp, e) in riders) if (rp == p) { any = true; if (enemies.Contains(e)) return false; }
        return any;
    }

    // A breaker killed mid-tell (or cleared with its wave) takes its warning with it.
    static void CancelBreak(Enemy e) => BreakWarnOff(e);

    // The target glows red until the hammer lands: a copy of its mesh (all submeshes as one) puffed 0.03 out along the
    // normals, in the king lap warning's translucent red, fading in and pulsing the same way (KingLapWarn*).
    void BreakWarn(Enemy e, float dt)
    {
        var g = GameTuning.I;
        if (e.breakWarn == null)
        {
            var src = e.breakTarget.mesh.GetComponent<MeshFilter>();
            if (src == null) return;
            var m = Object.Instantiate(src.sharedMesh);
            var vs = m.vertices; var ns = m.normals;
            for (int i = 0; i < vs.Length; i++) vs[i] += ns[i] * 0.03f;
            m.vertices = vs; m.SetTriangles(m.triangles, 0); m.subMeshCount = 1; m.RecalculateBounds();
            e.breakWarnMat = Build.UnlitTransparent(GameConstants.Hex(0xef4444, 0f));
            e.breakWarn = Build.MeshObject("BreakWarn", e.breakTarget.mesh.transform, m, e.breakWarnMat); // rides a moving platform
            e.breakWarn.transform.localPosition = Vector3.zero; e.breakWarn.transform.localRotation = Quaternion.identity; e.breakWarn.transform.localScale = Vector3.one;
            e.breakWarnT = 0f;
        }
        e.breakWarnT += dt;
        float pulse = 0.75f + 0.25f * Mathf.Sin(e.breakWarnT * Mathf.PI * 2f * g.KingLapWarnPulse);
        var c = e.breakWarnMat.color; c.a = g.KingLapWarnAlpha * Mathf.Clamp01(e.breakWarnT / g.KingLapWarnFadeIn) * pulse;
        e.breakWarnMat.color = c;
    }

    static void BreakWarnOff(Enemy e)
    {
        if (e.breakWarn == null) return;
        Destroy(e.breakWarn.GetComponent<MeshFilter>().sharedMesh); Destroy(e.breakWarn); Destroy(e.breakWarnMat);
        e.breakWarn = null;
    }
}
