using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Dev helper: plays the origins cinematic and saves a few frames for visual review.</summary>
public static class OriginsCapture
{
    private static readonly float[] Times = { 2f, 12f, 22f, 34f, 44f, 52f };
    private static float startTime;
    private static int nextShot;
    private static bool running;
    private static bool playStarted;

    [MenuItem("RussoBalt/Capture Origins Frames")]
    public static void Capture()
    {
        EditorSceneManager.OpenScene("Assets/Scenes/OriginsCinematic.unity");
        nextShot = 0;
        playStarted = false;
        running = true;
        EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    private static void Tick()
    {
        if (!running)
            return;
        if (!EditorApplication.isPlaying)
            return;
        if (!playStarted)
        {
            playStarted = true;
            startTime = (float)EditorApplication.timeSinceStartup;
            return;
        }
        float elapsed = (float)EditorApplication.timeSinceStartup - startTime;
        if (nextShot < Times.Length && elapsed >= Times[nextShot])
        {
            string path = $"D:/programming/RussoBaltTheRoad/previews/Origins_{Times[nextShot]:00}s.png";
            ScreenCapture.CaptureScreenshot(path);
            nextShot++;
        }
        if (nextShot >= Times.Length)
        {
            running = false;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }
}
