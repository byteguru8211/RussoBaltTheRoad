using System.Collections.Generic;
using UnityEngine;

public enum ShiftHand
{
    Auto,
    Left,
    Right
}

[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
public class DriverRigController : MonoBehaviour
{
    public const float MaximumGearReach = 0.38f;

    public static readonly string[] ExpectedBoneNames =
    {
        "Root", "Pelvis", "Spine", "Chest", "Neck", "Head",
        "Clavicle.L", "Clavicle.R", "UpperArm.L", "UpperArm.R",
        "Forearm.L", "Forearm.R", "Hand.L", "Hand.R",
        "Thigh.L", "Thigh.R", "Shin.L", "Shin.R", "Foot.L", "Foot.R"
    };

    [Header("Vehicle and animation")]
    public VehicleController1912 vehicle;
    public VehicleInput1912 input;
    public Animator animator;
    public Transform rigRoot;

    [Header("Authored bones (auto-resolved when left empty)")]
    public Transform root;
    public Transform pelvis;
    public Transform spine;
    public Transform chest;
    public Transform neck;
    public Transform head;
    public Transform leftClavicle;
    public Transform rightClavicle;
    public Transform leftUpperArm;
    public Transform rightUpperArm;
    public Transform leftForearm;
    public Transform rightForearm;
    public Transform leftHand;
    public Transform rightHand;
    public Transform leftThigh;
    public Transform rightThigh;
    public Transform leftShin;
    public Transform rightShin;
    public Transform leftFoot;
    public Transform rightFoot;

    [Header("Vehicle anchors")]
    public Transform seatAnchor;
    public Transform steeringWheel;
    public Transform steeringWheelRim;
    public Transform gearLever;
    public Transform gearGrip;
    public bool useSeatAnchor = true;
    public bool autoShiftHand = true;
    public ShiftHand shiftHand = ShiftHand.Auto;

    [Header("Optional IK targets")]
    public Transform leftHandTarget;
    public Transform rightHandTarget;
    public Transform leftKneeTarget;
    public Transform rightKneeTarget;
    public Transform leftFootTarget;
    public Transform rightFootTarget;

    [Header("Seated pose")]
    public bool staticSeatedPose = true;
    public AnimationClip seatedClip;
    public Vector3 leftGripLocal = new Vector3(-0.18f, 0f, 0f);
    public Vector3 rightGripLocal = new Vector3(0.18f, 0f, 0f);
    public Vector3 leftElbowPoleLocal = new Vector3(-0.85f, -0.3f, 0.2f);
    public Vector3 rightElbowPoleLocal = new Vector3(0.85f, -0.3f, 0.2f);
    public Vector3 leftKneeLocal = new Vector3(-0.17f, 0.64f, -0.22f);
    public Vector3 rightKneeLocal = new Vector3(0.17f, 0.64f, -0.22f);
    public Vector3 leftFootLocal = new Vector3(-0.18f, 0.24f, 0.24f);
    public Vector3 rightFootLocal = new Vector3(0.18f, 0.24f, 0.24f);
    public float armResponse = 12f;
    public float bodyResponse = 6f;
    public float shiftDuration = 0.42f;
    public float maximumSteerAngle = 30f;

    [Header("First-person head")]
    public Renderer headRenderer;
    public bool hideHeadInCockpit = false;

    private Quaternion pelvisRest;
    private Quaternion spineRest;
    private Quaternion chestRest;
    private Quaternion neckRest;
    private Quaternion headRest;
    private Quaternion leftClavicleRest;
    private Quaternion rightClavicleRest;
    private Quaternion gearLeverRest;
    private Vector3 previousVelocity;
    private Vector3 leftHandPosition;
    private Vector3 rightHandPosition;
    private bool handPositionsInitialized;
    private int lastGear;
    private float shiftTimer;
    private bool shiftHandCached;
    private bool staticPoseApplied;
    private CameraController1912 viewCamera;
    private readonly Dictionary<Transform, BoneBind> boneBinds = new Dictionary<Transform, BoneBind>();

    private struct BoneBind
    {
        public Quaternion localRotation;
        public Vector3 localDirection;
    }

    public bool CanPoseArms => leftUpperArm != null && leftForearm != null && leftHand != null
        && rightUpperArm != null && rightForearm != null && rightHand != null;
    public bool CanPoseLegs => leftThigh != null && leftShin != null && leftFoot != null
        && rightThigh != null && rightShin != null && rightFoot != null;

    public ShiftHand ActiveShiftHand { get; private set; } = ShiftHand.Right;
    public Transform ShiftHandTransform => ActiveShiftHand == ShiftHand.Left ? leftHand : rightHand;
    public Transform ShiftShoulderTransform => ActiveShiftHand == ShiftHand.Left ? leftUpperArm : rightUpperArm;
    public bool ShiftHandSelectionCached => shiftHandCached;

    public bool CacheShiftHandSelection()
    {
        if (gearGrip == null || !IsFiniteVector(gearGrip.position))
            return false;
        ActiveShiftHand = ChooseShiftHand(autoShiftHand ? ShiftHand.Auto : shiftHand,
            gearGrip.position, leftUpperArm, rightUpperArm);
        shiftHandCached = true;
        return true;
    }

    public static ShiftHand ChooseShiftHand(ShiftHand mode, Vector3 gripPosition,
        Transform leftShoulder, Transform rightShoulder)
    {
        if (mode == ShiftHand.Left && leftShoulder != null) return ShiftHand.Left;
        if (mode == ShiftHand.Right && rightShoulder != null) return ShiftHand.Right;
        if (leftShoulder == null) return ShiftHand.Right;
        if (rightShoulder == null) return ShiftHand.Left;
        if (!IsFiniteVector(gripPosition) || !IsFiniteVector(leftShoulder.position) || !IsFiniteVector(rightShoulder.position))
            return ShiftHand.Left;

        float leftDistance = (leftShoulder.position - gripPosition).sqrMagnitude;
        float rightDistance = (rightShoulder.position - gripPosition).sqrMagnitude;
        return leftDistance <= rightDistance ? ShiftHand.Left : ShiftHand.Right;
    }

    public bool TryGetSteeringTargets(out Vector3 leftTarget, out Vector3 rightTarget)
    {
        leftTarget = Vector3.zero;
        rightTarget = Vector3.zero;
        Transform gripReference = steeringWheelRim != null ? steeringWheelRim : steeringWheel;
        if (gripReference == null && (leftHandTarget == null || rightHandTarget == null))
            return false;
        BuildSteeringTargets(gripReference, out leftTarget, out rightTarget);
        return IsFiniteVector(leftTarget) && IsFiniteVector(rightTarget);
    }

    public bool TryGetMaximumGearReachDistance(out float maximumReach)
    {
        maximumReach = 0f;
        if (gearLever == null || gearGrip == null || leftUpperArm == null || rightUpperArm == null)
            return false;
        bool found = false;
        for (int gear = -1; gear <= 4; gear++)
        {
            Vector3 gripPosition = GetGearGripPositionForGear(gear);
            if (!IsFiniteVector(gripPosition)) return false;
            float leftReach = IsFiniteVector(leftUpperArm.position)
                ? Vector3.Distance(leftUpperArm.position, gripPosition) : float.PositiveInfinity;
            float rightReach = IsFiniteVector(rightUpperArm.position)
                ? Vector3.Distance(rightUpperArm.position, gripPosition) : float.PositiveInfinity;
            float reach = Mathf.Min(leftReach, rightReach);
            if (!float.IsInfinity(reach) && !float.IsNaN(reach))
            {
                maximumReach = Mathf.Max(maximumReach, reach);
                found = true;
            }
        }
        return found && !float.IsInfinity(maximumReach) && !float.IsNaN(maximumReach);
    }

    public static bool IsFiniteVector(Vector3 value)
    {
        return IsFiniteFloat(value.x) && IsFiniteFloat(value.y) && IsFiniteFloat(value.z);
    }

    public static bool IsFiniteQuaternion(Quaternion value)
    {
        return IsFiniteFloat(value.x) && IsFiniteFloat(value.y) && IsFiniteFloat(value.z) && IsFiniteFloat(value.w);
    }

    public static bool IsFiniteScale(Vector3 value)
    {
        return IsFiniteVector(value) && Mathf.Abs(value.x) > 0.000001f
            && Mathf.Abs(value.y) > 0.000001f && Mathf.Abs(value.z) > 0.000001f;
    }

    private static bool IsFiniteFloat(float value)
    {
        return !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private void Awake()
    {
        Rebind();
        lastGear = vehicle != null ? vehicle.gear : 0;
        previousVelocity = Vector3.zero;
        if (vehicle != null)
        {
            Rigidbody body = vehicle.GetComponent<Rigidbody>();
            if (body != null)
                previousVelocity = body.linearVelocity;
        }
    }

    private void ApplyStaticSeatedPose()
    {
        if (staticPoseApplied)
            return;
        if (animator != null)
            animator.applyRootMotion = false;
        if (!staticSeatedPose)
            return;
        staticPoseApplied = true;

        if (animator != null)
        {
            if (seatedClip != null)
            {
                // The imported clip is bound to the model root, while the controller usually lives on its rig child.
                seatedClip.SampleAnimation(animator.gameObject, 0f);
            }
            animator.enabled = false;
        }
        else if (seatedClip != null && rigRoot != null)
        {
            seatedClip.SampleAnimation(rigRoot.gameObject, 0f);
        }
    }

    public void Rebind()
    {
        if (vehicle == null)
            vehicle = GetComponentInParent<VehicleController1912>();
        if (input == null)
            input = GetComponentInParent<VehicleInput1912>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        if (animator == null)
            animator = GetComponentInParent<Animator>();
        if (rigRoot == null)
            rigRoot = transform;

        Dictionary<string, Transform> rigBones = BuildTransformMap(rigRoot);
        root = ResolveBone(root, rigBones, "Root", "mixamorig:Hips", HumanBodyBones.Hips);
        pelvis = ResolveBone(pelvis, rigBones, "Pelvis", "mixamorig:Hips", HumanBodyBones.Hips);
        spine = ResolveBone(spine, rigBones, "Spine", "mixamorig:Spine", HumanBodyBones.Spine);
        chest = ResolveBone(chest, rigBones, "Chest", "mixamorig:Spine1", HumanBodyBones.Chest);
        neck = ResolveBone(neck, rigBones, "Neck", "mixamorig:Neck", HumanBodyBones.Neck);
        head = ResolveBone(head, rigBones, "Head", "mixamorig:Head", HumanBodyBones.Head);
        leftClavicle = ResolveBone(leftClavicle, rigBones, "Clavicle.L", "mixamorig:LeftShoulder", HumanBodyBones.LeftShoulder);
        rightClavicle = ResolveBone(rightClavicle, rigBones, "Clavicle.R", "mixamorig:RightShoulder", HumanBodyBones.RightShoulder);
        leftUpperArm = ResolveBone(leftUpperArm, rigBones, "UpperArm.L", "mixamorig:LeftArm", HumanBodyBones.LeftUpperArm);
        rightUpperArm = ResolveBone(rightUpperArm, rigBones, "UpperArm.R", "mixamorig:RightArm", HumanBodyBones.RightUpperArm);
        leftForearm = ResolveBone(leftForearm, rigBones, "Forearm.L", "mixamorig:LeftForeArm", HumanBodyBones.LeftLowerArm);
        rightForearm = ResolveBone(rightForearm, rigBones, "Forearm.R", "mixamorig:RightForeArm", HumanBodyBones.RightLowerArm);
        leftHand = ResolveBone(leftHand, rigBones, "Hand.L", "mixamorig:LeftHand", HumanBodyBones.LeftHand);
        rightHand = ResolveBone(rightHand, rigBones, "Hand.R", "mixamorig:RightHand", HumanBodyBones.RightHand);
        leftThigh = ResolveBone(leftThigh, rigBones, "Thigh.L", "mixamorig:LeftUpLeg", HumanBodyBones.LeftUpperLeg);
        rightThigh = ResolveBone(rightThigh, rigBones, "Thigh.R", "mixamorig:RightUpLeg", HumanBodyBones.RightUpperLeg);
        leftShin = ResolveBone(leftShin, rigBones, "Shin.L", "mixamorig:LeftLeg", HumanBodyBones.LeftLowerLeg);
        rightShin = ResolveBone(rightShin, rigBones, "Shin.R", "mixamorig:RightLeg", HumanBodyBones.RightLowerLeg);
        leftFoot = ResolveBone(leftFoot, rigBones, "Foot.L", "mixamorig:LeftFoot", HumanBodyBones.LeftFoot);
        rightFoot = ResolveBone(rightFoot, rigBones, "Foot.R", "mixamorig:RightFoot", HumanBodyBones.RightFoot);

        if (vehicle != null)
        {
            Dictionary<string, Transform> vehicleParts = BuildTransformMap(vehicle.transform);
            if (steeringWheel == null)
                steeringWheel = FindContains(vehicleParts, "SteeringWheel_Pivot") ?? vehicle.steeringWheelVisual;
            if (steeringWheelRim == null && steeringWheel != null)
            {
                foreach (Transform child in steeringWheel.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name.IndexOf("Rim", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    steeringWheelRim = child;
                    break;
                }
            }
            if (gearLever == null)
                gearLever = FindContains(vehicleParts, "GearLever_Pivot");
            if (gearGrip == null)
                gearGrip = FindGearGrip(gearLever);
            if (seatAnchor == null)
                seatAnchor = FindExact(vehicleParts, "RB_DriverSeat") ?? FindExact(vehicleParts, "DriverSeat") ?? FindExact(vehicleParts, "SeatAnchor");
            if (useSeatAnchor && seatAnchor != null)
            {
                // Preserve the imported axis conversion by moving only the direct driver child.
                Transform driverRoot = transform;
                while (driverRoot != null && driverRoot.parent != null && driverRoot.parent != vehicle.transform)
                    driverRoot = driverRoot.parent;
                if (driverRoot != null && driverRoot.parent == vehicle.transform)
                {
                    driverRoot.localPosition = seatAnchor.localPosition;
                    driverRoot.localRotation = seatAnchor.localRotation;
                }
            }
        }

        if (headRenderer != null && !IsHeadSpecificRenderer(head, headRenderer))
            headRenderer = null;
        if (headRenderer == null)
            headRenderer = FindHeadSpecificRenderer(head);

        // The Drive clip is the seated baseline. Cache body/gear rest rotations only after sampling it.
        ApplyStaticSeatedPose();
        CacheRestPose();
        handPositionsInitialized = false;
        shiftTimer = 0f;
        shiftHandCached = false;
        lastGear = vehicle != null ? vehicle.gear : 0;
        ActiveShiftHand = ShiftHand.Right;
        float initialSteer = input != null ? input.SteeringVisualAngle : vehicle != null && vehicle.frontLeft != null ? vehicle.frontLeft.steerAngle : 0f;
        initialSteer = Mathf.Clamp(initialSteer, -maximumSteerAngle, maximumSteerAngle) / Mathf.Max(1f, maximumSteerAngle);
        if (CanPoseArms && (steeringWheel != null || (leftHandTarget != null && rightHandTarget != null)))
            ApplyArms(0f, initialSteer, 0f);
        ApplyGearLever(0f);
    }

    private void CacheRestPose()
    {
        if (pelvis != null) pelvisRest = pelvis.localRotation;
        if (spine != null) spineRest = spine.localRotation;
        if (chest != null) chestRest = chest.localRotation;
        if (neck != null) neckRest = neck.localRotation;
        if (head != null) headRest = head.localRotation;
        if (leftClavicle != null) leftClavicleRest = leftClavicle.localRotation;
        if (rightClavicle != null) rightClavicleRest = rightClavicle.localRotation;
        if (gearLever != null && IsFiniteQuaternion(gearLever.localRotation))
            gearLeverRest = gearLever.localRotation.normalized;

        boneBinds.Clear();
        CacheBoneBind(leftUpperArm, leftForearm, Vector3.zero);
        CacheBoneBind(leftForearm, leftHand, Vector3.zero);
        CacheBoneBind(leftHand, null, leftHand != null && leftForearm != null ? leftHand.position - leftForearm.position : Vector3.down);
        CacheBoneBind(rightUpperArm, rightForearm, Vector3.zero);
        CacheBoneBind(rightForearm, rightHand, Vector3.zero);
        CacheBoneBind(rightHand, null, rightHand != null && rightForearm != null ? rightHand.position - rightForearm.position : Vector3.down);
        CacheBoneBind(leftThigh, leftShin, Vector3.zero);
        CacheBoneBind(leftShin, leftFoot, Vector3.zero);
        CacheBoneBind(leftFoot, null, leftFoot != null && leftShin != null ? leftFoot.position - leftShin.position : Vector3.forward);
        CacheBoneBind(rightThigh, rightShin, Vector3.zero);
        CacheBoneBind(rightShin, rightFoot, Vector3.zero);
        CacheBoneBind(rightFoot, null, rightFoot != null && rightShin != null ? rightFoot.position - rightShin.position : Vector3.forward);
    }

    private void CacheBoneBind(Transform bone, Transform tip, Vector3 fallbackWorldDirection)
    {
        if (bone == null || !IsFiniteVector(bone.position) || !IsFiniteQuaternion(bone.localRotation))
            return;
        Vector3 worldDirection = tip != null ? tip.position - bone.position : fallbackWorldDirection;
        if (!IsFiniteVector(worldDirection) || worldDirection.sqrMagnitude < 0.000001f)
            worldDirection = bone.up;
        worldDirection.Normalize();
        Quaternion localRotation = bone.localRotation.normalized;
        Quaternion parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
        Vector3 localDirection = Quaternion.Inverse(localRotation) * Quaternion.Inverse(parentRotation) * worldDirection;
        if (!IsFiniteVector(localDirection) || localDirection.sqrMagnitude < 0.000001f)
            localDirection = Vector3.forward;
        boneBinds[bone] = new BoneBind
        {
            localRotation = localRotation,
            localDirection = localDirection.normalized
        };
    }

    private void LateUpdate()
    {
        if (vehicle == null)
            return;
        UpdateHeadVisibility();

        float deltaTime = Mathf.Max(0.0001f, Time.unscaledDeltaTime);
        float steer = input != null ? input.SteeringVisualAngle : vehicle.frontLeft != null ? vehicle.frontLeft.steerAngle : 0f;
        steer = Mathf.Clamp(steer, -maximumSteerAngle, maximumSteerAngle);
        float steerNormalized = steer / Mathf.Max(1f, maximumSteerAngle);
        float speedRatio = Mathf.Clamp01(Mathf.Abs(vehicle.SpeedKmh) / 100f);

        if (vehicle.gear != lastGear)
        {
            lastGear = vehicle.gear;
            shiftTimer = shiftDuration;
            CacheShiftHandSelection();
        }
        shiftTimer = Mathf.Max(0f, shiftTimer - deltaTime);

        if (!staticSeatedPose)
        {
            ApplyBodyMotion(deltaTime, steerNormalized, speedRatio);
            if (CanPoseLegs)
                ApplySeatedLegs();
        }
        else
        {
            // Static mode preserves the sampled body/leg pose and avoids a stale acceleration spike if disabled.
            Rigidbody body = vehicle.GetComponent<Rigidbody>();
            if (body != null)
                previousVelocity = body.linearVelocity;
        }
        // Move the real knob before solving the hands so the shift target is the current knob position.
        ApplyGearLever(deltaTime);
        if (CanPoseArms && (steeringWheel != null || (leftHandTarget != null && rightHandTarget != null)))
            ApplyArms(deltaTime, steerNormalized, speedRatio);
    }

    private void ApplyBodyMotion(float deltaTime, float steer, float speedRatio)
    {
        Rigidbody body = vehicle.GetComponent<Rigidbody>();
        Vector3 velocity = body != null ? body.linearVelocity : Vector3.zero;
        Vector3 acceleration = (velocity - previousVelocity) / deltaTime;
        previousVelocity = velocity;
        float accelerationPitch = Mathf.Clamp(-Vector3.Dot(acceleration, vehicle.transform.forward) * 0.0025f, -0.055f, 0.055f);
        float roadMotion = vehicle.engineRunning || speedRatio > 0.02f
            ? Mathf.Sin(Time.unscaledTime * (5f + speedRatio * 9f)) * speedRatio * 0.012f
            : 0f;
        float engineVibration = vehicle.engineRunning ? Mathf.Sin(Time.unscaledTime * 29f) * 0.0025f : 0f;
        float response = 1f - Mathf.Exp(-bodyResponse * deltaTime);

        if (pelvis != null)
            pelvis.localRotation = Quaternion.Slerp(pelvis.localRotation, pelvisRest * Quaternion.Euler(accelerationPitch * 0.35f, steer * 0.025f, -steer * 0.035f + roadMotion * 0.4f), response);
        if (spine != null)
            spine.localRotation = Quaternion.Slerp(spine.localRotation, spineRest * Quaternion.Euler(accelerationPitch + roadMotion + engineVibration, -steer * 0.075f, -steer * 0.085f), response);
        if (chest != null)
            chest.localRotation = Quaternion.Slerp(chest.localRotation, chestRest * Quaternion.Euler(accelerationPitch * 0.4f + roadMotion * 0.5f, -steer * 0.11f, -steer * 0.12f), response);
        if (neck != null)
            neck.localRotation = Quaternion.Slerp(neck.localRotation, neckRest * Quaternion.Euler(-accelerationPitch * 0.25f, -steer * 0.16f, steer * 0.035f), response);
        if (head != null)
            head.localRotation = Quaternion.Slerp(head.localRotation, headRest * Quaternion.Euler(-0.025f - accelerationPitch * 0.2f + engineVibration, -steer * 0.22f, steer * 0.05f), response);
    }

    private void ApplySeatedLegs()
    {
        Vector3 leftFootPosition = leftFootTarget != null ? leftFootTarget.position : vehicle.transform.TransformPoint(leftFootLocal);
        Vector3 rightFootPosition = rightFootTarget != null ? rightFootTarget.position : vehicle.transform.TransformPoint(rightFootLocal);
        Vector3 leftPole = leftKneeTarget != null ? leftKneeTarget.position : vehicle.transform.TransformPoint(leftKneeLocal);
        Vector3 rightPole = rightKneeTarget != null ? rightKneeTarget.position : vehicle.transform.TransformPoint(rightKneeLocal);

        SolveLeg(leftThigh, leftShin, leftFoot, leftKneeTarget, leftFootPosition, leftPole);
        SolveLeg(rightThigh, rightShin, rightFoot, rightKneeTarget, rightFootPosition, rightPole);
        Vector3 leftToe = vehicle.transform.TransformPoint(new Vector3(-0.18f, 0.16f, 1.04f));
        Vector3 rightToe = vehicle.transform.TransformPoint(new Vector3(0.18f, 0.16f, 1.04f));
        AimBone(leftFoot, leftToe - leftFoot.position);
        AimBone(rightFoot, rightToe - rightFoot.position);
    }

    private void SolveLeg(Transform thigh, Transform shin, Transform foot, Transform kneeTarget, Vector3 footPosition, Vector3 pole)
    {
        // An explicit knee target is a pole for the same clamped two-bone solve, not a second unclamped solve.
        SolveTwoBone(thigh, shin, foot, footPosition, kneeTarget != null ? kneeTarget.position : pole);
    }

    private void ApplyArms(float deltaTime, float steer, float speedRatio)
    {
        BuildSteeringTargets(steeringWheelRim != null ? steeringWheelRim : steeringWheel,
            out Vector3 leftTarget, out Vector3 rightTarget);

        bool shifting = shiftTimer > 0f && gearGrip != null && IsFiniteVector(gearGrip.position);
        if (shifting && !shiftHandCached)
            CacheShiftHandSelection();
        Transform shiftUpper = ActiveShiftHand == ShiftHand.Left ? leftUpperArm : rightUpperArm;
        Transform shiftLower = ActiveShiftHand == ShiftHand.Left ? leftForearm : rightForearm;
        Transform shiftEnd = ActiveShiftHand == ShiftHand.Left ? leftHand : rightHand;
        shifting = shifting && shiftUpper != null && shiftLower != null && shiftEnd != null;
        float shiftReach = 0f;
        if (shifting)
        {
            float progress = 1f - shiftTimer / Mathf.Max(0.001f, shiftDuration);
            shiftReach = Mathf.Clamp01(Mathf.Sin(progress * Mathf.PI));
            if (ActiveShiftHand == ShiftHand.Left)
                leftTarget = Vector3.Lerp(leftTarget, gearGrip.position, shiftReach);
            else
                rightTarget = Vector3.Lerp(rightTarget, gearGrip.position, shiftReach);
        }

        float response = 1f - Mathf.Exp(-Mathf.Max(0f, armResponse) * deltaTime);
        if (!handPositionsInitialized || !IsFiniteVector(leftHandPosition) || !IsFiniteVector(rightHandPosition))
        {
            leftHandPosition = leftTarget;
            rightHandPosition = rightTarget;
            handPositionsInitialized = true;
        }
        if (IsFiniteVector(leftTarget))
            leftHandPosition = Vector3.Lerp(leftHandPosition, leftTarget, response);
        if (IsFiniteVector(rightTarget))
            rightHandPosition = Vector3.Lerp(rightHandPosition, rightTarget, response);
        Transform poleReference = chest != null ? chest : transform;
        Vector3 leftPole = MeterOffset(poleReference, leftElbowPoleLocal);
        Vector3 rightPole = MeterOffset(poleReference, rightElbowPoleLocal);

        SolveTwoBone(leftUpperArm, leftForearm, leftHand, leftHandPosition, leftPole);
        SolveTwoBone(rightUpperArm, rightForearm, rightHand, rightHandPosition, rightPole);
        Vector3 wheelCenter = steeringWheel != null ? steeringWheel.position : (leftHandPosition + rightHandPosition) * 0.5f;
        if (IsFiniteVector(wheelCenter))
        {
            AimBone(leftHand, wheelCenter - leftHand.position);
            AimBone(rightHand, wheelCenter - rightHand.position);
        }
        if (shifting && shiftEnd != null && IsFiniteVector(gearGrip.position))
        {
            Vector3 knobAim = Vector3.Lerp(wheelCenter, gearGrip.position, shiftReach);
            AimBone(shiftEnd, knobAim - shiftEnd.position);
        }

        if (leftClavicle != null)
            leftClavicle.localRotation = Quaternion.Slerp(leftClavicle.localRotation, leftClavicleRest * Quaternion.Euler(0f, 0f, -steer * 1.2f - speedRatio * 1.5f), response);
        if (rightClavicle != null)
            rightClavicle.localRotation = Quaternion.Slerp(rightClavicle.localRotation, rightClavicleRest * Quaternion.Euler(0f, 0f, steer * 1.2f - speedRatio * 1.5f), response);
    }

    private void BuildSteeringTargets(Transform gripReference, out Vector3 leftTarget, out Vector3 rightTarget)
    {
        leftTarget = leftHandTarget != null ? leftHandTarget.position : Vector3.zero;
        rightTarget = rightHandTarget != null ? rightHandTarget.position : Vector3.zero;
        bool generatedLeft = leftHandTarget == null;
        bool generatedRight = rightHandTarget == null;
        if (gripReference != null)
        {
            Vector3 gripNormal = SafeNormalized(gripReference.forward, transform.forward);
            Vector3 toChest = chest != null ? chest.position - gripReference.position : transform.position - gripReference.position;
            if (IsFiniteVector(toChest) && Vector3.Dot(gripNormal, toChest) < 0f)
                gripNormal = -gripNormal;
            Vector3 gripRight = SafeNormalized(vehicle != null ? vehicle.transform.right : gripReference.right, transform.right);
            gripRight -= gripNormal * Vector3.Dot(gripRight, gripNormal);
            gripRight = SafeNormalized(gripRight, transform.right);
            if (vehicle != null && Vector3.Dot(gripRight, vehicle.transform.right) < 0f)
                gripRight = -gripRight;
            Vector3 gripUp = SafeNormalized(gripReference.up, transform.up);
            if (generatedLeft)
                leftTarget = gripReference.position + gripRight * leftGripLocal.x + gripUp * leftGripLocal.y + gripNormal * 0.06f;
            if (generatedRight)
                rightTarget = gripReference.position + gripRight * rightGripLocal.x + gripUp * rightGripLocal.y + gripNormal * 0.06f;
        }

        // FBX imports can mirror the authored side names. Order generated targets by the actual shoulders.
        if (generatedLeft && generatedRight && leftUpperArm != null && rightUpperArm != null
            && IsFiniteVector(leftUpperArm.position) && IsFiniteVector(rightUpperArm.position)
            && IsFiniteVector(leftTarget) && IsFiniteVector(rightTarget))
        {
            Vector3 shoulderOrder = rightUpperArm.position - leftUpperArm.position;
            if (Vector3.Dot(leftTarget - rightTarget, shoulderOrder) > 0f)
            {
                Vector3 swap = leftTarget;
                leftTarget = rightTarget;
                rightTarget = swap;
            }
        }
    }

    private static Vector3 SafeNormalized(Vector3 value, Vector3 fallback)
    {
        if (IsFiniteVector(value) && value.sqrMagnitude > 0.000001f)
            return value.normalized;
        return IsFiniteVector(fallback) && fallback.sqrMagnitude > 0.000001f ? fallback.normalized : Vector3.forward;
    }

    private static Vector3 MeterOffset(Transform reference, Vector3 localOffset)
    {
        if (reference == null)
            return localOffset;
        // Body offsets are authored in meters. TransformPoint/TransformDirection would inherit model scale.
        return reference.position
            + SafeNormalized(reference.right, Vector3.right) * localOffset.x
            + SafeNormalized(reference.up, Vector3.up) * localOffset.y
            + SafeNormalized(reference.forward, Vector3.forward) * localOffset.z;
    }

    private void SolveTwoBone(Transform upper, Transform lower, Transform end, Vector3 target, Vector3 pole)
    {
        if (upper == null || lower == null || end == null || !IsFiniteVector(target) || !IsFiniteVector(pole)
            || !IsFiniteVector(upper.position) || !IsFiniteVector(lower.position) || !IsFiniteVector(end.position))
            return;

        Vector3 start = upper.position;
        float upperLength = Vector3.Distance(start, lower.position);
        float lowerLength = Vector3.Distance(lower.position, end.position);
        if (!IsFiniteFloat(upperLength) || !IsFiniteFloat(lowerLength) || upperLength < 0.0001f || lowerLength < 0.0001f)
            return;
        upperLength = Mathf.Max(0.0001f, upperLength);
        lowerLength = Mathf.Max(0.0001f, lowerLength);

        Vector3 targetDelta = target - start;
        float targetDistance = targetDelta.magnitude;
        if (!IsFiniteFloat(targetDistance))
            return;
        Vector3 direction;
        if (targetDistance > 0.000001f)
        {
            direction = targetDelta / targetDistance;
        }
        else
        {
            direction = Vector3.forward;
            if (boneBinds.TryGetValue(upper, out BoneBind upperBind) && upper.parent != null)
                direction = upper.parent.rotation * upperBind.localRotation * upperBind.localDirection;
            direction = SafeNormalized(direction, Vector3.forward);
            targetDistance = 0f;
        }

        // Clamp once, then use the same reachable target for both bones. This prevents over-extension and NaNs.
        float minimumDistance = Mathf.Abs(upperLength - lowerLength) + 0.0001f;
        float maximumDistance = upperLength + lowerLength - 0.0001f;
        minimumDistance = Mathf.Min(minimumDistance, maximumDistance);
        float distance = Mathf.Clamp(targetDistance, minimumDistance, maximumDistance);
        Vector3 clampedTarget = start + direction * distance;

        Vector3 bendDirection = pole - start;
        bendDirection -= direction * Vector3.Dot(bendDirection, direction);
        Vector3 helper = Mathf.Abs(direction.x) < 0.9f ? Vector3.right : Vector3.forward;
        Vector3 fallbackBend = Vector3.Cross(direction, helper);
        if (!IsFiniteVector(bendDirection) || bendDirection.sqrMagnitude < 0.00001f)
            bendDirection = fallbackBend;
        bendDirection = SafeNormalized(bendDirection, fallbackBend);

        float along = (upperLength * upperLength - lowerLength * lowerLength + distance * distance) / (2f * distance);
        along = Mathf.Clamp(along, 0f, upperLength);
        float heightSquared = upperLength * upperLength - along * along;
        float height = Mathf.Sqrt(Mathf.Max(0f, heightSquared));
        Vector3 joint = start + direction * along + bendDirection * height;
        if (!IsFiniteVector(joint) || !IsFiniteVector(clampedTarget))
            return;

        AimBone(upper, joint - start);
        AimBone(lower, clampedTarget - lower.position);
    }

    private void AimBone(Transform bone, Vector3 worldDirection)
    {
        if (bone == null || !IsFiniteVector(worldDirection) || worldDirection.sqrMagnitude < 0.000001f
            || !boneBinds.TryGetValue(bone, out BoneBind bind))
            return;
        Quaternion parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
        if (!IsFiniteQuaternion(parentRotation) || !IsFiniteQuaternion(bone.rotation))
            return;
        Vector3 currentWorldDirection = bone.rotation * bind.localDirection;
        if (!IsFiniteVector(currentWorldDirection) || currentWorldDirection.sqrMagnitude < 0.000001f)
            return;
        Quaternion worldDelta = Quaternion.FromToRotation(currentWorldDirection.normalized, worldDirection.normalized);
        Quaternion worldRotation = worldDelta * bone.rotation;
        Quaternion localRotation = Quaternion.Inverse(parentRotation) * worldRotation;
        if (IsFiniteQuaternion(localRotation))
            bone.localRotation = localRotation.normalized;
    }

    private static Quaternion GetGearLeverTargetRotation(int gear)
    {
        float pitch = gear < 0 ? 24f : gear == 0 ? 0f : gear <= 2 ? -19f : 4f;
        float yaw = gear == 1 || gear == 3 ? -15f : gear == 2 || gear == 4 ? 15f : 0f;
        return Quaternion.Euler(pitch, yaw, 0f);
    }

    private Vector3 GetGearGripPositionForGear(int gear)
    {
        if (gearLever == null || gearGrip == null || !IsFiniteVector(gearLever.position) || !IsFiniteVector(gearGrip.position))
            return Vector3.zero;
        Vector3 gripLocal = gearLever.InverseTransformPoint(gearGrip.position);
        Quaternion targetRotation = gearLeverRest * GetGearLeverTargetRotation(gear);
        Vector3 shiftedLocal = gearLever.localPosition + targetRotation * gripLocal;
        return gearLever.parent != null ? gearLever.parent.TransformPoint(shiftedLocal) : shiftedLocal;
    }

    private void ApplyGearLever(float deltaTime)
    {
        if (vehicle == null || gearLever == null || !IsFiniteQuaternion(gearLeverRest))
            return;
        Quaternion target = gearLeverRest * GetGearLeverTargetRotation(vehicle.gear);
        float response = 1f - Mathf.Exp(-10f * Mathf.Max(0f, deltaTime));
        gearLever.localRotation = Quaternion.Slerp(gearLever.localRotation, target, response);
    }

    private void UpdateHeadVisibility()
    {
        if (!IsHeadSpecificRenderer(head, headRenderer))
            return;
        if (viewCamera == null) viewCamera = FindAnyObjectByType<CameraController1912>();
        bool hidden = hideHeadInCockpit && viewCamera != null && viewCamera.CurrentMode == CameraMode.Cockpit;
        if (headRenderer.enabled != !hidden)
            headRenderer.enabled = !hidden;
    }

    private void OnDisable()
    {
        if (IsHeadSpecificRenderer(head, headRenderer))
            headRenderer.enabled = true;
    }

    public static Renderer FindHeadSpecificRenderer(Transform head)
    {
        if (head == null)
            return null;
        foreach (Renderer renderer in head.GetComponentsInChildren<Renderer>(true))
        {
            if (IsHeadSpecificRenderer(head, renderer))
                return renderer;
        }
        return null;
    }

    public static bool IsHeadSpecificRenderer(Transform head, Renderer renderer)
    {
        if (head == null || renderer == null)
            return false;
        Transform rendererTransform = renderer.transform;
        if (rendererTransform != head && !rendererTransform.IsChildOf(head))
            return false;

        Mesh mesh = null;
        if (renderer is MeshRenderer meshRenderer)
        {
            MeshFilter filter = meshRenderer.GetComponent<MeshFilter>();
            if (filter != null)
                mesh = filter.sharedMesh;
        }
        else if (renderer is SkinnedMeshRenderer skinnedRenderer)
        {
            mesh = skinnedRenderer.sharedMesh;
        }

        string objectName = rendererTransform.name.ToLowerInvariant();
        string meshName = mesh != null ? mesh.name.ToLowerInvariant() : string.Empty;
        string identifiers = objectName + " " + meshName;
        if (identifiers.Contains("body") || identifiers.Contains("driver") || identifiers.Contains("character")
            || identifiers.Contains("merged") || identifiers.Contains("whole"))
            return false;
        if (!identifiers.Contains("head") && !identifiers.Contains("face"))
            return false;

        // A joined body skin can sit on the head bone. Its non-head bones prove it is not safe to hide.
        if (renderer is SkinnedMeshRenderer skinned && skinned.bones != null)
        {
            foreach (Transform bone in skinned.bones)
            {
                if (bone == null || bone == head || bone.IsChildOf(head))
                    continue;
                return false;
            }
        }
        return true;
    }

    private Transform ResolveBone(Transform assigned, Dictionary<string, Transform> bones, string exactName, string alias, HumanBodyBones humanBone)
    {
        if (assigned != null)
            return assigned;
        if (bones.TryGetValue(exactName, out Transform bone))
            return bone;
        if (bones.TryGetValue(alias, out bone))
            return bone;
        if (animator != null && animator.isHuman)
            return animator.GetBoneTransform(humanBone);
        return null;
    }

    private static Dictionary<string, Transform> BuildTransformMap(Transform rootTransform)
    {
        Dictionary<string, Transform> result = new Dictionary<string, Transform>(System.StringComparer.OrdinalIgnoreCase);
        if (rootTransform == null)
            return result;
        foreach (Transform child in rootTransform.GetComponentsInChildren<Transform>(true))
        {
            if (!string.IsNullOrEmpty(child.name))
                result[child.name] = child;
        }
        return result;
    }

    private static Transform FindExact(Dictionary<string, Transform> transforms, string name)
    {
        return transforms.TryGetValue(name, out Transform value) ? value : null;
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

    private static Transform FindContains(Dictionary<string, Transform> transforms, string namePart)
    {
        foreach (KeyValuePair<string, Transform> pair in transforms)
        {
            if (pair.Key.Contains(namePart))
                return pair.Value;
        }
        return null;
    }
}
