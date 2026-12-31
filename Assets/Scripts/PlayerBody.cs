using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;

/// <summary>
/// The player's own body. It hangs below the headset, bends the arms to reach the controllers
/// and steps the feet along as the player moves.
/// </summary>
public class PlayerBody : MonoBehaviour
{
    [Header("Tracked by the headset")]
    [SerializeField] Transform eyes;
    [SerializeField] Transform leftWrist;
    [SerializeField] Transform rightWrist;

    [Tooltip("A friend's body: the head can be seen, and their game says what the hands do.")]
    [SerializeField] bool isFriend;

    [Header("Body parts")]
    [SerializeField] Transform torso;
    [SerializeField] Transform head;
    [Tooltip("Upper arm, forearm, thigh, shin and boot. Left side first, then right.")]
    [SerializeField] Transform[] limbs;
    [SerializeField] GameObject openHand;
    [SerializeField] GameObject closedHand;
    [SerializeField] GameObject rightOpen, rightClosed;
    [Tooltip("Bone, flesh and skin of the left arm, then of the right one. Each has an upper arm, a forearm and a hand.")]
    [SerializeField] GameObject[] bare;

    [Tooltip("Only on a friend's body, for the imposter: short nails left and right, then long ones.")]
    [SerializeField] GameObject[] nails = new GameObject[0];

    [Header("Flashlight in the right hand")]
    [SerializeField] Flashlight flashlight;
    [SerializeField] Renderer torch;
    [SerializeField] int lensMaterial;

    // Measurements of the model, in metres.
    const float EyeHeight = 1.66f, EyesAboveHips = 0.73f, EyesAheadOfHips = 0.15f;
    const float UpperArm = 0.29f, Forearm = 0.245f, Thigh = 0.44f, Shin = 0.40f, Ankle = 0.10f;
    const float StepDistance = 0.26f, StepSeconds = 0.24f, StepHeight = 0.09f;

    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    readonly Vector3[] planted = new Vector3[2], stepFrom = new Vector3[2];
    readonly Quaternion[] footTurn = new Quaternion[2], turnFrom = new Quaternion[2];
    readonly float[] stepTime = { 1f, 1f };
    InputAction grip, rightGrip;
    MaterialPropertyBlock lens;
    Color lensGlow;
    Vector3 lastHips, velocity;
    float yaw, size = 1f, tallest;
    int lastFoot;

    // How far an arm has grown back. The stages of a lost hand come first, then the same ones for a whole arm.
    public const int Whole = 0, HandOff = 1, ArmOff = 6, LastStage = 10;
    public const float GrowSeconds = 1.2f;
    const int Off = 0, Bone = 1, Flesh = 2, Skin = 3, Clothes = 4;

    static readonly int[] CapBits = { RemotePlayer.LeftBit, RemotePlayer.RightBit, RemotePlayer.HeadBit, RemotePlayer.LeftLegBit, RemotePlayer.RightLegBit };
    readonly GameObject[] caps = new GameObject[5], wristEnds = new GameObject[2];
    readonly int[] stages = new int[2];
    readonly float[] stageSince = new float[2];
    int missing;
    bool hidden, legless;

    /// <summary>What the monster took, in the bits of RemotePlayer.</summary>
    public int Missing
    {
        get => missing;
        set
        {
            if (missing == value) return;
            missing = value;
            ShowParts();
        }
    }

    /// <summary>What the player pulled off, and how far it has grown back.</summary>
    public void SetStage(int side, int stage)
    {
        if (stages[side] == stage) return;
        stages[side] = stage;
        stageSince[side] = Time.time;
        ShowParts();
        Pose();
    }

    // ---------- Single fingers ----------

    /// <summary>What each finger goes through, the same as a whole hand.</summary>
    public const int FingerOff = 1, FingerBone = 2, FingerGlove = 5;
    readonly int[] fingers = new int[2]; // three bits for each finger
    readonly float[,] fingerSince = new float[2, Fingers.Count];
    readonly GameObject[,] fingerEnds = new GameObject[2, Fingers.Count];
    readonly float[] sizes = new float[Fingers.Count];
    readonly Dictionary<GameObject, Fingers> models = new Dictionary<GameObject, Fingers>();
    int pulledSide, pulledFinger;
    float pulled;

    public static int FingerIn(int all, int finger) => Mathf.Min(all >> finger * 3 & 7, FingerGlove);

