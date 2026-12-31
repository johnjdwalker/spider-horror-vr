using UnityEngine;

/// <summary>Dr. Bob: busy at his bench and laughing, then after you with both arms out.</summary>
public class BobLook : ChaserLook
{
    [SerializeField] Transform torso, head;
    [Tooltip("Upper arm and forearm, left then right.")]
    [SerializeField] Transform[] arms;
    [Tooltip("Thigh, shin and boot, left then right.")]
    [SerializeField] Transform[] legs;

    const float Hips = 0.94f, Thigh = 0.44f, Shin = 0.40f, Ankle = 0.10f;

    float step, lean, raise, turn;

    public override void Pose(Chaser.Mood mood, float since, float speed, float moved, Vector3 lookAt)
    {
        float dt = Time.deltaTime, t = Time.time, soon = 1f - Mathf.Exp(-6f * dt);
        bool chasing = mood == Chaser.Mood.Chasing, noticing = mood == Chaser.Mood.Noticing;
        step += moved / (chasing ? 1.9f : 1.3f) * 2f * Mathf.PI;
        float going = Mathf.Clamp01(speed / 0.7f), quick = Mathf.Clamp01(speed / 3f);
        lean = Mathf.Lerp(lean, chasing ? 14f : mood == Chaser.Mood.Alone ? 8f : noticing ? -9f : 3f, soon);
        raise = Mathf.Lerp(raise, chasing ? 1f : noticing ? 0.75f : 0f, soon);
        float laugh = noticing || Mathf.Sin(t * 0.7f) > 0.55f ? 1f : 0f, bounce = Mathf.Sin(t * 33f) * laugh;

        for (int side = 0; side < 2; side++)
        {
            float walk = step + side * Mathf.PI, s = Mathf.Sin(walk), c = Mathf.Cos(walk);
            float thigh = going * (22f + 20f * quick) * s + 4f, knee = 6f + going * (30f + 45f * quick) * Mathf.Max(0f, c);
            legs[side * 3].localRotation = Quaternion.Euler(90f - thigh, 0f, 0f);
            legs[side * 3 + 1].localRotation = Quaternion.Euler(knee, 0f, 0f);
            legs[side * 3 + 2].localRotation = Quaternion.Euler(-90f + thigh - knee + going * 18f * Mathf.Max(0f, -s), 0f, 0f);
        }
        float lowest = Mathf.Min(Sole(2), Sole(5));
        float hips = legs[0].localPosition.y - lowest;
        foreach (int i in new[] { 0, 3 }) legs[i].localPosition = new Vector3(i == 0 ? -0.09f : 0.09f, hips, 0f);
        torso.localPosition = new Vector3(0f, hips + 0.004f * bounce, 0f);
        torso.localRotation = Quaternion.Euler(lean + 1.2f * bounce, going * 7f * Mathf.Sin(step), 0f);

        for (int side = 0; side < 2; side++)
        {
            float outwards = side == 0 ? -1f : 1f, swing = Mathf.Sin(step + (side == 0 ? Mathf.PI : 0f));
            // At the bench the hands are busy. Walking they swing. After you, they reach.
            float busy = mood == Chaser.Mood.Alone ? 1f : 0f;
            float shoulder = Mathf.Lerp(busy * (42f + 7f * Mathf.Sin(t * 2.3f + side * 2f)) + going * 26f * swing, 92f + 9f * Mathf.Sin(t * 7f + side * 2.2f), raise);
            float elbow = Mathf.Lerp(18f + busy * (48f + 14f * Mathf.Sin(t * 3.1f + side * 1.4f)), noticing ? 75f : 16f + 12f * Mathf.Sin(t * 6f + side), raise);
            arms[side * 2].localRotation = Quaternion.Euler(0f, outwards * Mathf.Lerp(7f, 11f, raise), 0f) * Quaternion.Euler(90f - shoulder, 0f, 0f);
            arms[side * 2 + 1].localRotation = Quaternion.Euler(-elbow, 0f, 0f);
        }

        // He looks round over his shoulder first, and the rest of him follows.
        Vector3 to = torso.InverseTransformPoint(lookAt) - head.localPosition;
        float wanted = noticing || chasing ? Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -80f, 80f) : 12f * Mathf.Sin(t * 0.6f);
        turn = Mathf.Lerp(turn, wanted, 1f - Mathf.Exp(-9f * dt));
        float nod = noticing || chasing ? -Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -35f, 35f) : 14f;
        head.localRotation = Quaternion.Euler(nod + 2.5f * bounce, turn, noticing ? 14f * Mathf.Sin(t * 3f) : 5f * Mathf.Sin(t * 0.9f));
    }

    /// <summary>Both hands go where a player's hands are.</summary>
    public void Reach(Vector3 left, Vector3 right)
    {
        for (int side = 0; side < 2; side++) Stretch(arms[side * 2], arms[side * 2 + 1], side == 0 ? left : right, 0.29f, 0.32f, transform.rotation * new Vector3(side == 0 ? -0.5f : 0.5f, -1f, -0.4f), transform.up);
    }

    float Sole(int boot) => transform.InverseTransformPoint(legs[boot].position).y - Ankle;
}
