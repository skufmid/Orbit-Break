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

// Cylinder backdrop, fog/ambient (initThree) and curved platforms (buildPlatforms) + vertical platform physics.
public class World : MonoBehaviour
{
    public static World Instance { get; private set; }

    public readonly List<Platform> Platforms = new List<Platform>();
    public readonly List<Platform> TopTierPlatforms = new List<Platform>(); // exit door goes on TopTierPlatforms[0]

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

        // Circumference (cells) is per stage; cylinder and ring are rebuilt to match.
        int cells = GameConstants.StageCells(stage);
        CylMath.SetCells(cells);
        RenderSettings.fogDensity = GameConstants.FogAtPlayer / CylMath.CamDepth; // same fog at the player as the HTML
        var cyl = Build.MeshObject("Cylinder", platformRoot, Build.CylinderSide(CylMath.CylRadius, GameConstants.CylHeight, 64), cylMat);
        cyl.transform.localPosition = Vector3.up * (GameConstants.CylHeight / 2f - 2f);
        // Show the grid: texture has 32 panels x 16 rings -> one panel per cell (edges at half cells), one ring per unit.
        cylMat.mainTextureScale = new Vector2(cells / 32f, GameConstants.CylHeight / 16f);
        cylMat.mainTextureOffset = new Vector2(0.5f / 32f, 0f);
        var ring = Build.MeshObject("TopRing", platformRoot, Build.Torus(CylMath.CylRadius + 0.05f, 0.08f, 8, 64), ringMat);
        ring.transform.localPosition = Vector3.up * (GameConstants.CylHeight - 2.2f);

        var ground = new Platform { thetaStart = 0, thetaEnd = Mathf.PI * 2f, y = 0, thickness = 0.6f, isFullRing = true, lengthCells = cells };
        Platforms.Add(ground);
        CreateCurvedPlatformMesh(ground, 0x0f172a, 0x0ea5e9);

        bool isBoss = GameManager.GetStageInfo(stage).isBoss;
        float stageShift = (stage - 1) * 0.45f / (Mathf.PI * 2f) * cells; // HTML 0.45 rad per stage, in cells
        float h = GameConstants.TierSpacing;
        // (tier, platform count, length cells, start cell, stage-shift multiplier); HTML radians -> cells at 36/lap, rounded
        var tiers = isBoss
            ? new[] { (1, 4, 6, 2, 0f), (2, 3, 5, 6, 0f) }
            : new[] { (1, 4, 6, 1, 1f), (2, 4, 5, 5, 0.7f), (3, 3, 6, 3, 1.1f), (4, 3, 5, 9, 0.5f) };

        for (int t = 0; t < tiers.Length; t++)
        {
            var (tier, count, len, offset, shiftMult) = tiers[t];
            int first = offset + Mathf.RoundToInt(stageShift * shiftMult);
            for (int i = 0; i < count; i++)
            {
                int start = ((first + Mathf.RoundToInt((float)i * cells / count)) % cells + cells) % cells;
                var p = new Platform
                {
                    startCell = start, lengthCells = len, y = tier * h, thickness = 0.36f, isFullRing = false,
                    thetaStart = CylMath.CellToTheta(start - 0.5f), thetaEnd = CylMath.CellToTheta(start + len - 0.5f),
                };
                Platforms.Add(p);
                CreateCurvedPlatformMesh(p, 0x1e293b, 0x38bdf8);
                if (t == tiers.Length - 1) TopTierPlatforms.Add(p);
            }
        }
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
