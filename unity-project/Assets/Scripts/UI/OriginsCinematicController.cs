using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// The historical prologue: a Russo-Balt workshop in Riga, 1912. The camera walks the player
/// through the assembly hall while an engine is lowered into a bare chassis, then reveals the
/// finished car under the lamps. Music, workshop ambience and a hand-cranked start carry the
/// scene from the quiet menu theme into the race.
/// </summary>
public class OriginsCinematicController : MonoBehaviour
{
    private Camera cinematicCamera;
    private Canvas canvas;
    private Image fade;
    private Text historyText;
    private Text titleText;
    private Text skipHint;
    private AudioSource music;
    private AudioSource ambience;
    private AudioSource oneShots;
    private Button skipButton;
    private GameObject stage;
    private GameObject heroCar;
    private Transform engineBlock;
    private Vector3 engineBlockStart;
    private Vector3 engineBlockEnd;
    private LineRenderer hoistChain;
    private readonly List<Light> lampLights = new List<Light>();
    private readonly List<Light> headlamps = new List<Light>();
    private ParticleSystem sparks;
    private ParticleSystem dust;
    private float cinematicTime;
    private bool isLeaving;
    private bool skipArmed;
    private bool clankPlayed;
    private bool crankPlayed;
    private bool headlampsOn;
    private const float TotalDuration = 55f;
    private const float SkipArmTime = 3f;
    private const float EngineLowerStart = 17f;
    private const float EngineLowerEnd = 30f;

    private static readonly string[] HistoryLines =
    {
        "РИГА, 1912.  ЗАВОД РУССКО-БАЛТИЙСКОГО ВАГОННОГО ЗАВОДА.",
        "СПЕЦИАЛЬНЫЙ АВТОМОБИЛЬНЫЙ ЦЕХ: 142 СТАНКА, 154 ЧЕЛОВЕКА.",
        "ИНЖЕНЕРЫ ЖЮЛЬЕН ПОТТЕРА И Д. Д. БОНДАРЕВ ПРОЕКТИРУЮТ ШАССИ C24/55.",
        "ДВИГАТЕЛЬ 55 Л.С., 4 ЦИЛИНДРА — СЕРДЦЕ МАШИНЫ.",
        "СБОРОЧНОЕ ОТДЕЛЕНИЕ НА 40 АВТОМОБИЛЕЙ ОДНОВРЕМЕННО.",
        "ПЕРВЫЙ АВТОМОБИЛЬ C24/30 СОШЁЛ 8 ИЮНЯ 1909 ГОДА.",
        "К 1912-МУ — 78 ЛЕГКОВЫХ АВТОМОБИЛЕЙ РУССКО-БАЛТ.",
        "РОЖДЁННЫЙ В РИГЕ, ЗАКАЛЁННЫЙ В ГОНКАХ.",
        "RUSSO-BALT  ·  C24/55  ·  1912",
    };

    // Camera keys: time, eye, look-at. The path walks the hall, drops to the chassis, rises to the
    // descending engine, then turns to the finished car and pulls back through the doorway.
    private static readonly float[] KeyTimes = { 0f, 8f, 13f, 19f, 24f, 30f, 34f, 40f, 46f, 51f, 55f };
    private static readonly Vector3[] KeyEyes =
    {
        new Vector3(9.5f, 3.2f, 7.0f),
        new Vector3(5.5f, 2.2f, 5.0f),
        new Vector3(2.6f, 1.9f, 3.6f),
        new Vector3(-3.0f, 1.8f, 3.4f),
        new Vector3(-3.6f, 2.6f, 4.4f),
        new Vector3(3.4f, 2.4f, 4.2f),
        new Vector3(-2.0f, 1.9f, 6.6f),
        new Vector3(-10.6f, 2.1f, 8.0f),
        new Vector3(-1.0f, 2.2f, 8.0f),
        new Vector3(0.8f, 2.3f, 7.7f),
        new Vector3(0.0f, 2.4f, 7.9f),
    };
    private static readonly Vector3[] KeyLooks =
    {
        new Vector3(0f, 1.2f, 0f),
        new Vector3(0f, 0.9f, 0f),
        new Vector3(0f, 0.8f, 0f),
        new Vector3(-0.8f, 0.8f, 0.2f),
        new Vector3(0f, 2.4f, 0f),
        new Vector3(0f, 1.8f, 0f),
        new Vector3(-6f, 1.0f, 4.5f),
        new Vector3(-6f, 0.9f, 4.5f),
        new Vector3(-6f, 1.0f, 4.5f),
        new Vector3(-5f, 1.2f, 4.0f),
        new Vector3(-4f, 1.3f, 3.6f),
    };

