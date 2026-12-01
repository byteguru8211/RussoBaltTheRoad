using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[RequireComponent(typeof(RawImage))]
public class GarageVehicleViewerUI : MonoBehaviour
{
    private const int PreviewLayer = 8;
    private const float IdleRenderInterval = 1f / 30f;
    private const float DragRenderInterval = 1f / 60f;

    private RawImage surface;
    private Camera previewCamera;
    private RenderTexture renderTexture;
    private GameObject stageRoot;
    private GameObject activeModel;
    private WheelCosmetics1912 activeCosmetics;
    private readonly Dictionary<string, GameObject> models = new Dictionary<string, GameObject>();
    private string vehicleId;
    private string wheelId = "stock";
    private float yaw = 0.68f;
    private float pitch = 0.34f;
    private float distance = 7.6f;
    private float nextRenderTime;
    private Vector2 pointerPosition;
    private bool dragging;

    private void Awake()
    {
        surface = GetComponent<RawImage>();
        surface.raycastTarget = true;
        BuildStage();
        SetupInput();
    }

    private void Start()
    {
        Camera main = Camera.main;
        if (main != null)
            main.cullingMask &= ~(1 << PreviewLayer);
    }

    private void LateUpdate()
    {
        if (previewCamera == null || !isActiveAndEnabled)
            return;
        float deltaTime = Time.unscaledDeltaTime;
        if (!dragging)
            yaw += deltaTime * 0.045f;
        UpdateCamera();
        float interval = dragging ? DragRenderInterval : IdleRenderInterval;
        bool shouldRender = Time.unscaledTime + 0.0001f >= nextRenderTime;
        previewCamera.enabled = shouldRender;
        if (shouldRender)
            nextRenderTime = Time.unscaledTime + interval;
    }

    public void SetVehicle(string id, string selectedWheel)
    {
        string normalized = string.IsNullOrWhiteSpace(id) ? "russo_balt_c24_55" : id;
        bool changed = normalized != vehicleId;
        vehicleId = normalized;
        wheelId = WheelCatalog.Find(selectedWheel) != null ? selectedWheel : "stock";
        if (changed)
            ActivateModel(vehicleId);
        ApplyWheels();
        nextRenderTime = 0f;
    }

    public void SetBodyColor(int colorIndex)
    {
        if (activeModel == null) return;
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
        foreach (Renderer renderer in activeModel.GetComponentsInChildren<Renderer>(true))
        {
            string name = renderer.name.ToLowerInvariant();
            bool isBody = name.Contains("body") || name.Contains("hull") || name.Contains("paint")
                || name.Contains("chassis") || name.Contains("panel") || name.Contains("hood")
                || name.Contains("bonnet") || name.Contains("fender");
            bool excluded = name.Contains("wheel") || name.Contains("tire") || name.Contains("tyre")
                || name.Contains("driver") || name.Contains("seat") || name.Contains("interior")
                || name.Contains("glass") || name.Contains("window") || name.Contains("lamp")
                || name.Contains("headlamp") || name.Contains("exhaust") || name.Contains("steering");
            if (!isBody || excluded)
                continue;
            foreach (Material material in renderer.materials)
                if (material != null && material.HasProperty("_Color"))
                    material.color = color;
        }
    }

    public void SetWheel(string selectedWheel)
    {
        wheelId = WheelCatalog.Find(selectedWheel) != null ? selectedWheel : "stock";
        ApplyWheels();
        nextRenderTime = 0f;
    }

    private void BuildStage()
    {
        renderTexture = new RenderTexture(768, 432, 24, RenderTextureFormat.Default, RenderTextureReadWrite.Linear)
        {
            name = "GarageVehiclePreviewRT",
            antiAliasing = 2,
            useMipMap = false
        };
        renderTexture.Create();
        surface.texture = renderTexture;
        surface.color = Color.white;

        stageRoot = new GameObject("GaragePreviewStage");
        stageRoot.layer = PreviewLayer;

        GameObject cameraObject = new GameObject("GaragePreviewCamera");
        cameraObject.layer = PreviewLayer;
        previewCamera = cameraObject.AddComponent<Camera>();
        previewCamera.enabled = false;
        previewCamera.clearFlags = CameraClearFlags.SolidColor;
        previewCamera.backgroundColor = new Color(0.055f, 0.075f, 0.068f, 1f);
        previewCamera.fieldOfView = 34f;
        previewCamera.nearClipPlane = 0.1f;
        previewCamera.farClipPlane = 60f;
        previewCamera.cullingMask = 1 << PreviewLayer;
        previewCamera.targetTexture = renderTexture;
        previewCamera.allowHDR = false;
        previewCamera.allowMSAA = true;

        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
        floor.name = "GaragePreviewFloor";
        floor.layer = PreviewLayer;
        floor.transform.SetParent(stageRoot.transform, false);
        floor.transform.localPosition = new Vector3(0f, -0.015f, 0f);
        floor.transform.localScale = new Vector3(12f, 1f, 12f);
        Material floorMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        floorMaterial.color = new Color(0.085f, 0.105f, 0.092f, 1f);
        floorMaterial.SetFloat("_Smoothness", 0.12f);
        floor.GetComponent<MeshRenderer>().sharedMaterial = floorMaterial;
        floor.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        floor.GetComponent<Collider>().enabled = false;

        CreateLight("GaragePreviewKey", new Vector3(4f, 7f, 5f), 1.55f, new Color(1f, 0.88f, 0.68f));
        CreateLight("GaragePreviewFill", new Vector3(-5f, 3f, -2f), 0.72f, new Color(0.62f, 0.76f, 1f));
        UpdateCamera();
    }

