using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class StoryUI : MonoBehaviour
{
    private Text bodyText;
    private Text exhibitTitle;
    private Text exhibitNote;
    private string fullText;
    private bool skipping;
    private StoryDiorama diorama;
    private Button[] exhibitButtons;
    private Camera raceCamera;
    private int raceCameraMask;
    private Camera previewCamera;
    private RenderTexture trackPreview;
    private readonly List<Canvas> hiddenCanvases = new List<Canvas>();

    public static void Show(string title, string text, string previewResource, Action complete)
    {
        GameObject go = new GameObject("StoryUI", typeof(StoryUI));
        StoryUI ui = go.GetComponent<StoryUI>();
        ui.Build(title, text, previewResource, complete);
    }

    private void Build(string title, string text, string previewResource, Action complete)
    {
        Canvas canvas = UIUtils.CreateCanvas("StoryCanvas", 40);

        // The archive screen replaces the race view entirely, including its HUD.
        foreach (Canvas other in FindObjectsByType<Canvas>())
        {
            if (other == null || other == canvas || other.name == "StoryCanvas" || !other.enabled) continue;
            other.enabled = false;
            hiddenCanvases.Add(other);
        }
        raceCamera = Camera.main;
        if (raceCamera != null)
        {
            raceCameraMask = raceCamera.cullingMask;
            CaptureTrackPreview(raceCamera);
            raceCamera.cullingMask = 0;
        }

        // Live period tableau instead of a flat screenshot of the track. The diorama owns a
        // second camera with the right-hand viewport, so it composites over the race view.
        diorama = new GameObject("StoryDiorama", typeof(StoryDiorama)).GetComponent<StoryDiorama>();
        TrackData track = GameManager.Instance != null ? GameManager.Instance.GetSelectedTrack() : null;
        diorama.Build(track);

        // The archive plate carries a still of the track the player is about to race, so the
        // briefing is grounded in the real route instead of a flat UI colour.
        if (trackPreview != null)
        {
            GameObject photo = UIUtils.Rect(canvas.transform, "TrackPhoto", Vector2.zero, new Vector2(0.46f, 1f), Vector2.zero, Vector2.zero).gameObject;
            RawImage image = photo.AddComponent<RawImage>();
            image.texture = trackPreview;
            image.color = Color.white;
            image.raycastTarget = false;
            float panelAspect = 0.46f * Mathf.Max(1f, Screen.width) / Mathf.Max(1f, Screen.height);
            if (panelAspect < 1f)
            {
                float width = Mathf.Clamp01(panelAspect);
                image.uvRect = new Rect((1f - width) * 0.5f, 0f, width, 1f);
            }
            else
            {
                float height = Mathf.Clamp01(1f / panelAspect);
                image.uvRect = new Rect(0f, (1f - height) * 0.5f, 1f, height);
            }
        }
        UIUtils.Scrim(canvas.transform, "StoryPanel", new Color(0.025f, 0.050f, 0.042f, 0.80f), new Vector2(0f, 0f), new Vector2(0.46f, 1f), Vector2.zero, Vector2.zero);
        UIUtils.Scrim(canvas.transform, "StoryPanelShade", new Color(0.015f, 0.030f, 0.026f, 0.55f), new Vector2(0f, 0f), new Vector2(0.46f, 0.42f), Vector2.zero, Vector2.zero);
        UIUtils.Scrim(canvas.transform, "EdgeShade", new Color(0.02f, 0.04f, 0.03f, 0.78f), new Vector2(0.46f, 0f), new Vector2(0.495f, 1f), Vector2.zero, Vector2.zero);
        UIUtils.Scrim(canvas.transform, "TopShade", new Color(0.02f, 0.035f, 0.03f, 0.34f), new Vector2(0.46f, 0.93f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
        UIUtils.Scrim(canvas.transform, "BottomShade", new Color(0.02f, 0.035f, 0.03f, 0.45f), new Vector2(0.46f, 0f), new Vector2(1f, 0.10f), Vector2.zero, Vector2.zero);
        UIUtils.Panel(canvas.transform, "BrassSpine", new Color(0.77f, 0.63f, 0.36f, 0.55f), new Vector2(0.459f, 0f), new Vector2(0.4615f, 1f), Vector2.zero, Vector2.zero, false);

        UIUtils.Panel(canvas.transform, "BrassRule", UITheme.Brass, new Vector2(0.05f, 0.923f), new Vector2(0.43f, 0.927f), Vector2.zero, Vector2.zero, false);
        UIUtils.Text(canvas.transform, "Chapter", "ДОРОГА К МОНАКО  /  АРХИВ ЭКСПЕДИЦИИ", 19, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.05f, 0.855f), new Vector2(0.43f, 0.905f), Vector2.zero, Vector2.zero);
        UIUtils.Text(canvas.transform, "Title", title, 54, UITheme.Cream, TextAnchor.MiddleLeft, new Vector2(0.05f, 0.695f), new Vector2(0.445f, 0.845f), Vector2.zero, Vector2.zero, UITheme.TitleFont);
        UIUtils.Panel(canvas.transform, "Divider", new Color(0.77f, 0.63f, 0.36f, 0.45f), new Vector2(0.05f, 0.652f), new Vector2(0.43f, 0.656f), Vector2.zero, Vector2.zero, false);
        bodyText = UIUtils.Text(canvas.transform, "Body", "", 26, UITheme.Cream, TextAnchor.UpperLeft, new Vector2(0.05f, 0.27f), new Vector2(0.43f, 0.632f), Vector2.zero, Vector2.zero);
        UIUtils.Text(canvas.transform, "Page", "1 / 1", 18, UITheme.Muted, TextAnchor.MiddleRight, new Vector2(0.33f, 0.235f), new Vector2(0.43f, 0.265f), Vector2.zero, Vector2.zero);

        // Archive sheet: a faint 1912 watermark and the route footer fill the plate under the story.
        TrackData sheetTrack = GameManager.Instance != null ? GameManager.Instance.GetSelectedTrack() : null;
        UIUtils.Panel(canvas.transform, "FootRule", new Color(0.77f, 0.63f, 0.36f, 0.32f), new Vector2(0.05f, 0.215f), new Vector2(0.43f, 0.2165f), Vector2.zero, Vector2.zero, false);
        string routeLine = sheetTrack != null ? (sheetTrack.displayName + "  ·  " + sheetTrack.chapter).ToUpperInvariant() : "ЭКСПЕДИЦИЯ 1912";
        UIUtils.Text(canvas.transform, "RouteLine", routeLine, 15, new Color(0.78f, 0.74f, 0.64f, 0.9f), TextAnchor.MiddleLeft, new Vector2(0.05f, 0.175f), new Vector2(0.43f, 0.212f), Vector2.zero, Vector2.zero);
        UIUtils.Text(canvas.transform, "RouteNote", "РУССКО-БАЛТИЙСКИЙ ЗАВОД  ·  АРХИВНЫЙ ЛИСТ 01", 13, new Color(0.65f, 0.70f, 0.66f, 0.75f), TextAnchor.MiddleLeft, new Vector2(0.05f, 0.148f), new Vector2(0.43f, 0.175f), Vector2.zero, Vector2.zero);
        UIUtils.Button(canvas.transform, "Continue", "Продолжить", new Vector2(0.25f, 0.06f), new Vector2(0.43f, 0.135f), Vector2.zero, Vector2.zero, () =>
        {
            if (!skipping)
            {
                skipping = true;
                bodyText.text = fullText;
            }
            else
            {
                Close(complete);
            }
        }, 25);
        UIUtils.Button(canvas.transform, "Skip", "Пропустить", new Vector2(0.05f, 0.06f), new Vector2(0.23f, 0.135f), Vector2.zero, Vector2.zero, () => Close(complete), 22);

        BuildDioramaOverlay(canvas);

        fullText = text;
        StartCoroutine(Typewriter());
    }

    // Renders the real race world once into a texture. The race camera is already standing on the
    // start line, so this is the actual route with the actual grid, not a stock image.
    private void CaptureTrackPreview(Camera source)
    {
        TrackBuilder builder = RaceManager.Instance != null ? RaceManager.Instance.TrackBuilder : null;
        if (builder == null || builder.Samples.Count == 0)
            return;
        const int size = 1024;
        trackPreview = new RenderTexture(size, size, 24, RenderTextureFormat.ARGB32)
        {
            name = "StoryTrackPreview",
            antiAliasing = 1
        };
        trackPreview.Create();
        GameObject cameraObject = new GameObject("StoryTrackPreviewCamera", typeof(Camera));
        previewCamera = cameraObject.GetComponent<Camera>();
        previewCamera.CopyFrom(source);
        previewCamera.targetTexture = trackPreview;
        previewCamera.cullingMask = source.cullingMask;
        previewCamera.clearFlags = CameraClearFlags.Skybox;
        previewCamera.fieldOfView = 52f;
        Vector3 start = builder.StartPoint;
        Vector3 tangent = builder.StartTangent.sqrMagnitude > 0.001f ? builder.StartTangent.normalized : Vector3.forward;
        Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;
        Vector3 eye = start + tangent * 30f + right * 11f + Vector3.up * 7.5f;
        Vector3 look = start + tangent * 2f + Vector3.up * 1.4f;
        previewCamera.transform.position = eye;
        previewCamera.transform.rotation = Quaternion.LookRotation(look - eye, Vector3.up);
        previewCamera.enabled = false;
        previewCamera.Render();
    }

    private void BuildDioramaOverlay(Canvas canvas)
    {
        Text plate = UIUtils.Text(canvas.transform, "PlateLabel", "ИСТОРИЧЕСКАЯ ПАНОРАМА  ·  1912", 17, UITheme.Brass, TextAnchor.MiddleRight, new Vector2(0.49f, 0.925f), new Vector2(0.97f, 0.965f), Vector2.zero, Vector2.zero);
        AddOutline(plate);
        Text place = UIUtils.Text(canvas.transform, "PlatePlace", "ЛАГЕРЬ ПЕРЕД СТАРТОМ  ·  РУССКО-БАЛТИЙСКИЙ ЗАВОД", 14, new Color(0.92f, 0.92f, 0.87f, 0.85f), TextAnchor.MiddleRight, new Vector2(0.49f, 0.893f), new Vector2(0.97f, 0.923f), Vector2.zero, Vector2.zero);
        AddOutline(place);
        Text hint = UIUtils.Text(canvas.transform, "Hint", "Потяните панораму · колесо приближает · нажмите на экипаж", 14, new Color(0.9f, 0.9f, 0.86f, 0.8f), TextAnchor.MiddleRight, new Vector2(0.49f, 0.86f), new Vector2(0.97f, 0.89f), Vector2.zero, Vector2.zero);
        AddOutline(hint);

        // Pointer surface for orbit, zoom and picking a car out of the picture.
        GameObject overlay = UIUtils.Rect(canvas.transform, "DioramaInput", new Vector2(0.46f, 0.27f), new Vector2(1f, 0.845f), Vector2.zero, Vector2.zero).gameObject;
        Image overlayImage = overlay.AddComponent<Image>();
        overlayImage.color = new Color(0f, 0f, 0f, 0f);
        overlayImage.raycastTarget = true;
        StoryDioramaPointer pointer = overlay.AddComponent<StoryDioramaPointer>();
        pointer.diorama = diorama;

        UIUtils.Scrim(canvas.transform, "PlateShade", new Color(0.02f, 0.04f, 0.03f, 0.42f), new Vector2(0.46f, 0.0f), new Vector2(1f, 0.30f), Vector2.zero, Vector2.zero);

        Image caption = UIUtils.Panel(canvas.transform, "ExhibitCard", new Color(0.035f, 0.065f, 0.052f, 0.66f), new Vector2(0.485f, 0.10f), new Vector2(0.975f, 0.255f), Vector2.zero, Vector2.zero, false);
        UIUtils.Panel(canvas.transform, "ExhibitRule", new Color(0.77f, 0.63f, 0.36f, 0.65f), new Vector2(0.485f, 0.255f), new Vector2(0.975f, 0.258f), Vector2.zero, Vector2.zero, false);
        exhibitTitle = UIUtils.Text(canvas.transform, "ExhibitTitle", "", 20, UITheme.Brass, TextAnchor.MiddleLeft, new Vector2(0.50f, 0.205f), new Vector2(0.96f, 0.248f), Vector2.zero, Vector2.zero);
        exhibitNote = UIUtils.Text(canvas.transform, "ExhibitNote", "", 17, UITheme.Cream, TextAnchor.UpperLeft, new Vector2(0.50f, 0.112f), new Vector2(0.96f, 0.203f), Vector2.zero, Vector2.zero);
        AddOutline(exhibitNote);

        string[] labels = { "Обзор", "Флагман", "Соперники", "Публика", "Старт" };
        exhibitButtons = new Button[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int index = i;
            float x = 0.485f + i * 0.099f;
            Button button = UIUtils.Button(canvas.transform, "Exhibit" + i, labels[i], new Vector2(x, 0.035f), new Vector2(x + 0.095f, 0.082f), Vector2.zero, Vector2.zero, () =>
            {
                diorama.FocusExhibit(index);
                HighlightExhibit(index);
            }, 16);
            exhibitButtons[i] = button;
        }
        HighlightExhibit(0);

        diorama.CaptionChanged += UpdateExhibitCaption;
        UpdateExhibitCaption(diorama.CurrentTitle, diorama.CurrentNote);
        _ = caption;
    }

    private static void AddOutline(Text text)
    {
        if (text == null) return;
        Outline outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.78f);
        outline.effectDistance = new Vector2(1.1f, -1.1f);
    }

    private void UpdateExhibitCaption(string title, string note)
    {
        if (exhibitTitle != null) exhibitTitle.text = title;
        if (exhibitNote != null) exhibitNote.text = note;
        if (diorama != null) HighlightExhibit(diorama.CurrentExhibit);
    }

    private void HighlightExhibit(int active)
    {
        if (exhibitButtons == null) return;
        for (int i = 0; i < exhibitButtons.Length; i++)
        {
            if (exhibitButtons[i] == null) continue;
            UIUtils.SetButtonColor(exhibitButtons[i], i == active ? UITheme.Brass : UITheme.Panel);
        }
    }

    private void Close(Action complete)
    {
        foreach (Canvas hidden in hiddenCanvases)
            if (hidden != null) hidden.enabled = true;
        hiddenCanvases.Clear();
        if (raceCamera != null) raceCamera.cullingMask = raceCameraMask;
        raceCamera = null;
        if (previewCamera != null)
        {
            Destroy(previewCamera.gameObject);
            previewCamera = null;
        }
        if (trackPreview != null)
        {
            trackPreview.Release();
            Destroy(trackPreview);
            trackPreview = null;
        }
        if (diorama != null)
        {
            diorama.CaptionChanged -= UpdateExhibitCaption;
            Destroy(diorama.gameObject);
            diorama = null;
        }
        Canvas canvas = GameObject.Find("StoryCanvas")?.GetComponent<Canvas>();
        if (canvas != null) Destroy(canvas.gameObject);
        Destroy(gameObject);
        complete?.Invoke();
    }

    private IEnumerator Typewriter()
    {
        if (bodyText == null)
            yield break;
        for (int i = 0; i <= fullText.Length; i++)
        {
            if (skipping || bodyText == null)
                yield break;
            bodyText.text = fullText.Substring(0, i);
            yield return new WaitForSeconds(0.012f);
        }
    }
}
