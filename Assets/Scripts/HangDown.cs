using UnityEngine;

/// <summary>Melted cheese always runs down, however the limb it covers is turned.</summary>
public class HangDown : MonoBehaviour
{
    void OnEnable() => LateUpdate();

    void LateUpdate()
    {
        // Keep facing the way the end faces, but only around the upright axis.
        Vector3 facing = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (facing.sqrMagnitude < 0.01f) facing = Vector3.ProjectOnPlane(transform.parent.forward, Vector3.up);
        if (facing.sqrMagnitude < 0.01f) facing = Vector3.forward;
        transform.rotation = Quaternion.LookRotation(facing, Vector3.up);
    }
}
