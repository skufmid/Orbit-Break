using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// "LAP KILL!" popup: a shot that went round the cylinder (or came back off a mirror) and hit the same enemy a second
// time finished it. StageController queues the spot; the popup pops in over it, rises with the spot and fades.
public partial class GameUI
{
    const float LapPopLife = 1.0f;
    static readonly List<Vector3> lapKillQueue = new List<Vector3>();
    readonly List<(RectTransform rt, Text t, Vector3 world, float age)> lapPops = new List<(RectTransform, Text, Vector3, float)>();

    public static void LapKill(Vector3 world) => lapKillQueue.Add(world);

    void UpdateLapPops()
    {
        var cam = Camera.main;
        if (canvasRt == null || cam == null) { lapKillQueue.Clear(); return; }
        foreach (var w in lapKillQueue)
        {
            var rt = Rt("LapKill", canvasRt, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(420, 70));
            var t = rt.gameObject.AddComponent<Text>();
            t.font = font; t.text = "LAP KILL!"; t.fontSize = 34; t.alignment = TextAnchor.MiddleCenter;
            t.horizontalOverflow = HorizontalWrapMode.Overflow; t.verticalOverflow = VerticalWrapMode.Overflow;
            t.color = C(0xfde047); t.raycastTarget = false;
            var o = rt.gameObject.AddComponent<Outline>(); o.effectColor = C(0x0f172a, 0.9f); o.effectDistance = new Vector2(2, -2);
            lapPops.Add((rt, t, w, 0f));
        }
        lapKillQueue.Clear();

        Vector2 size = canvasRt.rect.size;
        for (int i = lapPops.Count - 1; i >= 0; i--)
        {
            var p = lapPops[i];
            p.age += Time.unscaledDeltaTime;
            if (p.age >= LapPopLife || p.rt == null) { if (p.rt != null) Destroy(p.rt.gameObject); lapPops.RemoveAt(i); continue; }
            lapPops[i] = p;
            Vector3 sp = cam.WorldToScreenPoint(p.world + Vector3.up * (p.age * 1.4f)); // drifts up
            bool vis = sp.z > 0f;
            if (p.rt.gameObject.activeSelf != vis) p.rt.gameObject.SetActive(vis);
            if (!vis) continue;
            p.rt.anchoredPosition = new Vector2(sp.x / Screen.width * size.x, sp.y / Screen.height * size.y);
            float k = p.age / LapPopLife;
            float s = p.age < 0.12f ? Mathf.Lerp(0.5f, 1.35f, p.age / 0.12f) : Mathf.Lerp(1.35f, 1f, Mathf.Clamp01((p.age - 0.12f) / 0.15f)); // pop in
            p.rt.localScale = Vector3.one * s;
            var c = p.t.color; c.a = k < 0.7f ? 1f : 1f - (k - 0.7f) / 0.3f; p.t.color = c; // fade over the last 30%
        }
    }
}
