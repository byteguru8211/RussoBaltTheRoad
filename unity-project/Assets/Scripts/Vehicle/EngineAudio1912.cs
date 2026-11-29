using UnityEngine;

[DisallowMultipleComponent]
public class EngineAudio1912 : MonoBehaviour
{
    public VehicleController1912 vehicle;
    public AudioSource roadSource;
    public AudioSource windSource;
    public AudioSource starterSource;
    public AudioSource gearSource;
    public AudioSource hornSource;

    private static readonly string[] clips =
    {
        "engine_synthetic_4cyl_600rpm",
        "engine_synthetic_4cyl_900rpm",
        "engine_synthetic_4cyl_1200rpm",
        "engine_synthetic_4cyl_1500rpm",
        "engine_synthetic_4cyl_1800rpm",
        "engine_synthetic_4cyl_2100rpm"
    };

    private const float AudioRange = 45f;
    private const float AudioFadeRange = 9f;
    private AudioSource[] engineSources;
    private AudioListener audioListener;
    private bool initialized;
    private bool spatialized;
    private bool spatialModeOverridden;

    public bool IsSpatialized => spatialized;

    private void Awake()
    {
        EnsureInitialized();
    }

    public void EnsureInitialized()
    {
        if (initialized)
            return;
        initialized = true;
        if (vehicle == null)
            vehicle = GetComponent<VehicleController1912>();

        engineSources = new AudioSource[clips.Length];
        for (int i = 0; i < clips.Length; i++)
        {
            engineSources[i] = CreateLoop(clips[i]);
            if (engineSources[i] != null)
                engineSources[i].volume = 0f;
        }

        roadSource = EnsureSource(roadSource, "road_gravel_loop", true);
        windSource = EnsureSource(windSource, "wind_open_cockpit_loop", true);
        starterSource = EnsureSource(starterSource, "starter_hand_crank", false);
        gearSource = EnsureSource(gearSource, "gear_lever_clack", false);
        hornSource = EnsureSource(hornSource, "horn_close_era", false);
        if (roadSource != null) roadSource.priority = SourcePriority(false);
        if (windSource != null) windSource.priority = SourcePriority(false);
        StartLoop(roadSource);
        StartLoop(windSource);
        UpdateSpatialMode();
    }

    private AudioSource CreateLoop(string resource)
    {
        AudioSource source = EnsureSource(null, resource, true);
        if (source == null)
            return null;
        source.Stop();
        source.volume = 0f;
        return source;
    }

    private AudioSource EnsureSource(AudioSource source, string resource, bool loop)
    {
        if (source == null)
            source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.loop = loop;
        source.spatialBlend = 0f;
        source.minDistance = 3f;
        source.maxDistance = AudioRange;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.dopplerLevel = 0f;
        source.priority = SourcePriority(false);
        if (source.clip == null)
            source.clip = Resources.Load<AudioClip>($"Audio/{resource}");
        if (source.clip == null)
        {
            // Keep the source alive so a later clip assignment can still be used.
            Debug.LogWarning($"Engine audio resource 'Audio/{resource}' is missing.", this);
            source.volume = 0f;
            return source;
        }
        if (loop)
            source.volume = 0f;
        return source;
    }

    private static void StartLoop(AudioSource source)
    {
        if (source != null && source.clip != null && !source.isPlaying)
            source.Play();
    }

    public void SetSpatialMode(bool spatial)
    {
        if (!initialized)
            EnsureInitialized();
        spatialized = spatial;
        spatialModeOverridden = true;
        ApplySpatialMode();
    }

    private void ApplySpatialMode()
    {
        ConfigureSpatialSource(roadSource);
        ConfigureSpatialSource(windSource);
        ConfigureSpatialSource(starterSource);
        ConfigureSpatialSource(gearSource);
        ConfigureSpatialSource(hornSource);
        if (engineSources != null)
        {
            foreach (AudioSource source in engineSources)
                ConfigureSpatialSource(source);
        }
    }

    private void ConfigureSpatialSource(AudioSource source)
    {
        if (source == null)
            return;
        source.spatialBlend = spatialized ? 1f : 0f;
        source.minDistance = 3f;
        source.maxDistance = AudioRange;
        source.rolloffMode = AudioRolloffMode.Logarithmic;
        source.dopplerLevel = spatialized ? 1f : 0f;
        source.priority = SourcePriority(false);
    }

    private void UpdateSpatialMode()
    {
        if (spatialModeOverridden)
            return;
        bool spatial = vehicle != null && !vehicle.isPlayer;
        if (spatial == spatialized)
            return;
        spatialized = spatial;
        ApplySpatialMode();
    }

    private int SourcePriority(bool external)
    {
        if (vehicle != null && vehicle.isPlayer)
            return 32;
        return external ? 96 : 72;
    }

    private float DistanceGain()
    {
        if (!spatialized)
            return 1f;
        if (audioListener == null)
            audioListener = FindAnyObjectByType<AudioListener>();
        if (audioListener == null)
            return 1f;
        float distance = Vector3.Distance(transform.position, audioListener.transform.position);
        return Mathf.Clamp01((AudioRange - distance) / AudioFadeRange);
    }

    public void PlayStarter()
    {
        if (starterSource != null && starterSource.clip != null)
            starterSource.PlayOneShot(starterSource.clip, OneShotVolume(0.9f));
    }

    public void PlayGearShift()
    {
        if (gearSource != null && gearSource.clip != null)
            gearSource.PlayOneShot(gearSource.clip, OneShotVolume(0.55f));
    }

