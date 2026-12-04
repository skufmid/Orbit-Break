using UnityEngine;

namespace OrbitFXKit
{
    // Put in an empty scene to watch every effect in a row (Tools > OrbitFX > Create Preview Object).
    public class OrbitFXPreview : MonoBehaviour
    {
        public string[] effects =
        {
            OrbitFX.DeathSpider, OrbitFX.DeathKingSpider, OrbitFX.DeathRanged, OrbitFX.DeathShieldGolem, OrbitFX.DeathBossDataCubes,
            OrbitFX.BossFootDust, OrbitFX.GunMuzzle, OrbitFX.GunHit, OrbitFX.EnemyProjectileHit,
            OrbitFX.DoorActivate, OrbitFX.DoorTeleport, OrbitFX.KeyAppear, OrbitFX.KeyPickup,
        };
        public float spacing = 4f, interval = 2.5f;
        float timer;
        int next;

        void Start()
        {
            OrbitFX.Spawn(OrbitFX.DoorActiveLoop, transform.position + Vector3.left * spacing * 2f, Quaternion.identity);
            OrbitFX.Spawn(OrbitFX.KeyIdle, transform.position + Vector3.left * spacing + Vector3.up, Quaternion.identity);
        }

        void Update()
        {
            timer -= Time.deltaTime;
            if (timer > 0f || effects.Length == 0) return;
            timer = interval;
            var pos = transform.position + Vector3.right * spacing * next;
            var fx = effects[next];
            bool surface = fx == OrbitFX.GunHit || fx == OrbitFX.EnemyProjectileHit || fx == OrbitFX.GunMuzzle;
            var rot = surface ? Quaternion.LookRotation(Vector3.back) : Quaternion.identity;
            if (surface) pos += Vector3.up;
            if (fx == OrbitFX.GunHit) OrbitFX.Spawn(fx, pos, rot, Color.HSVToRGB(Random.value, 0.8f, 1f));
            else OrbitFX.Spawn(fx, pos, rot);
            next = (next + 1) % effects.Length;
        }
    }
}
