using UnityEngine;

/// <summary>
/// A long, thin body that stoops, with arms that almost reach the floor: the Listener with its great ears,
/// and the skinwalker with its wide eyes. Every limb runs forward from its joint.
/// </summary>
public class ListenerLook : ChaserLook
{
    [SerializeField] Transform torso, head;
    [Tooltip("Left, then right. The skinwalker has none.")]
    [SerializeField] Transform[] ears = new Transform[0];
    [Tooltip("Upper arm and forearm, left then right.")]
    [SerializeField] Transform[] arms;
    [Tooltip("Thigh, shin and foot, left then right.")]
    [SerializeField] Transform[] legs;

    const float UpperArm = 0.46f, Forearm = 0.5f, HipOut = 0.1f, Ankle = 0.075f;

    float step, stoop = 30f, reach, turn, nod, open, sweep, sweepWanted, nextSweep, hipsAt = 1f;

    bool Blind => ears.Length > 0;

    public override void Pose(Chaser.Mood mood, float since, float speed, float moved, Vector3 lookAt)
    {
        float dt = Time.deltaTime, t = Time.time, soon = 1f - Mathf.Exp(-6f * dt);
        bool chasing = mood == Chaser.Mood.Chasing, noticing = mood == Chaser.Mood.Noticing;
        step += moved / (chasing ? 2.3f : 1.35f) * 2f * Mathf.PI;
        float going = Mathf.Clamp01(speed / 0.7f), quick = Mathf.Clamp01(speed / 3f);
        stoop = Mathf.Lerp(stoop, chasing ? 48f : noticing ? 12f : 33f + 3f * Mathf.Sin(t * 0.8f), soon);
        reach = Mathf.Lerp(reach, chasing ? 1f : noticing ? 0.35f : 0f, soon);
        float shiver = noticing ? Mathf.Sin(t * 41f) : 0f;

        for (int side = 0; side < 2; side++)
        {
            float walk = step + side * Mathf.PI, s = Mathf.Sin(walk), c = Mathf.Cos(walk);
            float thigh = 26f + going * (20f + 22f * quick) * s, knee = 44f + going * (24f + 40f * quick) * Mathf.Max(0f, c);
            legs[side * 3].localRotation = Quaternion.Euler(90f - thigh, side == 0 ? -4f : 4f, 0f);
            legs[side * 3 + 1].localRotation = Quaternion.Euler(knee, 0f, 0f);
            legs[side * 3 + 2].localRotation = Quaternion.Euler(-90f + thigh - knee + going * 20f * Mathf.Max(0f, -s), 0f, 0f);
        }
        float hips = legs[0].localPosition.y - Mathf.Min(Sole(2), Sole(5));
        hipsAt = Mathf.Abs(hips - hipsAt) > 0.4f ? hips : Mathf.Lerp(hipsAt, hips, 1f - Mathf.Exp(-25f * dt));
        foreach (int i in new[] { 0, 3 }) legs[i].localPosition = new Vector3(i == 0 ? -HipOut : HipOut, hipsAt, 0f);
        torso.localPosition = Vector3.up * hipsAt;
        torso.localRotation = Quaternion.Euler(stoop + shiver, going * 9f * Mathf.Sin(step), going * 4f * Mathf.Sin(step));

        for (int side = 0; side < 2; side++)
        {
            float out_ = side == 0 ? -1f : 1f, swing = Mathf.Sin(step + (side == 0 ? Mathf.PI : 0f));
            // Hanging down, whatever way the back leans. Chasing, one claw after the other snatches ahead.
            float hang = 6f + going * 24f * swing + 4f * Mathf.Sin(t * 1.1f + side * 2f), snatch = 70f + 38f * Mathf.Sin(step * 0.8f + side * Mathf.PI);
            float shoulder = Mathf.Lerp(hang, snatch, reach), elbow = Mathf.Lerp(22f + 5f * Mathf.Sin(t * 1.6f + side), 34f - 18f * Mathf.Sin(step * 0.8f + side * Mathf.PI), reach);
            arms[side * 2].localRotation = Quaternion.Euler(-stoop, 0f, 0f) * Quaternion.Euler(0f, 0f, out_ * Mathf.Lerp(9f, 14f, reach)) * Quaternion.Euler(90f - shoulder, 0f, 0f);
            arms[side * 2 + 1].localRotation = Quaternion.Euler(-elbow, 0f, 0f);
        }

        // The head. The Listener turns an ear to things, and the skinwalker never looks away.
        if (t > nextSweep)
        {
            sweepWanted = Random.Range(-55f, 55f);
            nextSweep = t + Random.Range(0.8f, 2.8f);
        }
        sweep = Mathf.Lerp(sweep, sweepWanted, 1f - Mathf.Exp(-7f * dt));
        Vector3 to = transform.InverseTransformPoint(lookAt) - transform.InverseTransformPoint(head.position);
        bool aims = noticing || chasing || !Blind;
        float wantedTurn = aims ? Mathf.Clamp(Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg, -75f, 75f) : sweep;
        float wantedNod = aims ? -Mathf.Clamp(Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -40f, 40f) : 6f;
        turn = Mathf.Lerp(turn, wantedTurn, 1f - Mathf.Exp(-9f * dt));
        nod = Mathf.Lerp(nod, wantedNod, 1f - Mathf.Exp(-9f * dt));
        float tilt = Blind ? (aims ? 6f : 14f) * Mathf.Sin(t * 0.7f) : 16f * Mathf.Sin(t * 0.45f) + shiver * 5f;
        head.localRotation = Quaternion.Inverse(torso.localRotation) * Quaternion.Euler(nod + 2f * shiver, turn, tilt);

        // Folded back while it runs, wide open while it listens, and never quite still.
        open = Mathf.Lerp(open, noticing ? 1f : chasing ? 0.25f : 0.62f, 1f - Mathf.Exp(-10f * dt));
        for (int side = 0; side < ears.Length; side++)
        {
            float out_ = side == 0 ? -1f : 1f, flick = 9f * Mathf.Max(0f, Mathf.Sin(t * 1.9f + side * 2.1f) - 0.75f) * 4f;
            ears[side].localRotation = Quaternion.Euler(Mathf.Lerp(-58f, -4f, open) + shiver * 3f, out_ * Mathf.Lerp(38f, -10f, open) + flick, out_ * Mathf.Lerp(4f, -14f, open));
        }
    }

    /// <summary>Both hands go where a player's hands are.</summary>
    public void Reach(Vector3 left, Vector3 right)
    {
        for (int side = 0; side < 2; side++) Stretch(arms[side * 2], arms[side * 2 + 1], side == 0 ? left : right, UpperArm, Forearm, transform.rotation * new Vector3(side == 0 ? -0.6f : 0.6f, -1f, -0.5f), transform.up);
    }

    float Sole(int foot) => transform.InverseTransformPoint(legs[foot].position).y - Ankle;
}
