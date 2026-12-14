using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.Rendering;

public class RaceEnvironmentController : MonoBehaviour
{
    public TrackEnvironmentProfile profile;
    public TrackBuilder trackBuilder;
    public Vector3 center;
    public float worldRadius = 300f;
    public WeatherPreset Weather { get; private set; } = WeatherPreset.Auto;
    public TimeOfDayPreset TimeOfDay { get; private set; } = TimeOfDayPreset.Auto;
    public float Wetness { get; private set; }

    private Light sun;
    private Material skybox;
    private ParticleSystem precipitation;
    private ParticleSystem leftWheelSpray;
    private ParticleSystem rightWheelSpray;
    private float leftWheelSprayRate = float.NaN;
    private float rightWheelSprayRate = float.NaN;
    private Material precipitationMaterial;
    private Material cloudMaterial;
    private Material sprayMaterial;
    private Texture2D generatedParticleTexture;
    private Texture2D sharedWeatherSmokeAtlas;
    private AudioSource precipitationAudio;
    private AudioClip generatedRainAudio;
    private GameObject nightSkyRoot;
    private WeatherPreset requestedWeather = WeatherPreset.Auto;
    private TimeOfDayPreset requestedTimeOfDay = TimeOfDayPreset.Auto;
    private readonly List<Transform> clouds = new List<Transform>();
    private Transform cloudDeck;
    private readonly List<VehicleController1912> vehicles = new List<VehicleController1912>();
    private readonly List<Object> transientAssets = new List<Object>();
    private const float PrecipitationRoadRefreshDistanceSqr = 81f;
    private const float PrecipitationRoadRefreshInterval = 0.5f;
    private const float WeatherApplyInterval = 0.1f;
    private float vehicleRefreshTimer;
    private float settingsRefreshTimer;
    private float cullingRefreshTimer;
    private float precipitationHeightRefreshTimer;
    private float weatherApplyTimer;
    private Vector3 precipitationHeightSamplePosition;
    private float cachedPrecipitationRoadHeight;
    private bool hasPrecipitationRoadHeight;
    private float elapsed;
    private int audioNoiseState = 1912;
    private float audioFilter;

    public void Configure(TrackEnvironmentProfile environment, TrackBuilder builder, Vector3 worldCenter, float radius)
    {
        profile = environment;
        trackBuilder = builder;
        center = worldCenter;
        worldRadius = radius;
        ReadRequestedPreset();
        ResolvePreset();
        ResolveAtmosphere();
        CreateClouds();
        CreatePrecipitation();
        CreateNightSky();
        Wetness = Weather == WeatherPreset.Rain ? 0.65f : Weather == WeatherPreset.Snow ? 0.12f : 0f;
        ApplyAtmosphere();
        weatherApplyTimer = WeatherApplyInterval;
        RefreshVehicles();
    }

    public void Reconfigure(WeatherPreset weather, TimeOfDayPreset timeOfDay)
    {
        requestedWeather = weather;
        requestedTimeOfDay = timeOfDay;
        ResolvePreset();
        ResolveAtmosphere();
        ClearWeatherVisuals();
        CreateClouds();
        CreatePrecipitation();
        CreateNightSky();
        Wetness = Weather == WeatherPreset.Rain ? 0.6f : Weather == WeatherPreset.Snow ? 0.12f : 0f;
        ApplyAtmosphere();
        weatherApplyTimer = WeatherApplyInterval;
        RefreshVehicles();
    }

    private void ReadRequestedPreset()
    {
        if (IsNetworkRace())
        {
            // The host's replicated choice is authoritative. Never seed or poll a client's
            // local save file here: doing so would overwrite the selected network weather.
            if (LobbyManager.Instance != null)
                requestedWeather = (WeatherPreset)LobbyManager.Instance.WeatherPreset.Value;
            requestedTimeOfDay = TimeOfDayPreset.Auto;
            return;
        }
        SettingsData settings = GameManager.Instance != null ? GameManager.Instance.Settings : null;
        requestedWeather = settings != null ? settings.weather : WeatherPreset.Auto;
        requestedTimeOfDay = settings != null ? settings.timeOfDay : TimeOfDayPreset.Auto;
    }

    private static bool IsNetworkRace()
    {
        return NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening;
    }

    private void ResolvePreset()
    {
        string trackId = trackBuilder != null && trackBuilder.track != null ? trackBuilder.track.id : profile != null ? profile.id : "winter_departure";
        Weather = requestedWeather;
        TimeOfDay = requestedTimeOfDay;
        if (Weather == WeatherPreset.Auto)
        {
            Weather = trackId switch
            {
                "winter_departure" or "moscow_highway" => WeatherPreset.Snow,
                "finland_coast" or "alps_pass" => WeatherPreset.Fog,
                "tver_forest" => WeatherPreset.Rain,
                "riga_speedway" or "livonian_ring" => WeatherPreset.Cloudy,
                _ => WeatherPreset.Clear
            };
        }
        if (TimeOfDay == TimeOfDayPreset.Auto)
        {
            TimeOfDay = trackId switch
            {
                "moscow_highway" => TimeOfDayPreset.Dawn,
                "monaco_finish" => TimeOfDayPreset.Sunset,
                "finland_coast" => TimeOfDayPreset.Dawn,
                "crimean_coast" => TimeOfDayPreset.Sunset,
                _ => TimeOfDayPreset.Day
            };
        }
    }

