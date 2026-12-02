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
    public float PowerTime; // power item effect left (s): shot x2, every hit taken = 1
    public bool OnGround;

    public event Action<string> Damaged;     // reason text (HUD flash)

    float dropTimer, walkPhase, jumpBuffer, coyoteTime, shootCooldown, fireBuffer;
    bool shootHeld;
    Transform model, legL, legR, powerAura;

    void Awake()
    {
        Instance = this;
        Hp = GameTuning.I.MaxHp;
        BuildModel();
    }

    // Port of createPlayerMesh. Three local (x=facing, y, z=outward) -> Unity local (z, y, x).
    void BuildModel()
    {
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        var bodyMat = Build.Lit(GameConstants.Hex(0x38bdf8), 0.3f, 0.5f);
        var darkMat = Build.Lit(GameConstants.Hex(0x0f172a), 0.5f, 0.6f);
        var visorMat = Build.Unlit(GameConstants.Hex(0xfef08a));

        Build.Prim(PrimitiveType.Cube, model, new Vector3(0, 0.72f, 0), new Vector3(0.42f, 0.62f, 0.55f), bodyMat, "Torso");
        Build.Prim(PrimitiveType.Cube, model, new Vector3(0, 1.24f, 0), new Vector3(0.44f, 0.44f, 0.46f), bodyMat, "Head");
        Build.Prim(PrimitiveType.Cube, model, new Vector3(0, 1.26f, 0.16f), new Vector3(0.34f, 0.14f, 0.28f), visorMat, "Visor");
        Build.Prim(PrimitiveType.Cube, model, new Vector3(0.15f, 0.75f, 0.38f), new Vector3(0.18f, 0.2f, 0.55f), darkMat, "Gun");
        legL = Build.Prim(PrimitiveType.Cube, model, new Vector3(0.1f, 0.21f, -0.1f), new Vector3(0.22f, 0.42f, 0.2f), darkMat, "LegL").transform;
        legR = Build.Prim(PrimitiveType.Cube, model, new Vector3(-0.1f, 0.21f, 0.1f), new Vector3(0.22f, 0.42f, 0.2f), darkMat, "LegR").transform;
        // Power aura: outside `model` so the invulnerability blink doesn't hide it.
        powerAura = Build.Prim(PrimitiveType.Sphere, transform, new Vector3(0, 0.75f, 0), new Vector3(1.3f, 1.8f, 1.3f), Build.UnlitTransparent(GameConstants.Hex(0xfbbf24, 0.35f)), "PowerAura").transform;
        powerAura.gameObject.SetActive(false);
    }

    void Update()
    {
        if (!GameManager.IsPlaying) return;
        float dt = GameManager.Dt;
        var kb = Keyboard.current;
        var mouse = Mouse.current;

        bool left = kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed);
        bool right = kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed);
        bool down = kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed);
        bool jumpPressed = kb != null && (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame);
        bool shoot = (kb != null && (kb.jKey.isPressed || kb.zKey.isPressed || kb.enterKey.isPressed)) || (mouse != null && mouse.leftButton.isPressed && !(EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()));
        if (jumpPressed) jumpBuffer = GameTuning.I.JumpBufferTime;
        if (shoot && !shootHeld) fireBuffer = GameTuning.I.FireBufferTime; // press edge (keyboard, mouse or touch)
        shootHeld = shoot;

        // 1. Horizontal movement
        int moveDir = (left ? -1 : 0) + (right ? 1 : 0);
        if (moveDir != 0)
        {
            Facing = moveDir;
            float prevTheta = Theta;
            Theta = CylMath.WrapAngle(Theta + moveDir * CylMath.Rad(GameTuning.I.PlayerSpeed) * dt);
            Theta = World.Instance.PushMirrors(Theta, Y, moveDir);
            Theta = World.Instance.BlockByWalls(Theta, prevTheta, Y);
            walkPhase += dt * 14f;
        }
        else walkPhase = 0f;

        // 2. Drop-through & jump (buffer + coyote)
        if (down && OnGround && Y > 0.2f)
        {
            dropTimer = GameTuning.I.DropTime;
            OnGround = false;
            Y -= 0.1f;
        }
        if (dropTimer > 0f) dropTimer -= dt;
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
        OnGround = World.Instance.ResolveVertical(Theta, ref Y, ref Vy, prevY, dt, dropTimer > 0f, out _);
        if (OnGround) coyoteTime = GameTuning.I.CoyoteTime;

        if (PowerTime > 0f) PowerTime -= dt;
        UpdatePowerAura();

        // Invulnerability blink
        if (Invuln > 0f)
        {
            Invuln -= dt;
            model.gameObject.SetActive(Mathf.FloorToInt(Invuln * 18f) % 2 == 0);
        }
        else model.gameObject.SetActive(true);

        // Shooting: only while actually standing (no coyote time); a press in the air is buffered until landing.
        if (shootCooldown > 0f) shootCooldown -= dt;
        if (fireBuffer > 0f) fireBuffer -= dt;
        if (OnGround && (shoot || fireBuffer > 0f) && shootCooldown <= 0f)
        {
            PlayerProjectile.Fire(Theta, Y, Facing);
            shootCooldown = GameTuning.I.ShootCooldown;
            fireBuffer = 0f;
        }

        SyncTransform();
    }

    // Pulses while powered, blinks for the last PowerEndBlink seconds, off otherwise.
    void UpdatePowerAura()
    {
        bool on = PowerTime > 0f && (PowerTime > GameTuning.I.PowerEndBlink || Mathf.FloorToInt(PowerTime * 8f) % 2 == 0);
        powerAura.gameObject.SetActive(on);
        if (on) powerAura.localScale = new Vector3(1.3f, 1.8f, 1.3f) * (1f + 0.08f * Mathf.Sin(Time.time * 10f));
    }

    void SyncTransform()
    {
        transform.SetPositionAndRotation(CylMath.CylToWorld(Theta, Y), CylMath.Facing(Theta, Facing));
        float swing = Mathf.Sin(walkPhase) * 0.55f * Mathf.Rad2Deg;
        legL.localRotation = Quaternion.Euler(swing, 0, 0);
        legR.localRotation = Quaternion.Euler(-swing, 0, 0);
    }

    void Start() => SyncTransform();

    public void Damage(string reason) => Damage(reason, GameTuning.I.EnemyDamage);

    public void Damage(string reason, int amount)
    {
        if (Invuln > 0f || !GameManager.IsPlaying) return;
        if (PowerTime > 0f) amount = Mathf.Min(amount, GameTuning.I.PowerDamageTaken);
        Hp = Mathf.Max(0, Hp - amount);
        Invuln = GameTuning.I.InvulnTime;
        SoundFX.PlayerHit();
        Debug.Log($"[OrbitBreaker] Player hit: {reason} (hp {Hp})");
        Damaged?.Invoke(reason);
        if (Hp <= 0) { PowerTime = 0f; UpdatePowerAura(); } // Update stops on game over, so clear the aura now
        if (Hp <= 0 && GameManager.Instance != null) GameManager.Instance.EndGame(reason);
    }

    // For stage transitions: advanceToNextStage puts the player at theta 0, y 0.5.
    public void ResetPosition(float y, float theta = 0f)
    {
        Theta = theta; Y = y; Vy = 0f;
        CameraFollow.Snap();
        SyncTransform();
    }

    public void Heal(int amount)
    {
        Hp = Mathf.Min(GameTuning.I.MaxHp, Hp + amount);
    }
}
