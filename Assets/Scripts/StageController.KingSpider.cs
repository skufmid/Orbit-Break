using UnityEngine;

// King spider: the 1-5 boss (LevelEnemyType.KingSpider, Prefabs/KingSpider = AI Spider model, bigger). Uses the boss HP bar
// and ends the boss stage when it dies. It keeps about KingKeepCells from the player (walks up, backs off) and always faces them, so a shot from the player's side
// is "at its face": under a platform KingClingTiers above (3..4 tiers) it dodges like the Spider (SpiderDodge); elsewhere,
// from behind (a shot around the ring) or while it drops, it gets hit. When the player stands one tier (or more) above or
// below, it crouches for KingHopTell and jumps up through a platform above it / drops through its own (KingHopCooldown between). Every KingAttackInterval it attacks, alternating:
// - web spit: a bolt at the player along its tier (Stab clip),
// - pounce: crouches for KingPounceTell (Pounce clip, sparks at its feet), then dashes KingPounceCells at the player.
// Touching it hurts. No attacks while it hangs.
public partial class StageController
{
    Enemy king;
    int kingMaxHp;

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
        SoundFX.WaveClear();
        bossClearTimer = GameTuning.I.BossClearDelay;
        king = null;
    }

    void UpdateKingSpider(Enemy e, PlayerController player, World world, float dt)
    {
        var g = GameTuning.I;
        bool touching = Mathf.Abs(CylMath.AngleDiff(player.Theta, e.theta)) < CylMath.Arc(g.EnemyContactArc * e.hitScale) && Mathf.Abs(player.Y - e.baseY) < g.EnemyContactY * e.hitScale;
        if (SpiderDodge(e, world, dt, g.KingClingMinTiers, g.KingClingMaxTiers))
        {
            if (e.lift < 0.5f && touching) player.Damage("왕거미와 충돌했습니다.");
            return;
        }
        e.baseY = e.y;
        float prevY = e.y;
        if (e.jumpCooldown > 0f) e.jumpCooldown -= dt;
        float toPlayer = CylMath.AngleDiff(player.Theta, e.theta);
        int toward = toPlayer >= 0f ? 1 : -1;

        if (e.chargeLeft > 0f) // pouncing
        {
            float step = CylMath.Rad(g.KingPounceSpeed) * dt;
            float next = CylMath.WrapAngle(e.theta + e.dir * step);
            if ((e.chargeLeft -= step) <= 0f || world.WallBlocks(next, e.y)) { e.chargeLeft = 0f; e.anim.CrossFade("Walk", 0.1f); }
            else e.theta = next;
        }
        else if (e.stateTimer > 0f) // pounce wind-up: crouched, sparks at its feet
        {
            if (Mathf.Repeat(e.stateTimer, 0.12f) < dt) SpawnExplosion(e.theta, e.y + 0.2f, 0xef4444, 4);
            if ((e.stateTimer -= dt) <= 0f) e.chargeLeft = CylMath.Rad(g.KingPounceCells);
        }
        else if (e.hopTell > 0f) // crouched before a tier hop
        {
            if ((e.hopTell -= dt) <= 0f)
            {
                e.anim.CrossFade("Walk", 0.1f);
                if (e.hopDir > 0) { e.vy = g.JumpVel; e.airborne = true; } // straight up through the one-way platform above
                else { e.y -= 0.1f; prevY = e.y; e.vy = 0f; e.airborne = true; } // drop through its own platform
                e.jumpCooldown = g.KingHopCooldown;
            }
        }
        else if (e.airborne) { } // mid-hop: no walking or attacks
        else if (KingWantsHop(e, player, world, out int hop))
        {
            e.hopDir = hop; e.hopTell = g.KingHopTell;
            e.anim.CrossFade("Pounce", 0.05f); // crouch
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
            if ((e.cooldown -= dt) <= 0f)
            {
                e.cooldown = g.KingAttackInterval;
                e.stored ^= 1; // alternates spit / pounce
                if (e.stored == 1)
                {
                    e.anim.CrossFade("Stab", 0.05f);
                    e.anim.CrossFadeQueued("Walk", 0.1f);
                    var t = Build.Spawn("EnemyBolt", entityRoot);
                    AddShot(new Shot { theta = CylMath.WrapAngle(e.theta + e.dir * CylMath.Arc(0.3f)), y = e.y + 0.85f, dir = e.dir, speed = CylMath.Rad(g.KingSpitSpeed), life = g.EnemyBoltLife, t = t });
                }
                else { e.stateTimer = g.KingPounceTell; e.anim.CrossFade("Pounce", 0.05f); }
            }
        }
        if (world.ResolveVertical(e.theta, ref e.y, ref e.vy, prevY, dt, null, out var landedOn)) { e.airborne = false; if (landedOn != null) e.plat = landedOn; }
        else e.airborne = true;
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (touching) player.Damage("왕거미와 충돌했습니다.");
    }
}