    Fingers FingersOf(GameObject hand)
    {
        if (!models.TryGetValue(hand, out Fingers found)) models[hand] = found = hand.GetComponent<Fingers>();
        return found;
    }

    /// <summary>The hand of that side the way it is now, open or closed.</summary>
    public Fingers Hand(int side) => FingersOf(side == 0 ? HandClosed ? closedHand : openHand : RightClosed ? rightClosed : rightOpen);

    /// <summary>Three bits for each finger: whole, off, bone, flesh, skin, or the glove growing over it.</summary>
    public void SetFingers(int side, int all)
    {
        if (fingers[side] == all) return;
        for (int k = 0; k < Fingers.Count; k++)
            if (FingerIn(all, k) != FingerIn(fingers[side], k)) fingerSince[side, k] = Time.time;
        fingers[side] = all;
        ShowParts();
        Pose();
    }

    /// <summary>A finger that is being pulled gets longer, until it comes off.</summary>
    public void Stretch(int side, int finger, float share)
    {
        if (pulled == share && pulledSide == side && pulledFinger == finger) return;
        pulledSide = side;
        pulledFinger = finger;
        pulled = share;
    }

    int FingerStage(int side, int finger) => Stage(side) == Whole ? FingerIn(fingers[side], finger) : 0;
    /// <summary>One of the bare layers can be seen through a gap in the glove.</summary>
    bool FingerShows(int side, int layer)
    {
        for (int k = 0; k < Fingers.Count; k++)
        {
            int now = FingerStage(side, k) - FingerOff;
            if (now == layer + 1 || now == layer + 2) return true;
        }
        return false;
    }

    /// <summary>Where a finger was.</summary>
    public Transform FingerEnd(int side, int finger) => fingerEnds[side, finger] == null ? null : fingerEnds[side, finger].transform;

    void ShowFingerEnds()
    {
        for (int side = 0; side < 2; side++)
            for (int k = 0; k < Fingers.Count; k++)
            {
                int now = FingerStage(side, k);
                bool open = !hidden && (now == FingerOff || now == FingerBone);
                if (open == (fingerEnds[side, k] != null)) continue;
                if (!open)
                {
                    Destroy(fingerEnds[side, k]);
                    fingerEnds[side, k] = null;
                    continue;
                }
                Fingers hand = FingersOf(side == 0 ? openHand : rightOpen);
                Transform holder = hand.transform.parent;
                fingerEnds[side, k] = Gore.Finger(holder, holder.InverseTransformPoint(hand.Base(k)), holder.InverseTransformVector(hand.Space.TransformVector(hand.LocalWay(k))));
            }
    }

    void PoseFingers(int side)
    {
        float Grown(int k) => Mathf.Max(0.02f, Mathf.SmoothStep(0f, 1f, (Time.time - fingerSince[side, k]) / GrowSeconds));
        for (int k = 0; k < Fingers.Count; k++)
        {
            int now = FingerStage(side, k);
            sizes[k] = now == Whole ? 1f + (pulledSide == side && pulledFinger == k ? pulled * 0.22f : 0f) : now == FingerGlove ? Grown(k) : 0f;
        }
        GameObject open = side == 0 ? openHand : rightOpen, closed = side == 0 ? closedHand : rightClosed;
        if (open.activeSelf) FingersOf(open).Show(sizes, true);
        if (closed.activeSelf) FingersOf(closed).Show(sizes, true);
        for (int i = 0; i < 3; i++)
        {
            GameObject layer = bare[side * 9 + i * 3 + 2];
            if (!layer.activeSelf) continue;
            bool wholeHand = Stage(side) != Whole;
            for (int k = 0; k < Fingers.Count; k++)
            {
                int now = FingerStage(side, k) - FingerOff;
                sizes[k] = wholeHand || now == i + 2 ? 1f : now == i + 1 ? Grown(k) : 0f;
            }
            FingersOf(layer).Show(sizes, wholeHand);
        }
    }

    /// <summary>The stage an arm shows, with what the monster took.</summary>
    int Stage(int side)
    {
        if ((missing & RemotePlayer.LeftBit << side) != 0) return ArmOff;
        if ((missing & RemotePlayer.LeftHandBit << side) != 0 && stages[side] < ArmOff) return HandOff;
        return stages[side];
    }

    static int Layer(int stage) => stage >= ArmOff ? stage - ArmOff : stage - HandOff;

