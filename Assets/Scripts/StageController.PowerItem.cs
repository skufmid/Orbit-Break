using System.Collections.Generic;
using UnityEngine;

// Power item: appears PowerSpawnDelay seconds into the stage, blinks after PowerBlinkAfter, vanishes
// PowerVanishAfterBlink later; a missed item respawns PowerRespawnDelay later until picked up (once per stage). Touching it gives the player PowerDuration seconds of power (PlayerController.PowerTime).
public partial class StageController
{
    Transform powerItem;
    float powerSpawnTimer, powerAge, powerTheta, powerY;
    bool powerSpawned;

    // Read-only state for the HUD arrow.
    public bool PowerItemActive => powerItem != null;
    public float PowerItemTheta => powerTheta;
    public Vector3 PowerItemWorld => CylMath.CylToWorld(powerTheta, powerY + 0.7f);

    void ResetPowerItem()
    {
        if (powerItem != null) Destroy(powerItem.gameObject);
        powerItem = null;
        powerSpawned = false;
        powerSpawnTimer = GameConstants.PowerSpawnDelay;
        if (PlayerController.Instance != null) PlayerController.Instance.PowerTime = 0f;
    }

    void UpdatePowerItem(PlayerController player, float dt)
    {
        if (!powerSpawned)
        {
            powerSpawnTimer -= dt;
            if (powerSpawnTimer <= 0f) { powerSpawned = true; SpawnPowerItem(player); }
            return;
        }
        if (powerItem == null) return;

        powerAge += dt;
        if (powerAge >= GameConstants.PowerBlinkAfter + GameConstants.PowerVanishAfterBlink)
        {
            Destroy(powerItem.gameObject); powerItem = null;
            powerSpawned = false; powerSpawnTimer = GameConstants.PowerRespawnDelay; // missed: try again
            return;
        }
        bool blinking = powerAge >= GameConstants.PowerBlinkAfter;
        powerItem.GetChild(0).gameObject.SetActive(!blinking || Mathf.FloorToInt(powerAge * 8f) % 2 == 0);
        powerItem.Rotate(0f, 120f * dt, 0f, Space.World);

        if (Mathf.Abs(CylMath.AngleDiff(player.Theta, powerTheta)) < CylMath.Rad(GameConstants.PowerPickupCells)
            && Mathf.Abs(player.Y - powerY) < GameConstants.PowerPickupY)
        {
            player.PowerTime = GameConstants.PowerDuration;
            SpawnExplosion(powerTheta, powerY + 0.7f, 0xfbbf24, 20);
            SoundFX.ExitOpened();
            Destroy(powerItem.gameObject);
            powerItem = null;
        }
    }

    void SpawnPowerItem(PlayerController player)
    {
        if (!PickPowerCell(player, out int cell, out float y)) return;
        powerTheta = CylMath.CellToTheta(cell);
        powerY = y;
        powerAge = 0f;
        powerItem = new GameObject("PowerItem").transform;
        powerItem.SetParent(stageRoot, false);
        powerItem.position = PowerItemWorld;
        var vis = new GameObject("Visual").transform;
        vis.SetParent(powerItem, false);
        Build.Prim(PrimitiveType.Cube, vis, Vector3.zero, Vector3.one * 0.5f, Build.Unlit(GameConstants.Hex(0xfbbf24)), "Core").transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
        Build.Prim(PrimitiveType.Sphere, vis, Vector3.zero, Vector3.one * 0.95f, Build.UnlitTransparent(GameConstants.Hex(0xf59e0b, 0.35f)), "Aura");
        SpawnExplosion(powerTheta, powerY + 0.7f, 0xfbbf24, 12);
    }

    static int ThetaToCell(float theta) => ((Mathf.RoundToInt(theta / (Mathf.PI * 2f) * CylMath.Cells) % CylMath.Cells) + CylMath.Cells) % CylMath.Cells;

    static bool PlatformHasCell(Platform p, int cell) =>
        !p.broken && (p.isFullRing || ((cell - p.startCell) % CylMath.Cells + CylMath.Cells) % CylMath.Cells < p.lengthCells);

    bool PickPowerCell(PlayerController player, out int cell, out float y)
    {
        var plats = World.Instance.Platforms;
        var cands = new List<(int cell, float y)>();
        int pc = ThetaToCell(player.Theta);

        if (IsBossStage)
        {
            // Any standable cell (ground or platform) 5-6 cells left or right of the player.
            for (int d = GameConstants.PowerBossMinCells; d <= GameConstants.PowerBossMaxCells; d++)
                foreach (int s in new[] { -1, 1 })
                {
                    int c = ((pc + s * d) % CylMath.Cells + CylMath.Cells) % CylMath.Cells;
                    foreach (var p in plats) if (PlatformHasCell(p, c)) cands.Add((c, p.y));
                }
            return Pick(cands, out cell, out y);
        }

        float yMin = GameConstants.PowerTierMin * GameConstants.TierSpacing, yMax = GameConstants.PowerTierMax * GameConstants.TierSpacing;
        bool OnTier(float h) => h >= yMin - 0.01f && h <= yMax + 0.01f;
        bool InView(int c) => Mathf.Abs(CylMath.AngleDiff(CylMath.CellToTheta(c), player.Theta)) <= CylMath.Rad(GameConstants.PowerViewCells);

        // Enemy cells on tiers 2-3 that lie on a platform (a drone may hover over a gap).
        var enemyCells = new List<(int cell, float y)>();
        foreach (var e in enemies)
        {
            if (e.airborne || !OnTier(e.y)) continue;
            int c = ThetaToCell(e.theta);
            foreach (var p in plats) if (Mathf.Abs(p.y - e.y) < 0.01f && PlatformHasCell(p, c)) { enemyCells.Add((c, p.y)); break; }
        }
        var platCells = new List<(int cell, float y)>();
        foreach (var p in plats)
            if (!p.isFullRing && OnTier(p.y))
                for (int k = 0; k < p.lengthCells; k++) platCells.Add(((p.startCell + k) % CylMath.Cells, p.y));

        // Fallbacks: enemy in view -> tier cell in view -> any enemy on the tiers -> any tier cell.
        return Pick(enemyCells.FindAll(c => InView(c.cell)), out cell, out y)
            || Pick(platCells.FindAll(c => InView(c.cell)), out cell, out y)
            || Pick(enemyCells, out cell, out y)
            || Pick(platCells, out cell, out y);
    }

    static bool Pick(List<(int cell, float y)> list, out int cell, out float y)
    {
        cell = 0; y = 0f;
        if (list.Count == 0) return false;
        (cell, y) = list[Random.Range(0, list.Count)];
        return true;
    }
}
