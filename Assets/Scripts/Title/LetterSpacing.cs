using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Letter spacing for a single-line legacy UI.Text: each glyph quad moves right by spacing * its character index.
// Centre/right-aligned text is then shifted back by half/all of the added width so it stays centred/right-aligned.
// Whitespace makes no quads (Unity 2019.1+), so it is skipped when pairing quads with characters but still counts toward the offset.
[RequireComponent(typeof(Text))]
public class LetterSpacing : BaseMeshEffect
{
    public float spacing = 3f;
    static readonly List<UIVertex> verts = new List<UIVertex>();

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        var t = GetComponent<Text>();
        string text = t.text;
        float added = spacing * Mathf.Max(0, text.Length - 1);
        float shift = 0f;
        switch (t.alignment)
        {
            case TextAnchor.UpperCenter: case TextAnchor.MiddleCenter: case TextAnchor.LowerCenter: shift = -added * 0.5f; break;
            case TextAnchor.UpperRight: case TextAnchor.MiddleRight: case TextAnchor.LowerRight: shift = -added; break;
        }
        verts.Clear();
        vh.GetUIVertexStream(verts); // 6 vertices per glyph quad
        int quad = 0;
        for (int i = 0; i < text.Length && quad * 6 < verts.Count; i++)
        {
            if (char.IsWhiteSpace(text[i])) continue;
            for (int k = quad * 6; k < quad * 6 + 6; k++)
            {
                var v = verts[k];
                v.position.x += spacing * i + shift;
                verts[k] = v;
            }
            quad++;
        }
        vh.Clear();
        vh.AddUIVertexTriangleStream(verts);
    }
}
