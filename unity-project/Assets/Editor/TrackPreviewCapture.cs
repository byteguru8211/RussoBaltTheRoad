using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Dev helper: builds a track in an empty scene and saves a road view and a horizon view.</summary>
public static class TrackPreviewCapture
{
    private static readonly string[] Tracks = { "tver_forest", "alps_pass", "monaco_finish", "finland_coast" };

    [MenuItem("RussoBalt/Capture Track Previews")]
    public static void Capture()
    {
        foreach (string id in Tracks)
        {
            // The new scene unloads unreferenced assets, so the track must load after it.
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            TrackData data = Resources.Load<TrackData>("Tracks/" + id);
            if (data == null)
            {
                Debug.LogWarning("TrackPreviewCapture: missing track " + id);
                continue;
            }
            GameObject builderObject = new GameObject("TrackBuilder");
            TrackBuilder builder = builderObject.AddComponent<TrackBuilder>();
            builder.track = data;
            builder.Build(data);

            Camera camera = Camera.main;
            if (camera == null)
                continue;
            Vector3 start = builder.StartPoint;
            Vector3 tangent = builder.StartTangent.sqrMagnitude > 0.001f ? builder.StartTangent.normalized : Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;

            camera.transform.position = start + tangent * 42f + right * 10f + Vector3.up * 8.5f;
            camera.transform.LookAt(start + tangent * 8f + Vector3.up * 1.8f);
            Save(camera, $"D:/programming/RussoBaltTheRoad/previews/Track_{id}_road.png");

            camera.transform.position = start + tangent * 30f + Vector3.up * 7f;
            camera.transform.LookAt(start + right * 420f + Vector3.up * 45f);
            Save(camera, $"D:/programming/RussoBaltTheRoad/previews/Track_{id}_horizon.png");
        }
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        Debug.Log("TrackPreviewCapture: done.");
    }

    private static void Save(Camera camera, string path)
    {
        const int width = 1600;
        const int height = 900;
        RenderTexture target = new RenderTexture(width, height, 24);
        camera.targetTexture = target;
        camera.Render();
        RenderTexture.active = target;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGB24, false);
        texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
        texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        RenderTexture.active = null;
        camera.targetTexture = null;
        Object.DestroyImmediate(target);
        Object.DestroyImmediate(texture);
        Debug.Log("TrackPreviewCapture: wrote " + path);
    }
}
