using UnityEngine;

/// <summary>The joints of a shop mannequin, and the poses it can be put in. Each limb hangs straight down from its joint.</summary>
public class MannequinBody : MonoBehaviour
{
    /// <summary>Hip, head, and for each side: upper arm, forearm, thigh, shin.</summary>
    [SerializeField] Transform hip, head;
    [SerializeField] Transform[] upper, fore, thigh, shin;

    const float Thigh = 0.43f, Shin = 0.475f, HipDrop = 0.07f;

    public Transform Head => head;

    /// <summary>
    /// x swings a limb forward, y turns it, z lifts it out to the side. Order: left upper arm, right upper arm,
    /// left elbow, right elbow, left thigh, right thigh, left knee, right knee, then head and body (pitch, yaw, roll).
    /// </summary>
    struct Pose
    {
        public Vector3 LeftArm, RightArm, LeftLeg, RightLeg, Head, Body;
        public float LeftElbow, RightElbow, LeftKnee, RightKnee;
    }

    public const int Reaching = 0, Standing = 6, Sitting = 7;
    /// <summary>The first ones are for the one that walks. The rest are for those that only stand there.</summary>
    public const int Walking = 6, Count = 13;

    static readonly Pose[] Poses =
    {
        new Pose { LeftArm = new Vector3(84f, 0f, 8f), RightArm = new Vector3(94f, 0f, 6f), LeftElbow = 12f, RightElbow = 6f, LeftLeg = new Vector3(28f, 0f, 3f), RightLeg = new Vector3(-20f, 0f, 3f), LeftKnee = 12f, RightKnee = 26f, Head = new Vector3(-8f, 0f, 14f), Body = new Vector3(14f, 0f, 0f) }, // reaching
        new Pose { LeftArm = new Vector3(-24f, 0f, 8f), RightArm = new Vector3(30f, 0f, 8f), LeftElbow = 18f, RightElbow = 34f, LeftLeg = new Vector3(26f, 0f, 2f), RightLeg = new Vector3(-22f, 0f, 2f), LeftKnee = 8f, RightKnee = 22f, Head = new Vector3(0f, 0f, 0f) }, // in the middle of a step
        new Pose { LeftArm = new Vector3(34f, 0f, 10f), RightArm = new Vector3(-26f, 0f, 8f), LeftElbow = 40f, RightElbow = 14f, LeftLeg = new Vector3(-24f, 0f, 2f), RightLeg = new Vector3(30f, 0f, 2f), LeftKnee = 24f, RightKnee = 10f, Head = new Vector3(6f, 0f, -26f) }, // the other step, head on one side
        new Pose { LeftArm = new Vector3(6f, 0f, 10f), RightArm = new Vector3(6f, 0f, 10f), LeftElbow = 8f, RightElbow = 8f, LeftLeg = new Vector3(0f, 0f, 4f), RightLeg = new Vector3(0f, 0f, 4f), Head = new Vector3(18f, 0f, 0f) }, // just standing, looking up from under
        new Pose { LeftArm = new Vector3(150f, 0f, 24f), RightArm = new Vector3(20f, 0f, 14f), LeftElbow = 40f, RightElbow = 70f, LeftLeg = new Vector3(16f, 0f, 4f), RightLeg = new Vector3(-10f, 0f, 4f), LeftKnee = 10f, RightKnee = 12f, Head = new Vector3(0f, 0f, 32f) }, // one arm up
        new Pose { LeftArm = new Vector3(40f, 0f, 44f), RightArm = new Vector3(40f, 0f, 44f), LeftElbow = 78f, RightElbow = 78f, LeftLeg = new Vector3(52f, 0f, 8f), RightLeg = new Vector3(6f, 0f, 8f), LeftKnee = 66f, RightKnee = 58f, Head = new Vector3(-26f, 0f, 0f), Body = new Vector3(30f, 0f, 0f) }, // crouching to jump

        new Pose { LeftArm = new Vector3(2f, 0f, 9f), RightArm = new Vector3(4f, 0f, 9f), LeftElbow = 10f, RightElbow = 14f, LeftLeg = new Vector3(2f, 0f, 3f), RightLeg = new Vector3(-3f, 0f, 3f), LeftKnee = 2f, RightKnee = 4f },
        new Pose { LeftArm = new Vector3(26f, 0f, 6f), RightArm = new Vector3(30f, 0f, 6f), LeftElbow = 48f, RightElbow = 44f, LeftLeg = new Vector3(86f, 0f, 4f), RightLeg = new Vector3(84f, 0f, 4f), LeftKnee = 84f, RightKnee = 80f, Head = new Vector3(4f, 0f, 0f) }, // on a bench or in a car
        new Pose { LeftArm = new Vector3(4f, 0f, 10f), RightArm = new Vector3(140f, 0f, 26f), LeftElbow = 12f, RightElbow = 38f, LeftLeg = new Vector3(2f, 0f, 3f), RightLeg = new Vector3(-2f, 0f, 3f), Head = new Vector3(0f, 0f, 8f) }, // waving
        new Pose { LeftArm = new Vector3(10f, 0f, 30f), RightArm = new Vector3(10f, 0f, 30f), LeftElbow = 84f, RightElbow = 84f, LeftLeg = new Vector3(3f, 0f, 6f), RightLeg = new Vector3(0f, 0f, 6f), Head = new Vector3(0f, 18f, 0f) }, // like in a shop window
        new Pose { LeftArm = new Vector3(48f, 0f, 6f), RightArm = new Vector3(6f, 0f, 9f), LeftElbow = 82f, RightElbow = 12f, LeftLeg = new Vector3(2f, 0f, 3f), RightLeg = new Vector3(0f, 0f, 3f), Head = new Vector3(26f, 0f, 0f) }, // looking at a phone that isn't there
        new Pose { LeftArm = new Vector3(76f, 0f, 4f), RightArm = new Vector3(76f, 0f, 4f), LeftElbow = 20f, RightElbow = 20f, LeftLeg = new Vector3(14f, 0f, 3f), RightLeg = new Vector3(-12f, 0f, 3f), LeftKnee = 6f, RightKnee = 12f }, // pushing something, or handing it over
        new Pose { LeftArm = new Vector3(-20f, 0f, 7f), RightArm = new Vector3(24f, 0f, 7f), LeftElbow = 14f, RightElbow = 26f, LeftLeg = new Vector3(20f, 0f, 2f), RightLeg = new Vector3(-18f, 0f, 2f), LeftKnee = 6f, RightKnee = 16f }, // walking along
    };

