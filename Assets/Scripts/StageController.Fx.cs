using OrbitFXKit;
using UnityEngine;

public partial class StageController
{
    class Shot { public float theta, y, speed, life; public int dir; public bool missile, bomb; public Transform t; public float size = 1f; public int damage; public float homing, strongHome, vy; public int fly; } // fly: its sound in flight (SoundFX.MoveFly) // vy: straight-line climb/dive (units/s), aimed boss missiles // strongHome: seconds left of strong height tracking (boss missiles) // homing: vertical units/s toward the player's chest // size scales the hit box; damage 0 = EnemyDamage
    class Particle { public Transform t; public Material mat; public Vector3 v; public float life; }

    // ---------- OrbitFX particle effects (Assets/OrbitFX, prefabs in Resources/OrbitFX) ----------

    static Color? shotColor;
    // Colour of the player's shot (PlayerBullet neon material): impact sparks take it on.
    public static Color ShotColor
    {
        get
        {
            if (shotColor == null)
            {
                var p = Resources.Load<GameObject>("Prefabs/PlayerShot");
                shotColor = GameConstants.Hex(0xfbbf24);
                if (p != null) // the bullet model's yellow neon rim (its core is near-white)
                    foreach (var r in p.GetComponentsInChildren<Renderer>(true))
                        if (r.sharedMaterial != null && r.sharedMaterial.name.Contains("Neon")) { shotColor = r.sharedMaterial.color; break; }
            }
            return shotColor.Value;
        }
    }

    // Facing the camera (the camera always looks at the cylinder from outside).
    static Quaternion FacingOut(float theta) => Quaternion.LookRotation(CylMath.Outward(theta));

    // Player-shot impact: sparks fly back toward where the shot came from (dir = shot's sideways dir, vdir = vertical dir).
    public static void ShotHitFx(float theta, float y, int dir, int vdir, Color color)
    {
        Vector3 back = vdir != 0 ? Vector3.down * vdir : -CylMath.Tangent(theta) * (dir != 0 ? dir : 1);
        OrbitFX.Spawn(OrbitFX.GunHit, CylMath.CylToWorld(theta, y), Quaternion.LookRotation((back + CylMath.Outward(theta) * 0.6f).normalized), color);
    }

    public static void EnemyShotHitFx(float theta, float y, int dir, Color? color = null)
    {
        var rot = Quaternion.LookRotation((-CylMath.Tangent(theta) * dir + CylMath.Outward(theta) * 0.6f).normalized);
        if (color.HasValue) OrbitFX.Spawn(OrbitFX.EnemyProjectileHit, CylMath.CylToWorld(theta, y), rot, color.Value);
        else OrbitFX.Spawn(OrbitFX.EnemyProjectileHit, CylMath.CylToWorld(theta, y), rot);
    }

    // A shot hitting the player: the sparks fly off the character (its body edge facing the shot), back toward the shot.
    public static void PlayerHitFx(PlayerController player, float shotTheta, string fx, Color? color = null)
    {
        var at = player.BodyHitPoint(shotTheta, out int side);
        float th = player.Theta;
        var rot = Quaternion.LookRotation((CylMath.Tangent(th) * side + Vector3.up * 0.35f + CylMath.Outward(th) * 0.6f).normalized);
        if (color.HasValue) OrbitFX.Spawn(fx, at, rot, color.Value);
        else OrbitFX.Spawn(fx, at, rot);
    }

    // Enemy death: fire explosion (spider / walker / drone / breaker; ranged; king spider), cube shatter (shield types).
    static void EnemyDeathFx(Enemy e)
    {
        string fx = e.kingSpider ? OrbitFX.DeathKingSpider
            : e.shield || e.absorb || e.charger || e.pusher ? OrbitFX.DeathShieldGolem
            : e.shooter ? OrbitFX.DeathRanged
            : OrbitFX.DeathSpider;
        OrbitFX.Spawn(fx, CylMath.CylToWorld(e.theta, e.y), FacingOut(e.theta), e.spider && !e.kingSpider ? 0.8f : 1f);
        if (e.kingSpider) SoundFX.BossDie(true);
        else if (e.shield || e.absorb || e.charger || e.pusher) SoundFX.ShieldDie(e.theta, e.y);
        else if (e.shooter) SoundFX.ShooterDie(e.theta, e.y);
        else if (e.breaker) SoundFX.BreakerDie(e.theta, e.y);
        else if (!e.drone) SoundFX.SpiderDie(e.theta, e.y); // spiders and walkers (same model)
    }

    // Ground boss (CubeGolem) death: green data cubes rise while the body dissolves into digits. Flying boss: a big fire burst.
    void BossDeathFx(Boss b)
    {
        if (b.flying)
        {
            OrbitFX.Spawn(OrbitFX.DeathKingSpider, CylMath.CylToWorld(b.theta, b.y), FacingOut(b.theta));
            Destroy(b.t.gameObject);
            return;
        }
        OrbitFX.Spawn(OrbitFX.DeathBossDataCubes, CylMath.CylToWorld(b.theta, b.y), FacingOut(b.theta));
        if (b.anim != null) b.anim.Stop();
        var body = b.t.gameObject;
        var d = OrbitFXDissolve.On(body);
        d.edgeColor = new Color(0.4f, 4f, 1.2f, 1f);
        d.cellSize = 0.18f;
        d.DissolveOut(1.1f, () => Destroy(body));
        Destroy(body, 1.25f); // the stage may be rebuilt before the coroutine ends
    }

