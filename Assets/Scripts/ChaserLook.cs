using UnityEngine;

/// <summary>Moves the body of a Chaser.</summary>
public abstract class ChaserLook : MonoBehaviour
{
    /// <summary>Bends an arm so that its end is at a point, or as close as it can get.</summary>
    protected static void Stretch(Transform upper, Transform fore, Vector3 end, float upperLength, float foreLength, Vector3 bend, Vector3 up)
    {
        Vector3 shoulder = upper.position, span = end - shoulder;
        float far = Mathf.Clamp(span.magnitude, Mathf.Abs(upperLength - foreLength) + 0.05f, upperLength + foreLength - 0.005f);
        Vector3 way = span.normalized, aside = Vector3.ProjectOnPlane(bend, way).normalized;
        end = shoulder + way * far;
        float along = (upperLength * upperLength - foreLength * foreLength + far * far) / (2f * far);
        Vector3 elbow = shoulder + way * along + aside * Mathf.Sqrt(Mathf.Max(0f, upperLength * upperLength - along * along));
        upper.rotation = Quaternion.LookRotation(elbow - shoulder, up);
        fore.rotation = Quaternion.LookRotation(end - elbow, up);
    }

    public abstract void Pose(Chaser.Mood mood, float since, float speed, float moved, Vector3 lookAt);
}
