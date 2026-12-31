using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// A generator with a hand crank. Hold the grip on the crank and turn it round and round until the engine catches.
/// Once it runs, it runs for everyone in the lobby. The monster can't start one.
/// </summary>
public class Generator : MonoBehaviour
{
    [SerializeField] HorrorGame game;
    [Tooltip("Turns about its forward, with the handle up.")]
    [SerializeField] Transform crank;
    [SerializeField] Light lamp;
    [Tooltip("Grows from left to right as it charges.")]
    [SerializeField] Transform bar;
    [SerializeField] TextMesh words;

    [SerializeField] float turnsNeeded = 7f;
    [SerializeField] float handleLength = 0.19f;
    [SerializeField] float grabDistance = 0.24f;
    [Tooltip("A hand that gets this far from the crank loses it.")]
    [SerializeField] float letGoDistance = 0.5f;

    readonly bool[] wasGripping = new bool[2];
    AudioSource sound, engine;
    AudioClip clunk;
    Quaternion crankRest;
    int hand = -1;
    float turn, lastAngle, turned, startedAt, nextClunk, shake, ranFor;

    public bool IsOn { get; private set; }
    /// <summary>From 0 to 1.</summary>
    public float Charge { get; private set; }
    public bool IsHeld => hand >= 0;
    /// <summary>Where the red handle is now.</summary>
    public Vector3 Handle => crank.position + crank.up * handleLength + crank.forward * 0.1f;
    public Transform Crank => crank;

    void Awake()
    {
        crankRest = crank.localRotation;
        sound = gameObject.AddComponent<AudioSource>();
        sound.spatialBlend = 1f;
        sound.minDistance = 1f;
        sound.maxDistance = 14f;
        clunk = ProceduralSounds.Clunk();
        engine = gameObject.AddComponent<AudioSource>();
        engine.spatialBlend = 1f;
        engine.minDistance = 0.8f;
        engine.maxDistance = 9f;
        engine.rolloffMode = AudioRolloffMode.Linear;
        engine.volume = 0.16f;
        engine.loop = true;
        engine.playOnAwake = false;
        ShowCharge();
    }

    /// <summary>It caught. Also when a friend did it, or it ran before this player joined.</summary>
    public void Run()
    {
        if (IsOn) return;
        IsOn = true;
        hand = -1;
        Charge = 1f;
        engine.clip = ProceduralSounds.Engine();
        engine.pitch = 0.6f;
        engine.Play();
        ShowCharge();
    }

    void Update()
    {
        if (IsOn)
        {
            ranFor += Time.deltaTime;
            engine.pitch = Mathf.Lerp(0.45f, 0.75f, ranFor / 2f);
            return;
        }
        CoopLevel level = CoopLevel.Current;
        bool may = !game.IsOver && !game.IsDown && !level.Monster.IAmMonster;
        for (int i = 0; i < 2; i++)
        {
            bool grips = i == 0 ? level.Monster.LeftGrip : level.Monster.RightGrip;
            bool now = grips && !wasGripping[i];
            wasGripping[i] = grips;
            if (hand == i && (!grips || !may)) hand = -1;
            if (!now || !may || hand >= 0 || !level.Monster.HasHand(i)) continue;
            Vector3 at = HandAt(i);
            if (Vector3.Distance(at, Handle) > grabDistance && Vector3.Distance(at, crank.position) > grabDistance) continue;
            hand = i;
            lastAngle = AngleOf(at);
            turned = 0f;
            startedAt = Charge;
        }
        if (hand >= 0) Wind(HandAt(hand));
        else FollowFriend();
        crank.localRotation = crankRest * Quaternion.Euler(0f, 0f, turn);
    }

    void Wind(Vector3 at)
    {
        if (Vector3.Distance(at, crank.position) > letGoDistance)
        {
            hand = -1;
            return;
        }
        float step = Mathf.DeltaAngle(lastAngle, AngleOf(at));
        lastAngle += step;
        turned += step;
        turn += Mathf.DeltaAngle(turn, lastAngle);
        // Either way round is fine, but wiggling it to and fro gets nowhere.
        float charge = Mathf.Min(1f, startedAt + Mathf.Abs(turned) / (360f * turnsNeeded));
        if (charge <= Charge) return;
        nextClunk -= (charge - Charge) * turnsNeeded * 3f; // three to a turn
        Charge = charge;
        if (nextClunk <= 0f)
        {
            nextClunk = 1f;
            sound.pitch = 0.8f + 0.7f * Charge;
            sound.PlayOneShot(clunk, 0.7f);
            InputDevices.GetDeviceAtXRNode(hand == 0 ? XRNode.LeftHand : XRNode.RightHand).SendHapticImpulse(0, 0.25f + 0.4f * Charge, 0.05f);
        }
        ShowCharge();
        if (Charge >= 1f) game.StartGenerator(this);
    }

    /// <summary>A friend's hand at the crank turns it for the look of it. Their own game counts the turns.</summary>
    void FollowFriend()
    {
        foreach (RemotePlayer friend in Coop.Others)
            for (int i = 0; i < 2; i++)
            {
                Vector3 at = friend.HandAt(i).position;
                if (Vector3.Distance(at, Handle) > grabDistance) continue;
                turn += Mathf.DeltaAngle(turn, AngleOf(at)) * (1f - Mathf.Exp(-14f * Time.deltaTime));
                return;
            }
    }

    static Vector3 HandAt(int i) => i == 0 ? CoopLevel.Current.LeftHand.position : CoopLevel.Current.RightHand.position;

    /// <summary>Where round the crank a point is, in degrees. 0 is straight up.</summary>
    float AngleOf(Vector3 point)
    {
        Vector3 local = Quaternion.Inverse(crank.parent.rotation * crankRest) * (point - crank.position);
        return Mathf.Atan2(-local.x, local.y) * Mathf.Rad2Deg;
    }

    void ShowCharge()
    {
        bar.localScale = new Vector3(Mathf.Max(0.001f, Charge), 1f, 1f);
        lamp.color = IsOn ? new Color(0.25f, 1f, 0.35f) : new Color(1f, 0.16f, 0.08f);
        words.text = IsOn ? "RUNNING" : "GRIP THE CRANK\nAND TURN IT";
        words.color = IsOn ? new Color(0.35f, 1f, 0.45f) : new Color(1f, 0.75f, 0.3f);
    }
}