    public void Set(int pose)
    {
        Pose p = Poses[Mathf.Clamp(pose, 0, Poses.Length - 1)];
        // The lower foot stands on the ground, unless it sits.
        float left = Reach(p.LeftLeg.x, p.LeftKnee), right = Reach(p.RightLeg.x, p.RightKnee);
        hip.localPosition = new Vector3(0f, pose == Sitting ? 0.13f : Mathf.Max(left, right) + HipDrop, 0f);
        hip.localRotation = Quaternion.Euler(p.Body);
        head.localRotation = Quaternion.Euler(p.Head);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            Vector3 arm = i == 0 ? p.LeftArm : p.RightArm, leg = i == 0 ? p.LeftLeg : p.RightLeg;
            upper[i].localRotation = Quaternion.Euler(0f, 0f, side * arm.z) * Quaternion.Euler(-arm.x, 0f, 0f);
            fore[i].localRotation = Quaternion.Euler(-(i == 0 ? p.LeftElbow : p.RightElbow), 0f, 0f);
            // The legs don't lean with the body.
            thigh[i].localRotation = Quaternion.Inverse(hip.localRotation) * Quaternion.Euler(0f, 0f, side * leg.z) * Quaternion.Euler(-leg.x, 0f, 0f);
            shin[i].localRotation = Quaternion.Euler(i == 0 ? p.LeftKnee : p.RightKnee, 0f, 0f);
        }
    }

    static float Reach(float thigh, float knee) => Thigh * Mathf.Cos(thigh * Mathf.Deg2Rad) + Shin * Mathf.Cos((knee - thigh) * Mathf.Deg2Rad);
}
