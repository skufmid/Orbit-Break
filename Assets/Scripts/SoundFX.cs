using UnityEngine;

// Port of the HTML SoundFX: tones are synthesised into AudioClips at first use (no audio files).
public static class SoundFX
{
    public static bool Muted;

    enum Wave { Square, Saw, Triangle }
    const int Rate = 44100;
    static AudioSource src;
    static AudioClip shoot, jump, enemyHit, playerHit, exitOpened, waveClear, push, bomb, keyPicked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { src = null; shoot = jump = enemyHit = playerHit = exitOpened = waveClear = push = bomb = keyPicked = null; }

    public static void Shoot() => Play(ref shoot, () => Tone(320, 110, 0.22f, Wave.Saw, 0.12f));
    public static void Jump() => Play(ref jump, () => Tone(220, 520, 0.14f, Wave.Triangle, 0.11f));
    public static void EnemyHit() => Play(ref enemyHit, () => Tone(480, 140, 0.18f, Wave.Square, 0.13f));
    public static void PlayerHit() => Play(ref playerHit, () => Tone(170, 55, 0.32f, Wave.Saw, 0.18f));
    public static void Push() => Play(ref push, () => Tone(95, 70, 0.09f, Wave.Square, 0.05f));  // mirror scraping along
    public static void Bomb() => Play(ref bomb, () => Tone(140, 40, 0.28f, Wave.Saw, 0.14f));  // boss bomb hits a floor
    public static void ExitOpened() => Play(ref exitOpened, () => Arp(new[] { 523.25f, 659.25f, 783.99f }, 0.065f, 1.05f, 0.15f, 0.13f));
    public static void KeyPicked() => Play(ref keyPicked, () => Arp(new[] { 783.99f, 1046.5f, 1318.51f, 1567.98f }, 0.05f, 1.03f, 0.12f, 0.13f));
    public static void WaveClear() => Play(ref waveClear, () => Arp(new[] { 392f, 493.88f, 587.33f, 783.99f }, 0.08f, 1.02f, 0.18f, 0.11f));

    static void Play(ref AudioClip clip, System.Func<float[]> make)
    {
        if (Muted) return;
        if (src == null)
        {
            var go = new GameObject("SoundFX");
            Object.DontDestroyOnLoad(go);
            src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
        }
        if (clip == null)
        {
            var d = make();
            clip = AudioClip.Create("sfx", d.Length, 1, Rate, false);
            clip.SetData(d, 0);
        }
        src.PlayOneShot(clip);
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
