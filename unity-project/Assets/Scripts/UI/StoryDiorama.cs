using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

/// <summary>
/// A small period tableau built at runtime: four 1912 racers, their crews, spectators,
/// a grandstand, the starting arch and the camp around it. The diorama lives on its own
/// layer with its own camera and render texture, so the story screen can orbit it without
/// touching the race world.
/// </summary>
[DisallowMultipleComponent]
public sealed class StoryDiorama : MonoBehaviour
{
    public const int DioramaLayer = 30;

    private sealed class Look
    {
        public string groundTexture;
        public string roadTexture;
        public Color groundTint;
        public Color roadTint;
        public Color skyTop;
        public Color skyHorizon;
        public Color hillTint;
        public Color farHillTint;
        public Color sunColor;
        public bool snow;
        public bool coast;
        public bool town;
    }

    private sealed class Shot
    {
        public string title;
        public string note;
        public Vector3 target;
        public float azimuth;
        public float elevation;
        public float distance;
    }

    private sealed class Flag
    {
        public Transform transform;
        public Quaternion baseRotation;
        public float phase;
    }

    public event Action<string, string> CaptionChanged;

    public int CurrentExhibit { get; private set; }
    public string CurrentTitle { get; private set; } = "Лагерь перед стартом";
    public string CurrentNote { get; private set; } = "Четыре экипажа, механики и публика у полотняной арки. Потяните панораму мышью, колесо приближает.";

    private static readonly string[] ExhibitTitles = { "Обзор", "Флагман", "Соперники", "Публика", "Старт" };

    private readonly List<Flag> flags = new List<Flag>();
    private Camera dioramaCamera;
    private GameObject stage;
    private Look look;
    private Shot[] shots;
    private Transform carFlagship;
    private Transform sunTransform;

    private Vector3 target;
    private Vector3 desiredTarget;
    private float azimuth;
    private float desiredAzimuth;
    private float elevation;
    private float desiredElevation;
    private float distance;
    private float desiredDistance;
    private float idleTime;
    private bool built;

    public static string TitleForExhibit(int index)
    {
        return ExhibitTitles[Mathf.Clamp(index, 0, ExhibitTitles.Length - 1)];
    }

    public void Build(TrackData track)
    {
        if (built) return;

        look = LookFor(track);
        shots = CreateShots();

        transform.position = new Vector3(4200f, 0f, 4200f);

        stage = new GameObject("DioramaStage");
        stage.transform.SetParent(transform, false);

        BuildSky();
        BuildGround();
        BuildCamp();
        BuildCars();
        BuildCrowd();
        BuildBunting();

        CreateCamera();
        ApplyShot(0, true);
        UpdateCamera();
        built = true;
    }

    public void ApplyShot(int index, bool immediate)
    {
        index = Mathf.Clamp(index, 0, shots.Length - 1);
        Shot shot = shots[index];
        CurrentExhibit = index;
        CurrentTitle = shot.title;
        CurrentNote = shot.note;
        desiredTarget = shot.target;
        desiredAzimuth = shot.azimuth;
        desiredElevation = shot.elevation;
        desiredDistance = shot.distance;
        idleTime = 0f;
        if (immediate)
        {
            target = desiredTarget;
            azimuth = desiredAzimuth;
            elevation = desiredElevation;
            distance = desiredDistance;
        }
        CaptionChanged?.Invoke(shot.title, shot.note);
    }

    public void FocusExhibit(int index)
    {
        ApplyShot(index, false);
    }

    /// <summary>Snap the camera to a preset and redraw immediately (used by previews and tests).</summary>
    public void PreviewShot(int index)
    {
        if (!built) return;
        ApplyShot(index, true);
        UpdateCamera();
        if (dioramaCamera != null) dioramaCamera.Render();
    }

    public void Orbit(Vector2 delta)
    {
        idleTime = 0f;
        desiredAzimuth = Mathf.Clamp(desiredAzimuth - delta.x * 0.22f, -110f, 40f);
        desiredElevation = Mathf.Clamp(desiredElevation + delta.y * 0.16f, 3f, 34f);
    }

    public void Zoom(float amount)
    {
        idleTime = 0f;
        desiredDistance = Mathf.Clamp(desiredDistance - amount * 1.4f, 7f, 34f);
    }

    /// <summary>Raycast into the rendered diorama for a screen position inside its viewport.</summary>
    public bool Click(Vector2 screenPosition)
    {
        if (!built || dioramaCamera == null) return false;
        Ray ray = dioramaCamera.ScreenPointToRay(screenPosition);
        if (Physics.Raycast(ray, out RaycastHit hit, 400f, 1 << DioramaLayer, QueryTriggerInteraction.Ignore))
        {
            StoryExhibit exhibit = hit.collider.GetComponentInParent<StoryExhibit>();
            if (exhibit != null)
            {
                if (exhibit.title == "car") FocusCar(exhibit.transform);
                else FocusExhibit(exhibit.index);
                return true;
            }
        }
        return false;
    }

