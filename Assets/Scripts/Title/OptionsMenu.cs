using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

// Title OPTIONS screen. The original OptionsMenu was not in the delivered Title folder, so this is a small stand-in with the
// same interface TitleMenu uses (Create / Open / IsOpen / onClosed): a kit panel with the language choice and CLOSE.
public class OptionsMenu : MonoBehaviour
{
    public bool IsOpen => panel != null && panel.activeSelf;

    GameObject panel;
    Action onClosed;
    Button[] langs;
    Text[] langTexts;
    Button close;

    public static OptionsMenu Create(Transform root, Sprite square, Action onClosed)
    {
        var go = new GameObject("Options", typeof(RectTransform));
        go.transform.SetParent(root, false);
        var m = go.AddComponent<OptionsMenu>();
        m.onClosed = onClosed;
        m.Build((RectTransform)go.transform, square);
        return m;
    }

    static Sprite Spr(string n) => Resources.Load<Sprite>("UI/Title/" + n);

    static RectTransform Node(string name, Transform parent, Vector2 size, Vector2 pos)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = size; rt.anchoredPosition = pos;
        return rt;
    }

    void Build(RectTransform self, Sprite square)
    {
        self.anchorMin = Vector2.zero; self.anchorMax = Vector2.one; self.offsetMin = self.offsetMax = Vector2.zero;
        var dim = self.gameObject.AddComponent<Image>(); // dims and blocks the title behind
        dim.sprite = square; dim.color = new Color(0.01f, 0.02f, 0.05f, 0.82f);
        panel = self.gameObject;

        var p = Node("Panel", self, new Vector2(660f, 467f), Vector2.zero);
        p.gameObject.AddComponent<Image>().sprite = Spr("PANEL_Menu");
        var plate = Node("TitlePlate", p, new Vector2(339f, 96f), new Vector2(0f, 467f / 2f - 25f));
        plate.gameObject.AddComponent<Image>().sprite = Spr("TITLE_Plate");
        var title = Label(Node("Text", plate, plate.sizeDelta, Vector2.zero), "OPTIONS", 28, Color.white);

        var row = Node("LangLabel", p, new Vector2(360f, 24f), new Vector2(0f, 70f));
        Label(row, "Language", 13, new Color(0.49f, 0.83f, 0.99f));
        string[] names = { "English", "한국어" };
        langs = new Button[2]; langTexts = new Text[2];
        for (int i = 0; i < 2; i++)
        {
            int k = i;
            var b = Btn(p, "Lang" + i, names[i], new Vector2(0f, 10f - i * 66f), () => Loc.Set((Lang)k), 20, out langTexts[i]);
            langs[i] = b;
        }
        close = Btn(p, "Close", "CLOSE", new Vector2(0f, -150f), Close, 20, out _);
        Loc.Changed += Refresh;
        Refresh();
        panel.SetActive(false);
    }

    void OnDestroy() => Loc.Changed -= Refresh;

    Button Btn(RectTransform parent, string name, string text, Vector2 pos, UnityEngine.Events.UnityAction act, int size, out Text label)
    {
        var rt = Node(name, parent, new Vector2(360f, 62f), pos);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = Spr("BTN_Default");
        var b = rt.gameObject.AddComponent<Button>();
        b.targetGraphic = img; b.transition = Selectable.Transition.SpriteSwap;
        b.spriteState = new SpriteState { highlightedSprite = Spr("BTN_Hover"), selectedSprite = Spr("BTN_Hover"), pressedSprite = Spr("BTN_Hover") };
        b.onClick.AddListener(SoundFX.UiClick);
        b.onClick.AddListener(act);
        label = Label(Node("Text", rt, rt.sizeDelta, Vector2.zero), text, size, new Color(0.73f, 0.9f, 0.99f));
        return b;
    }

    static Text Label(RectTransform rt, string text, int size, Color col)
    {
        var t = rt.gameObject.AddComponent<Text>();
        UIFonts.Apply(t, text, true);
        t.fontSize = size; t.color = col; t.alignment = TextAnchor.MiddleCenter; t.raycastTarget = false;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        return t;
    }

    void Refresh()
    {
        if (langTexts == null) return;
        for (int i = 0; i < langTexts.Length; i++) langTexts[i].color = (int)Loc.Current == i ? Color.white : new Color(0.55f, 0.7f, 0.8f);
    }

    public void Open()
    {
        panel.SetActive(true);
        Refresh();
        EventSystem.current.SetSelectedGameObject(close.gameObject);
    }

    void Close()
    {
        panel.SetActive(false);
        onClosed?.Invoke();
    }

    void Update()
    {
        if (IsOpen && Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) { SoundFX.UiClick(); Close(); }
    }
}
