using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace OrbitFXKit
{
    // Dissolves every mesh renderer under this object (swaps in OrbitFX/Dissolve copies, restores the originals after DissolveIn).
    //   OrbitFXDissolve.On(go).DissolveOut(0.8f, () => ...);  // vanish
    //   OrbitFXDissolve.On(go).DissolveIn(0.6f);               // reappear, original materials back at the end
    public class OrbitFXDissolve : MonoBehaviour
    {
        [ColorUsage(true, true)] public Color edgeColor = new Color(0.4f, 3f, 1.2f, 1f);
        public float edgeWidth = 0.25f;
        public float cellSize = 0.12f;

        Renderer[] rends;
        Material[][] originals;
        readonly List<Material> temps = new List<Material>();
        Coroutine running;
        public bool Applied { get; private set; }
        public float Amount { get; private set; }

        public static OrbitFXDissolve On(GameObject go)
        {
            var d = go.GetComponent<OrbitFXDissolve>();
            return d != null ? d : go.AddComponent<OrbitFXDissolve>();
        }

        void Apply()
        {
            if (Applied) return;
            var list = new List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true)) if (!OrbitFX.IsEffectRenderer(r)) list.Add(r);
            rends = list.ToArray();
            originals = new Material[rends.Length][];
            for (int i = 0; i < rends.Length; i++)
            {
                originals[i] = rends[i].sharedMaterials;
                var mats = OrbitFX.MakeDissolveMaterials(rends[i]);
                foreach (var m in mats)
                {
                    m.SetColor("_EdgeColor", edgeColor);
                    m.SetFloat("_EdgeWidth", edgeWidth);
                    m.SetFloat("_CellSize", cellSize);
                }
                temps.AddRange(mats);
                rends[i].sharedMaterials = mats;
            }
            Applied = true;
        }

        public void SetAmount(float a)
        {
            Apply();
            Amount = a;
            foreach (var m in temps) if (m != null) m.SetFloat("_Dissolve", a);
        }

        public void Restore()
        {
            if (running != null) { StopCoroutine(running); running = null; }
            if (!Applied) return;
            for (int i = 0; i < rends.Length; i++) if (rends[i] != null) rends[i].sharedMaterials = originals[i];
            foreach (var m in temps) if (m != null) Destroy(m);
            temps.Clear();
            Applied = false;
            Amount = 0f;
        }

        public Coroutine DissolveOut(float duration, Action done = null) => Run(0f, 1f, duration, false, done);
        public Coroutine DissolveIn(float duration, Action done = null) => Run(1f, 0f, duration, true, done);

        Coroutine Run(float from, float to, float duration, bool restoreAtEnd, Action done)
        {
            if (running != null) StopCoroutine(running);
            running = StartCoroutine(Routine(from, to, duration, restoreAtEnd, done));
            return running;
        }

        IEnumerator Routine(float from, float to, float duration, bool restoreAtEnd, Action done)
        {
            SetAmount(from);
            for (float t = 0f; t < duration; t += Time.deltaTime)
            {
                SetAmount(Mathf.Lerp(from, to, t / duration));
                yield return null;
            }
            SetAmount(to);
            running = null;
            if (restoreAtEnd) Restore();
            done?.Invoke();
        }

        void OnDestroy()
        {
            foreach (var m in temps) if (m != null) Destroy(m);
        }
    }
}
