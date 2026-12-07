using UnityEngine;

// Title background: the game's own cylinder (cyber-kit material, same radius maths) with a ground ring and a few glowing
// bands, built in code like World does. Independent copy: it never touches World/StageController. Fog and ambient follow World.Awake
// (Main's World sets its own values again when Main loads).
public class TitleBackdrop : MonoBehaviour
{
    public Color BackColor = new Color32(0x05, 0x0a, 0x1c, 255); // dark navy
    public Color GlowColor = new Color32(0x38, 0xbd, 0xf8, 255); // sky blue
    [Range(0f, 0.05f)] public float FogDensity = 0.016f;

    Material cylMat, groundMat, glowMat, bandMat;

    void Awake()
    {
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = BackColor;
        RenderSettings.fogDensity = FogDensity;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = GameConstants.Hex(0x7aa2d6) * 0.55f;

        var kit = Resources.Load<Material>("Prefabs/Materials/Cylinder_CyberKit");
        if (kit == null) throw new MissingReferenceException("[OrbitBreaker] 머티리얼이 없습니다: Assets/Resources/Prefabs/Materials/Cylinder_CyberKit.mat");
        cylMat = new Material(kit);
        groundMat = Build.Lit(GameConstants.Hex(0x070d1c), 0.75f, 0.1f);
        glowMat = Build.Unlit(GlowColor);
        bandMat = Build.Unlit(GlowColor * 0.55f);

        int cells = CylMath.Cells;
        var cyl = Build.MeshObject("Cylinder", transform, Build.CylinderSide(CylMath.CylRadius, GameConstants.CylHeight, 64), cylMat);
        cyl.transform.localPosition = Vector3.up * (GameConstants.CylHeight / 2f - 2f);
        cylMat.mainTextureScale = new Vector2(Mathf.Max(1f, Mathf.Round(cells / 9f)), GameConstants.CylHeight / 7.5f);

        // Ground the character stands on (top at y = 0, like the game's tier 0).
        float outer = CylMath.PlayRadius + 2.2f;
        Build.MeshObject("Ground", transform, Build.Annulus(CylMath.CylRadius - 0.2f, outer, 64), groundMat);
        var edge = Build.MeshObject("GroundEdge", transform, Build.Torus(outer, 0.05f, 8, 96), glowMat);
        edge.transform.localPosition = Vector3.up * 0.01f;
        var inner = Build.MeshObject("GroundInnerGlow", transform, Build.Torus(CylMath.CylRadius + 0.04f, 0.035f, 8, 96), glowMat);
        inner.transform.localPosition = Vector3.up * 0.02f;

        // Thin bands up the wall give height and depth in the fog.
        foreach (float y in new[] { 3.4f, 6.6f, 10.2f })
        {
            var band = Build.MeshObject("Band", transform, Build.Torus(CylMath.CylRadius + 0.03f, 0.025f, 6, 96), bandMat);
            band.transform.localPosition = Vector3.up * y;
        }
    }

    void OnDestroy()
    {
        foreach (var m in new[] { cylMat, groundMat, glowMat, bandMat }) if (m != null) Destroy(m);
    }
}
