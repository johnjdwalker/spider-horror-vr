using UnityEngine;

/// <summary>
/// Moves the skeleton. In its cage it holds the bars, rattles them and looks at whoever is nearest.
/// Out of it, it comes along with stiff steps, its arms held out and its jaw clacking. Every limb hangs straight down from its joint.
/// </summary>
public class SkeletonLook : ChaserLook
{
    [SerializeField] Transform hip, head, jaw;
    [Tooltip("Left, then right.")]
    [SerializeField] Transform[] upper, fore, thigh, shin;

    const float Thigh = 0.43f, Shin = 0.468f, HipDrop = 0.07f;

    /// <summary>Holds on to the bars in front of it.</summary>
    public bool Caged { get; set; }

    float step, reach, grab, turn, nod, lean, nextShake, shakeUntil;

    /// <summary>It is shaking the bars now.</summary>
    public bool Shaking => Caged && Time.time < shakeUntil;

    public override void Pose(Chaser.Mood mood, float since, float speed, float moved, Vector3 lookAt)
    {
        float dt = Time.deltaTime, t = Time.time, soon = 1f - Mathf.Exp(-6f * dt);
        bool chasing = !Caged && mood == Chaser.Mood.Chasing, noticing = !Caged && mood == Chaser.Mood.Noticing;
        if (Caged && t > nextShake)
        {
            shakeUntil = t + Random.Range(0.7f, 1.5f);
            nextShake = shakeUntil + Random.Range(3f, 7f);
        }
        float rattle = Shaking || noticing ? Mathf.Sin(t * 43f) : 0f;
        step += moved / 1.25f * Mathf.PI;
        float going = Mathf.Clamp01(speed / 0.8f);
        reach = Mathf.Lerp(reach, chasing ? 1f : 0f, soon);
        grab = Mathf.Lerp(grab, Caged ? 1f : 0f, soon);
        lean = Mathf.Lerp(lean, chasing ? 11f : Caged ? 9f : 3f, soon);

        // It walks like a puppet: a stiff leg swings ahead, then the knee gives.
        float left = Leg(0, going), right = Leg(1, going);
        hip.localPosition = new Vector3(0.012f * rattle, Mathf.Max(left, right) + HipDrop, 0f);
        hip.localRotation = Quaternion.Euler(lean + 1.6f * rattle, going * 10f * Mathf.Sin(step), going * 5f * Mathf.Cos(step) + 1.5f * Mathf.Sin(t * 0.9f));
        Quaternion upright = Quaternion.Inverse(hip.localRotation);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f, s = Mathf.Sin(step + i * Mathf.PI), c = Mathf.Cos(step + i * Mathf.PI);
            thigh[i].localRotation = upright * Quaternion.Euler(-going * 27f * s, 0f, side * 2f);
            shin[i].localRotation = Quaternion.Euler(3f + going * 42f * Mathf.Max(0f, c), 0f, 0f);

            float hang = going * -18f * s + 3f * Mathf.Sin(t * 1.3f + i * 2f);
            float snatch = 82f + 20f * Mathf.Sin(t * 5.2f + i * Mathf.PI);
            float shoulder = Mathf.Lerp(Mathf.Lerp(hang, snatch, reach), 62f + 5f * rattle, grab);
            float elbow = Mathf.Lerp(Mathf.Lerp(12f, 22f - 18f * Mathf.Sin(t * 5.2f + i * Mathf.PI), reach), 48f + 6f * rattle, grab);
            upper[i].localRotation = Quaternion.Euler(0f, 0f, side * Mathf.Lerp(7f, 11f, Mathf.Max(reach, grab))) * Quaternion.Euler(-shoulder - lean, 0f, 0f);
            fore[i].localRotation = Quaternion.Euler(-elbow, 0f, 0f);
        }

        Vector3 to = transform.InverseTransformPoint(lookAt) - transform.InverseTransformPoint(head.position);
        turn = Mathf.Lerp(turn, Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -85f, 85f), soon);
        nod = Mathf.Lerp(nod, -Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -35f, 35f), soon);
        head.localRotation = upright * Quaternion.Euler(nod + 3f * rattle, turn, 9f * Mathf.Sin(t * 0.8f) + 5f * rattle);
        float clack = chasing ? 14f * Mathf.Abs(Mathf.Sin(t * 9f)) : 3f * Mathf.Max(0f, Mathf.Sin(t * 1.4f));
        jaw.localRotation = Quaternion.Euler(noticing ? 30f + 4f * rattle : Shaking ? 16f + 10f * rattle : clack, 0f, 0f);
    }

    /// <summary>How far below the hip this leg comes.</summary>
    float Leg(int i, float going)
    {
        float swing = going * 27f * Mathf.Sin(step + i * Mathf.PI), knee = 3f + going * 42f * Mathf.Max(0f, Mathf.Cos(step + i * Mathf.PI));
        return Thigh * Mathf.Cos(swing * Mathf.Deg2Rad) + Shin * Mathf.Cos((swing - knee) * Mathf.Deg2Rad);
    }
}
