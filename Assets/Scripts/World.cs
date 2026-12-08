using System.Collections.Generic;
using UnityEngine;

public class Platform
{
    public float thetaStart, thetaEnd, y, thickness;
    public bool isFullRing;
    public int startCell, lengthCells; // grid: covers cells startCell .. startCell+lengthCells-1 (cell centres)
    public bool broken;   // smashed (yellow rules or a breaker's hammer): invisible and not landable until restored
    public bool breakable; // yellow: breaks by the fixed yellow rules (StageController.UpdateBreakConditions)
    public bool breakFired; // yellow: its starting enemies all died (that rule fires once per stage start)
    public float fuse;      // yellow: seconds left before it breaks (> 0: counting down and blinking; started by the player's first touch)
    public GameObject mesh;
}

// Slope (LevelRamp): y = floor of its low end, the high end is one tier up. Not in World.Platforms (enemies, keys and
// shots never see it); only the player stands on it. A Platform so the player can drop through it like one.
public class Ramp : Platform
{
    public int dir; // +1: rises toward +theta
    public float Height(float theta)
    {
        // Signed offset so a theta just outside either end clamps to that end's height (not the far end).
        float f = Mathf.Clamp01(CylMath.AngleDiff(theta, thetaStart) / CylMath.WrapAngle(thetaEnd - thetaStart));
        return y + GameConstants.TierSpacing * (dir > 0 ? f : 1f - f);
    }
}

// LevelPlatform.moving: shuttles between its drawn spot and moveCells away (along the ring or up/down). World moves it first
// every frame (DefaultExecutionOrder), so dTheta / dy are this frame's step: the player, enemies standing on it and a key
// resting on it add that step to themselves. Otherwise it is an ordinary one-way platform (landing, drop-through, shots).
public class MovingPlatform : Platform
{
    public MoveAxis axis; public float cells, speed, phase; // cells signed
    public float baseStart, baseEnd, baseY, offset, time;
    public float dTheta, dy; // this frame's step
    public float Offset(float t) => Mathf.Sign(cells) * Mathf.PingPong(t * speed + phase * 2f * Mathf.Abs(cells), Mathf.Abs(cells)); // cells from the drawn spot
}

// Fixed 45-degree mirror (LevelData only): bounces the player's shot. Slash "/" turns right->up, up->right; "\\" right->down, down->right.
// One standing on a platform (plat != null) can be pushed sideways by the player; a floating one is fixed.
// Solid block: theta = cell centre, from y0 up to y1 (one cell; LevelWall.row).
public class Wall { public float theta, y0, y1; }
public class Heart { public float theta, y; public Transform t; } // y = crystal centre
// y = surface it sits on. Rides a moving platform (rel = offset from its start edge) and is gone while its platform is broken.
public class Spike { public float theta, y, rel; public Platform plat; public Transform t; public bool Active => plat == null || !plat.broken; }

public class Mirror { public float theta, y; public bool slash; public Platform plat; public Transform t; public int pushFrame = -10; public float fxTime; }

// Cylinder backdrop, fog/ambient (initThree) and curved platforms (buildPlatforms) + vertical platform physics.
[DefaultExecutionOrder(-50)] // moving platforms step before the player, enemies and the key read where they are
public class World : MonoBehaviour
{
    public static World Instance { get; private set; }

    public readonly List<Platform> Platforms = new List<Platform>();
    public readonly List<Platform> TopTierPlatforms = new List<Platform>(); // exit door goes on TopTierPlatforms[0]
    // LevelPlatform.ceiling pieces: not in Platforms (nothing lands on them, enemies and breakers never see them);
    // only head bumps (ResolveVertical) and spider / king spider clinging (StageController.CeilingAbove) use them.
    public readonly List<Platform> Ceilings = new List<Platform>();
    public readonly List<Mirror> Mirrors = new List<Mirror>();
    public readonly List<Wall> Walls = new List<Wall>();
    public readonly List<Heart> Hearts = new List<Heart>();
    public readonly List<Ramp> Ramps = new List<Ramp>();
    public readonly List<Spike> Spikes = new List<Spike>();

    Transform platformRoot;
    Material cylMat, ringMat, flowMat;
    readonly Dictionary<int, Material> matCache = new Dictionary<int, Material>();

