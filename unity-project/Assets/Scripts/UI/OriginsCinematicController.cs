using System.Collections;
using UnityEngine;
using UnityEngine.Audio;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class OriginsCinematicController : MonoBehaviour
{
    private Camera cinematicCamera;
    private Canvas canvas;
    private Image fade;
    private Text historyText;
    private Text skipHint;
    private AudioSource music;
    private Button skipButton;
    private GameObject stage;
    private float cinematicTime;
    private bool isLeaving;
    private bool skipArmed;
    private const float TotalDuration = 55f;
    private const float SkipArmTime = 3f;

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
        SetupMusic();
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
        GameObject cameraObject = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener), typeof(UnityEngine.Rendering.Universal.UniversalAdditionalCameraData));
        cameraObject.tag = "MainCamera";
        cinematicCamera = cameraObject.GetComponent<Camera>();
        // URP requires UniversalAdditionalCameraData on the camera; the installer scene lacks it.
        if (cinematicCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>() == null)
            cinematicCamera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        cinematicCamera.clearFlags = CameraClearFlags.SolidColor;
        cinematicCamera.backgroundColor = new Color(0.22f, 0.17f, 0.12f);
        cinematicCamera.fieldOfView = 56f;
        cinematicCamera.nearClipPlane = 0.1f;
        cinematicCamera.farClipPlane = 200f;
        cinematicCamera.allowHDR = true;
        cinematicCamera.targetTexture = null;
        // URP renders this camera directly to the screen. Rendering into a manual RenderTexture
        // left the view black after a few seconds on some drivers, so the camera owns the frame.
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
            // Make geometry double-sided so the camera inside the workshop sees walls too.
            foreach (Renderer r in stageInstance.GetComponentsInChildren<Renderer>())
            {
                if (r.sharedMaterial != null)
                {
                    r.sharedMaterial.SetFloat("_Cull", 0f);
                }
            }
        }

        GameObject key = new GameObject("Key", typeof(Light));
        key.transform.position = new Vector3(-6f, 8f, 6f);
        key.transform.LookAt(new Vector3(0f, 1.5f, 0f));
        Light keyLight = key.GetComponent<Light>();
        keyLight.type = LightType.Directional;
        keyLight.color = new Color(1f, 0.92f, 0.78f);
        keyLight.intensity = 3.2f;
        keyLight.shadows = LightShadows.Soft;

        GameObject fill = new GameObject("Fill", typeof(Light));
        fill.transform.position = new Vector3(6f, 5f, -4f);
        fill.transform.LookAt(new Vector3(0f, 1.5f, 0f));
        Light fillLight = fill.GetComponent<Light>();
        fillLight.type = LightType.Directional;
        fillLight.color = new Color(0.85f, 0.90f, 1.0f);
        fillLight.intensity = 1.8f;
        fillLight.shadows = LightShadows.None;

        GameObject rim = new GameObject("Rim", typeof(Light));
        rim.transform.position = new Vector3(5f, 4f, -3f);
        rim.transform.LookAt(new Vector3(0f, 1.5f, 0f));
        Light rimLight = rim.GetComponent<Light>();
        rimLight.type = LightType.Directional;
        rimLight.color = new Color(0.45f, 0.62f, 0.85f);
        rimLight.intensity = 0.6f;
        rimLight.shadows = LightShadows.None;

        VolumeProfile volumeProfile = ScriptableObject.CreateInstance<VolumeProfile>();
        Bloom bloom = volumeProfile.Add<Bloom>(true);
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.35f;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 0.85f;
        Vignette vignette = volumeProfile.Add<Vignette>(true);
        vignette.intensity.overrideState = true;
        vignette.intensity.value = 0.22f;
        GameObject volumeObject = new GameObject("CinematicVolume", typeof(Volume));
        Volume volume = volumeObject.GetComponent<Volume>();
        volume.sharedProfile = volumeProfile;
        volume.isGlobal = true;
        volume.priority = 50f;
        volume.weight = 0f;
    }

    private void SetupUI()
    {
        canvas = UIUtils.CreateCanvas("OriginsCanvas", 100);
        fade = UIUtils.Panel(canvas.transform, "Fade", Color.black, Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, false);
        historyText = UIUtils.Text(canvas.transform, "History", "", 22, UITheme.Cream, TextAnchor.LowerCenter,
            new Vector2(0.08f, 0.02f), new Vector2(0.92f, 0.16f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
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

    private void SetupMusic()
    {
        AudioClip clip = Resources.Load<AudioClip>("Audio/OriginsMusic/OriginsIntro");
        if (clip == null)
        {
            Debug.LogWarning("OriginsIntro music clip is missing.", this);
            return;
        }
        music = gameObject.AddComponent<AudioSource>();
        music.clip = clip;
        music.playOnAwake = false;
        music.loop = false;
        music.spatialBlend = 0f;
        music.ignoreListenerPause = true;
        music.volume = 0f;
        music.Play();
    }

    private IEnumerator Play()
    {
        // fade in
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
        // camera path: sweep across workshop
        float p = Mathf.Clamp01(t / TotalDuration);
        // Stay well inside the 30 x 18 m hall: sweeping out to 11 m put the lens inside
        // the rear wall, which filled the frame with a flat pink surface.
        float angle = Mathf.Lerp(-38f, 38f, p) * Mathf.Deg2Rad;
        float radius = Mathf.Lerp(7.2f, 5.2f, Mathf.SmoothStep(0f, 1f, p));
        float height = Mathf.Lerp(4.0f, 2.8f, Mathf.SmoothStep(0f, 1f, p));
        Vector3 pos = new Vector3(Mathf.Sin(angle) * radius, height, Mathf.Cos(angle) * radius);
        cinematicCamera.transform.position = pos;
        cinematicCamera.transform.LookAt(new Vector3(0f, 1.4f, 0f));

        // music fade
        if (music != null)
        {
            float vol = GameManager.Instance != null ? Mathf.Clamp01(GameManager.Instance.Settings.musicVolume) : 0.7f;
            float fadeMul = Mathf.Clamp01(t / 2f) * (1f - Mathf.SmoothStep(TotalDuration - 2f, TotalDuration, t));
            music.volume = vol * fadeMul;
        }

        // history text
        if (historyText != null)
        {
            int index = Mathf.Clamp(Mathf.FloorToInt(t / (TotalDuration / HistoryLines.Length)), 0, HistoryLines.Length - 1);
            historyText.text = HistoryLines[index];
            Color c = UITheme.Cream;
            float local = (t % (TotalDuration / HistoryLines.Length)) / (TotalDuration / HistoryLines.Length);
            c.a = Mathf.Clamp01(Mathf.Sin(local * Mathf.PI));
            historyText.color = c;
        }

        // fade in/out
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
        SceneManager.LoadScene("MainMenu");
    }
}
