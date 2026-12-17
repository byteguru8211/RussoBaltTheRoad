using UnityEngine;

/// <summary>Small, restrained workshop motions for the mechanics in the origins vignette.</summary>
public sealed class OriginsMechanicMotion : MonoBehaviour
{
    private Transform upperArmLeft;
    private Transform upperArmRight;
    private Transform forearmLeft;
    private Transform forearmRight;
    private Transform spine;
    private Quaternion upperArmLeftRest;
    private Quaternion upperArmRightRest;
    private Quaternion forearmLeftRest;
    private Quaternion forearmRightRest;
    private Quaternion spineRest;
    private int activity;
    private float phase;

    private void Awake()
    {
        BindRig();
    }

    public void SetActivity(int value)
    {
        activity = Mathf.Max(0, value);
        phase = activity * 1.71f;
        if (upperArmLeft == null) BindRig();
    }

    private void BindRig()
    {
        upperArmLeft = FindBone("UpperArm.L");
        upperArmRight = FindBone("UpperArm.R");
        forearmLeft = FindBone("Forearm.L");
        forearmRight = FindBone("Forearm.R");
        spine = FindBone("Spine");
        if (upperArmLeft != null) upperArmLeftRest = upperArmLeft.localRotation;
        if (upperArmRight != null) upperArmRightRest = upperArmRight.localRotation;
        if (forearmLeft != null) forearmLeftRest = forearmLeft.localRotation;
        if (forearmRight != null) forearmRightRest = forearmRight.localRotation;
        if (spine != null) spineRest = spine.localRotation;
    }

    private Transform FindBone(string boneName)
    {
        foreach (Transform child in GetComponentsInChildren<Transform>(true))
            if (string.Equals(child.name, boneName, System.StringComparison.OrdinalIgnoreCase))
                return child;
        return null;
    }

    private void LateUpdate()
    {
        int workStyle = activity % 3;
        float time = Time.time * (workStyle == 0 ? 1.15f : workStyle == 1 ? 0.78f : 0.52f) + phase;
        float work = Mathf.Sin(time);
        float counter = Mathf.Sin(time * 0.63f + 0.9f);
        if (workStyle == 0)
        {
            // Alternating, measured wrench strokes at waist height.
            Apply(upperArmLeft, upperArmLeftRest, new Vector3(-7f + work * 8f, -4f, -8f - work * 9f));
            Apply(upperArmRight, upperArmRightRest, new Vector3(-12f + counter * 7f, 5f, 9f + counter * 8f));
            Apply(forearmLeft, forearmLeftRest, new Vector3(-13f - work * 12f, 0f, 2f));
            Apply(forearmRight, forearmRightRest, new Vector3(-18f + counter * 10f, 0f, -2f));
            Apply(spine, spineRest, new Vector3(4f + counter * 2f, 0f, Mathf.Sin(time * 0.5f) * 1.5f));
        }
        else if (workStyle == 1)
        {
            // A mechanic holds a part with one hand and reaches with the other.
            Apply(upperArmLeft, upperArmLeftRest, new Vector3(-2f + counter * 4f, -2f, -16f + counter * 5f));
            Apply(upperArmRight, upperArmRightRest, new Vector3(-13f + work * 5f, 4f, 12f + work * 5f));
            Apply(forearmLeft, forearmLeftRest, new Vector3(-10f + work * 8f, 0f, 3f));
            Apply(forearmRight, forearmRightRest, new Vector3(-23f + counter * 8f, 0f, -2f));
            Apply(spine, spineRest, new Vector3(5f + counter * 1.5f, 0f, 1f));
        }
        else
        {
            // An inspecting mechanic leans in, then straightens and gestures toward the chassis.
            Apply(upperArmLeft, upperArmLeftRest, new Vector3(-5f + work * 3f, -5f, -12f - work * 8f));
            Apply(upperArmRight, upperArmRightRest, new Vector3(-6f + counter * 3f, 4f, 11f + counter * 6f));
            Apply(forearmLeft, forearmLeftRest, new Vector3(-9f + work * 5f, 0f, 2f));
            Apply(forearmRight, forearmRightRest, new Vector3(-8f + counter * 5f, 0f, -2f));
            Apply(spine, spineRest, new Vector3(2f + Mathf.Sin(time * 0.5f) * 3.5f, 0f, 0f));
        }
    }

    private static void Apply(Transform bone, Quaternion rest, Vector3 degrees)
    {
        if (bone != null)
            bone.localRotation = rest * Quaternion.Euler(degrees);
    }
}