    private void FocusCar(Transform car)
    {
        if (car == null) return;
        bool flagship = carFlagship != null && (car == carFlagship || car.IsChildOf(carFlagship));
        int index = flagship ? 1 : 2;
        Shot shot = shots[index];
        desiredTarget = car.position + Vector3.up * 1.1f;
        desiredAzimuth = flagship ? -58f : -14f;
        desiredElevation = 9f;
        desiredDistance = flagship ? 8.5f : 10.5f;
        CurrentExhibit = index;
        CurrentTitle = flagship ? "Russo-Balt C24/55" : "Соперники";
        CurrentNote = flagship
            ? "Борт №7: четыре цилиндра, ручной старт и запасной бак на подножке. Экипаж русского завода."
            : "Benz, Fiat S76 и Mercedes 37/90. Три школы конструирования на одной линии старта.";
        idleTime = 0f;
        CaptionChanged?.Invoke(CurrentTitle, CurrentNote);
        _ = shot;
    }

    private void Update()
    {
        if (!built) return;
        float deltaTime = Mathf.Min(0.05f, Time.unscaledDeltaTime);
        idleTime += deltaTime;
        // A slow drift keeps the living picture moving until the player grabs it.
        if (idleTime > 6f && CurrentExhibit == 0)
            desiredAzimuth += 1.1f * deltaTime;

        float ease = 1f - Mathf.Exp(-5.5f * deltaTime);
        target = Vector3.Lerp(target, desiredTarget, ease);
        azimuth = Mathf.Lerp(azimuth, desiredAzimuth, ease);
        elevation = Mathf.Lerp(elevation, desiredElevation, ease);
        distance = Mathf.Lerp(distance, desiredDistance, ease);
        UpdateCamera();
        UpdateFlags(deltaTime);
    }

    private void UpdateCamera()
    {
        if (dioramaCamera == null) return;
        float azimuthRadians = azimuth * Mathf.Deg2Rad;
        float elevationRadians = elevation * Mathf.Deg2Rad;
        float horizontal = Mathf.Cos(elevationRadians) * distance;
        Vector3 offset = new Vector3(
            Mathf.Sin(azimuthRadians) * horizontal,
            Mathf.Sin(elevationRadians) * distance,
            Mathf.Cos(azimuthRadians) * horizontal);
        dioramaCamera.transform.localPosition = target + offset;
        dioramaCamera.transform.localRotation = Quaternion.LookRotation(target - (target + offset), Vector3.up);
    }

    private void UpdateFlags(float deltaTime)
    {
        for (int i = 0; i < flags.Count; i++)
        {
            Flag flag = flags[i];
            if (flag.transform == null) continue;
            float sway = Mathf.Sin(Time.unscaledTime * 1.7f + flag.phase) * 7f;
            flag.transform.localRotation = flag.baseRotation * Quaternion.Euler(0f, 0f, sway);
        }
        if (sunTransform != null)
            sunTransform.rotation = Quaternion.Euler(26f, -32f, 0f);
    }

    private void CreateCamera()
    {
        GameObject cameraObject = new GameObject("DioramaCamera", typeof(Camera));
        cameraObject.transform.SetParent(transform, false);
        dioramaCamera = cameraObject.GetComponent<Camera>();
        dioramaCamera.cullingMask = 1 << DioramaLayer;
        dioramaCamera.clearFlags = CameraClearFlags.SolidColor;
        dioramaCamera.backgroundColor = look.skyTop;
        dioramaCamera.fieldOfView = 38f;
        dioramaCamera.nearClipPlane = 0.12f;
        dioramaCamera.farClipPlane = 900f;
        dioramaCamera.allowHDR = false;
        dioramaCamera.allowMSAA = true;
        // The story panel covers the left 46% of the screen, so the panorama owns the rest.
        dioramaCamera.rect = new Rect(0.46f, 0f, 0.54f, 1f);
        dioramaCamera.depth = 10f;
        UniversalAdditionalCameraData data = dioramaCamera.GetUniversalAdditionalCameraData();
        if (data != null)
        {
            data.renderPostProcessing = false;
            data.antialiasing = AntialiasingMode.None;
        }

        GameObject sunObject = new GameObject("DioramaSun", typeof(Light));
        sunObject.transform.SetParent(transform, false);
        Light sun = sunObject.GetComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = look.sunColor;
        sun.intensity = 1.45f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.55f;
        sun.cullingMask = 1 << DioramaLayer;
        sunObject.transform.rotation = Quaternion.Euler(26f, -32f, 0f);
        sunTransform = sunObject.transform;

        GameObject fillObject = new GameObject("DioramaFill", typeof(Light));
        fillObject.transform.SetParent(transform, false);
        Light fill = fillObject.GetComponent<Light>();
        fill.type = LightType.Directional;
        fill.color = new Color(0.58f, 0.68f, 0.82f);
        fill.intensity = 0.55f;
        fill.shadows = LightShadows.None;
        fill.cullingMask = 1 << DioramaLayer;
        fillObject.transform.rotation = Quaternion.Euler(16f, 142f, 0f);
    }

