using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>Something to use with a hand: point at it from close by and squeeze the grip. Some can be pushed by touching them too.</summary>
[RequireComponent(typeof(XRSimpleInteractable))]
public class HandButton : MonoBehaviour
{
    [SerializeField] bool touch;
    [SerializeField] float reach = 2.2f;

    XRSimpleInteractable interactable;
    Collider shape;
    float quietUntil;
    bool touched;

    public event Action Pressed;

    void Awake()
    {
        interactable = GetComponent<XRSimpleInteractable>();
        shape = GetComponent<Collider>();
    }

    void OnEnable() => interactable.selectEntered.AddListener(Grip);
    void OnDisable() => interactable.selectEntered.RemoveListener(Grip);

    void Grip(SelectEnterEventArgs args)
    {
        // The controller's pointer reaches across rooms.
        if (Vector3.Distance(Camera.main.transform.position, transform.position) < reach) Press();
    }

    public void Press()
    {
        if (Time.time < quietUntil) return;
        quietUntil = Time.time + 0.5f;
        Pressed?.Invoke();
    }

    void Update()
    {
        if (!touch) return;
        float nearest = Mathf.Min(Gap(CoopLevel.Current.LeftHand), Gap(CoopLevel.Current.RightHand));
        if (nearest < 0.03f && !touched)
        {
            touched = true;
            Press();
        }
        else if (nearest > 0.1f) touched = false;
    }

    float Gap(Transform hand)
    {
        Vector3 at = hand.position;
        // Most buttons are nowhere near a hand, and the exact distance takes longer to work out.
        return (at - transform.position).sqrMagnitude > 4f ? 2f : Vector3.Distance(shape.ClosestPoint(at), at);
    }
}
