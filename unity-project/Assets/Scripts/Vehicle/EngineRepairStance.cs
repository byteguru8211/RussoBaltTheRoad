using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Takes the driver out of the car and holds him bent over the open engine bay while the
/// repairs run. The rig is detached from the vehicle, posed with the same two-bone aiming
/// used by <see cref="DriverRigController"/>, and put back on the seat on release.
/// </summary>
[DisallowMultipleComponent]
public class EngineRepairStance : MonoBehaviour
{
    private const float StandDuration = 0.85f;
    private const float HipHeight = 0.97f;

    public bool Active => active;
    public Vector3 WorkPoint { get; private set; }
    public Vector3 StandPoint { get; private set; }
    public bool HasDriver { get; private set; }

    private struct BoneBind
    {
        public Vector3 localDirection;
    }

    private DriverRigController rig;
    private Transform vehicleRoot;
    private Transform driverRoot;
    private Transform originalParent;
    private Vector3 originalLocalPosition;
    private Quaternion originalLocalRotation;
    private Vector3 originalLocalScale;
    private Vector3 seatRootPosition;
    private Vector3 targetRootPosition;
    private Vector3 lookDirection;

    private Transform pelvis;
    private Transform spine;
    private Transform chest;
    private Transform neck;
    private Transform head;
    private Transform leftUpperArm;
    private Transform leftForearm;
    private Transform rightUpperArm;
    private Transform rightForearm;
    private Transform leftThigh;
    private Transform leftShin;
    private Transform rightThigh;
    private Transform rightShin;

    private readonly Dictionary<Transform, Quaternion> restRotations = new Dictionary<Transform, Quaternion>();
    private readonly Dictionary<Transform, BoneBind> binds = new Dictionary<Transform, BoneBind>();

    private bool active;
    private float blend;
    private float poseTime;

    /// <summary>Detaches the driver of the given car. Returns null when the car has no driver rig.</summary>
    public static EngineRepairStance Begin(VehicleController1912 vehicle)
    {
        if (vehicle == null)
            return null;
        DriverRigController driverRig = vehicle.GetComponentInChildren<DriverRigController>(true);
        if (driverRig == null || driverRig.pelvis == null || driverRig.spine == null)
            return null;
        Transform root = driverRig.transform;
        while (root != null && root.parent != null && root.parent != vehicle.transform)
            root = root.parent;
        if (root == null || root.parent != vehicle.transform)
            return null;

        EngineRepairStance stance = vehicle.gameObject.AddComponent<EngineRepairStance>();
        stance.Initialize(vehicle, driverRig, root);
        return stance;
    }

    private void Initialize(VehicleController1912 vehicle, DriverRigController driverRig, Transform root)
    {
        rig = driverRig;
        vehicleRoot = vehicle.transform;
        driverRoot = root;
        originalParent = driverRoot.parent;
        originalLocalPosition = driverRoot.localPosition;
        originalLocalRotation = driverRoot.localRotation;
        originalLocalScale = driverRoot.localScale;

        rig.enabled = false;

        pelvis = rig.pelvis;
        spine = rig.spine;
        chest = rig.chest != null ? rig.chest : rig.spine;
        neck = rig.neck != null ? rig.neck : rig.head;
        head = rig.head;
        leftUpperArm = rig.leftUpperArm;
        leftForearm = rig.leftForearm;
        rightUpperArm = rig.rightUpperArm;
        rightForearm = rig.rightForearm;
        leftThigh = rig.leftThigh;
        leftShin = rig.leftShin;
        rightThigh = rig.rightThigh;
        rightShin = rig.rightShin;

        CacheRest(pelvis);
        CacheRest(spine);
        CacheRest(chest);
        CacheRest(neck);
        CacheRest(head);
        CacheRest(leftUpperArm);
        CacheRest(leftForearm);
        CacheRest(rightUpperArm);
        CacheRest(rightForearm);
        CacheRest(leftThigh);
        CacheRest(leftShin);
        CacheRest(rightThigh);
        CacheRest(rightShin);

        CacheBind(pelvis, spine);
        CacheBind(spine, chest);
        CacheBind(chest, neck);
        CacheBind(neck, head);
        CacheBind(leftUpperArm, leftForearm);
        CacheBind(leftForearm, rig.leftHand);
        CacheBind(rightUpperArm, rightForearm);
        CacheBind(rightForearm, rig.rightHand);
        CacheBind(leftThigh, leftShin);
        CacheBind(leftShin, rig.leftFoot);
        CacheBind(rightThigh, rightShin);
        CacheBind(rightShin, rig.rightFoot);

        Bounds bounds = VehicleBounds(vehicle);
        Vector3 forward = vehicleRoot.forward;
        Vector3 right = vehicleRoot.right;
        WorkPoint = bounds.center + forward * (bounds.extents.z * 0.42f) + Vector3.up * (bounds.extents.y * 0.45f);
        StandPoint = bounds.center + forward * (bounds.extents.z * 0.58f) - right * (bounds.extents.x + 0.45f);
        Vector3 ground = GroundUnder(StandPoint, bounds);
        StandPoint = new Vector3(StandPoint.x, ground.y, StandPoint.z);
        lookDirection = WorkPoint - StandPoint;
        lookDirection.y = 0f;
        if (lookDirection.sqrMagnitude < 0.01f)
            lookDirection = forward;

        seatRootPosition = driverRoot.position;
        Vector3 pelvisTarget = StandPoint + Vector3.up * HipHeight;
        Vector3 pelvisOffset = pelvis != null ? pelvis.position - driverRoot.position : Vector3.zero;
        targetRootPosition = pelvisTarget - pelvisOffset;
        targetRootPosition.y = Mathf.Max(targetRootPosition.y, StandPoint.y + 0.5f);

        driverRoot.SetParent(null, true);
        driverRoot.position = seatRootPosition;

        HasDriver = true;
        active = true;
        blend = 0f;
        poseTime = 0f;
    }