    /// <summary>Raw ends: at a shoulder, the neck, a hip or a wrist, until flesh and skin have grown over them.</summary>
    void ShowEnds()
    {
        for (int i = 0; i < caps.Length; i++)
        {
            bool open = i < 2 ? Stage(i) >= ArmOff && Layer(Stage(i)) <= Flesh : (missing & CapBits[i]) != 0;
            if (open == (caps[i] != null)) continue;
            if (!open)
            {
                Destroy(caps[i]);
                caps[i] = null;
            }
            else if (i == 2) caps[i] = Gore.Cap(torso, new Vector3(0f, 0.52f, 0.02f), Vector3.up, 1.1f);
            else if (i > 2) caps[i] = Gore.Cap(torso, new Vector3(0.095f * Side(i - 3), -0.1f, 0f), Vector3.down, 1.3f);
            else caps[i] = Gore.Cap(torso, ShoulderAt(i), new Vector3(Side(i), -0.25f, 0f), 1f);
        }
        for (int side = 0; side < 2; side++)
        {
            int stage = Stage(side);
            bool open = stage >= HandOff && stage < ArmOff && Layer(stage) <= Bone;
            if (open == (wristEnds[side] != null)) continue;
            if (open) wristEnds[side] = Gore.Wrist(limbs[side * 5 + 1], new Vector3(0f, 0f, 0.262f), Vector3.forward);
            else
            {
                Destroy(wristEnds[side]);
                wristEnds[side] = null;
            }
        }
    }

    /// <summary>The whole body is gone, because the player is the monster.</summary>
    public bool Hidden
    {
        get => hidden;
        set
        {
            if (hidden == value) return;
            hidden = value;
            gameObject.SetActive(!hidden);
            ShowParts();
        }
    }

    /// <summary>Moving on the arms: the legs would only go through the floor.</summary>
    public bool Legless
    {
        set
        {
            if (legless == value) return;
            legless = value;
            ShowParts();
        }
    }

    void ShowParts()
    {
        for (int side = 0; side < 2; side++)
        {
            int stage = Stage(side), layer = Layer(stage);
            bool arm = stage >= ArmOff, sleeve = !arm || layer == Clothes, leg = !legless && (missing & RemotePlayer.LeftLegBit << side) == 0;
            for (int part = 0; part < 5; part++) limbs[side * 5 + part].gameObject.SetActive(part < 2 ? sleeve : leg);
            // A new layer grows over the one before it, which stays until the new one is done.
            for (int i = 0; i < 3; i++)
            {
                bool there = !hidden && stage != Whole && (layer == i + 1 || layer == i + 2);
                bare[side * 9 + i * 3].SetActive(there && arm);
                bare[side * 9 + i * 3 + 1].SetActive(there && arm);
                bare[side * 9 + i * 3 + 2].SetActive(there || !hidden && FingerShows(side, i));
            }
        }
        head.gameObject.SetActive((missing & RemotePlayer.HeadBit) == 0);
        rightWrist.localPosition = FreeHand ? Mirrored(leftWrist.localPosition) : torchWrist;
        ShowEnds();
        ShowFingerEnds();
        ShowHands();
    }

    int creep;
    /// <summary>The imposter: at 1 it has nails, at 2 they are long and an arm starts to grow, at 3 the arm is far too big.</summary>
    public int Creep
    {
        set
        {
            if (creep == value) return;
            creep = value;
            for (int i = 0; i < nails.Length; i++) nails[i].SetActive(creep > 0 && i / 2 == (creep > 1 ? 1 : 0));
            GrowHand(rightOpen.transform, 1, Vector3.one * ArmSize);
        }
    }
    float ArmSize => creep < 2 ? 1f : creep == 2 ? 1.3f : 1.8f;

    bool FreeHand => gunInRight || freeRight;
    bool HasGlove(int side) => !hidden && (Stage(side) == Whole || Layer(Stage(side)) == Clothes);

    void ShowHands()
    {
        bool left = HasGlove(0), right = HasGlove(1);
        Show(closedHand, left && HandClosed);
        Show(openHand, left && !HandClosed);
        Show(torch.gameObject, right && !FreeHand);
        Show(rightClosed, right && FreeHand && (gunInRight || RightClosed));
        Show(rightOpen, right && FreeHand && !gunInRight && !RightClosed);
    }

    static void Show(GameObject part, bool on)
    {
        if (part.activeSelf != on) part.SetActive(on);
    }

