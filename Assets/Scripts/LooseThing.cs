using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>Something small that either hand can pick up with the grip, carry and throw.</summary>
public class LooseThing : XRGrabInteractable
{
    const float Reach = 2.5f;

    [Tooltip("Breaks when it is thrown, and leaves a toxic puddle.")]
    [SerializeField] bool fragile;
    [SerializeField] float breakSpeed = 2.6f;

    Rigidbody body;
    AudioSource knock;
    Vector3 home;
    Quaternion homeTurn;
    static AudioClip clunk;
    float mineUntil, friendUntil;
    bool following, lent, wasKinematic;

    protected override void Awake()
    {
        base.Awake();
        body = GetComponent<Rigidbody>();
        home = transform.position;
        homeTurn = transform.rotation;
        if (clunk == null) clunk = ProceduralSounds.Clunk();
        knock = gameObject.AddComponent<AudioSource>();
        knock.spatialBlend = 1f;
        knock.minDistance = 0.8f;
        knock.maxDistance = 14f;
    }

    void Start()
    {
        // Without this, something held against the player's body would push them around.
        var player = FindAnyObjectByType<CharacterController>();
        if (player == null) return;
        foreach (Collider mine in colliders) Physics.IgnoreCollision(mine, player);
    }

    /// <summary>The controller's pointer reaches across rooms, so new grabs have to be close.</summary>
    public override bool IsSelectableBy(IXRSelectInteractor interactor) =>
        base.IsSelectableBy(interactor) && (IsSelected(interactor) || Vector3.Distance(Camera.main.transform.position, transform.position) < Reach);

    /// <summary>This player holds it or has just let go, so their game says where it is.</summary>
    public bool IsMine => gameObject.activeSelf && (isSelected || Time.time < mineUntil);
    /// <summary>A friend holds it, so their game says where it is.</summary>
    public bool Following => following;

    public void FollowFriend(Vector3 at, Quaternion turn)
    {
        if (!gameObject.activeSelf)
        {
            gameObject.SetActive(true); // a hammer from a friend's mod menu
            lent = true;
        }
        if (isSelected) return;
        if (!following)
        {
            following = true;
            wasKinematic = body.isKinematic;
            body.isKinematic = true;
        }
        mineUntil = 0f;
        friendUntil = Time.time + 0.5f;
        transform.SetPositionAndRotation(at, turn);
    }

    void Update()
    {
        if (isSelected)
        {
            following = false;
            mineUntil = Time.time + 3f; // long enough for a throw to land
        }
        if (!following || Time.time < friendUntil) return;
        following = false;
        body.isKinematic = wasKinematic;
        if (!lent) return;
        lent = false;
        gameObject.SetActive(false);
    }

    void FixedUpdate()
    {
        if (transform.position.y > -3f) return;
        // It slipped out of the level, so put it back where it started.
        transform.position = home;
        body.linearVelocity = body.angularVelocity = Vector3.zero;
    }

    /// <summary>A new one stands where this one started.</summary>
    public void GoHome()
    {
        lent = following = false;
        mineUntil = 0f;
        transform.SetPositionAndRotation(home, homeTurn);
        body.isKinematic = false;
        gameObject.SetActive(true);
        body.linearVelocity = body.angularVelocity = Vector3.zero;
    }

    void OnCollisionEnter(Collision hit)
    {
        float speed = hit.relativeVelocity.magnitude;
        if (fragile && speed > breakSpeed && IsMine && !isSelected && !following)
        {
            CoopLevel.Current.Break(this, hit.GetContact(0).point);
            return;
        }
        if (speed < 0.8f || Time.timeSinceLevelLoad < 2f) return;
        knock.pitch = Random.Range(0.85f, 1.2f);
        knock.PlayOneShot(clunk, Mathf.Clamp01(speed / 6f));
    }
}
