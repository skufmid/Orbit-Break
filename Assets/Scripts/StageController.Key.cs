using UnityEngine;

// Key and door (non-boss stages): the door stands grey and locked from the start; when every enemy is dead the key
// (Prefabs/Key) appears on the door's tier at the cell farthest from the door; taking it turns the door green and opens it.
public partial class StageController
{
    public enum KeyStage { Hidden, Appeared, Collected }
    public KeyStage KeyState { get; private set; }

    // Read-only state for the HUD arrow.
    public bool KeyItemActive => keyItem != null;
    public float KeyItemTheta => keyTheta;
    public Vector3 KeyItemWorld => CylMath.CylToWorld(keyTheta, keyY + 0.7f);

    Transform keyItem;
    float keyTheta, keyY;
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

    // The key goes on the door's tier, on the standable cell farthest around the ring from the door.
    void SpawnKey()
    {
        KeyState = KeyStage.Appeared;
        int best = -1; float bestDist = -1f;
        foreach (var p in World.Instance.Platforms)
        {
            if (p.broken || Mathf.Abs(p.y - exitY) > 0.01f) continue;
            int n = p.isFullRing ? CylMath.Cells : p.lengthCells;
            for (int k = 0; k < n; k++)
            {
                int c = ((p.isFullRing ? 0 : p.startCell) + k) % CylMath.Cells;
                float d = Mathf.Abs(CylMath.AngleDiff(CylMath.CellToTheta(c), exitTheta));
                if (d > bestDist) { bestDist = d; best = c; }
            }
        }
        // shortcut: no platform left on the door's tier (all smashed) puts the key beside the door, fine while no stage does that
        keyTheta = best >= 0 ? CylMath.CellToTheta(best) : CylMath.WrapAngle(exitTheta + CylMath.Rad(2f));
        keyY = exitY;
        keyItem = Build.Spawn("Key", stageRoot);
        keyItem.position = KeyItemWorld;
        SoundFX.ExitOpened();
        SpawnExplosion(keyTheta, keyY + 0.7f, 0xfbbf24, 16);
    }
}