    private Shot[] CreateShots()
    {
        return new[]
        {
            new Shot
            {
                title = "Лагерь перед стартом",
                note = "Четыре экипажа, механики и публика у полотняной арки. Потяните панораму мышью, колесо приближает.",
                target = new Vector3(0f, 0.95f, -3.5f),
                azimuth = -25f,
                elevation = 9f,
                distance = 17f
            },
            new Shot
            {
                title = "Russo-Balt C24/55",
                note = "Борт №7: четыре цилиндра, ручной старт и запасной бак на подножке. Экипаж русского завода.",
                target = new Vector3(-2.0f, 1.0f, 1.4f),
                azimuth = -52f,
                elevation = 8f,
                distance = 8.5f
            },
            new Shot
            {
                title = "Соперники",
                note = "Benz, Fiat S76 и Mercedes 37/90 — три школы конструирования на одной линии.",
                target = new Vector3(2.4f, 1.2f, -3.2f),
                azimuth = -16f,
                elevation = 10f,
                distance = 13.5f
            },
            new Shot
            {
                title = "Публика",
                note = "Дамы в длинных платьях, механики в промасленных куртках и телеграфист с аппаратом у трибуны.",
                target = new Vector3(8.2f, 1.9f, -10.5f),
                azimuth = -14f,
                elevation = 10f,
                distance = 12f
            },
            new Shot
            {
                title = "Стартовая арка",
                note = "Полотняный навес, флажки и щит с номером трассы — так выглядела линия старта в 1912 году.",
                target = new Vector3(0f, 2.3f, -16f),
                azimuth = -20f,
                elevation = 10f,
                distance = 19f
            }
        };
    }

    private static Look LookFor(TrackData track)
    {
        string id = track != null ? track.id : string.Empty;
        string scenery = track != null ? track.scenery : "forest";
        if (id == "winter_departure" || id == "moscow_highway")
        {
            return new Look
            {
                groundTexture = "road_snow",
                roadTexture = "road_snow",
                groundTint = new Color(0.96f, 0.98f, 1f),
                roadTint = new Color(0.80f, 0.83f, 0.86f),
                skyTop = new Color(0.18f, 0.33f, 0.52f),
                skyHorizon = new Color(1f, 0.84f, 0.63f),
                hillTint = new Color(0.60f, 0.67f, 0.74f),
                farHillTint = new Color(0.72f, 0.78f, 0.83f),
                sunColor = new Color(1f, 0.94f, 0.85f),
                snow = true
            };
        }
        if (scenery == "coast")
        {
            return new Look
            {
                groundTexture = "gravel",
                roadTexture = "road_dirt",
                groundTint = new Color(0.74f, 0.68f, 0.53f),
                roadTint = new Color(0.55f, 0.49f, 0.38f),
                skyTop = new Color(0.32f, 0.54f, 0.72f),
                skyHorizon = new Color(1f, 0.87f, 0.70f),
                hillTint = new Color(0.50f, 0.55f, 0.47f),
                farHillTint = new Color(0.63f, 0.68f, 0.63f),
                sunColor = new Color(1f, 0.90f, 0.76f),
                coast = true
            };
        }
        if (scenery == "town")
        {
            return new Look
            {
                groundTexture = "cobble",
                roadTexture = "road_cobblestone",
                groundTint = new Color(0.64f, 0.62f, 0.58f),
                roadTint = new Color(0.50f, 0.49f, 0.47f),
                skyTop = new Color(0.35f, 0.46f, 0.62f),
                skyHorizon = new Color(0.98f, 0.85f, 0.71f),
                hillTint = new Color(0.53f, 0.55f, 0.54f),
                farHillTint = new Color(0.67f, 0.69f, 0.68f),
                sunColor = new Color(1f, 0.92f, 0.80f),
                town = true
            };
        }
        return new Look
        {
            groundTexture = "ground_grass",
            roadTexture = "road_dirt",
            groundTint = new Color(0.55f, 0.61f, 0.47f),
            roadTint = new Color(0.47f, 0.42f, 0.34f),
            skyTop = new Color(0.30f, 0.47f, 0.62f),
            skyHorizon = new Color(0.96f, 0.87f, 0.73f),
            hillTint = new Color(0.38f, 0.46f, 0.40f),
            farHillTint = new Color(0.53f, 0.60f, 0.55f),
            sunColor = new Color(1f, 0.92f, 0.79f)
        };
    }

    private void BuildSky()
    {
        Material skyMaterial = RaceMaterialFactory.CreateUnlit("StorySky", Color.white);
        skyMaterial.SetTexture("_BaseMap", MakeGradientTexture(look.skyHorizon, look.skyTop));
        skyMaterial.SetFloat("_Cull", 0f);
        skyMaterial.renderQueue = 2800;
        GameObject sky = TrackMeshBuilder.CreateObject("SkyDome", MakeDomeMesh(260f, 64, -6f, 120f), new[] { skyMaterial }, stage.transform, false, false);
        SetLayer(sky, DioramaLayer);

        // A soft haze band sits just above the horizon so the treeline melts into the sky.
        Material hazeMaterial = RaceMaterialFactory.CreateUnlit("StoryHaze", Color.white);
        MakeTransparentUnlit(hazeMaterial, new Color(look.skyHorizon.r, look.skyHorizon.g, look.skyHorizon.b, 0.22f));
        GameObject haze = TrackMeshBuilder.CreateObject("HorizonHaze", MakeHillMesh(150f, 0.5f, 2.2f, 1.1f, 11), new[] { hazeMaterial }, stage.transform, false, false);
        SetLayer(haze, DioramaLayer);
    }

