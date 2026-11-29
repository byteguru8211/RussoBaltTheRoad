using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class PreRaceEngineInstaller
{
    private const string SourcePath = "Assets/Resources/PreRace/PreRace_EngineCutaway.fbx";
    private const string DestinationPath = "Assets/Resources/PreRace/PreRace_EngineCutaway.prefab";
    private const float NormalizedExtent = 1.65f;
    private const int TriangleBudget = 4000;

    [MenuItem("RussoBalt/Install Pre-Race Engine Cutaway")]
    public static void Install()
    {
        EnsureFolder("Assets/Resources/PreRace");
        AssetDatabase.ImportAsset(SourcePath, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
        if (source == null)
        {
            Debug.LogError($"Missing pre-race engine FBX: {SourcePath}. Run tools/build_prerace_engine_cutaway.py first.");
            return;
        }

        ModelImporter importer = AssetImporter.GetAtPath(SourcePath) as ModelImporter;
        if (importer == null)
        {
            Debug.LogError($"The engine cutaway asset is not a model: {SourcePath}");
            return;
        }
        importer.useFileScale = true;
        importer.globalScale = 1f;
        importer.importNormals = ModelImporterNormals.Import;
        importer.importTangents = ModelImporterTangents.CalculateMikk;
        importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        importer.animationType = ModelImporterAnimationType.None;
        importer.addCollider = false;
        importer.isReadable = true;
        importer.meshCompression = ModelImporterMeshCompression.Off;
        importer.preserveHierarchy = true;
        importer.importCameras = false;
        importer.importLights = false;
        importer.generateSecondaryUV = false;
        importer.SaveAndReimport();

        source = AssetDatabase.LoadAssetAtPath<GameObject>(SourcePath);
        GameObject instance = UnityEngine.Object.Instantiate(source);
        instance.name = "PreRace_EngineCutaway_Model";
        GameObject wrapper = new GameObject("PreRace_EngineCutaway");
        GameObject normalizer = new GameObject("NormalizedBounds");
        normalizer.transform.SetParent(wrapper.transform, false);
        instance.transform.SetParent(normalizer.transform, true);

        Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = CombinedBounds(renderers);
        float longestExtent = Mathf.Max(bounds.size.x, Mathf.Max(bounds.size.y, bounds.size.z));
        if (longestExtent < 0.0001f)
        {
            Debug.LogError("The engine cutaway has invalid bounds.");
            UnityEngine.Object.DestroyImmediate(wrapper);
            return;
        }

        // Keep an identity-oriented, bottom-centred wrapper. Runtime animation can then use
        // wrapper-local Y as up and Z as the inline-four cylinder axis on every imported FBX.
        normalizer.transform.localScale = Vector3.one * (NormalizedExtent / longestExtent);
        bounds = CombinedBounds(renderers);
        normalizer.transform.localPosition = new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
        wrapper.transform.localPosition = Vector3.zero;
        wrapper.transform.localRotation = Quaternion.identity;
        wrapper.transform.localScale = Vector3.one;

        RemovePhysics(instance);
        foreach (Renderer renderer in renderers)
        {
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }
        GameBuilderAssetUtility.ConvertMaterials(instance, "PreRaceEngine");

        string[] requiredNodes = { "Crank" };
        for (int i = 1; i <= 4; i++)
            requiredNodes = requiredNodes.Concat(new[] { $"Piston_{i}", $"Rod_{i}", $"CrankPin_{i}", $"WristPin_{i}" }).ToArray();
        HashSet<string> names = instance.GetComponentsInChildren<Transform>(true).Select(transform => transform.name).ToHashSet();
        string[] missingNodes = requiredNodes.Where(name => !names.Contains(name)).ToArray();
        if (missingNodes.Length > 0)
        {
            Debug.LogError($"Engine cutaway is missing required nodes: {string.Join(", ", missingNodes)}");
            UnityEngine.Object.DestroyImmediate(wrapper);
            return;
        }

        MeshFilter[] filters = instance.GetComponentsInChildren<MeshFilter>(true);
        int triangles = 0;
        List<string> invalidMeshes = new List<string>();
        foreach (MeshFilter filter in filters)
        {
            Mesh mesh = filter.sharedMesh;
            if (mesh == null)
            {
                invalidMeshes.Add(filter.name + " (missing mesh)");
                continue;
            }
            if (mesh.uv == null || mesh.uv.Length == 0) invalidMeshes.Add(filter.name + " (missing UVs)");
            triangles += mesh.triangles.Length / 3;
        }
        if (invalidMeshes.Count > 0 || triangles > TriangleBudget || triangles <= 0)
        {
            Debug.LogError($"Engine cutaway validation failed: {triangles} triangles; invalid meshes: {string.Join(", ", invalidMeshes)}");
            UnityEngine.Object.DestroyImmediate(wrapper);
            return;
        }

        bounds = CombinedBounds(renderers);
        GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(wrapper, DestinationPath);
        UnityEngine.Object.DestroyImmediate(wrapper);
        if (savedPrefab == null)
        {
            Debug.LogError($"Failed to save engine cutaway prefab: {DestinationPath}");
            return;
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"Installed {DestinationPath}: {triangles} triangles, normalized bounds {bounds.size:F3} m, {requiredNodes.Length} required motion nodes.");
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

    private static void RemovePhysics(GameObject root)
    {
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
            UnityEngine.Object.DestroyImmediate(collider);
        foreach (Rigidbody body in root.GetComponentsInChildren<Rigidbody>(true))
            UnityEngine.Object.DestroyImmediate(body);
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        string name = Path.GetFileName(path);
        AssetDatabase.CreateFolder(parent, name);
    }
}