    private void CreateLight(string name, Vector3 position, float intensity, Color color)
    {
        GameObject lightObject = new GameObject(name);
        lightObject.layer = PreviewLayer;
        lightObject.transform.SetParent(stageRoot.transform, false);
        lightObject.transform.position = position;
        lightObject.transform.LookAt(Vector3.zero, Vector3.up);
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Directional;
        light.color = color;
        light.intensity = intensity;
        light.cullingMask = 1 << PreviewLayer;
        light.shadows = LightShadows.None;
    }

    private void ActivateModel(string id)
    {
        if (activeModel != null)
            activeModel.SetActive(false);
        if (models.TryGetValue(id, out GameObject cached))
        {
            activeModel = cached;
            activeCosmetics = cached.GetComponent<WheelCosmetics1912>();
            activeModel.SetActive(true);
            return;
        }

        GameObject prefab = Resources.Load<GameObject>($"Vehicles/{id}");
        if (prefab == null)
            prefab = Resources.Load<GameObject>("Vehicles/russo_balt_c24_55");
        if (prefab == null)
            return;

        Transform modelTransform = FindModelTransform(prefab.transform, id);
        GameObject model = UnityEngine.Object.Instantiate(modelTransform != null ? modelTransform.gameObject : prefab, stageRoot.transform, false);
        model.name = "Preview_" + id;
        SetLayer(model, PreviewLayer);
        foreach (Collider collider in model.GetComponentsInChildren<Collider>(true))
            collider.enabled = false;
        foreach (Rigidbody body in model.GetComponentsInChildren<Rigidbody>(true))
            body.isKinematic = true;
        activeCosmetics = model.AddComponent<WheelCosmetics1912>();
        models[id] = model;
        activeModel = model;
        activeModel.SetActive(true);
    }

    private static Transform FindModelTransform(Transform root, string id)
    {
        foreach (Transform child in root)
        {
            if (child.name.StartsWith(id + "_Model", StringComparison.Ordinal)
                && child.name.IndexOf("LOD", StringComparison.OrdinalIgnoreCase) < 0)
                return child;
        }
        foreach (Transform child in root)
            if (child.name.IndexOf("_Model", StringComparison.OrdinalIgnoreCase) >= 0)
                return child;
        return null;
    }

    private void ApplyWheels()
    {
        if (activeCosmetics == null)
            return;
        activeCosmetics.ApplyWheelDesign(wheelId, RadiusForVehicle(vehicleId));
    }

    private static float RadiusForVehicle(string id)
    {
        return id switch
        {
            "ford_model_t_1912" => 0.381f,
            "benz_1912_racer_concept" or "fiat_s76_1910" or "mercedes_37_90_1912" => 0.46f,
            _ => 0.44f
        };
    }

    private void UpdateCamera()
    {
        Vector3 target = new Vector3(0f, 0.82f, 0f);
        float horizontal = Mathf.Cos(pitch) * distance;
        Vector3 position = target + new Vector3(Mathf.Sin(yaw) * horizontal, Mathf.Sin(pitch) * distance, Mathf.Cos(yaw) * horizontal);
        previewCamera.transform.SetPositionAndRotation(position, Quaternion.LookRotation(target - position, Vector3.up));
    }

    private void SetupInput()
    {
        EventTrigger trigger = surface.gameObject.AddComponent<EventTrigger>();
        EventTrigger.Entry down = new EventTrigger.Entry { eventID = EventTriggerType.PointerDown };
        down.callback.AddListener(data =>
        {
            PointerEventData pointer = (PointerEventData)data;
            dragging = true;
            pointerPosition = pointer.position;
            nextRenderTime = 0f;
        });
        trigger.triggers.Add(down);

        EventTrigger.Entry drag = new EventTrigger.Entry { eventID = EventTriggerType.Drag };
        drag.callback.AddListener(data =>
        {
            PointerEventData pointer = (PointerEventData)data;
            if (!dragging) return;
            Vector2 delta = pointer.position - pointerPosition;
            pointerPosition = pointer.position;
            yaw += delta.x * 0.006f;
            pitch = Mathf.Clamp(pitch - delta.y * 0.004f, 0.12f, 1.05f);
            nextRenderTime = 0f;
        });
        trigger.triggers.Add(drag);

        EventTrigger.Entry up = new EventTrigger.Entry { eventID = EventTriggerType.EndDrag };
        up.callback.AddListener(_ => dragging = false);
        trigger.triggers.Add(up);

        EventTrigger.Entry scroll = new EventTrigger.Entry { eventID = EventTriggerType.Scroll };
        scroll.callback.AddListener(data =>
        {
            PointerEventData pointer = (PointerEventData)data;
            distance = Mathf.Clamp(distance - pointer.scrollDelta.y * 0.008f, 5.4f, 10.5f);
            nextRenderTime = 0f;
        });
        trigger.triggers.Add(scroll);
    }

    private static void SetLayer(GameObject root, int layer)
    {
        root.layer = layer;
        foreach (Transform child in root.transform)
            SetLayer(child.gameObject, layer);
    }

    private void OnEnable()
    {
        nextRenderTime = 0f;
    }

    private void OnDisable()
    {
        if (previewCamera != null)
            previewCamera.enabled = false;
    }

    private void OnDestroy()
    {
        if (renderTexture != null)
        {
            surface.texture = null;
            renderTexture.Release();
            Destroy(renderTexture);
        }
        if (stageRoot != null)
            Destroy(stageRoot);
    }
}
