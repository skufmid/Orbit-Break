using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

// One-off setup: base URP materials in Resources + Main scene. Re-runnable (overwrites both).
public static class OrbitSceneSetup
{
    const string MatDir = "Assets/Resources/OrbitMaterials";
    const string ScenePath = "Assets/Scenes/Main.unity";

    [MenuItem("Orbit Breaker/Rebuild Main Scene")]
    public static void Execute()
    {
        CreateMaterials();
        CreateScene();
    }

    static void CreateMaterials()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources")) AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder("Assets/Resources", "OrbitMaterials");

        Save(new Material(Shader.Find("Universal Render Pipeline/Lit")), "Lit");
        Save(new Material(Shader.Find("Universal Render Pipeline/Unlit")), "Unlit");

        var t = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        t.SetFloat("_Surface", 1f);
        t.SetFloat("_Blend", 0f);
        t.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        t.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        t.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        t.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        t.SetFloat("_ZWrite", 0f);
        t.SetOverrideTag("RenderType", "Transparent");
        t.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        t.renderQueue = (int)RenderQueue.Transparent;
        Save(t, "UnlitTransparent");
    }

    static void Save(Material m, string name)
    {
        string path = $"{MatDir}/{name}.mat";
        AssetDatabase.DeleteAsset(path);
        AssetDatabase.CreateAsset(m, path);
    }

    static void CreateScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        camGo.AddComponent<Camera>();
        camGo.AddComponent<AudioListener>();
        camGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        camGo.AddComponent<CameraFollow>();
        camGo.transform.position = new Vector3(0, 0f, -CylMath.CamDistance);

        // Three.js positions (x, y, z) -> Unity (x, y, -z); lights point at the origin.
        AddLight("Key Light", GameConstants.Hex(0xe0f2fe), 1.0f, new Vector3(12, 22, -18));
        AddLight("Rim Light", GameConstants.Hex(0x38bdf8), 0.55f, new Vector3(-15, 8, 15));

        var game = new GameObject("Game");
        game.AddComponent<GameManager>();
        game.AddComponent<StageController>();
        var ui = game.AddComponent<GameUI>();
        ui.KeyLocked = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/Key/key_locked.png");
        ui.KeyAppeared = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/Key/key_appeared.png");
        ui.KeyCollected = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/UI/Key/key_collected.png");
        new GameObject("World").AddComponent<World>();
        new GameObject("Player").AddComponent<PlayerController>();

        EditorSceneManager.SaveScene(scene, ScenePath);
        var scenes = EditorBuildSettings.scenes;
        bool present = System.Array.Exists(scenes, s => s.path == ScenePath);
        if (!present)
        {
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene> { new EditorBuildSettingsScene(ScenePath, true) };
            foreach (var s in scenes) { s.enabled = false; list.Add(s); }
            EditorBuildSettings.scenes = list.ToArray();
        }
        AssetDatabase.SaveAssets();
    }

    static void AddLight(string name, Color color, float intensity, Vector3 pos)
    {
        var go = new GameObject(name);
        var l = go.AddComponent<Light>();
        l.type = LightType.Directional;
        l.color = color;
        l.intensity = intensity;
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(-pos);
    }
}
