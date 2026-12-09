using UnityEngine;

// Web build only: hooks Plugins/WebGL/WebFullscreenEsc.jslib, so Esc in fullscreen opens the pause menu instead of the
// browser leaving fullscreen (hold Esc to leave it). Nothing in the editor or other builds.
public static class WebFullscreen
{
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void WebFullscreenEsc_Init();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() => WebFullscreenEsc_Init();
#endif
}
