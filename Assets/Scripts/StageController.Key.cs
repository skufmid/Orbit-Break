using OrbitFXKit;
using UnityEngine;

// Key and door (boss stages: no key, BossExit): the door stands locked (red lights) from the start; when every enemy is dead the key
// (Prefabs/Key) appears where the last one died (on the platform below it); taking it turns the door green and opens it.
public partial class StageController
{
    public enum KeyStage { Hidden, Appeared, Collected }
    public KeyStage KeyState { get; private set; }

    // Read-only state for the HUD arrow.
    public bool KeyItemActive => keyItem != null;
    public float KeyItemTheta => keyTheta;
    public Vector3 KeyItemWorld => CylMath.CylToWorld(keyTheta, keyY + 0.7f);
    public Vector3 KeyItemShown => keyItem != null ? keyItem.position : KeyItemWorld; // where the key is drawn, bob included

    Transform keyItem;
    float keyTheta, keyY, keyVy, lastKillTheta, lastKillY;
    bool lastKillSet;
    (Material m, Color open, Color locked)[] doorMats; // door materials with their open (green) and locked (red) colours
    float doorRiseT; // 0..1 once unlocked: the pod slides out toward the camera and its lights fade red -> green

    // Locked: every glowing part (lights, glass, portal) red at its own brightness; hull/trim/panel keep their colours.
    static Color LockedRed(Color c) { float v = Mathf.Max(c.r, c.g, c.b); return new Color(v, v * 0.12f, v * 0.1f, c.a); }
    static bool DoorGlows(Material m)
    {
        if (m.name.Contains("Neon") || m.name.Contains("Glass") || m.name.Contains("FX") || m.name.Contains("Portal")) return true;
        Color.RGBToHSV(m.color, out float h, out float s, out float v);
        return h > 0.2f && h < 0.55f && s > 0.3f && v > 0.15f; // anything else that reads green/teal
    }

    // Called from BuildExit after the door is spawned: lights red, door shut.
    void LockDoor()
    {
        if (keyItem != null) Destroy(keyItem.gameObject);
        keyItem = null;
        KeyState = KeyStage.Hidden;
        doorRiseT = 0f;
        var mats = new System.Collections.Generic.List<(Material, Color, Color)>();
        foreach (var r in exitDoor.GetComponentsInChildren<Renderer>())
            foreach (var m in r.materials) // every slot: the pod body carries its outer light strips in later slots
            {
                var open = m.color;
                if (DoorGlows(m)) m.color = LockedRed(m.color);
                mats.Add((m, open, m.color));
            }
        doorMats = mats.ToArray();
        var an = Build.Child(exitDoor, "Model").GetComponent<Animation>(); // PodA: Idle (emitter spin) on layer 0, door on layer 1
        var close = an["Close"]; close.layer = 1;
        an.Play("Close"); close.time = close.length; an.Sample(); // start shut
    }

    void UnlockDoor()
    {
        ExitOpen = true; // the colours and the slide-out follow in DoorRise
        // door open at the door (it tells where the door is); a player already near it gets the near cue here instead
        // (door open + key appear), so door open never plays twice at once
        if (!DoorNearCue(PlayerController.Instance)) SoundFX.DoorOpen(exitTheta, exitY);
        var an = Build.Child(exitDoor, "Model").GetComponent<Animation>();
        an["Open"].layer = 1; an.Play("Open"); // pod door slides round to the back
        OrbitFX.Spawn(OrbitFX.DoorActivate, exitDoor.position, exitDoor.rotation);
        var loop = OrbitFX.Prefab(OrbitFX.DoorActiveLoop);
        if (loop != null) Instantiate(loop, exitDoor.position, exitDoor.rotation, exitDoor).name = loop.name; // dies with the door
    }

    // After unlocking (every frame while open, before the portal pulse): over DoorRiseTime the pod slides DoorRise toward
    // the camera (its open front lets the player stand inside it, so they stay in view) while its lights fade to green.
    void DoorRise(float dt)
    {
        if (doorRiseT >= 1f) return;
        var g = GameTuning.I;
        doorRiseT = Mathf.Min(1f, doorRiseT + dt / Mathf.Max(g.DoorRiseTime, 0.01f));
        float k = Mathf.SmoothStep(0f, 1f, doorRiseT);
        foreach (var (m, open, locked) in doorMats) m.color = Color.Lerp(locked, open, k);
        doorPortalColor = doorPortal.color; // the pulse rides on the fading colour
        exitDoor.position = CylMath.CylToWorld(exitTheta, exitY, CylMath.PlayRadius - g.DoorInset + g.DoorRise * k);
    }

    // The first time the player comes near the open door (DoorNearCells across, DoorNearY up or down; checked every frame
    // while it is open, and at the moment it opens): door open + key appear together at the door. Once per map: BuildExit
    // clears the flag, so a new stage or a heart restart plays it again. Returns whether it played.
    bool doorNearDone;

    bool DoorNearCue(PlayerController p)
    {
        if (doorNearDone || p == null) return false;
        var g = GameTuning.I;
        if (Mathf.Abs(CylMath.AngleDiff(p.Theta, exitTheta)) >= CylMath.Rad(g.DoorNearCells) || Mathf.Abs(p.Y - exitY) >= g.DoorNearY) return false;
        doorNearDone = true;
        SoundFX.DoorNear(exitTheta, exitY);
        return true;
    }

    // ---------- Entering the open door: the player dissolves into digits, then the next stage ----------

    float teleportTimer;
    const float TeleportTime = 0.9f;