    /// <summary>Puts the driver back on the seat and restores the rig.</summary>
    public void Release()
    {
        if (!active)
            return;
        active = false;
        foreach (KeyValuePair<Transform, Quaternion> pair in restRotations)
            if (pair.Key != null)
                pair.Key.localRotation = pair.Value;
        if (driverRoot != null)
        {
            driverRoot.SetParent(originalParent, false);
            driverRoot.localPosition = originalLocalPosition;
            driverRoot.localRotation = originalLocalRotation;
            driverRoot.localScale = originalLocalScale;
        }
        if (rig != null)
            rig.enabled = true;
        Destroy(this);
    }

    private void LateUpdate()
    {
        if (!active || driverRoot == null)
            return;
        float dt = Time.unscaledDeltaTime;
        poseTime += dt;
        blend = Mathf.MoveTowards(blend, 1f, dt / StandDuration);
        float eased = blend * blend * (3f - 2f * blend);
        driverRoot.position = Vector3.Lerp(seatRootPosition, targetRootPosition, eased);
        ApplyPose(eased);
    }

    private void ApplyPose(float weight)
    {
        if (pelvis == null)
            return;

        Vector3 up = Vector3.up;
        Vector3 toWork = WorkPoint - (chest != null ? chest.position : pelvis.position);
        Vector3 toWorkFlat = toWork;
        toWorkFlat.y = 0f;
        Vector3 bayDirection = toWork.sqrMagnitude > 0.0001f ? toWork.normalized : vehicleRoot.forward;
        Vector3 side = Vector3.Cross(up, lookDirection.sqrMagnitude > 0.0001f ? lookDirection.normalized : vehicleRoot.forward);
        if (side.sqrMagnitude < 0.0001f)
            side = vehicleRoot.right;

        float wrench = Mathf.Sin(poseTime * 2.6f) * 0.05f + Mathf.Sin(poseTime * 5.3f) * 0.015f;
        Vector3 handTarget = WorkPoint + vehicleRoot.right * wrench + vehicleRoot.forward * (Mathf.Cos(poseTime * 1.7f) * 0.03f);

        Aim(pelvis, Vector3.Lerp(up, bayDirection, 0.22f), weight);
        Aim(spine, Vector3.Lerp(up, bayDirection, 0.55f), weight);
        Aim(chest, Vector3.Lerp(up, bayDirection, 0.72f), weight);
        Aim(neck, Vector3.Lerp(bayDirection, Vector3.down, 0.45f), weight);
        Aim(head, Vector3.Lerp(bayDirection, Vector3.down, 0.35f), weight);

        AimArm(leftUpperArm, leftForearm, rig != null ? rig.leftHand : null, handTarget, -side, weight);
        AimArm(rightUpperArm, rightForearm, rig != null ? rig.rightHand : null, handTarget, side, weight);

        Vector3 standDown = (Vector3.down + bayDirection * 0.12f).normalized;
        Aim(leftThigh, standDown, weight);
        Aim(leftShin, Vector3.down, weight);
        Aim(rightThigh, standDown, weight);
        Aim(rightShin, Vector3.down, weight);
    }

