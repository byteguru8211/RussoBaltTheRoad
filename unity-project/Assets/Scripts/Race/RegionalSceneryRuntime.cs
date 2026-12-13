using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class RegionalSceneryRuntime
{
    public static GameObject Instantiate(string assetName, Transform parent, Vector3 position, Quaternion rotation, float scale = 1f)
    {
        GameObject prefab = Resources.Load<GameObject>("Environment/RegionalKit/" + assetName);
        if (prefab == null) return null;
        Quaternion importedRotation = prefab.transform.rotation;
        GameObject instance = Object.Instantiate(prefab, position, rotation * importedRotation, parent);
        instance.name = assetName;
        instance.transform.localScale = prefab.transform.localScale * scale;
        ConfigureLods(instance, assetName);
        if (assetName == "Prop_Alpine_Cliff_01")
        {
            // The authored snow caps are thin sheets. At the 100x import scale they read as
            // giant white walls beside the road, so the cliff keeps its rock faces only. The
            // stock rock is also too pale and turns white in direct sun, so it gets a darker tint.
            // This runs after the LOD setup so the LOD1 copy gets the same treatment.
            Material rock = AlpineRockMaterial();
            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (renderer.name.StartsWith("Cliff_SnowCap_")) { renderer.enabled = false; continue; }
                if (renderer.name.StartsWith("Cliff_Mass_")) renderer.sharedMaterial = rock;
            }
        }
        ConfigureColliders(instance, assetName);
        return instance;
    }

    private static Material alpineRock;

    private static Material AlpineRockMaterial()
    {
        if (alpineRock != null) return alpineRock;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) return null;
        alpineRock = new Material(shader) { name = "AlpineRockDark" };
        alpineRock.SetColor("_BaseColor", new Color(0.33f, 0.32f, 0.30f));
        alpineRock.SetFloat("_Smoothness", 0.1f);
        return alpineRock;
    }

    private static void ConfigureLods(GameObject instance, string assetName)
    {
        if (instance.GetComponent<LODGroup>() != null) return;
        GameObject lodPrefab = Resources.Load<GameObject>("Environment/RegionalKit/" + assetName + "_LOD1");
        if (lodPrefab == null) return;
        GameObject lodInstance = Object.Instantiate(lodPrefab, instance.transform.position, instance.transform.rotation, instance.transform);
        lodInstance.name = "LOD1";
        lodInstance.transform.localPosition = Vector3.zero;
        lodInstance.transform.localRotation = Quaternion.identity;
        lodInstance.transform.localScale = Vector3.one;
        Renderer[] high = instance.GetComponentsInChildren<MeshRenderer>(true)
            .Where(renderer => !renderer.transform.IsChildOf(lodInstance.transform)).ToArray();
        Renderer[] low = lodInstance.GetComponentsInChildren<MeshRenderer>(true);
        if (high.Length == 0 || low.Length == 0)
        {
            Object.Destroy(lodInstance);
            return;
        }
        LODGroup group = instance.AddComponent<LODGroup>();
        group.SetLODs(new[]
        {
            new LOD(0.32f, high),
            new LOD(0.08f, low),
            new LOD(0.01f, System.Array.Empty<Renderer>())
        });
        group.RecalculateBounds();
    }

    private static void ConfigureColliders(GameObject instance, string assetName)
    {
        HashSet<MeshRenderer> collisionRenderers = new HashSet<MeshRenderer>(TrackSceneryBuilder.GetCollisionRenderers(instance));
        if (assetName.StartsWith("Building_") || assetName == "Prop_Race_Grandstand_01" || assetName == "Prop_Roadside_Shrine_01")
        {
            AddBoundsCollider(instance, collisionRenderers);
            return;
        }
        if (assetName == "Prop_Alpine_Cliff_01")
        {
            foreach (Transform child in instance.transform)
            {
                if (child.name.StartsWith("Cliff_Mass_")) AddBoundsCollider(child.gameObject, collisionRenderers);
            }
            return;
        }
        if (assetName == "Prop_Mediterranean_Cypress_01")
        {
            Transform trunk = instance.transform.Find("Cypress_Trunk");
            if (trunk != null) AddBoundsCollider(trunk.gameObject, collisionRenderers);
            return;
        }
        if (assetName == "Prop_Stone_Bridge_01")
        {
            foreach (Transform child in instance.transform)
            {
                if (child.name.StartsWith("Bridge_Pier_") || child.name == "Bridge_Deck")
                    AddBoundsCollider(child.gameObject, collisionRenderers);
            }
        }
    }

    private static void AddBoundsCollider(GameObject target, HashSet<MeshRenderer> collisionRenderers)
    {
        if (target == null) return;
        List<MeshRenderer> renderers = new List<MeshRenderer>();
        foreach (MeshRenderer renderer in target.GetComponentsInChildren<MeshRenderer>(true))
            if (collisionRenderers.Contains(renderer)) renderers.Add(renderer);
        TrackSceneryBuilder.AddBoundsCollider(target, renderers);
    }
}