    private void ResolveAtmosphere()
    {
        foreach (Light light in FindObjectsByType<Light>(FindObjectsInactive.Include))
        {
            if (light.type != LightType.Directional) continue;
            if (sun == null || light.name == "Directional Light") sun = light;
        }
        skybox = RenderSettings.skybox;
    }

    private void CreateClouds()
    {
        GameObject[] prefabs =
        {
            Resources.Load<GameObject>("Environment/ReleaseKit/Cloud_Cumulus_01"),
            Resources.Load<GameObject>("Environment/ReleaseKit/Cloud_Cumulus_02"),
            Resources.Load<GameObject>("Environment/ReleaseKit/Cloud_Cumulus_03")
        };
        if (prefabs[0] == null) return;
        bool rain = Weather == WeatherPreset.Rain;
        bool snow = Weather == WeatherPreset.Snow;
        Color cloudBaseColor = rain ? new Color(0.30f, 0.34f, 0.40f, 0.95f)
            : snow ? new Color(0.74f, 0.78f, 0.84f, 0.9f)
            : new Color(0.93f, 0.95f, 0.98f, 0.78f);
        cloudMaterial = RaceMaterialFactory.CreateLit("RaceCloudSoft", cloudBaseColor, 1f);
        RaceMaterialFactory.MakeTransparent(cloudMaterial, cloudBaseColor);
        transientAssets.Add(cloudMaterial);
        // Transparent cloud meshes are pure overdraw, and low rain cumulus read as giant blobs
        // hanging over the road. The overcast dome carries a shower on its own, so no cumulative
        // clouds are placed in rain or snow at all.
        int count = Weather == WeatherPreset.Clear ? 4 : Weather == WeatherPreset.Fog ? 5 : Weather == WeatherPreset.Cloudy ? 7 : 0;
        for (int i = 0; i < count; i++)
        {
            GameObject prefab = prefabs[i % prefabs.Length];
            if (prefab == null) continue;
            float angle = i * Mathf.PI * 2f / count + 0.37f;
            // Rain clouds sit low and close so the shower clearly comes out of them. Fair-weather
            // cumulus stay high and far, where they read as sky rather than as scenery.
            float radius = worldRadius * (rain ? Mathf.Lerp(0.18f, 0.72f, (i % 5) / 4f) : Mathf.Lerp(0.55f, 0.95f, (i % 5) / 4f));
            float cloudHeight = rain ? Mathf.Lerp(26f, 46f, (i % 4) / 3f)
                : snow ? Mathf.Lerp(52f, 84f, (i % 4) / 3f)
                : Mathf.Lerp(92f, 142f, (i % 4) / 3f);
            Vector3 position = center + new Vector3(Mathf.Cos(angle) * radius, cloudHeight, Mathf.Sin(angle) * radius);
            GameObject cloud = TrackSceneryBuilder.InstantiateAsset(prefab, position, Quaternion.Euler(0f, i * 47f, 0f), transform);
            // The meshes need a real world size. Measure the authored cloud once and scale it to
            // the target width instead of copying an import scale that left every cloud 12 m wide.
            float nativeWidth = Mathf.Max(0.01f, prefab.transform.localScale.x);
            Bounds nativeBounds = new Bounds(Vector3.zero, Vector3.zero);
            bool boundsReady = false;
            foreach (MeshRenderer sourceRenderer in prefab.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (sourceRenderer == null) continue;
                if (!boundsReady)
                {
                    nativeBounds = sourceRenderer.bounds;
                    boundsReady = true;
                }
                else nativeBounds.Encapsulate(sourceRenderer.bounds);
            }
            float nativeWorldWidth = boundsReady ? Mathf.Max(0.01f, nativeBounds.size.x) : 1f;
            nativeWidth = nativeWorldWidth / Mathf.Max(0.01f, Mathf.Abs(prefab.transform.localScale.x));
            float desiredWidth = rain ? Mathf.Lerp(130f, 200f, (i % 3) / 2f)
                : snow ? Mathf.Lerp(100f, 160f, (i % 3) / 2f)
                : Mathf.Lerp(80f, 140f, (i % 3) / 2f);
            cloud.transform.localScale = Vector3.one * (desiredWidth / nativeWidth);
            cloud.name = "Cloud_" + i.ToString("00");
            // The imported LOD groups keep the FBX-scale bounds and cull the rescaled cloud, and
            // their LOD1/LOD2 meshes used to render on top of LOD0, tripling transparent overdraw.
            foreach (LODGroup lod in cloud.GetComponentsInChildren<LODGroup>(true)) lod.enabled = false;
            foreach (Transform child in cloud.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.isStatic = false;
                if (child != cloud.transform && (child.name.IndexOf("_LOD1") >= 0 || child.name.IndexOf("_LOD2") >= 0))
                    child.gameObject.SetActive(false);
            }
            foreach (MeshRenderer renderer in cloud.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.sharedMaterial = cloudMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            clouds.Add(cloud.transform);
        }
        // The overcast dome was visible as a bright blue cap on the horizon and read as a mountain.
        // A dark sky colour plus the precipitation itself carries the shower instead.
        UpdateCloudAppearance();
    }

    // A soft, dark dome closes the sky above a rain or snow shower. A flat ceiling was invisible
    // from the low chase camera, so the shower still fell out of a clear blue sky.
    private void CreateOvercastDeck(bool rain)
    {
        // Opaque on purpose: a transparent dome disappeared against the skybox at the low
        // chase-camera angles. The bottom edge sits behind the horizon ridges.
        Material deckMaterial = RaceMaterialFactory.CreateUnlit("RaceOvercastDome", Color.white);
        deckMaterial.SetTexture("_BaseMap", CreateOvercastTexture(rain));
        deckMaterial.SetFloat("_Cull", 0f);
        transientAssets.Add(deckMaterial);
        const int segments = 36;
        const int rings = 6;
        float radius = 1720f;
        float height = 860f;
        List<Vector3> vertices = new List<Vector3>((segments + 1) * (rings + 1));
        List<Vector2> uvs = new List<Vector2>((segments + 1) * (rings + 1));
        List<int> triangles = new List<int>(segments * rings * 6);
        for (int r = 0; r <= rings; r++)
        {
            float phi = r / (float)rings * Mathf.PI * 0.5f;
            float ringRadius = Mathf.Sin(phi) * radius;
            float y = Mathf.Cos(phi) * height;
            for (int s = 0; s <= segments; s++)
            {
                float angle = s / (float)segments * Mathf.PI * 2f;
                vertices.Add(new Vector3(center.x + Mathf.Cos(angle) * ringRadius, y, center.z + Mathf.Sin(angle) * ringRadius));
                float u = 0.5f + Mathf.Cos(angle) * 0.5f * Mathf.Sin(phi);
                float v = 0.5f + Mathf.Sin(angle) * 0.5f * Mathf.Sin(phi);
                uvs.Add(new Vector2(u, v));
            }
        }
        for (int r = 0; r < rings; r++)
        {
            for (int s = 0; s < segments; s++)
            {
                int a = r * (segments + 1) + s;
                int b = a + 1;
                int c = a + segments + 1;
                int d = c + 1;
                // Faces point inward: the camera sits inside the dome.
                triangles.AddRange(new[] { a, b, c, b, d, c });
            }
        }
        Mesh mesh = TrackMeshBuilder.Create("OvercastDome", vertices, uvs, new[] { triangles }, new[] { deckMaterial });
        GameObject deck = TrackMeshBuilder.CreateObject("OvercastDome", mesh, new[] { deckMaterial }, transform, false, false);
        deck.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        deck.GetComponent<MeshRenderer>().receiveShadows = false;
        cloudDeck = deck.transform;
    }

    private static Texture2D CreateOvercastTexture(bool rain)
    {
        const int size = 256;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "OvercastDome",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
        Color dark = rain ? new Color(0.20f, 0.23f, 0.28f) : new Color(0.62f, 0.66f, 0.72f);
        Color light = rain ? new Color(0.42f, 0.45f, 0.50f) : new Color(0.82f, 0.85f, 0.90f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f;
                float dy = (y + 0.5f) / size * 2f - 1f;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                float angle = Mathf.Atan2(dy, dx);
                // Seamless mottling: only angular and radial waves, no tiled noise.
                float n = 0.5f
                    + 0.22f * Mathf.Sin(angle * 7f + distance * 9f)
                    + 0.14f * Mathf.Sin(angle * 13f - distance * 17f)
                    + 0.09f * Mathf.Sin(angle * 23f + distance * 5f);
                n = Mathf.Clamp01(n);
                Color color = Color.Lerp(dark, light, n);
                // Stay opaque almost to the horizon; only the last few degrees fade out.
                texture.SetPixel(x, y, new Color(color.r, color.g, color.b, 1f));
            }
        }
        texture.Apply(true, true);
        return texture;
    }