    // Near the open door (ExitAutoArc, on the ground) the player is taken over: frozen (no input, nothing hurts it), it
    // walks to the door's centre at walking speed, then StartTeleport: it turns to the tower and walks ExitWalkInDepth into
    // the pod while it dissolves (TeleportUpdate).
    bool doorWalk;

    void DoorWalkUpdate(PlayerController player, float dt)
    {
        float d = CylMath.AngleDiff(exitTheta, player.Theta), step = CylMath.Rad(GameTuning.I.PlayerSpeed) * dt;
        if (Mathf.Abs(d) <= step) { doorWalk = false; player.ScriptedPose(exitTheta, 0f, player.transform.rotation, true); StartTeleport(player); return; }
        player.Facing = d > 0f ? 1 : -1;
        float theta = CylMath.WrapAngle(player.Theta + player.Facing * step);
        player.ScriptedPose(theta, 0f, CylMath.Facing(theta, player.Facing), true);
    }

    void StartTeleport(PlayerController player)
    {
        teleportTimer = TeleportTime;
        SoundFX.FadeDoorCue(); // the near-door cue makes way for the teleport sound
        SoundFX.Teleport();
        player.SetFrozen(true);
        OrbitFX.Spawn(OrbitFX.DoorTeleport, CylMath.CylToWorld(player.Theta, player.Y), FacingOut(player.Theta));
        var d = OrbitFXDissolve.On(player.gameObject);
        d.edgeColor = new Color(0.4f, 3.5f, 2f, 1f);
        d.cellSize = 0.1f;
        d.DissolveOut(TeleportTime - 0.1f);
    }

    void TeleportUpdate(float dt)
    {
        teleportTimer -= dt;
        var p = PlayerController.Instance;
        var inward = Quaternion.LookRotation(-CylMath.Outward(exitTheta)); // faces into the pod (toward the tower)
        p.ScriptedPose(exitTheta, GameTuning.I.ExitWalkInDepth * (1f - Mathf.Max(teleportTimer, 0f) / TeleportTime), Quaternion.RotateTowards(p.transform.rotation, inward, 600f * dt), true);
        if (teleportTimer > 0f) return;
        teleportTimer = 0f;
        AdvanceToNextStage(); // unfreezes the player when the new stage is in (or the run is won)
    }

    void UpdateKey(PlayerController player, float dt)
    {
        if (KeyState == KeyStage.Hidden && !ExitOpen && enemies.Count == 0 && boss == null && king == null) SpawnKey(); // boss stages: no key, the door comes open
        if (keyItem == null) return;

        if (keyVy == 0f) // resting on a moving platform: ride it
            foreach (var p in World.Instance.Platforms)
                if (p is MovingPlatform m && Mathf.Abs(keyY - (m.y - m.dy)) < 0.02f && CylMath.IsAngleInArc(keyTheta, m.thetaStart - m.dTheta, m.thetaEnd - m.dTheta, false))
                {
                    keyTheta = CylMath.WrapAngle(keyTheta + m.dTheta); keyY += m.dy;
                    break;
                }
        // Falls whenever nothing holds it (its platform broke, or it appeared over a gap or a broken platform).
        float floor = KeyFloorBelow(keyY);
        if (keyY > floor + 0.001f) { keyVy += GameTuning.I.FallGravity * dt; keyY = Mathf.Max(floor, keyY + keyVy * dt); }
        else keyVy = 0f;
        keyItem.Rotate(0f, 150f * dt, 0f, Space.World);
        keyItem.position = CylMath.CylToWorld(keyTheta, keyY + 0.7f + Mathf.Sin(Time.time * 4f) * 0.12f);
        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, keyTheta)) < CylMath.Rad(GameTuning.I.KeyPickupCells) && Mathf.Abs(player.Y - keyY) < GameTuning.I.KeyPickupY)
        {
            Destroy(keyItem.gameObject);
            keyItem = null;
            KeyState = KeyStage.Collected;
            OrbitFX.Spawn(OrbitFX.KeyPickup, CylMath.CylToWorld(keyTheta, keyY + 0.7f)); // pillar up + digits curling out from its base
            SoundFX.KeyPicked();
            CameraFollow.Shake(GameTuning.I.KeyShakeAmp, GameTuning.I.KeyShakeTime); // a light shake with the burst
            GameUI.FlashKey();
            UnlockDoor();
        }
    }

    // Highest standing (not broken) platform at the key's cell at or below y; the ground ring is always there.
    float KeyFloorBelow(float y)
    {
        float best = 0f;
        foreach (var p in World.Instance.Platforms)
            if (!p.broken && p.y <= y + 0.01f && p.y > best && (p.isFullRing || CylMath.IsAngleInArc(keyTheta, p.thetaStart, p.thetaEnd, false)))
                best = p.y;
        return best;
    }

    // The key appears where the last enemy died and falls onto the highest platform (or the ground) under that spot.
    void SpawnKey()
    {
        KeyState = KeyStage.Appeared;
        var player = PlayerController.Instance;
        keyTheta = lastKillSet ? lastKillTheta : player.Theta; // no recorded kill (a stage with no enemies): at the player
        keyY = lastKillSet ? lastKillY : player.Y;
        keyVy = 0f;
        keyItem = Build.Spawn("Key", stageRoot);
        keyItem.position = KeyItemWorld;
        keyItem.gameObject.AddComponent<OrbitFXKey>(); // digits gather, dissolve-in, orange matrix-rain glow, idle aura (it still falls / spins by UpdateKey)
        SoundFX.KeyAppear(keyTheta, keyY);
    }
}
