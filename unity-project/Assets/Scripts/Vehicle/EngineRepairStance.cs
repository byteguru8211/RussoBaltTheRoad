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
    private const float LeanDuration = 0.7f;
    private const float LeanAngle = 20f;
    private const float BoardInset = 0.16f;
    private const float AnkleHeight = 0.01f;
    private const float ArmLift = 14f;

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

        // The models carry a running board along each side: its centre is just inside the widest
        // point of the car and its top sits at axle height, a hand above the road.
        Bounds local = LocalBounds(vehicle.transform);
        float boardX = Mathf.Max(0.55f, local.max.x - BoardInset);
        float frontZ = Mathf.Clamp(local.max.z * 0.48f, 0.55f, local.max.z - 0.45f);
        // The hood surface sits about a metre above the road on every period car.
        float hoodY = local.min.y + Mathf.Clamp(local.max.z * 0.25f, 0.9f, 1.15f);
        Vector3 standWorld = vehicle.transform.TransformPoint(new Vector3(-boardX, 0f, frontZ));
        Vector3 workWorld = vehicle.transform.TransformPoint(new Vector3(-0.20f, hoodY, frontZ));
        // The body sits too high for a man on the road, so he climbs onto the running board.
        float stepY = RunningBoardHeight(vehicle, local, vehicle.transform);
        standWorld = new Vector3(standWorld.x, stepY, standWorld.z);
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

        // Place the driver by his ankles instead of the model pivot, so the shoes land on the
        // running board no matter where the imported root happens to sit.
        idleClip.SampleAnimation(animatorRoot, 0f);
        float ankleY = LowestAnkleY();
        float lift = stepY + AnkleHeight - ankleY;
        standPosition = new Vector3(StandPoint.x, seatPosition.y + lift, StandPoint.z);
        leanPivot = new Vector3(StandPoint.x, stepY, StandPoint.z);

        HasDriver = true;
        active = true;
        phase = Phase.Exiting;
        phaseTimer = 0f;
        lean = 0f;
        idleTime = 0f;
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
        LiftArms();
    }

    private void LiftArms()
    {
        RotateBone(rig != null ? rig.leftUpperArm : null, -ArmLift);
        RotateBone(rig != null ? rig.rightUpperArm : null, -ArmLift);
    }

    private void RotateBone(Transform bone, float degrees)
    {
        if (bone == null)
            return;
        bone.rotation = Quaternion.AngleAxis(degrees, bodyRight) * bone.rotation;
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

    private static float RunningBoardHeight(VehicleController1912 vehicle, Bounds local, Transform root)
    {
        // The board top is level with the wheel centre, so the axle height is the honest reference.
        if (vehicle.rearLeft != null)
            return vehicle.rearLeft.transform.position.y + 0.02f;
        return root.TransformPoint(new Vector3(0f, local.min.y + 0.16f, 0f)).y;
    }

    private static Bounds LocalBounds(Transform root)
    {
        bool found = false;
        Bounds world = new Bounds(root.position, new Vector3(1.8f, 1.4f, 4.2f));
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled)
                continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                continue;
            if (!found)
            {
                world = renderer.bounds;
                found = true;
            }
            else
            {
                world.Encapsulate(renderer.bounds);
            }
        }
        if (!found)
            return new Bounds(Vector3.zero, new Vector3(1.8f, 1.4f, 4.2f));

        Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
        Vector3 max = new Vector3(float.MinValue, float.MinValue, float.MinValue);
        for (int corner = 0; corner < 8; corner++)
        {
            Vector3 offset = new Vector3(
                (corner & 1) == 0 ? -world.extents.x : world.extents.x,
                (corner & 2) == 0 ? -world.extents.y : world.extents.y,
                (corner & 4) == 0 ? -world.extents.z : world.extents.z);
            Vector3 point = root.InverseTransformPoint(world.center + offset);
            min = Vector3.Min(min, point);
            max = Vector3.Max(max, point);
        }
        return new Bounds((min + max) * 0.5f, max - min);
    }

}
