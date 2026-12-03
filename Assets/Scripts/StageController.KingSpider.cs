using UnityEngine;

// King spider: the 1-5 boss (LevelEnemyType.KingSpider, Prefabs/KingSpider = AI Spider model, bigger). Uses the boss HP bar
// and ends the boss stage when it dies. It keeps about KingKeepCells from the player (walks up, backs off) and always faces them, so a shot from the player's side
// is "at its face": under a platform it dodges like the Spider (SpiderDodge); in the gaps between platforms, from behind
// (a shot around the ring) or while it drops, it gets hit. Every KingAttackInterval it attacks, alternating:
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
        if (SpiderDodge(e, world, dt))
        {
            if (e.lift < 0.5f && touching) player.Damage("왕거미와 충돌했습니다.");
            return;
        }
        e.baseY = e.y;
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
        world.ResolveVertical(e.theta, ref e.y, ref e.vy, e.y, dt, null, out _);
        e.t.SetPositionAndRotation(CylMath.CylToWorld(e.theta, e.y), CylMath.Facing(e.theta, e.dir));
        if (touching) player.Damage("왕거미와 충돌했습니다.");
    }
}
