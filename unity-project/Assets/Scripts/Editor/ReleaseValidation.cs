using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class ReleaseValidation
{
    [MenuItem("RussoBalt/Validate v0.9 Content")]
    private static void ValidateMenu() => Run();

    public static string Run()
    {
        var report = new StringBuilder();
        var errors = new List<string>();
        var warnings = new List<string>();

        TrackData[] tracks = Resources.LoadAll<TrackData>("Tracks");
        var lengthBands = new HashSet<int>();
        report.AppendLine($"Tracks: {tracks.Length}");
        if (tracks.Length < 8) errors.Add("Expected at least eight tracks.");
        foreach (TrackData track in tracks)
        {
            if (track == null || track.waypoints == null || track.waypoints.Length < 4)
            {
                errors.Add($"{track?.name}: invalid waypoints.");
                continue;
            }
            try
            {
                TrackRoute route = new TrackRoute(track);
                string validation = route.Validate(track.roadWidth, 6f);
                if (!string.IsNullOrWhiteSpace(validation))
                    warnings.Add($"{track.id}: {validation.Trim()}");
                lengthBands.Add(Mathf.RoundToInt(route.Length / 50f));
                float minimumTimeLimit = route.Length * Mathf.Max(1, track.laps) / 5f;
                if (track.timeLimit < minimumTimeLimit)
                    errors.Add($"{track.id}: time limit {track.timeLimit:F0}s is too short for {route.Length * Mathf.Max(1, track.laps):F0}m.");
                report.AppendLine($"  {track.id}: {route.Length:F1} m, width {track.roadWidth:F1} m, AI {track.aiCount}, limit {track.timeLimit:F0}s");
            }
            catch (Exception exception)
            {
                errors.Add($"{track.id}: {exception.Message}");
            }
        }

        if (lengthBands.Count < 5) errors.Add("Tracks should have at least five distinct distance bands.");
        ValidateCheckpointFrames(tracks, errors, report);
        string graphicsSettings = File.ReadAllText(Path.Combine(Application.dataPath, "../ProjectSettings/GraphicsSettings.asset"));
        if (graphicsSettings.Contains("m_FogStripping: 0")
            || !graphicsSettings.Contains("m_FogKeepLinear: 1")
            || !graphicsSettings.Contains("m_FogKeepExp: 1")
            || !graphicsSettings.Contains("m_FogKeepExp2: 1"))
            errors.Add("Fog shader variants are not retained for standalone builds.");
        if (!Enum.IsDefined(typeof(WeatherPreset), WeatherPreset.Fog)) errors.Add("Fog weather preset is missing.");
        GameObject driverPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Characters/Driver_1912.prefab");
        DriverRigController driverController = driverPrefab != null ? driverPrefab.GetComponentInChildren<DriverRigController>(true) : null;
        if (driverController == null || !driverController.staticSeatedPose || driverController.seatedClip == null)
            errors.Add("Driver prefab must use a static authored Drive baseline; arms remain runtime-posed.");
        if (driverPrefab != null)
            ValidateFiniteTransforms(driverPrefab.transform, driverPrefab.name, errors);
        if (driverController != null)
        {
            if (!driverController.autoShiftHand)
                errors.Add("Driver prefab must enable automatic nearest-shoulder shift-hand selection.");
            if (!Enum.IsDefined(typeof(ShiftHand), driverController.shiftHand))
                errors.Add("Driver prefab has an invalid shift-hand preference.");
            ValidateDriverFields(driverController, errors);
        }
        if (driverController != null && driverController.hideHeadInCockpit && driverController.headRenderer != null)
        {
            Transform head = driverController.head;
            if (head == null && driverPrefab != null)
                head = driverPrefab.GetComponentsInChildren<Transform>(true)
                    .FirstOrDefault(transform => transform.name.EndsWith("Head", StringComparison.OrdinalIgnoreCase));
            if (!DriverRigController.IsHeadSpecificRenderer(head, driverController.headRenderer))
                errors.Add("Driver cockpit head hiding must target a head-only renderer, never a joined whole-body renderer.");
        }

        ProfileData defaultProfile = new ProfileData();
        if (defaultProfile.nitroVehicles != null && defaultProfile.nitroVehicles.Count != 0)
            errors.Add("New profiles must not grant nitro.");
        if (defaultProfile.unlockedWheels == null || !defaultProfile.unlockedWheels.Contains("stock"))
            errors.Add("New profiles must own the stock wheel.");
        foreach (WheelCatalog.WheelInfo wheel in WheelCatalog.All)
        {
            if (wheel.id == "stock") continue;
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/Wheels/{wheel.id}.prefab");
            if (prefab == null)
            {
                errors.Add($"Missing wheel prefab {wheel.id}.");
                continue;
            }
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            try
            {
                Renderer[] renderers = instance.GetComponentsInChildren<Renderer>(true);
                if (renderers.Length == 0)
                {
                    errors.Add($"Wheel prefab {wheel.id} has no renderers.");
                    continue;
                }
                Bounds bounds = renderers[0].bounds;
                foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
                float radius = Mathf.Max(bounds.size.y, bounds.size.z) * 0.5f;
                if (Mathf.Abs(radius - 1f) > 0.01f)
                    errors.Add($"Wheel prefab {wheel.id} radius is {radius:F3}, expected 1.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        string[] vehiclePaths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/Vehicles" })
            .Select(AssetDatabase.GUIDToAssetPath).ToArray();
        report.AppendLine($"Vehicle prefabs: {vehiclePaths.Length}");
        foreach (string path in vehiclePaths)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;
            ValidateFiniteTransforms(prefab.transform, prefab.name, errors);
            GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            if (instance == null) continue;
            try
            {
                Transform[] wheels = instance.GetComponentsInChildren<Transform>(true)
                    .Where(transform => transform.name.IndexOf("wheel_", StringComparison.OrdinalIgnoreCase) >= 0
                        && transform.name.IndexOf("spare", StringComparison.OrdinalIgnoreCase) < 0
                        && (transform.name.EndsWith("_spin", StringComparison.OrdinalIgnoreCase)
                            || transform.name.EndsWith("_steer", StringComparison.OrdinalIgnoreCase))).ToArray();
                int uniqueWheelPivots = wheels.Select(transform => transform.name).Distinct(StringComparer.OrdinalIgnoreCase).Count();
                if (uniqueWheelPivots != 6) errors.Add($"{prefab.name}: expected 6 unique wheel pivots, found {uniqueWheelPivots} across {wheels.Length} LOD nodes.");
                Transform driver = FindTransform(instance.transform, "Driver_1912");
                Transform seat = FindTransform(instance.transform, "RB_DriverSeat");
                if (driver == null || seat == null)
                    errors.Add($"{prefab.name}: missing driver or seat anchor.");
                else if (Vector3.Distance(driver.localPosition, seat.localPosition) > 0.02f
                    || Quaternion.Angle(driver.localRotation, seat.localRotation) > 1f)
                    errors.Add($"{prefab.name}: driver is not aligned with its seat.");
                if (prefab.GetComponent<VehicleController1912>() == null)
                    errors.Add($"{prefab.name}: missing VehicleController1912.");
                if (prefab.GetComponent<EngineAudio1912>() == null)
                    errors.Add($"{prefab.name}: missing EngineAudio1912.");

                float reach = float.NaN;
                string hand = "missing";
                DriverRigController controller = instance.GetComponentInChildren<DriverRigController>(true);
                if (controller != null)
                    ValidateSeatedDriver(instance.transform, controller, prefab.name, errors, out reach, out hand);
                else
                    errors.Add($"{prefab.name}: missing DriverRigController.");
                report.AppendLine($"  {prefab.name}: wheel pivots {uniqueWheelPivots}, LOD nodes {wheels.Length}, driver {(driver != null ? "yes" : "no")}, shift {hand}, gear reach {(float.IsNaN(reach) ? "invalid" : reach.ToString("F3") + " m")}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }

        GameObject networkPlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Vehicles/network_russo_balt.prefab");
        GameObject lobbyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Networking/LobbyManager.prefab");
        if (networkPlayerPrefab == null || lobbyPrefab == null)
        {
            errors.Add("Network player or lobby prefab is missing.");
        }
        else
        {
            Unity.Netcode.NetworkObject playerNetworkObject = networkPlayerPrefab.GetComponent<Unity.Netcode.NetworkObject>();
            Unity.Netcode.NetworkObject lobbyNetworkObject = lobbyPrefab.GetComponent<Unity.Netcode.NetworkObject>();
            if (playerNetworkObject == null || lobbyNetworkObject == null)
            {
                errors.Add("Network prefabs must contain NetworkObject.");
            }
            else
            {
                uint playerHash = new Unity.Netcode.NetworkPrefab { Prefab = networkPlayerPrefab }.SourcePrefabGlobalObjectIdHash;
                uint lobbyHash = new Unity.Netcode.NetworkPrefab { Prefab = lobbyPrefab }.SourcePrefabGlobalObjectIdHash;
                if (playerHash == 0u || lobbyHash == 0u || playerHash == lobbyHash)
                    errors.Add($"Network prefab hashes must be nonzero and unique (player={playerHash}, lobby={lobbyHash}).");
                report.AppendLine($"Network prefabs: player={playerHash}, lobby={lobbyHash}");
            }
            if (networkPlayerPrefab.GetComponent<NetworkPlayerCar>() == null)
                errors.Add("Network player prefab is missing NetworkPlayerCar.");
            if (networkPlayerPrefab.GetComponent<Unity.Netcode.Components.NetworkTransform>() == null)
                errors.Add("Network player prefab is missing NetworkTransform.");
            if (networkPlayerPrefab.GetComponent<Unity.Netcode.Components.NetworkRigidbody>() == null)
                errors.Add("Network player prefab is missing NetworkRigidbody.");
            if (lobbyPrefab.GetComponent<LobbyManager>() == null)
                errors.Add("Lobby prefab is missing LobbyManager.");
        }

        GameObject[] regional = Resources.LoadAll<GameObject>("Environment/RegionalKit");
        report.AppendLine($"Regional models: {regional.Length}");
        if (regional.Length < 20) errors.Add("RegionalKit should contain detailed and LOD1 models.");

        string[] audioNames = { "engine_synthetic_4cyl_600rpm", "engine_synthetic_4cyl_2100rpm", "rain_soft_loop", "logo_chime_1912" };
        foreach (string audioName in audioNames)
        {
            AudioClip clip = Resources.Load<AudioClip>("Audio/" + audioName);
            if (clip == null) errors.Add($"Missing audio clip: {audioName}");
            else report.AppendLine($"  Audio {audioName}: {clip.length:F2}s, {clip.frequency} Hz");
        }

        if (!Enum.IsDefined(typeof(CameraMode), CameraMode.Rear))
            errors.Add("Rear camera mode is missing.");
        if (LayerMask.NameToLayer("CheckpointFrame") != TrackBuilder.CheckpointFrameLayer)
            errors.Add("CheckpointFrame layer is missing or moved.");
        if (typeof(VehicleController1912).GetProperty("BoostCharge") == null
            || typeof(VehicleController1912).GetProperty("BoostActive") == null)
            errors.Add("Period power boost state is missing.");

        foreach (string warning in warnings) report.AppendLine("WARN " + warning);
        foreach (string error in errors) report.AppendLine("ERROR " + error);
        report.AppendLine(errors.Count == 0 ? "VALIDATION_OK" : $"VALIDATION_FAILED errors={errors.Count} warnings={warnings.Count}");
        Debug.Log(report.ToString());
        return report.ToString();
    }

    public static void RunBatch()
    {
        string report = Run();
        if (!report.Contains("VALIDATION_OK"))
            throw new InvalidOperationException(report);
    }

    private static void ValidateCheckpointFrames(TrackData[] tracks, List<string> errors, StringBuilder report)
    {
        foreach (TrackData track in tracks)
        {
            if (track == null) continue;
            GameObject root = new GameObject("ValidationTrack_" + track.id);
            try
            {
                TrackBuilder builder = root.AddComponent<TrackBuilder>();
                builder.Build(track);
                Checkpoint[] checkpoints = builder.GetComponentsInChildren<Checkpoint>(true);
                if (checkpoints.Length != 12)
                    errors.Add($"{track.id}: expected 12 checkpoints, found {checkpoints.Length}.");
                foreach (Checkpoint checkpoint in checkpoints)
                {
                    BoxCollider progression = checkpoint.GetComponent<BoxCollider>();
                    if (progression == null || !progression.isTrigger || !progression.enabled)
                        errors.Add($"{track.id}: checkpoint {checkpoint.index} has no enabled progression trigger.");
                    Collider[] solids = System.Array.FindAll(checkpoint.GetComponentsInChildren<Collider>(true),
                        collider => collider.enabled && !collider.isTrigger && collider.gameObject.layer == TrackBuilder.CheckpointFrameLayer);
                    int expected = checkpoint.index == 0 || track.id == "livonian_ring" ? 0 : 2;
                    if (solids.Length != expected)
                        errors.Add($"{track.id}: checkpoint {checkpoint.index} has {solids.Length} solid frame colliders, expected {expected}.");
                }
                report.AppendLine($"  {track.id}: checkpoint frames validated");
            }
            catch (System.Exception exception)
            {
                errors.Add($"{track.id}: checkpoint validation failed: {exception.Message}");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
            }
        }
    }

    private static void ValidateSeatedDriver(Transform root, DriverRigController controller, string label,
        List<string> errors, out float reach, out string hand)
    {
        reach = float.NaN;
        hand = "missing";
        Dictionary<Transform, Vector3> scalesBefore = CaptureScales(root);
        controller.Rebind();
        ValidateUnchangedScales(scalesBefore, label, errors);
        ValidateFiniteTransforms(root, label, errors);

        if (!controller.CanPoseArms)
            errors.Add($"{label}: driver arm chain is incomplete.");
        if (controller.seatAnchor == null || !controller.useSeatAnchor)
            errors.Add($"{label}: driver seat orientation anchor is missing.");
        if (controller.gearLever == null || controller.gearGrip == null)
        {
            errors.Add($"{label}: gear lever or actual gear-knob grip is missing.");
            return;
        }
        if (controller.gearGrip == controller.gearLever || !controller.gearGrip.IsChildOf(controller.gearLever))
            errors.Add($"{label}: gearGrip must be the knob transform beneath the gear pivot, never the pivot itself.");
        string gripName = controller.gearGrip.name;
        if (gripName.IndexOf("Knob", StringComparison.OrdinalIgnoreCase) < 0
            && gripName.IndexOf("Grip", StringComparison.OrdinalIgnoreCase) < 0)
            errors.Add($"{label}: gearGrip does not identify an actual knob/grip transform.");

        if (controller.TryGetMaximumGearReachDistance(out reach))
        {
            if (reach > DriverRigController.MaximumGearReach + 0.001f)
                errors.Add($"{label}: nearest-shoulder gear reach {reach:F3}m exceeds {DriverRigController.MaximumGearReach:F3}m.");
        }
        else
        {
            errors.Add($"{label}: gear reach could not be evaluated with finite transforms.");
        }

        if (!controller.CacheShiftHandSelection())
            errors.Add($"{label}: shift-hand selection could not be cached from the actual knob.");
        ShiftHand expected = DriverRigController.ChooseShiftHand(controller.autoShiftHand ? ShiftHand.Auto : controller.shiftHand, controller.gearGrip.position,
            controller.leftUpperArm, controller.rightUpperArm);
        if (controller.ActiveShiftHand != expected)
            errors.Add($"{label}: cached shift hand {controller.ActiveShiftHand} does not match nearest shoulder {expected}.");
        hand = controller.ActiveShiftHand.ToString();

        if (!controller.TryGetSteeringTargets(out Vector3 leftTarget, out Vector3 rightTarget))
        {
            errors.Add($"{label}: steering-hand targets are not finite or fully bound.");
            return;
        }
        float leftHandError = Vector3.Distance(controller.leftHand.position, leftTarget);
        float rightHandError = Vector3.Distance(controller.rightHand.position, rightTarget);
        if (!Finite(leftHandError) || !Finite(rightHandError) || leftHandError > 0.03f || rightHandError > 0.03f)
            errors.Add($"{label}: steering hands miss targets by {leftHandError:F3}m/{rightHandError:F3}m.");
        if (controller.leftUpperArm == null || controller.rightUpperArm == null)
            return;
        Vector3 shoulderOrder = controller.rightUpperArm.position - controller.leftUpperArm.position;
        Vector3 targetMidpoint = (leftTarget + rightTarget) * 0.5f;
        float leftOrder = Vector3.Dot(leftTarget - targetMidpoint, shoulderOrder);
        float rightOrder = Vector3.Dot(rightTarget - targetMidpoint, shoulderOrder);
        if (!Finite(leftOrder) || !Finite(rightOrder) || leftOrder + 0.0001f >= rightOrder)
            errors.Add($"{label}: left/right steering targets cross or collapse the authored shoulder ordering.");
    }

    private static void ValidateDriverFields(DriverRigController driver, List<string> errors)
    {
        Vector3[] vectors =
        {
            driver.leftGripLocal, driver.rightGripLocal, driver.leftElbowPoleLocal, driver.rightElbowPoleLocal,
            driver.leftKneeLocal, driver.rightKneeLocal, driver.leftFootLocal, driver.rightFootLocal
        };
        foreach (Vector3 value in vectors)
        {
            if (!DriverRigController.IsFiniteVector(value))
                errors.Add("Driver prefab contains a non-finite pose offset.");
        }
        float[] scalars = { driver.armResponse, driver.bodyResponse, driver.shiftDuration, driver.maximumSteerAngle };
        foreach (float value in scalars)
        {
            if (!Finite(value) || value <= 0f)
                errors.Add("Driver prefab contains an invalid response, shift-duration or steering limit.");
        }
    }

    private static Dictionary<Transform, Vector3> CaptureScales(Transform root)
    {
        Dictionary<Transform, Vector3> result = new Dictionary<Transform, Vector3>();
        foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
            result[transform] = transform.localScale;
        return result;
    }

    private static void ValidateUnchangedScales(Dictionary<Transform, Vector3> before, string label, List<string> errors)
    {
        foreach (KeyValuePair<Transform, Vector3> pair in before)
        {
            if (pair.Key == null)
                continue;
            if (Vector3.Distance(pair.Value, pair.Key.localScale) > 0.00001f)
                errors.Add($"{label}: rebinding changed scale on {pair.Key.name}.");
        }
    }

    private static void ValidateFiniteTransforms(Transform root, string label, List<string> errors)
    {
        foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
        {
            if (!DriverRigController.IsFiniteVector(transform.localPosition))
                errors.Add($"{label}: non-finite position on {transform.name}.");
            Quaternion rotation = transform.localRotation;
            float magnitude = Mathf.Sqrt(rotation.x * rotation.x + rotation.y * rotation.y
                + rotation.z * rotation.z + rotation.w * rotation.w);
            if (!DriverRigController.IsFiniteQuaternion(rotation) || !Finite(magnitude) || Mathf.Abs(magnitude - 1f) > 0.02f)
                errors.Add($"{label}: non-finite or unnormalized rotation on {transform.name}.");
            if (!DriverRigController.IsFiniteScale(transform.localScale))
                errors.Add($"{label}: non-finite or zero scale on {transform.name}.");
        }
    }

    private static Transform FindTransform(Transform root, string name)
    {
        foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
        {
            if (string.Equals(transform.name, name, StringComparison.OrdinalIgnoreCase))
                return transform;
        }
        return null;
    }

    private static bool Finite(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }
}