    // Boss footsteps: dust kicked back from alternating feet every ~1 cell covered, both feet on landing / turning / a dash stop.
    void BossFootDustFx(Boss b, bool both)
    {
        var fwd = CylMath.Tangent(b.theta) * b.dir;
        var rot = Quaternion.LookRotation(fwd);
        void Dust(int side, float scale) =>
            OrbitFX.Spawn(OrbitFX.BossFootDust, CylMath.CylToWorld(b.theta, b.y) + CylMath.Outward(b.theta) * (0.55f * side) - fwd * 0.3f, rot, scale);
        if (both) { Dust(-1, 1.3f); Dust(1, 1.3f); }
        else { b.stepFoot = b.stepFoot >= 0 ? -1 : 1; Dust(b.stepFoot, 1f); }
    }

    void AddShot(Shot s)
    {
        s.t.SetPositionAndRotation(CylMath.CylToWorld(s.theta, s.y), CylMath.Facing(s.theta, s.dir));
        shots.Add(s);
    }

    public static void SpawnExplosion(float theta, float y, int colorHex = 0xf59e0b, int count = 14)
    {
        var sc = Instance;
        if (sc == null) return;
        var origin = CylMath.CylToWorld(theta, y);
        for (int i = 0; i < count; i++)
        {
            var mat = Build.UnlitTransparent(GameConstants.Hex(colorHex));
            var t = Build.Prim(PrimitiveType.Cube, sc.fxRoot, origin, Vector3.one * 0.16f, mat, "Particle").transform;
            sc.particles.Add(new Particle
            {
                t = t, mat = mat, life = 0.45f + Random.value * 0.25f,
                v = new Vector3((Random.value - 0.5f) * 9f, (Random.value - 0.2f) * 9f, (Random.value - 0.5f) * 9f),
            });
        }
    }

    void UpdateShots(PlayerController player, float dt)
    {
        for (int i = shots.Count - 1; i >= 0; i--)
        {
            var s = shots[i];
            if (s.bomb)
            {
                float prevY = s.y;
                s.y -= s.speed * dt;
                bool burst = s.y <= 0f || World.Instance.InWall(s.theta, s.y);
                foreach (var p in World.Instance.Platforms)
                    if (!p.broken && prevY >= p.y && s.y <= p.y && CylMath.IsAngleInArc(s.theta, p.thetaStart, p.thetaEnd, p.isFullRing)) { burst = true; s.y = p.y; break; }
                s.t.position = CylMath.CylToWorld(s.theta, s.y);
                bool hit = player.ShotTouches(s.theta, CylMath.Arc(GameTuning.I.EnemyShotHitArc) * CylMath.PlayRadius) && Mathf.Abs(s.y - (player.Y + 0.65f)) < GameTuning.I.EnemyShotHitHalfY;
                if (burst || hit)
                {
                    SpawnExplosion(s.theta, s.y + 0.2f, 0xf97316, 12);
                    SoundFX.Bomb(s.theta, s.y);
                    Destroy(s.t.gameObject);
                    shots.RemoveAt(i);
                    if (hit) player.Damage("Hit by the boss's bomb.");
                }
                continue;
            }
            s.theta = CylMath.WrapAngle(s.theta + s.dir * s.speed * dt);
            float lastY = s.y;
            s.y += s.vy * dt;
            if (s.strongHome > 0f) { s.strongHome -= dt; s.y += (player.Y + 0.65f - s.y) * (1f - Mathf.Exp(-GameTuning.I.BossMissileStrongRate * dt)); } // closes most of the height gap fast
            else if (s.homing > 0f) s.y = Mathf.MoveTowards(s.y, player.Y + 0.65f, s.homing * dt);
            s.life -= dt;
            if (s.life <= 0f) { Destroy(s.t.gameObject); shots.RemoveAt(i); continue; }
            s.t.position = CylMath.CylToWorld(s.theta, s.y);
            SoundFX.MoveFly(s.fly, s.theta, s.y); // a shot gone from the list stops its sound (not moved any more)
            if (World.Instance.InWall(s.theta, s.y, GameTuning.I.WallEnemyShotMargin)) { EnemyShotHitFx(s.theta, s.y, s.dir, GameConstants.Hex(0xa78bfa)); Destroy(s.t.gameObject); shots.RemoveAt(i); continue; }
            if (s.missile && dt > 0f) // nose along the flight, pitched by the homing climb/dive
                s.t.rotation = Quaternion.LookRotation(CylMath.Tangent(s.theta) * (s.dir * s.speed * CylMath.PlayRadius) + Vector3.up * ((s.y - lastY) / dt), Vector3.up);
            float hs = s.size * (s.missile ? GameTuning.I.BossMissileHitScale : 1f); // boss missiles: a tighter box, so a jump between / over them clears
            if (player.ShotTouches(s.theta, CylMath.Arc(GameTuning.I.EnemyShotHitArc * hs) * CylMath.PlayRadius) && Mathf.Abs(s.y - (player.Y + 0.65f)) < GameTuning.I.EnemyShotHitHalfY * hs)
            {
                PlayerHitFx(player, s.theta, OrbitFX.EnemyProjectileHit);
                Destroy(s.t.gameObject);
                shots.RemoveAt(i);
                if (s.damage > 0) player.Damage("Hit by an enemy energy shot.", s.damage);
                else player.Damage("Hit by an enemy energy shot.");
            }
        }
    }

    void UpdateParticles(float dt)
    {
        UpdateHitFeel(dt);
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            var pt = particles[i];
            pt.life -= dt;
            if (pt.life <= 0f) { Destroy(pt.t.gameObject); Destroy(pt.mat); particles.RemoveAt(i); continue; }
            pt.t.position += pt.v * dt;
            pt.v.y -= 14f * dt;
            var c = pt.mat.color; c.a = pt.life / 0.7f; pt.mat.color = c;
        }
    }
}