    private void AimArm(Transform upperArm, Transform forearm, Transform hand, Vector3 handTarget, Vector3 outward, float weight)
    {
        if (upperArm == null || forearm == null)
            return;
        Vector3 shoulder = upperArm.position;
        Vector3 elbowTarget = Vector3.Lerp(shoulder, handTarget, 0.5f)
            + outward * 0.2f
            + Vector3.down * 0.08f;
        Aim(upperArm, elbowTarget - shoulder, weight);
        Aim(forearm, handTarget - forearm.position, weight);
    }

    private void Aim(Transform bone, Vector3 worldDirection, float weight)
    {
        if (bone == null || weight <= 0f || !IsFinite(worldDirection) || worldDirection.sqrMagnitude < 0.000001f)
            return;
        if (!binds.TryGetValue(bone, out BoneBind bind) || !restRotations.TryGetValue(bone, out Quaternion rest))
            return;
        Quaternion parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
        Vector3 currentDirection = bone.rotation * bind.localDirection;
        if (!IsFinite(currentDirection) || currentDirection.sqrMagnitude < 0.000001f)
            return;
        Quaternion delta = Quaternion.FromToRotation(currentDirection.normalized, worldDirection.normalized);
        Quaternion target = Quaternion.Inverse(parentRotation) * (delta * bone.rotation);
        if (!IsFinite(target))
            return;
        bone.localRotation = Quaternion.Slerp(rest, target.normalized, weight);
    }

    private void CacheRest(Transform bone)
    {
        if (bone != null)
            restRotations[bone] = bone.localRotation;
    }

    private void CacheBind(Transform bone, Transform tip)
    {
        if (bone == null || !restRotations.ContainsKey(bone))
            return;
        Vector3 worldDirection = tip != null ? tip.position - bone.position : bone.up;
        if (!IsFinite(worldDirection) || worldDirection.sqrMagnitude < 0.000001f)
            worldDirection = bone.up;
        worldDirection.Normalize();
        Quaternion parentRotation = bone.parent != null ? bone.parent.rotation : Quaternion.identity;
        Vector3 localDirection = Quaternion.Inverse(bone.localRotation) * Quaternion.Inverse(parentRotation) * worldDirection;
        if (!IsFinite(localDirection) || localDirection.sqrMagnitude < 0.000001f)
            localDirection = Vector3.forward;
        binds[bone] = new BoneBind { localDirection = localDirection.normalized };
    }

    private Bounds VehicleBounds(VehicleController1912 vehicle)
    {
        bool found = false;
        Bounds bounds = new Bounds(vehicle.transform.position, new Vector3(1.8f, 1.4f, 4.2f));
        foreach (Renderer renderer in vehicle.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled)
                continue;
            if (driverRoot != null && renderer.transform.IsChildOf(driverRoot))
                continue;
            if (renderer is ParticleSystemRenderer)
                continue;
            if (!found)
            {
                bounds = renderer.bounds;
                found = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }
        return bounds;
    }

    private Vector3 GroundUnder(Vector3 point, Bounds bounds)
    {
        RaycastHit[] hits = Physics.RaycastAll(point + Vector3.up * 3f, Vector3.down, 30f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;
        bool found = false;
        foreach (RaycastHit hit in hits)
        {
            if (hit.collider == null || hit.collider.transform.IsChildOf(vehicleRoot))
                continue;
            if (hit.point.y > best)
            {
                best = hit.point.y;
                found = true;
            }
        }
        if (found)
            return new Vector3(point.x, best, point.z);
        return new Vector3(point.x, bounds.min.y - 0.25f, point.z);
    }

    private static bool IsFinite(Vector3 value)
    {
        return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z)
            && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z);
    }

    private static bool IsFinite(Quaternion value)
    {
        return !float.IsNaN(value.x) && !float.IsNaN(value.y) && !float.IsNaN(value.z) && !float.IsNaN(value.w)
            && !float.IsInfinity(value.x) && !float.IsInfinity(value.y) && !float.IsInfinity(value.z) && !float.IsInfinity(value.w);
    }
}
