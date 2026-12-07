using System.Collections;
using UnityEngine;

// The title-screen player. Spawns the game's own Prefabs/Player (same model, suit materials, glow) and drives its Legacy
// Animation clips itself; PlayerController is not involved at all. Idle is the resting state (slowly looking around); every
// few seconds one action - Shoot, Reload, Inspect or the self-hit sequence, never the same twice in a row - plays and the
// character returns to Idle. The character stays on its home spot (same ring maths as the game, CylMath).
public class TitleCharacter : MonoBehaviour
{
    public static TitleCharacter Instance { get; private set; }

    [Header("Action timing (seconds)")]
    [Tooltip("타이틀이 뜬 뒤 첫 동작까지")] public float FirstActionDelay = 2f;
    [Tooltip("한 동작이 끝난 뒤 가만히 서 있는 시간(초). 이 범위에서 무작위")] public float MinGap = 2f, MaxGap = 4f;

    [Header("Shoot")]
    [Tooltip("Shoot 클립이 이 비율만큼 재생됐을 때 발사")] [Range(0f, 1f)] public float FireAtClipFraction = 0.3f;
    [Range(0f, 1f)] public float DoubleShotChance = 0.4f;

    [Header("Idle look-around")]
    public float LookYaw = 16f;
    public float TurnTime = 0.32f;

    [Header("Title-only motions (Reload, Inspect, SelfHit_*) - assigned by 'Orbit Breaker/Rebuild Title Scene'")]
    [Tooltip("Assets/Title/Animations 의 Legacy 클립들. 비어 있으면 Shoot만 나옵니다.")] public AnimationClip[] ExtraClips;
    [Tooltip("새 모션(Reload, Inspect, SelfHit_*)의 재생 배속. 1 = 만든 그대로, 클수록 빠름")] [Range(0.5f, 2f)] public float ExtraClipSpeed = 1.3f;

    [Header("Self-hit sequence")]
    [Tooltip("한 바퀴 도는 총알의 속도 (원기둥 둘레 ≈ 36 유닛)")] public float LoopShotSpeed = 18f;
    [Tooltip("등 뒤에 닿기 전 마지막 구간(유닛)에서 총알이 이 속도까지 느려집니다. 화면 오른쪽에서 다가오는 모습이 보이도록")] public float LoopShotTail = 4f, LoopShotTailSpeed = 2f;

    // Offsets from the home spot (always 0 now that the character no longer walks or jumps); TitleCamera and the shots read them.
    public float XOff { get; private set; }
    public float YOff { get; private set; }

    Transform body;            // the character; the Title object itself (backdrop, UI) stays put
    Transform model;
    Animation anim;
    Renderer gun;
    bool busy;                 // an action is running: no look-around
    bool faceRight;            // turn target (default: facing the menu, left)
    float faceT, lookYaw, lookVel, lookTarget, nextLook;
    enum Act { Shoot, Reload, Inspect, SelfHit }
    Act? last;
    Transform flashRoot; Light flashLight; Material flashCoreMat, flashHaloMat;
    Coroutine flashCo;