    static Vector3 Mirrored(Vector3 at) => new Vector3(-at.x, at.y, at.z);

    /// <summary>Each layer spreads from the shoulder to the fingers, or gets thicker.</summary>
    void PoseLayers(int side)
    {
        int stage = Stage(side);
        if (stage == Whole)
        {
            if (!growing[side]) return;
            growing[side] = false;
        }
        else growing[side] = true;
        bool arm = stage >= ArmOff;
        int layer = stage == Whole ? Clothes : Layer(stage);
        float grown = stage == Whole ? 1f : Mathf.Clamp01((Time.time - stageSince[side]) / GrowSeconds);
        // The upper arm, then the forearm, then the hand
        float Share(int part) => stage == Whole ? 1f : arm ? Mathf.SmoothStep(0f, 1f, grown * 2.2f - part * 0.6f) : grown;
        for (int i = 0; i < 3; i++)
        {
            bool isNew = layer == i + 1;
            for (int part = 0; part < 2; part++)
            {
                Transform sleeve = limbs[side * 5 + part], under = bare[side * 9 + i * 3 + part].transform;
                Vector3 scale = sleeve.localScale;
                float share = isNew ? Mathf.Max(Share(part), 0.01f) : 1f;
                if (i == 0) scale.z *= share; // bones get longer
                else scale = new Vector3(scale.x * Mathf.Lerp(0.3f, 1f, share), scale.y * Mathf.Lerp(0.3f, 1f, share), scale.z);
                under.SetPositionAndRotation(sleeve.position, sleeve.rotation);
                under.localScale = scale;
            }
            float hand = isNew ? Mathf.Max(Share(2), 0.01f) : 1f, thick = Mathf.Lerp(0.3f, 1f, hand);
            GrowHand(bare[side * 9 + i * 3 + 2].transform, side, i == 0 ? Vector3.one * hand : new Vector3(thick, thick, 1f));
        }
        if (layer != Clothes) return;
        if (arm)
            for (int part = 0; part < 2; part++) limbs[side * 5 + part].localScale = Vector3.Scale(limbs[side * 5 + part].localScale, new Vector3(1f, 1f, Mathf.Max(Share(part), 0.01f)));
        foreach (GameObject glove in side == 0 ? new[] { openHand, closedHand } : new[] { rightOpen, rightClosed }) GrowHand(glove.transform, side, Vector3.one * Mathf.Max(Share(2), 0.01f));
    }

    /// <summary>Scales a hand about its wrist. The right ones are left ones in a mirror.</summary>
    void GrowHand(Transform hand, int side, Vector3 scale)
    {
        Vector3 wrist = side == 0 ? leftWrist.localPosition : Mirrored(leftWrist.localPosition);
        hand.localPosition = wrist - Vector3.Scale(wrist, scale);
        hand.localScale = side == 0 ? scale : Mirrored(scale);
    }

    public Transform Torso => torso;
    public Transform HeadPart => head;
    /// <summary>Upper arm, forearm, thigh, shin and boot.</summary>
    public Transform LimbPart(int side, int part) => limbs[side * 5 + part];
    /// <summary>The upper or the lower part of an arm or a leg, whichever a point is closer to.</summary>
    public Transform ArmPart(int side, Vector3 point) => Closer(limbs[side * 5], limbs[side * 5 + 1], point);
    public Transform LegPart(int side, Vector3 point) => Closer(limbs[side * 5 + 2], limbs[side * 5 + 3], point);
    static Transform Closer(Transform upper, Transform lower, Vector3 point) => Vector3.Dot(point - lower.position, lower.position - upper.position) > 0f ? lower : upper;
    public IEnumerable<Transform> LegParts
    {
        get { for (int side = 0; side < 2; side++) for (int part = 2; part < 5; part++) yield return limbs[side * 5 + part]; }
    }

    static Vector3 ShoulderAt(int side) => new Vector3(0.19f * Side(side), 0.435f, -0.012f);
    public Vector3 Shoulder(int side) => torso.TransformPoint(ShoulderAt(side));
    /// <summary>The place a missing limb came from.</summary>
    public Transform Stump(int limb)
    {
        for (int side = 0; side < 2; side++)
            if (limb == RemotePlayer.LeftHandBit << side) return WristEnd(side);
        GameObject cap = caps[System.Array.IndexOf(CapBits, limb)];
        return cap == null ? null : cap.transform;
    }