    private void CreatePrecipitation()
    {
        if (Weather != WeatherPreset.Rain && Weather != WeatherPreset.Snow) return;
        bool rain = Weather == WeatherPreset.Rain;
        Texture2D texture;
        if (rain)
        {
            generatedParticleTexture = CreateRainTexture();
            texture = generatedParticleTexture;
            transientAssets.Add(generatedParticleTexture);
        }
        else
        {
            texture = EnsureSharedWeatherSmokeAtlas();
        }
        precipitationMaterial = RaceMaterialFactory.CreateParticle("RacePrecipitation", Color.white, texture);
        transientAssets.Add(precipitationMaterial);
        GameObject systemObject = new GameObject("Precipitation");
        systemObject.transform.SetParent(transform, false);
        precipitation = systemObject.AddComponent<ParticleSystem>();
        precipitation.Stop();
        ParticleSystem.MainModule main = precipitation.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = rain ? 800 : 380;
        main.startLifetime = rain ? new ParticleSystem.MinMaxCurve(2.8f, 4.2f) : new ParticleSystem.MinMaxCurve(6f, 9f);
        main.startSpeed = rain ? new ParticleSystem.MinMaxCurve(11f, 17f) : new ParticleSystem.MinMaxCurve(0.7f, 1.5f);
        main.startSize = rain ? new ParticleSystem.MinMaxCurve(0.035f, 0.055f) : new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
        main.startColor = rain ? new Color(0.78f, 0.86f, 0.92f, 0.78f) : new Color(0.96f, 0.98f, 1f, 0.76f);
        main.gravityModifier = 1f;
        main.startSize3D = true;
        main.startSizeX = rain ? new ParticleSystem.MinMaxCurve(0.018f, 0.028f) : new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
        main.startSizeY = rain ? new ParticleSystem.MinMaxCurve(0.55f, 0.8f) : new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
        main.startSizeZ = rain ? new ParticleSystem.MinMaxCurve(0.018f, 0.028f) : new ParticleSystem.MinMaxCurve(0.035f, 0.075f);
        ParticleSystem.ShapeModule shape = precipitation.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.rotation = new Vector3(180f, 0f, 0f);
        shape.position = Vector3.zero;
        shape.scale = new Vector3(42f, 1.6f, 42f);
        ParticleSystem.EmissionModule emission = precipitation.emission;
        emission.rateOverTime = rain ? 260f : 85f;
        ParticleSystem.NoiseModule noise = precipitation.noise;
        noise.enabled = true;
        noise.strength = rain ? 0.06f : 0.28f;
        noise.frequency = rain ? 0.8f : 0.28f;
        // World-space particle collision on every raindrop was the single most expensive system
        // on the rainy track. Drops now die by lifetime only, which looks the same and costs far less.
        ParticleSystem.CollisionModule collision = precipitation.collision;
        collision.enabled = false;
        if (!rain) RaceMaterialFactory.ConfigureSmokeAtlas(precipitation);
        ParticleSystemRenderer renderer = precipitation.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = precipitationMaterial;
        renderer.renderMode = rain ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        renderer.alignment = ParticleSystemRenderSpace.View;
        renderer.velocityScale = 0.1f;
        renderer.lengthScale = 1.35f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = 0.6f;
        if (rain)
        {
            CreateRainAudio(systemObject);
            CreateWheelSpray();
        }
        UpdatePrecipitationPosition();
        precipitation.Play();
    }

