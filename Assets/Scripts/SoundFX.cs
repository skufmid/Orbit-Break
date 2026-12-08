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
    static AudioClip[] guns;
    static int lastGun = -1;
    static AudioClip shoot, jump, enemyHit, waveClear, push, bomb;
    static readonly Dictionary<string, AudioClip[]> files = new Dictionary<string, AudioClip[]>();
    static readonly Dictionary<string, int> lastFile = new Dictionary<string, int>();
    static int uiFrame = -1;
    static AudioSource[] shotLoops;
    static readonly bool[] shotLoopOn = new bool[2];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        src = bgm = bgmIntro = null; guns = null; lastGun = -1; shoot = jump = enemyHit = waveClear = push = bomb = null;
        files.Clear(); lastFile.Clear(); uiFrame = -1; shotLoops = null; shotLoopOn[0] = shotLoopOn[1] = false;
    }

    public static void Shoot() => Play(ref shoot, () => Tone(320, 110, 0.22f, Wave.Saw, 0.12f), 7.4f);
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

    // The player's shots in flight: OB - GUN_flying loop loops while one is out, plus a second copy (ShotLoopGap later)
    // while two or more are. Called every frame by GameManager, with 0 when not playing.
    const float ShotLoopGap = 0.08f;
    public static void UpdateShotLoop(int shots)
    {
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
        for (int i = 0; i < shotLoops.Length; i++)
        {
            var s = shotLoops[i];
            s.volume = Muted ? 0f : SoundSettings.Sfx / 100f * Db(-1.6f);
            bool on = shots > i;
            if (on == shotLoopOn[i]) continue;
            shotLoopOn[i] = on; // tracked here, not by isPlaying: a pending PlayDelayed must not be restarted every frame
            if (on) s.PlayDelayed(i * ShotLoopGap); else s.Stop();
        }
    }

    // Recorded effects (Resources/Audio). Game sounds follow the SFX slider, footsteps FOOTSTEPS, menu sounds UI SOUND.
    // gainDb: per-event balance on top of the slider, measured (loudest 400 ms RMS) so that at the default sliders the
    // gunshot sits near -21 dBFS, hits -21/-22, big moments -18..-20, jump/landing/footsteps/loop quieter, BGM ~6 dB under.
    public static void EnemyDamage() => PlayFile("OB - Enemy damage hit", SoundSettings.Sfx, 0.8f); // a shot hurts an enemy or the boss
    public static void PlayerHit(bool ownShot) => PlayFile(ownShot ? "OB - Self Shot Hit" : "OB - Player Hit", SoundSettings.Sfx, ownShot ? 0f : 1.4f);
    public static void PlayerDie() => PlayFile("OB - player die", SoundSettings.Sfx, 3.7f);
    public static void PlayerJump() => PlayFile("OB - player jump", SoundSettings.Sfx, -3.4f);
    public static void PlayerLand(bool high) => PlayFile(high ? "OB - player high landing" : "OB - player landing", SoundSettings.Sfx, high ? 7.8f : -6.6f);
    public static void Footstep() => PlayFile("OB - player footstep", SoundSettings.Footsteps, 0.7f);
    public static void WallHit() => PlayFile("OB - wall hit", SoundSettings.Sfx, 0.3f); // a player shot stopped by a wall
    public static void PlatformBreak(bool hammer) => PlayFile(hammer ? "OB - enemy hammer break" : "OB - platform break", SoundSettings.Sfx, hammer ? 2f : 0.8f);
    public static void KeyAppear() => PlayFile("OB - key appear", SoundSettings.Sfx, 5.5f) /* capped: peak -1 dBFS */;
    public static void KeyPicked() => PlayFile("OB - key pickup", SoundSettings.Sfx, 5.2f);
    public static void DoorOpen() => PlayFile("OB - door open", SoundSettings.Sfx, 5.8f);
    public static void Teleport() => PlayFile("OB - teleport", SoundSettings.Sfx, 1.9f);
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

    // Plays "<name>", "<name> 2", "<name> 3"... (as many as exist), one at random, never the same one twice in a row.
    static void PlayFile(string name, int volume, float gainDb)
    {
        if (Muted) return;
        if (!files.TryGetValue(name, out var set))
        {
            var list = new List<AudioClip>();
            for (var c = Resources.Load<AudioClip>("Audio/" + name); c != null; c = Resources.Load<AudioClip>($"Audio/{name} {list.Count + 1}"))
                list.Add(c);
            if (list.Count == 0) Debug.LogWarning($"[SoundFX] Missing clip Resources/Audio/{name}");
            files[name] = set = list.ToArray();
        }
        if (set.Length == 0) return;
        int last = lastFile.TryGetValue(name, out var l) ? l : -1, n = 0;
        if (set.Length > 1)
        {
            n = Random.Range(0, last < 0 ? set.Length : set.Length - 1);
            if (last >= 0 && n >= last) n++; // skip the last one
        }
        lastFile[name] = n;
        Source().PlayOneShot(set[n], volume / 100f * Db(gainDb));
    }

    public static void Jump() => Play(ref jump, () => Tone(220, 520, 0.14f, Wave.Triangle, 0.11f), 8.1f); // the boss's jump
    public static void EnemyHit() => Play(ref enemyHit, () => Tone(480, 140, 0.18f, Wave.Square, 0.13f), 4f); // shield reflect / shove
    public static void Push() => Play(ref push, () => Tone(95, 70, 0.09f, Wave.Square, 0.05f), 5.4f);  // mirror scraping along
    public static void Bomb() => Play(ref bomb, () => Tone(140, 40, 0.28f, Wave.Saw, 0.14f), 11.2f);  // boss bomb hits a floor
    public static void WaveClear() => Play(ref waveClear, () => Arp(new[] { 392f, 493.88f, 587.33f, 783.99f }, 0.08f, 1.02f, 0.18f, 0.11f), 11.5f);

    static float Db(float db) => Mathf.Pow(10f, db / 20f);

    // synthesised game sounds follow the SFX slider (0-100); gainDb: playback balance (the Tone gain also shapes the decay)
    static void Play(ref AudioClip clip, System.Func<float[]> make, float gainDb)
    {
        int volume = SoundSettings.Sfx;
        if (Muted) return;
        if (clip == null)
        {
            var d = make();
            clip = AudioClip.Create("sfx", d.Length, 1, Rate, false);
            clip.SetData(d, 0);
        }
        Source().PlayOneShot(clip, volume / 100f * Db(gainDb));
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

    static float[] Arp(float[] notes, float step, float endMul, float dur, float gain)
    {
        var d = new float[Mathf.CeilToInt((step * (notes.Length - 1) + dur) * Rate)];
        for (int i = 0; i < notes.Length; i++) AddTone(d, Mathf.RoundToInt(i * step * Rate), notes[i], notes[i] * endMul, dur, Wave.Triangle, gain);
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