    void Awake()
    {
        Instance = this;

        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = GameConstants.Hex(0x060a14);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = GameConstants.Hex(0x94a3b8) * 0.75f;

        // Cyber kit look (jsp_cyber_kit GreebleRects base/emission/normal); tiling is set per stage in BuildPlatforms.
        var kit = Resources.Load<Material>("Prefabs/Materials/Cylinder_CyberKit");
        if (kit == null) throw new MissingReferenceException("[OrbitBreaker] 머티리얼이 없습니다: Assets/Resources/Prefabs/Materials/Cylinder_CyberKit.mat");
        cylMat = new Material(kit);
        var flow = Resources.Load<Material>("Prefabs/Materials/Tower_Flow");
        if (flow == null) throw new MissingReferenceException("[OrbitBreaker] 머티리얼이 없습니다: Assets/Resources/Prefabs/Materials/Tower_Flow.mat");
        flowMat = new Material(flow);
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
        foreach (Transform child in platformRoot)
        {
            var mf = child.GetComponent<MeshFilter>();
            if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == "KitPlatform") Destroy(mf.sharedMesh); // built per stage
            Destroy(child.gameObject);
        }
        Platforms.Clear();
        TopTierPlatforms.Clear();
        Ceilings.Clear();
        Mirrors.Clear();
        Walls.Clear();
        Hearts.Clear();
        Ramps.Clear();
        Spikes.Clear();

        // Circumference (cells) is per stage; cylinder and ring are rebuilt to match.
        var level = LevelData.Load(stage);
        int cells = level != null ? level.cells : GameConstants.StageCells(stage);
        CylMath.SetCells(cells);
        RenderSettings.fogDensity = GameTuning.I.FogAtPlayer / CylMath.CamDepth; // same fog at the player as the HTML
        float towerScale = GameManager.GetStageInfo(stage).isBoss ? GameTuning.I.BossTowerScale : 1f; // look only: boss stages get a thinner tower
        float towerR = CylMath.TowerRadius * towerScale;
        var cyl = Build.MeshObject("Cylinder", platformRoot, Build.CylinderSide(towerR, GameConstants.CylHeight, 64), cylMat); // fixed size; the ring may sit farther out
        cyl.transform.localPosition = Vector3.up * (GameConstants.CylHeight / 2f - 2f);
        // Whole kit tiles around the ring (no seam), each about 9 cells wide and 7.5 units tall like the kit's pillars.
        cylMat.mainTextureScale = new Vector2(Mathf.Max(1f, Mathf.Round(GameConstants.DefaultCells * towerScale / 9f)), GameConstants.CylHeight / 7.5f); // fewer tiles on a thinner tower: same tile width
        // Rising light (kit flow layer): additive shell just outside the tower, same tiles so the lines sit on the kit panels.
        var flowShell = Build.MeshObject("TowerFlow", platformRoot, Build.CylinderSide(towerR + 0.02f, GameConstants.CylHeight, 64), flowMat);
        flowShell.transform.localPosition = cyl.transform.localPosition;
        flowMat.SetTextureScale("_LinesTex", cylMat.mainTextureScale);
        flowMat.SetFloat("_Speed", GameTuning.I.TowerFlowSpeed);
        flowMat.SetFloat("_Intensity", GameTuning.I.TowerFlowIntensity);
        var ring = Build.MeshObject("TopRing", platformRoot, Build.Torus(towerR + 0.05f, 0.08f, 8, 64), ringMat); // crowns the tower
        ring.transform.localPosition = Vector3.up * (GameConstants.CylHeight - 2.2f);

        var ground = MakePlatform(0, 0, cells);
        Platforms.Add(ground);
        CreateCurvedPlatformMesh(ground, 0x0f172a, 0x0ea5e9, KitLook.Ring);

