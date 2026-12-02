using UnityEngine;

/// <summary>
/// Takes the driver out of the car and holds him bent over the engine bay while the repairs run.
/// The pose comes from the character's own authored clips (walk / idle), so the skinned mesh is
/// never pulled apart by hand-made bone rotations; only the whole body is tilted over the fender.
/// </summary>
[DisallowMultipleComponent]
public class EngineRepairStance : MonoBehaviour
{
    private const float ExitDuration = 1.25f;
    private const float LeanDuration = 0.75f;
    private const float LeanAngle = 36f;
    private const float ArmReach = 32f;
    private const float StandOut = 0.58f;
    private const float AnkleHeight = 0.06f;

    public bool Active => active;
    public bool HasDriver { get; private set; }
    public Vector3 WorkPoint { get; private set; }
    public Vector3 StandPoint { get; private set; }

    private enum Phase { Exiting, Working }

    private DriverRigController rig;
    private Transform vehicleRoot;
    private Transform driverRoot;
    private Transform originalParent;
    private GameObject animatorRoot;
    private Vector3 originalLocalPosition;
    private Quaternion originalLocalRotation;
    private Vector3 originalLocalScale;

    private Vector3 seatPosition;
    private Vector3 standPosition;
    private Vector3 leanPivot;
    private Quaternion seatRotation;
    private Quaternion standRotation;
    private Vector3 bodyRight;

    private AnimationClip idleClip;
    private AnimationClip walkClip;

    private bool active;
    private Phase phase;
    private float phaseTimer;
    private float lean;
    private float idleTime;
    private float workTime;

    /// <summary>Detaches the driver of the given car. Returns null when the car has no driver rig.</summary>
    public static EngineRepairStance Begin(VehicleController1912 vehicle)
    {
        if (vehicle == null)
            return null;
        DriverRigController driverRig = vehicle.GetComponentInChildren<DriverRigController>(true);
        if (driverRig == null || driverRig.pelvis == null || driverRig.root == null || driverRig.idleClip == null)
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
        animatorRoot = rig.animator != null ? rig.animator.gameObject : driverRoot.gameObject;
        if (animatorRoot == null)
            animatorRoot = driverRoot.gameObject;

        rig.enabled = false;

        idleClip = rig.idleClip;
        walkClip = rig.walkClip != null ? rig.walkClip : idleClip;

        // Release the animator so the authored clips can drive the skeleton directly.
        if (rig.animator != null)
            rig.animator.enabled = false;

        VehicleHull(vehicle, out Vector3 hullCenter, out Vector3 hullSize);
        Vector3 standLocal = hullCenter + new Vector3(-hullSize.x * 0.5f - StandOut, 0f, hullSize.z * 0.30f);
        Vector3 workLocal = hullCenter + new Vector3(-hullSize.x * 0.08f, hullSize.y * 0.55f, hullSize.z * 0.30f);
        Vector3 standWorld = vehicle.transform.TransformPoint(standLocal);
        Vector3 workWorld = vehicle.transform.TransformPoint(workLocal);
        Vector3 hullBottom = vehicle.transform.TransformPoint(hullCenter - Vector3.up * hullSize.y * 0.5f);
        float ground = GroundUnder(standWorld, hullBottom.y - 0.25f);
        standWorld = new Vector3(standWorld.x, ground, standWorld.z);
        WorkPoint = workWorld;
        StandPoint = standWorld;

        Vector3 face = WorkPoint - StandPoint;
        face.y = 0f;
        if (face.sqrMagnitude < 0.01f)
            face = vehicle.transform.forward;
        face.Normalize();
        standRotation = Quaternion.LookRotation(face, Vector3.up);
        bodyRight = standRotation * Vector3.right;

        seatPosition = driverRoot.position;
        seatRotation = driverRoot.rotation;

        driverRoot.SetParent(null, true);
        driverRoot.position = seatPosition;

        // Place the driver by his ankles instead of the model pivot, so the shoes always end up
        // on the road no matter where the imported root happens to sit.
        idleClip.SampleAnimation(animatorRoot, 0f);
        float ankleY = LowestAnkleY();
        float lift = ground + AnkleHeight - ankleY;
        standPosition = new Vector3(StandPoint.x, seatPosition.y + lift, StandPoint.z);
        leanPivot = new Vector3(StandPoint.x, ground, StandPoint.z);

        HasDriver = true;
        active = true;
        phase = Phase.Exiting;
        phaseTimer = 0f;
        lean = 0f;
        idleTime = 0f;
        workTime = 0f;
    }

