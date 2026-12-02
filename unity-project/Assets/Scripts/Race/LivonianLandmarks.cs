using UnityEngine;

public static class LivonianLandmarks
{
    private const string KitPath = "Environment/Livonian/";
    private static Material terraceMaterial;

    public static void Build(TrackData track, TrackBuilder route, Transform parent)
    {
        if (track == null || route == null || parent == null) return;
        if (track.id != "livonian_ring") return;

        Place("Livonian_Village", 0.16f, -1f, 64f, route, parent, true, new Vector2(104f, 86f), out GameObject village);
        if (village != null) AddMeshColliders(village);

        Place("Livonian_Manor", 0.70f, -1f, 78f, route, parent, true, new Vector2(70f, 48f), out GameObject manor);
        if (manor != null) AddMeshColliders(manor);

        Place("Livonian_MarshalPost", 0.08f, -1f, 13f, route, parent, true, new Vector2(15f, 13f), out _);
        Place("Livonian_MarshalPost", 0.40f, 1f, 13f, route, parent, true, new Vector2(15f, 13f), out _);
        Place("Livonian_MarshalPost", 0.78f, -1f, 13f, route, parent, true, new Vector2(15f, 13f), out _);
    }

    private static GameObject Place(string asset, float progress, float side, float clearance, TrackBuilder route, Transform parent,
        bool terrace, Vector2 padSize, out GameObject instance)
    {
        instance = null;
        GameObject prefab = Resources.Load<GameObject>(KitPath + asset);
        if (prefab == null) return null;

        progress = Mathf.Repeat(progress, 1f);
        Vector3 point = route.PointAt(progress);
        Vector3 tangent = route.TangentAt(progress);
        tangent.y = 0f;
        if (tangent.sqrMagnitude < 0.001f) tangent = Vector3.forward;
        tangent.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, tangent).normalized;
        Vector3 position = point + right * side * clearance;
        Quaternion rotation = Quaternion.LookRotation(tangent, Vector3.up);

        instance = Object.Instantiate(prefab, position, rotation, parent);
        instance.name = asset;
        SetStatic(instance);
        BoxCollider boundsProxy = instance.GetComponent<BoxCollider>();
        if (boundsProxy != null)
        {
            if (Application.isPlaying) Object.Destroy(boundsProxy);
            else Object.DestroyImmediate(boundsProxy);
        }

        if (terrace)
        {
            SamplePadBounds(route, position, padSize, out float top, out float bottom);
            instance.transform.position = new Vector3(position.x, top, position.z);
            // The terrace must reach the terrain everywhere under the footprint, otherwise it hangs in the air.
            float padHeight = Mathf.Max(6f, top - bottom + 12f);
            CreatePad(parent, new Vector3(position.x, top - padHeight * 0.5f, position.z), new Vector3(padSize.x, padHeight, padSize.y), TerraceMaterial(), true);
            AddMeshColliders(instance);
        }
        return instance;
    }

    private static Material TerraceMaterial()
    {
        if (terraceMaterial == null)
        {
            terraceMaterial = RaceMaterialFactory.CreateLit("LivonianTerrace", new Color(0.62f, 0.58f, 0.48f), 0.06f);
            Texture2D baseMap = Resources.Load<Texture2D>("Textures/gravel_basecolor");
            Texture2D normalMap = Resources.Load<Texture2D>("Textures/gravel_normal");
            if (baseMap != null)
            {
                terraceMaterial.SetTexture("_BaseMap", baseMap);
                terraceMaterial.SetTextureScale("_BaseMap", new Vector2(22f, 22f));
                terraceMaterial.EnableKeyword("_BASEMAP");
            }
            if (normalMap != null)
            {
                terraceMaterial.SetTexture("_BumpMap", normalMap);
                terraceMaterial.SetTextureScale("_BumpMap", new Vector2(22f, 22f));
                terraceMaterial.SetFloat("_BumpScale", 0.7f);
                terraceMaterial.EnableKeyword("_NORMALMAP");
            }
        }
        return terraceMaterial;
    }

    private static void SamplePadBounds(TrackBuilder route, Vector3 center, Vector2 size, out float top, out float bottom)
    {
        top = center.y;
        bottom = center.y;
        bool initialized = false;
        for (int x = -3; x <= 3; x++)
        {
            for (int z = -3; z <= 3; z++)
            {
                Vector3 sample = center + new Vector3(size.x * 0.5f * x / 3f, 0f, size.y * 0.5f * z / 3f);
                if (!route.TrySampleTerrainHeight(sample, out float height, out _)) continue;
                if (!initialized)
                {
                    top = height;
                    bottom = height;
                    initialized = true;
                }
                top = Mathf.Max(top, height);
                bottom = Mathf.Min(bottom, height);
            }
        }
        top += 0.08f;
    }

    private static void CreatePad(Transform parent, Vector3 position, Vector3 size, Material material, bool collider)
    {
        GameObject pad = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pad.name = "LivonianTerrace";
        pad.transform.SetParent(parent, false);
        pad.transform.position = position;
        pad.transform.localScale = size;
        MeshRenderer renderer = pad.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        renderer.receiveShadows = true;
        Collider existing = pad.GetComponent<Collider>();
        if (!collider && existing != null)
        {
            if (Application.isPlaying) Object.Destroy(existing);
            else Object.DestroyImmediate(existing);
        }
        pad.isStatic = true;
    }

    private static void AddMeshColliders(GameObject instance)
    {
        foreach (MeshFilter filter in instance.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter == null || filter.sharedMesh == null) continue;
            if (filter.GetComponent<MeshCollider>() != null) continue;
            string name = filter.name.ToLowerInvariant();
            if (name.Contains("ground") || name.Contains("apron") || name.Contains("path")
                || name.Contains("hedge") || name.Contains("crown")) continue;
            MeshCollider collider = filter.gameObject.AddComponent<MeshCollider>();
            collider.sharedMesh = filter.sharedMesh;
            collider.convex = false;
        }
    }

    private static void SetStatic(GameObject instance)
    {
        foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
            child.gameObject.isStatic = true;
    }
}