    /// <summary>Where a limb is now, for the copy that comes off. An arm points from the shoulder to the hand.</summary>
    public void LimbPlace(int limb, out Vector3 at, out Quaternion turn)
    {
        if (limb == RemotePlayer.HeadBit)
        {
            at = eyes.position;
            turn = eyes.rotation;
            return;
        }
        int index = System.Array.IndexOf(CapBits, limb);
        if (index < 0)
        {
            WristPlace(limb == RemotePlayer.LeftHandBit ? 0 : 1, out at, out turn);
            return;
        }
        if (index > 2)
        {
            at = limbs[(index - 3) * 5 + 2].position;
            turn = Quaternion.LookRotation(limbs[(index - 3) * 5 + 4].position - at, Facing * Vector3.forward);
            return;
        }
        at = Shoulder(index);
        turn = Quaternion.LookRotation((index == 0 ? leftWrist : rightWrist).position - at, Vector3.up);
    }

    public void WristPlace(int side, out Vector3 at, out Quaternion turn)
    {
        Transform wrist = side == 0 ? leftWrist : rightWrist;
        at = wrist.position;
        turn = wrist.rotation;
    }

    public Transform WristEnd(int side) => wristEnds[side] == null ? null : wristEnds[side].transform;

    public Vector3 Elbow(int side) => limbs[side * 5 + 1].position;

    /// <summary>From a point to the bent arm, without the hand.</summary>
    public float DistanceToArm(int side, Vector3 point)
    {
        Vector3 elbow = limbs[side * 5 + 1].position;
        return Mathf.Min(ToLine(point, Shoulder(side), elbow), ToLine(point, elbow, (side == 0 ? leftWrist : rightWrist).position));
    }

    public float DistanceToLeg(int side, Vector3 point)
    {
        Vector3 hip = limbs[side * 5 + 2].position, knee = limbs[side * 5 + 3].position;
        // The top of the thigh is still the body.
        return Mathf.Min(ToLine(point, Vector3.Lerp(hip, knee, 0.35f), knee), ToLine(point, knee, limbs[side * 5 + 4].position));
    }

    static float ToLine(Vector3 point, Vector3 from, Vector3 to)
    {
        Vector3 along = to - from;
        return Vector3.Distance(point, from + along * Mathf.Clamp01(Vector3.Dot(point - from, along) / Mathf.Max(along.sqrMagnitude, 1e-6f)));
    }

    public bool HandClosed { get; set; }
    public bool RightClosed { get; set; }

    bool gunInRight, freeRight;
    readonly bool[] growing = new bool[2];
    Vector3 torchWrist;

    /// <summary>The right hand holds the revolver, so it can't hold the flashlight.</summary>
    public bool GunInRight
    {
        set
        {
            if (gunInRight == value) return;
            gunInRight = value;
            ShowParts();
        }
    }

    /// <summary>The right hand has put the flashlight away.</summary>
    public bool FreeRight
    {
        set
        {
            if (freeRight == value) return;
            freeRight = value;
            ShowParts();
        }
    }

    static Roulette Table => CoopLevel.Current == null || !CoopLevel.Current.Roulette.Running ? null : CoopLevel.Current.Roulette;
    bool seated;
    /// <summary>The kart they sit in, or null.</summary>
    public Transform Ride { get; set; }
    static readonly Vector3 Pedals = new Vector3(0.13f, 0.16f, 0.45f);
    public bool TorchOn { get; set; }