    public void PlayHorn()
    {
        if (hornSource != null && hornSource.clip != null && !hornSource.isPlaying)
            hornSource.PlayOneShot(hornSource.clip, OneShotVolume(0.72f));
    }

    private float OneShotVolume(float volume)
    {
        SettingsData settings = GameManager.Instance != null ? GameManager.Instance.Settings : null;
        float engineVolume = settings != null ? settings.engineVolume : 0.85f;
        bool audible = PersistentAudioService1912.Instance == null || PersistentAudioService1912.Instance.IsVehicleAudioAudible;
        return Mathf.Clamp01(volume * engineVolume) * DistanceGain() * (audible ? 1f : 0f);
    }

    private void Update()
    {
        if (!initialized || engineSources == null)
            return;
        Tick(Time.unscaledDeltaTime, false);
    }

    // NetworkPlayerCar disables this component on remote clients. The persistent audio service
    // calls this method so those engine sources still follow the replicated transform spatially.
    public void TickExternal(float deltaTime)
    {
        EnsureInitialized();
        Tick(deltaTime, true);
    }

    private void Tick(float deltaTime, bool external)
    {
        if (vehicle == null)
            return;
        UpdateSpatialMode();

        SettingsData settings = GameManager.Instance != null ? GameManager.Instance.Settings : null;
        float engineVolume = settings != null ? Mathf.Clamp01(settings.engineVolume) : 0.85f;
        float ambientVolume = settings != null ? Mathf.Clamp01(settings.ambientVolume) : 0.65f;
        bool serviceAllowsAudio = PersistentAudioService1912.Instance == null || PersistentAudioService1912.Instance.IsVehicleAudioAudible;
        float distanceGain = DistanceGain();
        float audible = serviceAllowsAudio ? distanceGain : 0f;
        float speed = Mathf.Clamp01(Mathf.Abs(vehicle.SpeedKmh) / 110f);
        float rpm = vehicle.rpm;
        bool engineRunning = vehicle.engineRunning;
        if (external)
        {
            float absoluteSpeed = Mathf.Abs(vehicle.SpeedKmh);
            rpm = Mathf.Max(rpm, 650f + absoluteSpeed * 16f);
            engineRunning = engineRunning || absoluteSpeed > 1f;
        }

        float normalized = Mathf.InverseLerp(600f, 2100f, Mathf.Clamp(rpm, 600f, 2100f));
        float scaled = normalized * (engineSources.Length - 1);
        int lower = Mathf.Clamp(Mathf.FloorToInt(scaled), 0, engineSources.Length - 1);
        int upper = Mathf.Clamp(lower + 1, 0, engineSources.Length - 1);
        float blend = scaled - lower;
        float smoothing = 1f - Mathf.Exp(-8f * Mathf.Max(0.0001f, deltaTime));
        bool engineAudible = engineRunning && engineVolume > 0.0001f && audible > 0.0001f;
        int priority = SourcePriority(external);

        for (int i = 0; i < engineSources.Length; i++)
        {
            AudioSource source = engineSources[i];
            if (source == null)
                continue;
            float weight = i == lower ? 1f - blend : i == upper ? blend : 0f;
            bool layerActive = engineAudible && weight > 0.0001f && source.clip != null;
            source.priority = priority;
            if (layerActive)
            {
                float targetVolume = weight * engineVolume * audible;
                source.volume = Mathf.Lerp(source.volume, targetVolume, smoothing);
                source.pitch = Mathf.Clamp(0.97f + normalized * 0.06f + vehicle.Throttle * 0.025f, 0.9f, 1.12f);
                if (!source.isPlaying)
                    source.Play();
            }
            else
            {
                source.volume = Mathf.MoveTowards(source.volume, 0f, Mathf.Max(0.0001f, deltaTime) * 4f);
                if (source.volume <= 0.001f)
                {
                    source.volume = 0f;
                    if (source.isPlaying)
                        source.Stop();
                }
            }
        }

        if (roadSource != null)
        {
            UpdateAmbientLoop(roadSource, speed * 0.38f * ambientVolume * audible, 0.78f + speed * 0.42f, smoothing);
            roadSource.priority = priority + 16;
        }
        if (windSource != null)
        {
            UpdateAmbientLoop(windSource, speed * speed * 0.5f * ambientVolume * audible, 0.82f + speed * 0.32f, smoothing);
            windSource.priority = priority + 16;
        }

        float oneShotTarget = serviceAllowsAudio ? distanceGain : 0f;
        if (starterSource != null)
        {
            starterSource.volume = Mathf.Lerp(starterSource.volume, oneShotTarget, smoothing);
            starterSource.priority = priority;
        }
        if (gearSource != null)
        {
            gearSource.volume = Mathf.Lerp(gearSource.volume, oneShotTarget, smoothing);
            gearSource.priority = priority;
        }
        if (hornSource != null)
        {
            hornSource.volume = Mathf.Lerp(hornSource.volume, oneShotTarget, smoothing);
            hornSource.priority = priority;
        }
    }

    private static void UpdateAmbientLoop(AudioSource source, float targetVolume, float pitch, float smoothing)
    {
        source.volume = Mathf.Lerp(source.volume, targetVolume, smoothing);
        source.pitch = pitch;
        if (targetVolume > 0.0001f)
        {
            if (!source.isPlaying)
                source.Play();
            return;
        }
        if (source.volume <= 0.001f)
        {
            source.volume = 0f;
            if (source.isPlaying)
                source.Stop();
        }
    }
}
