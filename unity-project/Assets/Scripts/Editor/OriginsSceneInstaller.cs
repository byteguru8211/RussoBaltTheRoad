#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class OriginsSceneInstaller
{
    [MenuItem("RussoBalt/Install Origins Cinematic")]
    public static void Install()
    {
        const string path = "Assets/Scenes/OriginsCinematic.unity";
        if (!System.IO.File.Exists(path))
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            new GameObject("GameManager").AddComponent<GameManager>();
            GameObject camera = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(UnityEngine.Rendering.Universal.UniversalAdditionalCameraData));
            camera.tag = "MainCamera";
            camera.transform.position = new Vector3(0f, 2.75f, 11.5f);
            camera.transform.LookAt(new Vector3(0f, 2.45f, 0f));
            new GameObject("OriginsCinematic").AddComponent<OriginsCinematicController>();
            EditorSceneManager.SaveScene(scene, path);
        }
        List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
        scenes.RemoveAll(item => item.path == path);
        // insert after Boot if present
        int insertAt = scenes.Count;
        for (int i = 0; i < scenes.Count; i++)
        {
            if (scenes[i].path == "Assets/Scenes/Boot.unity") { insertAt = i + 1; break; }
        }
        scenes.Insert(insertAt, new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Origins cinematic installed");
    }
}
#endif
