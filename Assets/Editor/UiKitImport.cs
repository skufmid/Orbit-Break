using UnityEditor;
using UnityEngine;

// Import settings for the UI kit in Assets/Resources/UIKit: sprites (9-slice borders for rows and small buttons),
// and the Orbitron fonts with OS fallbacks so Korean (and the ♪ ▼ glyphs) draw with a system font.
public class UiKitImport : AssetPostprocessor
{
    const string Dir = "Assets/Resources/UIKit/", TitleDir = "Assets/Resources/UI/Title/"; // Title: the Title scene's art, plain sprites

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Dir) && !assetPath.StartsWith(TitleDir)) return;
        var ti = (TextureImporter)assetImporter;
        ti.textureType = TextureImporterType.Sprite;
        ti.spriteImportMode = SpriteImportMode.Single;
        ti.mipmapEnabled = false;
        ti.alphaIsTransparency = true;
        ti.maxTextureSize = 2048;
        ti.textureCompression = TextureImporterCompression.Uncompressed;
        ti.filterMode = FilterMode.Bilinear;
        ti.spritePixelsPerUnit = 100f;
        string n = System.IO.Path.GetFileNameWithoutExtension(assetPath);
        if (assetPath.StartsWith(TitleDir)) ti.spriteBorder = Vector4.zero;
        else if (n.StartsWith("ROW_")) ti.spriteBorder = new Vector4(90, 70, 90, 70);
        else if (n.StartsWith("SMALLBTN_")) ti.spriteBorder = new Vector4(70, 55, 70, 55);
        else if (n == "CARD_Frame") ti.spriteBorder = new Vector4(60, 64, 60, 58); // copy of BOTTOM_Plate: corners + edges only, the dots stay in the (undrawn) centre
        else if (n == "NOTICE_Bg") ti.spriteBorder = new Vector4(220, 70, 320, 70); // notice card: accents, notch and stripes stay in the corners
        else if (n == "LTOP_Panel") ti.spriteBorder = new Vector4(60, 60, 180, 60); // HP / Enemies panel: corners and the top-right notch kept
        else if (n.StartsWith("BAT_Cell_")) ti.spriteBorder = new Vector4(16, 16, 16, 16); // HP cell: rounded corners kept, stretched to fit the battery
        else if (n == "BOSS_Fill") ti.spriteBorder = new Vector4(90, 0, 90, 0);   // boss HP fill: slanted ends kept, middle stretched
        else if (n == "BOSS_Trail") ti.spriteBorder = new Vector4(30, 0, 30, 0);
        else if (n.StartsWith("TUT_Space")) ti.spriteBorder = new Vector4(60, 40, 60, 40); // wide key: corners kept, stretched to its text
        else if (n.StartsWith("KEYCAP_")) ti.spriteBorder = new Vector4(56, 56, 56, 56); // corners only: keycaps stretch wide (ESC, mouse)
        else if (n.StartsWith("BTN_")) ti.spriteBorder = new Vector4(70, 50, 240, 50); // right border keeps the top-right notch unstretched (menus draw it Simple, so they ignore this)
        else ti.spriteBorder = Vector4.zero;
    }

    void OnPreprocessAsset()
    {
        if (!assetPath.StartsWith(Dir) || !(assetImporter is TrueTypeFontImporter f)) return;
        // A font's own fallback list (in its .meta) wins: Orbitron Black / Bold fall back to the bundled S-Core Dream 9 / 7
        // for Korean (fallbackFontReferences, set by GUID, since both S-Core files share one family name), then OS fonts.
        if (f.fontNames != null && f.fontNames.Length > 0) return;
        f.fontNames = new[] { "Malgun Gothic", "Apple SD Gothic Neo", "Noto Sans CJK KR", "NanumGothic", "Segoe UI Symbol" };
    }
}
