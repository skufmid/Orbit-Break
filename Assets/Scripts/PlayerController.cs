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
        var kb = Keyboard.current;
        var mouse = Mouse.current;

        bool left = kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed);
        bool right = kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed);
        bool down = kb != null && (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame); // press edge: holding the key never chains drops
        bool jumpPressed = kb != null && (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame);
        bool shoot = (kb != null && (kb.jKey.isPressed || kb.zKey.isPressed || kb.enterKey.isPressed)) || (mouse != null && mouse.leftButton.isPressed && !(EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()));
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
            SoundFX.Jump();
            OnGround = false;
            jumpBuffer = 0f;
            coyoteTime = 0f;
        }

        float prevY = Y;
        var tu = GameTuning.I;
        float fallG = Mathf.Lerp(tu.Gravity, tu.FallGravity, fallTime / Mathf.Max(tu.FallGravityRampTime, 0.001f));
        OnGround = World.Instance.ResolveVertical(Theta, ref Y, ref Vy, prevY, dt, dropPlat, out standPlat, true, fallG, passCeilings: true); // jumps through ceilings, never lands on them
        fallTime = Vy < 0f ? fallTime + dt : 0f; // a landing (vy 0) or a jump (vy > 0) starts the ramp over
        // A wall's top only holds the body's middle (ResolveVertical); a body edge over the corner slid down into the wall. Out to the near side.
        Theta = World.Instance.BlockByWalls(Theta, Theta, Y);
        if (OnGround) dropPlat = null;
        if (OnGround) coyoteTime = GameTuning.I.CoyoteTime;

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
            shootCooldown = GameTuning.I.ShootCooldown;
            shootAnim = anim["Shoot"].length;
            anim.Rewind("Shoot"); // restart the clip on every shot
            anim.Play("Shoot");   // layer 1: stops nothing on the lower body's layer
        }
        if (shootAnim > 0f && (shootAnim -= dt) <= 0f) anim.Blend("Shoot", 0f, 0.15f); // upper body back to the lower body's motion

        SyncTransform();
        UpdateAnimation();
    }

    // Lower body (layer 0): Jump in the air, else Run or Idle. Shoot plays over it on layer 1 (upper body only).
    void UpdateAnimation()
    {
        string clip = !OnGround ? "Jump" : moving ? "Run" : "Idle";
        if (!anim.IsPlaying(clip)) anim.CrossFade(clip, 0.08f);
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

    void SyncTransform()
    {
        transform.SetPositionAndRotation(CylMath.CylToWorld(Theta, Y), CylMath.Facing(Theta, Facing));
    }

    void Start() => SyncTransform();

    public void Damage(string reason) => Damage(reason, GameTuning.I.EnemyDamage);

    public void Damage(string reason, int amount)
    {
        if (Invuln > 0f || Frozen || !GameManager.IsPlaying) return; // nothing hurts it while it teleports out
        Hp = Mathf.Max(0, Hp - amount);
        Invuln = GameTuning.I.InvulnTime;
        SoundFX.PlayerHit();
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
