using UnityEngine;

// Sound options (Options > Sound): BGM / SFX / UI / footsteps volume (0-100) and "mute in background".
// Saved in PlayerPrefs; SoundFX reads the volumes when it plays. Defaults are the mockup's values.
public static class SoundSettings
{
    public const int DefBgm = 70, DefSfx = 85, DefUi = 60, DefFootsteps = 50;
    const string Key = "orbit_snd_";

    public static int Bgm { get; private set; } = DefBgm;
    public static int Sfx { get; private set; } = DefSfx;
    public static int Ui { get; private set; } = DefUi;
    public static int Footsteps { get; private set; } = DefFootsteps; // no footstep sounds yet: kept for when they exist
    public static bool MuteInBackground { get; private set; } = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        Bgm = PlayerPrefs.GetInt(Key + "bgm", DefBgm);
        Sfx = PlayerPrefs.GetInt(Key + "sfx", DefSfx);
        Ui = PlayerPrefs.GetInt(Key + "ui", DefUi);
        Footsteps = PlayerPrefs.GetInt(Key + "steps", DefFootsteps);
        MuteInBackground = PlayerPrefs.GetInt(Key + "mutebg", 1) != 0;
        Application.focusChanged -= OnFocus;
        Application.focusChanged += OnFocus;
    }

    static void OnFocus(bool focused) => AudioListener.volume = focused || !MuteInBackground ? 1f : 0f;

    public static void Set(int bgm, int sfx, int ui, int footsteps, bool muteInBackground)
    {
        Bgm = Mathf.Clamp(bgm, 0, 100); Sfx = Mathf.Clamp(sfx, 0, 100); Ui = Mathf.Clamp(ui, 0, 100);
        Footsteps = Mathf.Clamp(footsteps, 0, 100); MuteInBackground = muteInBackground;
        PlayerPrefs.SetInt(Key + "bgm", Bgm); PlayerPrefs.SetInt(Key + "sfx", Sfx); PlayerPrefs.SetInt(Key + "ui", Ui);
        PlayerPrefs.SetInt(Key + "steps", Footsteps); PlayerPrefs.SetInt(Key + "mutebg", MuteInBackground ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void ResetAll() => Set(DefBgm, DefSfx, DefUi, DefFootsteps, true);
}
