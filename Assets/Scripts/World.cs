using System.Collections.Generic;
using UnityEngine;

public class Platform
{
    public float thetaStart, thetaEnd, y, thickness;
    public bool isFullRing;
    public int startCell, lengthCells; // grid: covers cells startCell .. startCell+lengthCells-1 (cell centres)
    public bool broken;   // smashed by a platform breaker: invisible and not landable until restored
    public GameObject mesh;
}

// Fixed 45-degree mirror (LevelData only): bounces the player's shot. Slash "/" turns right->up, up->right; "\\" right->down, down->right.
// One standing on a platform (plat != null) can be pushed sideways by the player; a floating one is fixed.
// Solid block: theta = cell centre, from y0 up to y1 (one cell; LevelWall.row).
public class Wall { public float theta, y0, y1; }
public class Heart { public float theta, y; public Transform t; } // y = crystal centre

public class Mirror { public float theta, y; public bool slash; public Platform plat; public Transform t; public int pushFrame = -10; public float fxTime; }

// Cylinder backdrop, fog/ambient (initThree) and curved platforms (buildPlatforms) + vertical platform physics.
public class World : MonoBehaviour
{
    public static World Instance { get; private set; }

    public readonly List<Platform> Platforms = new List<Platform>();
    public readonly List<Platform> TopTierPlatforms = new List<Platform>(); // exit door goes on TopTierPlatforms[0]
    public readonly List<Mirror> Mirrors = new List<Mirror>();
    public readonly List<Wall> Walls = new List<Wall>();
    public readonly List<Heart> Hearts = new List<Heart>();

    Transform platformRoot;
    Material cylMat, ringMat;
    readonly Dictionary<int, Material> matCache = new Dictionary<int, Material>();

    void Awake()
    {
        Instance = this;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = GameConstants.Hex(0x060a14);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = GameConstants.Hex(0x94a3b8) * 0.75f;

        cylMat = Build.Lit(Color.white, 0.55f, 0.45f);
        cylMat.mainTexture = Build.CylinderTexture();
        ringMat = Build.Unlit(GameConstants.Hex(0x38bdf8));

        platformRoot = new GameObject("Platforms").transform;
        platformRoot.SetParent(transform, false);
    }

    void Start()
    {
        if (Platforms.Count == 0) BuildPlatforms(GameManager.Instance != null ? GameManager.Instance.Stage : 1);
    }

    public void BuildPlatforms(int stage)
    {
        foreach (Transform child in platformRoot) Destroy(child.gameObject);
        Platforms.Clear();
        TopTierPlatforms.Clear();
        Mirrors.Clear();
        Walls.Clear();
        Hearts.Clear();

        // Circumference (cells) is per stage; cylinder and ring are rebuilt to match.
        var level = LevelData.Load(stage);
        int cells = level != null ? level.cells : GameConstants.StageCells(stage);
        CylMath.SetCells(cells);
        RenderSettings.fogDensity = GameConstants.FogAtPlayer / CylMath.CamDepth; // same fog at the player as the HTML
        var cyl = Build.MeshObject("Cylinder", platformRoot, Build.CylinderSide(CylMath.CylRadius, GameConstants.CylHeight, 64), cylMat);
        cyl.transform.localPosition = Vector3.up * (GameConstants.CylHeight / 2f - 2f);
        // Show the grid: texture has 32 panels x 16 rings -> one panel per cell (edges at half cells), one ring per unit.
        cylMat.mainTextureScale = new Vector2(cells / 32f, GameConstants.CylHeight / 16f);
        cylMat.mainTextureOffset = new Vector2(0.5f / 32f, 0f);
        var ring = Build.MeshObject("TopRing", platformRoot, Build.Torus(CylMath.CylRadius + 0.05f, 0.08f, 8, 64), ringMat);
        ring.transform.localPosition = Vector3.up * (GameConstants.CylHeight - 2.2f);

        var ground = MakePlatform(0, 0, cells);
        Platforms.Add(ground);
        CreateCurvedPlatformMesh(ground, 0x0f172a, 0x0ea5e9);

        var list = new List<(int tier, int start, int len)>();
        if (level != null) foreach (var lp in level.platforms) list.Add((lp.tier, lp.start, lp.length));
        else list = FormulaPlatforms(stage, cells);
        int topTier = 0;
        foreach (var t in list) topTier = Mathf.Max(topTier, t.tier);
        foreach (var (tier, start, len) in list)
        {
            var p = MakePlatform(tier, start, len);
            Platforms.Add(p);
            CreateCurvedPlatformMesh(p, 0x1e293b, 0x38bdf8);
            if (tier == topTier) TopTierPlatforms.Add(p);
        }
        if (level != null)
            foreach (var lw in level.walls)
            {
                var w = new Wall { theta = CylMath.CellToTheta(lw.cell), y0 = lw.row, y1 = lw.row + 1 };
                Walls.Add(w);
                CreateWallMesh(w);
            }
        if (level != null)
            foreach (var lh in level.hearts)
            {
                var h = new Heart { theta = CylMath.CellToTheta(lh.cell), y = lh.tier * GameConstants.TierSpacing + GameConstants.ShotHeight };
                Hearts.Add(h);
                CreateHeartMesh(h);
            }
        if (level != null)
            foreach (var lm in level.mirrors)
            {
                var m = new Mirror { theta = CylMath.CellToTheta(lm.cell), y = lm.tier * GameConstants.TierSpacing + GameConstants.ShotHeight, slash = lm.slash };
                foreach (var p in Platforms)
                    if (Mathf.Abs(p.y - lm.tier * GameConstants.TierSpacing) < 0.01f && CylMath.IsAngleInArc(m.theta, p.thetaStart, p.thetaEnd, p.isFullRing)) { m.plat = p; break; }
                Mirrors.Add(m);
                CreateMirrorMesh(m);
            }
    }

