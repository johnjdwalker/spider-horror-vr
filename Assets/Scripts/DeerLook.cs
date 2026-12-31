using UnityEngine;

/// <summary>
/// The deer: it stands and creeps about on its hind legs with its neck broken, and drops onto all four to run.
/// Every joint only bends forwards and back. The hips are put as high as the lowest hoof needs.
/// </summary>
public class DeerLook : ChaserLook
{
    [SerializeField] Transform body, head;
    [Tooltip("Thigh, shank and foot of the left hind leg, then of the right one.")]
    [SerializeField] Transform[] hind;
    [Tooltip("Upper and lower part of the left front leg, then of the right one.")]
    [SerializeField] Transform[] front;

    const float UprightPitch = 68f, HoofBack = 0.425f, HoofFront = 0.685f, Stride = 3.1f;

    /// <summary>Which way the face looks in the head's own space (the model hangs askew on its neck), and where it is.</summary>
    public static readonly Vector3 Snout = new Vector3(-0.287f, -0.116f, 0.951f);
    static readonly Vector3 Face = new Vector3(-0.25f, 0.37f, 0.3f);

    float aim, upright = 1f, step, jerk, jerkWanted, nextJerk;

    public override void Pose(Chaser.Mood mood, float since, float speed, float moved, Vector3 lookAt)
    {
        float dt = Time.deltaTime;
        bool running = mood == Chaser.Mood.Chasing && since > 0.05f;
        upright = Mathf.MoveTowards(upright, running ? 0f : 1f, dt / (running ? 0.35f : 0.9f));
        float up = Mathf.SmoothStep(0f, 1f, upright), down = 1f - up;
        step += moved / (running ? Stride : 0.9f) * 2f * Mathf.PI;
        float going = Mathf.Clamp01(speed / (running ? 2f : 0.6f)), t = Time.time;

        // The head twitches now and then, and shakes while it screeches.
        if (t > nextJerk)
        {
            jerkWanted = Random.Range(-28f, 28f);
            nextJerk = t + Random.Range(0.4f, 3f);
        }
        jerk = Mathf.Lerp(jerk, jerkWanted, 1f - Mathf.Exp(-22f * dt));
        float shake = mood == Chaser.Mood.Noticing ? 1f : 0f;

        float pitch = up * (UprightPitch + 2.5f * Mathf.Sin(t * 1.1f) - 8f * shake * Mathf.Sin(Mathf.Min(1f, since) * Mathf.PI)) + down * going * 9f * Mathf.Sin(step + 0.6f);
        body.localRotation = Quaternion.Euler(-pitch, 0f, up * 3f * Mathf.Sin(t * 0.8f) + up * going * 6f * Mathf.Sin(step));
        // The broken neck turns the face aside. When it has seen somebody, it looks straight at them, however the body leans.
        bool seen = mood != Chaser.Mood.Alone && mood != Chaser.Mood.Wandering;
        head.localRotation = Quaternion.Euler(up * 55f + down * 12f, 20f, 0f);
        aim = Mathf.MoveTowards(aim, seen ? 1f : 0f, dt * 4f);
        if (aim > 0f)
        {
            var turn = Quaternion.FromToRotation(head.TransformDirection(Snout), lookAt - head.TransformPoint(Face));
            turn.ToAngleAxis(out float angle, out var axis);
            if (angle > 180f) { angle = 360f - angle; axis = -axis; }
            if (angle > 0.01f) head.rotation = Quaternion.AngleAxis(Mathf.Min(angle, 75f) * Mathf.SmoothStep(0f, 1f, aim), axis) * head.rotation;
        }
        // Twitching rolls the head about the snout, so that the eyes stay on their prey.
        float twitch = Mathf.Lerp(jerk, jerk * 0.5f, aim) + shake * 7f * Mathf.Sin(t * 47f);
        head.localRotation *= Quaternion.AngleAxis(twitch, Snout) * Quaternion.Euler(shake * 5f * Mathf.Sin(t * 39f), Mathf.Lerp(jerk, 0f, aim), 0f);

        for (int side = 0; side < 2; side++)
        {
            float phase = step + side * 0.7f, walk = step + side * Mathf.PI;
            // Running: the hind pair and the front pair take turns.
            float runThigh = 12f + 46f * Mathf.Sin(phase), runShank = -58f - 26f * Mathf.Cos(phase), runFoot = 44f + 22f * Mathf.Sin(phase + 0.8f);
            float upThigh = 32f + going * 24f * Mathf.Sin(walk), upShank = -66f - going * 18f * Mathf.Max(0f, Mathf.Cos(walk)), upFoot = 38f;
            Bend(hind[side * 3], pitch, Mathf.Lerp(Mathf.Lerp(24f, runThigh, going), upThigh, up));
            hind[side * 3 + 1].localRotation = Angle(Mathf.Lerp(Mathf.Lerp(-62f, runShank, going), upShank, up));
            hind[side * 3 + 2].localRotation = Angle(Mathf.Lerp(Mathf.Lerp(40f, runFoot, going), upFoot, up));

            float reach = phase + Mathf.PI;
            float runArm = 4f + 48f * Mathf.Sin(reach), runFore = -12f - 62f * Mathf.Max(0f, Mathf.Cos(reach));
            float upArm = (side == 0 ? 35f : 20f) + 6f * Mathf.Sin(t * 1.3f + side * 2f) + shake * 25f, upFore = (side == 0 ? 40f : 55f) + 8f * Mathf.Sin(t * 1.7f + side);
            Bend(front[side * 2], pitch, Mathf.Lerp(Mathf.Lerp(6f, runArm, going), upArm, up));
            front[side * 2 + 1].localRotation = Angle(Mathf.Lerp(Mathf.Lerp(-8f, runFore, going), upFore, up));
        }

        // The lowest hoof stands on the floor, with a small leap in each stride.
        float lowest = float.PositiveInfinity;
        for (int side = 0; side < 2; side++)
        {
            lowest = Mathf.Min(lowest, Hoof(hind[side * 3 + 2], HoofBack));
            if (up < 0.5f) lowest = Mathf.Min(lowest, Hoof(front[side * 2 + 1], HoofFront));
        }
        float leap = down * going * 0.12f * Mathf.Max(0f, Mathf.Sin(step * 1f + 2f));
        body.localPosition = new Vector3(0f, body.localPosition.y - lowest + leap, up * -0.25f - down * 0.45f);
    }

    static Quaternion Angle(float forwards) => Quaternion.Euler(-forwards, 0f, 0f);

    /// <summary>The first joint hangs down whatever way the body leans.</summary>
    static void Bend(Transform joint, float pitch, float forwards) => joint.localRotation = Quaternion.Euler(pitch, 0f, 0f) * Angle(forwards);

    float Hoof(Transform foot, float length) => transform.InverseTransformPoint(foot.TransformPoint(new Vector3(0f, -length, 0.02f))).y;
}
