using System.Collections.Generic;
using UnityEngine;

// Graphics options (Settings > Graphics): resolution, frame limit, VSync. Saved in PlayerPrefs, applied at startup.
// Defaults = what a fresh install does: native-display resolution, no frame limit, VSync on.
public static class GraphicsSettings
{
    const string ResKey = "orbit_gfx_res", FpsKey = "orbit_gfx_fps", VsyncKey = "orbit_gfx_vsync";
    public static readonly int[] FpsOptions = { 30, 60, 120, 144, 240, -1 }; // -1 = unlimited

    public static List<Vector2Int> Resolutions = new List<Vector2Int>();
    public static Vector2Int Res { get; private set; }
    public static int Fps { get; private set; } = -1;
    public static bool VSync { get; private set; } = true;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        var set = new HashSet<Vector2Int>();
        foreach (var r in Screen.resolutions) set.Add(new Vector2Int(r.width, r.height));
        Res = new Vector2Int(Screen.width, Screen.height);
        set.Add(Res);
        Resolutions = new List<Vector2Int>(set);
        SortRes();

        Fps = PlayerPrefs.GetInt(FpsKey, -1);
        VSync = PlayerPrefs.GetInt(VsyncKey, 1) != 0;
        var s = PlayerPrefs.GetString(ResKey, "").Split('x');
        if (s.Length == 2 && int.TryParse(s[0], out int w) && int.TryParse(s[1], out int h) && w >= 320 && h >= 240)
        {
            Res = new Vector2Int(w, h);
            if (!Resolutions.Contains(Res)) { Resolutions.Add(Res); SortRes(); }
            ApplyRes();
        }
        ApplyRate();
    }

    static void SortRes() => Resolutions.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
    static void ApplyRate() { QualitySettings.vSyncCount = VSync ? 1 : 0; Application.targetFrameRate = Fps; }
    static void ApplyRes() => Screen.SetResolution(Res.x, Res.y, Screen.fullScreenMode);

    public static void StepRes(int d)
    {
        int i = Mathf.Clamp(Resolutions.IndexOf(Res) + d, 0, Resolutions.Count - 1);
        Res = Resolutions[i];
        PlayerPrefs.SetString(ResKey, Res.x + "x" + Res.y); PlayerPrefs.Save();
        ApplyRes();
    }

    public static void StepFps(int d)
    {
        int i = Mathf.Clamp(System.Array.IndexOf(FpsOptions, Fps) + d, 0, FpsOptions.Length - 1);
        Fps = FpsOptions[i];
        PlayerPrefs.SetInt(FpsKey, Fps); PlayerPrefs.Save();
        ApplyRate();
    }

    public static void SetVSync(bool on)
    {
        VSync = on;
        PlayerPrefs.SetInt(VsyncKey, on ? 1 : 0); PlayerPrefs.Save();
        ApplyRate();
    }

    // Options > APPLY: set all three at once (the values come from the window's pending choices).
    public static void Apply(Vector2Int res, int fps, bool vsync)
    {
        bool resChanged = res != Res;
        Res = res; Fps = fps; VSync = vsync;
        if (!Resolutions.Contains(Res)) { Resolutions.Add(Res); SortRes(); }
        PlayerPrefs.SetString(ResKey, Res.x + "x" + Res.y); PlayerPrefs.SetInt(FpsKey, Fps); PlayerPrefs.SetInt(VsyncKey, VSync ? 1 : 0); PlayerPrefs.Save();
        if (resChanged) ApplyRes();
        ApplyRate();
    }

    public static void ResetAll()
    {
        PlayerPrefs.DeleteKey(ResKey); PlayerPrefs.DeleteKey(FpsKey); PlayerPrefs.DeleteKey(VsyncKey); PlayerPrefs.Save();
        Fps = -1; VSync = true;
        ApplyRate();
        // The display's size. The web build has no display info (it threw or gave 0 x 0, so YES did nothing): there the
        // canvas keeps its size, which the browser decides anyway.
        var r = Vector2Int.zero;
        if (Application.platform != RuntimePlatform.WebGLPlayer)
            try { var d = Screen.mainWindowDisplayInfo; r = new Vector2Int(d.width, d.height); } catch (System.Exception) { }
        if (r.x < 320 || r.y < 240) r = new Vector2Int(Screen.currentResolution.width, Screen.currentResolution.height);
        if (r.x < 320 || r.y < 240 || Application.platform == RuntimePlatform.WebGLPlayer) r = new Vector2Int(Screen.width, Screen.height);
        Res = r;
        if (!Resolutions.Contains(Res)) { Resolutions.Add(Res); SortRes(); }
        if (Application.platform != RuntimePlatform.WebGLPlayer) ApplyRes();
    }
}
