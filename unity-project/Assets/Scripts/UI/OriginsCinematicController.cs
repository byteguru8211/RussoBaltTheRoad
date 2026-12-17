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
    private int spawnedMechanicCount;
    private Transform engineBlock;
    private Vector3 engineBlockStart;
    private Vector3 engineBlockEnd;
    private LineRenderer hoistChain;
    private readonly List<Light> lampLights = new List<Light>();
    private readonly List<Light> headlamps = new List<Light>();
    private readonly List<Light> forgeLights = new List<Light>();
    private ParticleSystem sparks;
    private ParticleSystem grinderSparks;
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
            if (name.StartsWith("Foreman_") || name.StartsWith("Worker_")
                || name.StartsWith("Mechanic_Figure") || name.StartsWith("Mechanic_Coat"))
            {
                // These authored figures are flat cut-out cards. The scene uses real 3D mechanics.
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
        DressWorkshopExtras(stageInstance.transform, woodMaterial, ironMaterial, steelMaterial, glassMaterial, lampMaterial);
        DressFactoryHall(stageInstance.transform, woodMaterial, ironMaterial, steelMaterial, glassMaterial, lampMaterial);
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

        SpawnMechanic(new Vector3(-4.6f, 0f, -3.4f));
        SpawnMechanic(new Vector3(4.6f, 0f, -3.2f));
        SpawnMechanic(new Vector3(-3.2f, 0f, 3.8f));
        SpawnMechanic(new Vector3(3.4f, 0f, 3.6f));
        SpawnMechanic(new Vector3(10.2f, 0f, -3.5f));
        SpawnMechanic(new Vector3(-9.8f, 0f, -5.2f));
        SpawnMechanic(new Vector3(-8.4f, 0f, 4.9f));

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

    // Everything that turns the empty hall into a working assembly shop: the crane gantry over the
    // engine, a second chassis under construction, a forge, benches with tools, wall boards and
    // the reveal between rope stanchions around the finished car.
    private void DressWorkshopExtras(Transform parent, Material wood, Material iron, Material steel, Material glass, Material lamp)
    {
        Material brass = RaceMaterialFactory.CreateLit("OriginsBrass", new Color(0.62f, 0.48f, 0.22f), 0.82f, 0.28f);
        Material brick = RaceMaterialFactory.CreateLit("OriginsBrick", new Color(0.38f, 0.24f, 0.19f), 0.86f, 0.05f);
        Material paper = RaceMaterialFactory.CreateLit("OriginsPaper", new Color(0.86f, 0.82f, 0.68f), 0.9f, 0.02f);
        Material fire = RaceMaterialFactory.CreateUnlit("OriginsFire", new Color(1f, 0.45f, 0.12f));

        // Crane beam hangs from the roof truss. Floor posts stood right in the camera path and
        // blocked the chassis, so the beam is carried by two short ceiling hangers instead. The
        // beam must stay below the 7 m ceiling, or the trolley reads as a box floating in the air.
        for (int side = -1; side <= 1; side += 2)
            AddBox(parent, "GantryHanger_" + side, new Vector3(side * 2.3f, 6.88f, 0.4f), new Vector3(0.14f, 0.5f, 0.14f), iron);
        AddBox(parent, "GantryBeam", new Vector3(0f, 6.55f, 0.4f), new Vector3(5.0f, 0.3f, 0.32f), iron);
        AddBox(parent, "GantryTrolley", new Vector3(0f, 6.32f, 0.4f), new Vector3(0.66f, 0.24f, 0.46f), steel);
        AddBox(parent, "GantryHook", new Vector3(0f, 6.05f, 0.4f), new Vector3(0.14f, 0.46f, 0.14f), steel);

        // A second chassis on trestles fills the right bay and shows the line of assembly.
        for (int side = -1; side <= 1; side += 2)
        {
            AddBox(parent, "SecondChassisRail_" + side, new Vector3(8.4f + side * 0.62f, 0.82f, 3.4f), new Vector3(0.16f, 0.2f, 4.6f), steel);
            AddBox(parent, "SecondChassisCross_A" + side, new Vector3(8.4f, 0.82f, 3.4f + side * 1.6f), new Vector3(1.4f, 0.14f, 0.14f), steel);
            AddBox(parent, "SecondAxle_" + side, new Vector3(8.4f, 0.55f, 3.4f + side * 1.7f), new Vector3(2.05f, 0.16f, 0.16f), iron);
            AddBox(parent, "SecondTrestle_A" + side, new Vector3(7.7f, 0.36f, 3.4f + side * 1.5f), new Vector3(0.18f, 0.72f, 0.18f), wood);
            AddBox(parent, "SecondTrestle_B" + side, new Vector3(9.1f, 0.36f, 3.4f + side * 1.5f), new Vector3(0.18f, 0.72f, 0.18f), wood);
        }
        AddBox(parent, "SecondBodyShell", new Vector3(8.4f, 1.55f, 3.0f), new Vector3(1.75f, 0.9f, 3.6f), steel);
        AddCylinder(parent, "SecondSpareEngine", new Vector3(10.9f, 0.72f, 1.2f), 0.62f, 0.55f, Quaternion.identity, iron);

        // Bench along the back wall with a vise and loose tools.
        AddBox(parent, "BackBench", new Vector3(6.4f, 0.45f, -7.35f), new Vector3(3.6f, 0.12f, 0.9f), wood);
        for (int leg = -1; leg <= 1; leg += 2)
            AddBox(parent, "BackBenchLeg_" + leg, new Vector3(6.4f + leg * 1.5f, 0.22f, -7.35f), new Vector3(0.14f, 0.44f, 0.7f), wood);
        AddBox(parent, "Vise", new Vector3(5.4f, 0.62f, -7.5f), new Vector3(0.35f, 0.24f, 0.28f), iron);
        for (int tool = 0; tool < 5; tool++)
            AddBox(parent, "BenchTool_" + tool, new Vector3(6.0f + tool * 0.42f, 0.55f, -7.4f), new Vector3(0.06f, 0.05f, 0.42f), steel);

        // Blueprint table with paper sheets and a desk lamp.
        AddBox(parent, "DraftTable", new Vector3(-8.9f, 0.82f, 5.4f), new Vector3(2.6f, 0.1f, 1.4f), wood);
        for (int leg = -1; leg <= 1; leg += 2)
            for (int side = -1; side <= 1; side += 2)
                AddBox(parent, "DraftLeg_" + leg + side, new Vector3(-8.9f + leg * 1.15f, 0.4f, 5.4f + side * 0.55f), new Vector3(0.1f, 0.8f, 0.1f), wood);
        for (int sheet = 0; sheet < 3; sheet++)
            AddBox(parent, "Blueprint_" + sheet, new Vector3(-9.3f + sheet * 0.42f, 0.9f, 5.25f), new Vector3(0.5f, 0.012f, 0.72f), paper);
        AddCylinder(parent, "DraftLamp", new Vector3(-7.98f, 1.02f, 5.05f), 0.12f, 0.22f, Quaternion.identity, brass);

        // Forge corner: brick body, chimney, glowing coals and an anvil.
        AddBox(parent, "ForgeBody", new Vector3(-11.6f, 0.62f, -5.6f), new Vector3(1.5f, 1.24f, 1.2f), brick);
        AddBox(parent, "ForgeHood", new Vector3(-11.6f, 1.5f, -5.6f), new Vector3(1.7f, 0.5f, 1.4f), iron);
        AddBox(parent, "ForgeCoals", new Vector3(-11.6f, 1.1f, -5.35f), new Vector3(0.9f, 0.12f, 0.5f), fire);
        AddCylinder(parent, "ForgeChimney", new Vector3(-11.6f, 3.4f, -5.9f), 0.22f, 3.6f, Quaternion.identity, iron);
        AddBox(parent, "AnvilBase", new Vector3(-9.4f, 0.3f, -5.9f), new Vector3(0.5f, 0.6f, 0.5f), wood);
        AddBox(parent, "Anvil", new Vector3(-9.4f, 0.72f, -5.9f), new Vector3(1.1f, 0.24f, 0.42f), iron);
        AddBox(parent, "AnvilHorn", new Vector3(-8.86f, 0.72f, -5.9f), new Vector3(0.28f, 0.16f, 0.2f), iron);
        AddBox(parent, "ForgeHammer", new Vector3(-9.4f, 0.92f, -5.75f), new Vector3(0.06f, 0.06f, 0.42f), wood);

        // Grinder stand by the side wall, where a mechanic throws sparks.
        AddCylinder(parent, "GrinderPedestal", new Vector3(11.0f, 0.55f, -3.6f), 0.18f, 1.1f, Quaternion.identity, iron);
        AddCylinder(parent, "GrinderWheel", new Vector3(11.0f, 1.2f, -3.6f), 0.34f, 0.14f, Quaternion.Euler(90f, 0f, 0f), steel);
        AddBox(parent, "GrinderGuard", new Vector3(11.0f, 1.32f, -3.6f), new Vector3(0.5f, 0.1f, 0.5f), iron);
        CreateGrinderSparks(new Vector3(11.0f, 1.2f, -3.6f));

        // Stacks of wheels, barrels, buckets and a leaning ladder give the floor real depth.
        for (int i = 0; i < 4; i++)
            AddCylinder(parent, "StoredWheel_" + i, new Vector3(-10.2f + i * 0.12f, 0.28f + i * 0.26f, 0.4f), 0.62f, 0.18f, Quaternion.identity, wood);
        AddBox(parent, "SpareRim", new Vector3(-10.2f, 1.2f, 0.4f), new Vector3(1.1f, 0.1f, 1.1f), steel);
        for (int i = 0; i < 3; i++)
        {
            AddCylinder(parent, "Bucket_" + i, new Vector3(-12.2f + i * 0.6f, 0.24f, 2.2f), 0.24f, 0.44f, Quaternion.identity, steel);
            AddCylinder(parent, "OilCan_" + i, new Vector3(-7.7f + i * 0.5f, 0.16f, -1.4f), 0.12f, 0.3f, Quaternion.identity, brass);
        }
        AddBox(parent, "LadderRail_A", new Vector3(-12.55f, 1.5f, -1.2f), new Vector3(0.1f, 3f, 0.1f), wood);
        AddBox(parent, "LadderRail_B", new Vector3(-12.55f, 1.5f, -0.6f), new Vector3(0.1f, 3f, 0.1f), wood);
        for (int rung = 0; rung < 7; rung++)
            AddBox(parent, "LadderRung_" + rung, new Vector3(-12.55f, 0.4f + rung * 0.42f, -0.9f), new Vector3(0.08f, 0.06f, 0.62f), wood);
        AddBox(parent, "FloorJack", new Vector3(-4.4f, 0.16f, 2.3f), new Vector3(0.7f, 0.24f, 0.24f), iron);
        AddBox(parent, "ToolTray", new Vector3(-3.6f, 0.08f, 2.1f), new Vector3(0.9f, 0.12f, 0.5f), steel);

        // Hanging shaft belts and steam pipes across the ceiling.
        for (int i = 0; i < 5; i++)
        {
            float x = 6.2f + i * 1.35f;
            AddBox(parent, "ShaftBelt_" + i, new Vector3(x, 5.3f, 0.9f), new Vector3(0.25f, 3.4f, 0.05f), wood);
            AddCylinder(parent, "ShaftPulley_" + i, new Vector3(x, 7.0f, 0.9f), 0.3f, 0.14f, Quaternion.Euler(90f, 0f, 0f), iron);
        }
        // The belts must drive something: a line shaft along the ceiling ties the pulleys together.
        AddCylinder(parent, "ShaftDrive", new Vector3(8.9f, 7.06f, 0.9f), 0.11f, 7.4f, Quaternion.Euler(0f, 0f, 90f), steel);
        AddCylinder(parent, "SteamPipe_A", new Vector3(0f, 7.15f, -4.4f), 0.13f, 24f, Quaternion.Euler(0f, 0f, 90f), steel);
        AddCylinder(parent, "SteamPipe_B", new Vector3(0f, 7.0f, 5.2f), 0.1f, 24f, Quaternion.Euler(0f, 0f, 90f), steel);

        // Tool boards on the side walls: they sit in frame during the opening approach.
        AddBox(parent, "SideToolBoard_A", new Vector3(-12.82f, 2.3f, -1.0f), new Vector3(0.1f, 1.7f, 3.4f), wood);
        AddBox(parent, "SideToolBoard_B", new Vector3(12.82f, 2.3f, -1.0f), new Vector3(0.1f, 1.7f, 3.4f), wood);
        for (int i = 0; i < 6; i++)
        {
            AddBox(parent, "WallTool_A" + i, new Vector3(-12.74f, 2.5f, -2.4f + i * 0.56f), new Vector3(0.06f, 0.62f, 0.1f), steel);
            AddBox(parent, "WallTool_B" + i, new Vector3(12.74f, 2.5f, -2.4f + i * 0.56f), new Vector3(0.06f, 0.62f, 0.1f), steel);
        }
        // Notice board and a wall clock beside the back tool board.
        AddBox(parent, "NoticeBoard", new Vector3(3.0f, 3.1f, -8.2f), new Vector3(2.2f, 1.3f, 0.08f), wood);
        for (int note = 0; note < 4; note++)
            AddBox(parent, "Notice_" + note, new Vector3(2.2f + (note % 3) * 0.65f, 3.28f, -8.13f), new Vector3(0.5f, 0.62f, 0.01f), paper);
        AddCylinder(parent, "WallClock", new Vector3(10.0f, 4.1f, -8.2f), 0.34f, 0.08f, Quaternion.Euler(90f, 0f, 0f), brass);

        // Rope stanchions and a runner frame the finished car for the final reveal.
        AddBox(parent, "RevealRunner", new Vector3(-6f, 0.005f, 4.5f), new Vector3(2.2f, 0.01f, 5.6f), RaceMaterialFactory.CreateLit("OriginsRunner", new Color(0.28f, 0.08f, 0.07f), 0.3f, 0.05f));
        for (int side = -1; side <= 1; side += 2)
        {
            for (int end = -1; end <= 1; end += 2)
            {
                Vector3 post = new Vector3(-6f + side * 2.1f, 0f, 4.5f + end * 3.0f);
                AddCylinder(parent, "StanchionBase" + side + end, post + Vector3.up * 0.03f, 0.22f, 0.06f, Quaternion.identity, brass);
                AddCylinder(parent, "StanchionPost" + side + end, post + Vector3.up * 0.55f, 0.045f, 1.1f, Quaternion.identity, brass);
                AddCylinder(parent, "StanchionHead" + side + end, post + Vector3.up * 1.12f, 0.07f, 0.1f, Quaternion.identity, brass);
            }
        }
        // A chassis being assembled on the trestles: engine, gearbox, radiator and controls.
        // The rail height is read from the authored frame, so the parts sit on it exactly.
        float railY = 1.0f;
        foreach (MeshRenderer railRenderer in parent.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (railRenderer != null && railRenderer.name == "Chassis_Rail_L")
            {
                railY = railRenderer.bounds.max.y;
                break;
            }
        }
        AddBox(parent, "ChassisEngine", new Vector3(0f, railY + 0.22f, 0.9f), new Vector3(0.62f, 0.55f, 1.15f), iron);
        for (int cylinder = 0; cylinder < 4; cylinder++)
            AddCylinder(parent, "ChassisCylinder_" + cylinder, new Vector3(-0.24f + cylinder * 0.16f, railY + 0.55f, 0.75f), 0.075f, 0.35f, Quaternion.identity, steel);
        AddBox(parent, "ChassisGearbox", new Vector3(0f, railY + 0.12f, -0.35f), new Vector3(0.5f, 0.42f, 0.8f), iron);
        AddBox(parent, "ChassisRadiator", new Vector3(0f, railY + 0.3f, 1.85f), new Vector3(0.72f, 0.62f, 0.16f), brass);
        AddBox(parent, "ChassisSeat", new Vector3(0f, railY + 0.42f, -1.25f), new Vector3(1.1f, 0.12f, 0.5f), wood);
        AddBox(parent, "ChassisSeatBack", new Vector3(0f, railY + 0.68f, -1.5f), new Vector3(1.1f, 0.55f, 0.1f), wood);
        AddBox(parent, "ChassisDash", new Vector3(0f, railY + 0.58f, 1.15f), new Vector3(1.1f, 0.3f, 0.12f), wood);
        AddCylinder(parent, "ChassisSteeringColumn", new Vector3(0f, railY + 0.5f, 1.25f), 0.04f, 0.55f, Quaternion.Euler(62f, 0f, 0f), steel);
        AddCylinder(parent, "ChassisSteeringWheel", new Vector3(0f, railY + 0.72f, 1.05f), 0.24f, 0.05f, Quaternion.Euler(28f, 0f, 0f), wood);
        AddBox(parent, "ChassisDriveshaft", new Vector3(0f, railY - 0.1f, -1.25f), new Vector3(0.1f, 0.1f, 1.7f), steel);

        CreateForgeLight(parent, new Vector3(-11.6f, 1.5f, -5.2f));
    }

    private void DressFactoryHall(Transform parent, Material wood, Material iron, Material steel, Material glass, Material lamp)
    {
        // The large, empty wall planes in the imported shell get an early-20th-century
        // industrial rhythm: steel-framed clerestory windows, brick piers and a factory sign.
        Material brick = RaceMaterialFactory.CreateLit("OriginsHallBrick", new Color(0.38f, 0.25f, 0.20f), 0.88f, 0.02f);
        Material darkSteel = RaceMaterialFactory.CreateLit("OriginsWindowIron", new Color(0.09f, 0.105f, 0.11f), 0.58f, 0.42f);
        Material lettering = RaceMaterialFactory.CreateUnlit("OriginsSignLettering", new Color(0.88f, 0.74f, 0.48f));

        for (int side = -1; side <= 1; side += 2)
        {
            float wallX = side * 13.35f;
            for (int bay = -2; bay <= 2; bay++)
            {
                float z = bay * 3.35f;
                AddBox(parent, "FactoryBrickPier_" + side + "_" + bay, new Vector3(wallX, 3.1f, z), new Vector3(0.34f, 6.2f, 0.48f), brick);
                AddBox(parent, "FactoryPierBase_" + side + "_" + bay, new Vector3(wallX, 0.34f, z), new Vector3(0.48f, 0.68f, 0.72f), darkSteel);
                AddBox(parent, "FactoryPierCap_" + side + "_" + bay, new Vector3(wallX, 6.05f, z), new Vector3(0.52f, 0.24f, 0.72f), darkSteel);
            }

            for (int bay = -1; bay <= 1; bay++)
            {
                float z = bay * 6.7f;
                AddBox(parent, "Sconce_" + side + "_" + bay,
                    new Vector3(wallX - side * 0.55f, 2.8f, z), new Vector3(0.34f, 0.22f, 0.32f), lamp);
            }
        }

        // Frame the four existing panes on the gable wall, putting ironwork just in front of the
        // glass rather than floating window planes through the solid side walls.
        foreach (float x in new[] { -5.3f, -1.8f, 1.8f, 5.3f })
        {
            float z = -7.61f;
            AddBox(parent, "GableWindowSideA_" + x, new Vector3(x - 1.06f, 3.7f, z), new Vector3(0.10f, 2.78f, 0.11f), darkSteel);
            AddBox(parent, "GableWindowSideB_" + x, new Vector3(x + 1.06f, 3.7f, z), new Vector3(0.10f, 2.78f, 0.11f), darkSteel);
            AddBox(parent, "GableWindowLintel_" + x, new Vector3(x, 5.05f, z), new Vector3(2.22f, 0.10f, 0.11f), darkSteel);
            AddBox(parent, "GableWindowSill_" + x, new Vector3(x, 2.34f, z), new Vector3(2.22f, 0.16f, 0.16f), wood);
            for (int mullion = -1; mullion <= 1; mullion++)
                AddBox(parent, "GableWindowMullion_" + x + "_" + mullion,
                    new Vector3(x + mullion * 0.5f, 3.7f, z), new Vector3(0.07f, 2.58f, 0.12f), darkSteel);
            AddBox(parent, "GableWindowCrossbar_" + x, new Vector3(x, 3.7f, z), new Vector3(2.0f, 0.07f, 0.12f), darkSteel);
        }

        AddBox(parent, "FactorySignBoard", new Vector3(0f, 6.35f, -7.61f), new Vector3(9.2f, 0.82f, 0.18f), wood);
        AddBox(parent, "FactorySignTrimTop", new Vector3(0f, 6.79f, -7.53f), new Vector3(9.4f, 0.08f, 0.12f), darkSteel);
        AddBox(parent, "FactorySignTrimBottom", new Vector3(0f, 5.91f, -7.53f), new Vector3(9.4f, 0.08f, 0.12f), darkSteel);
        GameObject signText = new GameObject("FactorySignText");
        signText.transform.SetParent(parent, false);
        signText.transform.localPosition = new Vector3(0f, 6.35f, -7.50f);
        TextMesh textMesh = signText.AddComponent<TextMesh>();
        textMesh.text = "РУССКО-БАЛТИЙСКИЙ ВАГОННЫЙ ЗАВОД";
        textMesh.anchor = TextAnchor.MiddleCenter;
        textMesh.alignment = TextAlignment.Center;
        textMesh.characterSize = 0.075f;
        textMesh.fontSize = 42;
        textMesh.color = lettering.color;
        textMesh.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        MeshRenderer signRenderer = signText.GetComponent<MeshRenderer>();
        if (signRenderer != null)
        {
            signRenderer.sharedMaterial = lettering;
            signRenderer.shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    private static void AddCylinder(Transform parent, string name, Vector3 position, float radius, float height, Quaternion rotation, Material material)
    {
        GameObject cylinder = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        cylinder.name = name;
        cylinder.transform.SetParent(parent, false);
        cylinder.transform.localPosition = position;
        cylinder.transform.localRotation = rotation;
        cylinder.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        cylinder.GetComponent<MeshRenderer>().sharedMaterial = material;
        Object.Destroy(cylinder.GetComponent<Collider>());
    }

    private void CreateForgeLight(Transform parent, Vector3 position)
    {
        GameObject lightObject = new GameObject("ForgeGlow", typeof(Light));
        lightObject.transform.SetParent(parent, false);
        lightObject.transform.position = position;
        Light forgeLight = lightObject.GetComponent<Light>();
        forgeLight.type = LightType.Point;
        forgeLight.color = new Color(1f, 0.5f, 0.2f);
        forgeLight.intensity = 3.4f;
        forgeLight.range = 6f;
        forgeLight.shadows = LightShadows.None;
        forgeLights.Add(forgeLight);
    }

    private void CreateGrinderSparks(Vector3 position)
    {
        Texture2D texture = new Texture2D(4, 4, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[16];
        for (int i = 0; i < pixels.Length; i++) pixels[i] = Color.white;
        texture.SetPixels(pixels);
        texture.Apply();
        Material material = RaceMaterialFactory.CreateParticle("OriginsGrinderSparks", new Color(1f, 0.72f, 0.32f, 1f), texture);
        GameObject sparkObject = new GameObject("OriginsGrinderSparks", typeof(ParticleSystem));
        sparkObject.transform.position = position;
        grinderSparks = sparkObject.GetComponent<ParticleSystem>();
        ParticleSystem.MainModule main = grinderSparks.main;
        main.loop = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(2.4f, 5.2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.024f);
        main.startColor = new Color(1f, 0.68f, 0.26f, 1f);
        main.gravityModifier = 1.4f;
        ParticleSystem.ShapeModule shape = grinderSparks.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 42f;
        shape.radius = 0.08f;
        shape.rotation = new Vector3(0f, 0f, 28f);
        ParticleSystem.EmissionModule emission = grinderSparks.emission;
        emission.rateOverTime = 22f;
        ParticleSystemRenderer renderer = sparkObject.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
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

    private void SpawnMechanic(Vector3 position)
    {
        GameObject prefab = Resources.Load<GameObject>("Characters/Mechanic_1912");
        if (prefab == null) return;
        Vector3 focus = position.x > 7f ? new Vector3(-6f, 0f, 4.5f) : new Vector3(0f, 1.25f, 0f);
        Vector3 direction = focus - position;
        direction.y = 0f;
        GameObject mechanic = Instantiate(prefab, position, Quaternion.LookRotation(direction.normalized, Vector3.up));
        mechanic.name = "Origins_Mechanic";
        foreach (Collider collider in mechanic.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (Rigidbody body in mechanic.GetComponentsInChildren<Rigidbody>(true))
            body.isKinematic = true;
        Animator animator = mechanic.GetComponentInChildren<Animator>(true);
        if (animator != null)
            animator.enabled = false;
        mechanic.AddComponent<OriginsMechanicMotion>().SetActivity(spawnedMechanicCount++);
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
                hoistChain.SetPosition(0, new Vector3(engineBlock.position.x, 6.28f, engineBlock.position.z));
                hoistChain.SetPosition(1, engineBlock.position + Vector3.up * 0.25f);
            }
        }
        if (sparks != null)
        {
            ParticleSystem.EmissionModule emission = sparks.emission;
            emission.rateOverTime = t > EngineLowerStart && t < EngineLowerEnd + 2f ? 18f : 5f;
        }
        if (grinderSparks != null)
        {
            ParticleSystem.EmissionModule emission = grinderSparks.emission;
            emission.rateOverTime = Mathf.Lerp(10f, 26f, Mathf.Clamp01(1f - t / 34f));
        }
        foreach (Light forge in forgeLights)
            forge.intensity = 3.1f + Mathf.Sin(Time.unscaledTime * 5.3f + forge.transform.position.x) * 0.5f
                + Mathf.Sin(Time.unscaledTime * 11.7f) * 0.25f;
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