    // Thin glowing diagonal slab across one cell, facing the camera: "/" or "\\".
    void CreateMirrorMesh(Mirror m)
    {
        m.t = new GameObject(m.slash ? "Mirror /" : "Mirror \\").transform;
        m.t.SetParent(platformRoot, false);
        // forward = inward so local +X is +theta (screen right); +45 deg about Z tilts +X up -> "/"
        var slab = new GameObject("Slab").transform;
        slab.SetParent(m.t, false);
        slab.localRotation = Quaternion.Euler(0f, 0f, m.slash ? 45f : -45f);
        Build.Prim(PrimitiveType.Cube, slab, Vector3.zero, new Vector3(1.45f, 0.32f, 0.3f), Build.UnlitTransparent(GameConstants.Hex(0x22d3ee, 0.3f)), "Glow");
        Build.Prim(PrimitiveType.Cube, slab, Vector3.zero, new Vector3(1.4f, 0.1f, 0.5f), CachedMat(0xcffafe, false), "Slab");
        if (m.plat != null) // pushable: amber handles on both sides near the floor
            foreach (int side in new[] { -1, 1 })
            {
                var h = Build.Prim(PrimitiveType.Cube, m.t, new Vector3(side * 0.62f, 0.15f - GameConstants.ShotHeight, -0.1f), new Vector3(0.2f, 0.2f, 0.12f), CachedMat(0xf59e0b, false), "Handle");
                h.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
                Build.Prim(PrimitiveType.Cube, m.t, new Vector3(side * 0.45f, 0.15f - GameConstants.ShotHeight, -0.1f), new Vector3(0.3f, 0.07f, 0.1f), CachedMat(0xf59e0b, false), "HandleBar");
            }
        PlaceMirror(m);
    }

