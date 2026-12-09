using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// King spider: the 1-5 boss (LevelEnemyType.KingSpider, Prefabs/KingSpider = AI Spider model, 1.365x like KingHitScale). Uses the boss HP bar
// and ends the boss stage when it dies.
// It lives on one of two levels: the FLOOR (tier 0, upright) or the CEILING (upside down under tier KingCeilTier, at the hang
// height KingHang gives for that tier; it keeps that height across gaps in that tier, so gaps don't matter). No ceiling piece
// at that tier in the stage: floor only. Changing level = climb / drop at the spiders' shared speed (SpiderClimbTime per tier).
// On its level it always walks toward the player (KingSpeed), never backs off. On the floor, unbreakable tier-1 platforms in
// its way are hopped onto and run over (KingObstacleHopTime up / down); yellow ones it simply passes through (boss-pass rule
// breaks them). On the ceiling it mirrors that: an unbreakable platform of the tier below (KingCeilTier - 1) in its way is hopped
// down to, still upside down; it runs along that platform's underside and hops back up at its end (kingHop < 0 = that dip).
// Between attacks a shot coming at its face sends it up to the ceiling (dodge); it stays there afterwards.
// Every KingAttackInterval it attacks, alternating; each attack first moves it to the ceiling if the player stands at tier
// KingHangLapMinTier or higher (and a ceiling exists), else to the floor:
// - lap charge: crouches KingLapTell (Pounce clip, red sparks), then one full lap at KingLapSpeed toward the player on its level,
//   ending where it started (KingLapDamage on contact). A red ring warns from the start: on the floor, or on the top surface of
//   the ceiling tier (KingLapWarn*), fading in over KingLapWarnFadeIn and pulsing, until the lap ends.
// - big shots: KingBigShotCount large slow bolts at the player (Stab clip each), KingBigShotGap apart, at tier KingBigShotTier's
//   shot height from the floor or tier KingCeilShotTier's from the ceiling.
// - shot swarm: KingShotsChargeCount or more player shots at its body's height (its level) start the lap at once (no tell) and
//   smash those shots. During any lap it can't be hurt: a shot that meets it shatters.
// It never dodges during an attack. Touching it hurts. Clips: Walk while moving (faster on the lap), Idle standing / climbing,
// Pounce for the lap crouch, Stab per big shot.
public partial class StageController
{
    Enemy king;
    int kingMaxHp;
    GameObject kingWarn; Material kingWarnMat; float kingWarnT, kingWarnKey; // red ring while a lap charge is coming / running (slanted on the ceiling)
    GameObject kingFx; string kingFxName; // looping OrbitFX on the king: purple tell (lap tell, big-shot wind-ups) / red lap charge

