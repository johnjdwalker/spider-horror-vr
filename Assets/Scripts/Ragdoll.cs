using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// A body that has gone limp: a torso, a head, arms and legs that hang together at the joints and fall as they like.
/// The parts of the body are put on physics bones, and go back where they were when it ends.
/// </summary>
public class Ragdoll : MonoBehaviour
{
    public enum Shape { Whole, Top, Bottom }

    // The same measurements as PlayerBody, in metres.
    const float UpperArm = 0.29f, Forearm = 0.245f, Hand = 0.11f, Thigh = 0.44f, Shin = 0.40f;
    const float FastestPull = 7f;

    class Bone
    {
        public Rigidbody Body;
        public ConfigurableJoint Joint;
        public Collider[] Colliders;
        public int Limb; // in the bits of RemotePlayer, 0 for the torso
        public bool Gone;
    }

    class Grasp
    {
        public Transform Hand;
        public Rigidbody Body;
        public Vector3 At;
    }

    readonly List<Bone> bones = new List<Bone>();
    readonly List<(Transform part, Transform from)> moved = new List<(Transform, Transform)>();
    readonly List<Grasp> grasps = new List<Grasp>();
    RemotePlayer who;
    CharacterController player;
    float size;

    public Rigidbody Root => bones[0].Body;
    public int Count => bones.Count;

    /// <summary>Without a root the torso itself becomes one. Half a body already has something that it hangs on.</summary>
    public static Ragdoll Make(RemotePlayer who, Shape shape, GameObject root = null)
    {
        var doll = new GameObject("Ragdoll").AddComponent<Ragdoll>();
        doll.who = who;
        doll.player = FindAnyObjectByType<CharacterController>();
        doll.size = who.Body.Torso.localScale.x;
        doll.Build(shape, root);
        return doll;
    }

    void Build(Shape shape, GameObject root)
    {
        PlayerBody body = who.Body;
        if (root == null)
        {
            root = new GameObject("Body");
            root.transform.SetParent(transform, false);
            root.transform.SetPositionAndRotation(body.Torso.position, body.Torso.rotation);
            Move(body.Torso, root.transform);
        }
        var box = root.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, shape == Shape.Whole ? 0.2f : shape == Shape.Top ? 0.3f : -0.01f, 0f) * size;
        box.size = new Vector3(0.34f, shape == Shape.Whole ? 0.6f : shape == Shape.Top ? 0.4f : 0.2f, 0.22f) * size;
        Bone middle = Add(root, 0, shape == Shape.Whole ? 26f : 15f, null, box);
        Quaternion hanging = root.transform.rotation * Quaternion.LookRotation(Vector3.down, Vector3.forward);

