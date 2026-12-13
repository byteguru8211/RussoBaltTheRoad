using UnityEditor;
using UnityEngine;

/// <summary>
/// Puts the Russo-Balt cockpit controls where the driver actually sits.
/// The LOD0 steering wheel was baked 10 cm ahead of the steering column, and the gear lever
/// stood outside the driver's seat on the running-board side. Both are pure transform fixes,
/// so they are applied to the prefab instead of rebuilding the whole car.
/// </summary>
public static class VehicleCockpitFixup
{
    private const string VehiclePrefab = "Assets/Resources/Vehicles/russo_balt_c24_55.prefab";
    private const string NetworkPrefab = "Assets/Resources/Vehicles/network_russo_balt.prefab";

    // The steering column ends here in every LOD; LOD1 and LOD2 already agree with it.
    private static readonly Vector3 SteeringWheelWorld = new Vector3(0.310f, 1.140f, -0.300f);
    // Between the seats, on the driver's side of the tunnel, within easy reach of his left hand.
    private static readonly Vector3 GearLeverLocal = new Vector3(0.10f, 0.45f, -0.55f);

    [MenuItem("RussoBalt/Fix Cockpit Layout")]
    public static void FixCockpitLayout()
    {
        FixPrefab(VehiclePrefab);
        FixPrefab(NetworkPrefab);
        AssetDatabase.SaveAssets();
        Debug.Log("VehicleCockpitFixup: steering wheel aligned with the column, gear lever moved beside the driver.");
    }

    private static void FixPrefab(string path)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        if (root == null)
            return;
        try
        {
            int wheels = 0;
            int levers = 0;
            foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            {
                if (transform.name == "RB_SteeringWheel_Pivot")
                {
                    transform.position = SteeringWheelWorld;
                    wheels++;
                }
                else if (transform.name == "RB_GearLever_Pivot")
                {
                    transform.localPosition = GearLeverLocal;
                    levers++;
                }
            }
            if (wheels > 0 || levers > 0)
                PrefabUtility.SaveAsPrefabAsset(root, path);
            Debug.Log($"VehicleCockpitFixup: {path} -> {wheels} steering pivots, {levers} gear levers.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
