using UnityEngine;
using UnityEngine.UI;

// Font + text for the Title UI (TitleMenu calls UIFonts.Apply). The original UIFonts was not in the delivered Title folder;
// this version uses the UI kit's Orbitron (OS fallback for Korean, set in UiKitImport) and the Loc table.
public static class UIFonts
{
    static Font font;

    public static void Apply(Text t, string text, bool title)
    {
        if (font == null) font = Resources.Load<Font>("UIKit/Fonts/Orbitron-Black");
        if (font != null) t.font = font;
        t.text = Loc.T(text);
        t.fontStyle = FontStyle.Normal; // Orbitron Black is already the heaviest weight: no faux bold (title kept for callers)
    }
}
