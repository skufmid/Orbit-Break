using System.Collections.Generic;
using UnityEngine;

// Giant slow projectile: fades from ProjFadeCells, vanishes at ProjRangeCells (55 cells of travel),
// ignores hearts for the last ProjNoHeartLastCells, and hurts the player when it comes back around. Level mirrors (World.Mirrors) turn it 90 degrees: horizontal (Dir) <->
// vertical (VDir). Its life is total distance travelled, counted as ring angle (cells via CylMath.Rad).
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

    readonly List<(Material m, float a)> fadeMats = new List<(Material, float)>();
    Transform ring, ring2;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); } // domain reload may be off

    public static PlayerProjectile Fire(float playerTheta, float playerY, int dir)
    {
        bool pw = PlayerController.Instance != null && PlayerController.Instance.PowerTime > 0f;
        var t = Build.Spawn(pw ? "PlayerShotPowered" : "PlayerShot", null);
        var go = t.gameObject;
        go.name = "PlayerProjectile";
        var pr = go.AddComponent<PlayerProjectile>();
        pr.Powered = pw;
        pr.ring = Build.Child(t, "Ring");
        if (pw) pr.ring2 = Build.Child(t, "Ring2");
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { var m = r.material; pr.fadeMats.Add((m, m.color.a)); } // fade from each part's own alpha
        pr.Dir = dir;
        pr.Theta = playerTheta;
        pr.Y = playerY + GameConstants.ShotHeight;
        pr.armFrom = CylMath.Arc(GameTuning.I.ProjArmAngle);
        pr.Move(CylMath.Arc(0.22f)); // spawn offset in front of the gun (not counted as travel); a mirror the player touches still catches it

        go.transform.position = CylMath.CylToWorld(pr.Theta, pr.Y);
        All.Add(pr);
        SoundFX.Shoot();
        return pr;
    }

    void OnDestroy()
    {
        All.Remove(this);
        foreach (var (m, _) in fadeMats) Destroy(m);
    }

    void Update()
    {
        if (!GameManager.IsPlaying) return;
        float dt = GameManager.Dt;

        float dTheta = CylMath.Rad(GameTuning.I.ProjSpeed) * dt;
        TraveledAngle += dTheta;
        Move(dTheta);
        if (Y < 0f || Y > GameConstants.CylHeight - 2.2f) // a vertical shot hit the ground or left the top of the cylinder
        {
            StageController.SpawnExplosion(Theta, Mathf.Clamp(Y, 0.2f, GameConstants.CylHeight), 0xfbbf24, 10);
            Destroy(gameObject);
            return;
        }
        if (World.Instance != null && World.Instance.InWall(Theta, Y, GameTuning.I.WallShotMargin)) // walls stop every shot
        {
            StageController.SpawnExplosion(Theta, Y, 0xa78bfa, 12);
            Destroy(gameObject);
            return;
        }
        var heart = World.Instance != null ? World.Instance.HeartAt(Theta, Y) : null;
        if (heart != null && StageController.Instance != null && TraveledAngle < GameTuning.I.ProjNoHeartStart) // any of my shots, armed or not, reflected or not
        {
            Destroy(gameObject);
            StageController.Instance.BreakHeart(heart);
            return;
        }
        if (!Armed && TraveledAngle >= armFrom) Armed = true;

        Alpha = 1f;
        if (TraveledAngle >= GameTuning.I.ProjFadeStart)
            Alpha = Mathf.Max(0f, 1f - (TraveledAngle - GameTuning.I.ProjFadeStart) / (GameTuning.I.ProjMaxAngle - GameTuning.I.ProjFadeStart));

        if (TraveledAngle >= GameTuning.I.ProjMaxAngle)
        {
            Destroy(gameObject);
            return;
        }

        foreach (var (m, a) in fadeMats) SetAlpha(m, a * Alpha);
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
            if (angDist < CylMath.Arc(0.17f) && yDist < GameTuning.I.ProjRadius + 0.5f)
            {
                StageController.SpawnExplosion(Theta, Y, 0xfbbf24, 18);
                Destroy(gameObject);
                player.Damage("원기둥을 돌아온 내 투사체에 피격되었습니다!", GameTuning.I.PlayerShotDamage);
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
            armFrom = TraveledAngle - step + CylMath.Arc(GameTuning.I.ProjArmAngle);
            StageController.SpawnExplosion(Theta, Y, 0x67e8f9, 8);
        }
    }

    static void SetAlpha(Material m, float a)
    {
        var c = m.color; c.a = a; m.color = c;
    }
}
