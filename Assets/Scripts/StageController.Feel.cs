using System.Collections.Generic;
using UnityEngine;

// Game feel on enemies hit by my shots (Options > General, FeelSettings):
//   flash   every renderer of the enemy shows plain white for HitFlashTime, then its own materials again
//   squash  the body squashes flat and wide, then springs back with a little wobble over HitSquashTime
// (laser beams and particles are left alone). Killed enemies just drop their entry.
public partial class StageController
{
    class HitFeel { public Renderer[] rs; public Material[][] mats; public float flashT, squashT; public Vector3 baseScale; public bool flashing, squashing; }
    readonly Dictionary<Enemy, HitFeel> hitFeels = new Dictionary<Enemy, HitFeel>();
    Material hitFlashMat;
    const float HitFlashTime = 0.06f, HitSquashTime = 0.32f, HitSquashAmount = 0.22f;

    void EnemyHitFeel(Enemy e)
    {
        if (e.t == null || (!FeelSettings.HitFlash && !FeelSettings.HitSquash)) return;
        if (!hitFeels.TryGetValue(e, out var f)) { f = new HitFeel { baseScale = e.t.localScale }; hitFeels[e] = f; }
        if (FeelSettings.HitFlash)
        {
            if (hitFlashMat == null) hitFlashMat = Build.Unlit(Color.white);
            if (!f.flashing)
            {
                var rs = new List<Renderer>();
                foreach (var r in e.t.GetComponentsInChildren<Renderer>())
                {
                    if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer || !r.enabled) continue;
                    if (e.beam != null && r.transform.IsChildOf(e.beam)) continue;
                    rs.Add(r);
                }
                f.rs = rs.ToArray();
                f.mats = new Material[f.rs.Length][];
                for (int i = 0; i < f.rs.Length; i++)
                {
                    f.mats[i] = f.rs[i].sharedMaterials;
                    var white = new Material[f.mats[i].Length];
                    for (int j = 0; j < white.Length; j++) white[j] = hitFlashMat;
                    f.rs[i].sharedMaterials = white;
                }
                f.flashing = true;
            }
            f.flashT = HitFlashTime;
        }
        if (FeelSettings.HitSquash) { f.squashing = true; f.squashT = 0f; }
    }

    void EndFlash(HitFeel f)
    {
        if (!f.flashing) return;
        for (int i = 0; i < f.rs.Length; i++) if (f.rs[i] != null) f.rs[i].sharedMaterials = f.mats[i];
        f.flashing = false;
    }

    void UpdateHitFeel(float dt)
    {
        if (hitFeels.Count == 0) return;
        List<Enemy> done = null;
        foreach (var kv in hitFeels)
        {
            var e = kv.Key; var f = kv.Value;
            if (e.t == null || !enemies.Contains(e)) { (done ??= new List<Enemy>()).Add(e); continue; }
            if (f.flashing && (f.flashT -= dt) <= 0f) EndFlash(f);
            if (f.squashing)
            {
                f.squashT += dt;
                float u = f.squashT / HitSquashTime;
                if (u >= 1f) { f.squashing = false; e.t.localScale = f.baseScale; }
                else
                {
                    float w = Mathf.Exp(-u * 4.5f) * Mathf.Cos(u * Mathf.PI * 3f); // 1 at the hit, wobbles out
                    float s = HitSquashAmount * w;
                    e.t.localScale = Vector3.Scale(f.baseScale, new Vector3(1f + s * 0.7f, 1f - s, 1f + s * 0.7f));
                }
            }
            if (!f.flashing && !f.squashing) (done ??= new List<Enemy>()).Add(e);
        }
        if (done != null) foreach (var e in done) hitFeels.Remove(e);
    }

    void ClearHitFeel()
    {
        foreach (var f in hitFeels.Values) EndFlash(f);
        hitFeels.Clear();
    }
}
