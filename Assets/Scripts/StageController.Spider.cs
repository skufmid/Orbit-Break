using UnityEngine;

// Melee spider: patrols its platform like a walker (Prefabs/Spider, the AI Spider model). A player shot coming at its face
// (arriving within SpiderSenseTime) makes it leap under the nearest platform SpiderClingTiers above (1..2 tiers; climb and
// drop times grow with the gap); the shot it dodged flies on under it. It hangs for SpiderHangTime and drops back. Hanging,
// its hit box is where its upside-down body is (just under that platform), so a shot along its old tier can hit it. It never notices a shot from behind, and
// it can't climb again until it has landed (and, the plain spider, SpiderClingCooldown after that), so a shot timed to the drop hits. No platform above: it can't dodge.
// King spider (1-5 boss, Prefabs/KingSpider): the same dodge, plus chasing, web spit and a pounce (StageController.KingSpider).
public partial class StageController
{
    void SpawnSpider(Platform p, float theta, int dir)
    {
        var e = new Enemy
        {
            spider = true, theta = theta, y = p.y, baseY = p.y, plat = p, dir = dir,
            hp = GameTuning.I.SpiderHp, hitScale = GameTuning.I.SpiderScale, speed = CylMath.Rad(GameTuning.I.SpiderSpeed), walkPhase = Random.value * 6f,
        };
        BuildSpiderMesh(e, "Spider");
        enemies.Add(e);
    }

    void BuildSpiderMesh(Enemy e, string prefab)
    {
        e.t = Build.Spawn(prefab, entityRoot);
        e.anim = e.t.GetComponentInChildren<Animation>();
        if (e.anim == null || e.anim["Walk"] == null || e.anim["Idle"] == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 '{prefab}'에 Walk·Idle 클립이 있는 Animation이 없습니다.");
        e.anim["Walk"].speed = GameTuning.I.WalkerAnimSpeed;
        e.anim.Play("Walk");
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
    }

    void UpdateSpider(Enemy e, PlayerController player, World world, float dt)
    {
        int was = e.state;
        if (SpiderDodge(e, world, dt, GameTuning.I.SpiderClingMinTiers, GameTuning.I.SpiderClingMaxTiers)) { if (e.lift < 0.5f && TouchesPlayer(e.theta, e.baseY, player)) ContactHit(e, player); }
        else UpdateWalker(e, player, world, dt); // patrol, falls with a smashed platform, contact damage
        if (e.state != was) // dodge: up to the platform above, hanging under it, letting go
        {
            if (e.state == 1) SoundFX.SpiderLeap(e.theta, e.baseY);
            else if (e.state == 2) SoundFX.SpiderCling(e.theta, e.baseY + e.lift);
            else if (e.state == 3) SoundFX.SpiderDrop(e.theta, e.baseY + e.lift);
        }
    }

    // Nearest standing platform minTiers..maxTiers above y at theta (null: nothing to cling to).
    static Platform CeilingAbove(World world, float theta, float y, int minTiers, int maxTiers)
    {
        for (int k = minTiers; k <= maxTiers; k++)
        {
            float cy = y + k * GameConstants.TierSpacing;
            var p = PlatformAt(world, theta, cy);
            if (p != null) return p;
            foreach (var c in world.Ceilings) // a ceiling piece is as good as a platform's underside
                if (Mathf.Abs(c.y - cy) < 0.1f && CylMath.IsAngleInArc(theta, c.thetaStart, c.thetaEnd, c.isFullRing)) return c;
        }
        return null;
    }

    // Climb / hang / drop under a platform minTiers..maxTiers above. Returns false while the spider is on its feet and free
    // to do its own thing (state 0). Climb and drop both take SpiderClimbTime per tier of the gap (same speed up and down).
    bool SpiderDodge(Enemy e, World world, float dt, int minTiers, int maxTiers)
    {
        var g = GameTuning.I;
        if (e.state == 0)
        {
            if (e.clingCooldown > 0f) { e.clingCooldown -= dt; return false; } // just back on its feet: no new cling yet
            if (e.airborne) return false;
            ShotArrivals(e, e.y, out float minus, out float plus);
            bool shotAtFace = (e.dir > 0 ? plus : minus) <= g.SpiderSenseTime;
            if (!shotAtFace) return false;
            var ceil = CeilingAbove(world, e.theta, e.y, minTiers, maxTiers);
            if (ceil == null) return false;
            float speed = CylMath.Rad(g.ProjSpeed);
            foreach (var pr in PlayerProjectile.All) // the shot it dodges passes under it; later shots can hit it hanging
                if (pr.Dir == -e.dir && Mathf.Abs(pr.Y - (e.y + g.EnemyHitCenterY)) < g.ProjRadius + g.EnemyHitHalfY
                    && Mathf.Repeat(CylMath.AngleDiff(e.theta, pr.Theta) * pr.Dir, Mathf.PI * 2f) / speed <= g.SpiderSenseTime) pr.HitTargets.Add(e);
            e.ceil = ceil;
            e.state = 1;
            e.baseY = e.y;
            e.anim.CrossFade("Idle", 0.1f);
        }

        int gap = Mathf.Max(1, Mathf.RoundToInt((e.ceil.y - e.baseY) / GameConstants.TierSpacing));
        float hang = e.kingSpider ? KingHang(e) : g.SpiderHangHeight + (gap - 1) * GameConstants.TierSpacing; // the body ends up under that platform, as for one tier
        if (e.state == 1 && (e.lift += hang / (g.SpiderClimbTime * gap) * dt) >= hang) { e.lift = hang; e.state = 2; e.stateTimer = g.SpiderHangTime; }
        else if (e.state == 2 && (e.stateTimer -= dt) <= 0f) e.state = 3; // fixed hang: a shot timed for the drop gets it
        else if (e.state == 3 && (e.lift -= hang / (g.SpiderClimbTime * gap) * dt) <= 0f)
        {
            e.lift = 0f; e.state = 0;
            if (!e.kingSpider) e.clingCooldown = g.SpiderClingCooldown; // the plain spider walks on a while before it can cling again
            e.anim.CrossFade("Walk", 0.1f);
        }
        if (e.ceil.broken && e.state != 3) e.state = 3; // ceiling smashed: let go

        float k = e.lift / hang;
        // Flips over onto the underside of the platform above (feet up, hanging under it).
        float ceilingFeet = e.ceil.y - e.baseY - e.ceil.thickness; // feet on the underside (platform 0.36, ceiling thicker)
        float feet = e.baseY + k * ceilingFeet, c = g.EnemyHitCenterY * e.hitScale;
        e.y = feet + c * (Mathf.Cos(Mathf.PI * k) - 1f); // hit box centre (e.y + c) = the body centre as it turns over: c below its feet when hanging
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, feet), CylMath.Facing(e.theta, e.dir) * Quaternion.Euler(0f, 0f, 180f * k));
        return true;
    }
}