    private static void MakeTransparentUnlit(Material material, Color color)
    {
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_Cull", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = 3100;
    }

    private void BuildGround()
    {
        List<Texture2D> generated = new List<Texture2D>();
        Material groundMaterial = RaceMaterialFactory.CreateSurface("StoryGround", look.groundTexture, look.groundTint, 6f, 0.04f, generated);
        groundMaterial.SetFloat("_Cull", 0f);
        CreateGroundQuad("Ground", new Vector3(0f, -0.02f, -18f), 440f, 440f, groundMaterial);

        Material roadMaterial = RaceMaterialFactory.CreateSurface("StoryRoad", look.roadTexture, look.roadTint, 3.2f, 0.08f, generated);
        roadMaterial.SetFloat("_Cull", 0f);
        CreateGroundQuad("Road", new Vector3(0f, 0.015f, -10f), 11.5f, 170f, roadMaterial);

        // Sandy/grass verges keep the road from looking pasted onto the field.
        Material vergeMaterial = RaceMaterialFactory.CreateSurface("StoryVerge", look.snow ? "road_snow" : "gravel",
            look.snow ? new Color(0.9f, 0.93f, 0.97f) : new Color(0.62f, 0.59f, 0.48f), 4f, 0.05f, generated);
        vergeMaterial.SetFloat("_Cull", 0f);
        for (int side = -1; side <= 1; side += 2)
            CreateGroundQuad("Verge", new Vector3(side * 7.85f, 0.005f, -10f), 4.2f, 170f, vergeMaterial);
    }

    private void CreateGroundQuad(string name, Vector3 center, float width, float depth, Material material)
    {
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        float halfWidth = width * 0.5f;
        float halfDepth = depth * 0.5f;
        TrackMeshBuilder.AddQuad(vertices, uvs, triangles,
            new Vector3(center.x - halfWidth, 0f, center.z - halfDepth),
            new Vector3(center.x - halfWidth, 0f, center.z + halfDepth),
            new Vector3(center.x + halfWidth, 0f, center.z + halfDepth),
            new Vector3(center.x + halfWidth, 0f, center.z - halfDepth),
            0f, 0f, width, depth);
        Mesh mesh = TrackMeshBuilder.Create(name, vertices, uvs, new[] { triangles }, new[] { material });
        GameObject quad = TrackMeshBuilder.CreateObject(name, mesh, new[] { material }, stage.transform, false, false);
        quad.transform.localPosition = new Vector3(0f, center.y, 0f);
        SetLayer(quad, DioramaLayer);
    }

