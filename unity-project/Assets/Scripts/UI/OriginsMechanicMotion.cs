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
        float time = Time.time * (activity % 3 == 0 ? 1.25f : 0.78f) + phase;
        float reach = activity % 3 == 0 ? 1f : 0.58f;
        float work = Mathf.Sin(time) * reach;
        float counter = Mathf.Sin(time * 0.63f + 0.9f) * reach;
        Apply(upperArmLeft, upperArmLeftRest, new Vector3(0f, work * 2.8f, -work * 4.2f));
        Apply(upperArmRight, upperArmRightRest, new Vector3(0f, counter * 2.2f, counter * 3.4f));
        Apply(forearmLeft, forearmLeftRest, new Vector3(work * 3.5f, 0f, work * 1.8f));
        Apply(forearmRight, forearmRightRest, new Vector3(counter * 2.8f, 0f, -counter * 1.8f));
        Apply(spine, spineRest, new Vector3(0.6f + counter * 0.55f, 0f, Mathf.Sin(time * 0.5f) * 0.7f));
    }

    private static void Apply(Transform bone, Quaternion rest, Vector3 degrees)
    {
        if (bone != null)
            bone.localRotation = rest * Quaternion.Euler(degrees);
    }
}
