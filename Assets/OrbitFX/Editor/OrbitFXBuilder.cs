using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using MMC = UnityEngine.ParticleSystem.MinMaxCurve;

namespace OrbitFXKit.EditorTools
{
    // Builds every OrbitFX effect (textures, materials, prefabs) into <OrbitFX folder>/Resources/OrbitFX.
    // Runs by itself the first time the kit is imported into a project (no prefabs yet); re-run from Tools > OrbitFX.
    // Fire / smoke / dust use the Particle Pack's SmokePuff flipbook and Twinkle star when the pack is in the project
    // (copied into OrbitFX/Textures so the kit stays self-contained); otherwise procedural stand-ins are drawn.
    [InitializeOnLoad]
    public static class OrbitFXBuilder
    {
        static OrbitFXBuilder() { EditorApplication.delayCall += AutoBuild; }

        static string Root
        {
            get
            {
                foreach (var g in AssetDatabase.FindAssets("OrbitFXBuilder t:MonoScript"))
                {
                    var p = AssetDatabase.GUIDToAssetPath(g);
                    if (p.EndsWith("/Editor/OrbitFXBuilder.cs")) return p.Substring(0, p.Length - "/Editor/OrbitFXBuilder.cs".Length);
                }
                return "Assets/OrbitFX";
            }
        }
        static string Tex => Root + "/Textures";
        static string Mats => Root + "/Materials";
        static string Out => Root + "/Resources/OrbitFX";

