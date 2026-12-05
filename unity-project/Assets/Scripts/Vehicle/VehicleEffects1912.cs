using System.Collections.Generic;
using UnityEngine;

public class VehicleEffects1912 : MonoBehaviour
{
    public enum SurfaceKind { None, Dirt, Cobblestone, Snow, Ice, Grass, Stone }

    [Header("Vehicle")]
    public VehicleController1912 vehicle;

    [Header("Optional model sockets")]
    public Transform dustSocket;
    public Transform leftExhaustSocket;
    public Transform rightExhaustSocket;
    public Transform leftHeadlampSocket;
    public Transform rightHeadlampSocket;

    [Header("Headlamps")]
    public bool automaticHeadlamps = true;
    public float headlampIntensity = 2.4f;
    public float headlampRange = 28f;
    public Color headlampEmissionColor = new Color(1.8f, 0.65f, 0.12f);
    public LayerMask surfaceMask = ~0;

    private ParticleSystem leftDust;
    private ParticleSystem rightDust;
    private ParticleSystem leftExhaust;
    private ParticleSystem rightExhaust;
    private ParticleSystem debris;
    private Material dustMaterial;
    private Material exhaustMaterial;
    private Material debrisMaterial;
    private Material debrisMeshMaterial;
    private Texture2D generatedSmokeTexture;
    private static Mesh sharedPebbleMesh;
    private Light leftHeadlamp;
    private Light rightHeadlamp;
    private SurfaceKind surface = SurfaceKind.None;
    private SurfaceKind leftDustSurface = (SurfaceKind)(-1);
    private SurfaceKind rightDustSurface = (SurfaceKind)(-1);
    private SurfaceKind debrisSurface = (SurfaceKind)(-1);
    private float surfaceRefreshTimer;
    private float wheelDebrisAccumulator;
    private float nextWheelDebrisTime;
    private float nextImpactDebrisTime;
    private int wheelDebrisWheel;
    private Camera viewCamera;
    private bool singleRightExhaust;
    private bool lampsOn;
    private bool lastLampsOn;
    private float lastHeadlampIntensity = -1f;
    private MaterialPropertyBlock headlampProperties;
    private readonly RaycastHit[] surfaceHits = new RaycastHit[16];
    private readonly List<Renderer> headlampFlameRenderers = new List<Renderer>();
    private readonly List<Material> headlampFlameMaterials = new List<Material>();
    private static readonly Color[] SurfaceColors =
    {
        new Color(0.48f, 0.38f, 0.25f, 1f),
        new Color(0.82f, 0.72f, 0.58f, 1f),
        new Color(0.72f, 0.68f, 0.60f, 1f),
        new Color(0.96f, 0.98f, 1f, 1f),
        new Color(0.74f, 0.82f, 0.86f, 1f),
        new Color(0.66f, 0.64f, 0.46f, 1f),
        new Color(0.72f, 0.68f, 0.60f, 1f)
    };

