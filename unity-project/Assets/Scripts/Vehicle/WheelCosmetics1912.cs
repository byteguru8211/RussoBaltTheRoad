using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public class WheelCosmetics1912 : MonoBehaviour
{
    [Serializable]
    private class StockRendererState
    {
        public Renderer renderer;
        public bool enabled;
    }

    private readonly List<StockRendererState> stockRenderers = new List<StockRendererState>();
    private readonly List<GameObject> instances = new List<GameObject>();
    private string currentWheelId;
    private float currentRadius = -1f;

    public string WheelId => currentWheelId ?? "stock";

    public void ApplyWheelDesign(string wheelId, float wheelRadius)
    {
        string normalized = WheelCatalog.Find(wheelId) != null ? wheelId : "stock";
        float radius = Mathf.Clamp(wheelRadius, 0.2f, 0.8f);
        if (currentWheelId == normalized && Mathf.Abs(currentRadius - radius) < 0.001f)
            return;

        RestoreStock();
        DestroyInstances();
        currentWheelId = normalized;
        currentRadius = radius;
        if (normalized == "stock")
            return;

        WheelCatalog.WheelInfo info = WheelCatalog.Find(normalized);
        GameObject prefab = string.IsNullOrWhiteSpace(info.prefab) ? null : Resources.Load<GameObject>(info.prefab);
        if (prefab == null)
        {
            currentWheelId = "stock";
            return;
        }

        foreach (Transform spin in FindSpinTransforms())
        {
            foreach (Renderer renderer in spin.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer.name.StartsWith("WheelDesign_", StringComparison.Ordinal))
                    continue;
                if (stockRenderers.TrueForAll(state => state.renderer != renderer))
                    stockRenderers.Add(new StockRendererState { renderer = renderer, enabled = renderer.enabled });
                if (!IsTireRenderer(renderer))
                    renderer.enabled = false;
            }

            GameObject instance = Instantiate(prefab, spin);
            instance.name = "WheelDesign_" + normalized;
            instance.transform.localPosition = Vector3.zero;
            Vector3 localWheel = transform.InverseTransformPoint(spin.position);
            instance.transform.localRotation = localWheel.x < 0f ? Quaternion.Euler(0f, 180f, 0f) : Quaternion.identity;
            float scale = radius * 0.73f;
            Vector3 inheritedScale = spin.lossyScale;
            instance.transform.localScale = new Vector3(
                scale / Mathf.Max(0.0001f, Mathf.Abs(inheritedScale.x)),
                scale / Mathf.Max(0.0001f, Mathf.Abs(inheritedScale.y)),
                scale / Mathf.Max(0.0001f, Mathf.Abs(inheritedScale.z)));
            SetLayer(instance, spin.gameObject.layer);
            instances.Add(instance);
        }
    }

    public void ApplyWheelDesign(string wheelId)
    {
        VehicleController1912 vehicle = GetComponentInParent<VehicleController1912>();
        ApplyWheelDesign(wheelId, vehicle != null ? vehicle.wheelRadius : 0.44f);
    }

    private List<Transform> FindSpinTransforms()
    {
        List<Transform> spins = new List<Transform>();
        foreach (Transform candidate in GetComponentsInChildren<Transform>(true))
        {
            string name = candidate.name;
            if (name.IndexOf("wheel_", StringComparison.OrdinalIgnoreCase) < 0
                || name.IndexOf("spare", StringComparison.OrdinalIgnoreCase) >= 0
                || !name.EndsWith("_spin", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("WheelDesign_", StringComparison.Ordinal))
                continue;
            spins.Add(candidate);
        }

        bool hasLods = false;
        bool hasLod0 = false;
        foreach (Transform spin in spins)
        {
            hasLods |= HasLodAncestor(spin);
            hasLod0 |= IsLod0Ancestor(spin);
        }
        if (hasLods && hasLod0)
            spins.RemoveAll(spin => !IsLod0Ancestor(spin));
        return spins;
    }

    private static bool HasLodAncestor(Transform transform)
    {
        for (Transform current = transform; current != null; current = current.parent)
            if (current.name.IndexOf("_LOD", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        return false;
    }

    private static bool IsLod0Ancestor(Transform transform)
    {
        for (Transform current = transform; current != null; current = current.parent)
            if (current.name.IndexOf("_LOD0", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        return false;
    }

    private static bool IsTireRenderer(Renderer renderer)
    {
        if (renderer.name.IndexOf("tire", StringComparison.OrdinalIgnoreCase) >= 0)
            return true;
        foreach (Material material in renderer.sharedMaterials)
            if (material != null && material.name.IndexOf("tire", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        return false;
    }

    private void RestoreStock()
    {
        foreach (StockRendererState state in stockRenderers)
            if (state.renderer != null)
                state.renderer.enabled = state.enabled;
        stockRenderers.Clear();
    }

    private void DestroyInstances()
    {
        foreach (GameObject instance in instances)
            if (instance != null)
                Destroy(instance);
        instances.Clear();
    }

    private static void SetLayer(GameObject root, int layer)
    {
        root.layer = layer;
        foreach (Transform child in root.transform)
            SetLayer(child.gameObject, layer);
    }

    private void OnDestroy()
    {
        DestroyInstances();
    }
}