    /// <summary>Puts the driver back on the seat and restores the rig.</summary>
    public void Release()
    {
        if (!active)
            return;
        active = false;
        if (driverRoot != null)
        {
            driverRoot.SetParent(originalParent, false);
            driverRoot.localPosition = originalLocalPosition;
            driverRoot.localRotation = originalLocalRotation;
            driverRoot.localScale = originalLocalScale;
        }
        if (rig != null)
        {
            // Restore the authored seated baseline before the rig takes over its bones again.
            if (rig.seatedClip != null)
                rig.seatedClip.SampleAnimation(animatorRoot, 0f);
            if (rig.animator != null)
                rig.animator.enabled = false;
            rig.enabled = true;
        }
        Destroy(this);
    }

    private void LateUpdate()
    {
        if (!active || driverRoot == null)
            return;
        float dt = Time.unscaledDeltaTime;
        phaseTimer += dt;

        if (phase == Phase.Exiting)
        {
            float t = Mathf.Clamp01(phaseTimer / ExitDuration);
            float eased = t * t * (3f - 2f * t);
            driverRoot.position = Vector3.Lerp(seatPosition, standPosition, eased);
            driverRoot.rotation = Quaternion.Slerp(seatRotation, standRotation, eased);
            SampleWalk(t);
            if (t >= 1f)
            {
                phase = Phase.Working;
                phaseTimer = 0f;
            }
            return;
        }

        driverRoot.position = standPosition;
        driverRoot.rotation = standRotation;
        SampleIdle(dt);

        lean = Mathf.MoveTowards(lean, LeanAngle, LeanAngle / LeanDuration * dt);
        if (lean <= 0.01f)
            return;

        // Tip the whole body over the fender around his feet, then keep the shoes flat.
        driverRoot.RotateAround(leanPivot, bodyRight, lean);
        CounterRotateFeet(lean);
        ReachIntoBay();
    }

    private void SampleWalk(float progress)
    {
        if (walkClip == null)
            return;
        float length = Mathf.Max(0.05f, walkClip.length);
        float time = Mathf.Repeat(progress, 1f) * length;
        walkClip.SampleAnimation(animatorRoot, Mathf.Repeat(time, length));
    }

    private void SampleIdle(float dt)
    {
        idleTime += dt;
        if (idleClip == null || idleClip.length <= 0.01f)
            return;
        idleClip.SampleAnimation(animatorRoot, Mathf.Repeat(idleTime, idleClip.length));
    }

    private void CounterRotateFeet(float angle)
    {
        CounterRotate(rig != null ? rig.leftFoot : null, angle);
        CounterRotate(rig != null ? rig.rightFoot : null, angle);
    }

    private void CounterRotate(Transform bone, float angle)
    {
        if (bone == null)
            return;
        bone.rotation = Quaternion.AngleAxis(-angle, bodyRight) * bone.rotation;
    }

    private void ReachIntoBay()
    {
        workTime += Time.unscaledDeltaTime;
        // Arms swing forward into the engine bay and keep a small working motion.
        float wobble = Mathf.Sin(workTime * 2.3f) * 5f + Mathf.Sin(workTime * 4.7f) * 2f;
        RotateArm(rig != null ? rig.leftUpperArm : null, -(ArmReach + wobble));
        RotateArm(rig != null ? rig.rightUpperArm : null, -(ArmReach - wobble * 0.6f));
        RotateArm(rig != null ? rig.leftForearm : null, -(12f + wobble * 0.5f));
        RotateArm(rig != null ? rig.rightForearm : null, -(12f - wobble * 0.4f));
        // Head follows the hands into the bay.
        RotateArm(rig != null ? rig.neck : null, 10f);
    }

    private void RotateArm(Transform bone, float angle)
    {
        if (bone == null)
            return;
        bone.rotation = Quaternion.AngleAxis(angle, bodyRight) * bone.rotation;
    }

    private float LowestAnkleY()
    {
        float ankle = float.PositiveInfinity;
        if (rig != null)
        {
            if (rig.leftFoot != null)
                ankle = Mathf.Min(ankle, rig.leftFoot.position.y);
            if (rig.rightFoot != null)
                ankle = Mathf.Min(ankle, rig.rightFoot.position.y);
        }
        // No usable foot bones: fall back to the skinned mesh bottom.
        if (float.IsInfinity(ankle))
        {
            foreach (Renderer renderer in driverRoot.GetComponentsInChildren<Renderer>(true))
            {
                if (renderer is ParticleSystemRenderer)
                    continue;
                ankle = Mathf.Min(ankle, renderer.bounds.min.y);
            }
        }
        return float.IsInfinity(ankle) ? seatPosition.y : ankle;
    }

    private static void VehicleHull(VehicleController1912 vehicle, out Vector3 center, out Vector3 size)
    {
        BoxCollider hull = vehicle.GetComponent<BoxCollider>();
        if (hull != null && hull.size.sqrMagnitude > 0.01f)
        {
            center = hull.center;
            size = hull.size;
            return;
        }
        center = new Vector3(0f, 0.7f, 0f);
        size = new Vector3(1.75f, 1.4f, 4.2f);
    }

    private float GroundUnder(Vector3 point, float fallback)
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
        return found ? best : fallback;
    }
}
