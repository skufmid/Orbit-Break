using System;
using System.Collections.Generic;
using UnityEngine;

public enum LevelEnemyType { Walker, Shooter, LaserDrone, ShieldIdle, ShieldSmart, Breaker, Boss, Spider, ShieldAbsorb, ShieldCharge, ShooterBack, KingSpider, ShooterBoth, ShieldPush } // new types go last: assets store the number

public enum MoveAxis { Around, Vertical } // new values go last: assets store the number

[Serializable] public class LevelPlatform // covers cells start..start+length-1 (may wrap)
{
    public int tier = 1, start, length = 5;
    public bool breakable;          // yellow: breaks by the fixed yellow rules (player stands 1 s / its starting enemies die / a boss passes)
    // Ceiling: solid from below (heads bump into it), nothing lands on it; spiders and the king spider cling under it.
    // Never moving or breakable. Missing in older assets = a normal platform.
    public bool ceiling;
    // Moving (never breakable): goes back and forth between where it is drawn and moveCells away, at moveSpeed cells/s.
    // Around: along the ring (+ = toward higher cells), Vertical: up (+) / down (-) in cells (2 cells = 1 tier).
    // movePhase 0..1: where in the round trip it starts (0 = at its drawn spot heading out, 0.5 = at the far end heading back).
    // Missing in older assets = not moving.
    public bool moving;
    public MoveAxis moveAxis;
    public int moveCells = 4;
    public float moveSpeed = 2f;
    public float movePhase;
    public bool SameKind(LevelPlatform o) => breakable == o.breakable && ceiling == o.ceiling
        && moving == o.moving && (!moving || (moveAxis == o.moveAxis && moveCells == o.moveCells && moveSpeed == o.moveSpeed && movePhase == o.movePhase));
    public void CopyKind(LevelPlatform k)
    {
        breakable = k.breakable; ceiling = k.ceiling;
        moving = k.moving; moveAxis = k.moveAxis; moveCells = k.moveCells; moveSpeed = k.moveSpeed; movePhase = k.movePhase;
    }
}
[Serializable] public class LevelEnemy
{
    public LevelEnemyType type;
    public int cell, tier;
    public int dir = 1;        // walk/facing direction: +1 right (+theta), -1 left
    public int shieldSide = -1; // shield soldiers: side the shield covers at start
    public bool stationary;     // walker/shooter/drone/breaker: never moves sideways (still attacks, still falls). Shields and bosses ignore it.
    public bool tierHop;        // walker only: chases the player and jumps up / drops through tiers (else patrols its platform). Stationary overrides it.
    // Breaker only: the normal platforms it smashes when the player stands on one, each given by one of its cells (x = cell, y = tier).
    // Missing in older assets = none.
    public List<Vector2Int> breakTargets = new List<Vector2Int>();
    public static bool CanBeStationary(LevelEnemyType t) => t == LevelEnemyType.Walker || t == LevelEnemyType.Shooter || t == LevelEnemyType.ShooterBack || t == LevelEnemyType.ShooterBoth || t == LevelEnemyType.LaserDrone || t == LevelEnemyType.Breaker;
}

[Serializable] public class LevelMirror { public int cell, tier; public bool slash = true; } // reflects the player's shot; slash: "/" (else "\\")

// Solid block one cell wide and one cell tall at grid row `row` (y = row .. row+1); stack entries for taller walls.
// tier/height are the old format (block from tier*2 up `height` cells, row < 0); LevelData.OnEnable expands them in memory.
[Serializable] public class LevelWall { public int cell, row = -1; [HideInInspector] public int tier, height = 2; }

// Slope one tier high: covers cells start..start+length-1 from the floor of `tier` (low end) up to tier+1 (high end).
// dir +1: rises toward higher cells (+theta), -1: toward lower cells. The player walks it; enemies and shots ignore it.
[Serializable] public class LevelRamp { public int tier, start, length = 4, dir = 1; }

[Serializable] public class LevelSpike { public int cell, tier; } // 1-cell row of spikes on the floor / a platform top; touching it hurts
[Serializable] public class LevelHeart { public int cell, tier; } // crystal at shot height; the player's shot breaks it and the stage restarts

// One stage's layout in whole cells (column = cell centre, tier = height / TierSpacing; the ground ring is implicit).
// Lives at Assets/Resources/Levels/Stage_W-N.asset; a stage without an asset uses the formula (World / StageController).
// Edited with Orbit Breaker/Level Editor.
[CreateAssetMenu(menuName = "Orbit Breaker/Level")]
public class LevelData : ScriptableObject
{
    public int cells = GameConstants.DefaultCells;
    public int playerCell, playerTier;
    public int exitCell = -1, exitTier; // exitCell < 0: no exit (boss stages never have one)
    public List<LevelPlatform> platforms = new List<LevelPlatform>();
    public List<LevelEnemy> enemies = new List<LevelEnemy>();
    public List<LevelMirror> mirrors = new List<LevelMirror>();
    public List<LevelWall> walls = new List<LevelWall>();
    public List<LevelHeart> hearts = new List<LevelHeart>();
    public List<LevelRamp> ramps = new List<LevelRamp>(); // missing in older assets = none
    public List<LevelSpike> spikes = new List<LevelSpike>(); // missing in older assets = none

