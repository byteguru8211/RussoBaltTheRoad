using UnityEngine;

public static class LivonianLandmarks
{
    private const string KitPath = "Environment/Livonian/";
    private static Material terraceMaterial;

    public static void Build(TrackData track, TrackBuilder route, Transform parent)
    {
        if (track == null || route == null || parent == null) return;
        if (track.id != "livonian_ring") return;

        Material terrace = TerraceMaterial();
        GameObject paddock = Place("Livonian_Paddock", 0f, 0f, 0f, route, parent, false, Vector2.zero, out _);
        if (paddock != null)
        {
            Vector3 start = route.StartPoint;
            paddock.transform.position = new Vector3(start.x, start.y - 0.02f, start.z);
            CreatePad(parent, paddock.transform.position + Vector3.down * 1.55f, new Vector3(58f, 3f, 102f), terrace, true);
            AddLocalCollider(paddock.transform, "PitBuildingCollider", new Vector3(19f, 3.6f, 2f), new Vector3(12f, 7.2f, 60f));
            AddLocalCollider(paddock.transform, "GrandstandCollider", new Vector3(-14f, 3.2f, 0f), new Vector3(10f, 6.4f, 32f));
            AddLocalCollider(paddock.transform, "GantryLeftCollider", new Vector3(-7f, 4f, -1f), new Vector3(1.4f, 8f, 1.4f));
            AddLocalCollider(paddock.transform, "GantryRightCollider", new Vector3(7f, 4f, -1f), new Vector3(1.4f, 8f, 1.4f));
        }

        Place("Livonian_Village", 0.37f, 1f, 66f, route, parent, true, new Vector2(104f, 86f), out GameObject village);
        if (village != null) AddBoundsCollider(village);

        Place("Livonian_Manor", 0.63f, -1f, 82f, route, parent, true, new Vector2(78f, 62f), out GameObject manor);
        if (manor != null) AddBoundsCollider(manor);

        Place("Livonian_MarshalPost", 0.47f, -1f, 13f, route, parent, true, new Vector2(15f, 13f), out _);
        Place("Livonian_MarshalPost", 0.735f, 1f, 13f, route, parent, true, new Vector2(15f, 13f), out _);
        Place("Livonian_MarshalPost", 0.905f, -1f, 13f, route, parent, true, new Vector2(15f, 13f), out _);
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

        if (terrace)
        {
            float top = SamplePadTop(route, position, padSize);
            instance.transform.position = new Vector3(position.x, top, position.z);
            CreatePad(parent, new Vector3(position.x, top - 1.05f, position.z), new Vector3(padSize.x, 2f, padSize.y), TerraceMaterial(), true);
        }
        return instance;
    }

    private static Material TerraceMaterial()
    {
        if (terraceMaterial == null)
            terraceMaterial = RaceMaterialFactory.CreateLit("LivonianTerrace", new Color(0.36f, 0.33f, 0.27f), 0.12f);
        return terraceMaterial;
    }

    private static float SamplePadTop(TrackBuilder route, Vector3 center, Vector2 size)
    {
        float top = center.y;
        for (int x = -2; x <= 2; x++)
        {
            for (int z = -2; z <= 2; z++)
            {
                Vector3 sample = center + new Vector3(size.x * 0.5f * x / 2f, 0f, size.y * 0.5f * z / 2f);
                if (route.TrySampleTerrainHeight(sample, out float height, out _))
                    top = Mathf.Max(top, height);
            }
        }
        return top + 0.08f;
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

    private static void AddLocalCollider(Transform parent, string name, Vector3 localCenter, Vector3 size)
    {
        GameObject target = new GameObject(name);
        target.transform.SetParent(parent, false);
        target.transform.localPosition = localCenter;
        BoxCollider collider = target.AddComponent<BoxCollider>();
        collider.size = size;
    }

    private static void AddBoundsCollider(GameObject instance)
    {
        Bounds bounds = new Bounds(instance.transform.position, Vector3.one);
        bool initialized = false;
        foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
        {
            if (!initialized)
            {
                bounds = renderer.bounds;
                initialized = true;
            }
            else bounds.Encapsulate(renderer.bounds);
        }
        if (!initialized) return;
        GameObject target = new GameObject("LivonianBoundsCollider");
        target.transform.SetParent(instance.transform, false);
        target.transform.position = bounds.center;
        BoxCollider collider = target.AddComponent<BoxCollider>();
        collider.size = bounds.size;
    }

    private static void SetStatic(GameObject instance)
    {
        foreach (Transform child in instance.GetComponentsInChildren<Transform>(true))
            child.gameObject.isStatic = true;
    }
}