    private void Awake()
    {
        if (vehicle == null) vehicle = GetComponent<VehicleController1912>();
        generatedSmokeTexture = RaceMaterialFactory.AcquireSmokeAtlas();
        dustMaterial = RaceMaterialFactory.CreateParticle("VehicleDust", Color.white, generatedSmokeTexture);
        exhaustMaterial = RaceMaterialFactory.CreateParticle("VehicleExhaust", Color.white, generatedSmokeTexture);

        BoxCollider hull = GetComponent<BoxCollider>();
        float length = hull != null ? hull.size.z : 4.2f;
        float rear = -length * 0.43f;
        float rearAxle = vehicle != null && vehicle.rearLeft != null ? vehicle.rearLeft.transform.localPosition.z : rear;
        Vector3 leftDustPosition = vehicle != null && vehicle.rearLeft != null ? vehicle.rearLeft.transform.localPosition : new Vector3(-0.75f, 0.16f, rearAxle);
        Vector3 rightDustPosition = vehicle != null && vehicle.rearRight != null ? vehicle.rearRight.transform.localPosition : new Vector3(0.75f, 0.16f, rearAxle);
        Transform leftDustSocket = ResolveSocket(null, "DustTrail_Left", leftDustPosition);
        Transform rightDustSocket = ResolveSocket(null, "DustTrail_Right", rightDustPosition);
        leftDust = CreateSystem("DustTrail_Left", leftDustSocket, dustMaterial, true);
        rightDust = CreateSystem("DustTrail_Right", rightDustSocket, dustMaterial, true);

        singleRightExhaust = UsesSingleRightExhaust();
        if (singleRightExhaust)
        {
            leftExhaustSocket = null;
            leftExhaust = null;
            rightExhaustSocket = ResolveSocket(rightExhaustSocket, "ExhaustSmoke_Right", new Vector3(0.70f, 0.35f, rear));
            rightExhaust = CreateSystem("ExhaustSmoke_Right", rightExhaustSocket, exhaustMaterial, false);
        }
        else
        {
            leftExhaustSocket = ResolveSocket(leftExhaustSocket, "ExhaustSmoke_Left", new Vector3(-0.40f, 0.38f, rear));
            rightExhaustSocket = ResolveSocket(rightExhaustSocket, "ExhaustSmoke_Right", new Vector3(0.40f, 0.38f, rear));
            leftExhaust = CreateSystem("ExhaustSmoke_Left", leftExhaustSocket, exhaustMaterial, false);
            rightExhaust = CreateSystem("ExhaustSmoke_Right", rightExhaustSocket, exhaustMaterial, false);
        }

        debris = CreateDebrisSystem();
        CreateHeadlamp(leftHeadlampSocket, "Headlamp_Left", new Vector3(-0.52f, 0.78f, length * 0.44f), out leftHeadlamp);
        CreateHeadlamp(rightHeadlampSocket, "Headlamp_Right", new Vector3(0.52f, 0.78f, length * 0.44f), out rightHeadlamp);
        headlampProperties = new MaterialPropertyBlock();
        CollectHeadlampFlames();
    }

    private Transform ResolveSocket(Transform assigned, string name, Vector3 fallback)
    {
        if (assigned != null) return assigned;
        Transform existing = FindSocket(name);
        if (existing != null) return existing;
        GameObject socket = new GameObject(name);
        socket.transform.SetParent(transform, false);
        socket.transform.localPosition = fallback;
        return socket.transform;
    }

    private Transform FindSocket(string exactName)
    {
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
            if (child.name == exactName) return child;
        return null;
    }

