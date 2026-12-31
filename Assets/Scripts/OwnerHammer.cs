using UnityEngine;

/// <summary>A hammer from the mod menu. Taken out, it hangs in front of the player until they grab it.</summary>
[RequireComponent(typeof(LooseThing))]
public abstract class OwnerHammer : MonoBehaviour
{
    [SerializeField] protected HorrorGame game;
    [SerializeField] protected Stalker stalker;
    [SerializeField] protected Ghost ghost;
    [SerializeField] protected Chaser chaser;
    [SerializeField] Transform eyes;
    [Tooltip("The middle of the hammer's head.")]
    [SerializeField] protected Transform head;
    [Tooltip("How far to the right of the player's middle it hangs.")]
    [SerializeField] float side;

    LooseThing thing;
    Rigidbody body;

    protected IMonster[] Monsters => monsters ??= chaser == null ? new IMonster[] { stalker, ghost, CoopLevel.Current.Mannequin } : new IMonster[] { stalker, ghost, CoopLevel.Current.Mannequin, chaser };
    IMonster[] monsters;

    public bool IsOut => gameObject.activeSelf;
    protected bool Held => thing.isSelected;
    protected bool Taken { get; private set; }

    protected virtual void Awake()
    {
        thing = GetComponent<LooseThing>();
        body = GetComponent<Rigidbody>();
    }

    public void TakeOut()
    {
        Vector3 ahead = eyes.forward;
        ahead.y = 0f;
        ahead = ahead.sqrMagnitude > 0.01f ? ahead.normalized : Vector3.forward;
        Quaternion facing = Quaternion.LookRotation(ahead);
        transform.SetPositionAndRotation(eyes.position + facing * new Vector3(side, -0.35f, 0.55f), facing);
        gameObject.SetActive(true);
        Taken = false;
        body.isKinematic = true;
    }

    public void PutAway() => gameObject.SetActive(false);

    protected virtual void Update()
    {
        if (Held) Taken = true;
        else if (Taken && body.isKinematic && !thing.Following) body.isKinematic = false; // let go of for the first time, so it can be thrown
    }
}
