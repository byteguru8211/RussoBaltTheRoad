#if UNITY_EDITOR
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class VehicleReleaseFixup
{
    private sealed class Mount
    {
        public Vector3 axis;
        public float rimPitch;
        public float pivotTilt;
        public Vector3 chase;
        public Vector3 chaseLook;
        public Vector3 hood;
        public Vector3 hoodLook;
        public Vector3 cockpit;
        public Vector3 cockpitLook;
        public float orbit;
        public bool singleRightExhaust;
    }

    private static readonly Mount RussoBalt = new Mount
    {
        axis = new Vector3(0f, 0.777f, 0.630f), rimPitch = -50.9f, pivotTilt = 306.9f,
        chase = new Vector3(0f, 2.65f, -6.5f), chaseLook = new Vector3(0f, 0.95f, 2.1f),
        hood = new Vector3(0.31f, 1.58f, 0.62f), hoodLook = new Vector3(0.31f, 1.36f, 14f),
        cockpit = new Vector3(0.27f, 1.55f, 0.10f), cockpitLook = new Vector3(0.27f, 1.38f, 15f), orbit = 7.6f,
        singleRightExhaust = true
    };

    private static readonly Mount Benz = new Mount
    {
        axis = new Vector3(0f, 0.910f, 0.414f), rimPitch = -65.5f,
        chase = new Vector3(0f, 2.85f, -7.3f), chaseLook = new Vector3(0f, 1.0f, 2.2f),
        hood = new Vector3(-0.29f, 1.62f, 0.78f), hoodLook = new Vector3(-0.29f, 1.40f, 15f),
        cockpit = new Vector3(-0.33f, 1.58f, 0.05f), cockpitLook = new Vector3(-0.33f, 1.40f, 15f), orbit = 8.2f
    };

    private static readonly Mount Ford = new Mount
    {
        axis = new Vector3(0f, 0.674f, 0.739f), rimPitch = -42.3f,
        chase = new Vector3(0f, 2.45f, -5.9f), chaseLook = new Vector3(0f, 0.95f, 1.8f),
        hood = new Vector3(0.24f, 1.58f, 0.52f), hoodLook = new Vector3(0.24f, 1.36f, 13f),
        cockpit = new Vector3(0.20f, 1.62f, -0.05f), cockpitLook = new Vector3(0.20f, 1.42f, 14f), orbit = 6.8f
    };

    private static readonly Mount Fiat = new Mount
    {
        axis = new Vector3(0f, 0.910f, 0.414f), rimPitch = -65.5f,
        chase = new Vector3(0f, 2.95f, -7.7f), chaseLook = new Vector3(0f, 1.05f, 2.4f),
        hood = new Vector3(0.23f, 1.72f, 0.82f), hoodLook = new Vector3(0.23f, 1.48f, 16f),
        cockpit = new Vector3(0.19f, 1.66f, -0.12f), cockpitLook = new Vector3(0.19f, 1.46f, 16f), orbit = 8.5f
    };

    private static readonly Mount Mercedes = new Mount
    {
        axis = new Vector3(0f, 0.910f, 0.414f), rimPitch = -65.5f,
        chase = new Vector3(0f, 2.90f, -7.4f), chaseLook = new Vector3(0f, 1.02f, 2.2f),
        hood = new Vector3(0.27f, 1.70f, 0.74f), hoodLook = new Vector3(0.27f, 1.47f, 15f),
        cockpit = new Vector3(0.23f, 1.66f, -0.08f), cockpitLook = new Vector3(0.23f, 1.46f, 15f), orbit = 8.2f
    };

    [MenuItem("RussoBalt/Apply Vehicle Release Fixes")]
    public static void Apply()
    {
        AnimationClip seatedClip = DriverPrefabInstaller.FindDriveClip(DriverPrefabInstaller.DriverModelPath);
        if (seatedClip == null)
            Debug.LogWarning("Drive animation clip not found; static driver mode will keep the imported bind pose.");

        ApplyDriverPrefab("Assets/Resources/Characters/Driver_1912.prefab", seatedClip);
        ApplyVehicle("Assets/Resources/Vehicles/russo_balt_c24_55.prefab", RussoBalt, seatedClip);
        ApplyVehicle("Assets/Resources/Vehicles/benz_1912_racer_concept.prefab", Benz, seatedClip);
        ApplyVehicle("Assets/Resources/Vehicles/ford_model_t_1912.prefab", Ford, seatedClip);
        ApplyVehicle("Assets/Resources/Vehicles/fiat_s76_1910.prefab", Fiat, seatedClip);
        ApplyVehicle("Assets/Resources/Vehicles/mercedes_37_90_1912.prefab", Mercedes, seatedClip);
        ApplyVehicle("Assets/Resources/Vehicles/network_russo_balt.prefab", RussoBalt, seatedClip);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Vehicle release fixes applied");
    }

    public static void ApplyRussoBalt()
    {
        AnimationClip seatedClip = DriverPrefabInstaller.FindDriveClip(DriverPrefabInstaller.DriverModelPath);
        ApplyDriverPrefab("Assets/Resources/Characters/Driver_1912.prefab", seatedClip);
        ApplyVehicle("Assets/Resources/Vehicles/russo_balt_c24_55.prefab", RussoBalt, seatedClip);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("RussoBalt vehicle release fixes applied");
    }

    private static void ApplyDriverPrefab(string path, AnimationClip seatedClip)
    {
        if (!File.Exists(path)) return;
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        DriverRigController[] controllers = root.GetComponentsInChildren<DriverRigController>(true);
        foreach (DriverRigController controller in controllers) ConfigureDriver(controller, root.transform, seatedClip);
        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static void ApplyVehicle(string path, Mount mount, AnimationClip seatedClip)
    {
        if (!File.Exists(path)) return;
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        VehicleController1912 controller = root.GetComponent<VehicleController1912>();
        if (controller != null)
        {
            controller.frontLeftSteerVisual = FindWheel(root.transform, true, true, true);
            controller.frontRightSteerVisual = FindWheel(root.transform, true, false, true);
            controller.frontLeftSpinVisual = FindWheel(root.transform, true, true, false);
            controller.frontRightSpinVisual = FindWheel(root.transform, true, false, false);
            controller.rearLeftSpinVisual = FindWheel(root.transform, false, true, false);
            controller.rearRightSpinVisual = FindWheel(root.transform, false, false, false);
            controller.steeringWheelAxis = mount.axis;
            controller.cameraChasePosition = mount.chase;
            controller.cameraChaseLookAt = mount.chaseLook;
            controller.cameraHoodPosition = mount.hood;
            controller.cameraHoodLookAt = mount.hoodLook;
            controller.cameraCockpitPosition = mount.cockpit;
            controller.cameraCockpitLookAt = mount.cockpitLook;
            controller.cameraOrbitDistance = mount.orbit;
            controller.engineRunning = true;
            controller.handCrankTimer = 0f;
            controller.rpm = controller.idleRpm;
            controller.temperature = 72f;

            if (path.IndexOf("russo_balt_c24_55", System.StringComparison.OrdinalIgnoreCase) >= 0
                || path.IndexOf("network_russo_balt", System.StringComparison.OrdinalIgnoreCase) >= 0)
                GiveRussoBaltRearWheelsSillClearance(root.transform, controller);

            Transform primarySteering = null;
            foreach (Transform steering in root.GetComponentsInChildren<Transform>(true))
            {
                if (steering.name.IndexOf("SteeringWheel_Pivot", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (primarySteering == null) primarySteering = steering;
                if (mount.pivotTilt != 0f)
                    steering.localRotation = Quaternion.Euler(mount.pivotTilt, 180f, 180f);
                Transform rim = FindContains(steering, "Rim");
                if (rim == null) rim = FindContains(steering, "SteeringWheel");
                if (rim == null || rim == steering) continue;
                // Keep the authored pivot tilt: the Blender wheel plane already matches the cockpit.
                // Only the spin axis is release-critical, and it is derived from the rim below.
            }
            if (primarySteering != null)
            {
                Transform rim = FindContains(primarySteering, "Rim");
                if (rim != null)
                {
                    Vector3 localAxis = primarySteering.InverseTransformDirection(rim.forward);
                    if (localAxis.sqrMagnitude > 0.0001f)
                    {
                        localAxis.Normalize();
                        if (Vector3.Dot(localAxis, mount.axis) < 0f)
                            localAxis = -localAxis;
                        controller.steeringWheelAxis = localAxis;
                    }
                }
                controller.steeringWheelVisual = primarySteering;
            }
        }

        DriverRigController[] drivers = root.GetComponentsInChildren<DriverRigController>(true);
        foreach (DriverRigController driver in drivers)
        {
            ConfigureDriver(driver, root.transform, seatedClip);
            FitSteeringWheelToDriver(driver);
        }
        EnsureGearControl(root.transform, drivers.FirstOrDefault());
        AimWheelMountedGearArm(drivers.FirstOrDefault());

        VehicleEffects1912 effects = root.GetComponent<VehicleEffects1912>();
        if (effects != null)
        {
            BoxCollider hull = root.GetComponent<BoxCollider>();
            float length = hull != null ? hull.size.z : 4.2f;
            float rear = -length * 0.43f;
            float rearAxle = controller != null && controller.rearLeft != null ? controller.rearLeft.transform.localPosition.z : rear;
            effects.dustSocket = EnsureSocket(root.transform, "DustTrail", new Vector3(0f, 0.16f, rearAxle));
            effects.leftHeadlampSocket = EnsureSocket(root.transform, "Headlamp_Left", new Vector3(-0.52f, 0.78f, length * 0.44f));
            effects.rightHeadlampSocket = EnsureSocket(root.transform, "Headlamp_Right", new Vector3(0.52f, 0.78f, length * 0.44f));

            if (mount.singleRightExhaust)
            {
                effects.leftExhaustSocket = null;
                Transform legacyLeft = FindContains(root.transform, "ExhaustSmoke_Left");
                if (legacyLeft != null)
                    Object.DestroyImmediate(legacyLeft.gameObject);
                effects.rightExhaustSocket = EnsureSocket(root.transform, "ExhaustSmoke_Right", new Vector3(0.70f, 0.35f, rear));
            }
            else
            {
                effects.leftExhaustSocket = EnsureSocket(root.transform, "ExhaustSmoke_Left", new Vector3(-0.40f, 0.38f, rear));
                effects.rightExhaustSocket = EnsureSocket(root.transform, "ExhaustSmoke_Right", new Vector3(0.40f, 0.38f, rear));
            }
        }

        PrefabUtility.SaveAsPrefabAsset(root, path);
        PrefabUtility.UnloadPrefabContents(root);
    }

    private static AnimationClip FindCharacterClip(string suffix)
    {
        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(DriverPrefabInstaller.DriverModelPath))
            if (asset is AnimationClip clip && clip.name.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase))
                return clip;
        return null;
    }

    private static void ConfigureDriver(DriverRigController driver, Transform root, AnimationClip seatedClip)
    {
        // Keep authored reach, hand-selection and IK fields intact; only fill missing release bindings.
        driver.staticSeatedPose = true;
        if (driver.idleClip == null)
            driver.idleClip = FindCharacterClip("Rig_Idle");
        if (driver.walkClip == null)
            driver.walkClip = FindCharacterClip("Rig_Walk");
        if (driver.idleClip == null)
            Debug.LogWarning("Driver idle clip not found; the roadside repair scene stays camera-only.");
        driver.leftGripLocal = new Vector3(-0.18f, 0f, 0f);
        driver.rightGripLocal = new Vector3(0.18f, 0f, 0f);
        if (driver.seatedClip == null && seatedClip != null)
            driver.seatedClip = seatedClip;
        driver.useSeatAnchor = true;
        driver.hideHeadInCockpit = false;
        if (driver.head == null)
            driver.head = FindContains(driver.transform, "Head");
        if (!DriverRigController.IsHeadSpecificRenderer(driver.head, driver.headRenderer))
            driver.headRenderer = DriverRigController.FindHeadSpecificRenderer(driver.head);
        if (driver.vehicle == null) driver.vehicle = root.GetComponent<VehicleController1912>();
        if (driver.seatAnchor == null) driver.seatAnchor = FindContains(root, "RB_DriverSeat");
        DriverPrefabInstaller.BindVehicleAnchors(driver, root.gameObject);
    }

    private static void FitSteeringWheelToDriver(DriverRigController driver)
    {
        if (driver == null)
            return;
        driver.Rebind();
        if (driver == null || driver.steeringWheel == null || driver.leftUpperArm == null || driver.rightUpperArm == null
            || driver.leftForearm == null || driver.rightForearm == null || driver.leftHand == null || driver.rightHand == null)
        {
            Debug.LogWarning($"Steering fit skipped for {(driver != null ? driver.name : "null driver")}: missing rig bindings");
            return;
        }
        for (int attempt = 0; attempt < 10; attempt++)
        {
            if (!driver.TryGetSteeringTargets(out Vector3 leftTarget, out Vector3 rightTarget))
            {
                Debug.LogWarning($"Steering fit skipped for {driver.name}: no steering targets");
                break;
            }
            float leftChain = Vector3.Distance(driver.leftUpperArm.position, driver.leftForearm.position)
                + Vector3.Distance(driver.leftForearm.position, driver.leftHand.position);
            float rightChain = Vector3.Distance(driver.rightUpperArm.position, driver.rightForearm.position)
                + Vector3.Distance(driver.rightForearm.position, driver.rightHand.position);
            float leftExcess = Vector3.Distance(driver.leftUpperArm.position, leftTarget) - (leftChain - 0.025f);
            float rightExcess = Vector3.Distance(driver.rightUpperArm.position, rightTarget) - (rightChain - 0.025f);
            float excess = Mathf.Max(leftExcess, rightExcess);
            if (excess <= 0f)
                break;
            Vector3 shoulderMidpoint = (driver.leftUpperArm.position + driver.rightUpperArm.position) * 0.5f;
            Vector3 direction = shoulderMidpoint - driver.steeringWheel.position;
            if (direction.sqrMagnitude < 0.0001f)
                break;
            driver.steeringWheel.position += direction.normalized * Mathf.Min(excess + 0.005f, 0.05f);
        }
        driver.Rebind();
    }

    private static void EnsureGearControl(Transform root, DriverRigController driver)
    {
        Transform lever = FindContains(root, "GearLever_Pivot");
        Transform seat = driver != null && driver.seatAnchor != null
            ? driver.seatAnchor
            : FindContains(root, "DriverSeat");
        if (lever == null)
        {
            Vector3 basePosition = seat != null
                ? seat.localPosition + new Vector3(-Mathf.Sign(seat.localPosition.x) * 0.16f, 0.50f, 0.20f)
                : new Vector3(0f, 0.95f, 0.20f);
            GameObject pivot = new GameObject("GearLever_Pivot");
            pivot.transform.SetParent(root, false);
            pivot.transform.localPosition = basePosition;
            pivot.transform.localRotation = Quaternion.identity;
            lever = pivot.transform;
        }

        // Keep a floor shifter in the transmission tunnel between the seats. The previous
        // shoulder reach correction pulled it toward the nearest arm, sometimes onto the
        // passenger side; the seated hand pose can handle the remaining reach naturally.
        bool wheelMounted = false;
        for (Transform ancestor = lever.parent; ancestor != null && ancestor != root; ancestor = ancestor.parent)
            if (ancestor.name.IndexOf("SteeringWheel", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                wheelMounted = true;
                break;
            }
        if (!wheelMounted && seat != null)
        {
            float driverSide = Mathf.Sign(seat.localPosition.x);
            if (Mathf.Abs(driverSide) < 0.1f && driver != null && driver.steeringWheel != null)
                driverSide = Mathf.Sign(driver.steeringWheel.localPosition.x);
            if (Mathf.Abs(driverSide) < 0.1f) driverSide = 1f;
            Vector3 tunnelPosition = seat.localPosition + new Vector3(-driverSide * 0.16f, 0.50f, 0.20f);
            foreach (Transform candidate in root.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name.IndexOf("GearLever_Pivot", System.StringComparison.OrdinalIgnoreCase) < 0)
                    continue;
                bool candidateOnWheel = false;
                for (Transform ancestor = candidate.parent; ancestor != null && ancestor != root; ancestor = ancestor.parent)
                    if (ancestor.name.IndexOf("SteeringWheel", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        candidateOnWheel = true;
                        break;
                    }
                if (!candidateOnWheel)
                {
                    Transform parent = candidate.parent != null ? candidate.parent : root;
                    candidate.localPosition = parent.InverseTransformPoint(root.TransformPoint(tunnelPosition));
                }
            }
        }

        bool hasGrip = false;
        foreach (Transform child in lever.GetComponentsInChildren<Transform>(true))
        {
            if (child.name.IndexOf("GearKnob", System.StringComparison.OrdinalIgnoreCase) >= 0
                || string.Equals(child.name, "GearGrip", System.StringComparison.OrdinalIgnoreCase))
            {
                hasGrip = true;
                break;
            }
        }
        if (!hasGrip)
        {
            GameObject grip = new GameObject("GearGrip");
            grip.transform.SetParent(lever, false);
            grip.transform.localPosition = new Vector3(0f, 0.26f, -0.17f);
            grip.transform.localRotation = Quaternion.identity;
        }

    }

    private static void GiveRussoBaltRearWheelsSillClearance(Transform root, VehicleController1912 controller)
    {
        // The narrow rear running board sits close to the tire shoulder. Move both rear
        // wheel centers outward by 5 cm in every rendered LOD and keep the physics wheels aligned.
        foreach (Transform wheel in root.GetComponentsInChildren<Transform>(true))
        {
            string name = wheel.name;
            if (name.IndexOf("wheel_", System.StringComparison.OrdinalIgnoreCase) < 0
                || name.IndexOf("spare", System.StringComparison.OrdinalIgnoreCase) >= 0
                || !name.EndsWith("_spin", System.StringComparison.OrdinalIgnoreCase))
                continue;
            Vector3 local = root.InverseTransformPoint(wheel.position);
            if (local.z >= 0f) continue;
            float sign = Mathf.Sign(local.x);
            if (Mathf.Abs(sign) < 0.1f) continue;
            local.x = sign * Mathf.Max(Mathf.Abs(local.x), 0.7325f);
            Transform parent = wheel.parent != null ? wheel.parent : root;
            wheel.localPosition = parent.InverseTransformPoint(root.TransformPoint(local));
        }
        foreach (WheelCollider collider in new[] { controller.rearLeft, controller.rearRight })
        {
            if (collider == null) continue;
            Vector3 local = root.InverseTransformPoint(collider.transform.position);
            float sign = Mathf.Sign(local.x);
            if (Mathf.Abs(sign) < 0.1f) continue;
            local.x = sign * Mathf.Max(Mathf.Abs(local.x), 0.7325f);
            Transform parent = collider.transform.parent != null ? collider.transform.parent : root;
            collider.transform.localPosition = parent.InverseTransformPoint(root.TransformPoint(local));
        }
    }

    // A wheel-mounted shift stalk has to sit under the driver's right hand; the Blender part is
    // modelled straight out of the clamp, so the release pass aims the arm at the palm.
    private static void AimWheelMountedGearArm(DriverRigController driver)
    {
        if (driver == null)
            return;
        driver.Rebind();
        Transform lever = driver.gearLever;
        if (lever == null || driver.rightHand == null)
            return;
        Transform arm = FindContains(lever, "GearLever_Arm");
        if (arm == null)
            return;
        bool wheelMounted = false;
        for (Transform ancestor = lever.parent; ancestor != null; ancestor = ancestor.parent)
        {
            if (ancestor.name.IndexOf("SteeringWheel", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                wheelMounted = true;
                break;
            }
        }
        if (!wheelMounted)
            return;
        Transform knob = FindContains(arm, "GearKnob");
        Vector3 rod = (knob != null ? knob.position : arm.position + arm.forward * 0.18f) - arm.position;
        if (rod.sqrMagnitude < 0.0004f)
            return;
        Vector3 target = driver.rightHand.position + driver.rightHand.forward * 0.03f;
        if (driver.steeringWheel != null)
        {
            Vector3 outward = driver.rightHand.position - driver.steeringWheel.position;
            if (outward.sqrMagnitude > 0.0004f)
                target += outward.normalized * 0.12f;
        }
        Vector3 direction = target - arm.position;
        if (direction.sqrMagnitude < 0.0004f)
            return;
        arm.rotation = Quaternion.FromToRotation(rod.normalized, direction.normalized) * arm.rotation;
    }

    private static Transform FindWheel(Transform root, bool front, bool left, bool steer)
    {
        string suffix = steer ? "_steer" : "_spin";
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            string name = child.name;
            if (name.IndexOf("wheel_", System.StringComparison.OrdinalIgnoreCase) < 0
                || name.IndexOf("spare", System.StringComparison.OrdinalIgnoreCase) >= 0
                || !name.EndsWith(suffix, System.StringComparison.OrdinalIgnoreCase))
                continue;
            Vector3 local = root.InverseTransformPoint(child.position);
            if ((local.z >= 0f) == front && (local.x < 0f) == left) return child;
        }
        return null;
    }

    private static Transform EnsureSocket(Transform root, string name, Vector3 position)
    {
        Transform existing = FindContains(root, name);
        if (existing != null) return existing;
        GameObject socket = new GameObject(name);
        socket.transform.SetParent(root, false);
        socket.transform.localPosition = position;
        return socket.transform;
    }

    private static Transform FindContains(Transform root, string namePart)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
            if (child.name.Contains(namePart)) return child;
        return null;
    }
}
#endif