    private void BuildCamp()
    {
        GameObject arch = SpawnModel("Prop_Start_Arch_1912", new Vector3(0f, 0f, -16f), 180f, 0.78f);
        if (arch != null) AddExhibit(arch, 4, "fixed");

        GameObject stand = SpawnModel("Prop_Race_Grandstand_01", new Vector3(13.4f, 0f, -16.5f), 18f, 0.62f);
        if (stand != null) AddExhibit(stand, 3, "fixed");
        SpawnModel("Prop_Cart_Detailed_01", new Vector3(-11.8f, 0f, 1.8f), 28f, 1f);
        SpawnModel("Prop_Haystack_01", new Vector3(9.8f, 0f, 4.2f), 0f, 1f);
        SpawnModel("Prop_Haystack_01", new Vector3(-12.6f, 0f, -7.5f), 0f, 1.1f);
        SpawnModel("Prop_Milestone_01", new Vector3(6.2f, 0f, 7.5f), 0f, 1f);
        SpawnModel("Prop_Telegraph_Pole_01", new Vector3(13.5f, 0f, 1f), 0f, 1f);
        SpawnModel("Prop_Telegraph_Pole_01", new Vector3(15.5f, 0f, -18f), 0f, 1f);
        SpawnModel("Prop_Telegraph_Pole_01", new Vector3(-15.5f, 0f, -24f), 0f, 1f);
        SpawnModel("Prop_Fence_10m_01", new Vector3(-14.5f, 0f, 12f), 90f, 1f);
        SpawnModel("Prop_Fence_10m_01", new Vector3(-14.5f, 0f, 21f), 90f, 1f);
        SpawnModel("Prop_Fence_10m_01", new Vector3(16.2f, 0f, 13f), 90f, 1f);
        SpawnModel("Prop_Reed_Cluster_01", new Vector3(19.5f, 0f, -8f), 0f, 0.7f);

        if (look.town)
        {
            SpawnModel("Building_Townhouse_Detailed_01", new Vector3(-24f, 0f, -26f), 30f, 0.9f);
            SpawnModel("Building_Townhouse_Detailed_01", new Vector3(25f, 0f, -28f), -35f, 0.8f);
        }
        else
        {
            SpawnModel("Building_Log_Cabin_Detailed_01", new Vector3(-24f, 0f, -28f), 26f, 1f);
        }

        // Tree line behind the camp, framing the sky.
        for (int i = 0; i < 15; i++)
        {
            float x = -38f + i * 5.4f;
            float z = -44f - (i % 3) * 5f;
            if (look.coast || look.town)
                SpawnModel("Prop_Mediterranean_Cypress_01", new Vector3(x, 0f, z), 0f, 0.9f + (i % 3) * 0.1f);
            else if (look.snow)
                SpawnModel("Tree_Conifer_Detailed_01", new Vector3(x, 0f, z), 0f, 0.85f + (i % 4) * 0.08f);
            else
                SpawnModel(i % 3 == 0 ? "Tree_Oak_Detailed_01" : "Tree_Conifer_Detailed_01", new Vector3(x, 0f, z), 0f, 0.85f + (i % 4) * 0.08f);
        }
        SpawnModel("Tree_Oak_Detailed_01", new Vector3(-19f, 0f, -30f), 0f, 1f);
        SpawnModel("Tree_Conifer_Detailed_01", new Vector3(20f, 0f, -32f), 0f, 1.1f);

        BuildCrates(new Vector3(-10.8f, 0f, 3.2f), 18f);
        BuildCrates(new Vector3(-11.5f, 0f, 4.6f), -12f);
        BuildBarrels(new Vector3(-9.9f, 0f, 2.4f));
        SpawnModel("Prop_Reed_Cluster_01", new Vector3(-13.2f, 0f, -4.5f), 0f, 0.8f);
        BuildSteam(new Vector3(-2.2f, 1.35f, 3.7f));
        BuildSteam(new Vector3(2.3f, 1.35f, 0.8f));
    }

    private void BuildCars()
    {
        GameObject flagship = SpawnCar("Vehicles/russo_balt_c24_55", new Vector3(-1.9f, 0f, 1.6f), 8f, "Russo-Balt", 1);
        carFlagship = flagship != null ? flagship.transform : null;
        SpawnCar("Vehicles/benz_1912_racer_concept", new Vector3(2.5f, 0f, -1.4f), -12f, "Benz", 2);
        SpawnCar("Vehicles/fiat_s76_1910", new Vector3(-2.1f, 0f, -5.0f), 17f, "Fiat S76", 2);
        SpawnCar("Vehicles/mercedes_37_90_1912", new Vector3(2.5f, 0f, -7.8f), -5f, "Mercedes", 2);
    }

    private void BuildCrowd()
    {
        SpawnPerson("Mechanic_1912", new Vector3(-4.9f, 0f, 0.4f), 168f, 1f);
        SpawnPerson("Mechanic_1912", new Vector3(4.1f, 0f, 1.4f), 198f, 1f);
        SpawnPerson("Mechanic_1912", new Vector3(-4.7f, 0f, -3.6f), 148f, 0.98f);
        SpawnPerson("Lady_1912", new Vector3(-6.7f, 0f, -2.4f), 96f, 1f);
        SpawnPerson("Lady_1912", new Vector3(-5.6f, 0f, -1.0f), 118f, 0.97f);
        SpawnPerson("Lady_1912", new Vector3(-7.3f, 0f, 2.0f), 70f, 0.99f);

        // Spectators by the grandstand, plus a small group at the rope.
        SpawnPerson("Lady_1912", new Vector3(7.6f, 0f, -8.8f), 214f, 1f);
        SpawnPerson("Driver_1912", new Vector3(8.7f, 0f, -9.6f), 204f, 1f);
        SpawnPerson("Lady_1912", new Vector3(9.9f, 0f, -10.4f), 226f, 0.98f);
        SpawnPerson("Mechanic_1912", new Vector3(10.4f, 0f, -11.6f), 196f, 1f);
        SpawnPerson("Driver_1912", new Vector3(11.2f, 0f, -12.4f), 232f, 1f);
        SpawnPerson("Lady_1912", new Vector3(6.6f, 0f, -11.8f), 238f, 0.96f);
        SpawnPerson("Driver_1912", new Vector3(11.4f, 0f, -10.2f), 208f, 1.02f);
        SpawnPerson("Lady_1912", new Vector3(5.8f, 0f, -6.9f), 226f, 1f);
        SpawnPerson("Driver_1912", new Vector3(5.6f, 0f, -13.8f), 188f, 1f);
        SpawnPerson("Lady_1912", new Vector3(-5.9f, 0f, -14.6f), 158f, 0.98f);
    }

