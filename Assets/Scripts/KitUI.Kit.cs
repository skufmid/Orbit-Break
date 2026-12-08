using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Neon UI kit (Assets/Resources/UIKit, imported by Assets/Editor/UiKitImport): sprite lookup, panel, buttons (KitUI, shared by GameUI and TitleSettings).
// Hover (mouse) or selection (keyboard/gamepad) swaps the sprite and shows the side arrows.
public class KitHover : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    public Image img;
    public Sprite normal, hover;
    public GameObject[] arrows;
    public Text text;
    public Color textNormal = Color.white, textHover = Color.white;
    public Graphic icon;                                            // optional: tinted like the text
    public Color iconNormal = Color.white, iconHover = Color.white;
    public bool selectOnHover; // menu buttons: hovering also selects, so only one button shows the highlight
    bool over, sel;

    public void OnPointerEnter(PointerEventData e)
    {
        over = true;
        if (selectOnHover && EventSystem.current != null) EventSystem.current.SetSelectedGameObject(gameObject);
        Refresh();
    }
    public void OnPointerExit(PointerEventData e)
    {
        over = false;
        if (selectOnHover && EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject) EventSystem.current.SetSelectedGameObject(null);
        Refresh();
    }
    public void OnSelect(BaseEventData e) { sel = true; Refresh(); }
    public void OnDeselect(BaseEventData e) { sel = false; Refresh(); }
    void OnDisable() { over = sel = false; Refresh(); }

    public void Refresh()
    {
        bool on = over || sel;
        if (img != null && normal != null) img.sprite = on && hover != null ? hover : normal;
        if (arrows != null) foreach (var a in arrows) if (a != null) a.SetActive(on);
        if (text != null) text.color = on ? textHover : textNormal;
        if (icon != null) icon.color = on ? iconHover : iconNormal;
    }
}

// Letter spacing for the legacy single-line Text labels of the kit (Text has no tracking setting of its own): every glyph
// quad is pushed right by Em * fontSize per glyph before it, then the line is re-centred for the label's alignment.
[RequireComponent(typeof(Text))]
public class KitLetterSpacing : BaseMeshEffect
{
    [Tooltip("자간 (글자 크기 대비 비율). 0 = 기본, 0.15 = 글자 크기의 15%만큼 벌어짐")] public float Em = 0.15f;

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || Em == 0f) return;
        var t = (Text)graphic;
        int quads = vh.currentVertCount / 4;
        if (quads < 2) return;
        float step = Em * t.fontSize;
        int col = (int)t.alignment % 3; // 0 left, 1 centre, 2 right
        float start = col == 0 ? 0f : col == 1 ? -0.5f * step * (quads - 1) : -step * (quads - 1);
        var v = new UIVertex();
        for (int q = 0; q < quads; q++)
        {
            float dx = start + step * q;
            for (int k = 0; k < 4; k++)
            {
                int i = q * 4 + k;
                vh.PopulateUIVertex(ref v, i);
                v.position.x += dx;
                vh.SetUIVertex(v, i);
            }
        }
    }
}

// Centres the visible letters (cap top to baseline, descenders ignored) vertically in the Text's rect, instead of the
// font's line box, which leaves more room above caps than below. fitWidth also scales a line that is too wide for the
// rect down (about its baseline) until it fits: one line, never wrapped. Add after any letter-spacing effect.
[RequireComponent(typeof(Text))]
public class KitTextCenter : BaseMeshEffect
{
    public bool fitWidth;
    public const float CapHeight = 0.72f; // Orbitron cap height, in em (font size)
    static readonly List<UIVertex> verts = new List<UIVertex>();
    static readonly Dictionary<float, int> bottoms = new Dictionary<float, int>();

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        verts.Clear(); vh.GetUIVertexStream(verts); // 6 per glyph quad
        int quads = verts.Count / 6;
        if (quads == 0) return;
        float top = float.MinValue, xMin = float.MaxValue, xMax = float.MinValue;
        bottoms.Clear();
        for (int q = 0; q < quads; q++)
        {
            float lo = float.MaxValue;
            for (int k = q * 6; k < q * 6 + 6; k++)
            {
                var p = verts[k].position;
                if (p.y > top) top = p.y;
                if (p.y < lo) lo = p.y;
                if (p.x < xMin) xMin = p.x;
                if (p.x > xMax) xMax = p.x;
            }
            float key = Mathf.Round(lo * 2f) / 2f;
            bottoms[key] = bottoms.TryGetValue(key, out var c) ? c + 1 : 1;
        }
        // baseline = the bottom most glyphs share (a "-" or a descender does not move it)
        float baseline = 0f; int best = -1;
        foreach (var kv in bottoms) if (kv.Value > best || (kv.Value == best && kv.Key > baseline)) { best = kv.Value; baseline = kv.Key; }

        var r = graphic.rectTransform.rect;
        float s = 1f;
        if (fitWidth && xMax - xMin > r.width && xMax > xMin) s = r.width / (xMax - xMin);
        int col = (int)((Text)graphic).alignment % 3;
        float ax = col == 0 ? xMin : col == 1 ? (xMin + xMax) * 0.5f : xMax;
        float dy = r.center.y - (baseline + (baseline + (top - baseline) * s)) * 0.5f;
        for (int i = 0; i < verts.Count; i++)
        {
            var v = verts[i];
            v.position.x = ax + (v.position.x - ax) * s;
            v.position.y = baseline + (v.position.y - baseline) * s + dy;
            verts[i] = v;
        }
        vh.Clear(); vh.AddUIVertexTriangleStream(verts);
    }
}

