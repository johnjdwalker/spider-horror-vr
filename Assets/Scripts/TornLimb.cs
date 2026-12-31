using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>An arm, or a head with its spine. The monster holds it until it lets go, and then it falls.</summary>
public class TornLimb : MonoBehaviour
{
    const int MostAtOnce = 16;
    const float Lasts = 45f;
    const float Step = 1f / 72f;

    [Tooltip("Where it came off, pointing away from the limb.")]
    [SerializeField] Transform end;
    [Tooltip("Bones that hang from the end, first to last. Empty for an arm.")]
    [SerializeField] Transform[] spine = new Transform[0];
    [SerializeField] float boneLength = 0.052f;
    [Tooltip("How far along it the hand holds it.")]
    [SerializeField] float gripAt = 0.5f;
    [Tooltip("From where it came off to its other end, and how thick it is.")]
    [SerializeField] float length = 0.64f, thickness = 0.09f;
    [Tooltip("A torn off hand, which ends in a wrist.")]
    [SerializeField] bool isHand;
    [Tooltip("The hand of an arm.")]
    [SerializeField] GameObject handPart;

    static readonly Queue<TornLimb> all = new Queue<TornLimb>();

    bool isFinger;
    Transform hand;
    Func<bool> stillHeld;
    bool held;
    Vector3 tornAt, holdAt;
    Quaternion holdTurn;
    Vector3[] bones, bonesBefore;
    float heldSince;

    public static TornLimb Tear(TornLimb template, Vector3 at, Quaternion turn, Transform hand, Func<bool> stillHeld, Transform body)
    {
        TornLimb limb = Instantiate(template, at, turn);
        limb.gameObject.SetActive(true);
        limb.Begin(at, turn, hand, stillHeld, body);
        return limb;
    }

    void Begin(Vector3 at, Quaternion turn, Transform into, Func<bool> holding, Transform body)
    {
        hand = into;
        held = true;
        stillHeld = holding;
        heldSince = Time.time;
        // It comes off a little way from the hand that pulled, then slides into the grip: a head by its top, an arm by its wrist.
        tornAt = hand.InverseTransformPoint(at);
        holdAt = hand.InverseTransformPoint(hand.position + (spine.Length > 0 ? Vector3.down * 0.17f : turn * Vector3.back * gripAt));
        holdTurn = Quaternion.Inverse(hand.rotation) * turn;
        if (isFinger) Gore.Finger(end, Vector3.zero, Vector3.forward);
        else if (isHand) Gore.Wrist(end, Vector3.zero, Vector3.forward);
        else Gore.Cap(end, Vector3.zero, Vector3.forward, thickness / 0.09f);
        if (body != null) Gore.Strings(body, end, isFinger ? 0.25f : 1f);
        Destroy(gameObject, Lasts);
        all.Enqueue(this);
        while (all.Count > MostAtOnce)
        {
            TornLimb oldest = all.Dequeue();
            if (oldest != null) Destroy(oldest.gameObject);
        }
    }

    /// <summary>One finger. Its mesh was made just now, and goes away with it.</summary>
    public static TornLimb TearFinger(Fingers from, int finger, Transform hand, Func<bool> stillHeld, Transform stump)
    {
        GameObject piece = from.CutOut(finger, out Vector3 at, out Quaternion turn);
        var limb = piece.AddComponent<TornLimb>();
        limb.end = new GameObject("End").transform;
        limb.end.SetParent(piece.transform, false);
        limb.end.localRotation = Quaternion.Euler(0f, 180f, 0f);
        limb.gripAt = 0.035f;
        limb.length = 0.085f;
        limb.thickness = 0.021f;
        limb.isFinger = true;
        limb.Begin(at, turn, hand, stillHeld, stump);
        return limb;
    }

    void OnDestroy()
    {
        if (isFinger) Destroy(GetComponent<MeshFilter>().sharedMesh);
    }

