using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OrbitFXKit
{
    // Key look: dissolves in with an appear burst (Key_Appear), then glows orange with an emissive noise pattern crawling
    // over it, keeps a soft idle aura (Key_Idle) and can spin. Pickup() spawns Key_Pickup (pillar + curling burst).
    public class OrbitFXKey : MonoBehaviour
    {
        public bool appearOnEnable = true;
        public float appearDelay = 0.3f, appearDuration = 0.8f;
        public bool spawnIdleAura = true;
        public float spinSpeed = 0f;                 // deg/s around world up (0 = the game rotates it itself)
        [ColorUsage(true, true)] public Color emission = new Color(2.2f, 0.9f, 0.15f, 1f);
        [ColorUsage(true, true)] public Color edgeColor = new Color(4f, 1.6f, 0.3f, 1f);
        public float cellSize = 0.045f;
        public float flowSpeed = 0.8f, flowStrength = 0.8f, pulseSpeed = 3f, pulseAmount = 0.35f;
        public string[] skipRenderers = { "Aura" };  // halo meshes that keep their own material
        public bool destroyOnPickup = true;

        readonly List<Material> mats = new List<Material>();
        float dissolve;
        GameObject idle;
        bool picked;

        void Awake()
        {
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                if (OrbitFX.IsEffectRenderer(r) || System.Array.IndexOf(skipRenderers, r.name) >= 0) continue;
                var m = OrbitFX.MakeDissolveMaterials(r);
                foreach (var x in m)
                {
                    x.SetColor("_EdgeColor", edgeColor);
                    x.SetFloat("_FlowSpeed", flowSpeed);
                    x.SetFloat("_FlowStrength", flowStrength);
                    x.SetFloat("_CellSize", cellSize);
                }
                r.sharedMaterials = m;
                mats.AddRange(m);
            }
        }

        void OnEnable()
        {
            picked = false;
            if (appearOnEnable) StartCoroutine(Appear());
            else { dissolve = 0f; StartIdle(); }
        }

        IEnumerator Appear()
        {
            OrbitFX.Spawn(OrbitFX.KeyAppear, transform.position);
            dissolve = 1f;
            Push();
            yield return new WaitForSeconds(appearDelay);
            for (float t = 0f; t < appearDuration; t += Time.deltaTime)
            {
                dissolve = 1f - t / appearDuration;
                yield return null;
            }
            dissolve = 0f;
            StartIdle();
        }

        void StartIdle()
        {
            if (!spawnIdleAura || idle != null) return;
            var p = OrbitFX.Prefab(OrbitFX.KeyIdle);
            if (p != null) { idle = Instantiate(p, transform.position, Quaternion.identity, transform); idle.name = p.name; }
        }

        void Update()
        {
            if (spinSpeed != 0f) transform.Rotate(0f, spinSpeed * Time.deltaTime, 0f, Space.World);
            if (idle != null) idle.transform.rotation = Quaternion.identity; // aura stays upright while the key spins
            Push();
        }

        void Push()
        {
            float p = 1f + Mathf.Sin(Time.time * pulseSpeed) * pulseAmount;
            foreach (var m in mats)
            {
                if (m == null) continue;
                m.SetFloat("_Dissolve", dissolve);
                m.SetColor("_EmissionColor", emission * p);
            }
        }

        public void Pickup()
        {
            if (picked) return;
            picked = true;
            OrbitFX.Spawn(OrbitFX.KeyPickup, transform.position);
            if (destroyOnPickup) Destroy(gameObject); else gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            foreach (var m in mats) if (m != null) Destroy(m);
        }
    }
}