public abstract partial class KitUI
{
    static readonly Dictionary<string, Sprite> kitCache = new Dictionary<string, Sprite>();
    protected static readonly Color KitText = new Color(0.75f, 0.91f, 0.98f, 1f), KitSky = new Color(0.49f, 0.83f, 0.99f, 1f);

    protected static Sprite K(string name)
    {
        if (!kitCache.TryGetValue(name, out var s) || s == null) kitCache[name] = s = Resources.Load<Sprite>("UIKit/" + name);
        return s;
    }

    protected static Image KitImage(RectTransform rt, string sprite, bool raycast = false)
    {
        var i = rt.gameObject.AddComponent<Image>();
        i.sprite = K(sprite); i.raycastTarget = raycast;
        return i;
    }

    // Menu panel (PANEL_Menu, drawn at its own aspect) with the title plate on its top edge and the dots plate at the bottom.
    // Returns the content area: a vertical layout, children centred, give them explicit widths.
    protected Transform KitPanel(Transform root, string name, out GameObject go, string title, float w, out float contentW)
    {
        var rt = Node(name, root);
        Panel(rt, C(0x03060d, 0.78f), 0).raycastTarget = true; // dims and blocks clicks to the game
        go = rt.gameObject;
        float h = w * 1164f / 1644f, k = w / 1644f;
        var p = Rt("Panel", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h));
        KitImage(p, "PANEL_Menu");
        var plate = Rt("TitlePlate", p, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0.5f, 0.5f), new Vector2(0, -62 * k), new Vector2(844 * k, 240 * k));
        KitImage(plate, "TITLE_Plate");
        var t = Label(plate, title, 28, C(0xe0f2fe), FontStyle.Bold, TextAnchor.MiddleCenter);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.gameObject.AddComponent<KitLetterSpacing>();
        t.gameObject.AddComponent<KitTextCenter>(); // letters optically centred in the plate / button
        var bottom = Rt("BottomPlate", p, new Vector2(0.5f, 0), new Vector2(0.5f, 0), new Vector2(0.5f, 0.5f), new Vector2(0, 64 * k), new Vector2(0.2f * w, 0.2f * w * 144f / 380f));
        KitImage(bottom, "BOTTOM_Plate");
        var content = Rt("Content", p, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        content.offsetMin = new Vector2(0.13f * w, 0.1f * h); content.offsetMax = new Vector2(-0.13f * w, -0.2f * h);
        Layout<VerticalLayoutGroup>(content.gameObject, 0, 0, 0, TextAnchor.UpperCenter);
        contentW = w * 0.74f;
        return content;
    }

    // Big menu button: BTN_Default, BTN_Hover on hover/selection, arrows beside it.
    protected Button KitBtn(Transform parent, string name, string text, UnityAction onClick, float w, float h, int fontSize = 20, bool menu = true)
    {
        var rt = Node(name, parent);
        var img = KitImage(rt, "BTN_Default", true);
        var b = rt.gameObject.AddComponent<Button>();
        rt.gameObject.AddComponent<CursorTarget>(); // box button: the cursor turns into the crosshair over it
        b.targetGraphic = img; b.transition = Selectable.Transition.None; b.onClick.AddListener(onClick);
        if (!menu) b.navigation = new Navigation { mode = Navigation.Mode.None };
        Size(rt.gameObject, w, h);
        var t = Label(rt, text, fontSize, KitText, FontStyle.Bold, TextAnchor.MiddleCenter);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.gameObject.AddComponent<KitLetterSpacing>();
        t.gameObject.AddComponent<KitTextCenter>(); // letters optically centred in the plate / button
        var arrows = new GameObject[2];
        for (int i = 0; i < 2; i++)
        {
            bool left = i == 0;
            var a = Rt(left ? "ArrowL" : "ArrowR", rt, new Vector2(left ? 0 : 1, 0.5f), new Vector2(left ? 0 : 1, 0.5f), new Vector2(left ? 1 : 0, 0.5f), new Vector2(left ? -2 : 2, 0), new Vector2(22, 25));
            var ai = KitImage(a, left ? "ARROW_Right" : "ARROW_Left"); ai.color = KitSky; // both point in at the label: > TEXT <
            arrows[i] = a.gameObject; a.gameObject.SetActive(false);
        }
        var kh = rt.gameObject.AddComponent<KitHover>();
        kh.img = img; kh.normal = K("BTN_Default"); kh.hover = K("BTN_Hover"); kh.arrows = arrows; kh.text = t;
        kh.textNormal = KitText; kh.textHover = Color.white; kh.selectOnHover = menu;
        return b;
    }

    // Small sliced button (HUD, settings).
    protected Button SmallBtn(Transform parent, string name, string text, UnityAction onClick, float w, float h, int fontSize = 13, bool menu = true)
    {
        var rt = Node(name, parent);
        var img = KitImage(rt, "SMALLBTN_Default", true);
        img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 140f / h;
        var b = rt.gameObject.AddComponent<Button>();
        rt.gameObject.AddComponent<CursorTarget>(); // box button: the cursor turns into the crosshair over it
        b.targetGraphic = img; b.transition = Selectable.Transition.None; b.onClick.AddListener(onClick);
        if (!menu) b.navigation = new Navigation { mode = Navigation.Mode.None };
        Size(rt.gameObject, w, h);
        var t = Label(rt, text, fontSize, KitText, FontStyle.Bold, TextAnchor.MiddleCenter);
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.gameObject.AddComponent<KitTextCenter>();
        var kh = rt.gameObject.AddComponent<KitHover>();
        kh.img = img; kh.normal = K("SMALLBTN_Default"); kh.hover = K("SMALLBTN_Hover"); kh.text = t;
        kh.textNormal = KitText; kh.textHover = Color.white; kh.selectOnHover = menu;
        return b;
    }
}
