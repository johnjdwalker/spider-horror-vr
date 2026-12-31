using UnityEngine;

/// <summary>A monster that floats in one of Dr. Bob's tubes.</summary>
public class Specimen : MonoBehaviour
{
    [Tooltip("For the deer, which twitches.")]
    [SerializeField] ChaserLook look;
    [SerializeField] float turns = 9f, bobs = 0.05f;

    Vector3 home;
    float yaw, offset;

    void Start()
    {
        home = transform.localPosition;
        yaw = transform.localEulerAngles.y;
        offset = home.x * 1.7f + home.z;
    }

    void Update()
    {
        Vector3 viewer = Camera.main.transform.position;
        if ((viewer - transform.position).sqrMagnitude > 400f) return;
        float t = Time.time + offset;
        transform.localPosition = home + Vector3.up * (bobs * Mathf.Sin(t * 0.9f));
        transform.localRotation = Quaternion.Euler(2f * Mathf.Sin(t * 0.7f), yaw + turns * Mathf.Sin(t * 0.4f), 2f * Mathf.Sin(t * 0.53f));
        if (look != null) look.Pose(Chaser.Mood.Alone, t, 0f, 0f, viewer);
    }
}
