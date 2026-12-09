using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Player on the cylinder surface (theta, y model from the HTML).
public class PlayerController : MonoBehaviour
{
    public static PlayerController Instance { get; private set; }

    public float Theta;
    public float Y;
    public float Vy;
    public int Facing = 1; // +1 = +theta (right on screen)
    public int Hp = 10; // set to GameTuning.MaxHp in Awake
    public float Invuln;
    public bool OnGround;
    public bool HoldFire; // set when a press skipped the camera intro: no shot until the button is released
    public bool Frozen { get; private set; } // entering the exit door (teleport dissolve): no input, no movement

    public void SetFrozen(bool frozen)
    {
        Frozen = frozen;
        if (frozen) { Invuln = 0f; model.gameObject.SetActive(true); } // no blink while dissolving
    }

    public event Action<string> Damaged;     // reason text (HUD flash)

    Platform standPlat, dropPlat; // standing platform / the one being dropped through (ignored until the next landing)
    float jumpBuffer, coyoteTime, shootCooldown, shootAnim;
    float fallTime; // seconds falling so far (vy < 0): falling gravity ramps from Gravity to FallGravity over FallGravityRampTime
    float pushTime, pushVel; // knock-back from a charging shield soldier (rad/s while pushTime > 0)
    bool moving;
    float stepTimer; // time to the next footstep sound
    Transform model;
    Renderer gun;
    Animation anim;

    void Awake()
    {
        Instance = this;
        Hp = GameTuning.I.MaxHp;
        BuildModel();
    }