    private void CreateRainAudio(GameObject parent)
    {
        const int sampleRate = 22050;
        generatedRainAudio = Resources.Load<AudioClip>("Audio/rain_soft_loop");
        if (generatedRainAudio == null)
        {
            generatedRainAudio = AudioClip.Create("RaceRainAmbience", sampleRate * 4, 1, sampleRate, false, ReadRainAudio);
            transientAssets.Add(generatedRainAudio);
        }
        precipitationAudio = parent.AddComponent<AudioSource>();
        precipitationAudio.clip = generatedRainAudio;
        precipitationAudio.loop = true;
        precipitationAudio.spatialBlend = 0f;
        precipitationAudio.dopplerLevel = 0f;
        precipitationAudio.volume = 0f;
        precipitationAudio.Play();
    }

    private void CreateWheelSpray()
    {
        Texture2D texture = EnsureSharedWeatherSmokeAtlas();
        sprayMaterial = RaceMaterialFactory.CreateParticle("RaceWheelSpray", new Color(0.62f, 0.7f, 0.74f, 0.3f), texture);
        transientAssets.Add(sprayMaterial);
        leftWheelSpray = CreateWheelSprayEmitter("WheelSpray_Left", -1f);
        rightWheelSpray = CreateWheelSprayEmitter("WheelSpray_Right", 1f);
    }

    private Texture2D EnsureSharedWeatherSmokeAtlas()
    {
        if (sharedWeatherSmokeAtlas == null)
            sharedWeatherSmokeAtlas = RaceMaterialFactory.AcquireSmokeAtlas();
        return sharedWeatherSmokeAtlas;
    }

