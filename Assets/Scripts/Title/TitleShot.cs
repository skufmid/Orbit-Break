using System.Collections.Generic;
using UnityEngine;

// Title-only visual of the player's shot: the same Prefabs/PlayerShot (Core/Aura/Ring) flying along the ring and fading out.
// No gameplay: this is NOT PlayerProjectile (that one needs World/StageController and stops when the game isn't "playing").
public class TitleShot : MonoBehaviour
{
    // The title camera is much closer than the game camera, so the shot is drawn smaller than in the game (visual only).
    public const float VisualScale = 0.42f;

    float theta, y, travelled, range, speed, fadeStart, age, blendTime, slowTail, tailSpeed;
    int dir;
    Vector3 visOffset;
    Transform ring;
    readonly List<(Material m, float a)> mats = new List<(Material, float)>();

    // muzzle: world position of the gun tip; the shot flies on the ring line (feet + ShotHeight) and starts at the muzzle,
    // blending onto that line over blendTime (same idea as PlayerController.MuzzleWorld + GameTuning.MuzzleBlendTime).
    // fadeStartFrac: where along the range the fade begins (a shot that must still be solid when it comes back round uses ~0.96).
    // slowTail / tailSpeed: over the last slowTail units the shot eases down to tailSpeed, so a shot that comes back round
    // is seen approaching for a moment instead of flashing past (0 = constant speed).
    public static TitleShot Fire(float charTheta, float feetY, int dir, Vector3 muzzle, float speed = 11f, float range = 7f, float blendTime = 0.1f, float fadeStartFrac = 0.55f, float slowTail = 0f, float tailSpeed = 0f)
    {
        var t = Build.Spawn("PlayerShot", null);
        t.name = "TitleShot";
        var s = t.gameObject.AddComponent<TitleShot>();
        s.ring = Build.Child(t, "Model/Ring"); // the project's PlayerShot prefab nests Ring under Model (as PlayerProjectile uses)
        foreach (var r in t.GetComponentsInChildren<Renderer>()) { var m = r.material; s.mats.Add((m, m.color.a)); }
        s.dir = dir; s.speed = speed; s.range = range; s.blendTime = blendTime; s.fadeStart = range * fadeStartFrac;
        s.slowTail = slowTail; s.tailSpeed = tailSpeed;
        s.theta = charTheta + dir * 0.22f / CylMath.PlayRadius;
        s.y = feetY + GameConstants.ShotHeight;
        s.visOffset = muzzle - CylMath.CylToWorld(s.theta, s.y);
        t.position = muzzle;
        t.localScale = Vector3.one * VisualScale;
        return s;
    }

    // Time the shot needs for its whole range, including the slow tail (the tail speed varies linearly with the distance left).
    public static float FlightTime(float range, float speed, float slowTail, float tailSpeed)
    {
        if (slowTail <= 0f || tailSpeed >= speed) return range / speed;
        float tail = Mathf.Min(slowTail, range);
        float tailTime = tail / (speed - tailSpeed) * Mathf.Log(speed / tailSpeed);
        return (range - tail) / speed + tailTime;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        age += dt;
        float spd = speed;
        if (slowTail > 0f)
        {
            float left = range - travelled;
            if (left < slowTail) spd = tailSpeed + (speed - tailSpeed) * Mathf.Max(0f, left) / slowTail;
        }
        travelled += spd * dt;
        theta += dir * spd * dt / CylMath.PlayRadius;
        if (travelled >= range) { Destroy(gameObject); return; }

        float alpha = travelled < fadeStart ? 1f : Mathf.Max(0f, 1f - (travelled - fadeStart) / (range - fadeStart));
        foreach (var (m, a) in mats) { var c = m.color; c.a = a * alpha; m.color = c; }
        transform.localScale = Vector3.one * (VisualScale * (0.75f + 0.25f * alpha));
        ring.Rotate(dt * 4.5f * Mathf.Rad2Deg, dt * 3.0f * Mathf.Rad2Deg, 0f, Space.Self);
        transform.position = CylMath.CylToWorld(theta, y) + visOffset * Mathf.Max(0f, 1f - age / blendTime);
    }

    void OnDestroy()
    {
        foreach (var (m, _) in mats) if (m != null) Destroy(m); // per-instance copies made by renderer.material
    }
}
