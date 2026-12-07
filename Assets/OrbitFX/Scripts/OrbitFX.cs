using System.Collections.Generic;
using UnityEngine;

namespace OrbitFXKit
{
    // Entry point: spawns the effect prefabs in Resources/OrbitFX (made by Tools > OrbitFX > Build All Effects).
    //   OrbitFX.Spawn(OrbitFX.DeathSpider, position);
    //   OrbitFX.Spawn(OrbitFX.GunHit, point, Quaternion.LookRotation(normal), bulletColor);
    public static class OrbitFX
    {
        public const string DeathSpider = "Death_Spider", DeathKingSpider = "Death_KingSpider", DeathRanged = "Death_Ranged";
        public const string DeathShieldGolem = "Death_ShieldGolem", DeathBossDataCubes = "Death_Boss2_DataCubes";
        public const string BossFootDust = "Boss2_FootDust";
        public const string GunMuzzle = "Gun_Muzzle", GunHit = "Gun_Hit", EnemyProjectileHit = "EnemyProjectile_Hit";
        public const string DoorActivate = "Door_Activate", DoorActiveLoop = "Door_ActiveLoop", DoorTeleport = "Door_Teleport";
        public const string KeyAppear = "Key_Appear", KeyIdle = "Key_Idle", KeyPickup = "Key_Pickup";
        public const string PlatformBreak = "Platform_Break", KingTell = "KingSpider_Tell", KingCharge = "KingSpider_Charge";

        static readonly Dictionary<string, GameObject> cache = new Dictionary<string, GameObject>();
        static Material dissolveTemplate;

        // Parent of every spawned effect (the game clears it when a stage is rebuilt); null = scene root (preview scene).
        public static Transform Root;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { cache.Clear(); dissolveTemplate = null; Root = null; }

        public static GameObject Prefab(string name)
        {
            if (!cache.TryGetValue(name, out var p) || p == null)
            {
                p = Resources.Load<GameObject>("OrbitFX/" + name);
                if (p == null) Debug.LogWarning($"[OrbitFX] 이펙트 프리팹이 없습니다: Resources/OrbitFX/{name} (Tools > OrbitFX > Build All Effects)");
                cache[name] = p;
            }
            return p;
        }

        public static GameObject Spawn(string name, Vector3 pos) => Spawn(Prefab(name), pos, Quaternion.identity, 1f);
        public static GameObject Spawn(string name, Vector3 pos, Quaternion rot, float scale = 1f) => Spawn(Prefab(name), pos, rot, scale);
        public static GameObject Spawn(string name, Vector3 pos, Quaternion rot, Color tint, float scale = 1f) => Spawn(Prefab(name), pos, rot, tint, scale);

        public static GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot, float scale = 1f)
        {
            if (prefab == null) return null;
            var go = Object.Instantiate(prefab, pos, rot, Root); // world pos/rot kept
            go.name = prefab.name;
            if (!Mathf.Approximately(scale, 1f)) go.transform.localScale = prefab.transform.localScale * scale;
            return go;
        }

        public static GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot, Color tint, float scale = 1f)
        {
            var go = Spawn(prefab, pos, rot, scale);
            if (go != null && go.TryGetComponent<OrbitFXTint>(out var t)) t.SetColor(tint);
            return go;
        }

        // Template for dissolving meshes (Resources/OrbitFX/OrbitFX_DissolveTemplate.mat).
        public static Material DissolveTemplate
        {
            get
            {
                if (dissolveTemplate == null) dissolveTemplate = Resources.Load<Material>("OrbitFX/OrbitFX_DissolveTemplate");
                if (dissolveTemplate == null)
                {
                    var sh = Shader.Find("OrbitFX/Dissolve");
                    if (sh != null) dissolveTemplate = new Material(sh);
                }
                return dissolveTemplate;
            }
        }

        public static bool IsEffectRenderer(Renderer r) => r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer;

        // Dissolve copies of a renderer's materials that keep its texture and colour (URP _BaseMap/_BaseColor or _MainTex/_Color).
        public static Material[] MakeDissolveMaterials(Renderer r)
        {
            var tpl = DissolveTemplate;
            var src = r.sharedMaterials;
            var res = new Material[src.Length];
            for (int i = 0; i < src.Length; i++)
            {
                var m = new Material(tpl);
                var s = src[i];
                if (s != null)
                {
                    string texProp = s.HasProperty("_BaseMap") ? "_BaseMap" : s.HasProperty("_MainTex") ? "_MainTex" : null;
                    if (texProp != null && s.GetTexture(texProp) != null)
                    {
                        m.SetTexture("_MainTex", s.GetTexture(texProp));
                        m.SetTextureScale("_MainTex", s.GetTextureScale(texProp));
                        m.SetTextureOffset("_MainTex", s.GetTextureOffset(texProp));
                    }
                    Color c = s.HasProperty("_BaseColor") ? s.GetColor("_BaseColor") : s.HasProperty("_Color") ? s.GetColor("_Color") : Color.white;
                    c.a = 1f;
                    m.SetColor("_Color", c);
                    if (s.IsKeywordEnabled("_EMISSION") && s.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", s.GetColor("_EmissionColor"));
                }
                res[i] = m;
            }
            return res;
        }
    }
}
