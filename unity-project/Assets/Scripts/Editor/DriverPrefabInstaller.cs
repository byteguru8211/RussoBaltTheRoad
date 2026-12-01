#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

public static class DriverPrefabInstaller
{
    internal const string DriverModelPath = "Assets/GameAssets/Characters/Driver_1912.fbx";
    private const string DriverPrefabPath = "Assets/Resources/Characters/Driver_1912.prefab";

    [MenuItem("RussoBalt/Install Detailed Driver")]
    public static void InstallDetailedDriver()
    {
        InstallDriver(null);
    }

    public static void InstallRussoBaltDriver()
    {
        InstallDriver("Assets/Resources/Vehicles/russo_balt_c24_55.prefab");
    }

    private static void InstallDriver(string onlyVehiclePath)
    {
        AssetDatabase.Refresh();
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(DriverModelPath);
        if (model == null)
        {
            Debug.LogError("Driver model not found: " + DriverModelPath);
            return;
        }

        AnimationClip seatedClip = FindDriveClip(DriverModelPath);
        if (seatedClip == null)
            Debug.LogWarning("Drive animation clip not found in " + DriverModelPath);

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        instance.name = "Driver_1912";
        Animator animator = instance.GetComponent<Animator>();
        if (animator == null)
            animator = instance.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        Transform rig = FindTransform(instance.transform, "CHR_Driver_1912_Rig");
        GameObject controllerOwner = rig != null ? rig.gameObject : instance;
        DriverRigController controller = controllerOwner.GetComponent<DriverRigController>();
        if (controller == null)
            controller = controllerOwner.AddComponent<DriverRigController>();
        controller.rigRoot = rig;
        controller.animator = animator;
        controller.staticSeatedPose = true;
        if (controller.seatedClip == null)
            controller.seatedClip = seatedClip;
        controller.head = FindTransform(instance.transform, "Head");
        controller.headRenderer = DriverRigController.FindHeadSpecificRenderer(controller.head);
        controller.hideHeadInCockpit = false;
        controller.useSeatAnchor = true;

        Directory.CreateDirectory(Path.GetDirectoryName(DriverPrefabPath));
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, DriverPrefabPath);
        Object.DestroyImmediate(instance);
        if (prefab == null)
        {
            Debug.LogError("Failed to save driver prefab");
            return;
        }

        CreateCharacterPrefab("Assets/GameAssets/Characters/Mechanic_1912.fbx", "Assets/Resources/Characters/Mechanic_1912.prefab", "Mechanic_1912");
        CreateCharacterPrefab("Assets/GameAssets/Characters/Lady_1912.fbx", "Assets/Resources/Characters/Lady_1912.prefab", "Lady_1912");

        string[] vehicles =
        {
            "Assets/Resources/Vehicles/russo_balt_c24_55.prefab",
            "Assets/Resources/Vehicles/fiat_s76_1910.prefab",
            "Assets/Resources/Vehicles/ford_model_t_1912.prefab",
            "Assets/Resources/Vehicles/mercedes_37_90_1912.prefab",
            "Assets/Resources/Vehicles/benz_1912_racer_concept.prefab",
            "Assets/Resources/Vehicles/network_russo_balt.prefab"
        };

        foreach (string path in vehicles)
        {
            if (onlyVehiclePath != null && path != onlyVehiclePath)
                continue;
            if (!File.Exists(path))
                continue;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            if (root == null)
                continue;
            Vector3 preservedDriverScale = Vector3.zero;
            float driverScale = 0.72f;
            Transform previousDriver = FindTransform(root.transform, "Driver_1912");
            if (previousDriver != null)
            {
                preservedDriverScale = previousDriver.localScale;
                if (DriverRigController.IsFiniteScale(preservedDriverScale))
                    driverScale = preservedDriverScale.y;
            }
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Transform child = root.transform.GetChild(i);
                if (child.name.StartsWith("Driver_1912"))
                    Object.DestroyImmediate(child.gameObject);
            }

