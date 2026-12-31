using UnityEngine;

/// <summary>
/// Walks a spider: plants each foot, steps when the body has moved on, and bends the legs to fit.
/// Set Threat to 1 to make it rear up with its front legs raised.
/// </summary>
public class SpiderLegs : MonoBehaviour
{
    [SerializeField] Transform body;
    [Tooltip("24 parts: femur, tibia and tarsus for each leg. Left legs front to back, then right legs.")]
    [SerializeField] Transform[] segments;

    [Tooltip("What is there instead in arachnophobia mode.")]
    [SerializeField] Transform blob;

    [Header("Stance (metres)")]
    [SerializeField] float bodyHeight = 0.42f;
    [SerializeField] float stepDistance = 0.3f;
    [SerializeField] float stepSeconds = 0.14f;
    [SerializeField] float stepHeight = 0.16f;

    const float FemurLength = 0.62f, TarsusLength = 0.5f;

    static readonly float[] Angle = { 35f, 70f, 108f, 148f };
    static readonly float[] Scale = { 1f, 0.92f, 0.92f, 1.08f };
    static readonly float[] Reach = { 1.02f, 0.93f, 0.93f, 1.1f };
    static readonly float[] HipForward = { 0.15f, 0.05f, -0.05f, -0.14f };

    readonly Vector3[] planted = new Vector3[8], stepFrom = new Vector3[8];
    readonly float[] stepTime = new float[8];
    Vector3 lastPosition, velocity;
    float threat;

    public float Threat { get; set; }

    bool isBlob;
    float wobble, stretch;

    void OnEnable()
    {
        PlantAll();
        ShowBlob(NoSpiders.On);
    }

    void ShowBlob(bool now)
    {
        if (isBlob && !now) PlantAll();
        isBlob = now;
        body.gameObject.SetActive(!now);
        foreach (Transform segment in segments) segment.gameObject.SetActive(!now);
        blob.gameObject.SetActive(now);
    }

    /// <summary>It slides along in heaves, and swells up when it threatens.</summary>
    void Wobble(float dt)
    {
        float going = Mathf.Clamp01(velocity.magnitude / Mathf.Max(Size, 0.1f));
        wobble += dt * Mathf.Lerp(2.2f, 9f, going);
        stretch = Mathf.Lerp(0.03f, 0.13f, going) * Mathf.Sin(wobble);
        float up = 1f + stretch + threat * (0.28f + 0.03f * Mathf.Sin(Time.time * 31f)), wide = 1f - stretch * 0.5f + 0.1f * threat;
        blob.localScale = new Vector3(wide, up, wide);
        blob.localRotation = Quaternion.Euler(7f * going * Mathf.Cos(wobble), 0f, 3f * Mathf.Sin(wobble * 0.5f));
    }