    private void BuildBunting()
    {
        Material cream = FlagMaterial("StoryFlagCream", new Color(0.94f, 0.90f, 0.80f));
        Material red = FlagMaterial("StoryFlagRed", new Color(0.62f, 0.20f, 0.18f));
        Material blue = FlagMaterial("StoryFlagBlue", new Color(0.20f, 0.32f, 0.48f));

        CreateBuntingRow(new Vector3(-10.5f, 5.2f, -19.5f), new Vector3(10.5f, 5.2f, -19.5f), 26, new[] { cream, red, blue });
        CreateBuntingRow(new Vector3(-9.5f, 4.6f, 1.5f), new Vector3(9.5f, 4.6f, 1.5f), 22, new[] { red, cream, blue });
    }

    private void CreateBuntingRow(Vector3 from, Vector3 to, int count, Material[] materials)
    {
        GameObject ropeObject = new GameObject("Bunting");
        ropeObject.transform.SetParent(stage.transform, false);
        LineRenderer rope = ropeObject.AddComponent<LineRenderer>();
        rope.positionCount = count + 1;
        rope.startWidth = 0.08f;
        rope.endWidth = 0.08f;
        rope.useWorldSpace = false;
        rope.sharedMaterial = RaceMaterialFactory.CreateUnlit("StoryRope", new Color(0.28f, 0.24f, 0.18f));
        Vector3[] ropePoints = new Vector3[count + 1];
        for (int i = 0; i <= count; i++)
        {
            float t = i / (float)count;
            Vector3 point = Vector3.Lerp(from, to, t);
            point.y -= Mathf.Sin(t * Mathf.PI) * 0.65f;
            ropePoints[i] = point;
            rope.SetPosition(i, point);
        }

        for (int i = 0; i < count; i++)
        {
            float t = (i + 0.5f) / count;
            Vector3 center = Vector3.Lerp(from, to, t);
            center.y -= Mathf.Sin(t * Mathf.PI) * 0.65f;
            GameObject flagObject = new GameObject("Flag");
            flagObject.transform.SetParent(stage.transform, false);
            flagObject.transform.localPosition = center + Vector3.down * 0.05f;
            flagObject.transform.localRotation = Quaternion.LookRotation((to - from).normalized, Vector3.up);

            MeshFilter filter = flagObject.AddComponent<MeshFilter>();
            MeshRenderer renderer = flagObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = materials[i % materials.Length];
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            filter.sharedMesh = MakeFlagMesh(0.24f, 0.33f);

            flags.Add(new Flag
            {
                transform = flagObject.transform,
                baseRotation = flagObject.transform.localRotation,
                phase = i * 0.9f
            });
            SetLayer(flagObject, DioramaLayer);
        }
    }

    private GameObject SpawnCar(string resourcePath, Vector3 position, float yaw, string label, int exhibitIndex)
    {
        GameObject prefab = Resources.Load<GameObject>(resourcePath);
        if (prefab == null) return null;
        GameObject car = Instantiate(prefab, stage.transform);
        car.name = label;
        car.transform.localPosition = position;
        car.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);

        foreach (Rigidbody body in car.GetComponentsInChildren<Rigidbody>(true))
        {
            body.isKinematic = true;
            body.useGravity = false;
        }
        foreach (MonoBehaviour behaviour in car.GetComponentsInChildren<MonoBehaviour>(true))
        {
            string typeName = behaviour.GetType().Name;
            if (typeName.Contains("VehicleController") || typeName.Contains("AIDriver") ||
                typeName.Contains("EngineAudio") || typeName.Contains("Input") ||
                typeName.Contains("Lights") || typeName.Contains("RaceProgress") ||
                typeName.Contains("Camera"))
                behaviour.enabled = false;
        }
        foreach (AudioSource source in car.GetComponentsInChildren<AudioSource>(true))
        {
            source.mute = true;
            source.enabled = false;
        }

        if (car.GetComponent<Collider>() == null)
        {
            BoxCollider pickBox = car.AddComponent<BoxCollider>();
            pickBox.center = new Vector3(0f, 0.8f, 0f);
            pickBox.size = new Vector3(2f, 1.6f, 4.8f);
        }

