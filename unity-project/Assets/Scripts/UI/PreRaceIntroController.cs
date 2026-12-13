using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PreRaceIntroController : MonoBehaviour
{
    public const float Duration = 5f;

    private const float ApproachEnd = 1.35f;
    private const float RevealStart = 0.72f;
    private const float RevealEnd = 1.25f;
    private const float HoodPassEnd = 2.35f;
    private const float PullbackStart = 2.8f;
    private const float RetractEnd = 3.25f;
    private const float DriveStart = 3.45f;
    private const float IdleRpm = 650f;
    private const float PeakRpm = 1800f;
    private const float SettleRpm = 900f;
    private const float VisualAngularSpeedScale = 0.09f;

    private Camera stageCamera;
    private VehicleController1912 showcaseVehicle;
    private EngineAudio1912 engineAudio;
    private Canvas introCanvas;
    private CanvasGroup introUi;
    private Text rpmText;
    private Transform hoodAnchor;
    private bool createdAnchor;
    private GameObject cutaway;
    private Transform crank;
    private Transform[] pistons;
    private Transform[] rods;
    private Quaternion crankRestRotation;
    private Quaternion[] rodRestRotations;
    private Vector3 crankCenter;
    private Vector3[] pistonRestPositions;
    private Vector3[] rodRestDirections;
    private float[] pistonPhases;
    private float[] wristOffsets;
    private float crankRadius;
    private float rodLength;
    private float crankAngle;
    private float originalFieldOfView;
    private float skipArmedAt;
    private bool isPlaying;
    private bool skipRequested;
    private Vector3 startPosition;
    private Quaternion startRotation;
    private Quaternion vehicleRotation = Quaternion.identity;
    private Vector3 vehiclePosition;
    private Vector3 anchorPosition;
    private Vector3 closeLookAt;
    private Vector3 pullbackPosition;
    private Vector3 pullbackLookAt;
    private float lastFrameTime;
    private Vector3 cutawayBaseScale = Vector3.one;
    private readonly System.Collections.Generic.List<Light> headlamps = new System.Collections.Generic.List<Light>();
    private ParticleSystem launchDust;
    private bool headlampsOn;

    public bool IsPlaying => isPlaying;

    public IEnumerator Play(Camera camera, VehicleController1912 vehicle)
    {
        isPlaying = true;
        skipRequested = false;
        headlampsOn = false;
        skipArmedAt = Time.unscaledTime + 0.12f;
        crankAngle = 0f;
        lastFrameTime = 0f;
        createdAnchor = false;
        stageCamera = camera != null ? camera : Camera.main;
        showcaseVehicle = vehicle;
        engineAudio = showcaseVehicle != null ? showcaseVehicle.GetComponent<EngineAudio1912>() : null;
        if (engineAudio == null && showcaseVehicle != null)
        {
            engineAudio = showcaseVehicle.gameObject.AddComponent<EngineAudio1912>();
            engineAudio.vehicle = showcaseVehicle;
        }
        if (engineAudio != null)
        {
            engineAudio.EnsureInitialized();
            engineAudio.SetSpatialMode(true);
        }

        ResolveHoodAnchor();
        CaptureCameraPath();
        SetupCutaway();
        SetupShowcaseLights();
        SetupLaunchDust();
        SetupUI();

        // Do not let the Enter/Space press that opened the cinematic skip it on its first frame.
        yield return null;
        float elapsed = 0f;
        while (elapsed < Duration && !skipRequested)
        {
            float deltaTime = Mathf.Max(0f, Time.unscaledDeltaTime);
            float previousElapsed = elapsed;
            float previousRpm = SampleRpm(previousElapsed);
            elapsed = Mathf.Min(Duration, elapsed + deltaTime);
            if (skipRequested) break;
            float rpm = SampleRpm(elapsed);
            float integratedTime = elapsed - previousElapsed;
            crankAngle = Mathf.Repeat(crankAngle + (previousRpm + rpm) * 0.5f / 60f * Mathf.PI * 2f * integratedTime * VisualAngularSpeedScale, Mathf.PI * 2f);
            ApplyFrame(elapsed, rpm);
            yield return null;
        }
        Finish();
    }

    private void Update()
    {
        if (!isPlaying || Time.unscaledTime < skipArmedAt) return;
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null) return;
        if (keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame || keyboard.escapeKey.wasPressedThisFrame)
            skipRequested = true;
    }

    private void ResolveHoodAnchor()
    {
        if (showcaseVehicle == null)
        {
            anchorPosition = new Vector3(0f, 1.3f, 0.95f);
            vehiclePosition = Vector3.zero;
            vehicleRotation = Quaternion.identity;
            return;
        }

        vehiclePosition = showcaseVehicle.transform.position;
        vehicleRotation = showcaseVehicle.transform.rotation;
        hoodAnchor = FindTransform(showcaseVehicle.transform, "PreRace_HoodAnchor");
        if (hoodAnchor == null) hoodAnchor = FindTransform(showcaseVehicle.transform, "HoodAnchor");
        if (hoodAnchor == null)
        {
            float anchorHeight = Mathf.Clamp(showcaseVehicle.cameraHoodPosition.y - 0.5f, 0.88f, 1.42f);
            float anchorForward = Mathf.Clamp(showcaseVehicle.cameraHoodPosition.z + 0.25f, 0.68f, 1.28f);
            GameObject anchorObject = new GameObject("PreRace_HoodAnchor");
            anchorObject.transform.SetParent(showcaseVehicle.transform, false);
            anchorObject.transform.localPosition = new Vector3(0f, anchorHeight + 0.025f, anchorForward);
            hoodAnchor = anchorObject.transform;
            createdAnchor = true;
        }
        anchorPosition = hoodAnchor.position;
    }

    private void CaptureCameraPath()
    {
        if (stageCamera != null)
        {
            originalFieldOfView = stageCamera.fieldOfView;
            startPosition = stageCamera.transform.position;
            startRotation = stageCamera.transform.rotation;
        }
        else
        {
            originalFieldOfView = 47f;
            startPosition = vehiclePosition + vehicleRotation * new Vector3(3.8f, 2.55f, 6.9f);
            startRotation = Quaternion.LookRotation(vehiclePosition + vehicleRotation * new Vector3(-0.55f, 0.9f, 0.35f) - startPosition, Vector3.up);
        }

        closeLookAt = anchorPosition + vehicleRotation * Vector3.up * 0.58f;
        pullbackPosition = vehiclePosition + vehicleRotation * new Vector3(-4.9f, 2.45f, -6.9f);
        pullbackLookAt = vehiclePosition + vehicleRotation * new Vector3(0f, 1f, 2.2f);
    }

    private void SetupCutaway()
    {
        GameObject prefab = Resources.Load<GameObject>("PreRace/PreRace_EngineCutaway");
        if (prefab == null)
        {
            Debug.LogWarning("PreRace engine cutaway is missing; continuing the cinematic with camera and engine audio only.", this);
            return;
        }

        cutaway = Instantiate(prefab, anchorPosition, vehicleRotation);
        cutaway.name = "PreRace_EngineCutaway_Instance";
        cutawayBaseScale = cutaway.transform.localScale;
        StripPhysics(cutaway);
        Transform hoodDetails = FindTransform(cutaway.transform, "HoodDetails");
        if (hoodDetails != null)
            hoodDetails.gameObject.SetActive(false);
        foreach (Renderer renderer in cutaway.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        crank = FindTransform(cutaway.transform, "Crank");
        pistons = new Transform[4];
        rods = new Transform[4];
        pistonRestPositions = new Vector3[4];
        rodRestRotations = new Quaternion[4];
        rodRestDirections = new Vector3[4];
        pistonPhases = new float[4];
        wristOffsets = new float[4];
        for (int i = 0; i < 4; i++)
        {
            int number = i + 1;
            pistons[i] = FindTransform(cutaway.transform, "Piston_" + number);
            rods[i] = FindTransform(cutaway.transform, "Rod_" + number);
            Transform crankPin = FindTransform(cutaway.transform, "CrankPin_" + number);
            Transform wristPin = FindTransform(pistons[i], "WristPin_" + number);
            if (crank == null || pistons[i] == null || rods[i] == null || crankPin == null || wristPin == null)
            {
                Debug.LogWarning("Engine cutaway is missing its named motion nodes; continuing without the cutaway.", cutaway);
                Destroy(cutaway);
                cutaway = null;
                crank = null;
                pistons = null;
                rods = null;
                return;
            }

            pistonRestPositions[i] = cutaway.transform.InverseTransformPoint(pistons[i].position);
            Vector3 pinPosition = cutaway.transform.InverseTransformPoint(crankPin.position);
            Vector3 wristPosition = cutaway.transform.InverseTransformPoint(wristPin.position);
            if (i == 0) crankCenter = cutaway.transform.InverseTransformPoint(crank.position);
            Vector3 radial = pinPosition - crankCenter;
            crankRadius = Mathf.Sqrt(radial.x * radial.x + radial.y * radial.y);
            pistonPhases[i] = Mathf.Atan2(radial.x, radial.y);
            rodLength = Vector3.Distance(pinPosition, wristPosition);
            wristOffsets[i] = pistonRestPositions[i].y - wristPosition.y;
            rodRestRotations[i] = rods[i].rotation;
            rodRestDirections[i] = cutaway.transform.TransformDirection(wristPosition - pinPosition).normalized;
        }
        crankRestRotation = crank.rotation;
        cutaway.SetActive(false);
    }

    private static void StripPhysics(GameObject root)
    {
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            Destroy(collider);
        foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true))
            Destroy(body);
    }

    private void SetupUI()
    {
        introCanvas = UIUtils.CreateCanvas("PreRaceIntroCanvas", 21);
        introUi = UIUtils.Rect(introCanvas.transform, "Intro", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero).gameObject.AddComponent<CanvasGroup>();
        introUi.blocksRaycasts = false;
        introUi.interactable = false;
        UIUtils.Panel(introUi.transform, "Rule", new Color(UITheme.Brass.r, UITheme.Brass.g, UITheme.Brass.b, 0.65f), new Vector2(0.04f, 0.918f), new Vector2(0.19f, 0.921f), Vector2.zero, Vector2.zero, false);
        string vehicleName = GameManager.Instance != null ? VehicleCatalog.DisplayName(GameManager.Instance.SelectedVehicleId) : "Russo-Balt C24/55";
        UIUtils.Text(introUi.transform, "Vehicle", vehicleName.ToUpperInvariant() + "  ·  1912", 12, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.04f, 0.935f), new Vector2(0.48f, 0.968f), Vector2.zero, Vector2.zero);
        UIUtils.Text(introUi.transform, "Title", "СЕРДЦЕ МАШИНЫ", 27, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0.04f, 0.862f), new Vector2(0.46f, 0.914f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        UIUtils.Text(introUi.transform, "Skip", "ENTER / ПРОБЕЛ / ESC — СТАРТ", 12, UITheme.Muted, TextAnchor.MiddleLeft, new Vector2(0.04f, 0.055f), new Vector2(0.43f, 0.09f), Vector2.zero, Vector2.zero);
        rpmText = UIUtils.Text(introUi.transform, "Rpm", "650 ОБ/МИН", 23, UITheme.Brass, TextAnchor.MiddleRight, new Vector2(0.77f, 0.052f), new Vector2(0.96f, 0.102f), Vector2.zero, Vector2.zero);
        introUi.alpha = 0f;
    }

    private void ApplyFrame(float time, float rpm)
    {
        float dt = time - lastFrameTime;
        if (dt <= 0f) dt = Time.unscaledDeltaTime;
        lastFrameTime = time;
        if (showcaseVehicle != null) showcaseVehicle.rpm = rpm;
        if (rpmText != null) rpmText.text = Mathf.RoundToInt(rpm) + " ОБ/МИН";
        float uiAlpha = SmoothStep(0f, 0.24f, time) * (1f - SmoothStep(3.72f, Duration, time));
        if (introUi != null) introUi.alpha = uiAlpha;
        ApplyCamera(time);
        ApplyCutawayReveal(time);
        if (cutaway != null && cutaway.activeSelf) ApplyKinematics();

        if (!headlampsOn && time >= 3.15f)
        {
            headlampsOn = true;
            foreach (Light lamp in headlamps)
                if (lamp != null) lamp.intensity = 7f;
        }

        if (time >= DriveStart && showcaseVehicle != null)
        {
            float drive = SmoothStep(DriveStart, Duration, time);
            float distance = Mathf.Lerp(0f, 15f, drive);
            Vector3 carPos = vehiclePosition + vehicleRotation * new Vector3(0f, 0f, distance);
            showcaseVehicle.transform.SetPositionAndRotation(carPos, vehicleRotation);
            showcaseVehicle.SpinWheels(1700f, dt);
            if (launchDust != null)
            {
                launchDust.transform.position = carPos - vehicleRotation * new Vector3(0f, 0f, 1.6f) + Vector3.up * 0.12f;
                ParticleSystem.EmissionModule emission = launchDust.emission;
                emission.rateOverTime = Mathf.Lerp(0f, 26f, drive);
            }
        }
    }

    private void SetupShowcaseLights()
    {
        if (showcaseVehicle == null) return;
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject lampObject = new GameObject("Intro_Headlamp_" + side, typeof(Light));
            lampObject.transform.SetParent(showcaseVehicle.transform, false);
            lampObject.transform.localPosition = new Vector3(side * 0.63f, 0.96f, 1.95f);
            lampObject.transform.localRotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            Light lamp = lampObject.GetComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = new Color(1f, 0.84f, 0.56f);
            lamp.intensity = 0f;
            lamp.range = 16f;
            lamp.spotAngle = 52f;
            lamp.innerSpotAngle = 28f;
            lamp.shadows = LightShadows.None;
            headlamps.Add(lamp);
        }
    }

    private void SetupLaunchDust()
    {
        Texture2D texture = Resources.Load<Texture2D>("Textures/particle_dust");
        if (texture == null) return;
        Material material = RaceMaterialFactory.CreateParticle("IntroLaunchDust", new Color(0.72f, 0.66f, 0.54f, 0.28f), texture);
        GameObject dustObject = new GameObject("IntroLaunchDust", typeof(ParticleSystem));
        launchDust = dustObject.GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = launchDust.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 80;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.8f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.8f);
        main.startColor = new Color(0.72f, 0.66f, 0.54f, 0.24f);
        main.gravityModifier = -0.02f;
        ParticleSystem.ShapeModule shape = launchDust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(1.8f, 0.2f, 0.6f);
        ParticleSystem.EmissionModule emission = launchDust.emission;
        emission.rateOverTime = 0f;
        ParticleSystemRenderer renderer = dustObject.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private void ApplyCamera(float time)
    {
        if (stageCamera == null) return;
        if (time <= ApproachEnd)
        {
            float t = SmootherStep(0f, ApproachEnd, time);
            Vector3 closePosition = CloseCameraPosition(0f);
            Vector3 position = Vector3.Lerp(startPosition, closePosition, t);
            position += vehicleRotation * Vector3.right * Mathf.Sin(t * Mathf.PI) * 0.16f;
            stageCamera.transform.position = position;
            Quaternion closeRotation = Quaternion.LookRotation(closeLookAt - closePosition, Vector3.up);
            stageCamera.transform.rotation = Quaternion.Slerp(startRotation, closeRotation, t);
            stageCamera.fieldOfView = Mathf.Lerp(originalFieldOfView, 42f, t);
            return;
        }

        if (time < HoodPassEnd)
        {
            // The camera keeps moving on its own: it rises from the hood and swings over the
            // front wing while the engine revs, so the shot never sits still.
            float t = SmootherStep(ApproachEnd, HoodPassEnd, time);
            Vector3 from = CloseCameraPosition(1f);
            Vector3 to = anchorPosition + vehicleRotation * new Vector3(2.9f, 1.95f, 3.4f);
            Vector3 control = anchorPosition + vehicleRotation * new Vector3(2.2f, 2.35f, 1.2f);
            stageCamera.transform.position = CubicBezier(from, control, control, to, t);
            Vector3 look = Vector3.Lerp(closeLookAt, vehiclePosition + vehicleRotation * new Vector3(0f, 0.85f, 0.2f), t);
            stageCamera.transform.rotation = Quaternion.LookRotation(look - stageCamera.transform.position, Vector3.up);
            stageCamera.fieldOfView = Mathf.Lerp(42f, 46f, t);
            return;
        }

        if (time < PullbackStart)
        {
            float orbit = SmoothStep(HoodPassEnd, PullbackStart, time);
            Vector3 from = anchorPosition + vehicleRotation * new Vector3(2.9f, 1.95f, 3.4f);
            Vector3 to = anchorPosition + vehicleRotation * new Vector3(3.6f, 2.2f, 2.2f);
            stageCamera.transform.position = Vector3.Lerp(from, to, orbit);
            Vector3 look = vehiclePosition + vehicleRotation * new Vector3(0f, 0.85f, 0.2f);
            stageCamera.transform.rotation = Quaternion.LookRotation(look - stageCamera.transform.position, Vector3.up);
            stageCamera.fieldOfView = 46f;
            return;
        }

        if (time < DriveStart)
        {
            float pullback = SmootherStep(PullbackStart, DriveStart, time);
            Vector3 from = CloseCameraPosition(1f);
            Vector3 controlA = anchorPosition + vehicleRotation * new Vector3(3.8f, 1.75f, -1.2f);
            Vector3 controlB = vehiclePosition + vehicleRotation * new Vector3(-3.8f, 2.7f, -4.1f);
            stageCamera.transform.position = CubicBezier(from, controlA, controlB, pullbackPosition, pullback);
            Quaternion fromRotation = Quaternion.LookRotation(closeLookAt - from, Vector3.up);
            Quaternion toRotation = Quaternion.LookRotation(pullbackLookAt - pullbackPosition, Vector3.up);
            stageCamera.transform.rotation = Quaternion.Slerp(fromRotation, toRotation, pullback);
            stageCamera.fieldOfView = Mathf.Lerp(42f, originalFieldOfView, pullback);
            return;
        }

        float drive = SmoothStep(DriveStart, Duration, time);
        float distance = Mathf.Lerp(0f, 15f, drive);
        Vector3 carPos = vehiclePosition + vehicleRotation * new Vector3(0f, 0f, distance);
        Vector3 camPos = carPos + vehicleRotation * new Vector3(-4.9f, 2.45f, -6.9f);
        stageCamera.transform.position = camPos;
        stageCamera.transform.rotation = Quaternion.LookRotation((carPos + vehicleRotation * new Vector3(0f, 1f, 2.2f)) - camPos, Vector3.up);
        stageCamera.fieldOfView = originalFieldOfView;
    }

    private Vector3 CloseCameraPosition(float orbit)
    {
        float angle = Mathf.Lerp(30f, 62f, orbit) * Mathf.Deg2Rad;
        float radius = Mathf.Lerp(2.9f, 2.55f, orbit);
        Vector3 offset = vehicleRotation * new Vector3(-Mathf.Sin(angle) * radius, 0.98f + orbit * 0.42f + Mathf.Sin(orbit * Mathf.PI) * 0.04f, Mathf.Cos(angle) * radius);
        return anchorPosition + offset;
    }

    private void ApplyCutawayReveal(float time)
    {
        if (cutaway == null) return;
        float reveal = SmoothStep(RevealStart, RevealEnd, time) * (1f - SmoothStep(PullbackStart, RetractEnd, time));
        cutaway.SetActive(reveal > 0.001f);
        if (!cutaway.activeSelf) return;
        cutaway.transform.position = anchorPosition + vehicleRotation * Vector3.up * Mathf.Lerp(-0.34f, 0f, reveal);
        cutaway.transform.localScale = cutawayBaseScale * Mathf.Lerp(0.58f, 0.78f, reveal);
    }

    private void ApplyKinematics()
    {
        crank.rotation = Quaternion.AngleAxis(crankAngle * Mathf.Rad2Deg, cutaway.transform.forward) * crankRestRotation;
        for (int i = 0; i < 4; i++)
        {
            float angle = crankAngle + pistonPhases[i];
            // Unity's positive rotation about +Z maps rim-up to -X; match the visual crank exactly.
            float lateral = -crankRadius * Mathf.Sin(angle);
            float lift = crankRadius * Mathf.Cos(angle);
            float projection = Mathf.Sqrt(Mathf.Max(0.00001f, rodLength * rodLength - lateral * lateral));
            Vector3 pin = new Vector3(crankCenter.x + lateral, crankCenter.y + lift, pistonRestPositions[i].z);
            Vector3 wrist = new Vector3(crankCenter.x, crankCenter.y + lift + projection, pistonRestPositions[i].z);
            pistons[i].position = cutaway.transform.TransformPoint(new Vector3(pistonRestPositions[i].x, wrist.y + wristOffsets[i], pistonRestPositions[i].z));
            rods[i].position = cutaway.transform.TransformPoint((pin + wrist) * 0.5f);
            Vector3 direction = cutaway.transform.TransformDirection(wrist - pin).normalized;
            rods[i].rotation = Quaternion.FromToRotation(rodRestDirections[i], direction) * rodRestRotations[i];
        }
    }

    private static float SampleRpm(float time)
    {
        if (time < 0.8f) return IdleRpm;
        if (time < 1.9f) return Mathf.Lerp(IdleRpm, PeakRpm, SmootherStep(0.8f, 1.9f, time));
        if (time < 2.35f) return PeakRpm;
        if (time < 3.35f) return Mathf.Lerp(PeakRpm, SettleRpm, SmootherStep(2.35f, 3.35f, time));
        if (time < DriveStart) return SettleRpm;
        return Mathf.Lerp(SettleRpm, 2100f, SmoothStep(DriveStart, DriveStart + 0.5f, time));
    }

    private static Vector3 CubicBezier(Vector3 from, Vector3 controlA, Vector3 controlB, Vector3 to, float t)
    {
        float u = 1f - t;
        return u * u * u * from + 3f * u * u * t * controlA + 3f * u * t * t * controlB + t * t * t * to;
    }

    private static Transform FindTransform(Transform root, string name)
    {
        if (root == null) return null;
        if (root.name == name) return root;
        foreach (Transform child in root)
        {
            Transform match = FindTransform(child, name);
            if (match != null) return match;
        }
        return null;
    }

    private static float SmoothStep(float from, float to, float value)
    {
        float t = Mathf.Clamp01((value - from) / Mathf.Max(0.0001f, to - from));
        return t * t * (3f - 2f * t);
    }

    private static float SmootherStep(float from, float to, float value)
    {
        float t = Mathf.Clamp01((value - from) / Mathf.Max(0.0001f, to - from));
        return t * t * t * (t * (t * 6f - 15f) + 10f);
    }

    private void Finish()
    {
        isPlaying = false;
        skipRequested = false;
        if (showcaseVehicle != null) showcaseVehicle.rpm = SettleRpm;
        if (engineAudio != null) engineAudio.SetSpatialMode(true);
        if (stageCamera != null) stageCamera.fieldOfView = originalFieldOfView;
        if (cutaway != null) Destroy(cutaway);
        foreach (Light lamp in headlamps)
            if (lamp != null) Destroy(lamp.gameObject);
        headlamps.Clear();
        if (launchDust != null) Destroy(launchDust.gameObject);
        launchDust = null;
        if (introUi != null) Destroy(introUi.gameObject);
        if (createdAnchor && hoodAnchor != null) Destroy(hoodAnchor.gameObject);
        cutaway = null;
        introUi = null;
        rpmText = null;
        hoodAnchor = null;
    }

    private void OnDisable()
    {
        if (isPlaying) Finish();
    }
}