    void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);
        Vector3 moved = transform.position - lastPosition;
        lastPosition = transform.position;
        if (moved.magnitude > 1f) PlantAll(); // it was teleported
        else velocity = Vector3.Lerp(velocity, moved / dt, 10f * dt);
        threat = Mathf.MoveTowards(threat, Threat, 5f * dt);

        if (isBlob != NoSpiders.On) ShowBlob(NoSpiders.On);
        if (isBlob)
        {
            Wobble(dt);
            return;
        }

        // The body sways as it walks and trembles while threatening.
        float sway = Mathf.Clamp01(velocity.magnitude);
        float tremble = threat * 0.8f * Mathf.Sin(Time.time * 37f);
        body.localPosition = new Vector3(0f, bodyHeight + 0.12f * threat
            + 0.012f * Mathf.Sin(Time.time * 1.7f) + 0.02f * sway * Mathf.Sin(Time.time * 13f), 0f);
        body.localRotation = Quaternion.Euler(-24f * threat + tremble, 0f, 2.5f * sway * Mathf.Sin(Time.time * 6.5f));

        for (int leg = 0; leg < 8; leg++) MoveLeg(leg);
    }

    void MoveLeg(int leg)
    {
        int pair = leg % 4;
        Vector3 home = Home(leg);

        if (stepTime[leg] < 1f)
        {
            stepTime[leg] = Mathf.Min(1f, stepTime[leg] + Time.deltaTime / stepSeconds);
            float t = Mathf.SmoothStep(0f, 1f, stepTime[leg]);
            planted[leg] = Vector3.Lerp(stepFrom[leg], home, t) + Vector3.up * (stepHeight * Size * Mathf.Sin(t * Mathf.PI));
        }
        else if (Vector3.Distance(planted[leg], home) > stepDistance * Size && !OtherGroupStepping(leg))
        {
            stepFrom[leg] = planted[leg];
            stepTime[leg] = 0f;
        }

        Vector3 foot = planted[leg];
        if (pair < 2 && threat > 0f)
        {
            float wave = 0.07f * Mathf.Sin(Time.time * 5f + leg * 1.9f);
            Vector3 raised = transform.TransformPoint(new Vector3(Side(leg) * (0.35f + 0.3f * pair), 1.35f - 0.2f * pair + wave, 0.75f - 0.2f * pair));
            foot = Vector3.Lerp(foot, raised, Mathf.SmoothStep(0f, 1f, threat));
        }
        Bend(leg, foot);
    }

    void Bend(int leg, Vector3 foot)
    {
        int pair = leg % 4;
        float scale = Scale[pair] * Size;
        float raised = pair < 2 ? threat : 0f;
        Vector3 hip = body.TransformPoint(new Vector3(0.15f * Side(leg), -0.03f, HipForward[pair]));
        Vector3 outward = Outward(leg);

        // The last segment slopes down to the floor. When the leg is raised it points up instead.
        Vector3 toAnkle = Vector3.Lerp(Vector3.up * 0.9f - outward * 0.45f, -Vector3.up * 0.9f - outward * 0.3f, raised).normalized;
        Vector3 ankle = foot + toAnkle * (TarsusLength * scale);

        // Two equal segments between hip and ankle, with the knee pushed upwards.
        float length = FemurLength * scale;
        Vector3 span = ankle - hip;
        float reach = Mathf.Min(span.magnitude, 2f * length * 0.999f);
        Vector3 direction = span.normalized;
        ankle = hip + direction * reach;
        Vector3 bend = Vector3.ProjectOnPlane(Vector3.up + outward * (0.2f + raised), direction).normalized;
        Vector3 knee = hip + direction * (reach * 0.5f) + bend * Mathf.Sqrt(length * length - reach * reach * 0.25f);

        Place(segments[leg * 3], hip, knee, bend);
        Place(segments[leg * 3 + 1], knee, ankle, bend);
        Place(segments[leg * 3 + 2], ankle, foot, bend);
    }

    static void Place(Transform segment, Vector3 from, Vector3 to, Vector3 up) =>
        segment.SetPositionAndRotation(from, Quaternion.LookRotation(to - from, up));

    bool OtherGroupStepping(int leg)
    {
        for (int other = 0; other < 8; other++)
            if (Group(other) != Group(leg) && stepTime[other] < 1f) return true;
        return false;
    }

    // Neighbouring legs belong to different groups, so four feet are always on the floor.
    static int Group(int leg) => (leg % 4 + leg / 4) % 2;
    static float Side(int leg) => leg < 4 ? -1f : 1f;

    Vector3 Outward(int leg) => transform.rotation * Quaternion.Euler(0f, Side(leg) * Angle[leg % 4], 0f) * Vector3.forward;
    Vector3 Home(int leg) => transform.position + Outward(leg) * (Reach[leg % 4] * Size) + velocity * 0.12f;
    float Size => transform.lossyScale.y;

    void PlantAll()
    {
        velocity = Vector3.zero;
        lastPosition = transform.position;
        for (int leg = 0; leg < 8; leg++)
        {
            planted[leg] = Home(leg);
            stepTime[leg] = 1f;
        }
    }
}