    private void Awake()
    {
        if (GameManager.Instance == null)
            new GameObject("GameManager").AddComponent<GameManager>();
        if (HasArgument("-lanhost") || HasArgument("-lanjoin"))
        {
            enabled = false;
            return;
        }
        if (HasArgument("-skipIntro") || Application.isBatchMode)
        {
            SceneManager.LoadScene("MainMenu");
            enabled = false;
            return;
        }
        if (PersistentAudioService1912.Instance != null)
            PersistentAudioService1912.Instance.SuppressMenuMusic = true;
        QualitySettings.SetQualityLevel(1, true);
        SetupScene();
        SetupUI();
        SetupAudio();
        StartCoroutine(Play());
    }

    private bool HasArgument(string argument)
    {
        string[] args = System.Environment.GetCommandLineArgs();
        foreach (string value in args)
            if (value == argument) return true;
        return false;
    }

    private void SetupScene()
    {
        // Recreate the camera at runtime so URP picks it up.
        if (Camera.main != null)
            UnityEngine.Object.DestroyImmediate(Camera.main.gameObject);
        GameObject cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(UniversalAdditionalCameraData));
        cameraObject.tag = "MainCamera";
        cinematicCamera = cameraObject.GetComponent<Camera>();
        cinematicCamera.clearFlags = CameraClearFlags.SolidColor;
        cinematicCamera.backgroundColor = new Color(0.22f, 0.17f, 0.12f);
        cinematicCamera.fieldOfView = 56f;
        cinematicCamera.nearClipPlane = 0.1f;
        cinematicCamera.farClipPlane = 200f;
        cinematicCamera.allowHDR = true;
        cinematicCamera.targetTexture = null;
        UniversalAdditionalCameraData cameraData = cinematicCamera.GetComponent<UniversalAdditionalCameraData>();
        if (cameraData == null)
            cameraData = cinematicCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
        cameraData.renderPostProcessing = true;
        cameraData.renderShadows = true;

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientSkyColor = new Color(0.95f, 0.85f, 0.72f);
        RenderSettings.ambientEquatorColor = new Color(0.75f, 0.65f, 0.55f);
        RenderSettings.ambientGroundColor = new Color(0.45f, 0.38f, 0.30f);
        RenderSettings.fog = false;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogDensity = 0.003f;
        RenderSettings.fogColor = new Color(0.75f, 0.62f, 0.48f);

        stage = Resources.Load<GameObject>("Origins/Origins_Workshop");
        if (stage != null)
        {
            GameObject stageInstance = Instantiate(stage, Vector3.zero, Quaternion.identity);
            stageInstance.name = "Origins_Workshop_Instance";
            // Make geometry double-sided so the camera inside the workshop sees walls too.
            foreach (Renderer r in stageInstance.GetComponentsInChildren<Renderer>())
            {
                if (r.sharedMaterial != null)
                    r.sharedMaterial.SetFloat("_Cull", 0f);
            }
            DressWorkshop(stageInstance);
        }