        if (shape != Shape.Bottom)
        {
            // The head hinges at the neck
            GameObject head = Piece("Head", root.transform.TransformPoint(new Vector3(0f, 0.52f, 0.02f) * size), root.transform.rotation);
            Bone neck = Add(head, RemotePlayer.HeadBit, 5f, middle);
            Limit(neck, -45f, 45f, 40f, 35f);
            head.transform.rotation = who.Head.rotation;
            var skull = head.AddComponent<SphereCollider>();
            skull.radius = 0.11f * size;
            skull.center = head.transform.InverseTransformPoint(who.Head.position - who.Head.forward * 0.06f);
            neck.Colliders = new Collider[] { skull };
            Move(who.Head, head.transform);
            Move(body.HeadPart, head.transform);

            for (int side = 0; side < 2; side++)
            {
                float out_ = side == 0 ? -1f : 1f;
                int limb = RemotePlayer.LeftBit << side;
                Vector3 shoulder = root.transform.TransformPoint(new Vector3(0.19f * out_, 0.435f, -0.012f) * size);
                Bone upper = Limb("Upper Arm", limb, shoulder, hanging, UpperArm, 0.045f, 3f, middle, false);
                Limit(upper, -150f, 60f, 80f, 45f);
                Bone lower = Limb("Forearm", limb, shoulder + hanging * Vector3.forward * (UpperArm * size), hanging, Forearm + Hand, 0.04f, 2f, upper, true);
                Limit(lower, -135f, 3f, 3f, 30f);
                TakeOver(upper, body.LimbPart(side, 0));
                TakeOver(lower, body.LimbPart(side, 1));
                Move(who.HandAt(side), lower.Body.transform);
            }
        }
        if (shape != Shape.Top)
            for (int side = 0; side < 2; side++)
            {
                int limb = RemotePlayer.LeftLegBit << side;
                Vector3 hip = root.transform.TransformPoint(new Vector3(side == 0 ? -0.095f : 0.095f, -0.07f, 0f) * size);
                Bone upper = Limb("Thigh", limb, hip, hanging, Thigh, 0.065f, 8f, middle, false);
                Limit(upper, -110f, 25f, 35f, 25f);
                Bone lower = Limb("Shin", limb, hip + hanging * Vector3.forward * (Thigh * size), hanging, Shin, 0.05f, 5f, upper, true);
                Limit(lower, -3f, 130f, 3f, 8f);
                TakeOver(upper, body.LimbPart(side, 2));
                TakeOver(lower, body.LimbPart(side, 3));
                Transform boot = body.LimbPart(side, 4);
                Move(boot, lower.Body.transform);
                var sole = new GameObject("Foot").AddComponent<BoxCollider>();
                sole.gameObject.layer = lower.Body.gameObject.layer;
                sole.transform.SetParent(lower.Body.transform, false);
                sole.transform.SetPositionAndRotation(boot.position, boot.rotation);
                sole.center = new Vector3(0f, -0.045f, 0.05f) * size;
                sole.size = new Vector3(0.09f, 0.1f, 0.25f) * size;
                lower.Colliders = new[] { lower.Colliders[0], sole };
            }
        Physics.SyncTransforms();
        LetThrough();
    }

    GameObject Piece(string name, Vector3 at, Quaternion turn)
    {
        var piece = new GameObject(name);
        piece.transform.SetParent(transform, false);
        piece.transform.SetPositionAndRotation(at, turn);
        return piece;
    }

    /// <summary>Straight down at first, because the limits of a joint count from how it was made.</summary>
    Bone Limb(string name, int limb, Vector3 at, Quaternion turn, float length, float radius, float mass, Bone parent, bool isEnd)
    {
        GameObject piece = Piece(name, at, turn);
        var tube = piece.AddComponent<CapsuleCollider>();
        tube.direction = 2;
        tube.radius = radius * size;
        tube.height = length * size;
        tube.center = Vector3.forward * (length * size * 0.5f);
        return Add(piece, limb, mass, parent, tube);
    }

    Bone Add(GameObject piece, int limb, float mass, Bone parent, params Collider[] colliders)
    {
        var body = piece.AddComponent<Rigidbody>();
        body.mass = mass;
        body.linearDamping = 0.1f;
        body.angularDamping = 1f;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        body.maxDepenetrationVelocity = 1.5f;
        body.solverIterations = 14;
        body.solverVelocityIterations = 4;
        var bone = new Bone { Body = body, Limb = limb, Colliders = colliders };
        bones.Add(bone);
        if (parent == null) return bone;
        ConfigurableJoint joint = bone.Joint = piece.AddComponent<ConfigurableJoint>();
        joint.autoConfigureConnectedAnchor = false;
        joint.connectedBody = parent.Body;
        joint.anchor = Vector3.zero;
        joint.connectedAnchor = parent.Body.transform.InverseTransformPoint(piece.transform.position);
        joint.xMotion = joint.yMotion = joint.zMotion = ConfigurableJointMotion.Locked;
        joint.angularXMotion = joint.angularYMotion = joint.angularZMotion = ConfigurableJointMotion.Limited;
        joint.projectionMode = JointProjectionMode.PositionAndRotation;
        joint.projectionDistance = 0.05f;
        joint.projectionAngle = 20f;
        joint.enablePreprocessing = false;
        return bone;
    }

    /// <summary>How far a joint turns: forwards is less than 0 about the axis from left to right, then to the side, then about its own length.</summary>
    static void Limit(Bone bone, float low, float high, float aside, float twist)
    {
        ConfigurableJoint joint = bone.Joint;
        // The joint measures the parent from the bone, so the other way round
        joint.lowAngularXLimit = new SoftJointLimit { limit = -high };
        joint.highAngularXLimit = new SoftJointLimit { limit = -low };
        joint.angularYLimit = new SoftJointLimit { limit = aside };
        joint.angularZLimit = new SoftJointLimit { limit = twist };
    }

    /// <summary>The bone goes to where that part of the body is now, and carries it from then on.</summary>
    void TakeOver(Bone bone, Transform part)
    {
        bone.Body.transform.SetPositionAndRotation(part.position, part.rotation);
        Move(part, bone.Body.transform);
    }

    void Move(Transform part, Transform to)
    {
        moved.Add((part, part.parent));
        part.SetParent(to, true);
    }

    /// <summary>The player walks through it, and of its own parts only the forearms bump into the body.</summary>
    void LetThrough()
    {
        for (int i = 0; i < bones.Count; i++)
            foreach (Collider one in bones[i].Colliders)
            {
                if (player != null) Physics.IgnoreCollision(one, player);
                for (int j = 0; j < i; j++)
                {
                    if (j == 0 && bones[i].Joint.connectedBody != Root && bones[i].Limb <= RemotePlayer.RightBit) continue;
                    foreach (Collider other in bones[j].Colliders) Physics.IgnoreCollision(one, other);
                }
            }
    }

    /// <summary>The parts go back to the body, in the shape they are in now.</summary>
    public void Release()
    {
        for (int i = moved.Count - 1; i >= 0; i--)
            if (moved[i].part != null) moved[i].part.SetParent(moved[i].from, true);
        moved.Clear();
        Destroy(gameObject);
    }

    // ---------- What happens to it ----------

    /// <summary>All of it, the upper parts the most, so that it topples that way.</summary>
    public void Push(Vector3 speed)
    {
        foreach (Bone bone in bones)
        {
            float share = bone.Limb == RemotePlayer.HeadBit ? 1.2f : (bone.Limb & (RemotePlayer.LeftLegBit | RemotePlayer.RightLegBit)) != 0 ? 0.25f : 0.9f;
            bone.Body.AddForce(speed * share + Random.insideUnitSphere * 0.15f, ForceMode.VelocityChange);
        }
    }

    /// <summary>A punch or a bullet, on the part that is closest.</summary>
    public void Hit(Vector3 point, Vector3 speed)
    {
        Bone hit = Closest(point);
        hit.Body.AddForceAtPosition(speed * Mathf.Min(hit.Body.mass, 9f), point, ForceMode.Impulse);
        Root.AddForce(speed * 0.35f, ForceMode.VelocityChange);
    }

    public float Distance(Vector3 point) => Gap(Closest(point), point);

    Bone Closest(Vector3 point)
    {
        Bone best = bones[0];
        float least = float.PositiveInfinity;
        foreach (Bone bone in bones)
        {
            if (bone.Gone) continue;
            float gap = Gap(bone, point);
            if (gap >= least) continue;
            least = gap;
            best = bone;
        }
        return best;
    }

    static float Gap(Bone bone, Vector3 point) => Vector3.Distance(point, bone.Colliders[0].ClosestPoint(point));

    /// <summary>A hand gets hold of a limb, or of the body with 0, and drags it along.</summary>
    public void Take(Transform hand, int limb)
    {
        Leave(hand);
        Bone best = null;
        foreach (Bone bone in bones)
            if (bone.Limb == limb && (best == null || Gap(bone, hand.position) < Gap(best, hand.position))) best = bone;
        if (best != null) grasps.Add(new Grasp { Hand = hand, Body = best.Body, At = best.Body.transform.InverseTransformPoint(hand.position) });
    }

    public void Leave(Transform hand) => grasps.RemoveAll(g => g.Hand == null || g.Hand == hand);

    void FixedUpdate()
    {
        if (who == null) return;
        foreach (Bone bone in bones)
        {
            if (bone.Gone || (who.Lost & bone.Limb) == 0) continue;
            // It came off. What is left of the bone weighs nothing and touches nothing.
            bone.Gone = true;
            bone.Body.mass = 0.2f;
            bone.Body.useGravity = false;
            bone.Body.linearDamping = bone.Body.angularDamping = 5f;
            foreach (Collider one in bone.Colliders) one.enabled = false;
            grasps.RemoveAll(g => g.Body == bone.Body);
        }
        for (int i = grasps.Count - 1; i >= 0; i--)
        {
            Grasp grasp = grasps[i];
            if (grasp.Hand == null || grasp.Body == null)
            {
                grasps.RemoveAt(i);
                continue;
            }
            if (grasp.Body.isKinematic) continue;
            Vector3 at = grasp.Body.transform.TransformPoint(grasp.At);
            Vector3 speed = Vector3.ClampMagnitude((grasp.Hand.position - at) * 14f, FastestPull);
            grasp.Body.AddForceAtPosition((speed - grasp.Body.GetPointVelocity(at)) * (grasp.Body.mass * 0.6f), at, ForceMode.Impulse);
            // Its weight hangs from the hand, so that lifting works as well
            foreach (Bone bone in bones) bone.Body.AddForce(-Physics.gravity * 0.7f / grasps.Count, ForceMode.Acceleration);
        }
    }
}