    // Old walls (tier + height) become stacked 1-cell walls. In memory only: the asset file changes when it is next saved.
    void OnEnable()
    {
        if (walls == null || !walls.Exists(w => w.row < 0)) return;
        var rows = new List<LevelWall>();
        foreach (var w in walls)
            if (w.row >= 0) rows.Add(w);
            else for (int k = 0; k < Mathf.Max(1, w.height); k++)
                {
                    int r = w.tier * (int)GameConstants.TierSpacing + k;
                    if (!rows.Exists(o => o.cell == w.cell && o.row == r)) rows.Add(new LevelWall { cell = w.cell, row = r });
                }
        walls = rows;
    }

    public static string ResourcePath(int stage) => "Levels/Stage_" + GameManager.GetStageInfo(stage).label;
    public static LevelData Load(int stage) => Resources.Load<LevelData>(ResourcePath(stage));

    public int Wrap(int c) => (c % cells + cells) % cells;
    public bool HasPlatformCell(int tier, int cell)
    {
        if (tier == 0) return true;
        foreach (var p in platforms)
            if (p.tier == tier && !p.ceiling && Wrap(cell - p.start) < p.length) return true; // a ceiling holds nothing up
        return false;
    }

    // Today's formula layout as whole cells (enemy positions rounded to the nearest cell). Used by the editor's export.
    public static LevelData FromFormula(int stage)
    {
        var d = CreateInstance<LevelData>();
        d.cells = GameConstants.StageCells(stage);
        CylMath.SetCells(d.cells);
        var plats = new List<Platform> { World.MakePlatform(0, 0, d.cells) };
        foreach (var (tier, start, len) in World.FormulaPlatforms(stage, d.cells)) plats.Add(World.MakePlatform(tier, start, len));
        int Tier(Platform p) => Mathf.RoundToInt(p.y / GameConstants.TierSpacing);
        int Mid(Platform p) => d.Wrap(p.startCell + p.lengthCells / 2);

        var info = GameManager.GetStageInfo(stage);
        if (info.isBoss)
            d.enemies.Add(new LevelEnemy { type = LevelEnemyType.Boss, cell = d.cells / 2 }); // theta = PI
        else
        {
            foreach (var (pi, theta, kind, dir) in StageController.FormulaEnemies(stage, plats, 0f, 0.5f))
                d.enemies.Add(new LevelEnemy
                {
                    type = kind == 1 ? LevelEnemyType.Shooter : kind == 2 ? LevelEnemyType.LaserDrone : LevelEnemyType.Walker,
                    cell = d.Wrap(Mathf.RoundToInt(theta / (Mathf.PI * 2f) * d.cells)), tier = Tier(plats[pi]), dir = dir, tierHop = kind == 0 && info.world >= 2, // formula walkers chase from world 2
                });
            if (StageController.FormulaHasShield(info))
            {
                var own = plats[9];
                plats.Remove(StageController.NeighbourOnTier(plats, own, GameConstants.ShieldStartSide));
                d.enemies.Add(new LevelEnemy { type = info.sub == 2 ? LevelEnemyType.ShieldSmart : LevelEnemyType.ShieldIdle, cell = Mid(own), tier = Tier(own), dir = GameConstants.ShieldStartSide, shieldSide = GameConstants.ShieldStartSide });
            }
            if (stage >= GameConstants.BreakerFirstStage)
            {
                var br = new LevelEnemy { type = LevelEnemyType.Breaker, cell = Mid(plats[2]), tier = Tier(plats[2]), dir = 1 };
                foreach (var n in StageController.FormulaBreakerTargets(plats, plats[2]))
                    if (n != null && !br.breakTargets.Contains(new Vector2Int(Mid(n), Tier(n)))) br.breakTargets.Add(new Vector2Int(Mid(n), Tier(n)));
                d.enemies.Add(br);
            }
            // Exit: first platform of the top tier (formula order), middle cell.
            Platform top = null;
            foreach (var p in plats) if (top == null || p.y > top.y + 0.01f) top = p;
            d.exitCell = Mid(top); d.exitTier = Tier(top);
        }
        for (int i = 1; i < plats.Count; i++) d.platforms.Add(new LevelPlatform { tier = Tier(plats[i]), start = plats[i].startCell, length = plats[i].lengthCells });
        return d;
    }
}
