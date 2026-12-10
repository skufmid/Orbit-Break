using System.Collections.Generic;
using UnityEngine;

// Port of the HTML SoundFX: tones are synthesised into AudioClips at first use. Exceptions from Resources/Audio:
// the BGM (OB - Intro once, then OB - Main theme looping; never restarted by stage changes or a retry), the player's
// gunshot (one of OB - GUN1..5 at random, never the same one twice in a row) and the recorded effects (PlayFile).
public static class SoundFX
{
    public static bool Muted;

    enum Wave { Square, Saw, Triangle }
    const int Rate = 44100;
    static AudioSource src, bgm, bgmIntro;
    static AudioSource[] pool, hitPool; // world-positioned one-shots (pan is per source); hitPool: low-passed enemy hits
    static int poolNext, hitNext;
    static AudioSource playerHitSrc; // low-passed player hits
    const float EnemyHitCutoff = 2500f, PlayerHitCutoff = 1500f; // Hz: enemy hits lose only the harsh top; mine sound duller
    static AudioClip[] guns;
    static int lastGun = -1;
    static AudioClip shoot, push, bomb;
    static readonly Dictionary<string, AudioClip[]> files = new Dictionary<string, AudioClip[]>();
    static readonly Dictionary<string, int> lastFile = new Dictionary<string, int>();
    static int uiFrame = -1;
    static AudioSource[] shotLoops;
    static readonly bool[] shotLoopOn = new bool[2];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        src = bgm = bgmIntro = null; pool = hitPool = null; poolNext = hitNext = 0; playerHitSrc = null; loopShot[0] = loopShot[1] = null; guns = null; lastGun = -1; shoot = push = bomb = null;
        files.Clear(); lastFile.Clear(); uiFrame = -1; shotLoops = null; shotLoopOn[0] = shotLoopOn[1] = false; doorCue = null; doorCueFading = false;
        flies.Clear(); flyIds = 0; fliesPaused = false; soundEnd.Clear(); stageLeave = stageArrive = null;
    }

    public static void Shoot(float theta, float y) => Play(ref shoot, () => Tone(320, 110, 0.22f, Wave.Saw, 0.12f), 7.4f, theta, y); // flying boss bomb drop, laser drone
    // Player gun: a random one of the five recorded shots, never the one just played. PlayOneShot lets rapid shots overlap.
    // Played 2D (spatialBlend 0: no distance or position), at once on the trigger frame.
    public static void PlayerShot()
    {
        if (Muted) return;
        LoadGuns();
        int n = Random.Range(0, lastGun < 0 ? guns.Length : guns.Length - 1);
        if (lastGun >= 0 && n >= lastGun) n++; // skip the last one
        lastGun = n;
        if (guns[n] != null) Source().PlayOneShot(guns[n], GameTuning.I.GunVolume * SoundSettings.Sfx / 100f);
    }

    // Loads the five gun clips up front (not on the first shot) and trims each one's quiet lead-in: the recordings have a
    // ~75 ms soft lead-in (clicks at a quarter of the blast's level or less) before the blast, heard as a late shot. Each is
    // cut to start GunLeadIn before its first 2 ms window whose RMS reaches GunOnset of the loudest window (at most
    // GunMaxTrim cut; about 66-72 ms on the five recordings). The asset files are left as they are.
    const float GunOnset = 0.5f, GunLeadIn = 0.008f, GunMaxTrim = 0.15f;
    public static void LoadGuns()
    {
        if (guns != null) return;
        guns = new AudioClip[5];
        for (int i = 0; i < 5; i++)
        {
            var c = Resources.Load<AudioClip>($"Audio/OB - GUN{i + 1}");
            guns[i] = c != null ? TrimLeadIn(c) : null;
        }
    }

    static AudioClip TrimLeadIn(AudioClip c)
    {
        if (c.loadState != AudioDataLoadState.Loaded && !c.LoadAudioData()) return c;
        int ch = c.channels;
        var data = new float[c.samples * ch];
        if (!c.GetData(data, 0)) return c;
        int w = Mathf.Max(1, Mathf.RoundToInt(0.002f * c.frequency)), wins = c.samples / w; // 2 ms windows
        var ms = new float[wins]; // mean square per window
        float loud = 0f;
        for (int k = 0; k < wins; k++)
        {
            float sum = 0f;
            for (int i = k * w * ch, e = (k + 1) * w * ch; i < e; i++) sum += data[i] * data[i];
            ms[k] = sum / (w * ch);
            loud = Mathf.Max(loud, ms[k]);
        }
        if (loud <= 0f) return c;
        int onWin = 0;
        while (onWin < wins && ms[onWin] < loud * GunOnset * GunOnset) onWin++; // RMS >= GunOnset of the loudest
        int cut = Mathf.Clamp(onWin * w - Mathf.RoundToInt(GunLeadIn * c.frequency), 0, Mathf.RoundToInt(GunMaxTrim * c.frequency));
        if (cut <= 0) return c;
        var outData = new float[(c.samples - cut) * ch];
        System.Array.Copy(data, cut * ch, outData, 0, outData.Length);
        int fade = Mathf.Min(Mathf.RoundToInt(0.001f * c.frequency), c.samples - cut); // 1 ms fade-in: no click at the cut
        for (int k = 0; k < fade; k++) for (int j = 0; j < ch; j++) outData[k * ch + j] *= k / (float)fade;
        var t = AudioClip.Create(c.name, c.samples - cut, ch, c.frequency, false);
        t.SetData(outData, 0);
        return t;
    }

    // Called every frame by GameManager. The first call (start screen) plays OB - Intro once, then OB - Main theme loops,
    // scheduled sample-accurately at the intro's end on a second source. Both sources live on the DontDestroyOnLoad SoundFX
    // object, so stages and a retry (scene reload) never restart them. Quieter (BgmDuck) while paused or on game over; silent when muted.
    public static void UpdateBgm(GameState state)
    {
        UpdateDoorCue();
        if (bgm == null)
        {
            LoadGuns(); // ready before the first shot
            var main = Resources.Load<AudioClip>("Audio/OB - Main theme");
            if (main == null) return;
            var intro = Resources.Load<AudioClip>("Audio/OB - Intro");
            var go = Source().gameObject;
            bgm = go.AddComponent<AudioSource>();
            bgm.clip = main; bgm.loop = true; bgm.playOnAwake = false;
            double start = AudioSettings.dspTime + 0.1;
            if (intro != null)
            {
                bgmIntro = go.AddComponent<AudioSource>();
                bgmIntro.clip = intro; bgmIntro.playOnAwake = false;
                bgmIntro.PlayScheduled(start);
                start += (double)intro.samples / intro.frequency;
            }
            bgm.PlayScheduled(start);
        }
        var g = GameTuning.I;
        float v = Muted ? 0f : g.BgmVolume * SoundSettings.Bgm / 100f * (state == GameState.Paused || state == GameState.GameOver || state == GameState.Cleared ? g.BgmDuck : 1f);
        bgm.volume = v;
        if (bgmIntro != null) bgmIntro.volume = v;
    }

    // World-positioned sounds (player shots, enemies, boss, platforms, key, door) by distance along the cylinder surface
    // from the player (cells round the shorter way, and height): full volume within PosNear cells, falling linearly to
    // silent at PosFar (or to a cue's floor); panned toward the side the sound is on, up to PosPan at PosPanCells (theta
    // grows to the right on screen). Not Unity 3D audio: straight-line distance would make the far side of the cylinder close.
    const float PosNear = 3f, PosFar = 16f, PosPan = 0.6f, PosPanCells = 8f, CueFloor = 0.35f;
    static float PosDist(float theta, float y, out float pan)
    {
        var p = PlayerController.Instance;
        pan = 0f;
        if (p == null) return 0f;
        float along = CylMath.AngleDiff(theta, p.Theta) * CylMath.PlayRadius, dy = y - p.Y; // cells
        pan = Mathf.Clamp(along / PosPanCells, -1f, 1f) * PosPan;
        return Mathf.Sqrt(along * along + dy * dy);
    }
    static float PosFade(float dist) => 1f - Mathf.Clamp01((dist - PosNear) / (PosFar - PosNear));

    // A pooled source panned toward (theta, y); scale: the distance fade, never under floor.
    static AudioSource At(float theta, float y, float floor, out float scale, bool enemyHit = false)
    {
        scale = Mathf.Max(floor, PosFade(PosDist(theta, y, out float pan)));
        // round robin: a source is reused 8 (enemy hits: 4) sounds later, after most clips (~1 s) have ended
        var s = enemyHit ? Next(ref hitPool, ref hitNext, 4, EnemyHitCutoff) : Next(ref pool, ref poolNext, 8, 0f);
        s.panStereo = pan;
        return s;
    }
    static AudioSource Next(ref AudioSource[] p, ref int next, int size, float cutoff)
    {
        if (p == null)
        {
            p = new AudioSource[size];
            for (int i = 0; i < size; i++) p[i] = cutoff > 0f ? LowPassSource(cutoff) : NewSource(Source().gameObject);
        }
        var s = p[next];
        next = (next + 1) % size;
        return s;
    }
    static AudioSource NewSource(GameObject go) { var s = go.AddComponent<AudioSource>(); s.playOnAwake = false; return s; }
    // A filter acts on every source of its GameObject, so each filtered source gets its own child of the SoundFX object.
    static AudioSource LowPassSource(float cutoff)
    {
        var go = new GameObject("LowPass " + cutoff);
        go.transform.SetParent(Source().transform, false);
        var s = NewSource(go);
        go.AddComponent<AudioLowPassFilter>().cutoffFrequency = cutoff; // resonance (Q) left at its default 1
        return s;
    }
    static void PlayFileAt(string name, int volume, float gainDb, float theta, float y, float floor = 0f, bool enemyHit = false, int pick = -1)
    {
        var s = At(theta, y, floor, out float scale, enemyHit);
        PlayFile(name, volume, gainDb, scale, s, pick);
    }

    // The player's shots in flight: OB - GUN_flying loop on up to two sources, each following one of the two nearest shots
    // (a source keeps its shot while that stays among the nearest two). The second starts ShotLoopGap after the first.
    // Volume and pan glide (ShotGlide per second) so a change of target never clicks. Called every frame by GameManager,
    // with null when not playing.
    const float ShotLoopGap = 0.08f, ShotGlide = 8f;
    static readonly PlayerProjectile[] loopShot = new PlayerProjectile[2];
    public static void UpdateShotLoop(List<PlayerProjectile> shots)
    {
        UpdateFlies(shots != null);
        if (shotLoops == null)
        {
            var clip = Resources.Load<AudioClip>("Audio/OB - GUN_flying loop");
            shotLoops = new AudioSource[clip != null ? 2 : 0];
            for (int i = 0; i < shotLoops.Length; i++)
            {
                var s = shotLoops[i] = Source().gameObject.AddComponent<AudioSource>();
                s.clip = clip; s.loop = true; s.playOnAwake = false;
            }
        }
        // the two nearest shots
        PlayerProjectile n0 = null, n1 = null;
        float d0 = float.MaxValue, d1 = float.MaxValue;
        if (shots != null)
            foreach (var pr in shots)
            {
                float d = PosDist(pr.Theta, pr.Y, out _);
                if (d < d0) { n1 = n0; d1 = d0; n0 = pr; d0 = d; } else if (d < d1) { n1 = pr; d1 = d; }
            }
        for (int i = 0; i < 2; i++) if (loopShot[i] != n0 && loopShot[i] != n1) loopShot[i] = null;
        foreach (var pr in new[] { n0, n1 })
            if (pr != null && loopShot[0] != pr && loopShot[1] != pr) loopShot[loopShot[0] == null ? 0 : 1] = pr;
        if (loopShot[0] == null && loopShot[1] != null) { loopShot[0] = loopShot[1]; loopShot[1] = null; } // one shot: the first source

        float step = ShotGlide * Time.unscaledDeltaTime;
        for (int i = 0; i < shotLoops.Length; i++)
        {
            var s = shotLoops[i];
            var pr = loopShot[i];
            bool on = pr != null;
            float fade = 0f, pan = s.panStereo;
            if (on) fade = PosFade(PosDist(pr.Theta, pr.Y, out pan));
            float vol = Muted ? 0f : SoundSettings.Sfx / 100f * Db(-1.6f) * fade;
            if (on != shotLoopOn[i])
            {
                shotLoopOn[i] = on; // tracked here, not by isPlaying: a pending PlayDelayed must not be restarted every frame
                if (on) { s.volume = vol; s.panStereo = pan; s.PlayDelayed(i * ShotLoopGap); } else s.Stop();
                continue;
            }
            s.volume = Mathf.MoveTowards(s.volume, vol, step);
            s.panStereo = Mathf.MoveTowards(s.panStereo, pan, step);
        }
    }


    // Recorded effects (Resources/Audio). Game sounds follow the SFX slider, footsteps FOOTSTEPS, menu sounds UI SOUND.
    // gainDb: per-event balance on top of the slider, measured (loudest 400 ms RMS) so that at the default sliders the
    // gunshot sits near -21 dBFS, hits -21/-22, big moments -18..-20, jump/landing/footsteps/loop quieter, BGM ~6 dB under.
    public static void EnemyDamage(float theta, float y) => PlayFileAt("OB - Enemy damage hit", SoundSettings.Sfx, 0.8f, theta, y, 0f, true); // a shot hurts an enemy or the boss
    // A hit I survive: the impact, low-passed (PlayerHitCutoff; +2.4 dB on Player Hit makes up what the filter takes, Self
    // Shot Hit loses ~0.1 dB), with my grunt (OB - Player Hurt, unfiltered, ~4 dB under the impact). Spikes: the grunt alone.
    public static void PlayerHit(bool ownShot, bool spikes = false)
    {
        if (!spikes)
        {
            if (playerHitSrc == null) playerHitSrc = LowPassSource(PlayerHitCutoff);
            PlayFile(ownShot ? "OB - Self Shot Hit" : "OB - Player Hit", SoundSettings.Sfx, ownShot ? 0f : 1.4f + 2.4f, 1f, playerHitSrc);
        }
        PlayFile("OB - Player Hurt", SoundSettings.Sfx, -0.6f);
    }
    public static void PlayerDie() => PlayFile("OB - player die", SoundSettings.Sfx, 3.7f);
    public static void PlayerJump() => PlayFile("OB - player jump", SoundSettings.Sfx, -3.4f);
    public static void PlayerLand(bool high) => PlayFile(high ? "OB - player high landing" : "OB - player landing", SoundSettings.Sfx, high ? 7.8f : -6.6f);
    public static void Footstep() => PlayFile("OB - player footstep", SoundSettings.Footsteps, 0.7f);
    public static void WallHit(float theta, float y) => PlayFileAt("OB - wall hit", SoundSettings.Sfx, 0.3f, theta, y); // a player shot stopped by a wall
    public static void PlatformBreak(bool hammer, float theta, float y) => PlayFileAt(hammer ? "OB - enemy hammer break" : "OB - platform break", SoundSettings.Sfx, hammer ? 2f : 0.8f, theta, y);
    public static void KeyAppear(float theta, float y) => PlayFileAt("OB - key appear", SoundSettings.Sfx, 5.5f /* capped: peak -1 dBFS */, theta, y, CueFloor);
    public static void KeyPicked() => PlayFile("OB - key pickup", SoundSettings.Sfx, 2.2f);
    public static void DoorOpen(float theta, float y) => PlayFileAt("OB - door open", SoundSettings.Sfx, 5.8f, theta, y, CueFloor); // at the exit door: tells where it is
    // first time near the open door, once per map (StageController.DoorNearCue): both at their own levels, at the door
    // (together peak -1 dBFS, loudest 400 ms -19 dBFS at the default SFX slider: no trim needed)
    // On a source of its own, so stepping into the elevator (FadeDoorCue, from StartTeleport) can fade it out under the
    // teleport sound instead of the two overlapping.
    public static void DoorNear(float theta, float y)
    {
        if (doorCue == null) doorCue = NewSource(Source().gameObject);
        doorCue.Stop(); doorCue.volume = 1f; doorCueFading = false;
        float scale = Mathf.Max(CueFloor, PosFade(PosDist(theta, y, out float pan)));
        doorCue.panStereo = pan;
        PlayFile("OB - door open", SoundSettings.Sfx, 5.8f, scale, doorCue);
        PlayFile("OB - key appear", SoundSettings.Sfx, 5.5f, scale, doorCue);
    }
    static AudioSource doorCue;
    static bool doorCueFading;
    const float DoorCueFadeTime = 0.15f;
    public static void FadeDoorCue() { if (doorCue != null) doorCueFading = true; }
    static void UpdateDoorCue()
    {
        if (!doorCueFading || doorCue == null) return;
        doorCue.volume = Mathf.MoveTowards(doorCue.volume, 0f, Time.unscaledDeltaTime / DoorCueFadeTime);
        if (doorCue.volume > 0f) return;
        doorCue.Stop(); doorCue.volume = 1f; doorCueFading = false;
    }
    public static void Teleport() => PlayFile("OB - teleport", SoundSettings.Sfx, 1.9f);

    // OB - stage start holds two sweeps: "슈유유웅" (up to StageStartSplit) and "싀위우웅" (from it). The game has less time
    // between them (black screen -> green materialise: StageFadeTime + IntroHoldTime + IntroPanTime = 2.05 s, the file 3.15 s),
    // so it is cut in two at load (StageStartFade fades at the cut; the asset is left as it is; a new recording needs a new
    // split point): StageLeave as the screen goes black after the door, StageArrive as the player materialises (CameraFollow,
    // GameTuning.StageStartLead early). 1.5 dB under OB - teleport (both -22 LUFS).
    const float StageStartSplit = 3.15f, StageStartFade = 0.02f, StageStartDb = 0.4f;
    static AudioClip stageLeave, stageArrive;
    public static void StageLeave() { if (LoadStageStart()) Source().PlayOneShot(stageLeave, SoundSettings.Sfx / 100f * Db(StageStartDb)); }
    public static void StageArrive() { if (LoadStageStart()) Source().PlayOneShot(stageArrive, SoundSettings.Sfx / 100f * Db(StageStartDb)); }
    static bool LoadStageStart()
    {
        if (Muted) return false;
        if (stageLeave != null) return true;
        var c = Resources.Load<AudioClip>("Audio/OB - stage start");
        if (c == null || (c.loadState != AudioDataLoadState.Loaded && !c.LoadAudioData())) return false;
        int ch = c.channels, cut = Mathf.Clamp(Mathf.RoundToInt(StageStartSplit * c.frequency), 1, c.samples - 1), fade = Mathf.RoundToInt(StageStartFade * c.frequency);
        var data = new float[c.samples * ch];
        if (!c.GetData(data, 0)) return false;
        stageLeave = ClipPart(c.name + " leave", data, 0, cut, ch, c.frequency, 0, fade);
        stageArrive = ClipPart(c.name + " arrive", data, cut, c.samples - cut, ch, c.frequency, fade, 0);
        return true;
    }
    static AudioClip ClipPart(string name, float[] data, int from, int len, int ch, int freq, int fadeIn, int fadeOut)
    {
        var d = new float[len * ch];
        System.Array.Copy(data, from * ch, d, 0, d.Length);
        for (int k = 0; k < len && k < Mathf.Max(fadeIn, fadeOut); k++)
            for (int j = 0; j < ch; j++)
            {
                if (k < fadeIn) d[k * ch + j] *= k / (float)fadeIn;
                if (k < fadeOut) d[(len - 1 - k) * ch + j] *= k / (float)fadeOut;
            }
        var clip = AudioClip.Create(name, len, ch, freq, false);
        clip.SetData(d, 0);
        return clip;
    }
    public static void DoorLocked() => PlayFile("OB - UI locked", SoundSettings.Ui, 7.6f); // walked up to the exit before the key
    public static void GameOver() => PlayFile("OB - UI game over", SoundSettings.Ui, 6f);
    public static void UiHover() => PlayFile("OB - UI hover", SoundSettings.Ui, 0f);
    public static void UiKey() => PlayFile("OB - UI key", SoundSettings.Ui, 6.3f); // a new key bound in Options > Controls
    // One menu sound per frame: a handler's confirm / cancel wins over the button's generic click added after it.
    public static void UiClick() => UiOnce("OB - UI click", 3.4f);
    public static void UiConfirm() => UiOnce("OB - UI confirm", 7.4f);
    public static void UiCancel() => UiOnce("OB - UI cancel", 4.9f);
    static void UiOnce(string name, float gainDb)
    {
        if (Time.frameCount == uiFrame) return;
        uiFrame = Time.frameCount;
        PlayFile(name, SoundSettings.Ui, gainDb);
    }

    // Plays "<name>", "<name> 2", "<name> 3"... (as many as exist), one at random, never the same one twice in a row;
    // pick >= 0: that one (wraps round), e.g. the n-th missile of a volley.
    static void PlayFile(string name, int volume, float gainDb, float scale = 1f, AudioSource on = null, int pick = -1)
    {
        if (Muted) return;
        var set = Set(name);
        if (set.Length == 0) return;
        (on != null ? on : Source()).PlayOneShot(set[Pick(name, set, pick)], volume / 100f * Db(gainDb) * scale);
    }
    static AudioClip[] Set(string name)
    {
        if (!files.TryGetValue(name, out var set))
        {
            var list = new List<AudioClip>();
            for (var c = Resources.Load<AudioClip>("Audio/" + name); c != null; c = Resources.Load<AudioClip>($"Audio/{name} {list.Count + 1}"))
                list.Add(c);
            if (list.Count == 0) Debug.LogWarning($"[SoundFX] Missing clip Resources/Audio/{name}");
            files[name] = set = list.ToArray();
        }
        return set;
    }
    static int Pick(string name, AudioClip[] set, int pick)
    {
        if (pick >= 0) return pick % set.Length;
        int last = lastFile.TryGetValue(name, out var l) ? l : -1, n = 0;
        if (set.Length > 1)
        {
            n = Random.Range(0, last < 0 ? set.Length : set.Length - 1);
            if (last >= 0 && n >= last) n++; // skip the last one
        }
        lastFile[name] = n;
        return n;
    }

    // ---------- Enemies and bosses (Resources/Audio/OB - <enemy> ...) ----------
    // The files are mastered to set loudness (events -20 LUFS; shield block -22; boss hits -18; boss tells -19; spider
    // moves -24; shield steps and turns -26; flying loops -30/-32): EnemyDb on top lines a -20 LUFS event up with the
    // recorded hits above. All at the enemy's spot (PlayFileAt) except the boss deaths and the king's lap run (2D).
    const float EnemyDb = 1f;
    static void EnemyAt(string name, float theta, float y, float extraDb = 0f, float floor = 0f, int pick = -1) =>
        PlayFileAt(name, SoundSettings.Sfx, EnemyDb + extraDb, theta, y, floor, false, pick);
    public static void SpiderDie(float theta, float y) => EnemyAt("OB - spider die", theta, y); // spiders and walkers
    public static void ShooterDie(float theta, float y) => EnemyAt("OB - shooter die", theta, y);
    public static void ShieldDie(float theta, float y) => EnemyAt("OB - shield die", theta, y); // every shield soldier
    public static void BreakerDie(float theta, float y) => EnemyAt("OB - breaker die", theta, y);
    public static void SpiderBite(float theta, float y) => EnemyAt("OB - spider bite", theta, y); // a spider / walker body hurts me (with Player Hit)
    public static void SpiderLeap(float theta, float y) => EnemyAt("OB - spider leap", theta, y); // up to a ceiling / a walker's jump
    public static void SpiderCling(float theta, float y) => EnemyAt("OB - spider cling", theta, y); // hanging under it
    public static void SpiderDrop(float theta, float y) => EnemyAt("OB - spider drop", theta, y); // lets go / a walker lands
    // my shot stopped or bounced back; +1.5 dB: it sat too far under the shot and hit sounds (mastered at -22 LUFS)
    public const float ShieldBlockDb = 1.5f;
    public static void ShieldBlock(float theta, float y) => EnemyAt("OB - shield block", theta, y, ShieldBlockDb);
    public static void ShieldTurn(float theta, float y) => EnemyAt("OB - shield turn", theta, y); // the shield flips side
    public static void ShieldAttack(float theta, float y) => EnemyAt("OB - shield attack", theta, y); // shove / contact hit
    public static void ShieldCharge(float theta, float y) => EnemyAt("OB - shield charge", theta, y); // wind-up start: 0.42 s tell, then the dash
    // The step's thud comes ShieldStepLead into the file (a joint whine first): played that long before the foot lands.
    // 3 dB down: a bit under my own footsteps at the default sliders.
    public const float ShieldStepLead = 0.11f;
    public static void ShieldStep(float theta, float y) => EnemyAt("OB - shield step", theta, y, -4f);
    public static void BossStep(float theta, float y) => EnemyAt("OB - boss step", theta, y);
    public static void BossDamage(float theta, float y) => EnemyAt("OB - boss damage hit", theta, y); // a shot hurts the ground boss / king spider
    // Boss death (ground boss / king spider): its own cry and the shared crack, 2D and 1 dB over the other enemy sounds.
    public static void BossDie(bool king)
    {
        PlayFile(king ? "OB - king spider die" : "OB - boss die", SoundSettings.Sfx, EnemyDb + 1f);
        PlayFile("OB - boss crack", SoundSettings.Sfx, EnemyDb + 1f);
    }
    // Missile n of a volley takes launch n and loop n (three of each: a volley never stacks the same pitch).
    public static void BossMissileLaunch(int n, float theta, float y) => EnemyAt("OB - boss missile launch", theta, y, 0f, 0f, n);
    public static int BossMissileLoop(int n, float theta, float y) => StartFly(null, false, "OB - boss missile loop", n, theta, y, 0.5f);
    public static void KingLapTell(float theta, float y) => EnemyAt("OB - king spider lap tell", theta, y, 0f, CueFloor);
    public static void KingLapCharge() => PlayFile("OB - king spider lap charge", SoundSettings.Sfx, EnemyDb); // the lap (2 s; its pan sweep is in the file)
    public static void KingClimb(float theta, float y) => EnemyAt("OB - king spider climb up", theta, y);
    public static void KingCling(float theta, float y) => EnemyAt("OB - king spider cling", theta, y);
    public static void KingDrop(float theta, float y) => EnemyAt("OB - king spider drop", theta, y);
    // Big shot n of three: start n, then loop n.
    public static int KingBigShot(int n, float theta, float y) => StartFly("OB - king spider big shot", true, "OB - king spider big shot loop", n, theta, y, 0f);
    // withStart false: the two-way shooter's second bolt (one start for the pair; its loop still waits for the start's end).
    // GameTuning.ShooterBoltDb on both start and loop (one gain keeps the hand-over seamless): small fry, under the other sounds.
    public static int ShooterBolt(float theta, float y, bool withStart) => StartFly("OB - shooter bolt start", withStart, "OB - shooter bolt loop", -1, theta, y, 0f, GameTuning.I.ShooterBoltDb);

    // Enemy shots in flight (shooter bolts, boss missiles, king spider big shots): a start sound and a seamless loop on two
    // sources that follow the shot (distance fade and pan as PlayFileAt, every frame). The loop starts sample-accurately
    // where the start's sound ends (the start files cross into their loop at the end) or, with no start, at once fading in
    // over fadeIn. StageController moves each shot's sound every frame (MoveFly); one not moved for a frame (the shot hit,
    // ran out or was cleared) fades out over FlyFadeOut. Paused while the game is not playing; FlyMax at once (the
    // farthest one makes way).
    const float FlyFadeOut = 0.04f, FlyLead = 0.03f; // FlyLead: scheduling margin (s) so start and loop line up exactly
    const int FlyMax = 10;
    class Fly { public int id, touched; public AudioSource start, loop; public float theta, y, fadeIn, db, outT = -1f; public double loopAt, pausedAt; }
    static readonly List<Fly> flies = new List<Fly>();
    static readonly Dictionary<AudioClip, float> soundEnd = new Dictionary<AudioClip, float>();
    static int flyIds;
    static bool fliesPaused;

    static int StartFly(string startName, bool playStart, string loopName, int pick, float theta, float y, float fadeIn, float db = 0f) // db: on top of EnemyDb
    {
        var loops = Set(loopName);
        if (loops.Length == 0) return 0;
        int n = Pick(loopName, loops, pick);
        var f = FreeFly(theta, y);
        double at = AudioSettings.dspTime + FlyLead;
        f.start.clip = null;
        var starts = startName != null ? Set(startName) : null;
        if (starts != null && starts.Length > 0)
        {
            var sc = starts[n % starts.Length];
            sc.LoadAudioData();
            if (playStart) { f.start.clip = sc; f.start.PlayScheduled(at); }
            at += SoundEnd(sc);
        }
        loops[n].LoadAudioData();
        f.loop.clip = loops[n];
        f.loop.PlayScheduled(at);
        f.id = ++flyIds; f.touched = Time.frameCount; f.theta = theta; f.y = y; f.fadeIn = fadeIn; f.db = db; f.outT = -1f; f.loopAt = at;
        SetFlyVolume(f);
        return f.id;
    }
    public static void MoveFly(int id, float theta, float y)
    {
        if (id == 0) return;
        foreach (var f in flies)
            if (f.id == id) { if (f.outT < 0f) { f.theta = theta; f.y = y; f.touched = Time.frameCount; } return; }
    }
    public static void StopFlies() // the stage is going away (retry, title)
    {
        foreach (var f in flies) { if (f.start != null) f.start.Stop(); if (f.loop != null) f.loop.Stop(); f.id = 0; }
    }

    static Fly FreeFly(float theta, float y)
    {
        Fly free = null, far = null;
        float farDist = -1f;
        foreach (var f in flies)
        {
            if (f.id == 0) { free = f; break; }
            float d = f.outT >= 0f ? float.MaxValue : PosDist(f.theta, f.y, out _); // one fading out goes first
            if (d > farDist) { farDist = d; far = f; }
        }
        if (free == null && flies.Count < FlyMax)
        {
            var go = Source().gameObject;
            free = new Fly { start = NewSource(go), loop = NewSource(go) };
            free.loop.loop = true;
            flies.Add(free);
        }
        if (free == null) { free = far; free.start.Stop(); free.loop.Stop(); }
        return free;
    }

    static void UpdateFlies(bool playing)
    {
        double now = AudioSettings.dspTime;
        if (!playing)
        {
            if (!fliesPaused)
                foreach (var f in flies)
                    if (f.id != 0)
                    {
                        f.pausedAt = now;
                        f.start.Pause();
                        if (now < f.loopAt) f.loop.Stop(); else f.loop.Pause(); // a loop still waiting is scheduled again on resume
                    }
            fliesPaused = true;
            return;
        }
        if (fliesPaused)
        {
            fliesPaused = false;
            foreach (var f in flies)
                if (f.id != 0)
                {
                    bool waiting = f.pausedAt < f.loopAt;
                    f.loopAt += now - f.pausedAt;
                    f.start.UnPause();
                    if (waiting) f.loop.PlayScheduled(f.loopAt); else f.loop.UnPause();
                    f.touched = Time.frameCount;
                }
        }
        foreach (var f in flies)
        {
            if (f.id == 0) continue;
            if (f.outT < 0f && f.touched < Time.frameCount - 1) f.outT = FlyFadeOut; // its shot is gone
            if (f.outT >= 0f && (f.outT -= Time.unscaledDeltaTime) <= 0f) { f.start.Stop(); f.loop.Stop(); f.id = 0; continue; }
            SetFlyVolume(f);
        }
    }
    static void SetFlyVolume(Fly f)
    {
        float fade = PosFade(PosDist(f.theta, f.y, out float pan));
        float k = Muted ? 0f : SoundSettings.Sfx / 100f * Db(EnemyDb + f.db) * fade;
        if (f.outT >= 0f) k *= f.outT / FlyFadeOut;
        f.start.volume = k;
        f.loop.volume = f.fadeIn > 0f ? k * Mathf.Clamp01((float)(AudioSettings.dspTime - f.loopAt) / f.fadeIn) : k;
        f.start.panStereo = f.loop.panStereo = pan;
    }

    // Seconds to the clip's last sample over -60 dBFS: a start file may end in silence after it has crossed into its loop
    // (-60 dB, not 0: the Vorbis import leaves a faint smear a couple of ms past the real end).
    static float SoundEnd(AudioClip c)
    {
        if (soundEnd.TryGetValue(c, out float t)) return t;
        t = c.length;
        var data = new float[c.samples * c.channels];
        if (c.GetData(data, 0))
        {
            int i = data.Length - 1;
            while (i > 0 && Mathf.Abs(data[i]) < 1e-3f) i--;
            t = (i / c.channels + 1) / (float)c.frequency;
        }
        return soundEnd[c] = t;
    }

    public static void Push() => Play(ref push, () => Tone(95, 70, 0.09f, Wave.Square, 0.05f), 5.4f);  // mirror scraping along
    public static void Bomb(float theta, float y) => Play(ref bomb, () => Tone(140, 40, 0.28f, Wave.Saw, 0.14f), 11.2f, theta, y);  // boss bomb hits a floor

    static float Db(float db) => Mathf.Pow(10f, db / 20f);

    // synthesised game sounds follow the SFX slider (0-100); gainDb: playback balance (the Tone gain also shapes the decay)
    static void Play(ref AudioClip clip, System.Func<float[]> make, float gainDb, float theta, float y)
    {
        var at = At(theta, y, 0f, out float scale);
        Play(ref clip, make, gainDb, scale, at);
    }
    static void Play(ref AudioClip clip, System.Func<float[]> make, float gainDb, float scale = 1f, AudioSource on = null)
    {
        int volume = SoundSettings.Sfx;
        if (Muted) return;
        if (clip == null)
        {
            var d = make();
            clip = AudioClip.Create("sfx", d.Length, 1, Rate, false);
            clip.SetData(d, 0);
        }
        (on != null ? on : Source()).PlayOneShot(clip, volume / 100f * Db(gainDb) * scale);
    }

    static AudioSource Source()
    {
        if (src == null)
        {
            var go = new GameObject("SoundFX");
            Object.DontDestroyOnLoad(go); // survives the restart (scene reload): the BGM keeps playing
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
        }
        return src;
    }

    static float[] Tone(float f0, float f1, float dur, Wave w, float gain)
    {
        var d = new float[Mathf.CeilToInt(dur * Rate)];
        AddTone(d, 0, f0, f1, dur, w, gain);
        return d;
    }

    // Exponential frequency and gain ramps, like the Web Audio oscillator + gain node.
    static void AddTone(float[] d, int offset, float f0, float f1, float dur, Wave w, float gain)
    {
        f1 = Mathf.Max(20f, f1);
        int n = Mathf.CeilToInt(dur * Rate);
        float phase = 0f;
        for (int i = 0; i < n && offset + i < d.Length; i++)
        {
            float k = i / (float)n;
            phase = (phase + f0 * Mathf.Pow(f1 / f0, k) / Rate) % 1f;
            float s = w == Wave.Square ? (phase < 0.5f ? 1f : -1f) : w == Wave.Saw ? 2f * phase - 1f : 2f * Mathf.Abs(2f * phase - 1f) - 1f;
            d[offset + i] += s * gain * Mathf.Pow(0.001f / gain, k);
        }
    }
}