    // Dark violet translucent block across the walk line with glowing violet edges.
    void CreateWallMesh(Wall w)
    {
        var t = new GameObject("Wall").transform;
        t.SetParent(platformRoot, false);
        float h = w.y1 - w.y0;
        t.SetPositionAndRotation(CylMath.CylToWorld(w.theta, w.y0 + h / 2f), Quaternion.LookRotation(-CylMath.Outward(w.theta), Vector3.up));
        Build.Prim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(0.96f, h, 1.3f), Build.UnlitTransparent(GameConstants.Hex(0x1e1b4b, 0.82f)), "Block");
        var edge = CachedMat(0xa78bfa, false);
        foreach (float x in new[] { -0.47f, 0.47f })
            Build.Prim(PrimitiveType.Cube, t, new Vector3(x, 0f, -0.66f), new Vector3(0.07f, h, 0.04f), edge, "EdgeSide");
        foreach (float y in new[] { -h / 2f, h / 2f })
            Build.Prim(PrimitiveType.Cube, t, new Vector3(0f, y, -0.66f), new Vector3(0.98f, 0.07f, 0.04f), edge, "EdgeEnd");
    }

    // Pink heart-shaped crystal (a diamond with two round lobes) in a soft glow, facing the camera.
    void CreateHeartMesh(Heart h)
    {
        h.t = new GameObject("Heart").transform;
        h.t.SetParent(platformRoot, false);
        h.t.SetPositionAndRotation(CylMath.CylToWorld(h.theta, h.y), Quaternion.LookRotation(-CylMath.Outward(h.theta), Vector3.up));
        h.t.localScale = Vector3.one * GameConstants.HeartScale;
        Build.Prim(PrimitiveType.Sphere, h.t, new Vector3(0f, 0.02f, 0.05f), Vector3.one * 1.05f, Build.UnlitTransparent(GameConstants.Hex(0xf472b6, 0.22f)), "Glow");
        var mat = CachedMat(0xec4899, false);
        var d = Build.Prim(PrimitiveType.Cube, h.t, new Vector3(0f, -0.08f, 0f), new Vector3(0.5f, 0.5f, 0.3f), mat, "Point");
        d.transform.localRotation = Quaternion.Euler(0f, 0f, 45f);
        foreach (int s in new[] { -1, 1 })
            Build.Prim(PrimitiveType.Sphere, h.t, new Vector3(s * 0.18f, 0.12f, 0f), new Vector3(0.42f, 0.42f, 0.3f), mat, "Lobe");
        Build.Prim(PrimitiveType.Sphere, h.t, new Vector3(-0.17f, 0.17f, -0.14f), Vector3.one * 0.12f, CachedMat(0xfce7f3, false), "Shine");
    }

    // Does a shot centred here overlap a heart (round shot core vs round crystal, any direction)? Returns it (else null).
    public Heart HeartAt(float theta, float y)
    {
        const float reach = GameConstants.HeartRadius + GameConstants.HeartShotRadius;
        foreach (var h in Hearts)
        {
            if (h.t == null) continue;
            float dx = CylMath.AngleDiff(theta, h.theta) * CylMath.PlayRadius, dy = y - h.y;
            if (dx * dx + dy * dy < reach * reach) return h;
        }
        return null;
    }

    // Is a point (within `margin` cells) inside a wall? Used for shots.
    public bool InWall(float theta, float y, float margin = 0f)
    {
        foreach (var w in Walls)
            if (y > w.y0 - margin && y < w.y1 + margin && Mathf.Abs(CylMath.AngleDiff(theta, w.theta)) < CylMath.Rad(0.5f + margin)) return true;
        return false;
    }

    // Would a body (feet y, `height` tall, BodyHalfCells half width) centred at theta overlap a wall? Standing on top is fine.
    public bool WallBlocks(float theta, float y, float height = GameConstants.BodyHeight)
    {
        foreach (var w in Walls)
            if (y < w.y1 - 0.05f && y + height > w.y0 + 0.05f && Mathf.Abs(CylMath.AngleDiff(theta, w.theta)) < CylMath.Rad(0.5f + GameConstants.BodyHalfCells)) return true;
        return false;
    }

    // Player sideways move from prevTheta to theta: stops against the side of a wall it would walk into.
    public float BlockByWalls(float theta, float prevTheta, float y)
    {
        float limit = CylMath.Rad(0.5f + GameConstants.BodyHalfCells);
        foreach (var w in Walls)
        {
            if (!(y < w.y1 - 0.05f && y + GameConstants.BodyHeight > w.y0 + 0.05f)) continue;
            if (Mathf.Abs(CylMath.AngleDiff(theta, w.theta)) >= limit) continue;
            float side = CylMath.AngleDiff(prevTheta, w.theta);
            theta = CylMath.WrapAngle(w.theta + (side >= 0f ? limit : -limit));
        }
        return theta;
    }

    // Cells a beam/ray from (theta, y) can travel (up to `max`) before a wall: vertical (dir +1 up / -1 down) or along theta.
    public float RayToWall(float theta, float y, int dir, bool vertical, float max)
    {
        foreach (var w in Walls)
        {
            float d;
            if (vertical)
            {
                if (Mathf.Abs(CylMath.AngleDiff(theta, w.theta)) >= CylMath.Rad(0.5f)) continue;
                d = dir > 0 ? w.y0 - y : y - w.y1;
            }
            else
            {
                if (y <= w.y0 || y >= w.y1) continue;
                d = CylMath.AngleDiff(w.theta - dir * CylMath.Rad(0.5f), theta) * dir * CylMath.PlayRadius; // to its near face
            }
            if (d >= 0f && d < max) max = d;
        }
        return max;
    }

    static void PlaceMirror(Mirror m) =>
        m.t.SetPositionAndRotation(CylMath.CylToWorld(m.theta, m.y), Quaternion.LookRotation(-CylMath.Outward(m.theta), Vector3.up));

    // Player walking (dir) into a pushable mirror on its row pushes it at MirrorPushSpeed and is held against it. A mirror stops
    // at its platform's end cell or a cell before another mirror on its row, and then blocks the player. Returns the player's theta.
    public float PushMirrors(float theta, float y, int dir)
    {
        float contact = CylMath.Rad(GameConstants.MirrorContact);
        foreach (var m in Mirrors)
        {
            if (m.plat == null || y - m.plat.y < -0.5f || y - m.plat.y > 1.2f) continue; // jumping over it does not push
            float d = CylMath.AngleDiff(m.theta, theta) * dir; // how far the mirror is ahead of the player
            if (d <= 0f || d >= contact) continue;
            float move = Mathf.Min(contact - d, CylMath.Rad(GameConstants.MirrorPushSpeed) * GameManager.Dt, Room(m, dir));
            if (move > 0f)
            {
                m.theta = CylMath.WrapAngle(m.theta + dir * move);
                m.pushFrame = Time.frameCount;
                PlaceMirror(m);
                if (Time.time >= m.fxTime) // dust + scrape while it slides
                {
                    m.fxTime = Time.time + 0.15f;
                    StageController.SpawnExplosion(CylMath.WrapAngle(m.theta - dir * CylMath.Rad(0.5f)), m.plat.y + 0.1f, 0x94a3b8, 3);
                    SoundFX.Push();
                }
            }
            theta = CylMath.WrapAngle(m.theta - dir * contact);
        }
        return theta;
    }

    // How far (rad) m may still move in dir: to its platform's end cell, and to one cell before the next mirror on its row.
    float Room(Mirror m, int dir)
    {
        float room = float.MaxValue;
        if (!m.plat.isFullRing)
        {
            room = CylMath.WrapAngle((CylMath.CellToTheta(dir > 0 ? m.plat.startCell + m.plat.lengthCells - 1 : m.plat.startCell) - m.theta) * dir);
            if (room > CylMath.Rad(m.plat.lengthCells)) room = 0f; // a hair past the end cell (float noise)
        }
        foreach (var o in Mirrors)
            if (o != m && Mathf.Abs(o.y - m.y) < 0.1f) room = Mathf.Min(room, CylMath.WrapAngle((o.theta - m.theta) * dir) - CylMath.Rad(1f));
        foreach (var w in Walls) // a wall on its row stops it a cell before the wall's centre
            if (m.y > w.y0 && m.y < w.y1) room = Mathf.Min(room, CylMath.WrapAngle((w.theta - m.theta) * dir) - CylMath.Rad(1f));
        return Mathf.Max(0f, room);
    }

    // Released pushable mirrors slide to the nearest whole cell, so reflected shots stay on the grid columns.
    void Update()
    {
        if (!GameManager.IsPlaying) return;
        float step = CylMath.Rad(GameConstants.MirrorSnapSpeed) * GameManager.Dt;
        foreach (var m in Mirrors)
        {
            if (m.plat == null || Time.frameCount - m.pushFrame <= 1) continue;
            // floor(+0.5), not Round: mirrors a cell apart never round onto the same cell
            float target = CylMath.CellToTheta(Mathf.Floor(m.theta / (Mathf.PI * 2f) * CylMath.Cells + 0.5f));
            float diff = CylMath.AngleDiff(target, m.theta);
            if (diff == 0f) continue;
            m.theta = Mathf.Abs(diff) <= step ? target : CylMath.WrapAngle(m.theta + Mathf.Sign(diff) * step);
            PlaceMirror(m);
        }
    }

    // Platform data (no mesh) covering cells start..start+len-1 on `tier` (0 = ground ring). Needs CylMath.Cells set.
    public static Platform MakePlatform(int tier, int start, int len)
    {
        bool full = tier == 0 || len >= CylMath.Cells;
        return new Platform
        {
            startCell = start, lengthCells = full ? CylMath.Cells : len, y = tier * GameConstants.TierSpacing, thickness = tier == 0 ? 0.6f : 0.36f, isFullRing = full,
            thetaStart = full ? 0f : CylMath.CellToTheta(start - 0.5f), thetaEnd = full ? Mathf.PI * 2f : CylMath.CellToTheta(start + len - 0.5f),
        };
    }

    // Formula layout (stages without a LevelData asset): (tier, start cell, length) in spawn order, ground excluded.
    public static List<(int tier, int start, int len)> FormulaPlatforms(int stage, int cells)
    {
        var list = new List<(int, int, int)>();
        bool isBoss = GameManager.GetStageInfo(stage).isBoss;
        float stageShift = (stage - 1) * 0.45f / (Mathf.PI * 2f) * cells; // HTML 0.45 rad per stage, in cells
        // (tier, platform count, length cells, start cell, stage-shift multiplier); HTML radians -> cells at 36/lap, rounded
        var tiers = isBoss
            ? new[] { (1, 4, 6, 2, 0f), (2, 3, 5, 6, 0f) }
            : new[] { (1, 4, 6, 1, 1f), (2, 4, 5, 5, 0.7f), (3, 3, 6, 3, 1.1f), (4, 3, 5, 9, 0.5f) };
        foreach (var (tier, count, len, offset, shiftMult) in tiers)
        {
            int first = offset + Mathf.RoundToInt(stageShift * shiftMult);
            for (int i = 0; i < count; i++)
                list.Add((tier, ((first + Mathf.RoundToInt((float)i * cells / count)) % cells + cells) % cells, len));
        }
        return list;
    }

    Material CachedMat(int hex, bool lit)
    {
        int key = hex * 2 + (lit ? 1 : 0);
        if (!matCache.TryGetValue(key, out var m))
            matCache[key] = m = lit ? Build.Lit(GameConstants.Hex(hex), 0.4f, 0.6f) : Build.Unlit(GameConstants.Hex(hex));
        return m;
    }

    void CreateCurvedPlatformMesh(Platform p, int colorHex, int rimHex)
    {
        float innerR = CylMath.CylRadius - 0.05f;
        float outerR = CylMath.CylRadius + 1.35f;
        float arcLen = p.isFullRing ? Mathf.PI * 2f : CylMath.WrapAngle(p.thetaEnd - p.thetaStart);
        int segments = Mathf.Max(8, Mathf.CeilToInt(arcLen / (Mathf.PI * 2f) * 48));
        float step = arcLen / segments;
        float segWidth = outerR * step * 1.04f, segDepth = outerR - innerR, midR = (innerR + outerR) * 0.5f;

        var group = new GameObject("Platform").transform;
        p.mesh = group.gameObject;
        group.SetParent(platformRoot, false);
        Material block = CachedMat(colorHex, true), strip = CachedMat(rimHex, false);

        for (int i = 0; i < segments; i++)
        {
            float aMid = (p.isFullRing ? 0f : p.thetaStart) + (i + 0.5f) * step;
            var rot = Quaternion.LookRotation(CylMath.Outward(aMid), Vector3.up); // local X = tangent, Z = radial
            var b = Build.Prim(PrimitiveType.Cube, group, CylMath.CylToWorld(aMid, p.y - p.thickness * 0.5f, midR), new Vector3(segWidth, p.thickness, segDepth), block);
            b.transform.localRotation = rot;
            var s = Build.Prim(PrimitiveType.Cube, group, CylMath.CylToWorld(aMid, p.y - 0.035f, outerR - 0.04f), new Vector3(segWidth, 0.07f, 0.12f), strip);
            s.transform.localRotation = rot;
        }
    }

    // Port of resolveVerticalPlatform: applies gravity, lands on platforms when falling. Returns landed.
    public bool ResolveVertical(float theta, ref float y, ref float vy, float prevY, float dt, bool allowDrop, out Platform landedPlat)
    {
        vy += (vy < 0f ? GameConstants.FallGravity : GameConstants.Gravity) * dt;
        float nextY = y + vy * dt;
        bool landed = false;
        landedPlat = null;

        if (vy <= 0f)
        {
            foreach (var p in Platforms)
            {
                if (p.broken || (allowDrop && !p.isFullRing)) continue;
                if (CylMath.IsAngleInArc(theta, p.thetaStart, p.thetaEnd, p.isFullRing) && prevY >= p.y - 0.08f && nextY <= p.y)
                {
                    nextY = p.y; vy = 0f; landed = true; landedPlat = p;
                    break;
                }
            }
        }
        // Walls: their top is a floor (landedPlat stays null), their bottom a ceiling.
        float halfW = CylMath.Rad(0.5f + GameConstants.BodyHalfCells * 0.5f);
        foreach (var w in Walls)
        {
            if (Mathf.Abs(CylMath.AngleDiff(theta, w.theta)) >= halfW) continue;
            if (vy <= 0f && !landed && prevY >= w.y1 - 0.08f && nextY <= w.y1) { nextY = w.y1; vy = 0f; landed = true; }
            else if (vy > 0f && prevY + GameConstants.BodyHeight <= w.y0 + 0.05f && nextY + GameConstants.BodyHeight > w.y0) { nextY = w.y0 - GameConstants.BodyHeight; vy = 0f; }
        }

        if (nextY < 0f) // safety floor
        {
            nextY = 0f; vy = 0f; landed = true; landedPlat = Platforms.Count > 0 ? Platforms[0] : null;
        }

        y = nextY;
        return landed;
    }
}
