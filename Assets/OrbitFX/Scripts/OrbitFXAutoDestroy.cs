using UnityEngine;

namespace OrbitFXKit
{
    // Destroys a one-shot effect once all of its particle systems are finished.
    public class OrbitFXAutoDestroy : MonoBehaviour
    {
        public float minLifetime = 0.2f;
        public float maxLifetime = 12f;
        ParticleSystem[] systems;
        float age;

        void Awake() => systems = GetComponentsInChildren<ParticleSystem>(true);

        void Update()
        {
            age += Time.deltaTime;
            if (age < minLifetime) return;
            if (age < maxLifetime)
                foreach (var ps in systems)
                    if (ps != null && ps.IsAlive(false)) return;
            Destroy(gameObject);
        }
    }
}
