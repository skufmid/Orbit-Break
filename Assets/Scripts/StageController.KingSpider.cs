using UnityEngine;

// King spider: the 1-5 boss (LevelEnemyType.KingSpider, Prefabs/KingSpider = AI Spider model, 1.365x like KingHitScale). Uses the boss HP bar
// and ends the boss stage when it dies. It keeps about KingKeepCells from the player (walks up, backs off) and always faces them, so a shot from the player's side
// is "at its face": under a platform KingClingTiers above (3..4 tiers) it dodges like the Spider (SpiderDodge); elsewhere,
// from behind (a shot around the ring) or while it drops, it gets hit. When the player stands one tier (or more) above or
// below, it crouches for KingHopTell and jumps up through a platform above it / drops through its own (KingHopCooldown between).
// Every KingAttackInterval it attacks, alternating:
// - lap charge: on a platform it first hops down through it to the floor; crouches for KingLapTell (Pounce clip, red sparks),
//   then runs one full lap of the floor at KingLapSpeed toward the player and stops where it started (KingLapDamage on contact),
// - big shots: KingBigShotCount large slow bolts at the player (Stab clip each), flying at tier KingBigShotTier's shot height (0 = floor), KingBigShotGap apart.
// It dodges (hangs under a ceiling) only between attacks, never during one. Touching it hurts. No attacks while it hangs.
// Clips: Walk while moving (backwards when backing off), Idle standing, Walk sped up for the lap, Pounce (crouch) after every
// landing and before a hop or the lap, Idle through the big-shot wind-up, Stab per big shot. Hanging under a ceiling, its hit box
// sits just under that platform (KingHang), so with its big body a shot at the tier under the ceiling can still reach it.
// From the moment a lap charge starts (jump-down included) a red ring glows on the floor around the cylinder (KingLapWarn*),
// fading in over KingLapWarnFadeIn and pulsing, until the lap ends.
// Hanging lap: if the player stands at tier KingHangLapMinTier or higher when a lap charge starts and there is a ceiling or
// platform underside in its cling range (KingClingMinTiers..Max) above it, it climbs there instead (SpiderClimbTime per tier),
// crouches KingLapTell upside down, runs the full lap at that hanging height (straight across gaps, on a web line) and drops
// back at the climb speed. The red ring then glows on the top surface of that tier (where a player up there stands).
public partial class StageController
{
    Enemy king;
    int kingMaxHp;
    GameObject kingWarn; Material kingWarnMat; float kingWarnT; // red ring on the floor while a lap charge is coming / running
    LineRenderer kingWeb; // web line above the king during a hanging lap

    void SpawnKingSpider(Platform p, float theta, int dir)
    {
        var g = GameTuning.I;
        var e = new Enemy
        {
            spider = true, kingSpider = true, theta = theta, y = p.y, baseY = p.y, plat = p, dir = dir, hp = g.KingHp,
            speed = CylMath.Rad(g.KingSpeed), hitScale = g.KingHitScale, cooldown = g.KingFirstAttackDelay,
        };
        BuildSpiderMesh(e, "KingSpider");
        foreach (var clip in new[] { "Stab", "Pounce" })
            if (e.anim[clip] == null) throw new MissingReferenceException($"[OrbitBreaker] 프리팹 'KingSpider'에 {clip} 클립이 없습니다.");
        e.anim["Stab"].wrapMode = WrapMode.Once;
        e.anim["Pounce"].wrapMode = WrapMode.ClampForever;
        enemies.Add(e);
        king = e;
        kingMaxHp = e.hp;
    }

    // Player standing KingHopTiers or more tiers away (up or down) and a way there from here: a platform one tier above
    // its cell, or (going down) a non-ground platform under its feet.
    bool KingWantsHop(Enemy e, PlayerController player, World world, out int dir)
    {
        dir = 0;
        if (e.jumpCooldown > 0f || !player.OnGround) return false;
        int tierDiff = Mathf.RoundToInt((player.Y - e.y) / GameConstants.TierSpacing);
        if (tierDiff >= GameTuning.I.KingHopTiers && PlatformAt(world, e.theta, e.y + GameConstants.TierSpacing) != null) dir = 1;
        else if (tierDiff <= -GameTuning.I.KingHopTiers && e.y > 0.1f) dir = -1;
        return dir != 0;
    }

    // Boss death: explode, score, and end the stage like the ground boss.
    void KingSpiderDied(Enemy e)
    {
        SpawnExplosion(e.theta, e.y + 1f, 0xfbbf24, 28);
        SpawnExplosion(e.theta, e.y + 2f, 0xa855f7, 28);
        AddScore(GameTuning.I.ScoreBoss);
        KingLapWarnOff();
        SoundFX.WaveClear();
        bossClearTimer = GameTuning.I.BossClearDelay;
        king = null;
    }