    void Awake()
    {
        Instance = this;
        body = new GameObject("Character").transform;
        body.SetParent(transform, false);
        var vis = Build.Spawn("Player", body); // Resources prefab: instantiated copy, the asset is never modified
        model = Build.Child(vis, "Model");
        anim = model.GetComponentInChildren<Animation>();
        gun = System.Array.Find(model.GetComponentsInChildren<Renderer>(true), r => r.name == "Gun");
        if (gun == null) throw new MissingReferenceException("[OrbitBreaker] 프리팹 'Player'에 Gun 렌더러가 없습니다.");
        foreach (var clip in new[] { "Idle", "Shoot" })
            if (anim == null || anim[clip] == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 'Player'에 {clip} 클립이 있는 Animation이 없습니다.");
        anim["Idle"].wrapMode = WrapMode.Loop;
        anim["Shoot"].wrapMode = WrapMode.ClampForever;
        AddExtraClips();
        BuildMuzzleFlash();
    }

    // The title-only clips are copied onto this instance's Animation (the Player prefab and its FBX stay untouched).
    // The bone paths are the same as the game's own clips, so they drive the very same skeleton.
    void AddExtraClips()
    {
        if (ExtraClips == null) return;
        foreach (var src in ExtraClips)
        {
            if (src == null) continue;
            string n = src.name.Contains("|") ? src.name.Substring(src.name.LastIndexOf('|') + 1) : src.name;
            if (anim[n] != null) continue;
            var c = Instantiate(src);
            c.name = n; c.legacy = true; c.wrapMode = WrapMode.ClampForever;
            anim.AddClip(c, n);
            anim[n].speed = ExtraClipSpeed;
        }
    }

    bool Has(string clip) => anim[clip] != null;

    bool Available(Act a)
    {
        switch (a)
        {
            case Act.Reload: return Has("Reload");
            case Act.Inspect: return Has("Inspect");
            case Act.SelfHit: return Has("SelfHit_Reaction") && Has("SelfHit_Pain") && Has("SelfHit_LookAround");
            default: return true;
        }
    }

    void Start()
    {
        anim.Play("Idle");
        Apply();
        nextLook = Time.time + 2f;
        StartCoroutine(Director());
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (flashCoreMat != null) Destroy(flashCoreMat);
        if (flashHaloMat != null) Destroy(flashHaloMat);
    }

    // ---------- every frame: look-around, turning, placement ----------

    void Update()
    {
        if (!busy && Time.time >= nextLook)
        {
            lookTarget = Random.value < 0.3f ? 0f : Random.Range(0.4f, 1f) * LookYaw * (Random.value < 0.5f ? -1f : 1f);
            nextLook = Time.time + Random.Range(3f, 6.5f);
        }
        lookYaw = Mathf.SmoothDampAngle(lookYaw, busy ? 0f : lookTarget, ref lookVel, 0.9f);
        faceT = Mathf.MoveTowards(faceT, faceRight ? 1f : 0f, Time.deltaTime / TurnTime);
        Apply();
    }

    void Apply()
    {
        float theta = XOff / CylMath.PlayRadius;
        // default faces left (-1); turning right goes through the front (towards the camera)
        var rot = CylMath.Facing(theta, -1) * Quaternion.Euler(0f, -180f * Mathf.SmoothStep(0f, 1f, faceT) + lookYaw, 0f);
        body.SetPositionAndRotation(CylMath.CylToWorld(theta, YOff), rot);
    }

    // ---------- director: Idle, then an action every few seconds ----------

    IEnumerator Director()
    {
        yield return new WaitForSeconds(FirstActionDelay);
        while (true)
        {
            var act = Pick();
            last = act;
            busy = true;
            switch (act)
            {
                case Act.Reload: yield return ClipAct("Reload"); break;
                case Act.Inspect: yield return ClipAct("Inspect"); break;
                case Act.SelfHit: yield return SelfHitSequence(); break;
                default: yield return ShootShots(); break;
            }
            Fade("Idle", 0.25f);
            SetFace(false);
            yield return WaitTurn();
            busy = false;
            nextLook = Time.time + Random.Range(1.5f, 3f);
            yield return new WaitForSeconds(Random.Range(MinGap, MaxGap));
        }
    }

    Act Pick()
    {
        // Shoot, Reload and Inspect are the weapon-handling moves, so they are a little more likely; the previous action is
        // never repeated, and a move whose clips are missing is simply left out.
        var pool = new System.Collections.Generic.List<Act>();
        foreach (Act a in System.Enum.GetValues(typeof(Act)))
        {
            if (last.HasValue && a == last.Value) continue;
            if (!Available(a)) continue;
            pool.Add(a);
            if (a == Act.Shoot || a == Act.Reload || a == Act.Inspect) pool.Add(a);
        }
        if (pool.Count == 0) return Act.Shoot; // only Shoot exists (the extra clips are missing): repeat it
        return pool[Random.Range(0, pool.Count)];
    }

    // ---------- actions ----------

    IEnumerator ShootShots()
    {
        SetFace(true); // aim away from the menu, towards the right edge
        yield return WaitTurn();
        yield return new WaitForSeconds(0.15f);
        int shots = Random.value < DoubleShotChance ? 2 : 1;
        for (int i = 0; i < shots; i++)
        {
            Fade("Shoot", 0.06f, true);
            float len = anim["Shoot"].length;
            yield return new WaitForSeconds(len * FireAtClipFraction);
            FireShot();
            yield return new WaitForSeconds(Mathf.Max(0.35f, len * (1f - FireAtClipFraction)) + (i < shots - 1 ? 0.2f : 0f));
        }
        yield return new WaitForSeconds(0.45f); // hold the aim for a beat
    }

    // One full pass of a title-only clip. Its first and last pose are the Idle pose, and it ends 0.25 s early so the
    // Director's fade back to Idle overlaps the end (no freezing on the last frame).
    IEnumerator ClipAct(string clip)
    {
        SetFace(false); // these are done facing the menu side, with the camera on the character's good side
        yield return WaitTurn();
        yield return PlayClip(clip, 0.25f);
    }

    IEnumerator PlayClip(string clip, float fadeIn)
    {
        Fade(clip, fadeIn, true);
        yield return new WaitForSeconds(Mathf.Max(0.1f, anim[clip].length / Mathf.Max(0.1f, anim[clip].speed) - 0.25f));
    }

    // The cylinder is round, so a shot fired straight ahead comes back round to the shooter's back:
    // shoot, watch the shot disappear round the tower, get hit from behind, rub the head, look round, back to stance.
    // Pure presentation: the shot is a TitleShot (no collision), the "hit" is just a timer plus a flash.
    IEnumerator SelfHitSequence()
    {
        SetFace(false);
        yield return WaitTurn();
        yield return new WaitForSeconds(0.15f);
        Fade("Shoot", 0.06f, true);
        float len = anim["Shoot"].length;
        yield return new WaitForSeconds(len * FireAtClipFraction);
        float flight = FireLoopShot();
        float firedAt = Time.time;
        yield return new WaitForSeconds(Mathf.Max(0.35f, len * (1f - FireAtClipFraction)));
        Fade("Idle", 0.3f); // gun comes down a little; the character watches the shot go
        yield return new WaitForSeconds(Mathf.Max(0f, flight - (Time.time - firedAt)));
        ImpactFlash();
        yield return PlayClip("SelfHit_Reaction", 0.06f);
        yield return PlayClip("SelfHit_Pain", 0.2f);
        yield return PlayClip("SelfHit_LookAround", 0.25f);
    }

    // ---------- helpers ----------

    void Fade(string clip, float time, bool restart = false)
    {
        if (restart) anim[clip].time = 0f; // one-shots: always from the first frame (they clamp on the last one)
        anim.CrossFade(clip, time);
    }

    void SetFace(bool right) => faceRight = right;

    IEnumerator WaitTurn()
    {
        float target = faceRight ? 1f : 0f;
        while (!Mathf.Approximately(faceT, target)) yield return null;
    }

    // Gun tip in world space (same idea as PlayerController.MuzzleWorld): the far end of the gun's bounds along the facing direction.
    Vector3 MuzzleWorld()
    {
        var b = gun.bounds;
        Vector3 f = body.forward; f.y = 0f; f.Normalize();
        return b.center + f * (Mathf.Abs(f.x) * b.extents.x + Mathf.Abs(f.z) * b.extents.z);
    }

    void FireShot()
    {
        float theta = XOff / CylMath.PlayRadius;
        int dir = faceRight ? 1 : -1;
        TitleShot.Fire(theta, YOff, dir, MuzzleWorld());
        if (flashCo != null) StopCoroutine(flashCo);
        flashCo = StartCoroutine(MuzzleFlash());
    }

    // A shot that goes all the way round the tower and ends 0.3 units behind the shooter's back. Returns its flight time.
    float FireLoopShot()
    {
        float theta = XOff / CylMath.PlayRadius;
        int dir = faceRight ? 1 : -1;
        float range = 2f * Mathf.PI * CylMath.PlayRadius - 0.52f; // 0.22 start offset + 0.3 short of the back
        TitleShot.Fire(theta, YOff, dir, MuzzleWorld(), LoopShotSpeed, range, 0.1f, 0.96f, LoopShotTail, LoopShotTailSpeed);
        if (flashCo != null) StopCoroutine(flashCo);
        flashCo = StartCoroutine(MuzzleFlash());
        return TitleShot.FlightTime(range, LoopShotSpeed, LoopShotTail, LoopShotTailSpeed);
    }

    // The hit: a flash on the shooter's back at the height the shot flew (feet + ShotHeight, the lower back), same flash
    // object as the muzzle. The Pain motion puts the hand on that very spot.
    void ImpactFlash()
    {
        if (flashCo != null) StopCoroutine(flashCo);
        flashCo = StartCoroutine(FlashAt(() =>
        {
            Vector3 f = body.forward; f.y = 0f; f.Normalize();
            return body.position + Vector3.up * GameConstants.ShotHeight - f * 0.17f;
        }, 0.22f, 0.7f));
    }

    // Muzzle flash: a small bright core + soft halo and a short point light, both following the gun tip for ~0.15 s.
    void BuildMuzzleFlash()
    {
        flashRoot = new GameObject("MuzzleFlash").transform;
        flashRoot.SetParent(transform, false);
        flashCoreMat = Build.UnlitTransparent(GameConstants.Hex(0xfef08a));
        flashHaloMat = Build.UnlitTransparent(GameConstants.Hex(0x38bdf8, 0.5f));
        Build.Prim(PrimitiveType.Sphere, flashRoot, Vector3.zero, Vector3.one * 0.22f, flashCoreMat, "Core");
        Build.Prim(PrimitiveType.Sphere, flashRoot, Vector3.zero, Vector3.one * 0.55f, flashHaloMat, "Halo");
        var lg = new GameObject("Light");
        lg.transform.SetParent(flashRoot, false);
        flashLight = lg.AddComponent<Light>();
        flashLight.type = LightType.Point;
        flashLight.color = GameConstants.Hex(0xfde68a);
        flashLight.range = 3.2f;
        flashLight.intensity = 0f;
        flashRoot.gameObject.SetActive(false);
    }

    IEnumerator MuzzleFlash() => FlashAt(MuzzleWorld, 0.16f, 1f);

    IEnumerator FlashAt(System.Func<Vector3> where, float dur, float size)
    {
        flashRoot.gameObject.SetActive(true);
        for (float t = 0f; t < dur; t += Time.deltaTime)
        {
            float k = t / dur, fade = 1f - k;
            flashRoot.position = where();
            flashRoot.localScale = Vector3.one * (size * Mathf.Lerp(0.6f, 1.5f, Mathf.Sqrt(k))); // pops open, then thins out
            var c = flashCoreMat.color; c.a = fade; flashCoreMat.color = c;
            var h = flashHaloMat.color; h.a = 0.5f * fade; flashHaloMat.color = h;
            flashLight.intensity = 4.5f * fade * fade;
            yield return null;
        }
        flashLight.intensity = 0f;
        flashRoot.gameObject.SetActive(false);
        flashCo = null;
    }
}