        CreateLights();
        CreateVolume();
    }

    // The authored workshop has its floor slab 20 cm above the chassis and a sunken engine stand.
    // The floor is dropped, the bare chassis is lifted onto it, and the engine is left hanging from
    // the ceiling crane so the whole assembly reads clearly from the camera path.
    private void DressWorkshop(GameObject stageInstance)
    {
        List<Texture2D> generated = new List<Texture2D>();
        Material floorMaterial = RaceMaterialFactory.CreateSurface("OriginsFloor", "wood_planks", new Color(0.34f, 0.26f, 0.18f), 2.4f, 0.12f, generated);
        Material wallMaterial = RaceMaterialFactory.CreateSurface("OriginsWall", "plaster", new Color(0.62f, 0.58f, 0.50f), 3.2f, 0.1f, generated);
        Material ironMaterial = RaceMaterialFactory.CreateLit("OriginsIron", new Color(0.15f, 0.15f, 0.16f), 0.55f, 0.45f);
        Material steelMaterial = RaceMaterialFactory.CreateLit("OriginsSteel", new Color(0.25f, 0.26f, 0.27f), 0.68f, 0.35f);
        Material woodMaterial = RaceMaterialFactory.CreateSurface("OriginsWood", "wood_planks", new Color(0.52f, 0.39f, 0.25f), 1.4f, 0.1f, generated);
        Material glassMaterial = RaceMaterialFactory.CreateLit("OriginsGlass", new Color(0.30f, 0.40f, 0.50f), 0.92f, 0.05f);
        Material lampMaterial = RaceMaterialFactory.CreateUnlit("OriginsLamp", new Color(1f, 0.86f, 0.62f));

        foreach (MeshRenderer renderer in stageInstance.GetComponentsInChildren<MeshRenderer>(true))
        {
            string name = renderer.name;
            if (name == "Workshop_Floor")
            {
                renderer.transform.position += Vector3.down * 0.2f;
                renderer.sharedMaterial = floorMaterial;
                continue;
            }
            if (name.StartsWith("Chassis_"))
            {
                // The bare frame is raised on trestles so it reads as a chassis under assembly
                // instead of a thin line lying on the floor.
                renderer.transform.position += Vector3.up * 0.62f;
                renderer.sharedMaterial = steelMaterial;
                continue;
            }
            if (name.StartsWith("EngineStand_Base") || name.StartsWith("EngineStand_Column")
                || name.StartsWith("EngineStand_CradleArm") || name.StartsWith("EngineStand_Flywheel"))
            {
                renderer.enabled = false;
                continue;
            }
            if (name == "EngineStand_EngineBlock")
            {
                engineBlock = renderer.transform;
                engineBlockStart = engineBlock.position;
                engineBlockEnd = new Vector3(engineBlockStart.x, 1.35f, engineBlockStart.z);
                renderer.sharedMaterial = ironMaterial;
                continue;
            }
            if (name.StartsWith("Window_"))
            {
                // The authored panes sat inside the 1.2 m wall slab, so they were invisible.
                renderer.transform.position = new Vector3(renderer.transform.position.x, renderer.transform.position.y, -7.78f);
                renderer.sharedMaterial = glassMaterial;
                continue;
            }
            if (name.StartsWith("WindowSill_"))
            {
                renderer.transform.position = new Vector3(renderer.transform.position.x, renderer.transform.position.y, -7.72f);
                renderer.sharedMaterial = woodMaterial;
                continue;
            }
            if (name.StartsWith("Skylight_"))
            {
                renderer.sharedMaterial = glassMaterial;
                continue;
            }
            if (name.StartsWith("Lamp_") || name.StartsWith("LampCable"))
            {
                renderer.sharedMaterial = name.StartsWith("Lamp_") ? lampMaterial : ironMaterial;
                continue;
            }
            if (name.StartsWith("Wall_"))
            {
                renderer.sharedMaterial = wallMaterial;
                continue;
            }
            if (name.StartsWith("Truss_") || name.StartsWith("Tube_OBJ"))
            {
                renderer.sharedMaterial = ironMaterial;
                continue;
            }
        }

        BuildWorkshopProps(stageInstance.transform, woodMaterial, ironMaterial, steelMaterial);
        if (engineBlock != null)
        {
            // The authored block is a plain box. A head, four valve caps and a sump turn it into
            // a recognisable four-cylinder engine while it hangs over the chassis.
            AddBox(engineBlock, "EngineHead", new Vector3(0f, 0.28f, 0f), new Vector3(0.72f, 0.16f, 0.52f), ironMaterial);
            AddBox(engineBlock, "EngineSump", new Vector3(0f, -0.26f, 0f), new Vector3(0.60f, 0.16f, 0.44f), ironMaterial);
            for (int i = 0; i < 4; i++)
            {
                GameObject valve = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                valve.name = "EngineValve_" + i;
                valve.transform.SetParent(engineBlock, false);
                valve.transform.localPosition = new Vector3(-0.24f + i * 0.16f, 0.40f, 0f);
                valve.transform.localScale = new Vector3(0.07f, 0.09f, 0.07f);
                valve.GetComponent<MeshRenderer>().sharedMaterial = ironMaterial;
                Object.Destroy(valve.GetComponent<Collider>());
            }
        }

        // A chain from the roof truss to the hanging engine.
        GameObject chainObject = new GameObject("HoistChain");
        chainObject.transform.SetParent(stageInstance.transform, false);
        hoistChain = chainObject.AddComponent<LineRenderer>();
        hoistChain.positionCount = 2;
        hoistChain.startWidth = 0.035f;
        hoistChain.endWidth = 0.035f;
        hoistChain.useWorldSpace = true;
        hoistChain.sharedMaterial = RaceMaterialFactory.CreateUnlit("OriginsChain", new Color(0.22f, 0.21f, 0.19f));
        hoistChain.shadowCastingMode = ShadowCastingMode.Off;

        SpawnMechanic(new Vector3(-4.6f, 0f, -3.4f), 24f);
        SpawnMechanic(new Vector3(4.6f, 0f, -3.2f), 156f);
        SpawnMechanic(new Vector3(-3.2f, 0f, 3.8f), 168f);
        SpawnMechanic(new Vector3(3.4f, 0f, 3.6f), 196f);

        SpawnHeroCar();
        CreateSparks();
        CreateDust();
    }

    // Benches, crates and barrels turn the empty hall into a working workshop. Everything is a
    // primitive with a period material, so the cost stays at a few dozen draw calls.
    private void BuildWorkshopProps(Transform parent, Material wood, Material iron, Material steel)
    {
        AddBox(parent, "Bench_A", new Vector3(-11.5f, 0.45f, 3.2f), new Vector3(3.2f, 0.9f, 1.2f), wood);
        AddBox(parent, "Bench_B", new Vector3(11.5f, 0.45f, 3.2f), new Vector3(3.2f, 0.9f, 1.2f), wood);
        AddBox(parent, "Bench_C", new Vector3(-11.5f, 0.45f, -3.4f), new Vector3(3.2f, 0.9f, 1.2f), wood);
        AddBox(parent, "Bench_D", new Vector3(11.5f, 0.45f, -3.4f), new Vector3(3.2f, 0.9f, 1.2f), wood);
        AddBox(parent, "ToolRack_A", new Vector3(-11.5f, 1.9f, 2.55f), new Vector3(3.0f, 1.4f, 0.12f), iron);
        AddBox(parent, "ToolRack_B", new Vector3(11.5f, 1.9f, 2.55f), new Vector3(3.0f, 1.4f, 0.12f), iron);
        // The back wall is in frame during the chassis shots, so it gets a tool board and a shelf.
        AddBox(parent, "BackToolBoard", new Vector3(-2.2f, 2.3f, -8.22f), new Vector3(3.6f, 1.6f, 0.1f), wood);
        AddBox(parent, "BackShelf", new Vector3(3.2f, 1.7f, -8.2f), new Vector3(2.4f, 0.12f, 0.5f), wood);
        for (int i = 0; i < 5; i++)
            AddBox(parent, "ShelfCan_" + i, new Vector3(2.4f + i * 0.4f, 1.9f, -8.2f), new Vector3(0.22f, 0.3f, 0.22f), iron);
        for (int i = 0; i < 4; i++)
            AddBox(parent, "HangingTool_" + i, new Vector3(-3.4f + i * 0.8f, 2.1f, -8.14f), new Vector3(0.08f, 0.9f, 0.06f), steel);

        AddBox(parent, "Crate_A", new Vector3(-7.6f, 0.35f, 1.2f), new Vector3(0.7f, 0.7f, 0.7f), wood);
        AddBox(parent, "Crate_B", new Vector3(-7.0f, 0.3f, 1.7f), new Vector3(0.6f, 0.6f, 0.6f), wood);
        AddBox(parent, "Crate_C", new Vector3(7.4f, 0.35f, 1.4f), new Vector3(0.7f, 0.7f, 0.7f), wood);
        AddBox(parent, "Crate_D", new Vector3(8.0f, 0.28f, 2.0f), new Vector3(0.55f, 0.55f, 0.55f), wood);
        AddBox(parent, "Crate_E", new Vector3(-7.2f, 0.9f, 1.3f), new Vector3(0.55f, 0.55f, 0.55f), wood);

        for (int i = 0; i < 4; i++)
        {
            GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = "Barrel_" + i;
            barrel.transform.SetParent(parent, false);
            barrel.transform.localPosition = new Vector3(-9.2f + i * 0.75f, 0.42f, -2.6f);
            barrel.transform.localScale = new Vector3(0.55f, 0.42f, 0.55f);
            barrel.GetComponent<MeshRenderer>().sharedMaterial = steel;
            Object.Destroy(barrel.GetComponent<Collider>());
        }

        // Trestles under the raised chassis.
        for (int side = -1; side <= 1; side += 2)
        {
            AddBox(parent, "Trestle_A" + side, new Vector3(side * 1.6f, 0.3f, 0.38f), new Vector3(0.16f, 0.6f, 0.16f), iron);
            AddBox(parent, "Trestle_B" + side, new Vector3(side * 1.6f, 0.3f, -0.38f), new Vector3(0.16f, 0.6f, 0.16f), iron);
            AddBox(parent, "Trestle_Top" + side, new Vector3(side * 1.6f, 0.6f, 0f), new Vector3(0.2f, 0.08f, 0.9f), iron);
        }

        // A spare axle and a stack of wheels give the chassis area some depth.
        AddBox(parent, "SpareAxle", new Vector3(5.6f, 0.35f, -2.8f), new Vector3(2.2f, 0.12f, 0.12f), steel);
        for (int i = 0; i < 3; i++)
        {
            GameObject wheel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            wheel.name = "SpareWheel_" + i;
            wheel.transform.SetParent(parent, false);
            wheel.transform.localPosition = new Vector3(5.2f + i * 0.42f, 0.44f, -3.4f);
            wheel.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            wheel.transform.localScale = new Vector3(0.88f, 0.12f, 0.88f);
            wheel.GetComponent<MeshRenderer>().sharedMaterial = wood;
            Object.Destroy(wheel.GetComponent<Collider>());
        }
    }

    private static void AddBox(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        box.name = name;
        box.transform.SetParent(parent, false);
        box.transform.localPosition = position;
        box.transform.localScale = size;
        box.GetComponent<MeshRenderer>().sharedMaterial = material;
        Object.Destroy(box.GetComponent<Collider>());
    }

    private void SpawnMechanic(Vector3 position, float yaw)
    {
        GameObject prefab = Resources.Load<GameObject>("Characters/Mechanic_1912");
        if (prefab == null) return;
        GameObject mechanic = Instantiate(prefab, position, Quaternion.Euler(0f, yaw, 0f));
        mechanic.name = "Origins_Mechanic";
        foreach (Collider collider in mechanic.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (Rigidbody body in mechanic.GetComponentsInChildren<Rigidbody>(true))
            body.isKinematic = true;
        Animator animator = mechanic.GetComponentInChildren<Animator>(true);
        if (animator != null)
            animator.enabled = false;
    }

    private void SpawnHeroCar()
    {
        GameObject prefab = Resources.Load<GameObject>("Vehicles/russo_balt_c24_55");
        if (prefab == null) return;
        heroCar = Instantiate(prefab, new Vector3(-6f, 0f, 4.5f), Quaternion.Euler(0f, 200f, 0f));
        heroCar.name = "Origins_FinishedCar";
        foreach (MonoBehaviour behaviour in heroCar.GetComponentsInChildren<MonoBehaviour>(true))
        {
            string typeName = behaviour.GetType().Name;
            if (typeName.Contains("VehicleController") || typeName.Contains("VehicleInput")
                || typeName.Contains("AIDriver") || typeName.Contains("Camera"))
                behaviour.enabled = false;
        }
        foreach (Rigidbody body in heroCar.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.useGravity = false;
        }
        foreach (Collider collider in heroCar.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;

        // Two warm headlamps that switch on for the final reveal.
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject lampObject = new GameObject("Origins_Headlamp_" + side, typeof(Light));
            lampObject.transform.SetParent(heroCar.transform, false);
            lampObject.transform.localPosition = new Vector3(side * 0.63f, 0.96f, 1.95f);
            lampObject.transform.localRotation = Quaternion.LookRotation(Vector3.forward, Vector3.up);
            Light lamp = lampObject.GetComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = new Color(1f, 0.82f, 0.52f);
            lamp.intensity = 0f;
            lamp.range = 14f;
            lamp.spotAngle = 48f;
            lamp.innerSpotAngle = 26f;
            lamp.shadows = LightShadows.None;
            headlamps.Add(lamp);
        }
    }

    private void CreateLights()
    {
        GameObject key = new GameObject("Key", typeof(Light));
        key.transform.position = new Vector3(-6f, 8f, 6f);
        key.transform.LookAt(new Vector3(0f, 1.5f, 0f));
        Light keyLight = key.GetComponent<Light>();
        keyLight.type = LightType.Directional;
        keyLight.color = new Color(1f, 0.92f, 0.78f);
        keyLight.intensity = 2.6f;
        keyLight.shadows = LightShadows.Soft;

        GameObject fill = new GameObject("Fill", typeof(Light));
        fill.transform.position = new Vector3(6f, 5f, -4f);
        fill.transform.LookAt(new Vector3(0f, 1.5f, 0f));
        Light fillLight = fill.GetComponent<Light>();
        fillLight.type = LightType.Directional;
        fillLight.color = new Color(0.85f, 0.90f, 1.0f);
        fillLight.intensity = 1.4f;
        fillLight.shadows = LightShadows.None;

        GameObject rim = new GameObject("Rim", typeof(Light));
        rim.transform.position = new Vector3(5f, 4f, -3f);
        rim.transform.LookAt(new Vector3(0f, 1.5f, 0f));
        Light rimLight = rim.GetComponent<Light>();
        rimLight.type = LightType.Directional;
        rimLight.color = new Color(0.45f, 0.62f, 0.85f);
        rimLight.intensity = 0.6f;
        rimLight.shadows = LightShadows.None;

        // Warm pools under the six hanging lamps.
        float[] lampX = { 12f, 7.71f, 3.43f, -0.86f, -5.14f, -9.43f };
        foreach (float x in lampX)
        {
            GameObject lampObject = new GameObject("LampGlow", typeof(Light));
            lampObject.transform.position = new Vector3(x, 6.6f, 0f);
            Light lamp = lampObject.GetComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.78f, 0.48f);
            lamp.intensity = 9f;
            lamp.range = 11f;
            lamp.shadows = LightShadows.None;
            lampLights.Add(lamp);
        }

        // A soft key over the finished car.
        GameObject carKey = new GameObject("CarKey", typeof(Light));
        carKey.transform.position = new Vector3(-6f, 5.5f, 4.5f);
        carKey.transform.LookAt(new Vector3(-6f, 0.8f, 4.5f));
        Light carSpot = carKey.GetComponent<Light>();
        carSpot.type = LightType.Spot;
        carSpot.color = new Color(1f, 0.86f, 0.64f);
        carSpot.intensity = 22f;
        carSpot.range = 12f;
        carSpot.spotAngle = 70f;
        carSpot.innerSpotAngle = 40f;
        carSpot.shadows = LightShadows.Soft;
    }

    private void CreateVolume()
    {
        VolumeProfile volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        Bloom bloom = volumeProfile.Add<Bloom>(true);
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.42f;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 0.82f;
        Vignette vignette = volumeProfile.Add<Vignette>(true);
        vignette.intensity.overrideState = true;
        vignette.intensity.value = 0.24f;
        ColorAdjustments color = volumeProfile.Add<ColorAdjustments>(true);
        color.postExposure.overrideState = true;
        color.postExposure.value = 0.18f;
        color.contrast.overrideState = true;
        color.contrast.value = 12f;
        GameObject volumeObject = new GameObject("CinematicVolume", typeof(Volume));
        Volume volume = volumeObject.GetComponent<Volume>();
        volume.sharedProfile = volumeProfile;
        volume.isGlobal = true;
        volume.priority = 50f;
    }

    private void CreateSparks()
    {
        Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[16];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
        texture.SetPixels(pixels);
        texture.Apply();
        Material material = RaceMaterialFactory.CreateParticle("OriginsSparks", new Color(1f, 0.72f, 0.32f, 1f), texture);
        GameObject sparkObject = new GameObject("OriginsSparks", typeof(ParticleSystem));
        sparkObject.transform.position = new Vector3(0f, 1.6f, 0.4f);
        sparks = sparkObject.GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = sparks.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 90;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.9f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 3.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
        main.startColor = new Color(1f, 0.72f, 0.32f, 1f);
        main.gravityModifier = 1.1f;
        ParticleSystem.ShapeModule shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 38f;
        shape.radius = 0.05f;
        ParticleSystem.EmissionModule emission = sparks.emission;
        emission.rateOverTime = 14f;
        ParticleSystemRenderer renderer = sparkObject.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private void CreateDust()
    {
        Texture2D texture = Resources.Load<Texture2D>("Textures/particle_smoke");
        Material material = RaceMaterialFactory.CreateParticle("OriginsDust", new Color(1f, 0.86f, 0.62f, 0.16f), texture);
        GameObject dustObject = new GameObject("OriginsDust", typeof(ParticleSystem));
        dust = dustObject.GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = dust.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 140;
        main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 12f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.1f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.06f);
        main.startColor = new Color(1f, 0.86f, 0.62f, 0.18f);
        main.gravityModifier = -0.005f;
        ParticleSystem.ShapeModule shape = dust.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(26f, 6f, 14f);
        shape.position = new Vector3(0f, 3.5f, 0f);
        ParticleSystem.EmissionModule emission = dust.emission;
        emission.rateOverTime = 16f;
        ParticleSystemRenderer renderer = dustObject.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
    }

    private void SetupUI()
    {
        canvas = UIUtils.CreateCanvas("OriginsCanvas", 100);
        fade = UIUtils.Panel(canvas.transform, "Fade", Color.black, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, false);
        historyText = UIUtils.Text(canvas.transform, "History", "", 22, UITheme.Cream, TextAnchor.LowerCenter,
            new Vector2(0.08f, 0.02f), new Vector2(0.92f, 0.16f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        titleText = UIUtils.Text(canvas.transform, "Title", "", 30, UITheme.Brass, TextAnchor.LowerCenter,
            new Vector2(0.12f, 0.17f), new Vector2(0.88f, 0.25f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        titleText.color = new Color(UITheme.Brass.r, UITheme.Brass.g, UITheme.Brass.b, 0f);
        skipHint = UIUtils.Text(canvas.transform, "Skip", "ENTER / ПРОБЕЛ / ТАП — ПРОПУСТИТЬ", 12, UITheme.Muted, TextAnchor.LowerCenter,
            new Vector2(0.30f, 0.005f), new Vector2(0.70f, 0.03f), Vector2.zero, Vector2.zero);
        skipHint.color = new Color(UITheme.Muted.r, UITheme.Muted.g, UITheme.Muted.b, 0f);
        Image skipHit = UIUtils.Panel(canvas.transform, "SkipInput", new Color(0f, 0f, 0f, 0.001f), Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, true);
        skipButton = skipHit.gameObject.AddComponent<Button>();
        skipButton.targetGraphic = skipHit;
        ColorBlock skipColors = skipButton.colors;
        skipColors.normalColor = new Color(0f, 0f, 0f, 0f);
        skipColors.highlightedColor = new Color(0f, 0f, 0f, 0f);
        skipColors.pressedColor = new Color(0f, 0f, 0f, 0f);
        skipColors.selectedColor = new Color(0f, 0f, 0f, 0f);
        skipColors.fadeDuration = 0f;
        skipButton.colors = skipColors;
        skipButton.onClick.AddListener(() =>
        {
            if (cinematicTime >= SkipArmTime) LeaveCinematic();
        });
        fade.color = new Color(0f, 0f, 0f, 1f);
    }

    private void SetupAudio()
    {
        AudioClip clip = Resources.Load<AudioClip>("Audio/OriginsMusic/OriginsIntro");
        if (clip == null)
            Debug.LogWarning("OriginsIntro music clip is missing.", this);
        music = gameObject.AddComponent<AudioSource>();
        music.clip = clip;
        music.playOnAwake = false;
        music.loop = false;
        music.spatialBlend = 0f;
        music.ignoreListenerPause = true;
        music.volume = 0f;
        if (clip != null) music.Play();

        AudioClip workshop = Resources.Load<AudioClip>("Audio/OriginsMusic/OriginsWorkshop");
        if (workshop != null)
        {
            ambience = gameObject.AddComponent<AudioSource>();
            ambience.clip = workshop;
            ambience.loop = true;
            ambience.spatialBlend = 0f;
            ambience.ignoreListenerPause = true;
            ambience.volume = 0f;
            ambience.Play();
        }

        oneShots = gameObject.AddComponent<AudioSource>();
        oneShots.playOnAwake = false;
        oneShots.spatialBlend = 0f;
        oneShots.ignoreListenerPause = true;
    }

    private IEnumerator Play()
    {
        yield return null;
        skipArmed = false;
        while (cinematicTime < TotalDuration)
        {
            cinematicTime += Time.unscaledDeltaTime;
            if (!skipArmed && cinematicTime >= SkipArmTime)
            {
                skipArmed = true;
                if (skipHint != null) skipHint.color = UITheme.Muted;
            }
            ApplyFrame(cinematicTime);
            yield return null;
        }
        LeaveCinematic();
    }

    private void Update()
    {
        if (isLeaving) return;
        if (cinematicTime < SkipArmTime) return;
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        var pointer = UnityEngine.InputSystem.Pointer.current;
        bool skip = false;
        if (keyboard != null)
            skip = keyboard.enterKey.wasPressedThisFrame || keyboard.spaceKey.wasPressedThisFrame;
        if (pointer != null && pointer.press.wasPressedThisFrame)
            skip = true;
        if (skip) LeaveCinematic();
    }

    private void ApplyFrame(float t)
    {
        ApplyCamera(t);
        ApplyEngine(t);
        ApplyAudio(t);
        ApplyText(t);
        ApplyFade(t);
    }

    private void ApplyCamera(float t)
    {
        int index = 0;
        while (index < KeyTimes.Length - 2 && t > KeyTimes[index + 1]) index++;
        float span = Mathf.Max(0.001f, KeyTimes[index + 1] - KeyTimes[index]);
        float local = Mathf.Clamp01((t - KeyTimes[index]) / span);
        float eased = local * local * (3f - 2f * local);
        Vector3 eye = Vector3.Lerp(KeyEyes[index], KeyEyes[index + 1], eased);
        Vector3 look = Vector3.Lerp(KeyLooks[index], KeyLooks[index + 1], eased);
        // A slow breathing sway keeps the shot alive without looking handheld.
        eye += new Vector3(Mathf.Sin(t * 0.31f) * 0.045f, Mathf.Sin(t * 0.23f + 1.1f) * 0.03f, Mathf.Cos(t * 0.27f) * 0.04f);
        cinematicCamera.transform.position = eye;
        cinematicCamera.transform.rotation = Quaternion.LookRotation(look - eye, Vector3.up);
        cinematicCamera.fieldOfView = Mathf.Lerp(56f, 48f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / TotalDuration)));
    }

    private void ApplyEngine(float t)
    {
        if (engineBlock != null)
        {
            float lower = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(EngineLowerStart, EngineLowerEnd, t));
            engineBlock.position = Vector3.Lerp(engineBlockStart, engineBlockEnd, lower);
            if (hoistChain != null)
            {
                hoistChain.SetPosition(0, new Vector3(engineBlock.position.x, 7.8f, engineBlock.position.z));
                hoistChain.SetPosition(1, engineBlock.position + Vector3.up * 0.25f);
            }
        }
        if (sparks != null)
        {
            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.rateOverTime = t > EngineLowerStart && t < EngineLowerEnd + 2f ? 18f : 5f;
        }
        if (!headlampsOn && t >= 38f)
        {
            headlampsOn = true;
            foreach (Light lamp in headlamps)
                lamp.intensity = 6f;
        }
        foreach (Light lamp in lampLights)
            lamp.intensity = 8.4f + Mathf.Sin(Time.unscaledTime * 1.7f + lamp.transform.position.x) * 0.5f;
    }

    private void ApplyAudio(float t)
    {
        float musicVolume = GameManager.Instance != null ? Mathf.Clamp01(GameManager.Instance.Settings.musicVolume) : 0.7f;
        float ambientVolume = GameManager.Instance != null ? Mathf.Clamp01(GameManager.Instance.Settings.ambientVolume) : 0.7f;
        if (music != null)
        {
            float fadeMul = Mathf.Clamp01(t / 2f) * (1f - Mathf.SmoothStep(TotalDuration - 2f, TotalDuration, t));
            music.volume = musicVolume * 0.85f * fadeMul;
        }
        if (ambience != null)
        {
            float fadeMul = Mathf.Clamp01(t / 1.5f) * (1f - Mathf.SmoothStep(TotalDuration - 2f, TotalDuration, t));
            ambience.volume = ambientVolume * 0.5f * fadeMul;
        }
        if (!clankPlayed && t >= EngineLowerStart)
        {
            clankPlayed = true;
            PlayOneShot("Audio/metal_release_clunk", 0.55f);
        }
        if (!crankPlayed && t >= 47f)
        {
            crankPlayed = true;
            PlayOneShot("Audio/starter_hand_crank", 0.7f);
        }
    }

    private void PlayOneShot(string resource, float volume)
    {
        if (oneShots == null) return;
        AudioClip clip = Resources.Load<AudioClip>(resource);
        if (clip != null) oneShots.PlayOneShot(clip, volume);
    }

    private void ApplyText(float t)
    {
        if (historyText != null)
        {
            float lineLength = TotalDuration / HistoryLines.Length;
            int index = Mathf.Clamp(Mathf.FloorToInt(t / lineLength), 0, HistoryLines.Length - 1);
            historyText.text = HistoryLines[index];
            Color c = UITheme.Cream;
            float local = (t % lineLength) / lineLength;
            c.a = Mathf.Clamp01(Mathf.Sin(local * Mathf.PI));
            historyText.color = c;
        }
        if (titleText != null)
        {
            Color c = UITheme.Brass;
            c.a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(48f, 51f, t)) * (1f - Mathf.SmoothStep(TotalDuration - 1.5f, TotalDuration, t));
            titleText.color = c;
            titleText.text = "RUSSO-BALT  C24/55";
        }
    }

    private void ApplyFade(float t)
    {
        float fadeAlpha;
        if (t < 1.5f) fadeAlpha = 1f - Mathf.Clamp01(t / 1.5f);
        else if (t > TotalDuration - 1.5f) fadeAlpha = Mathf.Clamp01((t - (TotalDuration - 1.5f)) / 1.5f);
        else fadeAlpha = 0f;
        fade.color = new Color(0f, 0f, 0f, fadeAlpha);
    }

    private void LeaveCinematic()
    {
        if (isLeaving) return;
        isLeaving = true;
        if (PersistentAudioService1912.Instance != null)
            PersistentAudioService1912.Instance.SuppressMenuMusic = false;
        if (music != null) music.Stop();
        if (ambience != null) ambience.Stop();
        SceneManager.LoadScene("MainMenu");
    }
}
