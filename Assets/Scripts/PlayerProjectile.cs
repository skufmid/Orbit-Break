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
    Ramp riding;         // ramp whose slope it follows (shot height above the surface); null = flies level
    bool bonked;         // flew into a ramp's body from below / the side (not at riding height): bursts
    float armFrom;       // TraveledAngle at which it can hit the player (re-set by each mirror bounce)
    public readonly HashSet<object> HitTargets = new HashSet<object>(); // piercing: skip these while the shot passes through them
    public readonly HashSet<object> DamagedOnce = new HashSet<object>(); // enemies this shot really hit: meeting one again (next lap) kills it

    readonly List<(Material m, float a)> fadeMats = new List<(Material, float)>();
    Transform ring;
    Vector3 visOffset; float visAge; // muzzle -> gameplay line, shrinks to zero over MuzzleBlendTime (visual only)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { All.Clear(); } // domain reload may be off

    public static PlayerProjectile Fire(float playerTheta, float playerY, int dir)
    {
        var t = Build.Spawn("PlayerShot", null);
        var go = t.gameObject;
        go.name = "PlayerProjectile";
        var pr = go.AddComponent<PlayerProjectile>();
        pr.ring = Build.Child(t, "Model/Ring");
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { var m = r.material; pr.fadeMats.Add((m, m.color.a)); } // fade from each part's own alpha
        pr.Dir = dir;
        pr.Theta = playerTheta;
        pr.Y = playerY + GameConstants.ShotHeight;
        pr.armFrom = CylMath.Arc(GameTuning.I.ProjArmAngle);
        pr.Move(CylMath.Arc(0.22f)); // spawn offset in front of the gun (not counted as travel); a mirror the player touches still catches it

        var pc = PlayerController.Instance;
        if (pc != null)
        {
            pr.visOffset = pc.MuzzleWorld - CylMath.CylToWorld(pr.Theta, pr.Y);
            OrbitFXKit.OrbitFX.Spawn(OrbitFXKit.OrbitFX.GunMuzzle, pc.MuzzleWorld, CylMath.Facing(playerTheta, dir));
        }
        go.transform.SetPositionAndRotation(CylMath.CylToWorld(pr.Theta, pr.Y) + pr.visOffset, CylMath.Facing(pr.Theta, dir));
        All.Add(pr);
        SoundFX.PlayerShot();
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
        if (bonked) { StageController.ShotHitFx(Theta, Y, Dir, VDir, StageController.ShotColor); Destroy(gameObject); return; }
        if (Y < 0f || Y > GameConstants.CylHeight - 2.2f) // a vertical shot hit the ground or left the top of the cylinder
        {
            StageController.ShotHitFx(Theta, Mathf.Clamp(Y, 0.2f, GameConstants.CylHeight), Dir, VDir, StageController.ShotColor);
            Destroy(gameObject);
            return;
        }
        if (World.Instance != null && World.Instance.InWall(Theta, Y, GameTuning.I.WallShotMargin)) // walls stop every shot
        {
            StageController.ShotHitFx(Theta, Y, Dir, VDir, GameConstants.Hex(0xa78bfa)); // walls: purple sparks
            SoundFX.WallHit(Theta, Y);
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
        visAge += dt;
        var prevPos = transform.position;
        transform.position = CylMath.CylToWorld(Theta, Y) + visOffset * Mathf.Max(0f, 1f - visAge / GameTuning.I.MuzzleBlendTime);
        var moved = transform.position - prevPos; // nose along the drawn path: ramps, vertical shots and mirror bounces included
        if (moved.sqrMagnitude > 1e-8f) transform.rotation = Quaternion.LookRotation(moved, CylMath.Outward(Theta));

        // Piercing enemy/boss hits; a shield block ends the shot.
        if (StageController.Instance != null && StageController.Instance.ProjectileHits(this)) { Destroy(gameObject); return; }

        // Self-collision: the returning shot attacks the player.
        var player = PlayerController.Instance;
        if (Armed && Alpha > 0.15f && player != null)
        {
            float yDist = Mathf.Abs(Y - (player.Y + 0.68f));
            if (player.ShotTouches(Theta, CylMath.Arc(GameTuning.I.OwnShotHitArc) * CylMath.PlayRadius) && yDist < GameTuning.I.ProjRadius + GameTuning.I.OwnShotHitHalfY)
            {
                StageController.PlayerHitFx(player, Theta, OrbitFXKit.OrbitFX.GunHit, StageController.ShotColor); // the shot's spark, off the character
                Destroy(gameObject);
                player.Damage("Hit by your own shot that came around the cylinder!", GameTuning.I.PlayerShotDamage, true);
            }
        }
    }

    // Sent straight back (a reflect shield): same shot, reversed; like a mirror bounce it can't hurt the player at once.
    public void Reflect()
    {
        Dir = -Dir; riding = null;
        Armed = false;
        armFrom = TraveledAngle + CylMath.Arc(GameTuning.I.ProjArmAngle);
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
            if (VDir == 0) MoveAlong(best);
            else Y += VDir * best * CylMath.PlayRadius;
            step -= best;
            if (hit == null) return;

            Theta = hit.theta; Y = hit.y; // snap to the centre so chained mirrors on the same column/height line up
            int s = hit.slash ? 1 : -1;
            if (VDir == 0) { VDir = s * Dir; Dir = 0; riding = null; } else { Dir = s * VDir; VDir = 0; }
            Armed = false; // a bounce next to the player must not hit it at once
            armFrom = TraveledAngle - step + CylMath.Arc(GameTuning.I.ProjArmAngle);
            StageController.SpawnExplosion(Theta, Y, 0x67e8f9, 8);
        }
    }

    // Horizontal move in steps of at most RampStep cells: a shot reaching a ramp at shot height above its surface rides the
    // slope up or down; past the ramp's end it flies level at that end's height.
    void MoveAlong(float step)
    {
        var ramps = World.Instance != null ? World.Instance.Ramps : null;
        if (ramps == null || ramps.Count == 0) { Theta = CylMath.WrapAngle(Theta + Dir * step); return; }
        float maxStep = CylMath.Rad(RampStep);
        while (step > 0f)
        {
            float d = Mathf.Min(step, maxStep);
            step -= d;
            Theta = CylMath.WrapAngle(Theta + Dir * d);
            if (riding != null)
            {
                if (CylMath.IsAngleInArc(Theta, riding.thetaStart, riding.thetaEnd, false)) Y = riding.Height(Theta) + GameConstants.ShotHeight;
                else
                {
                    float f = Dir > 0 ? 1f : 0f; // left through the +theta end or the -theta end
                    Y = riding.y + GameConstants.TierSpacing * (riding.dir > 0 ? f : 1f - f) + GameConstants.ShotHeight;
                    riding = null;
                }
                continue;
            }
            foreach (var r in ramps)
            {
                if (!CylMath.IsAngleInArc(Theta, r.thetaStart, r.thetaEnd, false)) continue;
                float h = r.Height(Theta), on = h + GameConstants.ShotHeight;
                if (Mathf.Abs(Y - on) <= 0.1f + GameConstants.TierSpacing / r.lengthCells * RampStep) { riding = r; Y = on; break; }
                if (Y < h + 0.3f && Y > h - r.thickness - 0.2f) { bonked = true; return; } // into the slab (its underside or edge), well below riding height
            }
        }
    }
    const float RampStep = 0.25f; // cells

    static void SetAlpha(Material m, float a)
    {
        var c = m.color; c.a = a; m.color = c;
    }
}
