using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PantryProjectSetup
{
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

        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(path, true) };
        PlayerSettings.productName = "Pixel Pantry";
        PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
        PlayerSettings.defaultScreenWidth = 480;
        PlayerSettings.defaultScreenHeight = 892;
        AssetDatabase.SaveAssets();
    }
}