            Transform steering = FindTransform(root.transform, "SteeringWheel_Pivot");
            Vector3 seat = steering != null
                ? root.transform.InverseTransformPoint(steering.position) + new Vector3(-0.04f, -0.72f - 0.9f * driverScale, -0.42f)
                : new Vector3(0.12f, 0.42f - 0.9f * driverScale, -0.72f);
            GameObject driver = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            driver.name = "Driver_1912";
            driver.transform.SetParent(root.transform, false);
            // Reinstall preserves the vehicle's authored driver scale; a missing driver uses the established 0.72 vehicle scale.
            if (DriverRigController.IsFiniteScale(preservedDriverScale))
                driver.transform.localScale = preservedDriverScale;
            else
                driver.transform.localScale = new Vector3(0.72f, 0.72f, 0.72f);
            Transform existingSeat = FindTransform(root.transform, "RB_DriverSeat");
            if (existingSeat == null)
            {
                GameObject seatObject = new GameObject("RB_DriverSeat");
                seatObject.transform.SetParent(root.transform, false);
                seatObject.transform.localPosition = seat;
                seatObject.transform.localRotation = Quaternion.identity;
                existingSeat = seatObject.transform;
            }
            driver.transform.localPosition = existingSeat.localPosition;
            driver.transform.localRotation = existingSeat.localRotation;
            DriverRigController driverController = driver.GetComponentInChildren<DriverRigController>();
            if (driverController != null)
            {
                driverController.seatAnchor = existingSeat;
                driverController.useSeatAnchor = true;
                BindVehicleAnchors(driverController, root);
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
            PrefabUtility.UnloadPrefabContents(root);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Detailed driver installed in vehicle prefabs");
    }

    internal static void BindVehicleAnchors(DriverRigController driver, GameObject root)
    {
        if (driver == null || root == null)
            return;
        VehicleController1912 vehicle = root.GetComponent<VehicleController1912>();
        if (driver.vehicle == null)
            driver.vehicle = vehicle;
        if (driver.steeringWheel == null)
            driver.steeringWheel = FindTransform(root.transform, "SteeringWheel_Pivot") ?? vehicle?.steeringWheelVisual;
        if (driver.steeringWheelRim == null && driver.steeringWheel != null)
        {
            driver.steeringWheelRim = FindTransform(driver.steeringWheel, "Rim");
            if (driver.steeringWheelRim == null)
            {
                foreach (Transform child in driver.steeringWheel.GetComponentsInChildren<Transform>(true))
                {
                    if (child == driver.steeringWheel) continue;
                    if (child.name.IndexOf("SteeringWheel", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        driver.steeringWheelRim = child;
                        break;
                    }
                }
            }
        }
        if (driver.gearLever == null)
            driver.gearLever = FindTransform(root.transform, "GearLever_Pivot");
        if (driver.gearGrip == null)
            driver.gearGrip = FindGearGrip(driver.gearLever);
    }

    private static Transform FindGearGrip(Transform gearLever)
    {
        if (gearLever == null)
            return null;
        Transform[] children = gearLever.GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            if (child.name.IndexOf("GearKnob", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return child;
        }
        foreach (Transform child in children)
        {
            if (child.name.IndexOf("Knob", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return child;
        }
        foreach (Transform child in children)
        {
            if (string.Equals(child.name, "GearGrip", System.StringComparison.OrdinalIgnoreCase))
                return child;
        }
        return null;
    }

    internal static AnimationClip FindDriveClip(string modelPath)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath(modelPath);
        AnimationClip namedDrive = null;
        AnimationClip rigDrive = null;
        AnimationClip anyDrive = null;
        foreach (Object asset in assets)
        {
            if (!(asset is AnimationClip clip))
                continue;
            if (string.Equals(clip.name, "Drive", System.StringComparison.OrdinalIgnoreCase))
                namedDrive = clip;
            if (!clip.name.EndsWith("Drive", System.StringComparison.OrdinalIgnoreCase))
                continue;
            if (anyDrive == null) anyDrive = clip;
            if (clip.name.IndexOf("Rig", System.StringComparison.OrdinalIgnoreCase) >= 0)
                rigDrive = clip;
        }
        // FBX exports can contain both root and armature takes; only the armature take moves bones.
        return rigDrive ?? namedDrive ?? anyDrive;
    }

    private static void CreateCharacterPrefab(string modelPath, string prefabPath, string objectName)
    {
        GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (model == null)
            return;
        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(model);
        instance.name = objectName;
        Animator animator = instance.GetComponent<Animator>();
        if (animator == null)
            animator = instance.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        Directory.CreateDirectory(Path.GetDirectoryName(prefabPath));
        PrefabUtility.SaveAsPrefabAsset(instance, prefabPath);
        Object.DestroyImmediate(instance);
    }

    private static Transform FindTransform(Transform root, string namePart)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child.name.Contains(namePart))
                return child;
        return null;
    }
}
#endif
