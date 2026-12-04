using UnityEngine;

namespace OrbitFXKit
{
    // Short light flash that fades to zero.
    [RequireComponent(typeof(Light))]
    public class OrbitFXLightFade : MonoBehaviour
    {
        public float duration = 0.4f;
        public float delay = 0f;
        Light lt;
        float start, t;

        void Awake() { lt = GetComponent<Light>(); start = lt.intensity; if (delay > 0f) lt.intensity = 0f; }

        void Update()
        {
            t += Time.deltaTime;
            float k = (t - delay) / Mathf.Max(0.01f, duration);
            if (k < 0f) return;
            lt.intensity = start * Mathf.Clamp01(1f - k) * Mathf.Clamp01(1f - k);
            if (k >= 1f) enabled = lt.enabled = false;
        }
    }
}
