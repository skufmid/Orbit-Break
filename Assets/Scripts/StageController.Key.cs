using UnityEngine;

// Key and door (non-boss stages): the door stands grey and locked from the start; when every enemy is dead the key
// (Prefabs/Key) appears where the last one died (on the platform below it); taking it turns the door green and opens it.
public partial class StageController
{
    public enum KeyStage { Hidden, Appeared, Collected }
    public KeyStage KeyState { get; private set; }

    // Read-only state for the HUD arrow.
    public bool KeyItemActive => keyItem != null;
    public float KeyItemTheta => keyTheta;
    public Vector3 KeyItemWorld => CylMath.CylToWorld(keyTheta, keyY + 0.7f);

    Transform keyItem;
    float keyTheta, keyY, keyVy, lastKillTheta, lastKillY;
    bool lastKillSet;
    (Material m, Color c)[] doorMats; // door materials with their open (green) colours

    static readonly Color DoorLockedColor = GameConstants.Hex(0x6b7280);

    // Called from BuildExit after the door is spawned: grey it out.
    void LockDoor()
    {
        if (keyItem != null) Destroy(keyItem.gameObject);
        keyItem = null;
        KeyState = KeyStage.Hidden;
        var rs = exitDoor.GetComponentsInChildren<Renderer>();
        doorMats = new (Material, Color)[rs.Length];
        for (int i = 0; i < rs.Length; i++)
        {
            var m = rs[i].material;
            doorMats[i] = (m, m.color);
            var g = DoorLockedColor; g.a = m.color.a;
            m.color = g;
        }
    }

    void UnlockDoor()
    {
        foreach (var (m, c) in doorMats) m.color = c;
        doorPortalColor = doorPortal.color;
        ExitOpen = true;
    }

    void UpdateKey(PlayerController player, float dt)
    {
        if (KeyState == KeyStage.Hidden && enemies.Count == 0) SpawnKey();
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
            SpawnExplosion(keyTheta, keyY + 0.7f, 0xfbbf24, 24);
            SpawnExplosion(exitTheta, exitY + 1.0f, 0x10b981, 20);
            SoundFX.KeyPicked();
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
        SoundFX.ExitOpened();
        SpawnExplosion(keyTheta, keyY + 0.7f, 0xfbbf24, 16);
    }
}
