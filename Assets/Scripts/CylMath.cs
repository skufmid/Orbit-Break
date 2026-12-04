using UnityEngine;

// Cylinder coordinate helpers (theta, y) ported from the HTML.
// Unity is left-handed, so z is mirrored vs Three.js: the camera at theta=0 sits at -Z looking +Z,
// and +theta still moves right on screen.
public static class CylMath
{
    const float TwoPi = Mathf.PI * 2f;

    // Current stage's circumference in cells; World.BuildPlatforms sets it. The cylinder itself never changes size: a stage
    // with more cells cuts the same circle into more, narrower cells (angle per cell = 2 pi / Cells).
    public static int Cells { get; private set; } = GameConstants.DefaultCells;
    public static float PlayRadius => GameConstants.DefaultCells / TwoPi;   // walk circle = 36 units long on every stage
    public static float CylRadius => PlayRadius - GameConstants.WalkOffset;
    public static float CellArc => TwoPi * PlayRadius / Cells;              // world units per cell around the walk circle (1 at 36 cells)
    // Fixed framing (same view of the same cylinder on every stage): CamVisibleCells counts 36-cell-stage cells.
    // +0.5 cell so the outermost counted cells are not exactly on the silhouette.
    public static float CamDistance => PlayRadius / Mathf.Max(0.05f, Mathf.Cos(Mathf.PI * (GameTuning.I.CamVisibleCells + 0.5f) / GameConstants.DefaultCells));
    public static float CamDepth => CamDistance - PlayRadius; // camera to walk ring (player)

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Cells = GameConstants.DefaultCells; // domain reload may be off
    public static void SetCells(int cells) => Cells = cells;

    public static float CellToTheta(float cell) => WrapAngle(cell * TwoPi / Cells); // integer cell = cell centre
    public static float Rad(float cellsPerSecOrCells) => cellsPerSecOrCells * TwoPi / Cells; // cells (or cells/s) -> angle
    public static float ToCells(float angle) => angle * Cells / TwoPi;                         // angle -> cells
    public static float Arc(float htmlRad) => htmlRad * GameConstants.HtmlPlayRadius / PlayRadius; // HTML angle, same world arc length (hit sizes stay world-size)

    public static float WrapAngle(float a)
    {
        float r = a % TwoPi;
        if (r < 0f) r += TwoPi;
        return r;
    }

    // shortest signed difference a - b in [-PI, PI]
    public static float AngleDiff(float a, float b)
    {
        float d = WrapAngle(a - b);
        if (d > Mathf.PI) d -= TwoPi;
        return d;
    }

    public static bool IsAngleInArc(float theta, float start, float end, bool isFullRing)
    {
        if (isFullRing) return true;
        float t = WrapAngle(theta), s = WrapAngle(start), e = WrapAngle(end);
        if (s <= e) return t >= s && t <= e;
        return t >= s || t <= e;
    }

    public static Vector3 CylToWorld(float theta, float y) => CylToWorld(theta, y, PlayRadius);
    public static Vector3 CylToWorld(float theta, float y, float radius) =>
        new Vector3(Mathf.Sin(theta) * radius, y, -Mathf.Cos(theta) * radius);

    public static Vector3 Outward(float theta) => new Vector3(Mathf.Sin(theta), 0f, -Mathf.Cos(theta));

    // Direction of increasing theta (right on screen).
    public static Vector3 Tangent(float theta) => new Vector3(Mathf.Cos(theta), 0f, Mathf.Sin(theta));

    // Rotation whose local +Z faces along the walk direction (dir = +1/-1), +Y up.
    public static Quaternion Facing(float theta, int dir) => Quaternion.LookRotation(Tangent(theta) * dir, Vector3.up);
}