    void Awake()
    {
        grip = new InputAction("Close Left Hand", InputActionType.Button, "<XRController>{LeftHand}/{GripButton}");
        rightGrip = new InputAction("Close Right Hand", InputActionType.Button, "<XRController>{RightHand}/{GripButton}");
        torchWrist = rightWrist.localPosition;
        lens = new MaterialPropertyBlock();
        lensGlow = torch.sharedMaterials[lensMaterial].GetColor(EmissionColor);

        // The player looks out from inside the head, so only its shadow is drawn.
        if (!isFriend)
            foreach (Renderer part in head.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = ShadowCastingMode.ShadowsOnly;
    }

    void OnEnable()
    {
        if (!isFriend) { grip.Enable(); rightGrip.Enable(); }
        Application.onBeforeRender += Pose;
        yaw = HeadYaw();
        PlantFeet();
    }

    void OnDisable()
    {
        grip.Disable();
        rightGrip.Disable();
        Application.onBeforeRender -= Pose;
    }

    void OnDestroy()
    {
        grip.Dispose();
        rightGrip.Dispose();
    }

    float Floor => Ride != null ? Ride.position.y : seated && Table != null ? Table.Middle.y : transform.position.y;
    Quaternion Facing => Quaternion.Euler(0f, yaw, 0f);
    static float Side(int side) => side == 0 ? -1f : 1f;

    void LateUpdate()
    {
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        bool sits = Table != null || Ride != null;
        if (seated != sits)
        {
            seated = sits;
            tallest = 0f;
            PlantFeet();
        }
        // Fit the body to the player's standing height, so that ducking bends the knees.
        if (!seated) tallest = Mathf.Max(tallest, eyes.position.y - Floor);
        size = seated ? 1f : Mathf.Clamp(tallest / EyeHeight, 0.7f, 1.2f);
        if (!isFriend) GunInRight = Table != null ? Table.GunHand == 2 : CoopLevel.Current != null && (CoopLevel.Current.Sandbox.GunOut || CoopLevel.Current.OwnerGun.IsOut);

        // The body turns once the head has turned far enough, and settles behind it while walking.
        float headYaw = HeadYaw();
        float turn = Mathf.DeltaAngle(yaw, headYaw);
        if (Mathf.Abs(turn) > 35f) yaw = headYaw - Mathf.Sign(turn) * 35f;
        yaw = Mathf.LerpAngle(yaw, headYaw, dt * (0.6f + 5f * Mathf.Clamp01(velocity.magnitude)));

        if (Ride != null) yaw = Ride.eulerAngles.y;
        else if (seated)
        {
            Vector3 table = Table.Middle - eyes.position;
            yaw = Mathf.Atan2(table.x, table.z) * Mathf.Rad2Deg;
        }

        Vector3 hips = Hips();
        Vector3 moved = Vector3.ProjectOnPlane(hips - lastHips, Vector3.up);
        lastHips = hips;
        if (Ride != null || moved.magnitude > 0.8f) PlantFeet(); // teleported
        else velocity = Vector3.Lerp(velocity, moved / dt, 10f * dt);

        for (int foot = 0; foot < 2; foot++) MoveFoot(foot);

        if (!isFriend)
        {
            HandClosed = grip.IsPressed();
            RightClosed = rightGrip.IsPressed();
            TorchOn = flashlight.IsOn;
        }
        if (!isFriend) Legless = GorillaMove.Active;
        ShowHands();

        lens.SetColor(EmissionColor, TorchOn ? lensGlow : Color.black);
        torch.SetPropertyBlock(lens, lensMaterial);
        Pose();
    }

    float HeadYaw()
    {
        // Looking straight down, the top of the head points the way the player faces.
        Vector3 ahead = eyes.forward - eyes.up * Mathf.Clamp(eyes.forward.y, -1f, 1f);
        return Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
    }

    Vector3 Hips()
    {
        Vector3 hips = eyes.position - Facing * Vector3.forward * (EyesAheadOfHips * size);
        hips.y = Mathf.Max(eyes.position.y - EyesAboveHips * size, Floor + 0.25f);
        return hips;
    }

    void MoveFoot(int foot)
    {
        Vector3 home = FootHome(foot) + Vector3.ClampMagnitude(velocity * 0.16f, 0.35f);
        float speed = velocity.magnitude;
        if (stepTime[foot] < 1f)
        {
            float seconds = StepSeconds / Mathf.Max(1f, speed);
            stepTime[foot] = Mathf.Min(1f, stepTime[foot] + Time.deltaTime / seconds);
            float t = Mathf.SmoothStep(0f, 1f, stepTime[foot]);
            planted[foot] = Vector3.Lerp(stepFrom[foot], home, t) + Vector3.up * (StepHeight * Mathf.Sin(t * Mathf.PI));
            footTurn[foot] = Quaternion.Slerp(turnFrom[foot], FootTurn(foot), t);
            return;
        }

        bool due = Vector3.Distance(planted[foot], home) > StepDistance * size || Quaternion.Angle(footTurn[foot], FootTurn(foot)) > 40f;
        int other = 1 - foot;
        bool othersTurn = lastFoot == foot && Vector3.Distance(planted[other], FootHome(other)) > 0.1f;
        if (!due || stepTime[other] < 1f || othersTurn) return;
        stepFrom[foot] = planted[foot];
        turnFrom[foot] = footTurn[foot];
        stepTime[foot] = 0f;
        lastFoot = foot;
    }

    Quaternion FootTurn(int foot) => Quaternion.Euler(0f, yaw + 8f * Side(foot), 0f);

    Vector3 FootHome(int foot)
    {
        if (Ride != null) return Ride.TransformPoint(Vector3.Scale(Pedals, new Vector3(Side(foot), 1f, 1f)));
        Vector3 at = Hips() + Facing * new Vector3(0.115f * Side(foot) * size, 0f, seated ? 0.44f : 0.02f);
        at.y = Floor + Ankle * size;
        return at;
    }

    void PlantFeet()
    {
        velocity = Vector3.zero;
        lastHips = Hips();
        for (int foot = 0; foot < 2; foot++)
        {
            planted[foot] = FootHome(foot);
            footTurn[foot] = FootTurn(foot);
            stepTime[foot] = 1f;
        }
    }

    [BeforeRenderOrder(200)] // after the headset and controllers have moved
    void Pose()
    {
        if (Ride != null) // it has moved since
        {
            yaw = Ride.eulerAngles.y;
            for (int foot = 0; foot < 2; foot++) { planted[foot] = FootHome(foot); footTurn[foot] = Ride.rotation * Quaternion.Euler(-35f, 8f * Side(foot), 0f); }
        }
        Vector3 hips = Hips();
        Quaternion facing = Facing;
        float sway = Mathf.Clamp01(velocity.magnitude) * Mathf.Sin(Time.time * 7f);
        torso.SetPositionAndRotation(hips, facing * Quaternion.Euler(0f, 2f * sway, 1.2f * sway));
        torso.localScale = Vector3.one * size;
        head.SetPositionAndRotation(eyes.position, eyes.rotation);

        for (int side = 0; side < 2; side++)
        {
            int part = side * 5;
            Vector3 shoulder = Shoulder(side);
            Vector3 wrist = (side == 0 ? leftWrist : rightWrist).position;
            Vector3 elbowOut = facing * new Vector3(0.5f * Side(side), -1f, -0.45f);
            Bend(limbs[part], limbs[part + 1], shoulder, wrist, UpperArm, Forearm, elbowOut, facing * Vector3.forward);

            Vector3 hip = torso.TransformPoint(new Vector3(0.095f * Side(side), -0.07f, 0f));
            Vector3 kneeOut = facing * new Vector3(0.12f * Side(side), seated ? 1.2f : 0f, 1f);
            Bend(limbs[part + 2], limbs[part + 3], hip, planted[side], Thigh, Shin, kneeOut, facing * Vector3.forward);
            limbs[part + 4].SetPositionAndRotation(planted[side], footTurn[side]);
            limbs[part + 4].localScale = Vector3.one * size;
            PoseLayers(side);
            PoseFingers(side);
            if (side == 1 && creep > 1)
                for (int i = 0; i < 2; i++) limbs[part + i].localScale = Vector3.Scale(limbs[part + i].localScale, new Vector3(ArmSize, ArmSize, 1f));
        }
    }

    /// <summary>Bends two parts so that they join start and end, stretching a little if the end is out of reach.</summary>
    void Bend(Transform upper, Transform lower, Vector3 start, Vector3 end, float upperLength, float lowerLength, Vector3 bendTowards, Vector3 up)
    {
        Vector3 span = end - start;
        float distance = Mathf.Max(span.magnitude, 0.05f);
        float stretch = Mathf.Max(size, distance / ((upperLength + lowerLength) * 0.999f));
        float a = upperLength * stretch, b = lowerLength * stretch;
        distance = Mathf.Max(distance, Mathf.Abs(a - b) + 0.01f);

        Vector3 direction = span.normalized;
        float along = (a * a - b * b + distance * distance) / (2f * distance);
        Vector3 aside = Vector3.ProjectOnPlane(bendTowards, direction).normalized;
        Vector3 joint = start + direction * along + aside * Mathf.Sqrt(Mathf.Max(0f, a * a - along * along));

        Place(upper, start, joint, up, stretch);
        Place(lower, joint, end, up, stretch);
    }

    void Place(Transform part, Vector3 from, Vector3 to, Vector3 up, float stretch)
    {
        part.SetPositionAndRotation(from, Quaternion.LookRotation(to - from, up));
        part.localScale = new Vector3(size, size, stretch);
    }
}