    void UpdateKingSpider(Enemy e, PlayerController player, World world, float dt)
    {
        var g = GameTuning.I;
        bool touching = Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(g.EnemyContactArc * e.hitScale) && Mathf.Abs(player.Y - e.baseY) < g.EnemyContactY * e.hitScale;
        if ((e.kingAttack == 0 || e.state != 0) && SpiderDodge(e, world, dt, g.KingClingMinTiers, g.KingClingMaxTiers)) // dodges only between attacks
        {
            if (e.lift < 0.5f && touching) player.Damage("왕거미와 충돌했습니다.");
            return;
        }
        if (e.kingAttack >= 5) { KingHangLap(e, player, world, dt); return; }
        e.baseY = e.y;
        float prevY = e.y;
        if (e.jumpCooldown > 0f) e.jumpCooldown -= dt;
        float toPlayer = CylMath.AngleDiff(player.Theta, e.theta);
        int toward = toPlayer >= 0f ? 1 : -1;

        Platform skip = null;
        if (e.kingAttack >= 1 && e.kingAttack <= 3) KingLapWarn(dt); // the floor it is about to run
        if (e.kingAttack == 1) // lap charge from a platform: hop down through it until it stands on the floor
        {
            if (!e.airborne && e.y < 0.05f) KingLapTell(e);
            else if (!e.airborne) { e.vy = g.KingDropHopVel; e.airborne = true; }
            skip = e.plat;
        }
        else if (e.kingAttack == 2) // lap tell: crouched, sparks at its feet
        {
            if (Mathf.Repeat(e.stateTimer, 0.12f) < dt) SpawnExplosion(e.theta, e.y + 0.2f, 0xef4444, 4);
            if ((e.stateTimer -= dt) <= 0f)
            {
                e.kingAttack = 3; e.chargeLeft = Mathf.PI * 2f; e.dir = toward;
                e.anim["Walk"].speed = g.WalkerAnimSpeed * g.KingLapAnimSpeed; // (positive again after backing off)
                e.anim.CrossFade("Walk", 0.05f);
            }
        }
        else if (e.kingAttack == 3) // lap charge: one full lap of the floor, ends where it started
        {
            float step = Mathf.Min(CylMath.Rad(g.KingLapSpeed) * dt, e.chargeLeft);
            float next = CylMath.WrapAngle(e.theta + e.dir * step);
            if (world.WallBlocks(next, e.y)) KingEndAttack(e);
            else { e.theta = next; if ((e.chargeLeft -= step) <= 0f) KingEndAttack(e); }
            if (Mathf.Repeat(e.chargeLeft, CylMath.Rad(1.5f)) < CylMath.Rad(g.KingLapSpeed) * dt) SpawnExplosion(e.theta, 0.2f, 0xef4444, 3); // dust trail
        }
        else if (e.kingAttack == 4) // big shots, KingBigShotGap apart, each aimed at the player
        {
            e.dir = toward;
            if ((e.stateTimer -= dt) <= 0f)
            {
                e.anim.Stop("Stab"); e.anim.CrossFade("Stab", 0.05f);
                var t = Build.Spawn("EnemyBolt", entityRoot);
                t.localScale *= g.KingBigShotScale;
                AddShot(new Shot
                {
                    theta = CylMath.WrapAngle(e.theta + e.dir * CylMath.Rad(1f)), y = g.KingBigShotTier * GameConstants.TierSpacing + GameConstants.ShotHeight,
                    dir = e.dir, speed = CylMath.Rad(g.KingBigShotSpeed), life = g.KingBigShotRangeCells / g.KingBigShotSpeed, t = t,
                    size = g.KingBigShotScale, damage = g.KingBigShotDamage,
                });
                SpawnExplosion(e.theta, e.y + 1.2f, 0xa855f7, 8);
                if (--e.shotsLeft <= 0) KingEndAttack(e);
                else e.stateTimer = g.KingBigShotGap;
            }
        }
        else if (e.hopTell > 0f) // crouched before a tier hop
        {
            if ((e.hopTell -= dt) <= 0f)
            {
                if (e.hopDir > 0) { e.vy = g.JumpVel; e.airborne = true; } // straight up through the one-way platform above
                else { e.y -= 0.1f; prevY = e.y; e.vy = 0f; e.airborne = true; } // drop through its own platform
                e.jumpCooldown = g.KingHopCooldown;
            }
        }
        else if (e.airborne) { } // mid-hop: no walking or attacks
        else if (KingWantsHop(e, player, world, out int hop))
        {
            e.hopDir = hop; e.hopTell = g.KingHopTell;
            KingPlay(e, "Pounce", true); // crouch
        }
        else
        {
            e.dir = toward; // faces the player; walks up to KingKeepCells, backs off when the player is a cell closer
            float dist = Mathf.Abs(toPlayer), keep = CylMath.Rad(g.KingKeepCells);
            int move = dist > keep ? e.dir : dist < keep - CylMath.Rad(1f) ? -e.dir : 0;
            if (move != 0)
            {
                float next = CylMath.WrapAngle(e.theta + move * e.speed * dt);
                if (!world.WallBlocks(next, e.y)) e.theta = next;
            }
            if (!e.anim.IsPlaying("Pounce") || e.anim["Pounce"].time >= g.KingLandingHold) // let a landing settle first
            {
                e.anim["Walk"].speed = move == -e.dir ? -g.WalkerAnimSpeed : g.WalkerAnimSpeed; // backing off: legs run backwards
                e.anim.CrossFade(move == 0 ? "Idle" : "Walk", 0.15f);
            }
            if ((e.cooldown -= dt) <= 0f)
            {
                e.stored ^= 1; // alternates lap charge / big shots
                Platform hangCeil = player.Y >= g.KingHangLapMinTier * GameConstants.TierSpacing - 0.1f ? CeilingAbove(world, e.theta, e.y, g.KingClingMinTiers, g.KingClingMaxTiers) : null;
                if (e.stored == 1 && hangCeil != null) { e.ceil = hangCeil; e.lift = 0f; e.kingAttack = 5; e.anim.CrossFade("Idle", 0.1f); } // hanging lap: climb first
                else if (e.stored == 1) { if (e.y < 0.05f) KingLapTell(e); else e.kingAttack = 1; }
                else { e.kingAttack = 4; e.shotsLeft = g.KingBigShotCount; e.stateTimer = g.KingBigShotTell; e.anim.CrossFade("Idle", 0.1f); }
            }
        }
        bool wasAirborne = e.airborne;
        if (world.ResolveVertical(e.theta, ref e.y, ref e.vy, prevY, dt, skip, out var landedOn))
        {
            e.airborne = false; if (landedOn != null) e.plat = landedOn;
            if (wasAirborne) KingPlay(e, "Pounce", true);
        }
        else e.airborne = true;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (touching) player.Damage("왕거미와 충돌했습니다.", e.kingAttack == 3 ? g.KingLapDamage : g.EnemyDamage);
    }

