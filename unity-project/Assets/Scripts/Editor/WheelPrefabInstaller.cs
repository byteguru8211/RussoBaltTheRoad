using UnityEditor;
using UnityEngine;

public static class WheelPrefabInstaller
{
    [MenuItem("RussoBalt/Install Wheel Designs")]
    public static void Install()
    {
        EnsureFolder("Assets/Resources/Wheels");
        Build("wheel_wire", "Wheel_WireSpoke_1912");
        Build("wheel_wood_sport", "Wheel_WoodenSport_1912");
        Build("wheel_steel_disc", "Wheel_SteelDisc_1912");
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Wheel design prefabs installed");
    }

    private static void Build(string id, string fileName)
    {
        string sourcePath = $"Assets/Resources/Wheels/{fileName}.fbx";
        string destination = $"Assets/Resources/Wheels/{id}.prefab";
        GameBuilderAssetUtility.ConfigureModelImporter(sourcePath, false);
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(sourcePath);
        if (source == null)
        {
            Debug.LogError($"Missing wheel FBX: {sourcePath}");
            return;
        }

        GameObject instance = UnityEngine.Object.Instantiate(source, Vector3.zero, Quaternion.identity);
        instance.name = fileName;
        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = CombinedBounds(renderers);
        float radius = Mathf.Max(bounds.size.y, bounds.size.z) * 0.5f;
        if (radius < 0.001f)
        {
            Debug.LogError($"Wheel {fileName} has invalid bounds");
            UnityEngine.Object.DestroyImmediate(instance);
            return;
        }

        instance.transform.localScale *= 1f / radius;
        bounds = CombinedBounds(renderers);
        instance.transform.localPosition = new Vector3(0f, -bounds.center.y, -bounds.center.z);
        GameBuilderAssetUtility.ConvertMaterials(instance, "Wheel");

        GameObject wrapper = new GameObject("WheelDesign_" + id);
        instance.transform.SetParent(wrapper.transform, true);
        wrapper.transform.localPosition = Vector3.zero;
        wrapper.transform.localRotation = Quaternion.identity;
        wrapper.transform.localScale = Vector3.one;
        foreach (Renderer renderer in renderers)
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        PrefabUtility.SaveAsPrefabAsset(wrapper, destination);
        UnityEngine.Object.DestroyImmediate(wrapper);
        Debug.Log($"Built wheel prefab {destination}");
    }

    private static Bounds CombinedBounds(Renderer[] renderers)
    {
        Bounds bounds = new Bounds(Vector3.zero, Vector3.zero);
        bool initialized = false;
        foreach (Renderer renderer in renderers)
        {
            if (!initialized)
            {
                bounds = renderer.bounds;
                initialized = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        return bounds;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path))
            return;
        string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
        string name = System.IO.Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, name);
    }
}
