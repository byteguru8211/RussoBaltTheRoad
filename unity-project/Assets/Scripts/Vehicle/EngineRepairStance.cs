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
    private const float LeanDuration = 0.6f;
    private const float LeanAngle = 18f;
    // Running board and hood dimensions are common to the authored vehicle models.
    private const float BoardCentre = 0.69f;
    private const float BoardTop = 0.48f;
    private const float BoardForward = 0.95f;
    private const float HoodTop = 1.04f;
    // Distance from the ankle joint down to the sole, so the shoes rest on the board.
    private const float AnkleHeight = 0.06f;
    private const float ArmLift = 22f;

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

        // The car pivot sits on the road surface between the axles. The old code used the lowest
        // renderer bound, but the mudguards hang below the tyres, so the board was placed 16 cm
        // too low and the driver's shoes ended up under it.
        float roadY = vehicle.transform.position.y;
        float stepY = roadY + BoardTop;
        float boardSide = DriverSide(vehicle.transform);
        Vector3 center = vehicle.transform.position;
        Vector3 standWorld = center
            + vehicle.transform.right * (BoardCentre * boardSide)
            + vehicle.transform.forward * BoardForward;
        Vector3 workWorld = center
            + vehicle.transform.right * (0.20f * boardSide)
            + vehicle.transform.forward * BoardForward
            + Vector3.up * (HoodTop - roadY);
        // Prefer the authored running-board mesh: its top face is the real step height.
        foreach (Renderer renderer in vehicle.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled) continue;
            if (renderer.name.IndexOf("RunningBoard", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
            stepY = Mathf.Max(stepY, renderer.bounds.max.y);
        }
        standWorld = new Vector3(standWorld.x, stepY, standWorld.z);
        WorkPoint = new Vector3(workWorld.x, roadY + HoodTop, workWorld.z);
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

        // Place the driver by the soles of his shoes instead of the model pivot. The idle clip is
        // sampled at several phases so no frame of the loop can push a foot through the board.
        float lowestSole = float.PositiveInfinity;
        float clipLength = idleClip != null ? Mathf.Max(0.05f, idleClip.length) : 0.05f;
        for (int phase = 0; phase < 4; phase++)
        {
            idleClip.SampleAnimation(animatorRoot, clipLength * phase / 4f);
            lowestSole = Mathf.Min(lowestSole, LowestSoleY());
        }
        idleClip.SampleAnimation(animatorRoot, 0f);
        if (float.IsInfinity(lowestSole) || float.IsNaN(lowestSole))
            lowestSole = seatPosition.y;
        float lift = stepY + 0.005f - lowestSole;
        standPosition = new Vector3(StandPoint.x, seatPosition.y + lift, StandPoint.z);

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

        // Only the upper body folds over the engine bay; his feet and hips stay where they are.
        BendTorso(lean);
        LiftArms();
    }

    private void BendTorso(float degrees)
    {
        RotateBone(rig != null ? rig.spine : null, degrees * 0.58f);
        RotateBone(rig != null ? rig.chest : null, degrees * 0.42f);
        RotateBone(rig != null ? rig.neck : null, degrees * 0.12f);
    }

    private void LiftArms()
    {
        workTime += Time.unscaledDeltaTime;
        float wobble = Mathf.Sin(workTime * 2.6f) * 4f + Mathf.Sin(workTime * 5.1f) * 1.5f;
        RotateBone(rig != null ? rig.leftUpperArm : null, -(ArmLift + wobble));
        RotateBone(rig != null ? rig.rightUpperArm : null, -(ArmLift - wobble * 0.7f));
        RotateBone(rig != null ? rig.leftForearm : null, -(9f + wobble * 0.5f));
        RotateBone(rig != null ? rig.rightForearm : null, -(9f - wobble * 0.5f));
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

    private float LowestSoleY()
    {
        // The ankle joint sits above the sole. Measure that gap from the skinned mesh at the same
        // pose, so the shoes rest exactly on the board instead of hovering or sinking.
        float ankle = float.PositiveInfinity;
        if (rig != null)
        {
            if (rig.leftFoot != null)
                ankle = Mathf.Min(ankle, rig.leftFoot.position.y);
            if (rig.rightFoot != null)
                ankle = Mathf.Min(ankle, rig.rightFoot.position.y);
        }
        float meshBottom = float.PositiveInfinity;
        foreach (Renderer renderer in driverRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || !renderer.enabled)
                continue;
            if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
                continue;
            meshBottom = Mathf.Min(meshBottom, renderer.bounds.min.y);
        }
        if (!float.IsInfinity(ankle) && !float.IsInfinity(meshBottom))
            return Mathf.Min(meshBottom, ankle - Mathf.Max(0.04f, ankle - meshBottom));
        if (!float.IsInfinity(meshBottom))
            return meshBottom;
        if (!float.IsInfinity(ankle))
            return ankle - 0.075f;
        return seatPosition.y;
    }

    private static float DriverSide(Transform vehicle)
    {
        Transform seat = FindDeep(vehicle, "RB_DriverSeat") ?? FindDeep(vehicle, "DriverSeat");
        if (seat == null)
            return 1f;
        float x = vehicle.InverseTransformPoint(seat.position).x;
        return x < 0f ? -1f : 1f;
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null)
            return null;
        if (root.name == name)
            return root;
        foreach (Transform child in root)
        {
            Transform match = FindDeep(child, name);
            if (match != null)
                return match;
        }
        return null;
    }

    private static Bounds WorldBounds(Transform root)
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
        return world;
    }

}
