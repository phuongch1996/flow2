using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PantryProjectSetup
{
    private const string LoadingScenePath = "Assets/Loading.unity";
    private const string DefaultIconPath = "Assets/IconKitchen-Output/android/play_store_512.png";

    [InitializeOnLoadMethod]
    private static void SetDefaultPlayScene()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorSceneManager.playModeStartScene == null)
                EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>(LoadingScenePath);
            ApplyDefaultIcon();
        };
    }

    [MenuItem("Orbit Hunt/Apply Default App Icon")]
    private static void ApplyDefaultIcon()
    {
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(DefaultIconPath);
        if (icon == null)
            return;

        var icons = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
        if (icons.Length > 0 && icons[0] == icon)
            return;

        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();
    }

    public static void CreateScene()
    {
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var camera = new GameObject("Main Camera", typeof(Camera));
        camera.tag = "MainCamera";
        camera.transform.position = new Vector3(0, 0, -10);
        camera.GetComponent<Camera>().orthographic = true;
        new GameObject("Pixel Pantry", typeof(PantryGameplay));

        const string path = "Assets/Gameplay.unity";
        if (!EditorSceneManager.SaveScene(scene, path))
            throw new System.InvalidOperationException("Could not save the gameplay scene.");

        EditorBuildSettings.scenes = new[]
        {
            new EditorBuildSettingsScene(LoadingScenePath, true),
            new EditorBuildSettingsScene(path, true)
        };
        PlayerSettings.productName = "Orbit Hunt";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.defaultScreenWidth = 480;
        PlayerSettings.defaultScreenHeight = 892;
        AssetDatabase.SaveAssets();
    }
}
