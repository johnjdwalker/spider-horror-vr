using System;
using UnityEngine;

/// <summary>Something that came off in the sandbox: a heart, or half of someone. It stays in the hand until that lets go, and then it falls.</summary>
public class HeldPiece : MonoBehaviour
{
    Transform hand;
    Func<bool> stillHeld;
    Vector3 at;
    Quaternion turn;
    Bounds shape;
    float mass;
    Rigidbody limp; // already has weight, with limbs that hang from it
    Vector3 speed, before;

    /// <summary>Without a hand it falls at once.</summary>
    public static HeldPiece Hold(GameObject what, Transform hand, Func<bool> stillHeld, Bounds shape, float mass)
    {
        var piece = what.AddComponent<HeldPiece>();
        piece.shape = shape;
        piece.mass = mass;
        piece.hand = hand;
        piece.stillHeld = stillHeld;
        piece.limp = what.GetComponent<Rigidbody>();
        if (piece.limp != null) piece.limp.isKinematic = hand != null;
        piece.before = what.transform.position;
        if (hand == null) piece.Drop(Vector3.zero);
        else
        {
            piece.at = hand.InverseTransformPoint(what.transform.position);
            piece.turn = Quaternion.Inverse(hand.rotation) * what.transform.rotation;
        }
        return piece;
    }

    void LateUpdate()
    {
        if (hand == null) return;
        speed = Vector3.Lerp(speed, (transform.position - before) / Mathf.Max(Time.deltaTime, 0.001f), 0.35f);
        before = transform.position;
        if (!stillHeld()) Drop(Vector3.ClampMagnitude(speed, 8f)); // thrown, if the hand was moving
        else transform.SetPositionAndRotation(hand.TransformPoint(at), hand.rotation * turn);
    }

    void Drop(Vector3 push)
    {
        hand = null;
        if (limp != null) limp.isKinematic = false;
        (limp != null ? limp : Fall(gameObject, shape, mass)).AddForce(push, ForceMode.VelocityChange);
    }

    /// <summary>Gives something weight, so that it falls over. The player walks through it.</summary>
    public static Rigidbody Fall(GameObject what, Bounds shape, float mass)
    {
        var box = what.AddComponent<BoxCollider>();
        box.center = shape.center;
        box.size = shape.size;
        var player = FindAnyObjectByType<CharacterController>();
        if (player != null) Physics.IgnoreCollision(box, player);
        var body = what.AddComponent<Rigidbody>();
        body.mass = mass;
        body.interpolation = RigidbodyInterpolation.Interpolate;
        body.maxDepenetrationVelocity = 1f;
        return body;
    }
}