        static void AutoBuild()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (EditorApplication.isCompiling || EditorApplication.isUpdating) { EditorApplication.delayCall += AutoBuild; return; }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(Out + "/Key_Pickup.prefab") != null) return;
            if (Shader.Find("OrbitFX/Particle") == null) { EditorApplication.delayCall += AutoBuild; return; }
            BuildAll();
        }

        // ------------------------------------------------------------------ menu

        [MenuItem("Tools/OrbitFX/Build All Effects")]
        public static void BuildAll()
        {
            Folder(Root, "Textures"); Folder(Root, "Materials"); Folder(Root, "Resources"); Folder(Root + "/Resources", "OrbitFX");
            MakeTextures();
            MakeMaterials();
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

            FireExplosion("Death_Spider", 1f, 1f, C(1f, 0.55f, 0.15f));
            FireExplosion("Death_KingSpider", 2f, 1.8f, C(1f, 0.45f, 0.1f));
            FireExplosion("Death_Ranged", 1.1f, 1.1f, C(1f, 0.35f, 0.25f));
            ShieldGolemShatter();
            BossDataCubes();
            BossFootDust();
            GunMuzzle();
            GunHit();
            EnemyProjectileHit();
            DoorActivate();
            DoorActiveLoop();
            DoorTeleport();
            KeyAppear();
            KeyIdle();
            KeyPickup();
            GameExtras();

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[OrbitFX] 이펙트 생성 완료: " + Out);
        }

        [MenuItem("Tools/OrbitFX/Create Preview Object")]
        static void CreatePreview()
        {
            var go = new GameObject("OrbitFX Preview");
            go.AddComponent<OrbitFXPreview>();
            Undo.RegisterCreatedObjectUndo(go, "OrbitFX Preview");
            Selection.activeGameObject = go;
        }

        [MenuItem("Tools/OrbitFX/Export .unitypackage...")]
        static void ExportMenu()
        {
            var path = EditorUtility.SaveFilePanel("OrbitFX 내보내기", System.Environment.GetFolderPath(System.Environment.SpecialFolder.Desktop), "OrbitFX", "unitypackage");
            if (!string.IsNullOrEmpty(path)) ExportTo(path);
        }

        public static void ExportTo(string path)
        {
            AssetDatabase.ExportPackage(Root, path, ExportPackageOptions.Recurse);
            Debug.Log("[OrbitFX] 패키지 내보냄: " + path);
        }

        // ------------------------------------------------------------------ textures

        static Texture2D tGlow, tRing, tSquare, tDigits, tSmoke, tTwinkle;
        static bool smokeIsSheet;

        static void MakeTextures()
        {
            tGlow = Png("OrbitFX_Glow", 64, (x, y) => { float r = Mathf.Clamp01(Mathf.Sqrt(x * x + y * y)); return Mathf.Pow(1f - r, 2.2f); });
            tRing = Png("OrbitFX_Ring", 128, (x, y) => { float r = Mathf.Sqrt(x * x + y * y); float a = Mathf.Exp(-Mathf.Pow((r - 0.78f) / 0.07f, 2f)); return Mathf.Clamp01(a + Mathf.Clamp01(0.78f - r) * 0.15f) * (r < 1f ? 1f : 0f); });
            tSquare = Png("OrbitFX_Square", 32, (x, y) => { float m = Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)); return Mathf.Clamp01((0.95f - m) / 0.15f); });
            tDigits = DigitAtlas("OrbitFX_Digits");

            const string pack = "Assets/UnityTechnologies/ParticlePack/EffectExamples/";
            tSmoke = CopyFromPack(pack + "Misc Effects/Textures/SmokePuff.png", "OrbitFX_SmokeSheet");
            smokeIsSheet = tSmoke != null;
            if (tSmoke == null)
                tSmoke = Png("OrbitFX_Smoke", 128, (x, y) => { float r = Mathf.Clamp01(Mathf.Sqrt(x * x + y * y)); return Mathf.Pow(1f - r, 1.5f) * (0.55f + 0.45f * Fbm(x * 3f + 7f, y * 3f + 3f)); });
            tTwinkle = CopyFromPack(pack + "Smoke & Steam Effects/Textures/Twinkle.png", "OrbitFX_Twinkle") ?? tGlow;
        }

        static Texture2D CopyFromPack(string src, string name)
        {
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(src) == null)
            {
                var existing = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/{name}.png"); // copied earlier (pack removed since)
                return existing;
            }
            string dst = $"{Tex}/{name}.png";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(dst) == null) AssetDatabase.CopyAsset(src, dst);
            var imp = (TextureImporter)AssetImporter.GetAtPath(dst);
            imp.textureType = TextureImporterType.Default;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.maxTextureSize = 1024;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(dst);
        }

        delegate float AlphaFn(float x, float y); // x, y in -1..1

        static Texture2D Png(string name, int size, AlphaFn fn)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var px = new Color[size * size];
            for (int j = 0; j < size; j++)
                for (int i = 0; i < size; i++)
                {
                    float x = (i + 0.5f) / size * 2f - 1f, y = (j + 0.5f) / size * 2f - 1f;
                    px[j * size + i] = new Color(1f, 1f, 1f, Mathf.Clamp01(fn(x, y)));
                }
            t.SetPixels(px);
            return SavePng(t, name);
        }

        // 4x4 atlas of 5x7 pixel hex digits 0-9 A-F (white, glyph in alpha). Row 0 at the top.
        static readonly int[][] Font =
        {
            new[]{0x0E,0x11,0x13,0x15,0x19,0x11,0x0E}, new[]{0x04,0x0C,0x04,0x04,0x04,0x04,0x0E}, new[]{0x0E,0x11,0x01,0x02,0x04,0x08,0x1F}, new[]{0x1F,0x02,0x04,0x02,0x01,0x11,0x0E},
            new[]{0x02,0x06,0x0A,0x12,0x1F,0x02,0x02}, new[]{0x1F,0x10,0x1E,0x01,0x01,0x11,0x0E}, new[]{0x06,0x08,0x10,0x1E,0x11,0x11,0x0E}, new[]{0x1F,0x01,0x02,0x04,0x08,0x08,0x08},
            new[]{0x0E,0x11,0x11,0x0E,0x11,0x11,0x0E}, new[]{0x0E,0x11,0x11,0x0F,0x01,0x02,0x0C}, new[]{0x0E,0x11,0x11,0x1F,0x11,0x11,0x11}, new[]{0x1E,0x11,0x11,0x1E,0x11,0x11,0x1E},
            new[]{0x0E,0x11,0x10,0x10,0x10,0x11,0x0E}, new[]{0x1C,0x12,0x11,0x11,0x11,0x12,0x1C}, new[]{0x1F,0x10,0x10,0x1E,0x10,0x10,0x1F}, new[]{0x1F,0x10,0x10,0x1E,0x10,0x10,0x10},
        };

        static Texture2D DigitAtlas(string name)
        {
            const int cell = 32, size = cell * 4, px = 4; // 5x7 glyph at 4 px per dot = 20x28, centred in 32x32
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var cols = new Color[size * size];
            for (int k = 0; k < cols.Length; k++) cols[k] = new Color(1f, 1f, 1f, 0f);
            for (int d = 0; d < 16; d++)
            {
                int cx = d % 4, cy = 3 - d / 4; // texture rows go bottom-up; digit 0 in the top-left cell
                for (int row = 0; row < 7; row++)
                    for (int c = 0; c < 5; c++)
                    {
                        if ((Font[d][row] & (0x10 >> c)) == 0) continue;
                        for (int yy = 0; yy < px; yy++)
                            for (int xx = 0; xx < px; xx++)
                            {
                                int X = cx * cell + 6 + c * px + xx;
                                int Y = cy * cell + 2 + (6 - row) * px + yy;
                                cols[Y * size + X] = Color.white;
                            }
                    }
            }
            t.SetPixels(cols);
            return SavePng(t, name, FilterMode.Bilinear);
        }

        static Texture2D SavePng(Texture2D t, string name, FilterMode filter = FilterMode.Bilinear)
        {
            string path = $"{Tex}/{name}.png";
            File.WriteAllBytes(path, t.EncodeToPNG());
            Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType = TextureImporterType.Default;
            imp.alphaSource = TextureImporterAlphaSource.FromInput;
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.filterMode = filter;
            imp.mipmapEnabled = true;
            imp.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        static float Hash(int x, int y) { unchecked { int h = x * 374761393 + y * 668265263; h = (h ^ (h >> 13)) * 1274126177; return ((h ^ (h >> 16)) & 0xffff) / 65535f; } }
        static float VNoise(float x, float y)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi; fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
            return Mathf.Lerp(Mathf.Lerp(Hash(xi, yi), Hash(xi + 1, yi), fx), Mathf.Lerp(Hash(xi, yi + 1), Hash(xi + 1, yi + 1), fx), fy);
        }
        static float Fbm(float x, float y) { float s = 0, a = 0.5f; for (int o = 0; o < 4; o++) { s += VNoise(x, y) * a; x *= 2; y *= 2; a *= 0.5f; } return s / 0.9375f; }

        // ------------------------------------------------------------------ materials

        static Material mGlow, mSpark, mFire, mSmoke, mRing, mSquare, mDigit, mCubeStone, mCubeGlow, mTrail, mTwinkle;

        static void MakeMaterials()
        {
            mGlow = Mat("OrbitFX_Glow_Add", tGlow, true, 1.6f);
            mSpark = Mat("OrbitFX_Spark_Add", tGlow, true, 3f);
            mFire = Mat("OrbitFX_Fire_Add", tSmoke, true, 1.8f);
            mSmoke = Mat("OrbitFX_Smoke_Alpha", tSmoke, false, 1f);
            mRing = Mat("OrbitFX_Ring_Add", tRing, true, 2f);
            mSquare = Mat("OrbitFX_Square_Add", tSquare, true, 2.5f);
            mDigit = Mat("OrbitFX_Digit_Add", tDigits, true, 2.5f);
            mTwinkle = Mat("OrbitFX_Twinkle_Add", tTwinkle, true, 2.5f);
            mCubeStone = Mat("OrbitFX_Cube_Lit", null, false, 1f, zwrite: true, lit: true);
            mCubeGlow = Mat("OrbitFX_Cube_Add", null, true, 2.5f, lit: true);
            mTrail = Mat("OrbitFX_Trail_Add", tGlow, true, 2.5f);

            var dis = MatAt(Out + "/OrbitFX_DissolveTemplate.mat", Shader.Find("OrbitFX/Dissolve"));
            dis.SetTexture("_DigitTex", tDigits);
            EditorUtility.SetDirty(dis);
        }

        static Material Mat(string name, Texture tex, bool additive, float tint, bool zwrite = false, bool lit = false)
        {
            var m = MatAt($"{Mats}/{name}.mat", Shader.Find("OrbitFX/Particle"));
            m.mainTexture = tex;
            m.SetColor("_TintColor", new Color(tint, tint, tint, 1f));
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", additive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", zwrite ? 1f : 0f);
            m.SetFloat("_Lit", lit ? 1f : 0f);
            m.renderQueue = zwrite ? 2450 : 3000;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material MatAt(string path, Shader sh)
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(sh); AssetDatabase.CreateAsset(m, path); }
            else m.shader = sh;
            return m;
        }

        // ------------------------------------------------------------------ particle helpers

        static Mesh cube;
        static Color C(float r, float g, float b, float a = 1f) => new Color(r, g, b, a);
        static MMC R(float a, float b) => new MMC(a, b);
        const float TAU = Mathf.PI * 2f;

        static GameObject NewRoot(string name, bool oneShot = true)
        {
            var go = new GameObject(name);
            if (oneShot) go.AddComponent<OrbitFXAutoDestroy>();
            return go;
        }

        static GameObject Save(GameObject go)
        {
            var asset = PrefabUtility.SaveAsPrefabAsset(go, $"{Out}/{go.name}.prefab");
            Object.DestroyImmediate(go);
            return asset;
        }

        static ParticleSystem PS(Transform parent, string name, Material mat, float duration = 1f, bool loop = false, bool local = false, Vector3 pos = default)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var m = ps.main;
            m.duration = duration; m.loop = loop; m.playOnAwake = true;
            m.startSpeed = 0f; m.startLifetime = 1f; m.startSize = 1f; m.startColor = Color.white;
            m.maxParticles = 500;
            m.simulationSpace = local ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
            m.scalingMode = ParticleSystemScalingMode.Hierarchy;
            var e = ps.emission; e.rateOverTime = 0f;
            var s = ps.shape; s.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            r.maxParticleSize = 5f;
            return ps;
        }

        static void Burst(ParticleSystem ps, int n, float t = 0f)
        {
            var e = ps.emission; e.enabled = true;
            var arr = new ParticleSystem.Burst[e.burstCount + 1];
            e.GetBursts(arr);
            arr[arr.Length - 1] = new ParticleSystem.Burst(t, (short)Mathf.Max(1, n));
            e.SetBursts(arr);
        }
        static void Rate(ParticleSystem ps, float perSec) { var e = ps.emission; e.enabled = true; e.rateOverTime = perSec; }

        static void Main(ParticleSystem ps, MMC life, MMC speed, MMC size, Color color, float gravity = 0f)
        {
            var m = ps.main; m.startLifetime = life; m.startSpeed = speed; m.startSize = size; m.startColor = color; m.gravityModifier = gravity;
        }
        static void Colors(ParticleSystem ps, Color a, Color b) { var m = ps.main; m.startColor = new ParticleSystem.MinMaxGradient(a, b); }
        static void RandRot(ParticleSystem ps) { var m = ps.main; m.startRotation = R(0f, TAU); }

        static Gradient G(params (float t, Color c)[] k)
        {
            var g = new Gradient();
            var ck = new GradientColorKey[k.Length]; var ak = new GradientAlphaKey[k.Length];
            for (int i = 0; i < k.Length; i++) { ck[i] = new GradientColorKey(new Color(k[i].c.r, k[i].c.g, k[i].c.b), k[i].t); ak[i] = new GradientAlphaKey(k[i].c.a, k[i].t); }
            g.SetKeys(ck, ak);
            return g;
        }
        static void Col(ParticleSystem ps, Gradient g) { var c = ps.colorOverLifetime; c.enabled = true; c.color = new ParticleSystem.MinMaxGradient(g); }
        static void Fade(ParticleSystem ps, float inT = 0f, float outT = 0.6f) =>
            Col(ps, inT > 0f ? G((0f, C(1, 1, 1, 0)), (inT, C(1, 1, 1, 1)), (outT, C(1, 1, 1, 1)), (1f, C(1, 1, 1, 0))) : G((0f, C(1, 1, 1, 1)), (outT, C(1, 1, 1, 1)), (1f, C(1, 1, 1, 0))));

        static AnimationCurve K(params float[] tv)
        {
            var keys = new Keyframe[tv.Length / 2];
            for (int i = 0; i < keys.Length; i++) keys[i] = new Keyframe(tv[i * 2], tv[i * 2 + 1]);
            var c = new AnimationCurve(keys);
            for (int i = 0; i < keys.Length; i++) c.SmoothTangents(i, 0f);
            return c;
        }
        static void Size(ParticleSystem ps, params float[] tv) { var s = ps.sizeOverLifetime; s.enabled = true; s.size = new MMC(1f, K(tv)); }
        static void Drag(ParticleSystem ps, float d)
        {
            var l = ps.limitVelocityOverLifetime; l.enabled = true;
            l.limit = new MMC(1000f); l.drag = new MMC(d);
            l.multiplyDragByParticleSize = false; l.multiplyDragByParticleVelocity = false;
        }
        static void Spin(ParticleSystem ps, float a, float b) { var r = ps.rotationOverLifetime; r.enabled = true; r.z = R(a, b); }
        static void Noise(ParticleSystem ps, float strength, float freq = 1f) { var n = ps.noise; n.enabled = true; n.strength = strength; n.frequency = freq; n.scrollSpeed = 0.5f; n.quality = ParticleSystemNoiseQuality.Medium; }

        static ParticleSystem.ShapeModule Shape(ParticleSystem ps, ParticleSystemShapeType t, float radius = 0f, float angle = 0f, Vector3 rot = default, float thickness = 1f)
        {
            var s = ps.shape; s.enabled = true; s.shapeType = t;
            s.radius = Mathf.Max(radius, 0.0001f); s.angle = angle; s.rotation = rot; s.radiusThickness = thickness;
            return s;
        }
        static void Box(ParticleSystem ps, Vector3 size, Vector3 pos = default)
        {
            var s = ps.shape; s.enabled = true; s.shapeType = ParticleSystemShapeType.Box; s.scale = size; s.position = pos;
        }
        static readonly Vector3 Flat = new Vector3(-90f, 0f, 0f); // circle/cone shapes lie in XY / point +Z; this makes them horizontal / point up

        // All linear and orbital velocity curves in one mode (two constants), as the module requires.
        static void Vel(ParticleSystem ps, bool world, Vector2 x = default, Vector2 y = default, Vector2 z = default, Vector2 orbX = default, Vector2 orbY = default, Vector2 orbZ = default, Vector2 radial = default)
        {
            var v = ps.velocityOverLifetime; v.enabled = true;
            v.space = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            v.x = R(x.x, x.y); v.y = R(y.x, y.y); v.z = R(z.x, z.y);
            v.orbitalX = R(orbX.x, orbX.y); v.orbitalY = R(orbY.x, orbY.y); v.orbitalZ = R(orbZ.x, orbZ.y);
            v.radial = R(radial.x, radial.y);
        }

        static void Stretch(ParticleSystem ps, float vel, float len = 1f)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.renderMode = ParticleSystemRenderMode.Stretch; r.velocityScale = vel; r.lengthScale = len;
        }
        static void Mode(ParticleSystem ps, ParticleSystemRenderMode mode, ParticleSystemRenderSpace align = ParticleSystemRenderSpace.View)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>(); r.renderMode = mode; r.alignment = align;
        }
        static void Fudge(ParticleSystem ps, float f) => ps.GetComponent<ParticleSystemRenderer>().sortingFudge = f;

        static void Cubes(ParticleSystem ps, float spin)
        {
            var r = ps.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Mesh; r.mesh = cube; r.alignment = ParticleSystemRenderSpace.World;
            var m = ps.main; m.startRotation3D = true; m.startRotationX = R(0, TAU); m.startRotationY = R(0, TAU); m.startRotationZ = R(0, TAU);
            var ro = ps.rotationOverLifetime; ro.enabled = true; ro.separateAxes = true; ro.x = R(-spin, spin); ro.y = R(-spin, spin); ro.z = R(-spin, spin);
        }

        // Flipbook: the Particle Pack SmokePuff sheet (6x6) plays once over each particle's life.
        static void SmokeSheet(ParticleSystem ps)
        {
            if (!smokeIsSheet) return;
            var t = ps.textureSheetAnimation; t.enabled = true; t.mode = ParticleSystemAnimationMode.Grid;
            t.numTilesX = 6; t.numTilesY = 6; t.animation = ParticleSystemAnimationType.WholeSheet;
            t.frameOverTime = new MMC(1f, K(0f, 0f, 1f, 1f)); t.cycleCount = 1;
        }

        // Hex digits from the 4x4 atlas: a random digit each, flickering through others when flicker > 0 (cycles per life).
        static void Digits(ParticleSystem ps, int flicker = 0)
        {
            var t = ps.textureSheetAnimation; t.enabled = true; t.mode = ParticleSystemAnimationMode.Grid;
            t.numTilesX = 4; t.numTilesY = 4; t.animation = ParticleSystemAnimationType.WholeSheet;
            if (flicker > 0) { t.frameOverTime = new MMC(1f, K(0f, 0f, 1f, 1f)); t.cycleCount = flicker; t.startFrame = R(0f, 0.999f); } // frames are normalised: 0-1 = whole sheet, as serialised
            else t.frameOverTime = R(0f, 0.999f);
        }

        static void Trail(ParticleSystem ps, float life, float width = 1f)
        {
            var t = ps.trails; t.enabled = true; t.mode = ParticleSystemTrailMode.PerParticle; t.ratio = 1f;
            t.lifetime = new MMC(life); t.minVertexDistance = 0.05f; t.dieWithParticles = true; t.inheritParticleColor = true;
            t.widthOverTrail = new MMC(width, K(0f, 1f, 1f, 0f));
            t.colorOverTrail = new ParticleSystem.MinMaxGradient(G((0f, C(1, 1, 1, 1)), (1f, C(1, 1, 1, 0))));
            ps.GetComponent<ParticleSystemRenderer>().trailMaterial = mTrail;
        }

        static Light AddLight(Transform parent, Vector3 pos, Color c, float intensity, float range, float duration, float delay = 0f)
        {
            var go = new GameObject("Light");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var l = go.AddComponent<Light>();
            l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range; l.shadows = LightShadows.None;
            var f = go.AddComponent<OrbitFXLightFade>(); f.duration = duration; f.delay = delay;
            return l;
        }

        static void Tint(GameObject root, params ParticleSystem[] targets)
        {
            var t = root.AddComponent<OrbitFXTint>();
            t.targets = targets;
            t.lights = root.GetComponentsInChildren<Light>(true);
        }

        // ------------------------------------------------------------------ 1. enemy deaths

        // Spider / king spider / ranged: flash, flipbook fireballs, sparks, embers, dark smoke, ground shockwave, light.
        static void FireExplosion(string name, float scale, float amount, Color hot)
        {
            var root = NewRoot(name);
            var core = new GameObject("Core").transform; core.SetParent(root.transform, false); core.localPosition = new Vector3(0f, 0.6f, 0f);
            int N(float n) => Mathf.RoundToInt(n * amount);

            var p = PS(core, "Flash", mGlow, 0.3f);
            Main(p, new MMC(0.15f), new MMC(0f), R(2.6f, 3.4f), C(1f, 0.85f, 0.6f)); Burst(p, 1);
            Col(p, G((0f, C(1, 1, 1, 1)), (1f, C(1, 0.5f, 0.1f, 0)))); Size(p, 0f, 0.6f, 1f, 1f);

            p = PS(core, "Fireball", mFire, 1f);
            Main(p, R(0.5f, 0.9f), R(1f, 3.5f), R(0.9f, 1.7f), Color.white); RandRot(p);
            Shape(p, ParticleSystemShapeType.Sphere, 0.3f); Burst(p, N(16));
            Col(p, G((0f, C(1f, 0.95f, 0.75f, 1f)), (0.25f, C(hot.r, hot.g, hot.b, 1f)), (0.6f, C(0.6f, 0.12f, 0.04f, 0.6f)), (1f, C(0.1f, 0.05f, 0.05f, 0f))));
            Size(p, 0f, 0.5f, 0.3f, 1f, 1f, 1.3f); Spin(p, -1f, 1f); Drag(p, 3f); SmokeSheet(p);

            p = PS(core, "Sparks", mSpark, 1f);
            Main(p, R(0.4f, 0.9f), R(6f, 13f), R(0.04f, 0.1f), C(1f, 0.75f, 0.35f), 1.2f);
            Shape(p, ParticleSystemShapeType.Sphere, 0.2f); Burst(p, N(40)); Stretch(p, 0.06f); Drag(p, 1f);
            Col(p, G((0f, C(1f, 0.95f, 0.7f, 1f)), (1f, C(1f, 0.4f, 0.1f, 0f))));

            p = PS(core, "Embers", mSpark, 1f);
            Main(p, R(1.2f, 2.2f), R(0.5f, 2f), R(0.05f, 0.12f), C(1f, 0.55f, 0.2f), -0.15f);
            Shape(p, ParticleSystemShapeType.Sphere, 0.6f); Burst(p, N(15)); Noise(p, 0.8f);
            Col(p, G((0f, C(1, 1, 1, 1)), (0.3f, C(1, 1, 1, 0.4f)), (0.5f, C(1, 1, 1, 1)), (0.75f, C(1, 1, 1, 0.3f)), (1f, C(1, 1, 1, 0))));

            p = PS(core, "Smoke", mSmoke, 2f);
            Main(p, R(1.5f, 2.6f), R(0.4f, 1.4f), R(1.3f, 2.3f), C(0.17f, 0.15f, 0.14f), -0.08f); RandRot(p);
            Shape(p, ParticleSystemShapeType.Sphere, 0.4f); Burst(p, N(10), 0.08f); Spin(p, -0.5f, 0.5f); Drag(p, 1.5f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0)), (0.1f, C(1, 1, 1, 0.75f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.6f, 1f, 1.6f); Fudge(p, 10f);

            p = PS(root.transform, "Shockwave", mRing, 0.5f, pos: new Vector3(0f, 0.05f, 0f));
            Main(p, new MMC(0.4f), new MMC(0f), new MMC(5f), hot); Burst(p, 1);
            Mode(p, ParticleSystemRenderMode.HorizontalBillboard); Size(p, 0f, 0.1f, 1f, 1f); Fade(p, 0f, 0.3f);

            AddLight(core, Vector3.zero, hot, 6f, 6f * scale, 0.5f);
            root.transform.localScale = Vector3.one * scale;
            Save(root);
        }

        // Shield soldier (cube golem): grey stone cubes burst and bounce, a few glowing core chips, metal sparks, dust ring.
        static void ShieldGolemShatter()
        {
            var root = NewRoot("Death_ShieldGolem");
            var core = new GameObject("Core").transform; core.SetParent(root.transform, false); core.localPosition = new Vector3(0f, 0.8f, 0f);

            var p = PS(core, "Flash", mGlow, 0.3f);
            Main(p, new MMC(0.12f), new MMC(0f), new MMC(2.2f), C(0.8f, 0.9f, 1f)); Burst(p, 1); Fade(p);

            p = PS(core, "StoneCubes", mCubeStone, 2f);
            Main(p, R(1.4f, 2f), R(2.5f, 6f), R(0.12f, 0.32f), Color.white, 1.6f);
            Colors(p, C(0.42f, 0.44f, 0.48f), C(0.62f, 0.64f, 0.68f));
            Shape(p, ParticleSystemShapeType.Cone, 0.4f, 55f, Flat); Burst(p, 24); Cubes(p, 6f);
            var col = p.collision; col.enabled = true; col.type = ParticleSystemCollisionType.World; col.mode = ParticleSystemCollisionMode.Collision3D;
            col.dampen = 0.4f; col.bounce = 0.3f; col.quality = ParticleSystemCollisionQuality.Medium;
            Col(p, G((0f, C(1, 1, 1, 1)), (0.8f, C(1, 1, 1, 1)), (1f, C(1, 1, 1, 0))));

            p = PS(core, "CoreChips", mCubeGlow, 1f);
            Main(p, R(0.6f, 1f), R(2f, 4.5f), R(0.06f, 0.12f), C(0.35f, 0.75f, 1f), 1f);
            Shape(p, ParticleSystemShapeType.Sphere, 0.2f); Burst(p, 10); Cubes(p, 8f); Fade(p, 0f, 0.5f);

            p = PS(core, "MetalSparks", mSpark, 1f);
            Main(p, R(0.25f, 0.6f), R(4f, 9f), R(0.03f, 0.07f), C(1f, 0.85f, 0.5f), 1f);
            Shape(p, ParticleSystemShapeType.Sphere, 0.3f); Burst(p, 25); Stretch(p, 0.05f); Fade(p, 0f, 0.4f);

            p = PS(core, "Dust", mSmoke, 2f);
            Main(p, R(1f, 1.8f), R(1f, 3f), R(1f, 2f), C(0.45f, 0.42f, 0.38f)); RandRot(p);
            Shape(p, ParticleSystemShapeType.Sphere, 0.5f); Burst(p, 12); Drag(p, 3f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0)), (0.1f, C(1, 1, 1, 0.6f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.6f, 1f, 1.5f); Fudge(p, 10f);

            p = PS(root.transform, "DustRing", mSmoke, 1f, pos: new Vector3(0f, 0.1f, 0f));
            Main(p, R(0.6f, 1f), R(2f, 4f), R(0.5f, 0.9f), C(0.5f, 0.46f, 0.4f)); RandRot(p);
            Shape(p, ParticleSystemShapeType.Circle, 0.3f, 0f, Flat, 0f); Burst(p, 16); Drag(p, 4f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0.6f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.6f, 1f, 1.4f);

            AddLight(core, Vector3.zero, C(0.6f, 0.8f, 1f), 4f, 5f, 0.35f);
            Save(root);
        }

        // Ground boss (CubeGolem) death: green data cubes and hex digits float up out of it, glitch squares, beam, ring.
        static void BossDataCubes()
        {
            var root = NewRoot("Death_Boss2_DataCubes");
            var t = root.transform;
            var green = C(0.3f, 1f, 0.45f);
            var vol = new Vector3(1.8f, 3.2f, 1.8f); var mid = new Vector3(0f, 2f, 0f);

            var p = PS(t, "DataCubes", mCubeGlow, 2.5f);
            Main(p, R(1.5f, 3f), R(0.2f, 0.8f), R(0.07f, 0.24f), green);
            Box(p, vol, mid); Rate(p, 40f); Burst(p, 40); Cubes(p, 2f);
            Vel(p, true, y: new Vector2(1.2f, 3.5f)); Noise(p, 0.3f);
            Col(p, G((0f, C(0.3f, 1f, 0.4f, 0f)), (0.1f, C(0.3f, 1f, 0.4f, 1f)), (0.7f, C(0.2f, 1f, 0.7f, 1f)), (1f, C(0.1f, 0.8f, 1f, 0f))));
            Size(p, 0f, 1f, 0.8f, 1f, 1f, 0f);

            p = PS(t, "DataDigits", mDigit, 2.5f);
            Main(p, R(1.2f, 2.4f), new MMC(0f), R(0.18f, 0.34f), green);
            Box(p, vol, mid); Rate(p, 45f); Burst(p, 30); Digits(p, 6);
            Vel(p, true, y: new Vector2(0.8f, 2.6f));
            Col(p, G((0f, C(1, 1, 1, 0)), (0.1f, C(1, 1, 1, 1)), (0.75f, C(1, 1, 1, 0.8f)), (1f, C(1, 1, 1, 0))));

            p = PS(t, "Glitch", mSquare, 2.5f);
            Main(p, R(0.3f, 0.9f), new MMC(0f), R(0.05f, 0.3f), C(0.4f, 1f, 0.6f));
            Box(p, vol, mid); Rate(p, 25f); Burst(p, 20); Vel(p, true, y: new Vector2(0.5f, 2f));
            Col(p, G((0f, C(1, 1, 1, 0)), (0.1f, C(1, 1, 1, 1)), (0.2f, C(1, 1, 1, 0.2f)), (0.35f, C(1, 1, 1, 1)), (0.5f, C(1, 1, 1, 0.1f)), (0.65f, C(1, 1, 1, 0.9f)), (1f, C(1, 1, 1, 0))));

            p = PS(t, "Beam", mGlow, 2f, pos: new Vector3(0f, 4f, 0f));
            Main(p, new MMC(1.8f), new MMC(0f), new MMC(1f), C(0.3f, 1f, 0.5f)); Burst(p, 1);
            var m = p.main; m.startSize3D = true; m.startSizeX = new MMC(1.4f); m.startSizeY = new MMC(9f); m.startSizeZ = new MMC(1f);
            Mode(p, ParticleSystemRenderMode.VerticalBillboard);
            var so = p.sizeOverLifetime; so.enabled = true; so.separateAxes = true; so.x = new MMC(1f, K(0f, 0.2f, 0.15f, 1f, 1f, 0f)); so.y = new MMC(1f, K(0f, 0.3f, 0.2f, 1f, 1f, 1f)); so.z = new MMC(1f);
            Fade(p, 0.1f, 0.6f);

            p = PS(t, "Ring", mRing, 1f, pos: new Vector3(0f, 0.05f, 0f));
            Main(p, new MMC(0.7f), new MMC(0f), new MMC(6f), green); Burst(p, 1); Burst(p, 1, 0.5f);
            Mode(p, ParticleSystemRenderMode.HorizontalBillboard); Size(p, 0f, 0.1f, 1f, 1f); Fade(p, 0f, 0.3f);

            p = PS(t, "Flash", mGlow, 0.3f, pos: mid);
            Main(p, new MMC(0.25f), new MMC(0f), new MMC(5f), green); Burst(p, 1); Fade(p);

            AddLight(t, mid, green, 6f, 9f, 2f);
            Save(root);
        }

        // ------------------------------------------------------------------ 2. boss slide dust

        // Spawn at a foot facing the move direction: dust sprays backward and low, pebbles skip.
        static void BossFootDust()
        {
            var root = NewRoot("Boss2_FootDust");
            var t = root.transform;
            var back = new Vector3(-10f, 180f, 0f);

            var p = PS(t, "Dust", mSmoke, 0.5f, pos: new Vector3(0f, 0.15f, 0f));
            Main(p, R(0.7f, 1.3f), R(1.5f, 3.5f), R(0.6f, 1.2f), C(0.58f, 0.5f, 0.4f), -0.03f); RandRot(p);
            Shape(p, ParticleSystemShapeType.Cone, 0.3f, 35f, back); Burst(p, 12); Drag(p, 3f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0)), (0.1f, C(1, 1, 1, 0.6f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.5f, 1f, 1.8f);

            p = PS(t, "GroundPuff", mSmoke, 0.5f, pos: new Vector3(0f, 0.05f, 0f));
            Main(p, R(0.5f, 0.9f), R(1f, 2f), R(0.4f, 0.8f), C(0.55f, 0.48f, 0.38f)); RandRot(p);
            Shape(p, ParticleSystemShapeType.Circle, 0.2f, 0f, Flat, 0f); Burst(p, 8); Drag(p, 4f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0.5f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.6f, 1f, 1.4f);

            p = PS(t, "Pebbles", mCubeStone, 1f, pos: new Vector3(0f, 0.1f, 0f));
            Main(p, R(0.5f, 0.9f), R(2f, 4f), R(0.03f, 0.07f), C(0.45f, 0.38f, 0.3f), 1.5f);
            Shape(p, ParticleSystemShapeType.Cone, 0.2f, 40f, new Vector3(-30f, 180f, 0f)); Burst(p, 8); Cubes(p, 10f);
            Col(p, G((0f, C(1, 1, 1, 1)), (0.8f, C(1, 1, 1, 1)), (1f, C(1, 1, 1, 0))));
            Save(root);
        }

        // ------------------------------------------------------------------ 3. player gun

        // At the muzzle, +Z = shot direction.
        static void GunMuzzle()
        {
            var root = NewRoot("Gun_Muzzle");
            var t = root.transform;
            var p = PS(t, "Flash", mGlow, 0.2f, local: true);
            Main(p, new MMC(0.06f), new MMC(0f), R(0.45f, 0.65f), C(1f, 0.85f, 0.5f)); Burst(p, 2); Fade(p, 0f, 0.3f);

            p = PS(t, "Petals", mSpark, 0.2f, local: true);
            Main(p, new MMC(0.06f), R(7f, 11f), new MMC(0.12f), C(1f, 0.8f, 0.4f));
            Shape(p, ParticleSystemShapeType.Cone, 0.01f, 18f); Burst(p, 6); Stretch(p, 0.03f);

            p = PS(t, "Sparks", mSpark, 0.3f);
            Main(p, R(0.12f, 0.3f), R(3f, 7f), R(0.02f, 0.05f), C(1f, 0.8f, 0.4f), 0.5f);
            Shape(p, ParticleSystemShapeType.Cone, 0.02f, 25f); Burst(p, 6); Stretch(p, 0.05f); Fade(p);

            p = PS(t, "Smoke", mSmoke, 0.8f);
            Main(p, R(0.4f, 0.8f), R(0.3f, 1.2f), R(0.15f, 0.25f), C(0.7f, 0.7f, 0.7f)); RandRot(p);
            Shape(p, ParticleSystemShapeType.Cone, 0.02f, 15f); Burst(p, 3); Drag(p, 3f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0.35f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.6f, 1f, 2f);

            AddLight(t, Vector3.zero, C(1f, 0.8f, 0.45f), 3f, 3f, 0.06f);
            Save(root);
        }

        // At the hit point, +Z = surface normal (or back toward the shooter). White-based: OrbitFX.Spawn(..., bulletColor).
        static void GunHit()
        {
            var root = NewRoot("Gun_Hit");
            var t = root.transform;
            var flash = PS(t, "Flash", mGlow, 0.2f);
            Main(flash, new MMC(0.08f), new MMC(0f), new MMC(0.7f), Color.white); Burst(flash, 1); Fade(flash, 0f, 0.3f);

            var sparks = PS(t, "Sparks", mSpark, 0.5f);
            Main(sparks, R(0.15f, 0.45f), R(2.5f, 8f), R(0.025f, 0.055f), Color.white, 1.2f);
            Shape(sparks, ParticleSystemShapeType.Cone, 0.02f, 55f); Burst(sparks, 22); Stretch(sparks, 0.05f); Drag(sparks, 1f);
            Col(sparks, G((0f, C(1, 1, 1, 1)), (0.6f, C(1, 1, 1, 1)), (1f, C(0.6f, 0.6f, 0.6f, 0))));

            var ring = PS(t, "Ring", mRing, 0.2f);
            Main(ring, new MMC(0.15f), new MMC(0f), new MMC(0.7f), Color.white); Burst(ring, 1);
            Mode(ring, ParticleSystemRenderMode.Billboard, ParticleSystemRenderSpace.Local); Size(ring, 0f, 0.15f, 1f, 1f); Fade(ring, 0f, 0.3f);

            var p = PS(t, "Puff", mSmoke, 0.6f);
            Main(p, R(0.35f, 0.6f), R(0.3f, 1f), R(0.2f, 0.3f), C(0.6f, 0.6f, 0.6f)); RandRot(p);
            Shape(p, ParticleSystemShapeType.Cone, 0.02f, 30f); Burst(p, 3); Drag(p, 3f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0.3f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.6f, 1f, 1.8f);

            AddLight(t, new Vector3(0f, 0f, 0.2f), Color.white, 2.5f, 2.5f, 0.1f);
            Tint(root, flash, sparks, ring);
            Save(root);
        }

        // ------------------------------------------------------------------ 4. enemy projectile

        static void EnemyProjectileHit()
        {
            var root = NewRoot("EnemyProjectile_Hit");
            var t = root.transform;
            var hot = C(1f, 0.35f, 0.15f);
            var flash = PS(t, "Flash", mGlow, 0.2f);
            Main(flash, new MMC(0.1f), new MMC(0f), new MMC(1.2f), hot); Burst(flash, 1); Fade(flash, 0f, 0.3f);

            var drops = PS(t, "Droplets", mSpark, 0.6f);
            Main(drops, R(0.3f, 0.6f), R(2f, 6f), R(0.04f, 0.09f), hot, 2f);
            Shape(drops, ParticleSystemShapeType.Cone, 0.05f, 70f); Burst(drops, 18); Stretch(drops, 0.06f); Fade(drops, 0f, 0.5f);

            var ring = PS(t, "Ring", mRing, 0.3f);
            Main(ring, new MMC(0.25f), new MMC(0f), new MMC(1.3f), hot); Burst(ring, 1);
            Mode(ring, ParticleSystemRenderMode.Billboard, ParticleSystemRenderSpace.Local); Size(ring, 0f, 0.15f, 1f, 1f); Fade(ring, 0f, 0.3f);

            var blob = PS(t, "Blob", mFire, 0.5f);
            Main(blob, R(0.3f, 0.5f), R(0.5f, 1.5f), R(0.4f, 0.6f), hot); RandRot(blob);
            Shape(blob, ParticleSystemShapeType.Sphere, 0.1f); Burst(blob, 5); SmokeSheet(blob); Size(blob, 0f, 0.6f, 1f, 1.3f); Fade(blob, 0f, 0.4f);

            var p = PS(t, "Smoke", mSmoke, 1f);
            Main(p, R(0.6f, 1f), R(0.3f, 0.8f), R(0.4f, 0.7f), C(0.2f, 0.18f, 0.18f), -0.05f); RandRot(p);
            Shape(p, ParticleSystemShapeType.Sphere, 0.1f); Burst(p, 3, 0.05f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0)), (0.15f, C(1, 1, 1, 0.5f)), (1f, C(1, 1, 1, 0)))); Fudge(p, 5f);

            AddLight(t, Vector3.zero, hot, 3f, 3f, 0.2f);
            Tint(root, flash, drops, ring, blob);
            Save(root);
        }

        // ------------------------------------------------------------------ 5. door

        static readonly Color DoorCol = C(0.35f, 1f, 0.75f);

        // Door plane = local XY (+Z faces the camera side): rings out of the frame, sparks and digits pour up the frame.
        static void DoorActivate()
        {
            var root = NewRoot("Door_Activate");
            var t = root.transform;
            var mid = new Vector3(0f, 1.1f, 0f);

            var p = PS(t, "Flash", mGlow, 0.3f, pos: mid);
            Main(p, new MMC(0.25f), new MMC(0f), new MMC(3f), DoorCol); Burst(p, 1); Fade(p);

            p = PS(t, "Ring", mRing, 0.6f, pos: mid);
            Main(p, new MMC(0.5f), new MMC(0f), new MMC(4f), DoorCol); Burst(p, 1); Burst(p, 1, 0.15f);
            Mode(p, ParticleSystemRenderMode.Billboard, ParticleSystemRenderSpace.Local); Size(p, 0f, 0.15f, 1f, 1f); Fade(p, 0f, 0.3f);

            p = PS(t, "FrameSparks", mTwinkle, 1.5f);
            Main(p, R(0.6f, 1.4f), R(0.2f, 1f), R(0.06f, 0.14f), DoorCol);
            Box(p, new Vector3(1.3f, 2.3f, 0.05f), mid); Burst(p, 50); Vel(p, true, y: new Vector2(0.5f, 1.5f)); Fade(p, 0.05f, 0.6f);

            p = PS(t, "Digits", mDigit, 1.5f);
            Main(p, R(0.8f, 1.6f), new MMC(0f), R(0.12f, 0.22f), DoorCol);
            Box(p, new Vector3(1.3f, 2.3f, 0.1f), mid); Burst(p, 40); Digits(p, 5); Vel(p, true, y: new Vector2(0.6f, 1.8f)); Fade(p, 0.05f, 0.6f);

            p = PS(t, "GroundRing", mRing, 0.6f, pos: new Vector3(0f, 0.05f, 0f));
            Main(p, new MMC(0.5f), new MMC(0f), new MMC(4f), DoorCol); Burst(p, 1);
            Mode(p, ParticleSystemRenderMode.HorizontalBillboard); Size(p, 0f, 0.1f, 1f, 1f); Fade(p, 0f, 0.3f);

            AddLight(t, mid, DoorCol, 5f, 6f, 0.6f);
            Save(root);
        }

        // Looping while the door is open (parent it to the door): motes and digits drifting up, a swirl in the frame, soft glow.
        static void DoorActiveLoop()
        {
            var root = NewRoot("Door_ActiveLoop", false);
            var t = root.transform;
            var mid = new Vector3(0f, 1.1f, 0f);

            var p = PS(t, "Motes", mTwinkle, 2f, true);
            Main(p, R(1.5f, 2.5f), new MMC(0f), R(0.05f, 0.1f), DoorCol);
            Box(p, new Vector3(1.1f, 2.1f, 0.1f), mid); Rate(p, 16f); Vel(p, true, y: new Vector2(0.2f, 0.6f)); Noise(p, 0.2f); Fade(p, 0.2f, 0.7f);

            p = PS(t, "Digits", mDigit, 2f, true);
            Main(p, R(1.2f, 2f), new MMC(0f), R(0.1f, 0.16f), DoorCol);
            Box(p, new Vector3(1.1f, 2.1f, 0.1f), mid); Rate(p, 10f); Digits(p, 4); Vel(p, true, y: new Vector2(0.3f, 0.8f)); Fade(p, 0.2f, 0.7f);

            p = PS(t, "Swirl", mSpark, 2f, true, true, mid);
            Main(p, new MMC(1.5f), new MMC(0f), R(0.04f, 0.09f), DoorCol);
            Shape(p, ParticleSystemShapeType.Circle, 0.85f, 0f, default, 0f); Rate(p, 14f);
            Vel(p, false, orbZ: new Vector2(1.5f, 2f), radial: new Vector2(-0.15f, -0.1f)); Fade(p, 0.2f, 0.7f);

            p = PS(t, "Glow", mGlow, 2f, true, true, mid);
            Main(p, new MMC(2.5f), new MMC(0f), new MMC(2.4f), C(DoorCol.r, DoorCol.g, DoorCol.b, 0.35f)); Rate(p, 1f);
            Mode(p, ParticleSystemRenderMode.Billboard, ParticleSystemRenderSpace.Local); Fade(p, 0.4f, 0.6f);
            Save(root);
        }

        // At the player's feet while they dissolve into the door: a column of digits and motes rising, rings, flash at the end.
        static void DoorTeleport()
        {
            var root = NewRoot("Door_Teleport");
            var t = root.transform;

            var p = PS(t, "DigitColumn", mDigit, 0.8f);
            Main(p, R(0.5f, 1f), new MMC(0f), R(0.12f, 0.22f), DoorCol);
            Shape(p, ParticleSystemShapeType.Circle, 0.45f, 0f, Flat); Rate(p, 70f); Digits(p, 6);
            Vel(p, true, y: new Vector2(1.5f, 3.5f)); Fade(p, 0.05f, 0.6f);

            p = PS(t, "Motes", mSpark, 0.8f);
            Main(p, R(0.6f, 1.1f), new MMC(0f), R(0.04f, 0.09f), DoorCol);
            Shape(p, ParticleSystemShapeType.Circle, 0.5f, 0f, Flat); Rate(p, 50f);
            Vel(p, true, y: new Vector2(2f, 4f)); Stretch(p, 0.08f); Fade(p, 0f, 0.6f);

            p = PS(t, "FootRing", mRing, 0.8f, pos: new Vector3(0f, 0.05f, 0f));
            Main(p, new MMC(0.6f), new MMC(0f), new MMC(2.2f), DoorCol); Burst(p, 1); Burst(p, 1, 0.3f);
            Mode(p, ParticleSystemRenderMode.HorizontalBillboard); Size(p, 0f, 0.2f, 1f, 1f); Fade(p, 0f, 0.4f);

            p = PS(t, "Beam", mGlow, 1.2f, pos: new Vector3(0f, 1.8f, 0f));
            Main(p, new MMC(1f), new MMC(0f), new MMC(1f), DoorCol); Burst(p, 1);
            var m = p.main; m.startSize3D = true; m.startSizeX = new MMC(1.1f); m.startSizeY = new MMC(4.5f); m.startSizeZ = new MMC(1f);
            Mode(p, ParticleSystemRenderMode.VerticalBillboard); Fade(p, 0.2f, 0.7f);

            p = PS(t, "EndFlash", mGlow, 1.2f, pos: new Vector3(0f, 1f, 0f));
            Main(p, new MMC(0.25f), new MMC(0f), new MMC(3f), DoorCol); Burst(p, 1, 0.75f); Fade(p);

            AddLight(t, new Vector3(0f, 1f, 0f), DoorCol, 4f, 5f, 1f);
            Save(root);
        }

        // ------------------------------------------------------------------ 6. key

        static readonly Color KeyCol = C(1f, 0.62f, 0.15f);

        // Digits gather from a sphere into the key, then a flash and ring as it dissolves in.
        static void KeyAppear()
        {
            var root = NewRoot("Key_Appear");
            var t = root.transform;

            var p = PS(t, "ConvergeDigits", mDigit, 0.6f, local: true);
            Main(p, new MMC(0.55f), new MMC(-2.2f), R(0.1f, 0.2f), KeyCol);
            Shape(p, ParticleSystemShapeType.Sphere, 1.3f, 0f, default, 0f); Burst(p, 40); Digits(p, 4); Fade(p, 0.2f, 0.9f);

            p = PS(t, "ConvergeMotes", mSpark, 0.6f, local: true);
            Main(p, new MMC(0.55f), new MMC(-2.2f), R(0.04f, 0.08f), KeyCol);
            Shape(p, ParticleSystemShapeType.Sphere, 1.3f, 0f, default, 0f); Burst(p, 30); Stretch(p, 0.08f); Fade(p, 0.2f, 0.9f);

            p = PS(t, "Flash", mGlow, 1f);
            Main(p, new MMC(0.25f), new MMC(0f), new MMC(1.8f), KeyCol); Burst(p, 1, 0.55f); Fade(p);

            p = PS(t, "Ring", mRing, 1f);
            Main(p, new MMC(0.35f), new MMC(0f), new MMC(2.5f), KeyCol); Burst(p, 1, 0.55f);
            Size(p, 0f, 0.1f, 1f, 1f); Fade(p, 0f, 0.3f);

            p = PS(t, "Sparkles", mTwinkle, 1f);
            Main(p, R(0.3f, 0.6f), R(2f, 5f), R(0.08f, 0.16f), KeyCol);
            Shape(p, ParticleSystemShapeType.Sphere, 0.1f); Burst(p, 18, 0.55f); Drag(p, 3f); Fade(p, 0f, 0.5f);

            AddLight(t, Vector3.zero, KeyCol, 4f, 4f, 0.4f, 0.55f);
            Save(root);
        }

        // Child of the key while it waits: soft pulsing aura, twinkles drifting up, digits orbiting.
        static void KeyIdle()
        {
            var root = NewRoot("Key_Idle", false);
            var t = root.transform;

            var p = PS(t, "Aura", mGlow, 2f, true, true);
            Main(p, new MMC(1.6f), new MMC(0f), new MMC(1.3f), C(KeyCol.r, KeyCol.g, KeyCol.b, 0.5f)); Rate(p, 1.2f); Fade(p, 0.4f, 0.6f);

            p = PS(t, "Twinkles", mTwinkle, 2f, true);
            Main(p, R(1f, 1.8f), new MMC(0f), R(0.06f, 0.12f), KeyCol);
            Shape(p, ParticleSystemShapeType.Sphere, 0.35f); Rate(p, 8f); Vel(p, true, y: new Vector2(0.2f, 0.5f)); Noise(p, 0.2f); Fade(p, 0.2f, 0.6f);

            p = PS(t, "OrbitDigits", mDigit, 2f, true, true);
            Main(p, new MMC(1.6f), new MMC(0f), R(0.08f, 0.13f), KeyCol);
            Shape(p, ParticleSystemShapeType.Circle, 0.55f, 0f, Flat, 0f); Rate(p, 7f); Digits(p, 4);
            Vel(p, false, y: new Vector2(0.1f, 0.3f), orbY: new Vector2(1.8f, 2.4f)); Fade(p, 0.2f, 0.7f);
            Save(root);
        }

        // Taking the key (see the sketch): a pillar shoots up, and at its base digits burst out sideways and curl upward.
        static void KeyPickup()
        {
            var root = NewRoot("Key_Pickup");
            var t = root.transform;

            var p = PS(t, "Pillar", mGlow, 1f, pos: new Vector3(0f, 5f, 0f));
            Main(p, new MMC(0.8f), new MMC(0f), new MMC(1f), KeyCol); Burst(p, 1);
            var m = p.main; m.startSize3D = true; m.startSizeX = new MMC(0.9f); m.startSizeY = new MMC(11f); m.startSizeZ = new MMC(1f);
            Mode(p, ParticleSystemRenderMode.VerticalBillboard);
            var so = p.sizeOverLifetime; so.enabled = true; so.separateAxes = true; so.x = new MMC(1f, K(0f, 1f, 1f, 0f)); so.y = new MMC(1f, K(0f, 0.15f, 0.2f, 1f, 1f, 1f)); so.z = new MMC(1f);
            Fade(p, 0f, 0.5f);

            p = PS(t, "PillarDigits", mDigit, 0.4f);
            Main(p, R(0.5f, 0.9f), new MMC(0f), R(0.16f, 0.28f), KeyCol);
            Shape(p, ParticleSystemShapeType.Circle, 0.25f, 0f, Flat); Burst(p, 25); Rate(p, 60f); Digits(p, 8);
            Vel(p, true, y: new Vector2(7f, 14f)); Fade(p, 0f, 0.6f);

            p = PS(t, "PillarStreaks", mSpark, 0.4f);
            Main(p, R(0.4f, 0.8f), new MMC(0f), R(0.05f, 0.1f), KeyCol);
            Shape(p, ParticleSystemShapeType.Circle, 0.2f, 0f, Flat); Burst(p, 20); Rate(p, 40f);
            Vel(p, true, y: new Vector2(9f, 17f)); Stretch(p, 0.08f); Fade(p, 0f, 0.6f);

            // the curling arrows: out along the ground, slowed by drag while negative gravity lifts them
            p = PS(t, "CurlDigits", mDigit, 0.3f, pos: new Vector3(0f, -0.4f, 0f));
            Main(p, R(0.9f, 1.3f), R(3f, 5f), R(0.14f, 0.22f), KeyCol, -1.6f);
            Shape(p, ParticleSystemShapeType.Circle, 0.25f, 0f, Flat, 0f); Burst(p, 36); Drag(p, 2.2f); Digits(p, 6); Trail(p, 0.3f, 0.12f);
            Fade(p, 0f, 0.7f);

            p = PS(t, "CurlSparks", mSpark, 0.3f, pos: new Vector3(0f, -0.4f, 0f));
            Main(p, R(0.9f, 1.3f), R(3.5f, 5.5f), R(0.05f, 0.09f), KeyCol, -1.8f);
            Shape(p, ParticleSystemShapeType.Circle, 0.25f, 0f, Flat, 0f); Burst(p, 30); Drag(p, 2.2f); Trail(p, 0.25f, 0.08f); Fade(p, 0f, 0.7f);

            p = PS(t, "Flash", mGlow, 0.3f);
            Main(p, new MMC(0.25f), new MMC(0f), new MMC(2.4f), KeyCol); Burst(p, 1); Fade(p);

            p = PS(t, "GroundRing", mRing, 0.6f, pos: new Vector3(0f, -0.6f, 0f));
            Main(p, new MMC(0.6f), new MMC(0f), new MMC(4.5f), KeyCol); Burst(p, 1);
            Mode(p, ParticleSystemRenderMode.HorizontalBillboard); Size(p, 0f, 0.1f, 1f, 1f); Fade(p, 0f, 0.3f);

            AddLight(t, Vector3.zero, KeyCol, 6f, 6f, 0.8f);
            Save(root);
        }

        // ------------------------------------------------------------------ 7. platform break, king spider tell / charge

        // Only these three, from the materials already on disk (a full rebuild re-saves every other prefab too).
        [MenuItem("Tools/OrbitFX/Build Platform + King Spider Effects")]
        public static void BuildGameExtras()
        {
            Material L(string n) => AssetDatabase.LoadAssetAtPath<Material>($"{Mats}/{n}.mat");
            mGlow = L("OrbitFX_Glow_Add"); mSpark = L("OrbitFX_Spark_Add"); mSmoke = L("OrbitFX_Smoke_Alpha");
            mRing = L("OrbitFX_Ring_Add"); mCubeGlow = L("OrbitFX_Cube_Add");
            smokeIsSheet = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Tex}/OrbitFX_SmokeSheet.png") != null;
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            GameExtras();
            AssetDatabase.SaveAssets();
            Debug.Log("[OrbitFX] 플랫폼/왕거미 이펙트 생성 완료: " + Out);
        }

        static void GameExtras() { PlatformBreak(); KingTell(); KingCharge(); }

        // One piece of a broken platform (spawned every ~2 cells along it), +Z = outward. White-based: tint by platform kind.
        static void PlatformBreak()
        {
            var root = NewRoot("Platform_Break");
            var t = root.transform;
            var flash = PS(t, "Flash", mGlow, 0.2f);
            Main(flash, new MMC(0.12f), new MMC(0f), new MMC(1.6f), Color.white); Burst(flash, 1); Fade(flash, 0f, 0.3f);

            var shards = PS(t, "Shards", mCubeGlow, 1.2f);
            Main(shards, R(0.6f, 1.1f), R(2f, 5f), R(0.08f, 0.18f), Color.white, 1.6f);
            Box(shards, new Vector3(1.6f, 0.25f, 0.4f)); Burst(shards, 7); Cubes(shards, 8f);
            Col(shards, G((0f, C(1, 1, 1, 1)), (0.75f, C(1, 1, 1, 1)), (1f, C(1, 1, 1, 0))));

            var sparks = PS(t, "Sparks", mSpark, 0.6f);
            Main(sparks, R(0.2f, 0.5f), R(3f, 7f), R(0.03f, 0.06f), Color.white, 1f);
            Shape(sparks, ParticleSystemShapeType.Sphere, 0.3f); Burst(sparks, 10); Stretch(sparks, 0.05f); Drag(sparks, 1f); Fade(sparks, 0f, 0.5f);

            var p = PS(t, "Dust", mSmoke, 1f);
            Main(p, R(0.6f, 1f), R(0.3f, 1f), R(0.5f, 0.9f), C(0.45f, 0.47f, 0.52f)); RandRot(p);
            Box(p, new Vector3(1.4f, 0.2f, 0.3f)); Burst(p, 3); Drag(p, 2f); SmokeSheet(p);
            Col(p, G((0f, C(1, 1, 1, 0)), (0.1f, C(1, 1, 1, 0.5f)), (1f, C(1, 1, 1, 0)))); Size(p, 0f, 0.6f, 1f, 1.5f);

            Tint(root, flash, shards, sparks);
            Save(root);
        }

        static readonly Color KingPurple = C(0.72f, 0.35f, 1f), KingRed = C(1f, 0.18f, 0.12f);

        // Looping (the game removes it): purple energy gathering in front of the king's mouth, +Z = facing.
        static void KingTell()
        {
            var root = NewRoot("KingSpider_Tell", false);
            var t = root.transform;
            var p = PS(t, "Core", mGlow, 0.5f, true, true);
            Main(p, new MMC(0.35f), new MMC(0f), R(0.6f, 1f), KingPurple); Rate(p, 14);
            Size(p, 0f, 0.3f, 1f, 1f); Fade(p, 0.3f, 0.6f);

            p = PS(t, "Gather", mSpark, 0.5f, true, true);
            Main(p, new MMC(0.3f), new MMC(0f), R(0.04f, 0.08f), C(0.85f, 0.6f, 1f));
            Shape(p, ParticleSystemShapeType.Sphere, 1.2f, 0f, default, 0f); Rate(p, 30);
            Vel(p, false, radial: new Vector2(-4.5f, -3.5f)); Stretch(p, 0.06f); Fade(p, 0.2f, 0.7f);

            p = PS(t, "Swirl", mRing, 0.5f, true, true);
            Main(p, new MMC(0.5f), new MMC(0f), new MMC(1.8f), KingPurple); Rate(p, 3);
            Size(p, 0f, 1f, 1f, 0.1f); Fade(p, 0.2f, 0.6f);
            Save(root);
        }

        // Looping while the king runs its lap: red glow streak and sparks left behind (world space), a red flare once at the start.
        static void KingCharge()
        {
            var root = NewRoot("KingSpider_Charge", false);
            var t = root.transform;
            var p = PS(t, "Flare", mGlow, 0.3f);
            Main(p, new MMC(0.25f), new MMC(0f), new MMC(3.2f), KingRed); Burst(p, 1); Size(p, 0f, 0.5f, 1f, 1f); Fade(p, 0f, 0.3f);
            p = PS(t, "FlareRing", mRing, 0.4f);
            Main(p, new MMC(0.35f), new MMC(0f), new MMC(3.5f), KingRed); Burst(p, 1); Size(p, 0f, 0.1f, 1f, 1f); Fade(p, 0f, 0.3f);

            p = PS(t, "Streak", mGlow, 0.5f, true);
            Main(p, new MMC(0.3f), new MMC(0f), R(0.8f, 1.1f), KingRed); Rate(p, 45);
            Size(p, 0f, 1f, 1f, 0.3f); Fade(p, 0f, 0.3f);

            p = PS(t, "Sparks", mSpark, 0.5f, true);
            Main(p, R(0.3f, 0.6f), R(1f, 3.5f), R(0.03f, 0.06f), C(1f, 0.45f, 0.3f), 0.8f);
            Shape(p, ParticleSystemShapeType.Cone, 0.3f, 35f, new Vector3(0f, 180f, 0f)); Rate(p, 28); Stretch(p, 0.05f); Fade(p, 0f, 0.5f);
            Save(root);
        }

        static void Folder(string parent, string name)
        {
            if (!AssetDatabase.IsValidFolder(parent + "/" + name)) AssetDatabase.CreateFolder(parent, name);
        }
    }
}
