using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// Moving with the arms only. A hand that touches the level sticks to it, so pulling or pushing with the arm moves the body.
/// Letting go while moving throws the player. The body ends at the hips, which brings the floor within reach.
/// </summary>
[DefaultExecutionOrder(-60)] // before PlayerWalls
public class GorillaMove : MonoBehaviour
{
    const string Saved = "gorilla", SavedArms = "gorilla.arms";
    const float HandRadius = 0.06f, ArmLength = 1.7f, AboveEyes = 0.12f, BodyHeight = 0.92f, Gravity = 9.8f;
    const float LetGoDistance = 1.2f; // a hand further than this from where it sticks has come loose

    const float LiftToLetGo = 0.025f, SlipDistance = 0.35f;

    [Tooltip("The hands are one step below the controllers, which are where the player's real hands are.")]
    [SerializeField] Transform eyes, leftHand, rightHand, level;
    [SerializeField] float throwStrength = 1.15f;
    [SerializeField] float fastest = 7f;
    [Tooltip("Slower pushes than this don't throw the player.")]
    [SerializeField] float slowestThrow = 0.5f;

    readonly RaycastHit[] hits = new RaycastHit[24];
    readonly Vector3[] at = new Vector3[2];
    readonly bool[] touching = new bool[2];
    readonly Vector3[] normal = new Vector3[2]; // of what each hand touches
    readonly Vector3[] recent = new Vector3[8];
    int next;
    CharacterController body;
    ContinuousMoveProvider walking;
    GravityProvider falling;
    JumpProvider jumping;
    Vector3 velocity, lastRig;
    bool active;

    /// <summary>What the player chose in the menu.</summary>
    public static bool Chosen
    {
        get => PlayerPrefs.GetInt(Saved, 0) == 1;
        set { PlayerPrefs.SetInt(Saved, value ? 1 : 0); PlayerPrefs.Save(); }
    }
    /// <summary>How much further the hands reach than the player's own. Someone who stands up straight can touch the floor with bent arms.</summary>
    static readonly (string name, float scale)[] Arms = { ("long", 1.5f), ("extra long", 1.8f), ("short", 1.25f) };
    static int arms = -1;
    static int ArmChoice => arms >= 0 ? arms : arms = Mathf.Clamp(PlayerPrefs.GetInt(SavedArms, 0), 0, Arms.Length - 1);
    public static string ArmsName => Arms[ArmChoice].name;
    public static void NextArms()
    {
        PlayerPrefs.SetInt(SavedArms, arms = (ArmChoice + 1) % Arms.Length);
        PlayerPrefs.Save();
    }
    /// <summary>Moving this way now. Flying switches it off for a while.</summary>
    public static bool Active { get; private set; }
    /// <summary>Super speed, or a monster in the light.</summary>
    public static float Strength { get; set; } = 1f;

    void Start()
    {
        body = GetComponentInChildren<CharacterController>();
        walking = FindAnyObjectByType<ContinuousMoveProvider>();
        falling = FindAnyObjectByType<GravityProvider>();
        jumping = FindAnyObjectByType<JumpProvider>();
        Active = false;
    }

    void OnEnable() => Application.onBeforeRender += Reach;

    void OnDisable()
    {
        Application.onBeforeRender -= Reach;
        Active = false;
    }

    /// <summary>Longer arms: each hand is further from the head than the controller is, in the same direction.</summary>
    [BeforeRenderOrder(100)] // after the headset and controllers have moved, before the body is posed
    void Reach()
    {
        if (!active) return;
        float scale = Arms[ArmChoice].scale;
        leftHand.position = eyes.position + (leftHand.parent.position - eyes.position) * scale;
        rightHand.position = eyes.position + (rightHand.parent.position - eyes.position) * scale;
    }