    // Hanging lap (kingAttack 5 climb, 6 tell, 7 lap, 8 drop): baseY stays the feet height it left from, lift = how far up.
    void KingHangLap(Enemy e, PlayerController player, World world, float dt)
    {
        var g = GameTuning.I;
        float hang = KingHang(e);
        int gap = Mathf.Max(1, Mathf.RoundToInt((e.ceil.y - e.baseY) / GameConstants.TierSpacing));
        float climb = hang / (g.SpiderClimbTime * gap); // same speed up and down as the dodge
        if (e.kingAttack == 5 && (e.lift += climb * dt) >= hang) { e.lift = hang; e.kingAttack = 6; e.stateTimer = g.KingLapTell; KingPlay(e, "Pounce", true); }
        else if (e.kingAttack == 6)
        {
            if (Mathf.Repeat(e.stateTimer, 0.12f) < dt) SpawnExplosion(e.theta, e.baseY + hang + 0.6f, 0xef4444, 4);
            if ((e.stateTimer -= dt) <= 0f)
            {
                e.kingAttack = 7; e.chargeLeft = Mathf.PI * 2f; e.dir = CylMath.AngleDiff(player.Theta, e.theta) >= 0f ? 1 : -1;
                e.anim["Walk"].speed = g.WalkerAnimSpeed * g.KingLapAnimSpeed;
                e.anim.CrossFade("Walk", 0.05f);
            }
        }
        else if (e.kingAttack == 7) // full lap at the hanging height: no ceiling needed under the web, walls still stop it
        {
            float step = Mathf.Min(CylMath.Rad(g.KingLapSpeed) * dt, e.chargeLeft);
            float next = CylMath.WrapAngle(e.theta + e.dir * step);
            if (world.WallBlocks(next, e.y, 2f)) e.chargeLeft = 0f;
            else { e.theta = next; e.chargeLeft -= step; }
            if (e.chargeLeft <= 0f) { e.kingAttack = 8; e.anim.CrossFade("Idle", 0.1f); KingLapWarnOff(); }
        }
        else if (e.kingAttack == 8 && (e.lift -= climb * dt) <= 0f) { e.lift = 0f; e.y = e.baseY; KingEndAttack(e); }

        if (e.kingAttack == 0) { e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir)); return; }
        if (e.kingAttack >= 5 && e.kingAttack <= 7) KingLapWarn(dt, e.ceil.y + g.KingLapWarnHeight); // ring on the tops at the tier it hangs from (platform / ceiling tops, floating across the gaps)
        e.y = e.baseY + e.lift; // hit box follows the body
        float k = e.lift / Mathf.Max(hang, 0.01f), ceilingFeet = e.ceil.y - e.baseY - e.ceil.thickness;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.baseY + k * ceilingFeet), CylMath.Facing(e.theta, e.dir) * Quaternion.Euler(0f, 0f, 180f * k));
        KingWebLine(e, e.kingAttack == 7 ? e.baseY + ceilingFeet : -1f);
        bool touching = Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(g.EnemyContactArc * e.hitScale) && Mathf.Abs(player.Y - e.y) < g.EnemyContactY * e.hitScale;
        if (touching) player.Damage("왕거미와 충돌했습니다.", e.kingAttack == 7 ? g.KingLapDamage : g.EnemyDamage);
    }

    // Web line straight up from its (upside-down) feet while it runs the hanging lap; top < 0 hides it.
    void KingWebLine(Enemy e, float top)
    {
        if (top < 0f) { if (kingWeb != null) kingWeb.enabled = false; return; }
        if (kingWeb == null)
        {
            var go = new GameObject("KingWeb");
            go.transform.SetParent(entityRoot, false);
            kingWeb = go.AddComponent<LineRenderer>();
            kingWeb.material = Build.UnlitTransparent(GameConstants.Hex(0xe5e7eb, 0.7f));
            kingWeb.startWidth = kingWeb.endWidth = 0.05f;
            kingWeb.positionCount = 2;
        }
        kingWeb.enabled = true;
        kingWeb.SetPosition(0, CylMath.CylToWorld(e.theta, top));
        kingWeb.SetPosition(1, CylMath.CylToWorld(e.theta, top + GameTuning.I.KingWebLength));
    }

    void KingLapTell(Enemy e)
    {
        e.kingAttack = 2; e.stateTimer = GameTuning.I.KingLapTell;
        if (!e.anim.IsPlaying("Pounce")) KingPlay(e, "Pounce", true); // crouch (already crouched when it just jumped down)
    }

    // Hanging lift for the king: its (big) hit box ends just under the ceiling's underside, but never low enough for a shot
    // along its own tier (feet + ShotHeight) to reach it.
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

    void KingLapWarn(float dt, float height = -1f)
    {
        var g = GameTuning.I;
        if (kingWarn == null)
        {
            kingWarnMat = Build.UnlitTransparent(GameConstants.Hex(0xef4444, 0f));
            kingWarn = Build.MeshObject("KingLapWarn", entityRoot, Build.Annulus(CylMath.CylRadius, CylMath.CylRadius + 1.3f, 96), kingWarnMat);
            kingWarn.transform.position = new Vector3(0f, g.KingLapWarnHeight, 0f); // just above the floor top, no z-fighting
            kingWarnT = 0f;
        }
        kingWarn.transform.position = new Vector3(0f, height >= 0f ? height : g.KingLapWarnHeight, 0f); // floor lap: just above the floor; hanging lap: just above the tops it hangs under
        kingWarnT += dt;
        float pulse = 0.75f + 0.25f * Mathf.Sin(kingWarnT * Mathf.PI * 2f * g.KingLapWarnPulse);
        var c = kingWarnMat.color; c.a = g.KingLapWarnAlpha * Mathf.Clamp01(kingWarnT / g.KingLapWarnFadeIn) * pulse;
        kingWarnMat.color = c;
    }

    void KingLapWarnOff()
    {
        if (kingWarn != null) { Destroy(kingWarn); Destroy(kingWarnMat); kingWarn = null; }
        if (kingWeb != null) { Destroy(kingWeb.material); Destroy(kingWeb.gameObject); kingWeb = null; }
    }

    void KingEndAttack(Enemy e)
    {
        KingLapWarnOff();
        e.kingAttack = 0; e.chargeLeft = 0f; e.cooldown = GameTuning.I.KingAttackInterval;
        e.anim["Walk"].speed = GameTuning.I.WalkerAnimSpeed;
        e.anim.CrossFade("Walk", 0.1f);
    }
}
