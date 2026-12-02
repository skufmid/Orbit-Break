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

    Platform standPlat, dropPlat; // standing platform / the one being dropped through (ignored until the next landing)
    float walkPhase, jumpBuffer, coyoteTime, shootCooldown, fireBuffer;
    bool shootHeld;
    Transform model, legL, legR, powerAura;
    Vector3 auraScale;

    void Awake()
    {
        Instance = this;
        Hp = GameTuning.I.MaxHp;
        BuildModel();
    }

    // Look: Prefabs/Player (Model with LegL/LegR, PowerAura outside Model so the invulnerability blink doesn't hide it).
    void BuildModel()
    {
        var vis = Build.Spawn("Player", transform);
        model = Build.Child(vis, "Model");
        legL = Build.Child(model, "LegL");
        legR = Build.Child(model, "LegR");
        powerAura = Build.Child(vis, "PowerAura");
        auraScale = powerAura.localScale;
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
        bool down = kb != null && (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame); // press edge: holding the key never chains drops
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
        if (down && OnGround && standPlat != null && !standPlat.isFullRing)
        {
            dropPlat = standPlat;
            OnGround = false;
            Y -= 0.1f;
        }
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
        OnGround = World.Instance.ResolveVertical(Theta, ref Y, ref Vy, prevY, dt, dropPlat, out standPlat);
        if (OnGround) dropPlat = null;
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
        if (on) powerAura.localScale = auraScale * (1f + 0.08f * Mathf.Sin(Time.time * 10f));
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