        var list = new List<LevelPlatform>();
        if (level != null) list.AddRange(level.platforms);
        else foreach (var (tier, start, len) in FormulaPlatforms(stage, cells)) list.Add(new LevelPlatform { tier = tier, start = start, length = len });
        int topTier = 0;
        foreach (var t in list) topTier = Mathf.Max(topTier, t.tier);
        foreach (var lp in list)
        {
            if (lp.ceiling)
            {
                var c = MakePlatform(lp.tier, lp.start, lp.length);
                c.thickness = GameTuning.I.CeilingThickness; // top at the tier line, hangs down from it
                Ceilings.Add(c);
                CreateCurvedPlatformMesh(c, 0x0b1020, 0xf97316, KitLook.Tile); // near-black slab, orange rim = "no way up"
                continue;
            }
            if (lp.moving && lp.moveCells != 0 && lp.moveSpeed > 0f) { AddMovingPlatform(lp); continue; }
            var p = MakePlatform(lp.tier, lp.start, lp.length);
            p.breakable = lp.breakable;
            Platforms.Add(p);
            if (p.breakable) CreateCurvedPlatformMesh(p, 0xca8a04, 0xfde047, KitLook.Disc); // yellow = breakable
            else CreateCurvedPlatformMesh(p, 0x1e293b, 0x38bdf8, KitLook.Arc);
            if (lp.tier == topTier) TopTierPlatforms.Add(p);
        }
        if (level != null)
            foreach (var lw in level.walls)
            {
                var w = new Wall { theta = CylMath.CellToTheta(lw.cell), y0 = lw.row, y1 = lw.row + 1 };
                Walls.Add(w);
                CreateWallMesh(w);
            }
        if (level != null && level.ramps != null)
            foreach (var lr in level.ramps)
            {
                var b = MakePlatform(Mathf.Max(1, lr.tier), lr.start, lr.length); // tier 1 so it is never a full ring
                var r = new Ramp { dir = lr.dir >= 0 ? 1 : -1, startCell = b.startCell, lengthCells = b.lengthCells, thetaStart = b.thetaStart, thetaEnd = b.thetaEnd, thickness = 0.36f, y = lr.tier * GameConstants.TierSpacing };
                Ramps.Add(r);
                CreateRampMesh(r);
            }
        if (level != null)
            foreach (var lh in level.hearts)
            {
                var h = new Heart { theta = CylMath.CellToTheta(lh.cell), y = lh.tier * GameConstants.TierSpacing + GameConstants.ShotHeight };
                Hearts.Add(h);
                CreateHeartMesh(h);
            }
        if (level != null && level.spikes != null)
            foreach (var ls in level.spikes)
            {
                var s = new Spike { theta = CylMath.CellToTheta(ls.cell), y = ls.tier * GameConstants.TierSpacing };
                s.plat = PlatformAtBase(s.theta, s.y); // the platform under it, at its drawn spot (a moving one may already be offset)
                if (s.plat is MovingPlatform m) s.rel = CylMath.AngleDiff(s.theta, m.baseStart);
                s.t = Build.Spawn("Spike", platformRoot);
                Spikes.Add(s);
                PlaceSpike(s);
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

    void AddMovingPlatform(LevelPlatform lp)
    {
        var b = MakePlatform(Mathf.Max(1, lp.tier), lp.start, lp.length); // never a full ring
        var m = new MovingPlatform
        {
            startCell = b.startCell, lengthCells = b.lengthCells, thetaStart = b.thetaStart, thetaEnd = b.thetaEnd, y = b.y, thickness = b.thickness,
            axis = lp.moveAxis, cells = lp.moveCells, speed = lp.moveSpeed, phase = Mathf.Repeat(lp.movePhase, 1f),
            baseStart = b.thetaStart, baseEnd = b.thetaEnd, baseY = b.y,
        };
        Platforms.Add(m);
        CreateCurvedPlatformMesh(m, 0x1e293b, GameTuning.I.MovingPlatformRim, KitLook.Arc); // same block, its own rim colour
        PlaceMovingPlatform(m, m.Offset(0f));
        m.dTheta = m.dy = 0f;
    }

    void PlaceMovingPlatform(MovingPlatform m, float off)
    {
        float oldStart = m.thetaStart, oldY = m.y;
        m.offset = off;
        if (m.axis == MoveAxis.Around)
        {
            float d = CylMath.Rad(off);
            m.thetaStart = CylMath.WrapAngle(m.baseStart + d); m.thetaEnd = CylMath.WrapAngle(m.baseEnd + d);
            m.mesh.transform.localRotation = Quaternion.Euler(0f, -d * Mathf.Rad2Deg, 0f); // +y rotation turns theta the other way
        }
        else
        {
            m.y = m.baseY + off;
            m.mesh.transform.localPosition = new Vector3(0f, off, 0f);
        }
        m.dTheta = CylMath.AngleDiff(m.thetaStart, oldStart); m.dy = m.y - oldY;
    }

    void MovePlatforms(float dt)
    {
        foreach (var p in Platforms)
            if (p is MovingPlatform m)
            {
                if (dt <= 0f) { m.dTheta = m.dy = 0f; continue; }
                m.time += dt;
                PlaceMovingPlatform(m, m.Offset(m.time));
            }
    }

    // Look: Prefabs/Mirror. Slab is tilted +45 deg about Z ("/", local +X = +theta = screen right) or -45 deg ("\\");
    // Handles show only on a pushable mirror (one standing on a platform).
    void CreateMirrorMesh(Mirror m)
    {
        m.t = Build.Spawn("Mirror", platformRoot);
        m.t.name = m.slash ? "Mirror /" : "Mirror \\";
        Build.Child(m.t, "Slab").localRotation = Quaternion.Euler(0f, 0f, m.slash ? 45f : -45f);
        Build.Child(m.t, "Handles").gameObject.SetActive(m.plat != null);
        PlaceMirror(m);
    }

    // Look: Prefabs/Wall (one cell, centred).
    void CreateWallMesh(Wall w)
    {
        var t = Build.Spawn("Wall", platformRoot);
        t.SetPositionAndRotation(CylMath.CylToWorld(w.theta, (w.y0 + w.y1) / 2f), Quaternion.LookRotation(-CylMath.Outward(w.theta), Vector3.up));
    }

    // Look: Prefabs/Spike (its size there is the look only; the hit box comes from GameTuning.SpikeHalfCells / SpikeHeight).
    void PlaceSpike(Spike s)
    {
        if (s.plat is MovingPlatform m) { s.theta = CylMath.WrapAngle(m.thetaStart + s.rel); s.y = m.y; }
        s.t.SetPositionAndRotation(CylMath.CylToWorld(s.theta, s.y), Quaternion.LookRotation(-CylMath.Outward(s.theta), Vector3.up));
        if (s.t.gameObject.activeSelf != s.Active) s.t.gameObject.SetActive(s.Active);
    }

    // The platform laid out at (theta, y) in the level: a moving one at its drawn spot wherever it is now. Null if none.
    public Platform PlatformAtBase(float theta, float y)
    {
        foreach (var p in Platforms)
        {
            var m = p as MovingPlatform;
            float py = m != null ? m.baseY : p.y, ps = m != null ? m.baseStart : p.thetaStart, pe = m != null ? m.baseEnd : p.thetaEnd;
            if (Mathf.Abs(py - y) < 0.01f && CylMath.IsAngleInArc(theta, ps, pe, p.isFullRing)) return p;
        }
        return null;
    }

    // Is the player's feet box (feet y, theta) in a spike row? Returns it (else null).
    public Spike SpikeAt(float theta, float feetY)
    {
        var g = GameTuning.I;
        foreach (var s in Spikes)
            if (s.Active && Mathf.Abs(CylMath.AngleDiff(theta, s.theta)) * CylMath.PlayRadius < g.SpikeHalfCells && feetY > s.y - 0.1f && feetY < s.y + g.SpikeHeight) return s;
        return null;
    }

    // Look: Prefabs/Heart (its size there is the look only; the hit radius comes from GameTuning.HeartScale).
    void CreateHeartMesh(Heart h)
    {
        h.t = Build.Spawn("Heart", platformRoot);
        h.t.SetPositionAndRotation(CylMath.CylToWorld(h.theta, h.y), Quaternion.LookRotation(-CylMath.Outward(h.theta), Vector3.up));
    }

    // Does a shot centred here overlap a heart (round shot core vs round crystal, any direction)? Returns it (else null).
    public Heart HeartAt(float theta, float y)
    {
        float reach = GameTuning.I.HeartRadius + GameTuning.I.HeartShotRadius;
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
        float contact = CylMath.Rad(GameTuning.I.MirrorContact);
        foreach (var m in Mirrors)
        {
            if (m.plat == null || y - m.plat.y < -0.5f || y - m.plat.y > 1.2f) continue; // jumping over it does not push
            float d = CylMath.AngleDiff(m.theta, theta) * dir; // how far the mirror is ahead of the player
            if (d <= 0f || d >= contact) continue;
            float move = Mathf.Min(contact - d, CylMath.Rad(GameTuning.I.MirrorPushSpeed) * GameManager.Dt, Room(m, dir));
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
        MovePlatforms(GameManager.IsPlaying ? GameManager.Dt : 0f); // paused: no step, so nothing gets carried
        foreach (var s in Spikes) if (s.plat != null) PlaceSpike(s); // ride moving platforms, hide while the platform is broken
        if (!GameManager.IsPlaying) return;
        float step = CylMath.Rad(GameTuning.I.MirrorSnapSpeed) * GameManager.Dt;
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

    // A plain (blue-rimmed) platform added during play, e.g. the piece a breaker keeps under its feet; RemovePlatform takes it away.
    public Platform AddPlainPlatform(Platform p)
    {
        Platforms.Add(p);
        CreateCurvedPlatformMesh(p, 0x1e293b, 0x38bdf8, KitLook.Arc);
        return p;
    }

    public void RemovePlatform(Platform p)
    {
        Platforms.Remove(p);
        if (p.mesh != null) Destroy(p.mesh);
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

    // Kit platform looks (jsp_cyber_kit JSP_Platform_*), rebuilt along each platform so footprint and tiling stay exact:
    // Arc = ordinary/moving platforms (circuit-rect top, glowing outer rim, light flowing on the outer face),
    // Ring = the floor ring (same top, rims on both edges, violet flow), Disc = yellow breakable ones (kaleido top, dense flow),
    // Tile = ceiling pieces (circuit-rect underside split into one glowing-edged tile per cell).
    enum KitLook { Arc, Ring, Disc, Tile }

    readonly Dictionary<(KitLook, int, int), Material> kitTopCache = new Dictionary<(KitLook, int, int), Material>();
    readonly Dictionary<(KitLook, int), Material> kitFlowCache = new Dictionary<(KitLook, int), Material>();

    static Material LoadKit(string name)
    {
        var src = Resources.Load<Material>("Prefabs/Materials/" + name);
        if (src == null) throw new MissingReferenceException($"[OrbitBreaker] 머티리얼이 없습니다: Assets/Resources/Prefabs/Materials/{name}.mat");
        return src;
    }

    // Top (or Tile underside): kit texture tinted by the variant colour, its light marks in the rim colour.
    Material KitTop(KitLook look, int colorHex, int rimHex)
    {
        if (kitTopCache.TryGetValue((look, colorHex, rimHex), out var m)) return m;
        m = new Material(LoadKit(look == KitLook.Disc ? "PlatKit_Kaleido" : "PlatKit_Rects")) { color = GameConstants.Hex(colorHex) * 2.2f }; // dark kit texture lifted to the variant colour
        m.SetColor("_EmissionColor", GameConstants.Hex(rimHex) * 1.3f);
        return kitTopCache[(look, colorHex, rimHex)] = m;
    }

    // Additive light pulses on the outer face (the kit's Flow material), in the rim colour.
    Material KitFlow(KitLook look, int rimHex)
    {
        if (kitFlowCache.TryGetValue((look, rimHex), out var m)) return m;
        m = new Material(LoadKit(look == KitLook.Disc ? "PlatKit_FlowDense" : "PlatKit_FlowSparse"));
        var c = look == KitLook.Ring ? GameConstants.Hex(0xa78bfa) : GameConstants.Hex(rimHex); // floor ring: the kit's violet flow
        m.SetColor("_Color", c);
        m.SetColor("_HotColor", Color.Lerp(c, Color.white, 0.75f));
        m.SetFloat("_Speed", GameTuning.I.TowerFlowSpeed);
        m.SetFloat("_Intensity", GameTuning.I.PlatformFlowIntensity);
        return kitFlowCache[(look, rimHex)] = m;
    }

    // One mesh per platform in world space (a moving platform turns/lifts its object). Same footprint as before: top at p.y,
    // p.thickness deep, CylRadius-0.05 .. CylRadius+1.35. Kit textures are square, about one platform width (1.4) per repeat,
    // and a whole number of repeats goes round the ring at any cell count, so nothing seams (full rings included).
    // Submeshes: 0 top, 1 sides/bottom/ends (variant colour), 2 unlit rim / tile edges, 3 additive flow on the outer face.
    void CreateCurvedPlatformMesh(Platform p, int colorHex, int rimHex, KitLook look)
    {
        const float RimW = 0.1f, RimH = 0.07f, SeamW = 0.05f;
        float innerR = CylMath.CylRadius - 0.05f, outerR = CylMath.CylRadius + 1.35f, rimR = outerR - RimW;
        bool innerRim = look == KitLook.Ring;
        float topIn = innerRim ? innerR + RimW : innerR;
        float arcLen = p.isFullRing ? Mathf.PI * 2f : CylMath.WrapAngle(p.thetaEnd - p.thetaStart);
        float start = p.isFullRing ? 0f : p.thetaStart, top = p.y, bot = p.y - p.thickness, lip = top - RimH;
        float f = Mathf.Max(1f, Mathf.Round(CylMath.Cells / 1.4f)) / CylMath.Cells; // texture repeats per cell (whole number per lap)
        int segs = Mathf.Max(4, Mathf.CeilToInt(arcLen * CylMath.PlayRadius * 4f)); // 4 per cell
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>();
        var tri = new[] { new List<int>(), new List<int>(), new List<int>(), new List<int>() };

        // Quad a-b-c-d with per-corner normals; winding picked so the face shows on its normal's side.
        void Quad(int sub, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 na, Vector3 nb, Vector3 nc, Vector3 nd, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d); n.Add(na); n.Add(nb); n.Add(nc); n.Add(nd); uv.Add(ua); uv.Add(ub); uv.Add(uc); uv.Add(ud);
            bool flip = Vector3.Dot(Vector3.Cross(b - a, c - a), na + nc) < 0f;
            if (flip) tri[sub].AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            else tri[sub].AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        Vector3 P(float th, float y, float r) => CylMath.CylToWorld(th, y, r);
        float V(float r) => (r - innerR) * f; // across the width, same scale as along it (1 unit = 1 cell)

        for (int i = 0; i < segs; i++)
        {
            float a0 = start + arcLen * i / segs, a1 = start + arcLen * (i + 1) / segs;
            float c0 = (a0 - start) * CylMath.PlayRadius, c1 = (a1 - start) * CylMath.PlayRadius; // cells from the start edge
            float u0 = c0 * f, u1 = c1 * f;
            Vector3 o0 = CylMath.Outward(a0), o1 = CylMath.Outward(a1);
            float vb = 0f, vl = (lip - bot) * f;
            // top (kit texture: u along the ring, v inner -> outer)
            Quad(0, P(a0, top, topIn), P(a1, top, topIn), P(a1, top, rimR), P(a0, top, rimR), Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                new Vector2(u0, V(topIn)), new Vector2(u1, V(topIn)), new Vector2(u1, V(rimR)), new Vector2(u0, V(rimR)));
            // outer side below the rim (+ its flow overlay), inner side, bottom (Tile: kit texture underneath)
            Quad(1, P(a0, bot, outerR), P(a1, bot, outerR), P(a1, lip, outerR), P(a0, lip, outerR), o0, o1, o1, o0,
                new Vector2(u0, vb), new Vector2(u1, vb), new Vector2(u1, vl), new Vector2(u0, vl));
            Quad(3, P(a0, bot, outerR), P(a1, bot, outerR), P(a1, lip, outerR), P(a0, lip, outerR), o0, o1, o1, o0,
                new Vector2(u0, vb), new Vector2(u1, vb), new Vector2(u1, vl), new Vector2(u0, vl));
            Quad(1, P(a0, bot, innerR), P(a0, top, innerR), P(a1, top, innerR), P(a1, bot, innerR), -o0, -o0, -o1, -o1,
                new Vector2(u0, 0f), new Vector2(u0, 1f), new Vector2(u1, 1f), new Vector2(u1, 0f));
            Quad(look == KitLook.Tile ? 0 : 1, P(a0, bot, innerR), P(a0, bot, outerR), P(a1, bot, outerR), P(a1, bot, innerR), Vector3.down, Vector3.down, Vector3.down, Vector3.down,
                new Vector2(u0, V(innerR)), new Vector2(u0, V(outerR)), new Vector2(u1, V(outerR)), new Vector2(u1, V(innerR)));
            // rim strip: top band and outer lip (Ring: the same on the inner edge)
            Quad(2, P(a0, top, rimR), P(a1, top, rimR), P(a1, top, outerR), P(a0, top, outerR), Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            Quad(2, P(a0, lip, outerR), P(a1, lip, outerR), P(a1, top, outerR), P(a0, top, outerR), o0, o1, o1, o0,
                Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            if (innerRim)
                Quad(2, P(a0, top, innerR), P(a1, top, innerR), P(a1, top, topIn), P(a0, top, topIn), Vector3.up, Vector3.up, Vector3.up, Vector3.up,
                    Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        }
        if (look == KitLook.Tile) // one glowing edge per cell boundary on the underside (the kit tile's light frame), just below it
        {
            float yb = bot - 0.004f;
            int seams = Mathf.RoundToInt(arcLen * CylMath.PlayRadius) + (p.isFullRing ? 0 : 1);
            for (int k = 0; k < seams; k++)
            {
                float th = start + k / CylMath.PlayRadius, h = SeamW / CylMath.PlayRadius;
                if (!p.isFullRing && (th - h < start - 1e-4f || th + h > start + arcLen + 1e-4f)) th = Mathf.Clamp(th, start + h, start + arcLen - h);
                Quad(2, P(th - h, yb, innerR), P(th - h, yb, outerR), P(th + h, yb, outerR), P(th + h, yb, innerR), Vector3.down, Vector3.down, Vector3.down, Vector3.down,
                    Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            }
        }
        if (!p.isFullRing) // end caps
            foreach (var (th, dir) in new[] { (start, -1f), (start + arcLen, 1f) })
            {
                Vector3 t = CylMath.Tangent(th) * dir;
                Quad(1, P(th, bot, innerR), P(th, bot, outerR), P(th, top, outerR), P(th, top, innerR), t, t, t, t,
                    new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f));
            }

        var mesh = new Mesh { name = "KitPlatform" };
        if (v.Count > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        mesh.SetVertices(v); mesh.SetNormals(n); mesh.SetUVs(0, uv);
        mesh.subMeshCount = 4;
        for (int k = 0; k < 4; k++) mesh.SetTriangles(tri[k], k);
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        var go = Build.MeshObject("Platform", platformRoot, mesh, null);
        go.GetComponent<MeshRenderer>().sharedMaterials = new[] { KitTop(look, colorHex, rimHex), CachedMat(colorHex, true), CachedMat(rimHex, false), KitFlow(look, rimHex) };
        p.mesh = go;
    }

    // Same blocks as a platform, each tilted to follow the slope (visual run at the block's radius).
    void CreateRampMesh(Ramp r)
    {
        float innerR = CylMath.CylRadius - 0.05f, outerR = CylMath.CylRadius + 1.35f, midR = (innerR + outerR) * 0.5f;
        float arcLen = CylMath.WrapAngle(r.thetaEnd - r.thetaStart);
        int segments = Mathf.Max(8, Mathf.CeilToInt(arcLen / (Mathf.PI * 2f) * 96));
        float step = arcLen / segments;
        float tilt = Mathf.Atan2(GameConstants.TierSpacing, arcLen * midR); // rad
        float stretch = 1.04f / Mathf.Cos(tilt);
        var group = new GameObject("Ramp").transform;
        r.mesh = group.gameObject;
        group.SetParent(platformRoot, false);
        Material block = CachedMat(0x1e293b, true), strip = CachedMat(0x38bdf8, false);
        // LookRotation(outward): local +X points to -theta, and +Z rotation lifts +X, so a +theta rise tilts the other way.
        var tiltRot = Quaternion.Euler(0f, 0f, -r.dir * tilt * Mathf.Rad2Deg);
        for (int i = 0; i < segments; i++)
        {
            float aMid = r.thetaStart + (i + 0.5f) * step, h = r.Height(aMid);
            var rot = Quaternion.LookRotation(CylMath.Outward(aMid), Vector3.up) * tiltRot;
            var b = Build.Prim(PrimitiveType.Cube, group, CylMath.CylToWorld(aMid, h, midR) + rot * Vector3.down * (r.thickness * 0.5f), new Vector3(outerR * step * stretch, r.thickness, outerR - innerR), block);
            b.transform.localRotation = rot;
            var s = Build.Prim(PrimitiveType.Cube, group, CylMath.CylToWorld(aMid, h - 0.035f, outerR - 0.04f), new Vector3(outerR * step * stretch, 0.07f, 0.12f), strip);
            s.transform.localRotation = rot;
        }
    }

    // Port of resolveVerticalPlatform: applies gravity, lands on platforms when falling. Returns landed.
    // ramps: also stand on Ramps (the player only); standing on one (vy was 0) follows it up and down while walking.
    // fallGravity: gravity while falling (the player's ramped value); 0 = FallGravity.
    // passCeilings: jumps through Ceilings from below (the player); enemies still bump their heads on them.
    public bool ResolveVertical(float theta, ref float y, ref float vy, float prevY, float dt, Platform skip, out Platform landedPlat, bool ramps = false, float fallGravity = 0f, bool passCeilings = false)
    {
        bool wasStanding = vy == 0f;
        vy += (vy < 0f ? (fallGravity != 0f ? fallGravity : GameTuning.I.FallGravity) : GameTuning.I.Gravity) * dt;
        float nextY = y + vy * dt;
        bool landed = false;
        landedPlat = null;

        if (vy <= 0f)
        {
            foreach (var p in Platforms)
            {
                if (p.broken || p == skip) continue;
                float rise = p is MovingPlatform mp && mp.dy > 0f ? mp.dy : 0f; // a rising platform catches feet it just passed
                if (CylMath.IsAngleInArc(theta, p.thetaStart, p.thetaEnd, p.isFullRing) && prevY >= p.y - 0.08f - rise && nextY <= p.y)
                {
                    nextY = p.y; vy = 0f; landed = true; landedPlat = p;
                    break;
                }
            }
        }
        if (ramps && vy <= 0f)
            foreach (var r in Ramps)
            {
                // A standing player keeps its feet one frame of walking past either end: the step that leaves the high end
                // would otherwise start one frame below the next platform (outside its 0.08 landing margin) and fall through.
                float past = wasStanding ? CylMath.Rad(GameTuning.I.PlayerSpeed * dt) : 0f;
                if (r == skip || !CylMath.IsAngleInArc(theta, r.thetaStart - past, r.thetaEnd + past, false)) continue;
                float h = r.Height(theta);
                float follow = GameConstants.RampSnap + GameConstants.TierSpacing / r.lengthCells * GameTuning.I.PlayerSpeed * dt; // one frame of walking along the slope
                bool land = (prevY >= h - 0.08f && nextY <= h) || (wasStanding && Mathf.Abs(y - h) <= follow);
                if (land && (!landed || h > nextY)) { nextY = h; vy = 0f; landed = true; landedPlat = r; }
            }
        // Walls: their top is a floor (landedPlat stays null), their bottom a ceiling.
        float halfW = CylMath.Rad(0.5f + GameConstants.BodyHalfCells * 0.5f);
        foreach (var w in Walls)
        {
            if (Mathf.Abs(CylMath.AngleDiff(theta, w.theta)) >= halfW) continue;
            if (vy <= 0f && !landed && prevY >= w.y1 - 0.08f && nextY <= w.y1) { nextY = w.y1; vy = 0f; landed = true; }
            else if (vy > 0f && prevY + GameConstants.BodyHeight <= w.y0 + 0.05f && nextY + GameConstants.BodyHeight > w.y0) { nextY = w.y0 - GameConstants.BodyHeight; vy = 0f; }
        }

        // Ceilings: solid from below only (a head bump, not for passCeilings); from above nothing lands on them.
        if (!passCeilings)
        foreach (var c in Ceilings)
            if (vy > 0f && CylMath.IsAngleInArc(theta, c.thetaStart, c.thetaEnd, c.isFullRing)
                && prevY + GameConstants.BodyHeight <= c.y - c.thickness + 0.05f && nextY + GameConstants.BodyHeight > c.y - c.thickness)
            { nextY = c.y - c.thickness - GameConstants.BodyHeight; vy = 0f; }

        if (nextY < 0f) // safety floor
        {
            nextY = 0f; vy = 0f; landed = true; landedPlat = Platforms.Count > 0 ? Platforms[0] : null;
        }

        y = nextY;
        return landed;
    }
}
