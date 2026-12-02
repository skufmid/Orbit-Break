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
public class Mirror { public float theta, y; public bool slash; }

// Cylinder backdrop, fog/ambient (initThree) and curved platforms (buildPlatforms) + vertical platform physics.
public class World : MonoBehaviour
{
    public static World Instance { get; private set; }

    public readonly List<Platform> Platforms = new List<Platform>();
    public readonly List<Platform> TopTierPlatforms = new List<Platform>(); // exit door goes on TopTierPlatforms[0]
    public readonly List<Mirror> Mirrors = new List<Mirror>();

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
            foreach (var lm in level.mirrors)
            {
                var m = new Mirror { theta = CylMath.CellToTheta(lm.cell), y = lm.tier * GameConstants.TierSpacing + GameConstants.ShotHeight, slash = lm.slash };
                Mirrors.Add(m);
                CreateMirrorMesh(m);
            }
    }

    // Thin glowing diagonal slab across one cell, facing the camera: "/" or "\\".
    void CreateMirrorMesh(Mirror m)
    {
        var t = new GameObject(m.slash ? "Mirror /" : "Mirror \\").transform;
        t.SetParent(platformRoot, false);
        // forward = inward so local +X is +theta (screen right); +45 deg about Z tilts +X up -> "/"
        t.SetPositionAndRotation(CylMath.CylToWorld(m.theta, m.y), Quaternion.LookRotation(-CylMath.Outward(m.theta), Vector3.up) * Quaternion.Euler(0f, 0f, m.slash ? 45f : -45f));
        Build.Prim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(1.45f, 0.32f, 0.3f), Build.UnlitTransparent(GameConstants.Hex(0x22d3ee, 0.3f)), "Glow");
        Build.Prim(PrimitiveType.Cube, t, Vector3.zero, new Vector3(1.4f, 0.1f, 0.5f), CachedMat(0xcffafe, false), "Slab");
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

        if (nextY < 0f) // safety floor
        {
            nextY = 0f; vy = 0f; landed = true; landedPlat = Platforms.Count > 0 ? Platforms[0] : null;
        }

        y = nextY;
        return landed;
    }
}