    // Look: Prefabs/Player (Model = cha.blend character with Idle/Run/Jump/Shoot clips).
    void BuildModel()
    {
        var vis = Build.Spawn("Player", transform);
        feelRoot = vis; feelScale = vis.localScale; feelPos = vis.localPosition;
        model = Build.Child(vis, "Model");
        anim = model.GetComponentInChildren<Animation>();
        gun = model.GetComponentsInChildren<Renderer>(true) is var rs ? System.Array.Find(rs, r => r.name == "Gun") : null;
        if (gun == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Player'에 Gun 렌더러가 없습니다.");
        foreach (var clip in new[] { "Idle", "Run", "Jump", "Shoot" })
            if (anim == null || anim[clip] == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 'Player'에 {clip} 클립이 있는 Animation이 없습니다.");
        // Upper/lower body split: Shoot moves only the spine and everything above it (arms, head), on a layer over
        // Idle/Run/Jump, so the legs keep running or jumping while firing.
        var spine = anim.transform.Find("Rig/root/hips/spine");
        if (spine == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Player'에 Rig/root/hips/spine 본이 없습니다.");
        var shootState = anim["Shoot"];
        shootState.layer = 1;
        shootState.wrapMode = WrapMode.ClampForever; // holds the last frame while it fades out
        shootState.AddMixingTransform(spine, true);
    }

    void Update()
    {
        if (!GameManager.IsPlaying || Frozen) return;
        float dt = GameManager.Dt;
        // controls come from KeyBindings (Options > Controls); a mouse button never fires through a UI element
        bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool left = KeyBindings.Held(GameAction.MoveLeft, !overUi);
        bool right = KeyBindings.Held(GameAction.MoveRight, !overUi);
        bool down = KeyBindings.Pressed(GameAction.DropDown, !overUi); // press edge: holding the key never chains drops
        bool jumpPressed = KeyBindings.Pressed(GameAction.Jump, !overUi);
        bool shoot = KeyBindings.Held(GameAction.Fire, !overUi);
        if (HoldFire) { if (shoot) shoot = false; else HoldFire = false; }
        if (jumpPressed) jumpBuffer = GameTuning.I.JumpBufferTime;

        // 0. Standing on a moving platform: ride its step (World moved it already this frame). A wall stops the ride sideways.
        if (OnGround && standPlat is MovingPlatform ride)
        {
            Theta = World.Instance.BlockByWalls(CylMath.WrapAngle(Theta + ride.dTheta), Theta, Y);
            Y += ride.dy;
        }

        // 1. Horizontal movement
        int moveDir = (left ? -1 : 0) + (right ? 1 : 0);
        moving = moveDir != 0;
        if (moveDir != 0)
        {
            Facing = moveDir;
            float prevTheta = Theta;
            Theta = CylMath.WrapAngle(Theta + moveDir * CylMath.Rad(GameTuning.I.PlayerSpeed) * dt);
            Theta = World.Instance.PushMirrors(Theta, Y, moveDir);
            Theta = World.Instance.BlockByWalls(Theta, prevTheta, Y);
        }

        if (pushTime > 0f)
        {
            pushTime -= dt;
            float prevTheta = Theta;
            Theta = World.Instance.BlockByWalls(CylMath.WrapAngle(Theta + pushVel * dt), prevTheta, Y);
        }

        // 2. Drop-through & jump (buffer + coyote)
        if (down) DropThrough();
        if (jumpBuffer > 0f) jumpBuffer -= dt;
        if (coyoteTime > 0f) coyoteTime -= dt;

        if (jumpBuffer > 0f && coyoteTime > 0f)
        {
            Vy = GameTuning.I.JumpVel;
            SoundFX.PlayerJump();
            FeelJump();
            OnGround = false;
            jumpBuffer = 0f;
            coyoteTime = 0f;
        }

        float prevY = Y, vyBefore = Vy;
        bool wasGround = OnGround;
        var tu = GameTuning.I;
        float fallG = Mathf.Lerp(tu.Gravity, tu.FallGravity, fallTime / Mathf.Max(tu.FallGravityRampTime, 0.001f));
        OnGround = World.Instance.ResolveVertical(Theta, ref Y, ref Vy, prevY, dt, dropPlat, out standPlat, true, fallG, passCeilings: true); // jumps through ceilings, never lands on them
        fallTime = Vy < 0f ? fallTime + dt : 0f; // a landing (vy 0) or a jump (vy > 0) starts the ramp over
        // A wall's top only holds the body's middle (ResolveVertical); a body edge over the corner slid down into the wall. Out to the near side.
        Theta = World.Instance.BlockByWalls(Theta, Theta, Y);
        if (OnGround) dropPlat = null;
        if (OnGround) coyoteTime = GameTuning.I.CoyoteTime;
        if (OnGround && !wasGround && vyBefore < -2f) { FeelLand(vyBefore); SoundFX.PlayerLand(vyBefore < -tu.HighLandingSpeed); }
        // footsteps while running on the ground: the first at once, then every FootstepInterval
        if (OnGround && moving) { stepTimer -= dt; if (stepTimer <= 0f) { SoundFX.Footstep(); stepTimer = tu.FootstepInterval; } } else stepTimer = 0f;
        if (OnGround && moving && FeelSettings.JumpDust) RunDust(dt); else runDustLeft = 0f; // the first puff at once

        // Invulnerability blink
        if (Invuln > 0f)
        {
            Invuln -= dt;
            model.gameObject.SetActive(Mathf.FloorToInt(Invuln * 18f) % 2 == 0);
        }
        else model.gameObject.SetActive(true);

        // Shooting: on the ground or in the air, limited only by the cooldown.
        if (shootCooldown > 0f) shootCooldown -= dt;
        if (shoot && shootCooldown <= 0f)
        {
            PlayerProjectile.Fire(Theta, Y, Facing);
            if (FeelSettings.GunRecoil) recoilT = RecoilTime;
            shootCooldown = GameTuning.I.ShootCooldown;
            shootAnim = anim["Shoot"].length;
            anim.Rewind("Shoot"); // restart the clip on every shot
            anim.Play("Shoot");   // layer 1: stops nothing on the lower body's layer
        }
        if (shootAnim > 0f && (shootAnim -= dt) <= 0f) anim.Blend("Shoot", 0f, 0.15f); // upper body back to the lower body's motion

        SyncTransform();
        UpdateFeel(dt);
        UpdateAnimation();
    }

    // Lower body (layer 0): Jump in the air, else Run or Idle. Shoot plays over it on layer 1 (upper body only).
    void UpdateAnimation()
    {
        string clip = !OnGround ? "Jump" : moving ? "Run" : "Idle";
        if (!anim.IsPlaying(clip)) anim.CrossFade(clip, 0.08f);
    }

    // ---------- game feel (Options > General, FeelSettings) ----------
    // Squash & stretch: the whole look (the Player prefab instance, pivot at the feet) stretches tall on a jump and squashes
    // wide on a landing (harder landings more), springing back with a small wobble. Recoil: the look kicks back along the
    // facing by RecoilKick and returns over RecoilTime (the position and hit box never move). Dust: OrbitFX BossFootDust,
    // small, at the feet on a jump and a landing, and a smaller puff behind while running.
    Transform feelRoot; Vector3 feelScale, feelPos;
    float squashT = -1f, squashAmt, recoilT;
    const float SquashTime = 0.28f, RecoilTime = 0.09f, RecoilKick = 0.09f;

    void FeelJump()
    {
        if (FeelSettings.PlayerSquash) { squashAmt = -0.18f; squashT = 0f; } // negative = stretched tall
        if (FeelSettings.JumpDust) FeelDust(0.55f);
    }

    void FeelLand(float vy)
    {
        float k = Mathf.Clamp01((-vy - 2f) / 14f); // 0 = a soft drop, 1 = a long fall
        if (FeelSettings.PlayerSquash) { squashAmt = 0.12f + 0.14f * k; squashT = 0f; }
        if (FeelSettings.JumpDust) FeelDust(0.6f + 0.4f * k);
    }

    const float JumpDustAmount = 0.5f; // jump / landing dust: half the effect's particles
    const float RunDustCells = 1.1f, RunDustScale = 0.3f, RunDustAmount = 0.25f; // running: a small puff behind every ~1.1 cells
    float runDustLeft;

    void FeelDust(float scale)
    {
        var fwd = CylMath.Tangent(Theta) * Facing;
        var pos = CylMath.CylToWorld(Theta, Y);
        DustPuff(pos - fwd * 0.15f, fwd, scale, JumpDustAmount);
        DustPuff(pos + fwd * 0.15f, -fwd, scale, JumpDustAmount);
    }

    void RunDust(float dt)
    {
        runDustLeft -= GameTuning.I.PlayerSpeed * dt;
        if (runDustLeft > 0f) return;
        runDustLeft = RunDustCells;
        var fwd = CylMath.Tangent(Theta) * Facing;
        DustPuff(CylMath.CylToWorld(Theta, Y) - fwd * 0.15f, fwd, RunDustScale, RunDustAmount);
    }

    // One OrbitFX BossFootDust puff kicked back against `fwd`, its bursts cut to `amount` of their particles.
    static void DustPuff(Vector3 pos, Vector3 fwd, float scale, float amount)
    {
        var go = OrbitFXKit.OrbitFX.Spawn(OrbitFXKit.OrbitFX.BossFootDust, pos, Quaternion.LookRotation(fwd), scale);
        if (go == null) return;
        foreach (var ps in go.GetComponentsInChildren<ParticleSystem>())
        {
            var em = ps.emission;
            for (int i = 0; i < em.burstCount; i++)
            {
                var b = em.GetBurst(i);
                b.count = Mathf.Max(1f, Mathf.Round(b.count.constant * amount));
                em.SetBurst(i, b);
            }
        }
    }

    void UpdateFeel(float dt)
    {
        if (feelRoot == null) return;
        var scale = feelScale;
        if (squashT >= 0f)
        {
            squashT += dt;
            float u = squashT / SquashTime;
            if (u >= 1f) squashT = -1f;
            else
            {
                float s = squashAmt * Mathf.Exp(-u * 4f) * Mathf.Cos(u * Mathf.PI * 2.5f);
                scale = Vector3.Scale(feelScale, new Vector3(1f + s * 0.8f, 1f - s, 1f + s * 0.8f));
            }
        }
        feelRoot.localScale = scale;
        var pos = feelPos;
        if (recoilT > 0f)
        {
            recoilT = Mathf.Max(0f, recoilT - dt);
            float u = recoilT / RecoilTime; // 1 at the shot -> 0
            pos -= feelRoot.parent.InverseTransformDirection(transform.forward) * (RecoilKick * u * u);
        }
        feelRoot.localPosition = pos;
    }

    // Gun tip in world space: the far end of the gun's bounds along the facing direction (the shot visually starts here).
    public Vector3 MuzzleWorld
    {
        get
        {
            var b = gun.bounds;
            Vector3 f = CylMath.Facing(Theta, Facing) * Vector3.forward;
            return b.center + f * (Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.y) * b.extents.y + Mathf.Abs(f.z) * b.extents.z);
        }
    }

    // Hits land on the body only, not the gun it holds out in front: a shot at theta that reaches `reach` (world units)
    // sideways touches the player at the full reach behind, and at reach minus the gun (PlayerGunHitCut) on the side it faces.
    public bool ShotTouches(float theta, float reach)
    {
        float ahead = CylMath.AngleDiff(theta, Theta) * Facing * CylMath.PlayRadius;
        return ahead >= 0f ? ahead < reach - GameTuning.I.PlayerGunHitCut : -ahead < reach;
    }

    // Where a shot from theta strikes the body (hit sparks come off the character there): the body's edge on that side.
    public Vector3 BodyHitPoint(float theta, out int side)
    {
        side = CylMath.AngleDiff(theta, Theta) >= 0f ? 1 : -1;
        return CylMath.CylToWorld(Theta + side * CylMath.Rad(GameConstants.BodyHalfCells), Y + 0.65f);
    }

    void SyncTransform()
    {
        transform.SetPositionAndRotation(CylMath.CylToWorld(Theta, Y), CylMath.Facing(Theta, Facing));
    }

    void Start() => SyncTransform();

    public void Damage(string reason) => Damage(reason, GameTuning.I.EnemyDamage);

    public void Damage(string reason, int amount, bool ownShot = false, bool spikes = false) // ownShot: my own shot came round the cylinder; spikes: no impact sound, just my grunt
    {
        if (Invuln > 0f || Frozen || !GameManager.IsPlaying) return; // nothing hurts it while it teleports out
        Hp = Mathf.Max(0, Hp - amount);
        Invuln = GameTuning.I.InvulnTime;
        if (Hp > 0) SoundFX.PlayerHit(ownShot, spikes); else SoundFX.PlayerDie();
        Debug.Log($"[OrbitBreaker] Player hit: {reason} (hp {Hp})");
        Damaged?.Invoke(reason);
        if (Hp <= 0 && GameManager.Instance != null) GameManager.Instance.EndGame(reason);
    }

    // Slides the player `cells` in theta direction `dir` over `time` seconds (on top of their own movement).
    public void Push(int dir, float cells, float time)
    {
        pushVel = dir * CylMath.Rad(cells / time);
        pushTime = time;
    }

    public bool BeingPushed => pushTime > 0f;

    // Walking into the exit door (StageController.Key): placed by the stage while Frozen, `inset` toward the tower, Run or Idle.
    public void ScriptedPose(float theta, float inset, Quaternion rot, bool walking)
    {
        Theta = theta;
        transform.SetPositionAndRotation(CylMath.CylToWorld(theta, Y, CylMath.PlayRadius - inset), rot);
        string clip = walking ? "Run" : "Idle";
        if (!anim.IsPlaying(clip)) anim.CrossFade(clip, 0.08f);
        if (shootAnim > 0f) { shootAnim = 0f; anim.Blend("Shoot", 0f, 0.15f); }
    }

    // Falls through the platform it stands on (down key, or knocked down by the king spider); not through the ground ring.
    public void DropThrough()
    {
        if (!OnGround || standPlat == null || standPlat.isFullRing) return;
        dropPlat = standPlat;
        OnGround = false;
        Y -= 0.1f;
    }

    // For stage transitions: advanceToNextStage puts the player at theta 0, y 0.5.
    public void ResetPosition(float y, float theta = 0f)
    {
        Theta = theta; Y = y; Vy = 0f; pushTime = 0f; Facing = 1;
        jumpBuffer = coyoteTime = shootCooldown = shootAnim = pushVel = Invuln = fallTime = 0f;
        squashT = -1f; recoilT = 0f; if (feelRoot != null) { feelRoot.localScale = feelScale; feelRoot.localPosition = feelPos; } // no squash / kick carried over
        moving = false; dropPlat = null;
        // Settle onto the floor now: Update is frozen during the stage intro, so it can't land the player.
        OnGround = false;
        for (int i = 0; i < 300 && !OnGround; i++)
            OnGround = World.Instance.ResolveVertical(Theta, ref Y, ref Vy, Y, 1f / 60f, null, out standPlat, true);
        coyoteTime = GameTuning.I.CoyoteTime;
        model.gameObject.SetActive(true);
        anim.Stop();
        anim.Play("Idle");
        anim.Sample();
        CameraFollow.Snap();
        SyncTransform();
    }

    public void Heal(int amount)
    {
        Hp = Mathf.Min(GameTuning.I.MaxHp, Hp + amount);
    }
}