    private ParticleSystem CreateWheelSprayEmitter(string name, float side)
    {
        GameObject systemObject = new GameObject(name);
        systemObject.transform.SetParent(transform, false);
        ParticleSystem system = systemObject.AddComponent<ParticleSystem>();
        system.Stop();
        ParticleSystem.MainModule main = system.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 14;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.22f, 0.48f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 3f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.065f);
        main.startColor = new Color(0.62f, 0.7f, 0.74f, 0.18f);
        main.gravityModifier = 1.2f;
        ParticleSystem.ShapeModule shape = system.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        shape.radius = 0.06f;
        shape.angle = 20f;
        shape.length = 0.04f;
        ParticleSystem.VelocityOverLifetimeModule velocity = system.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.Local;
        velocity.x = side < 0f ? new ParticleSystem.MinMaxCurve(-1.2f, -0.6f) : new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
        velocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
        velocity.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.CollisionModule collision = system.collision;
        collision.enabled = false;
        RaceMaterialFactory.ConfigureSmokeAtlas(system);
        ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = sprayMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.maxParticleSize = 0.12f;
        system.Play();
        return system;
    }

    private void CreateNightSky()
    {
        if (TimeOfDay != TimeOfDayPreset.Night) return;
        nightSkyRoot = new GameObject("NightSky");
        nightSkyRoot.transform.SetParent(transform, false);
        nightSkyRoot.transform.position = new Vector3(center.x, 0f, center.z);
        Material starMaterial = RaceMaterialFactory.CreateUnlit("RaceStars", new Color(0.78f, 0.86f, 1f));
        starMaterial.SetFloat("_Cull", 0f);
        transientAssets.Add(starMaterial);
        List<Vector3> vertices = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> triangles = new List<int>();
        System.Random random = new System.Random(241912);
        for (int i = 0; i < 150; i++)
        {
            float azimuth = (float)random.NextDouble() * Mathf.PI * 2f;
            float elevation = 0.18f + (float)random.NextDouble() * 0.78f;
            Vector3 direction = new Vector3(Mathf.Cos(azimuth) * Mathf.Cos(elevation), Mathf.Sin(elevation), Mathf.Sin(azimuth) * Mathf.Cos(elevation));
            Vector3 right = Vector3.Cross(direction, Vector3.up).normalized;
            if (right.sqrMagnitude < 0.001f) right = Vector3.right;
            Vector3 up = Vector3.Cross(right, direction).normalized;
            Quaternion rotation = Quaternion.LookRotation(-direction, up);
            float size = TrackMeshBuilder.RandomRange(random, 0.65f, 1.5f);
            Vector3 starRight = rotation * Vector3.right * size;
            Vector3 starUp = rotation * Vector3.up * size;
            Vector3 star = direction * 360f;
            TrackMeshBuilder.AddQuad(vertices, uvs, triangles, star - starRight - starUp, star + starRight - starUp,
                star + starRight + starUp, star - starRight + starUp);
        }
        Mesh stars = TrackMeshBuilder.Create("RaceStars", vertices, uvs, new[] { triangles }, new[] { starMaterial });
        transientAssets.Add(stars);
        TrackMeshBuilder.CreateObject("Stars", stars, new[] { starMaterial }, nightSkyRoot.transform, false, false);

        Material moonMaterial = RaceMaterialFactory.CreateUnlit("RaceMoon", new Color(0.82f, 0.87f, 0.96f));
        transientAssets.Add(moonMaterial);
        GameObject moon = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        moon.name = "Moon";
        moon.transform.SetParent(nightSkyRoot.transform, false);
        moon.transform.localPosition = new Vector3(-0.45f, 0.62f, -0.64f).normalized * 330f;
        moon.transform.localScale = Vector3.one * 18f;
        moon.GetComponent<MeshRenderer>().sharedMaterial = moonMaterial;
        moon.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        Destroy(moon.GetComponent<Collider>());

        Material haloMaterial = RaceMaterialFactory.CreateLit("RaceMoonHalo", new Color(0.52f, 0.64f, 0.84f, 0.07f), 0f);
        RaceMaterialFactory.MakeTransparent(haloMaterial, new Color(0.52f, 0.64f, 0.84f, 0.07f));
        transientAssets.Add(haloMaterial);
        GameObject halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        halo.name = "MoonHalo";
        halo.transform.SetParent(nightSkyRoot.transform, false);
        halo.transform.localPosition = moon.transform.localPosition;
        halo.transform.localScale = Vector3.one * 25f;
        halo.GetComponent<MeshRenderer>().sharedMaterial = haloMaterial;
        halo.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.Off;
        Destroy(halo.GetComponent<Collider>());
        foreach (Transform child in nightSkyRoot.GetComponentsInChildren<Transform>(true)) child.gameObject.isStatic = false;
    }

    private void ApplyAtmosphere()
    {
        Color fog = profile.fogColor;
        Color sky = profile.skyTint;
        Color ground = profile.skyGroundColor;
        Color sunColor = profile.sunColor;
        float sunIntensity = profile.sunIntensity;
        float exposure = profile.exposure;
        Vector3 sunRotation = new Vector3(48f, -32f, 0f);
        switch (TimeOfDay)
        {
            case TimeOfDayPreset.Dawn:
                fog = Color.Lerp(fog, new Color(0.6f, 0.56f, 0.59f), 0.5f);
                sky = Color.Lerp(sky, new Color(0.46f, 0.5f, 0.61f), 0.44f);
                sunColor = new Color(1f, 0.72f, 0.5f);
                sunIntensity *= 0.7f;
                sunRotation = new Vector3(24f, -72f, 0f);
                exposure += 0.04f;
                break;
            case TimeOfDayPreset.Sunset:
                fog = Color.Lerp(fog, new Color(0.74f, 0.42f, 0.27f), 0.52f);
                sky = Color.Lerp(sky, new Color(0.34f, 0.3f, 0.43f), 0.44f);
                sunColor = new Color(1f, 0.46f, 0.2f);
                sunIntensity *= 0.76f;
                sunRotation = new Vector3(18f, 68f, 0f);
                exposure += 0.08f;
                break;
            case TimeOfDayPreset.Night:
                fog = Color.Lerp(fog, new Color(0.14f, 0.18f, 0.24f), 0.88f);
                sky = Color.Lerp(sky, new Color(0.025f, 0.04f, 0.08f), 0.92f);
                ground = Color.Lerp(ground, new Color(0.02f, 0.03f, 0.05f), 0.9f);
                sunColor = new Color(0.42f, 0.58f, 0.82f);
                sunIntensity = 0.16f;
                exposure -= 0.08f;
                sunRotation = new Vector3(58f, 142f, 0f);
                break;
        }
        // Overcast weather must also dim the sun and cool the sky, otherwise the rain falls out of
        // a bright blue sky and the whole scene reads as a bug.
        switch (Weather)
        {
            case WeatherPreset.Rain:
                // Overcast, not night: keep enough light so the road and the forest stay readable.
                sunIntensity *= 0.78f;
                sky = Color.Lerp(sky, new Color(0.48f, 0.52f, 0.58f), 0.45f);
                fog = Color.Lerp(fog, new Color(0.44f, 0.47f, 0.5f), 0.35f);
                break;
            case WeatherPreset.Snow:
                sunIntensity *= 0.62f;
                sky = Color.Lerp(sky, new Color(0.62f, 0.66f, 0.72f), 0.42f);
                break;
            case WeatherPreset.Cloudy:
                sunIntensity *= 0.78f;
                break;
            case WeatherPreset.Fog:
                sunIntensity *= 0.68f;
                break;
        }
        float fogFactor = Weather switch
        {
            WeatherPreset.Fog => 1.6f,
            WeatherPreset.Rain => 1.4f,
            WeatherPreset.Snow => 1.5f,
            WeatherPreset.Cloudy => 0.85f,
            _ => 0f
        };
        RenderSettings.fog = fogFactor > 0.01f;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogDensity = Mathf.Clamp(profile.fogDensity * fogFactor, 0.0015f, 0.0115f);
        RenderSettings.fogColor = fog;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientSkyColor = Color.Lerp(sky, Color.white, 0.12f) * (TimeOfDay == TimeOfDayPreset.Night ? 0.55f : 1f);
        RenderSettings.ambientEquatorColor = fog * 0.9f;
        RenderSettings.ambientGroundColor = ground * 0.85f;
        if (skybox != null)
        {
            if (RenderSettings.fog) sky = Color.Lerp(sky, fog, 0.18f);
            skybox.SetColor("_SkyTint", sky);
            skybox.SetColor("_GroundColor", ground);
            skybox.SetFloat("_AtmosphereThickness", profile.atmosphereThickness);
            // Time of day shifts the sky exposure relative to the track's own sky exposure;
            // using the post-exposure value here blacked out the daytime sky.
            skybox.SetFloat("_Exposure", profile.skyExposure + (exposure - profile.exposure));
            skybox.SetVector("_SunDirection", Quaternion.Euler(sunRotation) * Vector3.forward);
        }
        if (sun != null)
        {
            sun.color = sunColor;
            sun.intensity = sunIntensity;
            sun.transform.rotation = Quaternion.Euler(sunRotation);
        }
        UpdateCloudAppearance();
        if (nightSkyRoot != null) nightSkyRoot.SetActive(TimeOfDay == TimeOfDayPreset.Night);
        trackBuilder?.ApplyWeather(Weather, Wetness);
    }

    private void UpdateCloudAppearance()
    {
        if (cloudMaterial == null) return;
        float alpha = Weather switch
        {
            WeatherPreset.Clear => 0.68f,
            WeatherPreset.Fog => 0.25f,
            WeatherPreset.Rain => 0.78f,
            WeatherPreset.Snow => 0.66f,
            WeatherPreset.Cloudy => 0.8f,
            _ => 0.72f
        };
        if (TimeOfDay == TimeOfDayPreset.Night) alpha *= 0.42f;
        Color color = Weather == WeatherPreset.Rain
            ? new Color(0.45f, 0.5f, 0.56f, alpha)
            : TimeOfDay == TimeOfDayPreset.Night ? new Color(0.3f, 0.36f, 0.48f, alpha)
            : TimeOfDay == TimeOfDayPreset.Sunset ? new Color(0.95f, 0.72f, 0.58f, alpha)
            : new Color(0.93f, 0.95f, 0.98f, alpha);
        cloudMaterial.SetColor("_BaseColor", color);
    }

    private void RefreshVehicles()
    {
        if (RaceManager.Instance != null) RaceManager.Instance.CollectVehicles(vehicles);
        else vehicles.Clear();
        float grip = trackBuilder != null && trackBuilder.track != null ? trackBuilder.track.surfaceGrip : 1f;
        if (Weather == WeatherPreset.Rain) grip *= 0.82f;
        if (Weather == WeatherPreset.Snow) grip *= 0.86f;
        grip = Mathf.Clamp(grip, 0.15f, 1.5f);
        bool isNight = TimeOfDay == TimeOfDayPreset.Night;
        foreach (VehicleController1912 vehicle in vehicles)
        {
            if (vehicle == null) continue;
            if (!Mathf.Approximately(vehicle.surfaceGrip, grip)) vehicle.SetSurfaceGrip(grip);
            VehicleEffects1912 effects = vehicle.GetComponent<VehicleEffects1912>();
            if (effects == null) continue;
            effects.automaticHeadlamps = isNight;
            if (!Mathf.Approximately(effects.headlampIntensity, 2.4f)) effects.headlampIntensity = 2.4f;
            effects.headlampRange = 28f;
            effects.headlampEmissionColor = new Color(1.8f, 0.65f, 0.12f);
        }
    }

    private void Update()
    {
        elapsed += Time.deltaTime;
        settingsRefreshTimer -= Time.deltaTime;
        if (settingsRefreshTimer <= 0f)
        {
            settingsRefreshTimer = 0.25f;
            if (IsNetworkRace())
            {
                if (LobbyManager.Instance != null)
                {
                    WeatherPreset networkWeather = (WeatherPreset)LobbyManager.Instance.WeatherPreset.Value;
                    if (networkWeather != requestedWeather)
                        Reconfigure(networkWeather, TimeOfDayPreset.Auto);
                }
            }
            else
            {
                SettingsData settings = GameManager.Instance != null ? GameManager.Instance.Settings : null;
                if (settings != null && (settings.weather != requestedWeather || settings.timeOfDay != requestedTimeOfDay))
                    Reconfigure(settings.weather, settings.timeOfDay);
            }
        }

        float targetWetness = Weather == WeatherPreset.Rain ? 1f : Weather == WeatherPreset.Snow ? 0.18f : 0f;
        weatherApplyTimer -= Time.deltaTime;
        if (weatherApplyTimer <= 0f)
        {
            weatherApplyTimer = WeatherApplyInterval;
            float previousWetness = Wetness;
            Wetness = Mathf.MoveTowards(Wetness, targetWetness, WeatherApplyInterval * 0.22f);
            if (Mathf.Abs(previousWetness - Wetness) > 0.0001f) trackBuilder?.ApplyWeather(Weather, Wetness);
        }

        float windSpeed = Weather == WeatherPreset.Rain ? 7.5f : Weather == WeatherPreset.Snow ? 3.2f : Weather == WeatherPreset.Fog ? 4.5f : 5.5f;
        for (int i = 0; i < clouds.Count; i++)
        {
            Transform cloud = clouds[i];
            if (cloud == null) continue;
            Vector3 position = cloud.position;
            position.x += Time.deltaTime * windSpeed * (1f + i * 0.025f);
            position.z += Time.deltaTime * windSpeed * 0.18f;
            position.y += Mathf.Sin(elapsed * 0.08f + i * 1.7f) * Time.deltaTime * 0.12f;
            if (position.x > center.x + worldRadius) position.x = center.x - worldRadius;
            if (position.z > center.z + worldRadius) position.z = center.z - worldRadius;
            cloud.position = position;
            cloud.Rotate(0f, Time.deltaTime * (0.35f + i * 0.018f), 0f, Space.World);
        }

        VehicleController1912 player = RaceManager.Instance != null ? RaceManager.Instance.Player : null;
        Vector3 focus = player != null ? player.transform.position : trackBuilder != null ? trackBuilder.StartPoint : center;
        if (precipitation != null)
        {
            UpdatePrecipitationPosition(focus);
            if (precipitationAudio != null)
            {
                precipitationAudio.volume = Mathf.Lerp(precipitationAudio.volume, Wetness * 0.18f, Time.deltaTime * 2f);
                precipitationAudio.pitch = 0.96f + Mathf.Sin(elapsed * 0.17f) * 0.025f;
            }
        }
        if (leftWheelSpray != null || rightWheelSpray != null)
            UpdateWheelSpray(player, focus);
        if (nightSkyRoot != null) nightSkyRoot.transform.position = new Vector3(focus.x, 0f, focus.z);

        cullingRefreshTimer -= Time.deltaTime;
        if (cullingRefreshTimer <= 0f)
        {
            cullingRefreshTimer = 0.45f;
            float cullDistance = profile != null && profile.sceneryCullDistance > 0f ? profile.sceneryCullDistance : 240f;
            TrackSceneryBuilder.UpdateTreeCulling(focus, cullDistance);
        }
        vehicleRefreshTimer -= Time.deltaTime;
        if (vehicleRefreshTimer <= 0f)
        {
            vehicleRefreshTimer = 1f;
            RefreshVehicles();
        }
    }

    private void UpdatePrecipitationPosition()
    {
        VehicleController1912 player = RaceManager.Instance != null ? RaceManager.Instance.Player : null;
        Vector3 focus = player != null ? player.transform.position : trackBuilder != null ? trackBuilder.StartPoint : center;
        UpdatePrecipitationPosition(focus, true);
    }

    private void UpdatePrecipitationPosition(Vector3 focus, bool force = false)
    {
        precipitationHeightRefreshTimer -= Time.deltaTime;
        float horizontalMovementSqr = hasPrecipitationRoadHeight
            ? (focus.x - precipitationHeightSamplePosition.x) * (focus.x - precipitationHeightSamplePosition.x)
                + (focus.z - precipitationHeightSamplePosition.z) * (focus.z - precipitationHeightSamplePosition.z)
            : float.PositiveInfinity;
        if (force || !hasPrecipitationRoadHeight || precipitationHeightRefreshTimer <= 0f || horizontalMovementSqr >= PrecipitationRoadRefreshDistanceSqr)
        {
            cachedPrecipitationRoadHeight = trackBuilder != null ? trackBuilder.RoadHeightAt(focus) : focus.y;
            precipitationHeightSamplePosition = new Vector3(focus.x, 0f, focus.z);
            precipitationHeightRefreshTimer = PrecipitationRoadRefreshInterval;
            hasPrecipitationRoadHeight = true;
        }
        precipitation.transform.SetPositionAndRotation(new Vector3(focus.x, cachedPrecipitationRoadHeight + 21f, focus.z), Quaternion.identity);
    }

    private void UpdateWheelSpray(VehicleController1912 player, Vector3 focus)
    {
        bool leftGrounded = false;
        bool rightGrounded = false;
        Vector3 leftPosition = Vector3.zero;
        Vector3 rightPosition = Vector3.zero;
        Quaternion leftRotation = Quaternion.identity;
        Quaternion rightRotation = Quaternion.identity;
        float totalRate = 0f;
        if (player != null)
        {
            float speed = Mathf.Abs(player.SpeedKmh);
            totalRate = Weather == WeatherPreset.Rain && speed > 8f ? Mathf.Clamp(10f + speed * 0.5f, 0f, 32f) : 0f;
            Camera camera = Camera.main;
            if (camera != null)
            {
                float cameraDistance = Vector3.Distance(camera.transform.position, player.transform.position);
                float fade = Mathf.SmoothStep(1.4f, 4.8f, cameraDistance);
                totalRate *= fade;
            }
            float roadHeight = hasPrecipitationRoadHeight ? cachedPrecipitationRoadHeight : focus.y;
            leftGrounded = TryGetWheelSprayPose(player, player.rearLeft, -1f, roadHeight, out leftPosition, out leftRotation);
            rightGrounded = TryGetWheelSprayPose(player, player.rearRight, 1f, roadHeight, out rightPosition, out rightRotation);
        }
        int groundedCount = (leftGrounded ? 1 : 0) + (rightGrounded ? 1 : 0);
        float ratePerWheel = groundedCount > 0 ? totalRate / groundedCount : 0f;
        SetWheelSpray(leftWheelSpray, ref leftWheelSprayRate, leftGrounded, ratePerWheel, leftPosition, leftRotation);
        SetWheelSpray(rightWheelSpray, ref rightWheelSprayRate, rightGrounded, ratePerWheel, rightPosition, rightRotation);
    }

    private static bool TryGetWheelSprayPose(VehicleController1912 player, WheelCollider wheel, float side, float roadHeight, out Vector3 position, out Quaternion rotation)
    {
        Vector3 forward = player.transform.forward;
        rotation = forward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(forward, Vector3.up) : player.transform.rotation;
        if (wheel != null)
        {
            if (wheel.isGrounded && wheel.GetGroundHit(out WheelHit hit))
            {
                position = hit.point - forward * 0.04f + Vector3.up * 0.09f;
                return true;
            }
            position = wheel.transform.position - Vector3.up * Mathf.Max(0.05f, wheel.radius) - forward * 0.04f + Vector3.up * 0.09f;
            return wheel.isGrounded;
        }
        position = player.transform.TransformPoint(new Vector3(side * 0.75f, -0.32f, -1.25f));
        position.y = Mathf.Min(position.y, roadHeight + 0.09f);
        return Mathf.Abs(player.transform.position.y - roadHeight) < 1.8f;
    }

    private static void SetWheelSpray(ParticleSystem system, ref float previousRate, bool grounded, float rate, Vector3 position, Quaternion rotation)
    {
        if (system == null) return;
        system.transform.SetPositionAndRotation(position, rotation);
        float appliedRate = grounded ? rate : 0f;
        if (Mathf.Approximately(previousRate, appliedRate)) return;
        ParticleSystem.EmissionModule emission = system.emission;
        emission.rateOverTime = appliedRate;
        previousRate = appliedRate;
    }

    private void ReadRainAudio(float[] data)
    {
        for (int i = 0; i < data.Length; i++)
        {
            audioNoiseState ^= audioNoiseState << 13;
            audioNoiseState ^= audioNoiseState >> 17;
            audioNoiseState ^= audioNoiseState << 5;
            float white = (audioNoiseState & 0xffff) / 32768f - 1f;
            audioFilter += (white - audioFilter) * 0.07f;
            data[i] = Mathf.Clamp(audioFilter * 0.72f + white * 0.035f, -1f, 1f);
        }
    }

    private void ClearWeatherVisuals()
    {
        foreach (Transform cloud in clouds) if (cloud != null) Destroy(cloud.gameObject);
        clouds.Clear();
        if (cloudDeck != null) Destroy(cloudDeck.gameObject);
        cloudDeck = null;
        if (precipitation != null) Destroy(precipitation.gameObject);
        if (leftWheelSpray != null) Destroy(leftWheelSpray.gameObject);
        if (rightWheelSpray != null) Destroy(rightWheelSpray.gameObject);
        if (nightSkyRoot != null) Destroy(nightSkyRoot.gameObject);
        precipitation = null;
        leftWheelSpray = null;
        rightWheelSpray = null;
        leftWheelSprayRate = float.NaN;
        rightWheelSprayRate = float.NaN;
        hasPrecipitationRoadHeight = false;
        precipitationHeightRefreshTimer = 0f;
        precipitationAudio = null;
        nightSkyRoot = null;
        precipitationMaterial = null;
        cloudMaterial = null;
        sprayMaterial = null;
        generatedParticleTexture = null;
        generatedRainAudio = null;
        if (sharedWeatherSmokeAtlas != null)
        {
            RaceMaterialFactory.ReleaseSmokeAtlas(sharedWeatherSmokeAtlas);
            sharedWeatherSmokeAtlas = null;
        }
        foreach (Object asset in transientAssets) if (asset != null) Destroy(asset);
        transientAssets.Clear();
    }

    private static Texture2D CreateRainTexture()
    {
        Texture2D texture = new Texture2D(8, 32, TextureFormat.RGBA32, true, true);
        Color[] pixels = new Color[texture.width * texture.height];
        for (int y = 0; y < texture.height; y++)
        {
            for (int x = 0; x < texture.width; x++)
            {
                float nx = (x + 0.5f) / texture.width * 2f - 1f;
                float ny = (y + 0.5f) / texture.height * 2f - 1f;
                float alpha = Mathf.Clamp01(1f - Mathf.Abs(nx) * 5f) * Mathf.Clamp01(1f - Mathf.Abs(ny) * 0.2f);
                pixels[y * texture.width + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(true, true);
        return texture;
    }

    private void OnDestroy()
    {
        ClearWeatherVisuals();
    }
}
