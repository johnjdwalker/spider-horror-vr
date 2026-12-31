using UnityEngine;

/// <summary>A broken animatronic. It stands dead still, jerks now and then, and opens its mouth wide when it goes for someone.</summary>
public class AnimatronicLook : MonoBehaviour
{
    [SerializeField] Transform body, head, jaw;
    [Tooltip("Upper arm and forearm, left then right.")]
    [SerializeField] Transform[] arms;
    [Tooltip("Thigh and shin, left then right.")]
    [SerializeField] Transform[] legs;

    public bool Attacks { get; set; }
    /// <summary>0 on its stage, 1 on its way, 2 at the door.</summary>
    public int Mood { get; set; }
    public Vector3? LookAt { get; set; }

    float jerkUntil, nextJerk, jerk, side, seed;
    float mouth, reach;
    Quaternion turned = Quaternion.identity;
    bool snap = true;

    void Awake() => seed = Random.value * 10f;

    /// <summary>It is somewhere else now, in another pose.</summary>
    public void Twitch()
    {
        side = Random.Range(-1f, 1f);
        snap = true;
    }

    void LateUpdate()
    {
        float t = Time.time + seed;
        if (Time.time > nextJerk)
        {
            jerkUntil = Time.time + 0.16f;
            nextJerk = Time.time + Random.Range(1.2f, 5f);
            jerk = Random.Range(-14f, 14f);
        }
        float now = Time.time < jerkUntil ? jerk * Mathf.Sin((jerkUntil - Time.time) * 70f) : 0f;
        float share = snap ? 1f : 1f - Mathf.Exp(-14f * Time.deltaTime);
        snap = false;
        mouth = Mathf.Lerp(mouth, Attacks ? 42f + 8f * Mathf.Sin(t * 40f) : Mood == 2 ? 20f : 5f, share);
        reach = Mathf.Lerp(reach, Attacks ? 1f : Mood == 2 ? 0.25f : 0f, share);
        float shake = Attacks ? 5f * Mathf.Sin(t * 47f) : 0f;

        body.localRotation = Quaternion.Euler(Mathf.Lerp(3f, 16f, reach), side * 9f, side * 4f + shake * 0.4f);
        Quaternion wanted = body.rotation * Quaternion.Euler(6f, side * 20f, side * 17f);
        if (LookAt.HasValue)
        {
            Vector3 way = LookAt.Value - (head.position + Vector3.up * 0.18f);
            if (way.sqrMagnitude > 0.01f && Vector3.Angle(transform.forward, way) < 85f) wanted = Quaternion.LookRotation(way) * Quaternion.Euler(0f, 0f, side * 22f);
        }
        turned = Quaternion.Slerp(turned, wanted, share);
        head.rotation = turned * Quaternion.Euler(shake, now + shake, now * 0.7f);
        jaw.localRotation = Quaternion.Euler(mouth, 0f, 0f);
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? -1f : 1f, up = Mathf.Lerp(8f + 10f * side * s, 96f, reach);
            arms[i * 2].localRotation = Quaternion.Euler(0f, 0f, s * Mathf.Lerp(15f, 24f, reach)) * Quaternion.Euler(90f - up + shake * s, 0f, 0f);
            arms[i * 2 + 1].localRotation = Quaternion.Euler(-Mathf.Lerp(24f + now * 0.5f, 38f, reach), 0f, 0f);
            float swing = 6f * side * s;
            legs[i * 2].localRotation = Quaternion.Euler(90f - swing, s * 3f, 0f);
            legs[i * 2 + 1].localRotation = Quaternion.Euler(Mathf.Max(0f, swing), 0f, 0f) * Quaternion.Euler(0f, 0f, 180f);
        }
    }
}
