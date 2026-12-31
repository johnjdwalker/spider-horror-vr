using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>A fuse, a battery or a bone. Walk up to it, point a hand at it and squeeze the grip to take it.</summary>
[RequireComponent(typeof(XRSimpleInteractable))]
public class Pickup : MonoBehaviour
{
    public enum Kind { Fuse, Battery, Bone }

    [SerializeField] Kind kind;
    [SerializeField] HorrorGame game;
    [SerializeField] float spinDegreesPerSecond = 40f;
    [Tooltip("How close the player has to be, in metres.")]
    [SerializeField] float reach = 2.5f;

    XRSimpleInteractable interactable;

    public Kind What => kind;

    void Awake() => interactable = GetComponent<XRSimpleInteractable>();
    void OnEnable() => interactable.selectEntered.AddListener(Take);
    void OnDisable() => interactable.selectEntered.RemoveListener(Take);
    void Update() => transform.Rotate(0f, spinDegreesPerSecond * Time.deltaTime, 0f, Space.World);

    void Take(SelectEnterEventArgs args)
    {
        if (!InReach() || !game.Take(this)) return;
        gameObject.SetActive(false);
    }

    /// <summary>The controller's pointer reaches across rooms, so check the distance and that no wall is in between.</summary>
    bool InReach()
    {
        Vector3 eyes = Camera.main.transform.position;
        if (Vector3.Distance(eyes, transform.position) > reach) return false;
        foreach (RaycastHit hit in Physics.RaycastAll(eyes, transform.position - eyes, Vector3.Distance(eyes, transform.position) - 0.3f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider is MeshCollider) return false; // walls and doors have mesh colliders
        return true;
    }
}
