using UnityEngine;

// Game-feel effects (Options > General), each can be turned off; all on by default. Saved in PlayerPrefs.
//   HitFlash      an enemy hit by my shot flashes white for a moment          (StageController.Feel)
//   HitSquash     an enemy hit squashes flat and springs back like jelly      (StageController.Feel)
//   PlayerSquash  the character stretches on a jump and squashes on landing   (PlayerController)
//   JumpDust      a puff of dust at the feet on a jump, a landing and a run   (PlayerController)
//   GunRecoil     the character's model kicks back a little on each shot (look only, the position is not moved)
public static class FeelSettings
{
    const string Key = "orbit_feel_";

    public static bool HitFlash { get; private set; } = true;
    public static bool HitSquash { get; private set; } = true;
    public static bool PlayerSquash { get; private set; } = true;
    public static bool JumpDust { get; private set; } = true;
    public static bool GunRecoil { get; private set; } = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        HitFlash = PlayerPrefs.GetInt(Key + "flash", 1) != 0;
        HitSquash = PlayerPrefs.GetInt(Key + "squash", 1) != 0;
        PlayerSquash = PlayerPrefs.GetInt(Key + "pquash", 1) != 0;
        JumpDust = PlayerPrefs.GetInt(Key + "dust", 1) != 0;
        GunRecoil = PlayerPrefs.GetInt(Key + "recoil", 1) != 0;
    }

    public static void Set(bool hitFlash, bool hitSquash, bool playerSquash, bool jumpDust, bool gunRecoil)
    {
        HitFlash = hitFlash; HitSquash = hitSquash; PlayerSquash = playerSquash; JumpDust = jumpDust; GunRecoil = gunRecoil;
        PlayerPrefs.SetInt(Key + "flash", hitFlash ? 1 : 0);
        PlayerPrefs.SetInt(Key + "squash", hitSquash ? 1 : 0);
        PlayerPrefs.SetInt(Key + "pquash", playerSquash ? 1 : 0);
        PlayerPrefs.SetInt(Key + "dust", jumpDust ? 1 : 0);
        PlayerPrefs.SetInt(Key + "recoil", gunRecoil ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void ResetAll() => Set(true, true, true, true, true);
}