    private bool UsesSingleRightExhaust()
    {
        string vehicleName = transform.name;
        if (vehicleName.IndexOf("russo", System.StringComparison.OrdinalIgnoreCase) >= 0)
            return true;

        bool russoBaltModel = false;
        bool namedLeft = false;
        bool namedRight = false;
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            if (child.name.StartsWith("RB_", System.StringComparison.OrdinalIgnoreCase))
                russoBaltModel = true;
            if (child.name.IndexOf("Exhaust", System.StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            if (child.name.IndexOf("Left", System.StringComparison.OrdinalIgnoreCase) >= 0) namedLeft = true;
            if (child.name.IndexOf("Right", System.StringComparison.OrdinalIgnoreCase) >= 0) namedRight = true;
        }
        if (russoBaltModel || (namedRight && !namedLeft))
            return true;
        if (leftExhaustSocket == null && rightExhaustSocket != null)
            return true;
        if (leftExhaustSocket != null && rightExhaustSocket != null)
        {
            Vector3 left = transform.InverseTransformPoint(leftExhaustSocket.position);
            Vector3 right = transform.InverseTransformPoint(rightExhaustSocket.position);
            if (Mathf.Abs(left.x) < 0.08f && right.x > 0.08f)
                return true;
        }
        return false;
    }

    private void CollectHeadlampFlames()
    {
        headlampProperties.SetColor("_EmissionColor", Color.black);
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            bool isFlame = false;
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material != null && material.name.IndexOf("Acetylene_Flame", System.StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    isFlame = true;
                    material.EnableKeyword("_EMISSION");
                    material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                    if (!headlampFlameMaterials.Contains(material)) headlampFlameMaterials.Add(material);
                    break;
                }
            }
            if (!isFlame) continue;
            headlampFlameRenderers.Add(renderer);
            renderer.enabled = false;
            renderer.SetPropertyBlock(headlampProperties);
        }
    }

    private ParticleSystem CreateSystem(string name, Transform socket, Material material, bool isDust)
    {
        ParticleSystem system = socket.GetComponent<ParticleSystem>();
        if (system == null) system = socket.gameObject.AddComponent<ParticleSystem>();
        system.Stop();
        ParticleSystem.MainModule main = system.main;
        main.loop = true;
        main.startLifetime = isDust ? new ParticleSystem.MinMaxCurve(0.5f, 0.9f) : new ParticleSystem.MinMaxCurve(1.1f, 1.9f);
        main.startSpeed = isDust ? new ParticleSystem.MinMaxCurve(0.08f, 0.25f) : new ParticleSystem.MinMaxCurve(3.0f, 5.2f);
        main.startSize = isDust ? new ParticleSystem.MinMaxCurve(0.04f, 0.10f) : new ParticleSystem.MinMaxCurve(0.22f, 0.40f);
        // Start alpha stays at one; the lifetime gradient supplies the subtle peak opacity.
        main.startColor = new ParticleSystem.MinMaxGradient(isDust
            ? new Color(0.62f, 0.53f, 0.42f, 1f)
            : new Color(0.42f, 0.41f, 0.38f, 1f));
        main.gravityModifier = isDust ? 0.020f : -0.020f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = isDust ? 36 : singleRightExhaust ? 48 : 40;
        main.stopAction = ParticleSystemStopAction.None;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.playOnAwake = false;

        ParticleSystem.ShapeModule shape = system.shape;
        if (isDust)
        {
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.008f;
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.018f;
            shape.length = 0.02f;
            // The socket owns its world orientation; emit from the pipe along its local rear axis.
            shape.rotation = new Vector3(0f, 180f, 0f);
        }

        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.CollisionModule collision = system.collision;
        collision.enabled = false;
        RaceMaterialFactory.ConfigureSmokeAtlas(system);
        ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
        color.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(new[]
        {
            new GradientColorKey(Color.white, 0f),
            new GradientColorKey(isDust ? new Color(0.94f, 0.90f, 0.84f) : new Color(0.72f, 0.70f, 0.65f), 1f)
        }, new[]
        {
            new GradientAlphaKey(0f, 0f),
            new GradientAlphaKey(isDust ? 0.035f : 0.80f, 0.18f),
            new GradientAlphaKey(isDust ? 0.012f : 0.40f, 0.58f),
            new GradientAlphaKey(0f, 1f)
        });
        color.color = new ParticleSystem.MinMaxGradient(gradient);

        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = true;
        AnimationCurve sizeCurve = new AnimationCurve(
            new Keyframe(0f, isDust ? 0.60f : 1f),
            new Keyframe(0.30f, isDust ? 1f : 1.22f),
            new Keyframe(1f, isDust ? 1.15f : 2.6f));
        size.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);
        ParticleSystem.RotationOverLifetimeModule rotation = system.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(isDust ? -14f : -8f, isDust ? 14f : 8f);
        ParticleSystem.NoiseModule noise = system.noise;
        noise.enabled = true;
        noise.strength = isDust ? 0.045f : 0.030f;
        noise.frequency = isDust ? 0.30f : 0.18f;

        ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.sortMode = ParticleSystemSortMode.YoungestInFront;
        renderer.minParticleSize = 0.005f;
        renderer.maxParticleSize = isDust ? 0.30f : 0.50f;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        system.Play();
        return system;
    }

    private ParticleSystem CreateDebrisSystem()
    {
        GameObject systemObject = new GameObject("WheelDebris");
        systemObject.transform.SetParent(transform, false);
        ParticleSystem system = systemObject.AddComponent<ParticleSystem>();
        system.Stop();
        debrisMaterial = RaceMaterialFactory.CreateParticle("VehicleDebris", Color.white, generatedSmokeTexture);
        debrisMeshMaterial = RaceMaterialFactory.CreateLit("VehicleDebrisMesh", SurfaceColor(SurfaceKind.Dirt), 0.08f);
        if (sharedPebbleMesh == null) sharedPebbleMesh = CreatePebbleMesh();

        ParticleSystem.MainModule main = system.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 32;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
        main.startSpeed = 0f;
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
        main.startSizeY = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
        main.startSizeZ = new ParticleSystem.MinMaxCurve(0.04f, 0.08f);
        main.startColor = Color.white;
        main.gravityModifier = 1f;
        main.stopAction = ParticleSystemStopAction.None;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.03f;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.CollisionModule collision = system.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.World;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.quality = ParticleSystemCollisionQuality.Medium;
        collision.dampen = 0.3f;
        collision.bounce = 0.22f;
        collision.lifetimeLoss = 0.08f;
        collision.radiusScale = 0.5f;

        ParticleSystem.ColorOverLifetimeModule color = system.colorOverLifetime;
        color.enabled = false;
        ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
        size.enabled = false;
        ParticleSystem.RotationOverLifetimeModule rotation = system.rotationOverLifetime;
        rotation.enabled = false;
        ParticleSystem.NoiseModule noise = system.noise;
        noise.enabled = true;
        noise.strength = 0.02f;
        noise.frequency = 0.25f;

        ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = debrisMeshMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Mesh;
        renderer.mesh = sharedPebbleMesh;
        renderer.sortMode = ParticleSystemSortMode.YoungestInFront;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = 0.28f;
        system.Play();
        return system;
    }

    private static Mesh CreatePebbleMesh()
    {
        Mesh mesh = new Mesh { name = "VehiclePebble" };
        Vector3[] vertices = new Vector3[8];
        int index = 0;
        for (int x = -1; x <= 1; x += 2)
        for (int y = -1; y <= 1; y += 2)
        for (int z = -1; z <= 1; z += 2)
            vertices[index++] = new Vector3(x, y, z) * Random.Range(0.42f, 0.58f);
        mesh.vertices = vertices;
        mesh.triangles = new[]
        {
            0, 2, 3, 0, 3, 1,
            4, 5, 7, 4, 7, 6,
            0, 1, 5, 0, 5, 4,
            2, 6, 7, 2, 7, 3,
            0, 4, 6, 0, 6, 2,
            1, 3, 7, 1, 7, 5
        };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void CreateHeadlamp(Transform assigned, string name, Vector3 fallback, out Light lamp)
    {
        Transform socket = assigned != null ? assigned : FindSocket(name);
        if (socket == null)
        {
            GameObject socketObject = new GameObject(name);
            socketObject.transform.SetParent(transform, false);
            socketObject.transform.localPosition = fallback;
            socket = socketObject.transform;
        }
        socket.localRotation = Quaternion.Euler(2.5f, 0f, 0f);
        lamp = socket.GetComponent<Light>();
        if (lamp == null) lamp = socket.gameObject.AddComponent<Light>();
        lamp.type = LightType.Spot;
        lamp.color = new Color(1f, 0.73f, 0.43f);
        lamp.intensity = headlampIntensity;
        lamp.range = headlampRange;
        lamp.spotAngle = 48f;
        lamp.innerSpotAngle = 20f;
        lamp.shadows = vehicle != null && vehicle.isPlayer ? LightShadows.Soft : LightShadows.None;
        lamp.enabled = false;
    }

    private void Update()
    {
        if (vehicle == null) return;
        if (viewCamera == null) viewCamera = Camera.main;
        surfaceRefreshTimer -= Time.deltaTime;
        if (surfaceRefreshTimer <= 0f)
        {
            surfaceRefreshTimer = 0.14f;
            surface = DetectSurface();
        }

        float speed = Mathf.Clamp01(Mathf.Abs(vehicle.SpeedKmh) / 55f);
        float slip = GetWheelSlip();
        Vector3 leftDustPosition;
        Vector3 rightDustPosition;
        bool leftDustActive = TryGetDustPosition(vehicle.rearLeft, out leftDustPosition);
        bool rightDustActive = TryGetDustPosition(vehicle.rearRight, out rightDustPosition);
        Vector3 dustFocus = leftDustActive && rightDustActive ? (leftDustPosition + rightDustPosition) * 0.5f
            : leftDustActive ? leftDustPosition : rightDustActive ? rightDustPosition : vehicle.transform.position;
        float cameraDistance = viewCamera != null ? Vector3.Distance(viewCamera.transform.position, dustFocus) : 20f;
        float viewFadeT = Mathf.Clamp01((cameraDistance - 2.2f) / (6.5f - 2.2f));
        float viewFade = viewFadeT * viewFadeT * (3f - 2f * viewFadeT);
        float distanceFade = vehicle.isPlayer ? 1f : Mathf.Clamp01((90f - cameraDistance) / 30f);
        bool muddy = vehicle.surfaceGrip <= 0.56f;
        float surfaceDust = surface switch
        {
            SurfaceKind.Snow => 0.30f,
            SurfaceKind.Ice or SurfaceKind.Cobblestone or SurfaceKind.Stone => 0f,
            SurfaceKind.Grass => 0.55f,
            SurfaceKind.None => 0f,
            _ => muddy ? 2.6f : 1f
        };
        float dustRate = surface != SurfaceKind.None && Mathf.Abs(vehicle.SpeedKmh) > 2.5f
            ? Mathf.Min(muddy ? 22f : 8f, (0.8f + speed * 2.8f + slip * 1.4f) * surfaceDust * viewFade * distanceFade)
            : 0f;
        int dustCount = (leftDustActive ? 1 : 0) + (rightDustActive ? 1 : 0);
        float dustRatePerWheel = dustCount > 0 ? dustRate / dustCount : 0f;
        SetDust(leftDust, leftDustActive, dustRatePerWheel, leftDustPosition, surface, ref leftDustSurface);
        SetDust(rightDust, rightDustActive, dustRatePerWheel, rightDustPosition, surface, ref rightDustSurface);

        float throttle = Mathf.Clamp01(vehicle.Throttle);
        bool engineActive = vehicle.engineRunning && vehicle.enabled;
        float exhaustRate = engineActive
            ? Mathf.Lerp(24f, 38f, Mathf.Pow(throttle, 0.65f)) * distanceFade
            * Mathf.Lerp(0.20f, 1f, Mathf.Clamp01((cameraDistance - 1.2f) / 4.5f))
            : 0f;
        if (leftExhaust != null)
        {
            if (!leftExhaust.isPlaying) leftExhaust.Play();
            ParticleSystem.EmissionModule leftEmission = leftExhaust.emission;
            leftEmission.rateOverTime = exhaustRate * 0.5f;
        }
        if (rightExhaust != null)
        {
            if (!rightExhaust.isPlaying) rightExhaust.Play();
            ParticleSystem.EmissionModule rightEmission = rightExhaust.emission;
            rightEmission.rateOverTime = exhaustRate * (singleRightExhaust ? 1f : 0.5f);
        }
        UpdateWheelDebris(Time.deltaTime, Mathf.Abs(vehicle.SpeedKmh), slip);

        lampsOn = automaticHeadlamps && vehicle.engineRunning;
        if (leftHeadlamp != null)
        {
            leftHeadlamp.enabled = lampsOn;
            leftHeadlamp.intensity = headlampIntensity;
            leftHeadlamp.range = headlampRange;
            leftHeadlamp.shadows = vehicle.isPlayer ? LightShadows.Soft : LightShadows.None;
        }
        if (rightHeadlamp != null)
        {
            rightHeadlamp.enabled = lampsOn;
            rightHeadlamp.intensity = headlampIntensity;
            rightHeadlamp.range = headlampRange;
            rightHeadlamp.shadows = vehicle.isPlayer ? LightShadows.Soft : LightShadows.None;
        }
        UpdateHeadlampFlames();
    }

    private static bool TryGetDustPosition(WheelCollider wheel, out Vector3 position)
    {
        if (wheel == null)
        {
            position = Vector3.zero;
            return false;
        }
        if (wheel.GetGroundHit(out WheelHit hit))
        {
            position = hit.point + Vector3.up * 0.05f;
            return true;
        }
        position = wheel.transform.position - Vector3.up * Mathf.Max(0.05f, wheel.radius) + Vector3.up * 0.05f;
        return wheel.isGrounded;
    }

    private void SetDust(ParticleSystem system, bool active, float rate, Vector3 position, SurfaceKind surface, ref SurfaceKind previousSurface)
    {
        if (system == null) return;
        system.transform.SetPositionAndRotation(position, Quaternion.identity);
        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = active ? rate : 0f;
        if (previousSurface == surface) return;
        ParticleSystem.MainModule main = system.main;
        main.startColor = SurfaceColor(surface);
        // Churned mud throws a thick, heavy spray instead of a thin dust plume.
        bool muddy = vehicle != null && vehicle.surfaceGrip <= 0.56f;
        main.startSize = surface == SurfaceKind.Dirt && muddy
            ? new ParticleSystem.MinMaxCurve(0.10f, 0.24f)
            : new ParticleSystem.MinMaxCurve(0.04f, 0.10f);
        previousSurface = surface;
    }

    public void EmitImpact(Vector3 position, Vector3 normal, float strength)
    {
        if (debris == null || Time.time < nextImpactDebrisTime)
            return;
        nextImpactDebrisTime = Time.time + 0.08f;
        int count = Random.Range(2, 5);
        for (int i = 0; i < count; i++)
            EmitDebrisClod(position, normal, strength, false);
    }

    public void EmitWheelDebris(Vector3 position, Vector3 normal, float strength)
    {
        TryEmitWheelDebris(position, normal, strength);
    }

    private bool TryEmitWheelDebris(Vector3 position, Vector3 normal, float strength)
    {
        if (debris == null || Time.time < nextWheelDebrisTime)
            return false;
        nextWheelDebrisTime = Time.time + 0.12f;
        EmitDebrisClod(position, normal, strength, true);
        return true;
    }

    private void UpdateWheelDebris(float deltaTime, float speed, float slip)
    {
        bool looseSurface = surface == SurfaceKind.Dirt || surface == SurfaceKind.Grass || surface == SurfaceKind.Snow;
        if (debris == null || vehicle == null || !vehicle.enabled || !vehicle.engineRunning || !looseSurface)
        {
            wheelDebrisAccumulator = 0f;
            return;
        }
        if (debrisMeshMaterial != null && debrisSurface != surface)
        {
            debrisMeshMaterial.SetColor("_BaseColor", SurfaceColor(surface));
            debrisSurface = surface;
        }
        float speedFactor = Mathf.InverseLerp(2f, 20f, speed);
        float slipFactor = Mathf.Clamp01((slip - 0.05f) / 0.5f);
        bool muddy = vehicle.surfaceGrip <= 0.56f;
        float rate = (1.5f + 8f * speedFactor) * (0.35f + 0.65f * slipFactor) * (muddy ? 2.4f : 1f);
        wheelDebrisAccumulator = Mathf.Min(1f, wheelDebrisAccumulator + rate * deltaTime);
        if (wheelDebrisAccumulator < 1f || Time.time < nextWheelDebrisTime)
            return;

        WheelCollider wheel = (wheelDebrisWheel++ % 2) == 0 ? vehicle.rearLeft : vehicle.rearRight;
        if (wheel == null) wheel = wheel == vehicle.rearLeft ? vehicle.rearRight : vehicle.rearLeft;
        if (wheel == null || !wheel.GetGroundHit(out WheelHit hit))
            return;
        if (TryEmitWheelDebris(hit.point + hit.normal * 0.04f, hit.normal, speed))
            wheelDebrisAccumulator = 0f;
    }

    private void EmitDebrisClod(Vector3 position, Vector3 normal, float strength, bool wheel)
    {
        if (debris == null) return;
        Vector3 up = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.up;
        Vector3 tangent = Vector3.Cross(up, Vector3.up);
        if (tangent.sqrMagnitude < 0.0001f) tangent = Vector3.Cross(up, Vector3.right);
        tangent.Normalize();
        Vector3 bitangent = Vector3.Cross(up, tangent);
        bool muddy = vehicle != null && vehicle.surfaceGrip <= 0.56f;
        float force = Mathf.Lerp(0.75f, 1.8f, Mathf.Clamp01(strength / 6f)) * (muddy ? 1.35f : 1f);
        float outward = Random.Range(0.55f, 1.35f) * (wheel ? 0.7f : 1f) * (muddy ? 1.4f : 1f);
        Vector3 backward = vehicle != null ? -vehicle.transform.forward : -Vector3.forward;
        Vector3 velocity = up * outward
            + backward * Random.Range(0.6f, 1.8f) * force
            + tangent * Random.Range(-1.6f, 1.6f) * force
            + bitangent * Random.Range(-1.6f, 1.6f) * force;

        ParticleSystem.EmitParams parameters = new ParticleSystem.EmitParams
        {
            position = position + Random.insideUnitSphere * 0.035f,
            velocity = velocity,
            startLifetime = Random.Range(0.6f, 1.1f),
            startSize = Random.Range(0.05f, 0.1f) * (muddy ? 1.7f : 1f),
            startSize3D = muddy
                ? new Vector3(Random.Range(0.07f, 0.15f), Random.Range(0.08f, 0.18f), Random.Range(0.07f, 0.15f))
                : new Vector3(Random.Range(0.04f, 0.08f), Random.Range(0.05f, 0.11f), Random.Range(0.04f, 0.08f)),
            startColor = SurfaceColor(surface),
            rotation3D = new Vector3(Random.Range(0f, 360f), Random.Range(0f, 360f), Random.Range(0f, 360f)),
            angularVelocity3D = new Vector3(Random.Range(-14f, 14f), Random.Range(-14f, 14f), Random.Range(-14f, 14f))
        };
        debris.Emit(parameters, 1);
    }

    private void UpdateHeadlampFlames()
    {
        if (headlampFlameRenderers.Count == 0)
            return;
        float emissionScale = lampsOn ? Mathf.Clamp(headlampIntensity / 2.4f, 0f, 1.5f) : 0f;
        if (lampsOn == lastLampsOn && Mathf.Abs(emissionScale - lastHeadlampIntensity) < 0.001f)
            return;
        lastLampsOn = lampsOn;
        lastHeadlampIntensity = emissionScale;

        headlampProperties.Clear();
        headlampProperties.SetColor("_EmissionColor", headlampEmissionColor * emissionScale);
        if (lampsOn)
        {
            // The flame material is shared, so its keyword stays enabled while each renderer is toggled independently.
            foreach (Material material in headlampFlameMaterials)
            {
                if (material == null) continue;
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
        }
        foreach (Renderer renderer in headlampFlameRenderers)
        {
            if (renderer == null) continue;
            renderer.enabled = lampsOn;
            renderer.SetPropertyBlock(headlampProperties);
        }
    }

    private float GetWheelSlip()
    {
        if (vehicle.rearLeft == null && vehicle.rearRight == null) return 0f;
        float slip = 0f;
        int count = 0;
        if (vehicle.rearLeft != null && vehicle.rearLeft.GetGroundHit(out WheelHit left))
        {
            slip += Mathf.Max(Mathf.Abs(left.forwardSlip), Mathf.Abs(left.sidewaysSlip));
            count++;
        }
        if (vehicle.rearRight != null && vehicle.rearRight.GetGroundHit(out WheelHit right))
        {
            slip += Mathf.Max(Mathf.Abs(right.forwardSlip), Mathf.Abs(right.sidewaysSlip));
            count++;
        }
        return count > 0 ? Mathf.Clamp01(slip / count) : 0f;
    }

    private SurfaceKind DetectSurface()
    {
        if (vehicle.rearLeft != null && vehicle.rearLeft.GetGroundHit(out WheelHit left)) return ClassifySurface(left.collider, left.point);
        if (vehicle.rearRight != null && vehicle.rearRight.GetGroundHit(out WheelHit right)) return ClassifySurface(right.collider, right.point);
        Vector3 origin = transform.position + Vector3.up * 0.8f;
        int count = Physics.RaycastNonAlloc(origin, Vector3.down, surfaceHits, 3.5f, surfaceMask, QueryTriggerInteraction.Ignore);
        RaycastHit[] hits = surfaceHits;
        if (count == surfaceHits.Length)
        {
            hits = Physics.RaycastAll(origin, Vector3.down, 3.5f, surfaceMask, QueryTriggerInteraction.Ignore);
            count = hits.Length;
        }
        Rigidbody ownBody = GetComponent<Rigidbody>();
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hits[i];
            if (ownBody != null && hit.rigidbody == ownBody) continue;
            SurfaceKind kind = ClassifySurface(hit.collider, hit.point);
            if (kind != SurfaceKind.None) return kind;
        }
        return SurfaceKind.None;
    }

    private static SurfaceKind ClassifySurface(Collider collider, Vector3 worldPoint)
    {
        TrackSurface1912 trackSurface = collider != null ? collider.GetComponent<TrackSurface1912>() : null;
        if (trackSurface != null)
        {
            TrackSurface1912.SurfaceKind kind = trackSurface.GetSurfaceKindAt(worldPoint);
            return kind switch
            {
                TrackSurface1912.SurfaceKind.Snow => SurfaceKind.Snow,
                TrackSurface1912.SurfaceKind.Ice => SurfaceKind.Ice,
                TrackSurface1912.SurfaceKind.Asphalt => SurfaceKind.Cobblestone,
                TrackSurface1912.SurfaceKind.Cobblestone => SurfaceKind.Cobblestone,
                TrackSurface1912.SurfaceKind.Grass => SurfaceKind.Grass,
                TrackSurface1912.SurfaceKind.Stone => SurfaceKind.Stone,
                _ => SurfaceKind.Dirt
            };
        }
        string objectName = collider != null ? collider.gameObject.name.ToLowerInvariant() : "";
        MeshRenderer renderer = collider != null ? collider.GetComponent<MeshRenderer>() : null;
        PhysicsMaterial physicsMaterial = collider != null ? collider.sharedMaterial : null;
        Material material = renderer != null ? renderer.sharedMaterial : null;
        if (physicsMaterial != null)
        {
            string physicsName = physicsMaterial.name.ToLowerInvariant();
            if (physicsName.Contains("snow")) return SurfaceKind.Snow;
            if (physicsName.Contains("ice")) return SurfaceKind.Ice;
            if (physicsName.Contains("stone") || physicsName.Contains("cobble")) return SurfaceKind.Cobblestone;
        }
        string materialName = material != null ? material.name.ToLowerInvariant() : "";
        string textureName = material != null && material.HasProperty("_BaseMap") && material.GetTexture("_BaseMap") != null ? material.GetTexture("_BaseMap").name.ToLowerInvariant() : "";
        if (objectName.Contains("snow") || materialName.Contains("snow") || textureName.Contains("snow")) return SurfaceKind.Snow;
        if (objectName.Contains("cobble") || objectName.Contains("stone") || materialName.Contains("stone") || materialName.Contains("cobble") || textureName.Contains("cobble")) return SurfaceKind.Cobblestone;
        if (objectName.Contains("terrain") || objectName.Contains("grass") || materialName.Contains("ground") || materialName.Contains("dirt")) return SurfaceKind.Dirt;
        return SurfaceKind.None;
    }

    private static Color SurfaceColor(SurfaceKind kind)
    {
        return SurfaceColors[(int)kind];
    }

    private void OnDestroy()
    {
        if (dustMaterial != null) Destroy(dustMaterial);
        if (exhaustMaterial != null) Destroy(exhaustMaterial);
        if (debrisMaterial != null) Destroy(debrisMaterial);
        if (debrisMeshMaterial != null) Destroy(debrisMeshMaterial);
        RaceMaterialFactory.ReleaseSmokeAtlas(generatedSmokeTexture);
        generatedSmokeTexture = null;
    }
}
