using System;
using System.Collections.Generic;
using Unity.Netcode.Components;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class VehicleController1912 : MonoBehaviour
{
    [Serializable]
    public struct VehicleInput
    {
        public float throttle;
        public float brake;
        public float steer;
        public float clutch;
        public float handbrake;
        public bool boost;
    }

    [Header("Wheels")]
    public WheelCollider frontLeft;
    public WheelCollider frontRight;
    public WheelCollider rearLeft;
    public WheelCollider rearRight;
    public Transform frontLeftSteerVisual;
    public Transform frontRightSteerVisual;
    public Transform frontLeftSpinVisual;
    public Transform frontRightSpinVisual;
    public Transform rearLeftSpinVisual;
    public Transform rearRightSpinVisual;
    public Transform steeringWheelVisual;
    public Vector3 steeringWheelAxis = new Vector3(0f, 0.777f, 0.630f);
    public float steeringWheelRatio = 4f;

    [Header("Camera mounts")]
    public Vector3 cameraChasePosition = new Vector3(0f, 2.7f, -6.2f);
    public Vector3 cameraChaseLookAt = new Vector3(0f, 0.9f, 2f);
    public Vector3 cameraHoodPosition = new Vector3(0.31f, 1.55f, 0.62f);
    public Vector3 cameraHoodLookAt = new Vector3(0.31f, 1.35f, 14f);
    public Vector3 cameraCockpitPosition = new Vector3(0.27f, 1.52f, 0.12f);
    public Vector3 cameraCockpitLookAt = new Vector3(0.27f, 1.36f, 15f);
    public float cameraOrbitDistance = 7.4f;

    [Header("Period setup")]
    public float mass = 1300f;
    public float engineTorque = 310f;
    public float maxSteerAngle = 30f;
    public float maxBrakeTorque = 2600f;
    public float finalDrive = 3.8f;
    public float wheelRadius = 0.44f;
    public float surfaceGrip = 1f;
    public float wheelHandlingMultiplier = 1f;
    public bool isPlayer = true;

    [Header("Race tuning")]
    [Tooltip("Period cars keep their modest engine torque, but the race build adds a consistent multiplier so every car feels alive without changing the historical power hierarchy.")]
    public float racePowerMultiplier = 1.34f;
    public float raceRpmLimiter = 3000f;
    public float raceShiftUpRpm = 2750f;
    public float raceShiftDownRpm = 900f;
    public float raceLaunchRpm = 1400f;
    [Range(0.5f, 1f)]
    public float raceDragMultiplier = 0.84f;

    [Header("Transmission")]
    public bool automaticTransmission = true;
    public float idleRpm = 650f;
    public float launchRpm = 1200f;
    public float rpmLimiter = 2300f;
    public float shiftUpRpm = 2050f;
    public float shiftDownRpm = 850f;
    public AnimationCurve torqueCurve;

    [Header("Road and aerodynamics")]
    public float frontBrakeShare = 0.6f;
    public float drivelineEfficiency = 0.85f;
    public float dragArea = 0.85f;
    public float downforceCoefficient = 1.25f;
    public float rollingResistance = 0.018f;
    public float speedSensitiveRollStability = 1.8f;
    public float speedSensitiveYawStability = 0.65f;

    [Header("Drift")]
    [Tooltip("Drift setup lowers the rear grip and lets the car rotate, so a real slide is possible.")]
    public bool driftSetup;
    public float driftRearGripMultiplier = 0.78f;
    public float driftYawAssist = 0.7f;
    public float driftHandbrakeShare = 0.28f;

    [Header("State")]
    public int gear = 1;
    public bool engineRunning;
    public float rpm = 600f;
    public float fuel = 100f;
    public float temperature = 20f;
    public float damage;
    public float distanceSinceReset;
    public float handCrankTimer;

    [Header("Engine heat")]
    [Tooltip("Temperature at which the driver starts to see a warning.")]
    public float heatWarningTemperature = 104f;
    [Tooltip("Sustained temperature above this value cooks the engine.")]
    public float overheatTemperature = 112f;
    [Tooltip("Hard failure temperature: the engine seizes and needs a repair.")]
    public float engineFailureTemperature = 118f;
    [Tooltip("Seconds spent above the overheat threshold before the engine fails.")]
    public float overheatFailureTime = 18f;
    [Tooltip("A blown engine cannot be restarted until the car is repaired.")]
    public bool engineBlown;
    public float overheatTimer;

    // Indexed by gear + 1: reverse, neutral, then four forward ratios.
    private static readonly float[] GearRatios = { -3.2f, 0f, 3.4f, 2.05f, 1.3f, 0.76f };
    private const float FrontForwardStiffness = 2f;
    private const float RearForwardStiffness = 2.1f;
    private const float FrontSideStiffness = 1.55f;
    private const float RearSideStiffness = 1.65f;
    private const float AirDensity = 1.225f;
    private const float LaunchAssistMaxSpeedMps = 2f;
    private const float BoostDrainPerSecond = 0.35f;
    private const float BoostRechargePerSecond = 0.08f;
    private const float BoostRechargeDelay = 1.2f;
    private const float BoostTorqueMultiplier = 1.25f;

    private Rigidbody body;
    private VehicleInput input;
    private float clutchEngagement = 1f;
    private float steeringVisualAngle;
    private Vector3 lastPosition;
    private float repairCooldown;
    private float shiftCooldown;
    private float shiftClutchFloor;
    private bool simulationEnabled = true;
    private int requestedGear = 1;
    private float boostCharge = 1f;
    private float boostRechargeTimer;
    private bool boostActive;
    private Quaternion steeringWheelRestRotation;
    private TrackSurface1912.SurfaceKind currentSurface = TrackSurface1912.SurfaceKind.Dirt;
    private float surfaceRollingMultiplier = 1f;
    private readonly List<Transform> frontLeftSteerVisuals = new List<Transform>();
    private readonly List<Transform> frontRightSteerVisuals = new List<Transform>();
    private readonly List<Transform> frontLeftSpinVisuals = new List<Transform>();
    private readonly List<Transform> frontRightSpinVisuals = new List<Transform>();
    private readonly List<Transform> rearLeftSpinVisuals = new List<Transform>();
    private readonly List<Transform> rearRightSpinVisuals = new List<Transform>();

    public float SteeringVisualAngle => steeringVisualAngle;

    /// <summary>Signed angle between the car's nose and its direction of travel. Positive is a left-hand slide.</summary>
    public float DriftAngleDegrees
    {
        get
        {
            if (body == null)
                return 0f;
            Vector3 velocity = body.linearVelocity;
            velocity.y = 0f;
            if (velocity.magnitude < 3f)
                return 0f;
            return Vector3.SignedAngle(transform.forward, velocity, Vector3.up);
        }
    }

    public void SetDriftSetup(bool enabled)
    {
        driftSetup = enabled;
        ConfigureWheels();
    }
    public float SpeedKmh => body != null ? ForwardSpeedMps * 3.6f : 0f;
    public float ForwardSpeedMps => body != null ? Vector3.Dot(body.linearVelocity, transform.forward) : 0f;
    public float PlanarSpeedMps
    {
        get
        {
            if (body == null)
                return 0f;
            Vector3 velocity = body.linearVelocity;
            velocity.y = 0f;
            return velocity.magnitude;
        }
    }

    public VehicleInput CurrentInput => input;
    public float Throttle => input.throttle;
    public float GearDisplay => gear < 0 ? 0f : gear;
    public bool Reverse => gear < 0;
    public bool SimulationEnabled => simulationEnabled;
    public float BoostCharge => Mathf.Clamp01(Finite(boostCharge));
    public bool BoostActive => boostActive;
    public bool NitroInstalled { get; private set; } = false;
    public bool Overheating => temperature >= overheatTemperature;
    public bool HeatWarning => temperature >= heatWarningTemperature;
    public int ShiftRequestId { get; private set; }
    public int RequestedGear => requestedGear;
    public int StartRequestId { get; private set; }
    public int ResetRequestId { get; private set; }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        if (GameManager.Instance != null && GameManager.Instance.Settings != null)
            automaticTransmission = GameManager.Instance.Settings.automaticTransmission;
        body.mass = Mathf.Max(100f, mass);
        body.centerOfMass = new Vector3(0f, 0.42f, 0f);
        body.linearDamping = 0.025f;
        body.angularDamping = 0.85f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        lastPosition = body.position;
        requestedGear = gear;
        boostCharge = 1f;
        boostActive = false;
        boostRechargeTimer = 0f;
        if (launchRpm <= 0f)
            launchRpm = 1200f;
        ApplyPeriodRaceTune();
        if (torqueCurve == null || torqueCurve.length == 0)
        {
            // A broad, naturally aspirated period torque curve, followed by a soft rev limit.
            float span = Mathf.Max(1f, rpmLimiter - idleRpm);
            torqueCurve = new AnimationCurve(
                new Keyframe(0f, 0.72f),
                new Keyframe(idleRpm, 0.80f),
                new Keyframe(idleRpm + span * 0.28f, 0.98f),
                new Keyframe(idleRpm + span * 0.55f, 1f),
                new Keyframe(idleRpm + span * 0.82f, 0.87f),
                new Keyframe(rpmLimiter * 0.97f, 0.55f),
                new Keyframe(rpmLimiter, 0f));
        }
        CanonicalizeWheelVisuals();
        if (steeringWheelVisual != null)
        {
            steeringWheelRestRotation = steeringWheelVisual.localRotation;
            ApplyRimSteeringAxis();
        }
        ConfigureWheels();
    }

    private void ApplyPeriodRaceTune()
    {
        engineTorque *= Mathf.Max(1f, racePowerMultiplier);
        rpmLimiter = Mathf.Max(rpmLimiter, raceRpmLimiter);
        shiftUpRpm = Mathf.Clamp(Mathf.Max(shiftUpRpm, raceShiftUpRpm), idleRpm + 200f, rpmLimiter * 0.96f);
        shiftDownRpm = Mathf.Clamp(Mathf.Max(shiftDownRpm, raceShiftDownRpm), idleRpm, shiftUpRpm - 200f);
        launchRpm = Mathf.Clamp(Mathf.Max(launchRpm, raceLaunchRpm), idleRpm, rpmLimiter * 0.8f);
        dragArea *= Mathf.Clamp(raceDragMultiplier, 0.5f, 1f);
    }

    private void ApplyRimSteeringAxis()
    {
        Transform rim = FindSteeringRim(steeringWheelVisual);
        if (rim == null)
            return;
        Vector3 localAxis = steeringWheelVisual.InverseTransformDirection(rim.forward);
        if (localAxis.sqrMagnitude < 0.0001f || !IsFiniteVector(localAxis))
            return;
        localAxis.Normalize();
        // Keep the authored spin direction: the old axis is the reference hemisphere.
        if (steeringWheelAxis.sqrMagnitude > 0.0001f && Vector3.Dot(localAxis, steeringWheelAxis) < 0f)
            localAxis = -localAxis;
        steeringWheelAxis = localAxis;
    }

    private static Transform FindSteeringRim(Transform pivot)
    {
        if (pivot == null)
            return null;
        foreach (Transform candidate in pivot.GetComponentsInChildren<Transform>(true))
        {
            if (candidate == pivot)
                continue;
            if (candidate.name.IndexOf("Rim", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return candidate;
        }
        return null;
    }

    private static bool IsFiniteVector(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z)
            && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
    }

    private void CanonicalizeWheelVisuals()
    {
        frontLeftSteerVisuals.Clear();
        frontRightSteerVisuals.Clear();
        frontLeftSpinVisuals.Clear();
        frontRightSpinVisuals.Clear();
        rearLeftSpinVisuals.Clear();
        rearRightSpinVisuals.Clear();
        foreach (Transform candidate in GetComponentsInChildren<Transform>(true))
        {
            string name = candidate.name;
            bool steer = name.EndsWith("_steer", System.StringComparison.OrdinalIgnoreCase);
            bool spin = name.EndsWith("_spin", System.StringComparison.OrdinalIgnoreCase);
            if (name.IndexOf("wheel_", System.StringComparison.OrdinalIgnoreCase) < 0
                || name.IndexOf("spare", System.StringComparison.OrdinalIgnoreCase) >= 0
                || (!steer && !spin))
                continue;
            Vector3 local = transform.InverseTransformPoint(candidate.position);
            bool front = local.z >= 0f;
            bool left = local.x < 0f;
            if (steer)
            {
                if (front && left) frontLeftSteerVisuals.Add(candidate);
                else if (front) frontRightSteerVisuals.Add(candidate);
            }
            else
            {
                if (front && left) frontLeftSpinVisuals.Add(candidate);
                else if (front) frontRightSpinVisuals.Add(candidate);
                else if (left) rearLeftSpinVisuals.Add(candidate);
                else rearRightSpinVisuals.Add(candidate);
            }
        }
        if (frontLeftSteerVisuals.Count > 0) frontLeftSteerVisual = frontLeftSteerVisuals[0];
        if (frontRightSteerVisuals.Count > 0) frontRightSteerVisual = frontRightSteerVisuals[0];
        if (frontLeftSpinVisuals.Count > 0) frontLeftSpinVisual = frontLeftSpinVisuals[0];
        if (frontRightSpinVisuals.Count > 0) frontRightSpinVisual = frontRightSpinVisuals[0];
        if (rearLeftSpinVisuals.Count > 0) rearLeftSpinVisual = rearLeftSpinVisuals[0];
        if (rearRightSpinVisuals.Count > 0) rearRightSpinVisual = rearRightSpinVisuals[0];
        AddValidWheelVisual(frontLeftSteerVisuals, frontLeftSteerVisual, true);
        AddValidWheelVisual(frontRightSteerVisuals, frontRightSteerVisual, true);
        AddValidWheelVisual(frontLeftSpinVisuals, frontLeftSpinVisual, false);
        AddValidWheelVisual(frontRightSpinVisuals, frontRightSpinVisual, false);
        AddValidWheelVisual(rearLeftSpinVisuals, rearLeftSpinVisual, false);
        AddValidWheelVisual(rearRightSpinVisuals, rearRightSpinVisual, false);
        AlignWheelCollider(frontLeft, frontLeftSpinVisual);
        AlignWheelCollider(frontRight, frontRightSpinVisual);
        AlignWheelCollider(rearLeft, rearLeftSpinVisual);
        AlignWheelCollider(rearRight, rearRightSpinVisual);
    }

    private static void AddValidWheelVisual(List<Transform> visuals, Transform assigned, bool steer)
    {
        if (visuals.Count > 0 || assigned == null)
            return;
        string suffix = steer ? "_steer" : "_spin";
        string name = assigned.name;
        if (name.IndexOf("wheel_", System.StringComparison.OrdinalIgnoreCase) >= 0
            && name.IndexOf("spare", System.StringComparison.OrdinalIgnoreCase) < 0
            && name.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase))
            visuals.Add(assigned);
    }

    private void AlignWheelCollider(WheelCollider wheel, Transform visual)
    {
        if (wheel == null || visual == null) return;
        Vector3 local = transform.InverseTransformPoint(visual.position);
        Vector3 colliderPosition = wheel.transform.localPosition;
        colliderPosition.z = local.z;
        wheel.transform.localPosition = colliderPosition;
    }

    private void ConfigureWheels()
    {
        ConfigureWheel(frontLeft, FrontForwardStiffness, FrontSideStiffness, false);
        ConfigureWheel(frontRight, FrontForwardStiffness, FrontSideStiffness, false);
        ConfigureWheel(rearLeft, RearForwardStiffness, RearSideStiffness, true);
        ConfigureWheel(rearRight, RearForwardStiffness, RearSideStiffness, true);
    }

    private void ConfigureWheel(WheelCollider wheel, float forwardStiffness, float sideStiffness, bool rear)
    {
        if (wheel == null)
            return;
        wheel.radius = Mathf.Max(0.1f, wheelRadius);
        wheel.suspensionDistance = 0.18f;
        float snowFactor = currentSurface == TrackSurface1912.SurfaceKind.Snow ? 0.92f : 1f;
        float damperFactor = currentSurface == TrackSurface1912.SurfaceKind.Snow ? 0.86f : 1f;
        wheel.suspensionSpring = new JointSpring { spring = Mathf.Max(18000f, mass * 32f) * snowFactor, damper = Mathf.Max(3000f, mass * 5.5f) * damperFactor, targetPosition = 0.5f };
        float surfaceFactor = currentSurface switch
        {
            TrackSurface1912.SurfaceKind.Ice => 0.55f,
            TrackSurface1912.SurfaceKind.Snow => 0.9f,
            TrackSurface1912.SurfaceKind.Grass => 0.7f,
            TrackSurface1912.SurfaceKind.Cobblestone => 0.96f,
            TrackSurface1912.SurfaceKind.Asphalt => 1f,
            _ => 1f
        };
        float grip = Mathf.Clamp(surfaceGrip * wheelHandlingMultiplier * surfaceFactor, 0.12f, 1.6f);
        WheelFrictionCurve forward = wheel.forwardFriction;
        forward.stiffness = forwardStiffness * grip;
        WheelFrictionCurve sideways = wheel.sidewaysFriction;
        float sideGrip = grip * (rear && driftSetup ? driftRearGripMultiplier : 1f);
        sideways.stiffness = sideStiffness * sideGrip;
        // A slide needs a wide, forgiving friction curve at the limit, not a hard snap.
        if (rear && driftSetup)
        {
            forward.extremumSlip = 0.5f;
            forward.extremumValue = 1f;
            forward.asymptoteSlip = 1.4f;
            forward.asymptoteValue = 0.75f;
            sideways.extremumSlip = 0.34f;
            sideways.extremumValue = 0.9f;
            sideways.asymptoteSlip = 1.35f;
            sideways.asymptoteValue = 0.62f;
        }
        wheel.forwardFriction = forward;
        wheel.sidewaysFriction = sideways;
    }

    public void SetSurfaceGrip(float value)
    {
        surfaceGrip = Mathf.Clamp(value, 0.15f, 1.5f);
        ConfigureWheels();
    }

    public void SetNitroInstalled(bool installed)
    {
        NitroInstalled = installed;
        if (!installed)
        {
            boostActive = false;
            boostRechargeTimer = 0f;
        }
    }

    public void ApplyWheelDesign(string wheelId)
    {
        WheelCosmetics1912 cosmetics = GetComponent<WheelCosmetics1912>();
        if (cosmetics == null)
            cosmetics = gameObject.AddComponent<WheelCosmetics1912>();
        cosmetics.ApplyWheelDesign(wheelId, wheelRadius);
        wheelHandlingMultiplier = wheelId switch
        {
            "wheel_wire" => 1.06f,
            "wheel_wood_sport" => 1.14f,
            "wheel_steel_disc" => 1.04f,
            _ => 1f
        };
        ConfigureWheels();
    }

    public void SetBodyColor(int colorIndex)
    {
        Color[] colors =
        {
            Color.white,
            new Color(0.72f, 0.18f, 0.16f),
            new Color(0.16f, 0.28f, 0.62f),
            new Color(0.18f, 0.42f, 0.22f),
            new Color(0.12f, 0.12f, 0.14f),
            new Color(0.72f, 0.58f, 0.24f)
        };
        Color color = colors[Mathf.Clamp(colorIndex, 0, colors.Length - 1)];
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            string name = renderer.name.ToLowerInvariant();
            // Paint only the actual paintable body surfaces (mesh/material names containing "Paint").
            bool isPaint = name.Contains("paint");
            if (!isPaint)
                continue;
            foreach (Material material in renderer.materials)
                if (material != null && material.HasProperty("_Color"))
                    material.color = color;
        }
    }

    public void SetInput(VehicleInput value)
    {
        input = new VehicleInput
        {
            throttle = SanitizeAxis(value.throttle),
            brake = SanitizeAxis(value.brake),
            steer = Mathf.Clamp(Finite(value.steer), -1f, 1f),
            clutch = SanitizeAxis(value.clutch),
            handbrake = SanitizeAxis(value.handbrake),
            boost = value.boost
        };
    }

    private static float SanitizeAxis(float value)
    {
        return Mathf.Clamp01(Finite(value));
    }

    private static float Finite(float value)
    {
        return float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
    }

    public void SetSimulationEnabled(bool value)
    {
        simulationEnabled = value;
        if (!value)
        {
            SetInput(default);
            boostActive = false;
            ClearWheelControls();
        }
    }

    public void SetTransmissionMode(bool automatic)
    {
        automaticTransmission = automatic;
        shiftCooldown = 0f;
    }

    public void ApplyNetworkState(int networkGear, bool running, float networkRpm, float networkThrottle,
        float networkFuel = 100f, float networkTemperature = 20f, float networkDamage = 0f, float networkSteer = 0f, float networkDistance = 0f,
        int networkRequestedGear = int.MinValue, float networkBoostCharge = 1f, bool networkBoostActive = false)
    {
        gear = Mathf.Clamp(networkGear, -1, 4);
        requestedGear = networkRequestedGear >= -1 ? Mathf.Clamp(networkRequestedGear, -1, 4) : gear;
        engineRunning = running;
        rpm = Mathf.Clamp(networkRpm, 0f, rpmLimiter);
        fuel = Mathf.Clamp(networkFuel, 0f, 100f);
        temperature = Mathf.Clamp(networkTemperature, 20f, 150f);
        damage = Mathf.Clamp(networkDamage, 0f, 100f);
        distanceSinceReset = Mathf.Max(0f, networkDistance);
        boostCharge = Mathf.Clamp01(Finite(networkBoostCharge));
        boostActive = NitroInstalled && networkBoostActive && boostCharge > 0f;
        boostRechargeTimer = 0f;
        if (running)
            handCrankTimer = 0f;
        input.throttle = SanitizeAxis(networkThrottle);
        steeringVisualAngle = Mathf.Clamp(Finite(networkSteer), -1f, 1f) * maxSteerAngle;
    }

    public void TryStartEngine()
    {
        if (engineRunning || engineBlown || fuel <= 0f || handCrankTimer > 0f)
            return;
        StartRequestId++;
        handCrankTimer = 1.4f;
        GetComponent<EngineAudio1912>()?.PlayStarter();
        Invoke(nameof(CompleteStart), 1.1f);
    }

    public void StartEngineImmediately()
    {
        if (engineBlown || fuel <= 0f || temperature >= engineFailureTemperature)
            return;
        CancelInvoke(nameof(CompleteStart));
        engineRunning = true;
        handCrankTimer = 0f;
        rpm = Mathf.Max(idleRpm, rpm);
        temperature = Mathf.Max(72f, temperature);
        StartRequestId++;
        if (isPlayer && AchievementSystem.Instance != null)
            AchievementSystem.Instance.Unlock("first_start");
    }

    private void CompleteStart()
    {
        engineRunning = true;
        rpm = idleRpm;
        handCrankTimer = 0f;
        if (isPlayer && AchievementSystem.Instance != null)
            AchievementSystem.Instance.Unlock("first_start");
    }

    public void ShiftUp() => ShiftTo(gear + 1);
    public void ShiftDown() => ShiftTo(gear - 1);

    public void ShiftTo(int nextGear)
    {
        nextGear = Mathf.Clamp(nextGear, -1, 4);
        if (nextGear == gear && nextGear == requestedGear)
            return;
        ShiftRequestId++;
        ShiftGear(nextGear);
    }

    private void ShiftGear(int nextGear, bool automaticShift = false)
    {
        requestedGear = nextGear;
        if (nextGear == gear)
            return;
        bool downshift = nextGear < gear;
        gear = nextGear;
        GetComponent<EngineAudio1912>()?.PlayGearShift();
        shiftClutchFloor = automaticShift ? downshift ? 0.7f : 0.45f : 0.25f;
        clutchEngagement = Mathf.Max(clutchEngagement, shiftClutchFloor);
        shiftCooldown = automaticShift ? downshift ? 0.25f : 0.45f : 0.65f;
        rpm = Mathf.Max(rpm, idleRpm);
    }

    public void Repair(float amount = 35f)
    {
        damage = Mathf.Max(0f, damage - amount);
        temperature = Mathf.Clamp(temperature - 45f, 20f, 95f);
        fuel = Mathf.Min(100f, fuel + 15f);
        overheatTimer = 0f;
        engineBlown = false;
        engineRunning = false;
        repairCooldown = 8f;
        if (isPlayer && AchievementSystem.Instance != null)
            AchievementSystem.Instance.Unlock("repair");
    }

    public void ResetVehicle()
    {
        ResetRequestId++;
        Vector3 position;
        Quaternion rotation;
        TrackBuilder track = RaceManager.Instance != null ? RaceManager.Instance.TrackBuilder : null;
        if (track != null && track.Samples != null && track.Samples.Count > 0)
        {
            // Place the car on the nearest road centre so repeated resets cannot stack height
            // and a stuck car is pulled back onto the track instead of deeper into the shoulder.
            float along = track.DistanceAlongTrack(body != null ? body.position : transform.position);
            track.FrameAtDistance(along, out Vector3 point, out Vector3 tangent, out Vector3 right, out Vector3 normal);
            float heightOffset = track.RoadHeightOffsetAtDistance(along);
            position = point + normal * heightOffset + Vector3.up * 0.5f;
            rotation = Quaternion.LookRotation(tangent, normal);
        }
        else
        {
            position = body != null ? body.position : transform.position;
            rotation = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        }
        PlaceAt(position, rotation);
        distanceSinceReset = 0f;
        lastPosition = position;
    }

    /// <summary>Places a vehicle through the same networked rigidbody path used for normal motion.</summary>
    public void PlaceAt(Vector3 position, Quaternion rotation)
    {
        if (body == null)
            return;
        NetworkRigidbody networkedBody = GetComponent<NetworkRigidbody>();
        if (networkedBody != null)
        {
            networkedBody.SetPosition(position);
            networkedBody.SetRotation(rotation);
            if (!body.isKinematic)
            {
                networkedBody.SetLinearVelocity(Vector3.zero);
                networkedBody.SetAngularVelocity(Vector3.zero);
            }
        }
        else
        {
            body.position = position;
            body.rotation = rotation;
            if (!body.isKinematic)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }
        }
        transform.SetPositionAndRotation(position, rotation);
        NetworkTransform networkedTransform = GetComponent<NetworkTransform>();
        if (networkedTransform != null && networkedTransform.CanCommitToTransform)
            networkedTransform.Teleport(position, rotation, transform.lossyScale);
        body.WakeUp();
    }

    private void FixedUpdate()
    {
        if (body == null)
            return;
        float dt = Time.fixedDeltaTime;
        repairCooldown = Mathf.Max(0f, repairCooldown - dt);
        handCrankTimer = Mathf.Max(0f, handCrankTimer - dt);
        shiftCooldown = Mathf.Max(0f, shiftCooldown - dt);

        if (!simulationEnabled || body.isKinematic)
        {
            // Disabled client copies only mirror replicated boost state; they never spend or regenerate it.
            if (simulationEnabled)
                boostActive = false;
            ClearWheelControls();
            if (isPlayer)
            {
                float visualSteer = Mathf.Clamp(input.steer, -1f, 1f) * maxSteerAngle;
                steeringVisualAngle = Mathf.Lerp(steeringVisualAngle, visualSteer, dt * 8f);
                if (frontLeft != null) frontLeft.steerAngle = steeringVisualAngle;
                if (frontRight != null) frontRight.steerAngle = steeringVisualAngle;
            }
            UpdateVisuals(dt);
            return;
        }

        float forwardSpeed = ForwardSpeedMps;
        float planarSpeed = PlanarSpeedMps;
        UpdateSurfaceFromWheels();
        float steerFalloff = driftSetup ? 0.03f : 0.028f;
        float steerTarget = input.steer * maxSteerAngle / (1f + planarSpeed * steerFalloff);
        if (driftSetup)
        {
            // The front wheels unwind as the slide grows, which is the counter-steer a driver adds.
            // Without it a held key spun the car all the way round.
            float slipAngle = Mathf.Abs(DriftAngleDegrees);
            if (slipAngle > 20f)
                steerTarget *= Mathf.Clamp01(1f - (slipAngle - 20f) / 26f);
        }
        steerTarget = Mathf.Clamp(steerTarget, -maxSteerAngle, maxSteerAngle);
        if (frontLeft != null)
            frontLeft.steerAngle = Mathf.Lerp(frontLeft.steerAngle, steerTarget, dt * 6f);
        if (frontRight != null)
            frontRight.steerAngle = Mathf.Lerp(frontRight.steerAngle, steerTarget, dt * 6f);
        steeringVisualAngle = Mathf.Lerp(steeringVisualAngle, steerTarget, dt * 6f);

        float roadGrade = GetRoadGrade();
        UpdateAutomaticTransmission(forwardSpeed, roadGrade);
        float ratio = GearRatio(gear);

        bool automaticClutch = GameManager.Instance != null && GameManager.Instance.Settings.automaticClutch;
        float targetClutch = 1f - input.clutch;
        if (automaticClutch && input.clutch <= 0.05f)
            targetClutch = 1f;
        if (automaticClutch && Mathf.Abs(forwardSpeed) < 1f && input.brake > 0.5f)
            targetClutch = 0.15f;
        if (shiftCooldown > 0f)
            targetClutch = Mathf.Min(targetClutch, shiftClutchFloor);
        clutchEngagement = Mathf.MoveTowards(clutchEngagement, targetClutch, dt * 2.4f);

        float wheelRpm = forwardSpeed / Mathf.Max(0.1f, wheelRadius) * 60f / (2f * Mathf.PI);
        float targetRpm = idleRpm + Mathf.Abs(wheelRpm * ratio * finalDrive);
        if (input.clutch > 0.7f && engineRunning)
            targetRpm = idleRpm + input.throttle * (rpmLimiter - idleRpm) * 0.78f;
        bool lowSpeedAssist = gear > 0 && Mathf.Abs(forwardSpeed) < LaunchAssistMaxSpeedMps
            && input.throttle > 0.05f && input.brake <= 0.05f && input.handbrake <= 0.05f && shiftCooldown <= 0f;
        if (lowSpeedAssist)
            targetRpm = Mathf.Max(targetRpm, launchRpm + Mathf.Max(0f, roadGrade) * 700f);
        targetRpm = Mathf.Clamp(targetRpm, idleRpm, rpmLimiter);
        rpm = Mathf.Lerp(rpm, targetRpm, dt * 6f);

        if (fuel <= 0f)
            engineRunning = false;

        UpdateBoost(dt);
        float torqueFactor = Mathf.Clamp(1f - damage / 140f, 0.35f, 1f);
        float curveTorque = torqueCurve != null ? torqueCurve.Evaluate(rpm) : 1f;
        float limiterFactor = rpm >= rpmLimiter * 0.995f ? 0f : 1f;
        float engineTorqueNow = engineRunning
            ? engineTorque * Mathf.Max(0f, curveTorque) * torqueFactor * input.throttle * clutchEngagement * limiterFactor * (boostActive ? BoostTorqueMultiplier : 1f)
            : 0f;
        float motorTorque = engineTorqueNow * ratio * finalDrive * drivelineEfficiency;
        float rearMotorTorque = motorTorque * 0.5f;
        if (rearLeft != null) rearLeft.motorTorque = rearMotorTorque;
        if (rearRight != null) rearRight.motorTorque = rearMotorTorque;
        if (frontLeft != null) frontLeft.motorTorque = 0f;
        if (frontRight != null) frontRight.motorTorque = 0f;

        float serviceBrake = input.brake * maxBrakeTorque;
        float frontBrake = serviceBrake * frontBrakeShare + input.handbrake * maxBrakeTorque * 0.15f;
        float rearBrake = serviceBrake * (1f - frontBrakeShare) + input.handbrake * maxBrakeTorque * (driftSetup ? driftHandbrakeShare : 0.85f);
        if (frontLeft != null) frontLeft.brakeTorque = frontBrake;
        if (frontRight != null) frontRight.brakeTorque = frontBrake;
        if (rearLeft != null) rearLeft.brakeTorque = rearBrake;
        if (rearRight != null) rearRight.brakeTorque = rearBrake;

        ApplyAeroAndStability(planarSpeed);
        if (driftSetup)
            ApplyDriftAssist(dt, planarSpeed);

        if (engineRunning)
        {
            fuel = Mathf.Max(0f, fuel - (0.012f + input.throttle * 0.055f) * dt);
            // Heat comes from load (throttle x revs); airflow at speed carries part of it away.
            // A period engine has no real radiator margin: holding the throttle flat for a long
            // time still creeps towards the red zone, while a climb in a low gear cooks it fast.
            float rpmLoad = Mathf.Clamp01(rpm / Mathf.Max(1f, rpmLimiter));
            float load = Mathf.Clamp01(input.throttle) * Mathf.Lerp(0.30f, 1f, rpmLoad);
            float airflow = Mathf.Clamp01(planarSpeed / 30f);
            // Light throttle cruising sits comfortably at 80-95 degrees. A sustained full-throttle
            // run levels off just above the warning band, and low-speed slogging heads for boiling.
            float heatTarget = 76f + load * 49f - airflow * 8f;
            // Rivals cannot nurse a temperature gauge, so their engines only warm up;
            // the player's car is the one that can be cooked by a long flat-out run.
            if (!isPlayer) heatTarget = 76f + (heatTarget - 76f) * 0.4f;
            heatTarget = Mathf.Clamp(heatTarget, 70f, 128f);
            float heatRate = heatTarget > temperature ? 1.9f : 1.35f;
            temperature = Mathf.MoveTowards(temperature, heatTarget, heatRate * dt);
            temperature = Mathf.Min(temperature, 132f);
            if (temperature >= overheatTemperature)
            {
                // How far past the warning line the needle is decides how fast the engine suffers.
                float severity = Mathf.Clamp01((temperature - overheatTemperature) / 9f);
                overheatTimer += dt * Mathf.Lerp(0.35f, 1.6f, severity);
                if (isPlayer) damage = Mathf.Clamp(damage + Mathf.Lerp(0.25f, 2.2f, severity) * dt, 0f, 100f);
            }
            else
            {
                overheatTimer = Mathf.Max(0f, overheatTimer - dt * 0.8f);
            }
            if (!engineBlown && overheatTimer >= overheatFailureTime)
                BlowEngine();
        }
        else
        {
            temperature = Mathf.MoveTowards(temperature, 20f, 1.1f * dt);
            overheatTimer = Mathf.Max(0f, overheatTimer - dt * 1.5f);
        }

        Vector3 position = body.position;
        Vector3 movement = position - lastPosition;
        movement.y = 0f;
        float travelled = movement.magnitude;
        if (travelled < 20f)
        {
            distanceSinceReset += travelled;
            if (isPlayer && GameManager.Instance != null)
                GameManager.Instance.RecordDistance(travelled);
            if (isPlayer && distanceSinceReset > 100000f && AchievementSystem.Instance != null)
                AchievementSystem.Instance.Unlock("hundred_km");
        }
        lastPosition = position;
        UpdateVisuals(dt);
    }

    private void BlowEngine()
    {
        if (engineBlown)
            return;
        engineBlown = true;
        engineRunning = false;
        overheatTimer = overheatFailureTime;
        damage = Mathf.Clamp(damage + 30f, 0f, 100f);
        rpm = Mathf.Max(idleRpm, rpm * 0.35f);
        boostActive = false;
    }

    private void UpdateBoost(float dt)
    {
        bool canBoost = NitroInstalled && input.boost && engineRunning && input.throttle > 0.05f && gear > 0
            && input.brake <= 0.05f && input.handbrake <= 0.05f && shiftCooldown <= 0f
            && simulationEnabled && body != null && !body.isKinematic && boostCharge > 0f;
        boostActive = canBoost;
        if (boostActive)
        {
            boostCharge = Mathf.Max(0f, boostCharge - BoostDrainPerSecond * dt);
            boostRechargeTimer = 0f;
            if (boostCharge <= 0f)
                boostActive = false;
        }
        else
        {
            boostRechargeTimer = Mathf.Min(BoostRechargeDelay, boostRechargeTimer + dt);
            if (boostRechargeTimer >= BoostRechargeDelay)
                boostCharge = Mathf.Min(1f, boostCharge + BoostRechargePerSecond * dt);
        }
    }

    private void UpdateAutomaticTransmission(float forwardSpeed, float roadGrade)
    {
        if (!automaticTransmission)
            return;
        if (gear == 0 && input.throttle > 0.05f)
        {
            ShiftGear(1, true);
            return;
        }
        if (gear < 0)
        {
            if (forwardSpeed > 2f)
                ShiftGear(1, true);
            return;
        }
        if (gear <= 0)
            return;
        float ratio = GearRatio(gear);
        float wheelRpm = Mathf.Abs(forwardSpeed) / Mathf.Max(0.1f, wheelRadius) * 60f / (2f * Mathf.PI);
        float coupledRpm = idleRpm + wheelRpm * ratio * finalDrive;
        if (coupledRpm < shiftDownRpm && gear > 1)
        {
            // Select the highest lower gear that keeps the engine above the downshift threshold.
            // This can skip several ratios in one physics step instead of waiting for each cooldown.
            int targetGear = 1;
            for (int candidate = gear - 1; candidate >= 1; candidate--)
            {
                float candidateRpm = idleRpm + wheelRpm * GearRatio(candidate) * finalDrive;
                if (candidateRpm >= shiftDownRpm)
                {
                    targetGear = candidate;
                    break;
                }
            }
            ShiftGear(targetGear, true);
            return;
        }
        if (shiftCooldown > 0f)
            return;
        // A period engine has very little torque at low revs. Under load or on a climb, holding a tall
        // gear bogged the car down to walking pace. Kick down early instead of waiting for the idle floor.
        if (gear > 1 && input.throttle > 0.35f)
        {
            float grade = Mathf.Max(0f, roadGrade);
            float loadFloor = 1500f + Mathf.Clamp01(grade * 6f) * 750f;
            if (coupledRpm < loadFloor)
            {
                float lowerGearRpm = idleRpm + wheelRpm * GearRatio(gear - 1) * finalDrive;
                if (lowerGearRpm < rpmLimiter * 0.97f)
                {
                    ShiftGear(gear - 1, true);
                    return;
                }
            }
        }
        if (coupledRpm >= shiftUpRpm && gear < 4 && input.throttle > 0.05f)
        {
            float nextGearRpm = idleRpm + wheelRpm * GearRatio(gear + 1) * finalDrive;
            float hillShiftFloor = idleRpm + 350f + Mathf.Max(0f, roadGrade) * 2200f;
            if (nextGearRpm >= hillShiftFloor)
                ShiftGear(gear + 1, true);
        }
    }

    private float GetRoadGrade()
    {
        Vector3 normal = Vector3.up;
        int count = 0;
        if (frontLeft != null && frontLeft.GetGroundHit(out WheelHit frontLeftHit))
        {
            normal += frontLeftHit.normal;
            count++;
        }
        if (frontRight != null && frontRight.GetGroundHit(out WheelHit frontRightHit))
        {
            normal += frontRightHit.normal;
            count++;
        }
        if (rearLeft != null && rearLeft.GetGroundHit(out WheelHit rearLeftHit))
        {
            normal += rearLeftHit.normal;
            count++;
        }
        if (rearRight != null && rearRight.GetGroundHit(out WheelHit rearRightHit))
        {
            normal += rearRightHit.normal;
            count++;
        }
        if (count == 0)
            return 0f;
        normal.Normalize();
        Vector3 forward = transform.forward;
        Vector3 groundForward = forward - normal * Vector3.Dot(forward, normal);
        float horizontal = Mathf.Sqrt(groundForward.x * groundForward.x + groundForward.z * groundForward.z);
        return horizontal > 0.001f ? Mathf.Clamp(groundForward.y / horizontal, -0.35f, 0.35f) : 0f;
    }

    private static float GearRatio(int selectedGear)
    {
        int index = Mathf.Clamp(selectedGear + 1, 0, GearRatios.Length - 1);
        return GearRatios[index];
    }

    private void UpdateSurfaceFromWheels()
    {
        WheelCollider[] wheels = { frontLeft, frontRight, rearLeft, rearRight };
        foreach (WheelCollider wheel in wheels)
        {
            if (wheel == null || !wheel.GetGroundHit(out WheelHit hit)) continue;
            TrackSurface1912 surface = hit.collider != null ? hit.collider.GetComponent<TrackSurface1912>() : null;
            TrackSurface1912.SurfaceKind next = surface != null ? surface.GetSurfaceKindAt(hit.point) : TrackSurface1912.SurfaceKind.Dirt;
            float rolling = surface != null ? surface.RollingResistanceMultiplier : 1f;
            if (next == currentSurface && Mathf.Abs(rolling - surfaceRollingMultiplier) < 0.01f) return;
            currentSurface = next;
            surfaceRollingMultiplier = rolling;
            ConfigureWheels();
            return;
        }
    }

    private void ApplyAeroAndStability(float planarSpeed)
    {
        if (planarSpeed < 0.05f)
            return;
        Vector3 planarVelocity = body.linearVelocity;
        planarVelocity.y = 0f;
        Vector3 direction = planarVelocity / planarSpeed;
        float groundedFactor = GroundedWheelCount / 4f;
        float rollingForce = rollingResistance * surfaceRollingMultiplier * body.mass * Mathf.Abs(Physics.gravity.y) * groundedFactor;
        float aeroForce = 0.5f * AirDensity * dragArea * planarSpeed * planarSpeed;
        body.AddForce(-direction * (rollingForce + aeroForce), ForceMode.Force);
        body.AddForce(-Vector3.up * downforceCoefficient * planarSpeed * planarSpeed, ForceMode.Force);

        float speedFactor = Mathf.Clamp01(planarSpeed / 35f);
        Vector3 localAngularVelocity = Quaternion.Inverse(body.rotation) * body.angularVelocity;
        body.AddTorque(-transform.forward * localAngularVelocity.x * planarSpeed * speedSensitiveRollStability * speedFactor);
        // Yaw damping would straighten a drift before the rear can swing out, so drift mode
        // keeps only enough of it to stop an uncontrolled spin.
        float yawStability = driftSetup ? speedSensitiveYawStability * 0.7f : speedSensitiveYawStability;
        body.AddTorque(-transform.up * localAngularVelocity.y * planarSpeed * yawStability * speedFactor);
    }

    private void ApplyDriftAssist(float dt, float planarSpeed)
    {
        if (body == null || planarSpeed < 4f || !engineRunning)
            return;
        float speedFactor = Mathf.Clamp01((planarSpeed - 4f) / 14f);
        float intent = input.steer * Mathf.Clamp01(input.throttle) * speedFactor;
        // The rear axle swings around the front one: throttle plus steering rotates the car,
        // then the slide itself is held by counter-steer instead of a hidden stabiliser.
        float angle = DriftAngleDegrees;
        float slip = Mathf.Clamp(angle / 55f, -1f, 1f);
        float yaw = intent * driftYawAssist + slip * speedFactor * 0.25f;
        // Past 34 degrees the slide is recovered instead of allowed to become a spin: the torque
        // grows with the excess angle, which is what a driver's counter-steer does with the wheel.
        float excess = Mathf.Max(0f, Mathf.Abs(angle) - 28f);
        yaw -= Mathf.Sign(angle) * excess * 0.45f * speedFactor;
        body.AddTorque(transform.up * yaw, ForceMode.Acceleration);
        // Hard ceiling on yaw rate: a period car cannot spin like a top, and a runaway spin ends
        // every drift with the car facing backwards.
        Vector3 localAngular = Quaternion.Inverse(body.rotation) * body.angularVelocity;
        float yawRate = localAngular.y;
        float yawLimit = Mathf.Lerp(0.7f, 1.2f, speedFactor);
        if (Mathf.Abs(yawRate) > yawLimit)
            body.angularVelocity -= transform.up * (yawRate - Mathf.Sign(yawRate) * yawLimit);
    }

    private int GroundedWheelCount
    {
        get
        {
            int count = 0;
            if (frontLeft != null && frontLeft.isGrounded) count++;
            if (frontRight != null && frontRight.isGrounded) count++;
            if (rearLeft != null && rearLeft.isGrounded) count++;
            if (rearRight != null && rearRight.isGrounded) count++;
            return count;
        }
    }

    private void ClearWheelControls()
    {
        if (frontLeft != null) { frontLeft.motorTorque = 0f; frontLeft.brakeTorque = 0f; frontLeft.steerAngle = 0f; }
        if (frontRight != null) { frontRight.motorTorque = 0f; frontRight.brakeTorque = 0f; frontRight.steerAngle = 0f; }
        if (rearLeft != null) { rearLeft.motorTorque = 0f; rearLeft.brakeTorque = 0f; }
        if (rearRight != null) { rearRight.motorTorque = 0f; rearRight.brakeTorque = 0f; }
    }

    private readonly HashSet<MeshFilter> dentedMeshes = new HashSet<MeshFilter>();

    private void OnCollisionEnter(Collision collision)
    {
        float impact = collision.relativeVelocity.magnitude;
        if (impact > 4f && simulationEnabled)
        {
            damage = Mathf.Clamp(damage + (impact - 4f) * 1.8f, 0f, 100f);
            if (collision.contactCount > 0)
            {
                ContactPoint contact = collision.GetContact(0);
                GetComponent<VehicleEffects1912>()?.EmitImpact(contact.point, contact.normal, impact);
            }
        }
    }

    public int ApplyDamageDebug(Vector3 point, Vector3 normal, float impact)
    {
        return ApplyDamageDeformation(point, normal, impact);
    }

    private int ApplyDamageDeformation(Vector3 contactPoint, Vector3 contactNormal, float impact)
    {
        int deformedCount = 0;
        // Realistic dent: small world-space radius and depth, affected only near the contact point.
        float radius = Mathf.Clamp(0.35f + (impact - 4f) * 0.01f, 0.35f, 0.6f);
        float depth = Mathf.Clamp((impact - 4f) * 0.006f, 0.01f, 0.08f);
        Vector3 normal = contactNormal.sqrMagnitude > 0.0001f ? contactNormal.normalized : Vector3.up;

        foreach (MeshFilter filter in GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter == null || filter.sharedMesh == null)
                continue;
            string lowerName = filter.name.ToLowerInvariant();
            // Only deform body panels; skip wheels, glass, interior, accessories and small hardware.
            bool isBody = lowerName.Contains("body") || lowerName.Contains("hood") || lowerName.Contains("bonnet")
                || lowerName.Contains("fender") || lowerName.Contains("panel") || lowerName.Contains("chassis")
                || lowerName.Contains("frame") || lowerName.Contains("quarter") || lowerName.Contains("door")
                || lowerName.Contains("roof") || lowerName.Contains("trunk") || lowerName.Contains("cowling")
                || lowerName.Contains("cowl") || lowerName.Contains("shell") || lowerName.Contains("radiator")
                || lowerName.Contains("radiator");
            bool excluded = lowerName.Contains("wheel") || lowerName.Contains("steer") || lowerName.Contains("tire")
                || lowerName.Contains("tyre") || lowerName.Contains("driver") || lowerName.Contains("seat")
                || lowerName.Contains("glass") || lowerName.Contains("window") || lowerName.Contains("lamp")
                || lowerName.Contains("light") || lowerName.Contains("exhaust") || lowerName.Contains("interior")
                || lowerName.Contains("cockpit") || lowerName.Contains("pedal") || lowerName.Contains("lever")
                || lowerName.Contains("column") || lowerName.Contains("dashboard") || lowerName.Contains("gauge")
                || lowerName.Contains("badge") || lowerName.Contains("decal") || lowerName.Contains("number")
                || lowerName.Contains("plate") || lowerName.Contains("chain") || lowerName.Contains("acetylene")
                || lowerName.Contains("brass") || lowerName.Contains("leather") || lowerName.Contains("wood")
                || lowerName.Contains("ivory") || lowerName.Contains("steel") || lowerName.Contains("brake");
            if (!isBody || excluded)
                continue;

            // Work through sharedMesh so LOD groups keep rendering the deformed mesh.
            if (!dentedMeshes.Contains(filter))
            {
                if (filter.sharedMesh == null)
                    continue;
                try { filter.sharedMesh = Instantiate(filter.sharedMesh); }
                catch { continue; }
                dentedMeshes.Add(filter);
            }
            Mesh mesh = filter.sharedMesh;
            if (mesh == null || !mesh.isReadable)
                continue;

            Transform t = filter.transform;
            Vector3[] vertices = mesh.vertices;
            bool changed = false;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 worldVertex = t.TransformPoint(vertices[i]);
                float distance = Vector3.Distance(worldVertex, contactPoint);
                if (distance >= radius)
                    continue;
                float falloff = 1f - distance / radius;
                falloff *= falloff;
                Vector3 worldDisplacement = -normal * depth * falloff;
                Vector3 newWorld = worldVertex + worldDisplacement;
                vertices[i] = t.InverseTransformPoint(newWorld);
                changed = true;
            }
            if (changed)
            {
                mesh.vertices = vertices;
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                deformedCount++;
            }
        }
        return deformedCount;
    }

    public void SpinWheels(float wheelRpm, float dt)
    {
        RotateWheels(frontLeftSpinVisuals, wheelRpm, dt);
        RotateWheels(frontRightSpinVisuals, wheelRpm, dt);
        RotateWheels(rearLeftSpinVisuals, wheelRpm, dt);
        RotateWheels(rearRightSpinVisuals, wheelRpm, dt);
    }

    private void UpdateVisuals(float dt)
    {
        bool mirrorVelocity = !simulationEnabled || body == null || body.isKinematic;
        float replicatedWheelRpm = body != null
            ? ForwardSpeedMps / Mathf.Max(0.1f, wheelRadius) * 60f / (2f * Mathf.PI)
            : 0f;
        float leftRpm = !mirrorVelocity && frontLeft != null ? frontLeft.rpm : replicatedWheelRpm;
        float rightRpm = !mirrorVelocity && frontRight != null ? frontRight.rpm : replicatedWheelRpm;
        float rearLeftRpm = !mirrorVelocity && rearLeft != null ? rearLeft.rpm : replicatedWheelRpm;
        float rearRightRpm = !mirrorVelocity && rearRight != null ? rearRight.rpm : replicatedWheelRpm;
        RotateWheels(frontLeftSpinVisuals, leftRpm, dt);
        RotateWheels(frontRightSpinVisuals, rightRpm, dt);
        RotateWheels(rearLeftSpinVisuals, rearLeftRpm, dt);
        RotateWheels(rearRightSpinVisuals, rearRightRpm, dt);
        foreach (Transform visual in frontLeftSteerVisuals)
            if (visual != null) visual.localRotation = Quaternion.Euler(0f, 0f, steeringVisualAngle);
        foreach (Transform visual in frontRightSteerVisuals)
            if (visual != null) visual.localRotation = Quaternion.Euler(0f, 0f, steeringVisualAngle);
        if (steeringWheelVisual != null)
        {
            Vector3 axis = steeringWheelAxis.sqrMagnitude > 0.001f ? steeringWheelAxis.normalized : Vector3.up;
            // The wheel mesh is authored with the opposite handedness, so invert only its visual rotation.
            steeringWheelVisual.localRotation = steeringWheelRestRotation * Quaternion.AngleAxis(-steeringVisualAngle * steeringWheelRatio, axis);
        }
    }

    private void RotateWheels(List<Transform> visuals, float wheelRpm, float dt)
    {
        foreach (Transform visual in visuals)
            RotateWheel(visual, wheelRpm, dt);
    }

    private void RotateWheel(Transform visual, float wheelRpm, float dt)
    {
        if (visual != null)
            visual.Rotate(Vector3.right, wheelRpm / 60f * 360f * dt, Space.Self);
    }
}