        SetLayer(car, DioramaLayer);
        AddExhibit(car, exhibitIndex, "car");
        return car;
    }

    private GameObject SpawnPerson(string resourceName, Vector3 position, float yaw, float scale)
    {
        GameObject prefab = Resources.Load<GameObject>("Characters/" + resourceName);
        if (prefab == null) return null;
        GameObject person = Instantiate(prefab, stage.transform);
        person.name = resourceName;
        person.transform.localPosition = position;
        person.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        person.transform.localScale = Vector3.one * scale;
        SetLayer(person, DioramaLayer);
        return person;
    }

    private GameObject SpawnModel(string assetName, Vector3 position, float yaw, float scale)
    {
        GameObject prefab = Resources.Load<GameObject>("Environment/RegionalKit/" + assetName);
        if (prefab == null) prefab = Resources.Load<GameObject>("Environment/ReleaseKit/" + assetName);
        if (prefab == null)
        {
            Debug.LogWarning("StoryDiorama: missing model " + assetName);
            return null;
        }
        GameObject instance = Instantiate(prefab, stage.transform);
        instance.name = assetName;
        instance.transform.localPosition = position;
        instance.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;
        instance.transform.localScale = prefab.transform.localScale * scale;
        SetLayer(instance, DioramaLayer);
        return instance;
    }

    private void BuildCrates(Vector3 origin, float yaw)
    {
        List<Texture2D> generated = new List<Texture2D>();
        Material wood = RaceMaterialFactory.CreateSurface("StoryCrateWood", "wood_planks", new Color(0.55f, 0.47f, 0.36f), 1.4f, 0.05f, generated);
        for (int i = 0; i < 3; i++)
        {
            GameObject crate = GameObject.CreatePrimitive(PrimitiveType.Cube);
            crate.name = "Crate";
            crate.transform.SetParent(stage.transform, false);
            float size = 0.45f;
            crate.transform.localPosition = origin + new Vector3(i * 0.56f - 0.5f, size * 0.5f + (i == 2 ? size : 0f), (i % 2) * 0.3f);
            crate.transform.rotation = Quaternion.Euler(0f, yaw + i * 7f, 0f);
            crate.transform.localScale = new Vector3(size, size, size);
            crate.GetComponent<Renderer>().sharedMaterial = wood;
            Collider collider = crate.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            SetLayer(crate, DioramaLayer);
        }
    }

    private void BuildBarrels(Vector3 origin)
    {
        List<Texture2D> generated = new List<Texture2D>();
        Material steel = RaceMaterialFactory.CreateLit("StoryBarrel", new Color(0.34f, 0.33f, 0.31f), 0.3f, 0.4f);
        for (int i = 0; i < 2; i++)
        {
            GameObject barrel = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            barrel.name = "Barrel";
            barrel.transform.SetParent(stage.transform, false);
            barrel.transform.localPosition = origin + new Vector3(i * 0.7f, 0.44f, i * 0.25f);
            barrel.transform.localScale = new Vector3(0.55f, 0.44f, 0.55f);
            barrel.GetComponent<Renderer>().sharedMaterial = steel;
            Collider collider = barrel.GetComponent<Collider>();
            if (collider != null) Destroy(collider);
            SetLayer(barrel, DioramaLayer);
        }
    }

    private void BuildSteam(Vector3 position)
    {
        Texture2D atlas = RaceMaterialFactory.AcquireSmokeAtlas();
        if (atlas == null) return;
        GameObject steamObject = new GameObject("Steam");
        steamObject.transform.SetParent(stage.transform, false);
        steamObject.transform.localPosition = position;
        ParticleSystem steam = steamObject.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = steam.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 1.1f);
        main.startColor = new Color(0.95f, 0.97f, 1f, 0.16f);
        main.maxParticles = 40;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        ParticleSystem.EmissionModule emission = steam.emission;
        emission.rateOverTime = 7f;
        ParticleSystem.ShapeModule shape = steam.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 14f;
        shape.radius = 0.16f;
        ParticleSystem.VelocityOverLifetimeModule velocity = steam.velocityOverLifetime;
        velocity.enabled = true;
        velocity.y = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        velocity.x = new ParticleSystem.MinMaxCurve(-0.12f, 0.12f);
        ParticleSystem.ColorOverLifetimeModule color = steam.colorOverLifetime;
        color.enabled = true;
        Gradient gradient = new Gradient();
        gradient.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.8f, 0.2f), new GradientAlphaKey(0f, 1f) });
        color.color = new ParticleSystem.MinMaxGradient(gradient);
        ParticleSystemRenderer steamRenderer = steamObject.GetComponent<ParticleSystemRenderer>();
        steamRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        steamRenderer.sharedMaterial = RaceMaterialFactory.CreateParticle("StorySteam", Color.white, atlas);
        SetLayer(steamObject, DioramaLayer);
        steam.Play();
    }

    private void AddExhibit(GameObject target, int index, string title)
    {
        if (target == null) return;
        StoryExhibit exhibit = target.GetComponent<StoryExhibit>();
        if (exhibit == null) exhibit = target.AddComponent<StoryExhibit>();
        exhibit.index = index;
        exhibit.title = title;
        EnsurePickCollider(target);
    }

    private static void EnsurePickCollider(GameObject target)
    {
        if (target.GetComponent<Collider>() != null) return;
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;
        bool hasBounds = false;
        Bounds worldBounds = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++)
        {
            if (!renderers[i].enabled) continue;
            if (!hasBounds) { worldBounds = renderers[i].bounds; hasBounds = true; }
            else worldBounds.Encapsulate(renderers[i].bounds);
        }
        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 point = new Vector3(
                (corner & 1) == 0 ? worldBounds.min.x : worldBounds.max.x,
                (corner & 2) == 0 ? worldBounds.min.y : worldBounds.max.y,
                (corner & 4) == 0 ? worldBounds.min.z : worldBounds.max.z);
            Vector3 local = target.transform.InverseTransformPoint(point);
            min = Vector3.Min(min, local);
            max = Vector3.Max(max, local);
        }
        BoxCollider pick = target.AddComponent<BoxCollider>();
        pick.center = (min + max) * 0.5f;
        pick.size = max - min;
    }

    private static void SetLayer(GameObject root, int layer)
    {
        root.layer = layer;
        foreach (Transform child in root.transform) SetLayer(child.gameObject, layer);
    }

    private Texture2D MakeGradientTexture(Color bottom, Color top)
    {
        Texture2D texture = new Texture2D(4, 128, TextureFormat.RGBA32, false)
        {
            name = "StorySkyGradient",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        for (int y = 0; y < 128; y++)
        {
            float t = y / 127f;
            Color color = Color.Lerp(bottom, top, Mathf.Pow(t, 0.8f));
            for (int x = 0; x < 4; x++) texture.SetPixel(x, y, color);
        }
        texture.Apply();
        return texture;
    }

    private static Mesh MakeDomeMesh(float radius, int segments, float bottom, float top)
    {
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        for (int i = 0; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            float x = Mathf.Sin(angle) * radius;
            float z = Mathf.Cos(angle) * radius;
            vertices.Add(new Vector3(x, bottom, z));
            uvs.Add(new Vector2(0f, 0f));
            vertices.Add(new Vector3(x, top, z));
            uvs.Add(new Vector2(0f, 1f));
        }
        for (int i = 0; i < segments; i++)
        {
            int index = i * 2;
            triangles.Add(index);
            triangles.Add(index + 2);
            triangles.Add(index + 1);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
            triangles.Add(index + 3);
            // Inward faces, so the camera sits inside the dome; keep both windings.
            triangles.Add(index);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
            triangles.Add(index + 1);
            triangles.Add(index + 3);
            triangles.Add(index + 2);
        }
        Mesh mesh = new Mesh { name = "SkyDome" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private static Mesh MakeHillMesh(float radius, float baseHeight, float amplitude, float frequency, int seed)
    {
        const int segments = 72;
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        System.Random random = new System.Random(seed);
        float phase = (float)random.NextDouble() * 10f;
        for (int i = 0; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            float height = baseHeight + Mathf.Abs(Mathf.Sin(angle * frequency + phase)) * amplitude
                + Mathf.Sin(angle * frequency * 2.7f + phase * 1.7f) * amplitude * 0.22f;
            float x = Mathf.Sin(angle) * radius;
            float z = Mathf.Cos(angle) * radius;
            vertices.Add(new Vector3(x, -3f, z));
            uvs.Add(new Vector2(i / (float)segments, 0f));
            vertices.Add(new Vector3(x, height, z));
            uvs.Add(new Vector2(i / (float)segments, 1f));
        }
        for (int i = 0; i < segments; i++)
        {
            int index = i * 2;
            triangles.Add(index);
            triangles.Add(index + 2);
            triangles.Add(index + 1);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
            triangles.Add(index + 3);
            triangles.Add(index);
            triangles.Add(index + 1);
            triangles.Add(index + 2);
            triangles.Add(index + 1);
            triangles.Add(index + 3);
            triangles.Add(index + 2);
        }
        Mesh mesh = new Mesh { name = "HillRing" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private Material FlagMaterial(string name, Color color)
    {
        Material material = RaceMaterialFactory.CreateUnlit(name, color);
        material.SetFloat("_Cull", 0f);
        return material;
    }

    private static Mesh MakeFlagMesh(float width, float height)
    {
        List<Vector3> vertices = new List<Vector3>
        {
            new Vector3(-width * 0.5f, 0f, 0f),
            new Vector3(width * 0.5f, 0f, 0f),
            new Vector3(-width * 0.5f, -height, 0f),
            new Vector3(width * 0.5f, -height * 0.55f, 0f)
        };
        List<Vector2> uvs = new List<Vector2>
        {
            new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(1f, 0f)
        };
        List<int> triangles = new List<int> { 0, 2, 1, 1, 2, 3 };
        Mesh mesh = new Mesh { name = "Flag" };
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void OnDestroy()
    {
        if (dioramaCamera != null) dioramaCamera.enabled = false;
    }
}

/// <summary>Marks a diorama object the player can click to inspect.</summary>
public sealed class StoryExhibit : MonoBehaviour
{
    public int index;
    public string title;
}

/// <summary>Forwards UI pointer input into the diorama camera.</summary>
public sealed class StoryDioramaPointer : MonoBehaviour, IPointerDownHandler, IDragHandler, IPointerUpHandler, IScrollHandler
{
    public StoryDiorama diorama;

    private Vector2 pressPosition;
    private bool dragged;

    public void OnPointerDown(PointerEventData eventData)
    {
        pressPosition = eventData.position;
        dragged = false;
    }

    public void OnDrag(PointerEventData eventData)
    {
        if (diorama == null) return;
        if ((eventData.position - pressPosition).sqrMagnitude > 12f) dragged = true;
        diorama.Orbit(eventData.delta);
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (diorama == null || dragged) return;
        diorama.Click(eventData.position);
    }

    public void OnScroll(PointerEventData eventData)
    {
        if (diorama != null) diorama.Zoom(eventData.scrollDelta.y);
    }
}
