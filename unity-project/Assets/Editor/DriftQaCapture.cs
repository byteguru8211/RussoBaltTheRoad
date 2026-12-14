using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>Dev helper: drives the car on the drift ring and reports the real slide angle.</summary>
public static class DriftQaCapture
{
    private static bool running;
    private static bool built;
    private static bool playSeen;
    private static float startTime;
    private static float maxAngle;
    private static float maxSpeed;
    private static VehicleController1912 vehicle;
    private static TrackBuilder builder;
    private static int lastPhase;
    private static float lastTrace;

    [MenuItem("RussoBalt/QA Drift Physics")]
    public static void Run()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        running = true;
        built = false;
        playSeen = false;
        maxAngle = 0f;
        maxSpeed = 0f;
        lastPhase = -1;
        EditorApplication.update += Tick;
        EditorApplication.isPlaying = true;
    }

    private static void Tick()
    {
        if (!running)
            return;
        if (!EditorApplication.isPlaying)
        {
            if (playSeen)
            {
                running = false;
                EditorApplication.update -= Tick;
            }
            return;
        }
        if (!playSeen)
        {
            playSeen = true;
            return;
        }
        if (!built)
        {
            Build();
            if (!built)
                return;
            startTime = Time.realtimeSinceStartup;
            return;
        }
        if (vehicle == null)
            return;

        float elapsed = Time.realtimeSinceStartup - startTime;
        int phase = elapsed < 6f ? 0 : elapsed < 10f ? 1 : elapsed < 13f ? 2 : 3;
        bool handbrake = elapsed > 6.0f && elapsed < 6.6f;
        if (phase != lastPhase)
        {
            lastPhase = phase;
            Debug.Log($"[DriftQA] phase {phase} at {elapsed:F1}s, angle={vehicle.DriftAngleDegrees:F1}, speed={vehicle.SpeedKmh:F0}");
        }
        vehicle.SetInput(new VehicleController1912.VehicleInput
        {
            throttle = phase == 0 ? 1f : phase == 1 ? 0.9f : phase == 2 ? 0.75f : 0.55f,
            steer = phase == 1 ? 0.55f : phase == 2 ? -0.45f : 0f,
            handbrake = handbrake ? 0.8f : 0f
        });
        float angle = Mathf.Abs(vehicle.DriftAngleDegrees);
        maxAngle = Mathf.Max(maxAngle, angle);
        maxSpeed = Mathf.Max(maxSpeed, Mathf.Abs(vehicle.SpeedKmh));
        if (elapsed - lastTrace > 0.5f)
        {
            lastTrace = elapsed;
            Vector3 position = vehicle.transform.position;
            Debug.Log($"[DriftQA] trace {elapsed:F1}s angle={vehicle.DriftAngleDegrees:F1} speed={vehicle.SpeedKmh:F0} pos=({position.x:F1},{position.y:F2},{position.z:F1}) up={vehicle.transform.up.y:F2}");
        }

        if (elapsed > 8.5f && elapsed < 8.6f)
            ScreenCapture.CaptureScreenshot("D:/programming/RussoBaltTheRoad/previews/QA_drift_slide.png");
        if (elapsed > 12f && elapsed < 12.1f)
            ScreenCapture.CaptureScreenshot("D:/programming/RussoBaltTheRoad/previews/QA_drift_exit.png");
        if (elapsed > 15f)
        {
            Debug.Log($"[DriftQA] RESULT maxAngle={maxAngle:F1} maxSpeed={maxSpeed:F0} endAngle={angle:F1} pos={vehicle.transform.position}");
            running = false;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
        }
    }

    private static void Build()
    {
        TrackData data = Resources.Load<TrackData>("Tracks/drift_ring");
        if (data == null)
        {
            Debug.LogError("[DriftQA] drift_ring track is missing.");
            running = false;
            EditorApplication.update -= Tick;
            EditorApplication.isPlaying = false;
            return;
        }
        GameObject trackObject = new GameObject("TrackBuilder");
        builder = trackObject.AddComponent<TrackBuilder>();
        builder.Build(data);
        GameObject prefab = Resources.Load<GameObject>("Vehicles/russo_balt_c24_55");
        if (prefab == null)
        {
            Debug.LogError("[DriftQA] vehicle prefab is missing.");
            return;
        }
        builder.GridPose(0, out Vector3 position, out Quaternion rotation);
        GameObject car = Object.Instantiate(prefab, position + Vector3.up * 0.05f, rotation);
        vehicle = car.GetComponent<VehicleController1912>();
        vehicle.isPlayer = true;
        vehicle.SetSurfaceGrip(data.surfaceGrip);
        vehicle.SetDriftSetup(true);
        vehicle.StartEngineImmediately();
        VehicleInput1912 input = car.GetComponent<VehicleInput1912>();
        if (input != null)
            input.enabled = false;
        car.AddComponent<CollisionSpy>();
        built = true;
    }

    private sealed class CollisionSpy : MonoBehaviour
    {
        private void OnCollisionEnter(Collision collision)
        {
            Debug.LogWarning($"[DriftQA] hit '{collision.collider.name}' on '{collision.collider.transform.parent?.name}' at {Time.realtimeSinceStartup:F1} speed={collision.relativeVelocity.magnitude:F1}");
        }
    }
}
