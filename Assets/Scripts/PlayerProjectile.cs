using System.Collections.Generic;
using UnityEngine;

// Giant slow projectile: orbits the cylinder, fades from 1.15 rev, vanishes at 1.5 rev,
// and hurts the player when it comes back around.
public class PlayerProjectile : MonoBehaviour
{
    public static readonly List<PlayerProjectile> All = new List<PlayerProjectile>(); // live shots; cleared on stage change
    static int dangerFrame = -1;
    public static bool SelfDanger => dangerFrame == Time.frameCount; // own shot is near the player this frame

    public float Theta, Y, TraveledAngle, Alpha = 1f;
    public int Dir;
    public bool Armed;
    public readonly HashSet<object> HitTargets = new HashSet<object>(); // piercing: each enemy/boss hit once

    Material coreMat, auraMat, ringMat;
    Transform ring;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); dangerFrame = -1; } // domain reload may be off

    public static PlayerProjectile Fire(float playerTheta, float playerY, int dir)
    {
        var go = new GameObject("PlayerProjectile");
        var pr = go.AddComponent<PlayerProjectile>();
        pr.Dir = dir;
        pr.Theta = CylMath.WrapAngle(playerTheta + dir * CylMath.Arc(0.22f));
        pr.Y = playerY + 0.78f;

        const float R = GameConstants.ProjRadius;
        pr.coreMat = Build.UnlitTransparent(GameConstants.Hex(0xfef08a, 1f));
        pr.auraMat = Build.UnlitTransparent(GameConstants.Hex(0xf59e0b, 0.45f));
        pr.ringMat = Build.UnlitTransparent(GameConstants.Hex(0x38bdf8, 0.85f));
        Build.Prim(PrimitiveType.Sphere, go.transform, Vector3.zero, Vector3.one * R * 0.62f * 2f, pr.coreMat, "Core");
        Build.Prim(PrimitiveType.Sphere, go.transform, Vector3.zero, Vector3.one * R * 2f, pr.auraMat, "Aura");
        pr.ring = Build.MeshObject("Ring", go.transform, Build.Torus(R * 1.08f, 0.055f, 8, 28), pr.ringMat).transform;
        pr.ring.localRotation = Quaternion.Euler(90f, 0f, 0f); // Three torus starts in the XY plane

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
        Theta = CylMath.WrapAngle(Theta + Dir * dTheta);
        TraveledAngle += dTheta;
        if (!Armed && TraveledAngle >= CylMath.Arc(GameConstants.ProjArmAngle)) Armed = true;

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
        transform.position = CylMath.CylToWorld(Theta, Y);

        if (StageController.Instance != null) StageController.Instance.ProjectileHits(this); // piercing enemy/boss hits

        // Self-collision: the returning shot attacks the player.
        var player = PlayerController.Instance;
        if (Armed && Alpha > 0.15f && player != null)
        {
            float angDist = Mathf.Abs(CylMath.AngleDiff(Theta, player.Theta));
            float yDist = Mathf.Abs(Y - (player.Y + 0.68f));
            if (angDist < CylMath.Arc(0.7f) && yDist < 1.3f) dangerFrame = Time.frameCount;
            if (angDist < CylMath.Arc(0.17f) && yDist < GameConstants.ProjRadius + 0.5f)
            {
                StageController.SpawnExplosion(Theta, Y, 0xfbbf24, 18);
                Destroy(gameObject);
                player.Damage("원기둥을 돌아온 내 투사체에 피격되었습니다!", GameConstants.PlayerShotDamage);
            }
        }
    }

    static void SetAlpha(Material m, float a)
    {
        var c = m.color; c.a = a; m.color = c;
    }
}
