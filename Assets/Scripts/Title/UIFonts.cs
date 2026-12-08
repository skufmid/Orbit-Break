using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Font + text for the Title UI (TitleMenu calls UIFonts.Apply). The original UIFonts was not in the delivered Title folder;
// this version uses the UI kit's Orbitron (OS fallback for Korean, set in UiKitImport) and the Loc table. Every text set here keeps its
// English key and is translated again when the language changes (Loc.Changed), so the title menu switches at once when the
// language is changed in OPTIONS (the shared settings window, KitUI.Settings).
public static class UIFonts
{
    static Font font;
    static readonly List<(Text t, string en)> texts = new List<(Text, string)>();
    static bool hooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { texts.Clear(); hooked = false; } // domain reload may be off (Loc clears its Changed then too)

    public static void Apply(Text t, string text, bool title)
    {
        if (font == null) font = Resources.Load<Font>("UIKit/Fonts/Orbitron-Bold");
        if (font != null) t.font = font;
        t.text = Loc.T(text);
        t.fontStyle = title ? FontStyle.Bold : FontStyle.Normal;
        texts.RemoveAll(e => e.t == null || e.t == t); // texts of a Title scene that was left drop out
        texts.Add((t, text));
        if (!hooked) { Loc.Changed += Relabel; hooked = true; }
    }

    static void Relabel()
    {
        texts.RemoveAll(e => e.t == null);
        foreach (var (t, en) in texts) t.text = Loc.T(en);
    }
}
