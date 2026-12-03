using UnityEngine;

// Melee spider: patrols its platform like a walker (Prefabs/Spider, the AI Spider model). A player shot coming at its face
// (arriving within SpiderSenseTime) makes it climb under the platform directly above, lifting its body out of the shot's
// height; it hangs for SpiderHangTime (whatever comes meanwhile) and drops back. It never notices a shot from behind, and
// it can't climb again until it has landed, so a shot timed to the drop hits. No platform above: it can't dodge.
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
        if (SpiderDodge(e, world, dt)) { if (e.lift < 0.5f && TouchesPlayer(e.theta, e.baseY, player)) player.Damage("적과 충돌해 체력을 모두 소진했습니다."); }
        else UpdateWalker(e, player, world, dt); // patrol, falls with a smashed platform, contact damage
    }

    // Climb / hang / drop. Returns false while the spider is on its feet and free to do its own thing (state 0).
    bool SpiderDodge(Enemy e, World world, float dt)
    {
        var g = GameTuning.I;
        if (e.state == 0)
        {
            ShotArrivals(e, e.y, out float minus, out float plus);
            bool shotAtFace = (e.dir > 0 ? plus : minus) <= g.SpiderSenseTime;
            if (!shotAtFace || PlatformAt(world, e.theta, e.y + GameConstants.TierSpacing) == null) return false;
            e.state = 1;
            e.baseY = e.y;
            e.anim.CrossFade("Idle", 0.1f);
        }

        float hang = g.SpiderHangHeight;
        if (e.state == 1 && (e.lift += hang / g.SpiderClimbTime * dt) >= hang) { e.lift = hang; e.state = 2; e.stateTimer = g.SpiderHangTime; }
        else if (e.state == 2 && (e.stateTimer -= dt) <= 0f) e.state = 3; // fixed hang: a shot timed for the drop gets it
        else if (e.state == 3 && (e.lift -= hang / g.SpiderDropTime * dt) <= 0f)
        {
            e.lift = 0f; e.state = 0;
            e.anim.CrossFade("Walk", 0.1f);
        }
        if (PlatformAt(world, e.theta, e.baseY + GameConstants.TierSpacing) == null && e.state != 3) e.state = 3; // ceiling smashed: let go

        e.y = e.baseY + e.lift; // hit box follows the body
        float k = e.lift / hang;
        // Flips over onto the underside of the platform above (feet up, hanging under it).
        float ceilingFeet = GameConstants.TierSpacing - 0.36f;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.baseY + k * ceilingFeet), CylMath.Facing(e.theta, e.dir) * Quaternion.Euler(0f, 0f, 180f * k));
        return true;
    }
}
