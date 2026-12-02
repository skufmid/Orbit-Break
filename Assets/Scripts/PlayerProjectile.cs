using System.Collections.Generic;
using UnityEngine;

// Giant slow projectile: orbits the cylinder, fades from 1.15 rev, vanishes at 1.5 rev,
// and hurts the player when it comes back around. Level mirrors (World.Mirrors) turn it 90 degrees: horizontal (Dir) <->
// vertical (VDir). Its life is total distance travelled, counted as ring angle (1.5 laps = 54 cells at 36).
public class PlayerProjectile : MonoBehaviour
{
    public static readonly List<PlayerProjectile> All = new List<PlayerProjectile>(); // live shots; cleared on stage change

    public float Theta, Y, TraveledAngle, Alpha = 1f;
    public int Dir;      // +1/-1 moving along theta, 0 while vertical
    public int VDir;     // +1 up / -1 down while vertical, 0 while horizontal
    public bool Armed;
    float armFrom;       // TraveledAngle at which it can hit the player (re-set by each mirror bounce)
    public bool Powered; // fired during power: x2 damage and a red look for its whole life
    public readonly HashSet<object> HitTargets = new HashSet<object>(); // piercing: each enemy/boss hit once

    Material coreMat, auraMat, ringMat;
    Transform ring, ring2;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); } // domain reload may be off

    public static PlayerProjectile Fire(float playerTheta, float playerY, int dir)
    {
        var go = new GameObject("PlayerProjectile");
        var pr = go.AddComponent<PlayerProjectile>();
        pr.Dir = dir;
        pr.Theta = playerTheta;
        pr.Y = playerY + GameConstants.ShotHeight;
        pr.armFrom = CylMath.Arc(GameConstants.ProjArmAngle);
        pr.Move(CylMath.Arc(0.22f)); // spawn offset in front of the gun (not counted as travel); a mirror the player touches still catches it
        pr.Powered = PlayerController.Instance != null && PlayerController.Instance.PowerTime > 0f;

        const float R = GameConstants.ProjRadius;
        bool pw = pr.Powered;
        pr.coreMat = Build.UnlitTransparent(GameConstants.Hex(pw ? 0xfff7ed : 0xfef08a, 1f));
        pr.auraMat = Build.UnlitTransparent(GameConstants.Hex(pw ? 0xef4444 : 0xf59e0b, 0.45f));
        pr.ringMat = Build.UnlitTransparent(GameConstants.Hex(pw ? 0xfbbf24 : 0x38bdf8, 0.85f));
        Build.Prim(PrimitiveType.Sphere, go.transform, Vector3.zero, Vector3.one * R * 0.62f * 2f, pr.coreMat, "Core");
        Build.Prim(PrimitiveType.Sphere, go.transform, Vector3.zero, Vector3.one * R * (pw ? 2.3f : 2f), pr.auraMat, "Aura");
        pr.ring = Build.MeshObject("Ring", go.transform, Build.Torus(R * 1.08f, pw ? 0.09f : 0.055f, 8, 28), pr.ringMat).transform;
        pr.ring.localRotation = Quaternion.Euler(90f, 0f, 0f); // Three torus starts in the XY plane
        if (pw) pr.ring2 = Build.MeshObject("Ring2", go.transform, Build.Torus(R * 1.22f, 0.09f, 8, 28), pr.ringMat).transform; // crossed second ring

        go.transform.position = CylMath.CylToWorld(pr.Theta, pr.Y);
        All.Add(pr);
        SoundFX.Shoot();
        return pr;
    }

    void OnDestroy() => All.Remove(this);

    void Update()
    {
        if (!GameManager.IsPlaying) return;
        float dt = GameManager.Dt;

        float dTheta = CylMath.Rad(GameConstants.ProjSpeed) * dt;
        TraveledAngle += dTheta;
        Move(dTheta);
        if (Y < 0f || Y > GameConstants.CylHeight - 2.2f) // a vertical shot hit the ground or left the top of the cylinder
        {
            StageController.SpawnExplosion(Theta, Mathf.Clamp(Y, 0.2f, GameConstants.CylHeight), 0xfbbf24, 10);
            Destroy(gameObject);
            return;
        }
        if (World.Instance != null && World.Instance.InWall(Theta, Y, 0.2f)) // walls stop every shot
        {
            StageController.SpawnExplosion(Theta, Y, 0xa78bfa, 12);
            Destroy(gameObject);
            return;
        }
        var heart = World.Instance != null ? World.Instance.HeartAt(Theta, Y) : null;
        if (heart != null && StageController.Instance != null) // any of my shots, armed or not, reflected or not
        {
            Destroy(gameObject);
            StageController.Instance.BreakHeart(heart);
            return;
        }
        if (!Armed && TraveledAngle >= armFrom) Armed = true;

        Alpha = 1f;
        if (TraveledAngle >= GameConstants.ProjFadeStart)
            Alpha = Mathf.Max(0f, 1f - (TraveledAngle - GameConstants.ProjFadeStart) / (GameConstants.ProjMaxAngle - GameConstants.ProjFadeStart));

        if (TraveledAngle >= GameConstants.ProjMaxAngle)
        {
            Destroy(gameObject);
            return;
        }

        SetAlpha(coreMat, Alpha);
        SetAlpha(auraMat, 0.45f * Alpha);
        SetAlpha(ringMat, 0.85f * Alpha);
        transform.localScale = Vector3.one * (0.75f + 0.25f * Alpha);
        ring.Rotate(dt * 4.5f * Mathf.Rad2Deg, dt * 3.0f * Mathf.Rad2Deg, 0f, Space.Self);
        if (ring2 != null) ring2.Rotate(0f, -dt * 5f * Mathf.Rad2Deg, dt * 3.5f * Mathf.Rad2Deg, Space.Self);
        transform.position = CylMath.CylToWorld(Theta, Y);

        // Piercing enemy/boss hits; a shield block ends the shot.
        if (StageController.Instance != null && StageController.Instance.ProjectileHits(this)) { Destroy(gameObject); return; }

        // Self-collision: the returning shot attacks the player.
        var player = PlayerController.Instance;
        if (Armed && Alpha > 0.15f && player != null)
        {
            float angDist = Mathf.Abs(CylMath.AngleDiff(Theta, player.Theta));
            float yDist = Mathf.Abs(Y - (player.Y + 0.68f));
            if (angDist < CylMath.Arc(0.17f) && yDist < GameConstants.ProjRadius + 0.5f)
            {
                StageController.SpawnExplosion(Theta, Y, 0xfbbf24, 18);
                Destroy(gameObject);
                player.Damage("원기둥을 돌아온 내 투사체에 피격되었습니다!", GameConstants.PlayerShotDamage);
            }
        }
    }

    // Moves `step` (ring angle; vertical moves cover the same arc length), bouncing off each mirror whose centre it passes.
    void Move(float step)
    {
        var mirrors = World.Instance != null ? World.Instance.Mirrors : null;
        for (int bounces = 0; bounces < 4; bounces++)
        {
            Mirror hit = null;
            float best = step;
            if (mirrors != null)
                foreach (var m in mirrors)
                {
                    float ahead = VDir == 0 ? CylMath.AngleDiff(m.theta, Theta) * Dir : CylMath.Rad((m.y - Y) * VDir);
                    float off = VDir == 0 ? Mathf.Abs(m.y - Y) : CylMath.PlayRadius * Mathf.Abs(CylMath.AngleDiff(m.theta, Theta));
                    if (ahead > 0f && ahead <= best && off < GameConstants.MirrorCatch) { hit = m; best = ahead; } // > 0: not the one it sits on
                }
            if (VDir == 0) Theta = CylMath.WrapAngle(Theta + Dir * best);
            else Y += VDir * best * CylMath.PlayRadius;
            step -= best;
            if (hit == null) return;

            Theta = hit.theta; Y = hit.y; // snap to the centre so chained mirrors on the same column/height line up
            int s = hit.slash ? 1 : -1;
            if (VDir == 0) { VDir = s * Dir; Dir = 0; } else { Dir = s * VDir; VDir = 0; }
            Armed = false; // a bounce next to the player must not hit it at once
            armFrom = TraveledAngle - step + CylMath.Arc(GameConstants.ProjArmAngle);
            StageController.SpawnExplosion(Theta, Y, 0x67e8f9, 8);
        }
    }

    static void SetAlpha(Material m, float a)
    {
        var c = m.color; c.a = a; m.color = c;
    }
}
