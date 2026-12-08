using UnityEngine;

// Port of the HTML SoundFX: tones are synthesised into AudioClips at first use. Exceptions from Resources/Audio:
// the BGM (OB - Intro once, then OB - Main theme looping; never restarted by stage changes or a retry) and the player's
// gunshot (one of OB - GUN1..5 at random, never the same one twice in a row).
public static class SoundFX
{
    public static bool Muted;

    enum Wave { Square, Saw, Triangle }
    const int Rate = 44100;
    static AudioSource src, bgm, bgmIntro;
    static AudioClip[] guns;
    static int lastGun = -1;
    static AudioClip shoot, jump, enemyHit, playerHit, exitOpened, waveClear, push, bomb, keyPicked, click;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { src = bgm = bgmIntro = null; guns = null; lastGun = -1; shoot = jump = enemyHit = playerHit = exitOpened = waveClear = push = bomb = keyPicked = null; click = null; }

    public static void Shoot() => Play(ref shoot, () => Tone(320, 110, 0.22f, Wave.Saw, 0.12f));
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

    public static void UiClick() => Play(ref click, () => Tone(900, 600, 0.05f, Wave.Square, 0.06f), SoundSettings.Ui); // menu button click
    public static void Jump() => Play(ref jump, () => Tone(220, 520, 0.14f, Wave.Triangle, 0.11f));
    public static void EnemyHit() => Play(ref enemyHit, () => Tone(480, 140, 0.18f, Wave.Square, 0.13f));
    public static void PlayerHit() => Play(ref playerHit, () => Tone(170, 55, 0.32f, Wave.Saw, 0.18f));
    public static void Push() => Play(ref push, () => Tone(95, 70, 0.09f, Wave.Square, 0.05f));  // mirror scraping along
    public static void Bomb() => Play(ref bomb, () => Tone(140, 40, 0.28f, Wave.Saw, 0.14f));  // boss bomb hits a floor
    public static void ExitOpened() => Play(ref exitOpened, () => Arp(new[] { 523.25f, 659.25f, 783.99f }, 0.065f, 1.05f, 0.15f, 0.13f));
    public static void KeyPicked() => Play(ref keyPicked, () => Arp(new[] { 783.99f, 1046.5f, 1318.51f, 1567.98f }, 0.05f, 1.03f, 0.12f, 0.13f));
    public static void WaveClear() => Play(ref waveClear, () => Arp(new[] { 392f, 493.88f, 587.33f, 783.99f }, 0.08f, 1.02f, 0.18f, 0.11f));

    // volume: the Options slider it follows (0-100); game sounds use SFX, menu clicks UI SOUND
    static void Play(ref AudioClip clip, System.Func<float[]> make) => Play(ref clip, make, SoundSettings.Sfx);
    static void Play(ref AudioClip clip, System.Func<float[]> make, int volume)
    {
        if (Muted) return;
        if (clip == null)
        {
            var d = make();
            clip = AudioClip.Create("sfx", d.Length, 1, Rate, false);
            clip.SetData(d, 0);
        }
        Source().PlayOneShot(clip, volume / 100f);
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
