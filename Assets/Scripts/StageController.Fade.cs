using System.Collections;
using UnityEngine;
using UnityEngine.UI;

// Stage change: the screen fades to black, the stage is swapped while it is black, then it fades back in over the
// start of the stage intro (IntroHoldTime is longer than the fade). The stage is frozen until the swap.
public partial class StageController
{
    const float StageFadeTime = 0.25f; // each way (seconds)
    bool stageFading;                  // true until the swap: Update keeps the old stage frozen
    Image stageFadeImg;

    void FadeToStage(System.Action swap)
    {
        if (stageFading) return;
        StartCoroutine(StageFade(swap));
    }

    IEnumerator StageFade(System.Action swap)
    {
        stageFading = true;
        if (stageFadeImg == null)
        {
            var go = new GameObject("StageFade", typeof(Canvas), typeof(Image));
            go.transform.SetParent(transform, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 99; // under GameUI (100): pause menu stays readable
            stageFadeImg = go.GetComponent<Image>();
            stageFadeImg.raycastTarget = false;
        }
        float t = 0f;
        while (t < StageFadeTime)
        {
            if (GameManager.Instance.State != GameState.Paused) t += Time.unscaledDeltaTime;
            stageFadeImg.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t / StageFadeTime));
            yield return null;
        }
        swap();
        stageFading = false;
        while (t > 0f)
        {
            if (GameManager.Instance.State != GameState.Paused) t -= Time.unscaledDeltaTime;
            stageFadeImg.color = new Color(0f, 0f, 0f, Mathf.Clamp01(t / StageFadeTime));
            yield return null;
        }
    }
}