    void LateUpdate()
    {
        bool wanted = Chosen && !walking.enableFly && !CoopLevel.Current.Roulette.Running && !CoopLevel.Current.Race.Riding; // too low to see over the table
        if (wanted != active) Switch(wanted);
        if (!active) return;
        Reach();

        // Teleported, or put back in the safe room: the hands start afresh.
        if (Vector3.Distance(transform.position, lastRig) > 0.6f) Restart();

        Vector3 middle = transform.InverseTransformPoint(eyes.position);
        body.height = BodyHeight;
        body.center = new Vector3(middle.x, middle.y + AboveEyes - BodyHeight / 2f, middle.z);

        float dt = Mathf.Max(Time.deltaTime, 0.001f);
        Vector3 push = Vector3.zero;
        int hands = 0;
        for (int i = 0; i < 2; i++)
        {
            Vector3 hand = Hand(i), stop;
            // No arm, nothing to push with
            if (!CoopLevel.Current.Rip.HasArm(i))
            {
                touching[i] = false;
                at[i] = hand;
                continue;
            }
            if (touching[i] && Holds(i, hand)) stop = at[i];
            else touching[i] = Touches(at[i], hand - at[i], out stop, out normal[i]) && Vector3.Distance(stop, hand) < LetGoDistance;
            at[i] = touching[i] ? stop : hand;
            if (!touching[i]) continue;
            Vector3 way = stop - hand;
            way -= normal[i] * Mathf.Min(0f, Vector3.Dot(way, normal[i])); // a hand pushes off things, but it is not glued to them
            push += way;
            hands++;
        }

        Vector3 before = transform.position;
        if (hands > 0)
        {
            body.Move(push / hands);
            Vector3 moved = transform.position - before;
            recent[next++ % recent.Length] = moved / dt;
            Vector3 average = Vector3.zero;
            foreach (Vector3 one in recent) average += one / recent.Length;
            velocity = average.magnitude > slowestThrow ? Vector3.ClampMagnitude(average * throwStrength, fastest) * Strength : Vector3.zero;
        }
        else
        {
            velocity += Vector3.down * (Gravity * dt);
            CollisionFlags hit = body.Move(velocity * dt);
            recent[next++ % recent.Length] = Vector3.zero;
            if ((hit & CollisionFlags.Below) != 0)
            {
                velocity.y = 0f;
                velocity *= Mathf.Exp(-3f * dt); // slides to a stop
            }
            if ((hit & CollisionFlags.Above) != 0) velocity.y = Mathf.Min(velocity.y, 0f);
            if ((hit & CollisionFlags.Sides) != 0)
            {
                Vector3 really = (transform.position - before) / dt;
                velocity.x = really.x;
                velocity.z = really.z;
            }
        }
        lastRig = transform.position;
    }

    void Switch(bool on)
    {
        active = Active = on;
        walking.enabled = !on;
        if (falling != null) falling.enabled = !on;
        if (jumping != null) jumping.enabled = !on;
        if (on)
        {
            Restart();
            return;
        }
        leftHand.localPosition = rightHand.localPosition = Vector3.zero;
        // Back onto the feet
        body.enabled = false;
        transform.position = new Vector3(transform.position.x, FloorUnder(), transform.position.z);
        body.enabled = true;
    }

    void Restart()
    {
        velocity = Vector3.zero;
        for (int i = 0; i < recent.Length; i++) recent[i] = Vector3.zero;
        touching[0] = touching[1] = false;
        for (int i = 0; i < 2; i++) at[i] = eyes.position + Vector3.down * 0.25f; // reach out from the chest, never from inside a wall
        lastRig = transform.position;
    }

    float FloorUnder()
    {
        int count = Physics.RaycastNonAlloc(eyes.position, Vector3.down, hits, 20f, ~0, QueryTriggerInteraction.Ignore);
        float floor = float.NegativeInfinity;
        for (int i = 0; i < count; i++)
            if (hits[i].transform.IsChildOf(level)) floor = Mathf.Max(floor, hits[i].point.y);
        return floor > float.NegativeInfinity ? floor : 0f;
    }

    /// <summary>The palm, kept within an arm's length of the head.</summary>
    Vector3 Hand(int i)
    {
        Transform hand = i == 0 ? leftHand : rightHand;
        return eyes.position + Vector3.ClampMagnitude(hand.position - eyes.position, ArmLength);
    }

    /// <summary>
    /// A hand that touched something keeps its grip there until it is lifted. Looking for a new touch in every frame is not
    /// enough: a hand that moves along the floor, rather than into it, would slide over it like ice.
    /// </summary>
    bool Holds(int i, Vector3 hand)
    {
        Vector3 way = hand - at[i];
        if (Vector3.Dot(way, normal[i]) > LiftToLetGo) return false;
        if (!Touches(at[i], -normal[i] * 0.03f, out _, out _)) return false; // what it held is gone
        Vector3 along = Vector3.ProjectOnPlane(way, normal[i]);
        if (along.magnitude <= SlipDistance) return true;
        // The body is stuck behind something, so the hand slips after all.
        Touches(at[i], along * (1f - SlipDistance / along.magnitude), out at[i], out _);
        return true;
    }

    bool Touches(Vector3 from, Vector3 way, out Vector3 stop, out Vector3 surface)
    {
        surface = Vector3.up;
        stop = from + way;
        float distance = way.magnitude;
        if (distance < 1e-5f) way = Vector3.down;
        // Looks a little further, so that a hand resting on something keeps touching it.
        const float skin = 0.01f;
        int count = Physics.SphereCastNonAlloc(from, HandRadius, way.normalized, hits, distance + skin, ~0, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < count; i++)
            if (hits[i].distance > 0f && hits[i].distance < nearest && hits[i].transform.IsChildOf(level))
            {
                nearest = hits[i].distance;
                surface = hits[i].normal;
            }
        if (nearest == float.PositiveInfinity) return false;
        stop = from + way.normalized * Mathf.Max(0f, nearest - skin);
        return true;
    }
}