    /// <summary>A hand that had lost some fingers already.</summary>
    public void LoseFingers(int mask)
    {
        var fingers = GetComponentInChildren<Fingers>();
        if (mask != 0 && fingers != null) fingers.Hide(mask);
    }

    /// <summary>The arm of someone whose hand was off already.</summary>
    public void LoseHand()
    {
        if (handPart == null) return;
        handPart.SetActive(false);
        Gore.Wrist(transform, new Vector3(0f, 0f, 0.53f), Vector3.forward);
    }

    /// <summary>The clothes of whoever it came from.</summary>
    public void Paint(Color gloves, Color cloth)
    {
        Renderer[] parts = GetComponentsInChildren<Renderer>();
        var tint = new MaterialPropertyBlock();
        PlayerProgress.Tint(parts, tint, "Leather", gloves);
        PlayerProgress.Tint(parts, tint, "Canvas", cloth);
    }

    void LateUpdate()
    {
        if (held)
        {
            // A moment's grace, because a friend's grip arrives a little late.
            if (hand == null || Time.time - heldSince > 0.4f && !stillHeld()) Drop();
            else transform.SetPositionAndRotation(hand.TransformPoint(Vector3.Lerp(tornAt, holdAt, (Time.time - heldSince) / 0.15f)), hand.rotation * holdTurn);
        }
        if (spine.Length > 0) Dangle();
    }

    void Drop()
    {
        held = false;
        var box = gameObject.AddComponent<BoxCollider>();
        bool isHead = spine.Length > 0;
        box.center = isHead ? new Vector3(0f, -0.02f, -0.06f) : new Vector3(0f, 0f, length / 2f);
        box.size = isHead ? new Vector3(0.18f, 0.26f, 0.24f) : new Vector3(thickness, isHand ? 0.05f : thickness, length);
        var player = FindAnyObjectByType<CharacterController>();
        if (player != null) Physics.IgnoreCollision(box, player);
        var body = gameObject.AddComponent<Rigidbody>();
        body.mass = isFinger ? 0.05f : 2f;
        body.angularVelocity = UnityEngine.Random.insideUnitSphere * 3f;
    }

    /// <summary>The spine swings below the head like a rope.</summary>
    void Dangle()
    {
        if (bones == null)
        {
            bones = new Vector3[spine.Length + 1];
            bonesBefore = new Vector3[spine.Length + 1];
            for (int i = 0; i < bones.Length; i++) bones[i] = bonesBefore[i] = end.position + Vector3.down * (boneLength * i);
        }
        // Always the same small steps, so it swings the same however long a frame takes.
        int steps = Mathf.Clamp(Mathf.RoundToInt(Time.deltaTime / Step), 1, 12);
        Vector3 before = bones[0];
        for (int step = 1; step <= steps; step++) Swing(Vector3.Lerp(before, end.position, (float)step / steps));
        for (int i = 0; i < spine.Length; i++)
            spine[i].SetPositionAndRotation(bones[i], Quaternion.LookRotation(bones[i + 1] - bones[i] + Vector3.down * 1e-4f, transform.forward));
    }

    void Swing(Vector3 top)
    {
        bones[0] = top;
        for (int i = 1; i < bones.Length; i++)
        {
            Vector3 speed = Vector3.ClampMagnitude((bones[i] - bonesBefore[i]) * 0.97f, 6f * Step);
            bonesBefore[i] = bones[i];
            bones[i] += speed + Vector3.down * (9.8f * Step * Step);
            // Only a dropped head can reach the floor.
            if (!held) bones[i].y = Mathf.Max(bones[i].y, transform.position.y - 0.1f);
        }
        for (int again = 0; again < 6; again++)
            for (int i = 1; i < bones.Length; i++)
            {
                Vector3 link = bones[i] - bones[i - 1];
                Vector3 fix = link * (1f - boneLength / Mathf.Max(link.magnitude, 1e-4f));
                if (i == 1) bones[i] -= fix;
                else { bones[i] -= fix * 0.5f; bones[i - 1] += fix * 0.5f; }
            }
    }
}