    void SpawnKingSpider(Platform p, float theta, int dir)
    {
        var g = GameTuning.I;
        var ground = World.Instance.Platforms[0];
        var e = new Enemy
        {
            spider = true, kingSpider = true, theta = theta, y = 0f, baseY = 0f, plat = ground, dir = dir, hp = g.KingHp,
            speed = CylMath.Rad(g.KingSpeed), hitScale = g.KingHitScale, cooldown = g.KingFirstAttackDelay,
        };
        e.ceil = KingCeiling(World.Instance);
        BuildSpiderMesh(e, "KingSpider");
        foreach (var clip in new[] { "Stab", "Pounce" })
            if (e.anim[clip] == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 'KingSpider'에 {clip} 클립이 없습니다.");
        e.anim["Stab"].wrapMode = WrapMode.Once;
        e.anim["Pounce"].wrapMode = WrapMode.ClampForever;
        enemies.Add(e);
        king = e;
        kingMaxHp = e.hp;
        BuildKingSlantCeiling(World.Instance);
        e.ceil = KingCeiling(World.Instance);
    }

    // King stage ceiling: one slab all the way round at tier KingCeilTier, sloping 45 degrees up and outward from the tower
    // (a '/' seen from the side). The level's own pieces at that tier are replaced by it. Gameplay keeps the flat model: a
    // full-ring entry in World.Ceilings whose underside at the walk radius is where the old pieces' was (the player jumps
    // through ceilings; spiders and the king cling to it anywhere), and only the look slopes.
    void BuildKingSlantCeiling(World world)
    {
        var g = GameTuning.I;
        float cy = g.KingCeilTier * GameConstants.TierSpacing;
        for (int i = world.Ceilings.Count - 1; i >= 0; i--)
        {
            if (Mathf.Abs(world.Ceilings[i].y - cy) > 0.1f) continue;
            if (world.Ceilings[i].mesh != null) Destroy(world.Ceilings[i].mesh);
            world.Ceilings.RemoveAt(i);
        }
        var ring = World.MakePlatform(g.KingCeilTier, 0, CylMath.Cells);
        ring.thickness = g.CeilingThickness;
        world.Ceilings.Add(ring);
        var slab = Build.Lit(GameConstants.Hex(0x0b1020), 0.6f);
        ring.mesh = Build.MeshObject("KingSlantCeiling", stageRoot, SlantSlab(ring.y - ring.thickness, ring.thickness), slab);
        var strip = Build.Unlit(GameConstants.Hex(0xf97316));
        ring.mesh.GetComponent<MeshRenderer>().sharedMaterials = new[] { slab, strip };
        // The player jumps up through the slab and must stay in front of it. After every opaque object the slab is drawn
        // as usual (2501), then depth-only passes on its mesh (Shaders/SlabMask): mark the pixels where the slab is the
        // visible surface (stencil), push the depth there back to the far plane, draw the player (its depth test no longer
        // sees the slab), then write the slab's depth again so later transparents stay behind it. Enemies, the king and
        // shots are drawn as before.
        slab.renderQueue = strip.renderQueue = 2501;
        SlabMaskPass(ring.mesh, 2502, CompareFunction.LessEqual, CompareFunction.Always, StencilOp.Replace, false); // mark
        SlabMaskPass(ring.mesh, 2503, CompareFunction.Always, CompareFunction.Equal, StencilOp.Zero, true);        // clear depth
        if (PlayerController.Instance != null)
            foreach (var r in PlayerController.Instance.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.materials) m.renderQueue = 2504;
        SlabMaskPass(ring.mesh, 2505, CompareFunction.LessEqual, CompareFunction.Always, StencilOp.Keep, false);   // restore depth
    }

    // A colourless copy of the slab (both submeshes) drawing one SlabMask pass at `queue`.
    static void SlabMaskPass(GameObject slab, int queue, CompareFunction zTest, CompareFunction stencil, StencilOp op, bool far)
    {
        var m = new Material(Resources.Load<Material>("OrbitMaterials/SlabMask")) { renderQueue = queue };
        m.SetFloat("_ZTest", (float)zTest); m.SetFloat("_StencilComp", (float)stencil); m.SetFloat("_StencilOp", (float)op); m.SetFloat("_Far", far ? 1f : 0f);
        var go = Build.MeshObject("SlabMask" + queue, slab.transform, slab.GetComponent<MeshFilter>().sharedMesh, m);
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterials = new[] { m, m };
        r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
    }

    // Underside height of the slanted ceiling at horizontal radius r (45 degrees: up 1 per 1 outward), through `under` at the walk radius.
    static float SlantUnder(float under, float r) => under + (r - CylMath.PlayRadius);

    // The slab: same footprint as a platform (CylRadius-0.05 .. +1.35), `thick` deep measured square to the slope (top =
    // underside + thick * sqrt 2 straight up). Submesh 0: the slab; 1: an orange strip along the underside's outer edge.
    static Mesh SlantSlab(float under, float thick, System.Func<float, bool> keep = null)
    {
        float rI = CylMath.CylRadius - 0.05f, rO = CylMath.CylRadius + 1.35f, up = thick * 1.41421f;
        int segs = CylMath.Cells * 4;
        var v = new System.Collections.Generic.List<Vector3>(); var n = new System.Collections.Generic.List<Vector3>();
        var t0 = new System.Collections.Generic.List<int>(); var t1 = new System.Collections.Generic.List<int>();
        Vector3 P(float a, float r, float y) => CylMath.Outward(a) * r + Vector3.up * y;
        // a0 side (a, d) and a1 side (b, c); nk(angle) gives the face normal there; winding picked to face the normal.
        void Quad(System.Collections.Generic.List<int> tri, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 n0, Vector3 n1)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c); v.Add(d); n.Add(n0); n.Add(n1); n.Add(n1); n.Add(n0);
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), n0 + n1) < 0f) tri.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            else tri.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
        for (int s = 0; s < segs; s++)
        {
            float a0 = Mathf.PI * 2f * s / segs, a1 = Mathf.PI * 2f * (s + 1) / segs;
            if (keep != null && !keep((a0 + a1) * 0.5f)) continue; // a split lap warning: only where it runs on the ceiling
            Vector3 o0 = CylMath.Outward(a0), o1 = CylMath.Outward(a1);
            float uI = SlantUnder(under, rI), uO = SlantUnder(under, rO);
            Vector3 dn0 = (o0 - Vector3.up).normalized, dn1 = (o1 - Vector3.up).normalized; // underside faces down and out
            Quad(t0, P(a0, rI, uI), P(a1, rI, uI), P(a1, rO, uO), P(a0, rO, uO), dn0, dn1);
            Quad(t0, P(a0, rI, uI + up), P(a1, rI, uI + up), P(a1, rO, uO + up), P(a0, rO, uO + up), -dn0, -dn1);
            Quad(t0, P(a0, rI, uI), P(a1, rI, uI), P(a1, rI, uI + up), P(a0, rI, uI + up), -o0, -o1);
            Quad(t0, P(a0, rO, uO), P(a1, rO, uO), P(a1, rO, uO + up), P(a0, rO, uO + up), o0, o1);
            float rS = rO - 0.12f, lift = -0.02f; // orange strip just under the underside near the outer edge
            Quad(t1, P(a0, rS, SlantUnder(under, rS) + lift), P(a1, rS, SlantUnder(under, rS) + lift), P(a1, rO, uO + lift), P(a0, rO, uO + lift), dn0, dn1);
        }
        var m = new Mesh { name = "KingSlantCeiling" };
        m.SetVertices(v); m.SetNormals(n);
        m.subMeshCount = 2; m.SetTriangles(t0, 0); m.SetTriangles(t1, 1);
        m.RecalculateBounds();
        return m;
    }

    // A piece at tier KingCeilTier (platform or ceiling, anywhere on the ring): its height and thickness set the hang height.
    static Platform KingCeiling(World world)
    {
        float y = GameTuning.I.KingCeilTier * GameConstants.TierSpacing;
        foreach (var p in world.Platforms) if (!p.isFullRing && !(p is MovingPlatform) && Mathf.Abs(p.y - y) < 0.1f) return p;
        foreach (var c in world.Ceilings) if (Mathf.Abs(c.y - y) < 0.1f) return c;
        return null;
    }

    // Ceiling level: how far below the ceiling hang it hangs from the underside of an unbreakable tier-(KingCeilTier - 1) platform
    // overlapping its body here (it runs along under it), else 0.
    float KingCeilObstacleDip(World world, Enemy e, PlayerController player, float halfArc)
    {
        float y = (GameTuning.I.KingCeilTier - 1) * GameConstants.TierSpacing, dip = 0f;
        bool lap = e.kingAttack >= 1 && e.kingAttack <= 3; // a ceiling lap keeps the tier chosen when it began: 0 never dips, 1 dips under every one
        if (lap && e.kingLapTier == 0) return 0f;
        foreach (var p in world.Platforms)
            if (!p.broken && !p.breakable && Mathf.Abs(p.y - y) < 0.1f && Overlaps(p, e.theta, halfArc) && (lap || !KingStays(e, p, player, halfArc)))
                dip = Mathf.Max(dip, (e.ceil.y - e.ceil.thickness) - (p.y - p.thickness));
        return dip;
    }

    // Ceiling lap over a gap in tier KingCeilTier: still upside down, its body follows a jump arc that sags up to KingGapSag
    // (less for gaps under 4 cells) below the hang height and lands on the far side's underside, at full lap speed. Returns
    // that offset (<= 0); 0 over a piece, or when no piece is found within KingGapMaxCells on either side (too wide: it keeps
    // its height as before).
    float KingGapArc(World world, Enemy e)
    {
        var g = GameTuning.I;
        float ceilY = g.KingCeilTier * GameConstants.TierSpacing;
        bool Held(float th)
        {
            foreach (var p in world.Platforms)
                if (!p.broken && !(p is MovingPlatform) && Mathf.Abs(p.y - ceilY) < 0.1f && CylMath.IsAngleInArc(th, p.thetaStart, p.thetaEnd, p.isFullRing)) return true;
            foreach (var c in world.Ceilings)
                if (Mathf.Abs(c.y - ceilY) < 0.1f && CylMath.IsAngleInArc(th, c.thetaStart, c.thetaEnd, c.isFullRing)) return true;
            return false;
        }
        if (Held(e.theta)) return 0f;
        const float step = 0.25f; // cells
        float back = -1f, ahead = -1f;
        for (float d = step; d <= g.KingGapMaxCells && (back < 0f || ahead < 0f); d += step)
        {
            if (back < 0f && Held(CylMath.WrapAngle(e.theta - e.dir * CylMath.Rad(d)))) back = d;
            if (ahead < 0f && Held(CylMath.WrapAngle(e.theta + e.dir * CylMath.Rad(d)))) ahead = d;
        }
        if (back < 0f || ahead < 0f) return 0f;
        float width = back + ahead, u = back / width;
        return -g.KingGapSag * Mathf.Min(1f, width / 4f) * 4f * u * (1f - u);
    }

    // Floor level: top of an unbreakable tier-1 platform overlapping its body here (it runs over it), else 0.
    // A floor lap (tell and run) keeps the tier chosen when it began: 0 never hops (runs under them), 1 hops onto every one.
    float KingObstacleTop(World world, Enemy e, PlayerController player, float halfArc)
    {
        bool lap = e.kingAttack >= 1 && e.kingAttack <= 3;
        if (lap && e.kingLapTier == 0) return 0f;
        foreach (var p in world.Platforms)
            if (lap && !p.broken && !p.breakable && Mathf.Abs(p.y - GameConstants.TierSpacing) < 0.1f && Overlaps(p, e.theta, halfArc)) return p.y;
        if (lap) return 0f;
        foreach (var p in world.Platforms)
            if (!p.broken && !p.breakable && Mathf.Abs(p.y - GameConstants.TierSpacing) < 0.1f && Overlaps(p, e.theta, halfArc) && !KingStays(e, p, player, halfArc)) return p.y;
        return 0f;
    }

    // No hop for obstacle p when staying at its own level (floor 0 / ceiling hang) hits the player: the player is within p's
    // span at the height its body has without the hop (e.g. on the floor under a tier-1 platform, or standing ON the tier-3
    // platform it would otherwise dip under, out of reach). It then goes straight under / over p (platforms never block it;
    // only the hop moves its body). Any state: following, lap, big shots.
    // Lap tier, fixed when the lap begins. Floor lap: the player standing on the floor = 0 (no hops); anything else (on a
    // tier-1 platform, jumping, in between) = 1 (hops onto every unbreakable tier-1 platform). Ceiling lap, the mirror image:
    // the player standing on a tier-3 platform = 0 (stays at the ceiling); anything else = 1 (dips under every unbreakable
    // tier-3 platform). An unclear case always counts as 1.
    static int KingLapTierFor(PlayerController player, bool up) =>
        player.OnGround && Mathf.Abs(player.Y - (up ? (GameTuning.I.KingCeilTier - 1) * GameConstants.TierSpacing : 0f)) < 0.1f ? 0 : 1;

    bool KingStays(Enemy e, Platform p, PlayerController player, float halfArc) =>
        Overlaps(p, player.Theta, halfArc) && Mathf.Abs(player.Y - e.lift) < GameTuning.I.EnemyContactY * e.hitScale;

    // Boss death: explode, score; an open exit appears on the ground under where it died (like the ground boss).
    void KingSpiderDied(Enemy e)
    {
        AddScore(GameTuning.I.ScoreBoss);
        ClearAllShots(); // nothing of anyone's left flying
        KingLapWarnOff();
        BossExit(e.theta);
        king = null;
    }

    void UpdateKingSpider(Enemy e, PlayerController player, World world, float dt)
    {
        var g = GameTuning.I;
        float hang = e.ceil != null ? KingHang(e) : 0f;
        float target = e.kingUp && e.ceil != null ? hang : 0f;
        int toward = CylMath.AngleDiff(player.Theta, e.theta) >= 0f ? 1 : -1;
        float halfArc = CylMath.Arc(g.EnemyContactArc * e.hitScale);
        e.state = 0;

        // Too many shots on its level: charges straight away (no crouch) and smashes them; the next attack is the big shots.
        if (e.kingAttack != 3 && Mathf.Abs(e.lift - target) <= 0.001f && KingShotsOnLevel(e, false) >= g.KingShotsChargeCount)
        {
            KingShotsOnLevel(e, true);
            e.kingLapTier = KingLapTierFor(player, e.kingUp);
            e.kingAttack = 3; e.chargeLeft = Mathf.PI * 2f; e.dir = toward; e.stored = 1;
            e.anim["Walk"].speed = g.WalkerAnimSpeed * g.KingLapAnimSpeed;
            e.anim.CrossFade("Walk", 0.05f);
            SoundFX.KingLapCharge();
        }

        // climbing to the ceiling / hanging there / dropping to the floor
        int level = Mathf.Abs(e.lift - target) > 0.001f ? (target > e.lift ? 1 : 3) : 0;
        if (level != e.kingMove)
        {
            if (level == 1) SoundFX.KingClimb(e.theta, e.y);
            else if (level == 3) SoundFX.KingDrop(e.theta, e.y);
            else if (e.kingMove == 1) SoundFX.KingCling(e.theta, e.y);
            e.kingMove = level;
        }

        if (Mathf.Abs(e.lift - target) > 0.001f) // changing level: climb (can't be hit, like a spider's dodge) or drop
        {
            float rate = Mathf.Max(hang, 0.01f) / (g.SpiderClimbTime * g.KingCeilTier);
            if (target > e.lift) e.state = 1; else e.state = 3;
            e.lift = Mathf.MoveTowards(e.lift, target, rate * dt);
            e.kingHop = Mathf.MoveTowards(e.kingHop, 0f, GameConstants.TierSpacing / g.KingObstacleHopTime * dt); // off any platform it rode
            if (!e.anim.IsPlaying("Idle")) e.anim.CrossFade("Idle", 0.1f);
        }
        else if (e.kingAttack == 1) // lap charge: on its level now
        {
            e.kingAttack = 2; e.stateTimer = g.KingLapTell; e.dir = toward;
            KingPlay(e, "Pounce", true);
            SoundFX.KingLapTell(e.theta, e.y);
        }
        else if (e.kingAttack == 2) // lap tell: crouched, red sparks
        {
            if ((e.stateTimer -= dt) <= 0f)
            {
                e.kingAttack = 3; e.chargeLeft = Mathf.PI * 2f; e.dir = toward;
                e.anim["Walk"].speed = g.WalkerAnimSpeed * g.KingLapAnimSpeed;
                e.anim.CrossFade("Walk", 0.05f);
                SoundFX.KingLapCharge();
            }
        }
        else if (e.kingAttack == 3) // lap: one full lap on its level, ends where it started (a wall stops it early)
        {
            float step = Mathf.Min(CylMath.Rad(g.KingLapSpeed) * dt, e.chargeLeft);
            float next = CylMath.WrapAngle(e.theta + e.dir * step);
            if (world.WallBlocks(next, e.y, 2f)) KingEndAttack(e);
            else { e.theta = next; if ((e.chargeLeft -= step) <= 0f) KingEndAttack(e); }
        }
        else if (e.kingAttack == 5) // big shots: on its level now
        {
            e.kingAttack = 4; e.shotsLeft = g.KingBigShotCount; e.stateTimer = g.KingBigShotTell;
            e.anim.CrossFade("Idle", 0.1f);
        }
        else if (e.kingAttack == 4) // big shots, KingBigShotGap apart, each aimed at the player
        {
            e.dir = toward;
            if ((e.stateTimer -= dt) <= 0f)
            {
                e.anim.Stop("Stab"); e.anim.CrossFade("Stab", 0.05f);
                var t = Build.Spawn("EnemyBolt", entityRoot);
                t.localScale *= g.KingBigShotScale;
                // from the level it is on: riding a tier-1 platform (kingHop > 0) or hanging under a tier-3 one (< 0) shifts it a tier
                int tier = (e.lift > 0f ? g.KingCeilShotTier : g.KingBigShotTier) + Mathf.RoundToInt(e.kingHop / GameConstants.TierSpacing);
                float sth = CylMath.WrapAngle(e.theta + e.dir * CylMath.Rad(1f)), sy = tier * GameConstants.TierSpacing + GameConstants.ShotHeight;
                AddShot(new Shot
                {
                    theta = sth, y = sy, fly = SoundFX.KingBigShot(g.KingBigShotCount - e.shotsLeft, sth, sy), // shot n: start n, loop n
                    dir = e.dir, speed = CylMath.Rad(g.KingBigShotSpeed), life = g.KingBigShotRangeCells / g.KingBigShotSpeed, t = t,
                    size = g.KingBigShotScale, damage = g.KingBigShotDamage,
                });
                if (--e.shotsLeft <= 0) KingEndAttack(e);
                else e.stateTimer = g.KingBigShotGap;
            }
        }
        else // free: follow the player on its level, dodge up at a shot to the face, count down to the next attack
        {
            e.dir = toward;
            if (!e.kingUp && e.ceil != null)
            {
                ShotArrivals(e, e.y, out float minus, out float plus);
                if ((e.dir > 0 ? plus : minus) <= g.SpiderSenseTime) { e.kingUp = true; e.kingSwitchT = g.KingLevelSwitchCooldown; } // dodge: stays up afterwards (no switching straight back down)
            }
            // Level switch (only while following): the player is right below / above it (within KingLevelSwitchArc) at the other
            // level's contact height and out of reach at its own: drop to the floor / climb to the ceiling onto it, with the usual
            // climb. At most once per KingLevelSwitchCooldown.
            if (e.ceil != null && (e.kingSwitchT -= dt) <= 0f) // (right after a dodge the cooldown is set, so it stays up)
            {
                // Down: the player is on the floor. Up: the player is above tier-1 reach (tier 2+): the ceiling gets it, hanging
                // or lowered toward the player (below). Tier 1 stays with the floor (hop onto the platform).
                float band = g.EnemyContactY * e.hitScale;
                bool want = e.kingUp ? player.Y < band : player.Y >= GameConstants.TierSpacing + band;
                if (want && Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(g.KingLevelSwitchArc * e.hitScale))
                { e.kingUp = !e.kingUp; e.kingSwitchT = g.KingLevelSwitchCooldown; }
            }
            bool move = Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) > CylMath.Rad(0.3f);
            if (move)
            {
                float next = CylMath.WrapAngle(e.theta + e.dir * e.speed * dt);
                if (!world.WallBlocks(next, e.y, 2f)) e.theta = next;
            }
            e.anim["Walk"].speed = g.WalkerAnimSpeed;
            e.anim.CrossFade(move ? "Walk" : "Idle", 0.15f);
            if ((e.cooldown -= dt) <= 0f)
            {
                e.stored ^= 1; // alternates lap charge / big shots
                e.kingUp = e.ceil != null && player.Y >= g.KingHangLapMinTier * GameConstants.TierSpacing - 0.1f; // where it attacks from
                e.kingAttack = e.stored == 1 ? 1 : 5;
                e.kingLapTier = KingLapTierFor(player, e.kingUp); // its level, or over / under the platforms next to it (the red warning shows which)
            }
        }

        // Floor: ride over unbreakable tier-1 platforms (hop on, run along, drop off). Ceiling: the mirror image under the tier below.
        if (e.state == 0)
        {
            float hopTo = e.lift <= 0f ? KingObstacleTop(world, e, player, halfArc) : e.ceil != null ? -KingCeilObstacleDip(world, e, player, halfArc) : 0f;
            // Following, on the ceiling, the player right below it between tier-1 reach and its hang reach (tier 2): it lowers
            // itself (still upside down) to the player's height (same speed as the obstacle hop), and goes back up when they part.
            float cband = g.EnemyContactY * e.hitScale;
            if (e.lift > 0f && e.kingAttack == 0 && player.Y >= GameConstants.TierSpacing + cband && player.Y < e.lift - cband
                && Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(g.KingLevelSwitchArc * e.hitScale))
                hopTo = Mathf.Min(hopTo, player.Y - e.lift);
            e.kingHop = Mathf.MoveTowards(e.kingHop, hopTo, GameConstants.TierSpacing / g.KingObstacleHopTime * dt);
            if (e.kingAttack == 3 && e.lift > 0f && e.ceil != null) e.kingHop = Mathf.Min(e.kingHop, KingGapArc(world, e)); // lap: leap across gaps
        }

        if (e.kingAttack >= 1 && e.kingAttack <= 3) KingLapWarn(dt, e.kingUp ? e.ceil : null, e.kingLapTier); // the red warning along the path it runs: slanted ceiling / floor, split onto the platforms it takes
        e.y = e.kingHop + e.lift; // hit box (and contact) follows the body, lowered too while it hangs under a tier-3 platform
        float k = hang > 0f ? e.lift / hang : 0f, ceilingFeet = e.ceil != null ? e.ceil.y - e.ceil.thickness : 0f;
        float feet = Mathf.Lerp(Mathf.Max(e.kingHop, 0f), ceilingFeet + Mathf.Min(e.kingHop, 0f), k); // floor hop up / ceiling hop down
        // Turning over onto the slanted ceiling: its up axis swings from straight up to the underside's normal (down and out, 45 degrees).
        Vector3 upAxis = Vector3.Slerp(Vector3.up, (CylMath.Outward(e.theta) - Vector3.up).normalized, k);
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, feet), Quaternion.LookRotation(CylMath.Tangent(e.theta) * e.dir, upAxis));
        bool touching = Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < halfArc && Mathf.Abs(player.Y - e.y) < g.EnemyContactY * e.hitScale;
        if (touching)
        {
            bool open = player.Invuln <= 0f;
            player.Damage("Collided with the King Spider.", e.kingAttack == 3 ? g.KingLapDamage : g.EnemyDamage);
            if (open && player.Invuln > 0f) BossKnock(player, e.theta, e.dir); // the hit landed
        }
    }


    // Hanging lift for the king (feet on the floor = 0): its (big) hit box ends just under the ceiling's underside, but never
    // low enough for a shot along the floor (ShotHeight) to reach it.
    static float KingHang(Enemy e)
    {
        var g = GameTuning.I;
        float under = e.ceil.y - e.baseY - e.ceil.thickness - (g.EnemyHitCenterY + g.EnemyHitHalfY) * e.hitScale;
        float clearOwnTier = GameConstants.ShotHeight + g.ProjRadius - (g.EnemyHitCenterY - g.EnemyHitHalfY) * e.hitScale + 0.1f;
        return Mathf.Max(under, clearOwnTier);
    }

    static void KingPlay(Enemy e, string clip, bool restart)
    {
        if (restart) e.anim[clip].time = 0f;
        e.anim.CrossFade(clip, 0.05f);
    }

    // ceil: null = floor lap (flat ring just above the floor); else the slanted ceiling slab, covered on every face
    // (top, underside, inner and outer edges) by a copy of its mesh puffed out along the face normals.
    void KingLapWarn(float dt, Platform ceil, int tier)
    {
        var g = GameTuning.I;
        bool slant = ceil != null, split = tier == 1;
        float rideY = (slant ? GameTuning.I.KingCeilTier - 1 : 1) * GameConstants.TierSpacing;
        float key = (slant ? -1f : 1f) * (split ? 2f + KingLapSplitKey(rideY) : 1f); // split: rebuilt when the platforms it takes change
        if (kingWarn != null && key != kingWarnKey) { Destroy(kingWarn); kingWarn = null; }
        if (kingWarn == null)
        {
            if (kingWarnMat == null) { kingWarnMat = Build.UnlitTransparent(GameConstants.Hex(0xef4444, 0f)); kingWarnT = 0f; } // a new warning (not a ceiling/floor swap) fades in again
            var mesh = slant ? KingCeilWarnMesh(ceil, split ? KingLapRiders(rideY) : null) : split ? KingLapSplitMesh(g.KingLapWarnHeight) : Build.Annulus(CylMath.CylRadius, CylMath.CylRadius + 1.3f, 96);
            kingWarn = Build.MeshObject("KingLapWarn", entityRoot, mesh, kingWarnMat);
            kingWarnKey = key;
        }
        kingWarn.transform.position = new Vector3(0f, slant || split ? 0f : g.KingLapWarnHeight, 0f); // whole floor ring: just above the floor (others: heights baked in the mesh)
        kingWarnT += dt;
        float pulse = 0.75f + 0.25f * Mathf.Sin(kingWarnT * Mathf.PI * 2f * g.KingLapWarnPulse);
        var c = kingWarnMat.color; c.a = g.KingLapWarnAlpha * Mathf.Clamp01(kingWarnT / g.KingLapWarnFadeIn) * pulse;
        kingWarnMat.color = c;
    }

    // A boss body / charge hit (king spider, ground boss): knocked away from the boss and down through the platform underfoot.
    static void BossKnock(PlayerController player, float bossTheta, int bossDir)
    {
        float away = CylMath.AngleDiff(player.Theta, bossTheta);
        player.Push(Mathf.Abs(away) > 0.001f ? (away > 0f ? 1 : -1) : bossDir, GameTuning.I.BossKnockCells, GameTuning.I.BossKnockTime);
        player.DropThrough();
    }

    // The unbreakable platforms at height y a tier-1 lap takes: tier 1 for a floor lap (it runs over them, KingObstacleTop),
    // tier 3 for a ceiling lap (it hangs under them, KingCeilObstacleDip).
    static List<Platform> KingLapRiders(float y)
    {
        var rides = new List<Platform>();
        foreach (var p in World.Instance.Platforms) if (!p.broken && !p.breakable && Mathf.Abs(p.y - y) < 0.1f) rides.Add(p);
        return rides;
    }

    static float KingLapSplitKey(float y)
    {
        float k = 1f;
        foreach (var p in KingLapRiders(y)) k += 3f + p.thetaStart * 7f + p.thetaEnd * 13f + (p.isFullRing ? 50f : 0f);
        return k;
    }

    static bool UnderAny(List<Platform> rides, float theta)
    {
        foreach (var p in rides) if (CylMath.IsAngleInArc(theta, p.thetaStart, p.thetaEnd, p.isFullRing)) return true;
        return false;
    }

    // The ring split at the riders' ends: each piece [a, b] and whether it is over a rider.
    static List<(float a, float b, bool on)> KingLapPieces(List<Platform> rides)
    {
        var cuts = new List<float> { 0f, Mathf.PI * 2f };
        foreach (var p in rides) if (!p.isFullRing) { cuts.Add(Mathf.Repeat(p.thetaStart, Mathf.PI * 2f)); cuts.Add(Mathf.Repeat(p.thetaEnd, Mathf.PI * 2f)); }
        cuts.Sort();
        var pieces = new List<(float a, float b, bool on)>();
        for (int i = 0; i + 1 < cuts.Count; i++)
            if (cuts[i + 1] - cuts[i] > 1e-4f) pieces.Add((cuts[i], cuts[i + 1], UnderAny(rides, (cuts[i] + cuts[i + 1]) * 0.5f)));
        return pieces;
    }

    // A strip of quads from angle a to b between the edges p0(theta) and p1(theta), wound to face n(theta).
    static void WarnStrip(List<Vector3> v, List<int> tris, float a, float b, System.Func<float, Vector3> p0, System.Func<float, Vector3> p1, System.Func<float, Vector3> n)
    {
        int segs = Mathf.Max(1, Mathf.CeilToInt((b - a) / (Mathf.PI * 2f / 96f)));
        for (int k = 0; k < segs; k++)
        {
            float t0 = Mathf.Lerp(a, b, k / (float)segs), t1 = Mathf.Lerp(a, b, (k + 1) / (float)segs);
            Vector3 A = p0(t0), B = p1(t0), C = p1(t1), D = p0(t1);
            int i = v.Count;
            v.Add(A); v.Add(B); v.Add(C); v.Add(D);
            if (Vector3.Dot(Vector3.Cross(B - A, C - A), n((t0 + t1) * 0.5f)) < 0f) tris.AddRange(new[] { i, i + 2, i + 1, i, i + 3, i + 2 });
            else tris.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
        }
    }

    static Mesh WarnMesh(List<Vector3> v, List<int> tris)
    {
        var m = new Mesh { indexFormat = IndexFormat.UInt32 };
        m.SetVertices(v); m.SetTriangles(tris, 0);
        m.RecalculateNormals(); m.RecalculateBounds();
        return m;
    }

    // Tier-1 floor lap: red on top of the platforms it rides, and on the floor everywhere else (where it runs on the floor).
    Mesh KingLapSplitMesh(float lift)
    {
        float r0 = CylMath.CylRadius, r1 = r0 + 1.3f;
        var v = new List<Vector3>(); var tris = new List<int>();
        foreach (var (a, b, on) in KingLapPieces(KingLapRiders(GameConstants.TierSpacing)))
        {
            float y = (on ? GameConstants.TierSpacing : 0f) + lift;
            WarnStrip(v, tris, a, b, t => CylMath.CylToWorld(t, y, r0), t => CylMath.CylToWorld(t, y, r1), t => Vector3.up);
        }
        return WarnMesh(v, tris);
    }

    // Ceiling lap: the whole slanted slab (rides == null), or split (tier 1): the slab only where it hangs from the ceiling,
    // and the underside and outer face of each tier-3 platform it dips under (where it runs instead).
    static Mesh KingCeilWarnMesh(Platform ceil, List<Platform> rides)
    {
        var slab = SlantSlab(ceil.y - ceil.thickness, ceil.thickness, rides == null ? null : t => !UnderAny(rides, t));
        var vs = slab.vertices; var ns = slab.normals;
        var v = new List<Vector3>(); var tris = new List<int>();
        for (int i = 0; i < vs.Length; i++) v.Add(vs[i] + ns[i] * 0.03f); // just off the slab: no z-fighting
        tris.AddRange(slab.GetTriangles(0)); // one material = submesh 0 only (no orange strip)
        Object.Destroy(slab);
        if (rides != null)
        {
            float rI = CylMath.CylRadius - 0.05f, rO = CylMath.CylRadius + 1.35f;
            foreach (var p in rides)
                foreach (var (a, b, on) in KingLapPieces(new List<Platform> { p }))
                {
                    if (!on) continue;
                    float under = p.y - p.thickness - 0.03f, top = p.y;
                    WarnStrip(v, tris, a, b, t => CylMath.CylToWorld(t, under, rI), t => CylMath.CylToWorld(t, under, rO), t => Vector3.down);
                    WarnStrip(v, tris, a, b, t => CylMath.CylToWorld(t, under, rO + 0.03f), t => CylMath.CylToWorld(t, top, rO + 0.03f), t => CylMath.Outward(t));
                }
        }
        return WarnMesh(v, tris);
    }

    void KingLapWarnOff()
    {
        if (kingWarn != null) { Destroy(kingWarn); Destroy(kingWarnMat); kingWarn = null; }
        KingFx(null, null);
    }

    // Called after the king's update each frame: picks the looping fx for its attack state and keeps it on the body
    // (not parented: the model is scaled and flips upside down while hanging).
    void KingFxUpdate(Enemy e)
    {
        bool tell = e.kingAttack == 2 || e.kingAttack == 4, lap = e.kingAttack == 3;
        KingFx(e, tell ? OrbitFXKit.OrbitFX.KingTell : lap ? OrbitFXKit.OrbitFX.KingCharge : null);
        if (kingFx == null) return;
        float cy = GameTuning.I.EnemyHitCenterY * e.hitScale, fwd = tell ? 0.6f * e.hitScale : 0f; // tell: in front of the mouth
        kingFx.transform.SetPositionAndRotation(e.t.position + e.t.rotation * new Vector3(0f, cy, fwd), e.t.rotation);
    }

    // Swaps the looping fx; the old one stops emitting and fades out on its own.
    void KingFx(Enemy e, string name)
    {
        if (name == kingFxName && (kingFx != null || name == null)) return;
        if (kingFx != null)
        {
            foreach (var ps in kingFx.GetComponentsInChildren<ParticleSystem>()) ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            kingFx.AddComponent<OrbitFXKit.OrbitFXAutoDestroy>();
        }
        kingFx = name != null && e != null ? OrbitFXKit.OrbitFX.Spawn(name, e.t.position) : null;
        kingFxName = name;
    }

    // Live player shots at the height of its body (where they could hit it); smash = they shatter (sparks) and go.
    int KingShotsOnLevel(Enemy e, bool smash)
    {
        var g = GameTuning.I;
        float centre = e.y + g.EnemyHitCenterY * e.hitScale, reach = g.ProjRadius + g.EnemyHitHalfY * e.hitScale;
        int n = 0;
        foreach (var pr in PlayerProjectile.All.ToArray())
        {
            if (pr == null || !pr.enabled || Mathf.Abs(pr.Y - centre) >= reach) continue;
            n++;
            if (!smash) continue;
            ShotHitFx(pr.Theta, pr.Y, pr.Dir, pr.VDir, GameConstants.Hex(0x93c5fd));
            pr.enabled = false;
            Destroy(pr.gameObject);
        }
        return n;
    }

    void KingEndAttack(Enemy e)
    {
        if (kingWarn != null) { Destroy(kingWarn); Destroy(kingWarnMat); kingWarn = null; }
        e.kingAttack = 0; e.chargeLeft = 0f; e.cooldown = GameTuning.I.KingAttackInterval;
        e.anim["Walk"].speed = GameTuning.I.WalkerAnimSpeed;
        e.anim.CrossFade("Walk", 0.1f);
    }
}
