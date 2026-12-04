using UnityEngine;

public partial class StageController
{
    class Shot { public float theta, y, speed, life; public int dir; public bool missile, bomb; public Transform t; public float size = 1f; public int damage; public float homing, strongHome; } // strongHome: seconds left of strong height tracking (boss missiles) // homing: vertical units/s toward the player's chest // size scales the hit box; damage 0 = EnemyDamage
    class Particle { public Transform t; public Material mat; public Vector3 v; public float life; }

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
                bool hit = Mathf.Abs(CylMath.AngleDiff(s.theta, player.Theta)) < CylMath.Arc(GameTuning.I.EnemyShotHitArc) && Mathf.Abs(s.y - (player.Y + 0.65f)) < GameTuning.I.EnemyShotHitHalfY;
                if (burst || hit)
                {
                    SpawnExplosion(s.theta, s.y + 0.2f, 0xf97316, 12);
                    SoundFX.Bomb();
                    Destroy(s.t.gameObject);
                    shots.RemoveAt(i);
                    if (hit) player.Damage("보스의 폭탄에 피격되었습니다.");
                }
                continue;
            }
            s.theta = CylMath.WrapAngle(s.theta + s.dir * s.speed * dt);
            float lastY = s.y;
            if (s.strongHome > 0f) { s.strongHome -= dt; s.y += (player.Y + 0.65f - s.y) * (1f - Mathf.Exp(-GameTuning.I.BossMissileStrongRate * dt)); } // closes most of the height gap fast
            else if (s.homing > 0f) s.y = Mathf.MoveTowards(s.y, player.Y + 0.65f, s.homing * dt);
            s.life -= dt;
            if (s.life <= 0f) { Destroy(s.t.gameObject); shots.RemoveAt(i); continue; }
            s.t.position = CylMath.CylToWorld(s.theta, s.y);
            if (World.Instance.InWall(s.theta, s.y, GameTuning.I.WallEnemyShotMargin)) { SpawnExplosion(s.theta, s.y, 0xa78bfa, 8); Destroy(s.t.gameObject); shots.RemoveAt(i); continue; }
            if (s.missile && dt > 0f) // nose along the flight, pitched by the homing climb/dive
                s.t.rotation = Quaternion.LookRotation(CylMath.Tangent(s.theta) * (s.dir * s.speed * CylMath.PlayRadius) + Vector3.up * ((s.y - lastY) / dt), Vector3.up);
            if (Mathf.Abs(CylMath.AngleDiff(s.theta, player.Theta)) < CylMath.Arc(GameTuning.I.EnemyShotHitArc * s.size) && Mathf.Abs(s.y - (player.Y + 0.65f)) < GameTuning.I.EnemyShotHitHalfY * s.size)
            {
                Destroy(s.t.gameObject);
                shots.RemoveAt(i);
                if (s.damage > 0) player.Damage("적의 에너지탄에 피격되었습니다.", s.damage);
                else player.Damage("적의 에너지탄에 피격되었습니다.");
            }
        }
    }

    void UpdateParticles(float dt)
    {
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
