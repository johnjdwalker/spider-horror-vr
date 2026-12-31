using UnityEngine;

/// <summary>A mannequin that only stands there. When nobody looks its head turns towards the player, and that is all it does.</summary>
public class Statue : MonoBehaviour
{
    [SerializeField] MannequinBody body;
    [SerializeField] int pose = MannequinBody.Standing;
    [SerializeField] float notices = 11f;

    Transform eyes;
    float next;

    void Start()
    {
        eyes = Camera.main.transform;
        next = Time.time + Random.Range(1f, 4f);
    }

    void Update()
    {
        if (Time.time < next) return;
        next = Time.time + Random.Range(0.8f, 3f);
        Vector3 to = eyes.position - body.Head.position;
        if (to.magnitude > notices || to.magnitude < 0.5f || Vector3.Angle(eyes.forward, -to) < 70f) return;
        Vector3 local = body.Head.parent.InverseTransformDirection(to);
        float yaw = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -80f, 80f);
        float pitch = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -25f, 25f);
        body.Head.localRotation = Quaternion.Euler(pitch, yaw, 0f);
    }
}
