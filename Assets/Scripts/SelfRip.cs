using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Interactors;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;

/// <summary>
/// Pull yourself apart, a setting in the menu. Squeeze the grip on your other hand or arm and pull, and it comes off.
/// The head takes both hands, and pulling up. A on the right hand grows everything back in layers.
/// </summary>
[DefaultExecutionOrder(20)] // after MonsterMode
public class SelfRip : MonoBehaviour
{
    const string Saved = "rip.self";
    const float ReachHand = 0.17f, ReachArm = 0.16f, ReachHead = 0.25f;
    const float PullHand = 0.15f, ReachFinger = 0.05f, PullFinger = 0.075f, PullArm = 0.26f, PullHead = 0.13f;

    [SerializeField] HorrorGame game;
    [SerializeField] PlayerBody body;
    [SerializeField] MonsterMode monster;
    [SerializeField] Transform eyes, leftHand, rightHand;

    enum Hold { Nothing, Finger, Hand, Arm, Head }

    class Side
    {
        public Transform At;
        public XRNode Node;
        public InputAction Grip;
        public XRBaseInteractor[] Tools;
        public int Stage; // of PlayerBody
        public float Since;
        public readonly int[] Fingers = new int[global::Fingers.Count]; // stages of a finger, of PlayerBody
        public readonly float[] FingerSince = new float[global::Fingers.Count];
        public int Finger; // of the other hand, that it has hold of
        public int AllFingers { get { int all = 0; for (int k = 0; k < Fingers.Length; k++) all |= Fingers[k] << k * 3; return all; } }
        public bool AnyFinger => Array.Exists(Fingers, f => f == PlayerBody.Whole);
        public Hold Holds;
        public Vector3 Start; // where it took hold, from the shoulder, or how far apart the hands were
    }

    Side[] sides;
    InputAction regrow;
    JumpProvider jumping;
    Light glow;
    AudioClip rip, squelch;
    bool jumpBlocked, wasActive, wasDown;
    float headStart;

    /// <summary>What the player chose in the menu.</summary>
    public static bool On
    {
        get => PlayerPrefs.GetInt(Saved, 0) == 1;
        set { PlayerPrefs.SetInt(Saved, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public const string How = "Squeeze grip on one finger, your hand or your arm, and pull\nYour head takes both hands: pull up\nA grows everything back";

    /// <summary>Not for the monster, and not at the roulette table, where the hands are needed.</summary>
    public bool Active => On && !monster.IAmMonster && !CoopLevel.Current.Roulette.Running && !CoopLevel.Current.Race.Riding;
    public bool HeadOff { get; private set; }
    /// <summary>A hand has hold of the other arm or of the head.</summary>
    public bool Holding => sides[0].Holds != Hold.Nothing || sides[1].Holds != Hold.Nothing;
    /// <summary>Both arms, for the others: the left one in the low four bits.</summary>
    public byte Limbs => (byte)(sides[0].Stage | sides[1].Stage << 4);
    /// <summary>Every finger, for the others: three bits each, the left hand first.</summary>
    public uint Fingers => (uint)(sides[0].AllFingers | sides[1].AllFingers << 15);
    bool Lost => Limbs != 0 || Fingers != 0;

    void Awake()
    {
        sides = new[] { MakeSide(leftHand, XRNode.LeftHand, "LeftHand", "j"), MakeSide(rightHand, XRNode.RightHand, "RightHand", "h") };
        regrow = new InputAction("Regrow", InputActionType.Button, "<XRController>{RightHand}/primaryButton");
        regrow.AddBinding("<Keyboard>/g");
        regrow.Enable();
        rip = ProceduralSounds.Rip();
        squelch = ProceduralSounds.Squelch();
    }

    static Side MakeSide(Transform at, XRNode node, string name, string key)
    {
        var side = new Side { At = at, Node = node, Grip = new InputAction("Hold Yourself " + name, InputActionType.Button, $"<XRController>{{{name}}}/{{GripButton}}") };
        side.Grip.AddBinding("<Keyboard>/" + key);
        side.Grip.Enable();
        side.Tools = Array.FindAll(at.GetComponentsInChildren<XRBaseInteractor>(true), t => t is NearFarInteractor || t is XRPokeInteractor);
        return side;
    }

    void Start()
    {
        jumping = FindAnyObjectByType<JumpProvider>(FindObjectsInactive.Include);
        // Without the flashlight there is just enough light to see your own hands.
        glow = new GameObject("Hand Glow").AddComponent<Light>();
        glow.transform.SetParent(eyes, false);
        glow.transform.localPosition = new Vector3(0f, -0.05f, 0.1f);
        glow.type = LightType.Point;
        glow.range = 2.6f;
        glow.intensity = 0.55f;
        glow.color = new Color(1f, 0.9f, 0.78f);
        glow.enabled = false;
    }

    void OnDestroy()
    {
        foreach (Side side in sides) side.Grip.Dispose();
        regrow.Dispose();
    }

    void Update()
    {
        bool active = Active;
        body.FreeRight = active || CoopLevel.Current.Sandbox.Running || CoopLevel.Current.Race.Riding || CoopLevel.Current.Simon.Running;
        bool lights = active && !game.IsDown;
        if (glow.enabled != lights) glow.enabled = lights;
        if (wasActive && !active || wasDown && !game.IsDown) MakeWhole();
        wasActive = active;
        wasDown = game.IsDown;

        if (active && !game.IsDown && !game.IsOver)
        {
            for (int i = 0; i < 2; i++) Pull(i);
            PullOffHead();
            if (Lost && regrow.WasPressedThisFrame()) Regrow();
        }
        else foreach (Side side in sides)
        {
            if (side.Holds == Hold.Finger) body.Stretch(0, 0, 0f);
            side.Holds = Hold.Nothing;
        }
        Grow();
        Apply();
    }

    /// <summary>A hand that is there, whoever took the other one.</summary>
    public bool HasHand(int i) => sides[i].Stage == PlayerBody.Whole && HasArm(i) && (monster.MyMissing & RemotePlayer.LeftHandBit << i) == 0;
    /// <summary>A hand without any fingers can't hold anything.</summary>
    public bool CanGrip(int i) => HasHand(i) && sides[i].AnyFinger;
    public bool HasArm(int i) => sides[i].Stage < PlayerBody.ArmOff && (monster.MyMissing & 1 << i) == 0;

    bool Carries(Side side) => Array.Exists(side.Tools, t => t != null && t.isActiveAndEnabled && t.hasSelection);

    void Pull(int i)
    {
        Side mine = sides[i], other = sides[1 - i];
        if (!CanGrip(i) || !mine.Grip.IsPressed())
        {
            if (mine.Holds == Hold.Finger) body.Stretch(1 - i, mine.Finger, 0f);
            mine.Holds = Hold.Nothing;
            return;
        }
        Vector3 at = mine.At.position;
        if (mine.Grip.WasPressedThisFrame() && !Carries(mine))
        {
            mine.Holds = Hold.Nothing;
            float apart = Vector3.Distance(at, other.At.position);
            bool free = other.Holds == Hold.Nothing || other.Holds == Hold.Head;
            int finger = free && HasHand(1 - i) ? NearestFinger(1 - i, at) : -1;
            if (finger >= 0)
            {
                mine.Holds = Hold.Finger;
                mine.Finger = finger;
                mine.Start = other.At.InverseTransformPoint(at);
            }
            else if (free && HasHand(1 - i) && apart < ReachHand)
            {
                mine.Holds = Hold.Hand;
                mine.Start = new Vector3(apart, 0f, 0f);
            }
            else if (Vector3.Distance(at, HeadMiddle) < ReachHead)
            {
                mine.Holds = Hold.Head;
                headStart = Lift;
            }
            else if (free && HasArm(1 - i) && body.DistanceToArm(1 - i, at) < ReachArm)
            {
                mine.Holds = Hold.Arm;
                mine.Start = at - body.Shoulder(1 - i);
            }
            if (mine.Holds != Hold.Nothing) Shake(mine, 0.6f, 0.08f);
        }

        float share;
        if (mine.Holds == Hold.Finger)
        {
            if (!HasHand(1 - i) || other.Fingers[mine.Finger] != PlayerBody.Whole)
            {
                mine.Holds = Hold.Nothing;
                return;
            }
            share = Vector3.Distance(other.At.InverseTransformPoint(at), mine.Start) / PullFinger;
            body.Stretch(1 - i, mine.Finger, Mathf.Clamp01(share));
            if (share > 0.1f) foreach (Side each in sides) Shake(each, Mathf.Clamp01(0.1f + share * 0.4f), 0.05f);
            if (share < 1f) return;
            mine.Holds = Hold.Nothing;
            TakeOffFinger(1 - i, mine.Finger);
            return;
        }
        if (mine.Holds == Hold.Hand) share = (Vector3.Distance(at, other.At.position) - mine.Start.x) / PullHand;
        else if (mine.Holds == Hold.Arm) share = Vector3.Distance(at - body.Shoulder(1 - i), mine.Start) / PullArm;
        else return;
        // Someone else took it in the meantime
        if (!HasArm(1 - i) || mine.Holds == Hold.Hand && !HasHand(1 - i))
        {
            mine.Holds = Hold.Nothing;
            return;
        }
        if (share > 0.1f)
        {
            Shake(mine, Mathf.Clamp01(0.15f + share * 0.6f), 0.05f);
            Shake(other, Mathf.Clamp01(0.15f + share * 0.6f), 0.05f);
        }
        if (share < 1f) return;
        TakeOff(1 - i, mine.Holds == Hold.Arm);
        mine.Holds = Hold.Nothing;
    }

    int NearestFinger(int side, Vector3 at)
    {
        global::Fingers hand = body.Hand(side);
        int best = -1;
        float nearest = ReachFinger;
        for (int k = 0; k < global::Fingers.Count; k++)
        {
            float gap = hand.Distance(k, at);
            if (sides[side].Fingers[k] != PlayerBody.Whole || gap >= nearest) continue;
            nearest = gap;
            best = k;
        }
        return best;
    }

    static readonly string[] FingerNames = { "INDEX FINGER", "MIDDLE FINGER", "RING FINGER", "LITTLE FINGER", "THUMB" };

    /// <summary>One finger comes off into the other hand.</summary>
    public void TakeOffFinger(int side, int finger)
    {
        Side by = sides[1 - side];
        body.Stretch(side, finger, 0f);
        sides[side].Fingers[finger] = PlayerBody.FingerOff;
        FingerCameOff(body, side, finger, sides[side].AllFingers, by.At, () => by.Grip.IsPressed(), PlayerProgress.Gloves.Current.Now);
        Apply();
        foreach (Side each in sides) Shake(each, 0.8f, 0.2f);
        game.Tell($"YOUR {FingerNames[finger]} CAME OFF\nPress A to grow it back");
    }

    /// <summary>Shows it on any player.</summary>
    public void FingerCameOff(PlayerBody torn, int side, int finger, int allFingers, Transform into, Func<bool> held, Color gloves)
    {
        global::Fingers hand = torn.Hand(side);
        torn.SetFingers(side, allFingers);
        TornLimb piece = TornLimb.TearFinger(hand, finger, into, held, torn.FingerEnd(side, finger));
        piece.Paint(gloves, gloves);
        AudioSource.PlayClipAtPoint(rip, piece.transform.position, 0.5f);
    }

    Vector3 HeadMiddle => eyes.position - eyes.forward * 0.07f;
    /// <summary>How far the hands are above the eyes.</summary>
    float Lift => (leftHand.position.y + rightHand.position.y) / 2f - eyes.position.y;

    void PullOffHead()
    {
        if (sides[0].Holds != Hold.Head || sides[1].Holds != Hold.Head) return;
        float share = (Lift - headStart) / PullHead;
        foreach (Side side in sides) Shake(side, Mathf.Clamp01(0.2f + share * 0.7f), 0.05f);
        if (share >= 1f) TakeOffHead();
    }

    /// <summary>The hand, or the whole arm, comes off into the other hand.</summary>
    public void TakeOff(int side, bool arm)
    {
        bool handless = sides[side].Stage != PlayerBody.Whole;
        int gone = sides[side].AllFingers;
        Array.Clear(sides[side].Fingers, 0, global::Fingers.Count); // the ones that were off grow back with the hand
        sides[side].Stage = arm ? PlayerBody.ArmOff : PlayerBody.HandOff;
        Side by = sides[1 - side];
        CameOff(body, side, arm, handless, by.At, () => by.Grip.IsPressed(), PlayerProgress.Gloves.Current.Now, PlayerProgress.Cloth(PlayerProgress.Jacket.Chosen, PlayerProgress.Hoodie.Chosen), gone);
        Apply();
        foreach (Side each in sides) Shake(each, 1f, 0.3f);
        if (side == 1)
            foreach (OwnerHammer tool in FindObjectsByType<OwnerHammer>(FindObjectsInactive.Include)) tool.PutAway();
        game.Tell($"YOUR {(arm ? "ARM" : "HAND")} CAME OFF\nPress A to grow it back");
    }

    public void TakeOffHead()
    {
        foreach (Side side in sides) side.Holds = Hold.Nothing;
        HeadOff = true;
        HeadCameOff(body, rightHand, () => sides[1].Grip.IsPressed());
        body.Missing = monster.MyMissing | RemotePlayer.HeadBit;
        foreach (Side each in sides) Shake(each, 1f, 0.5f);
        game.LoseHead();
    }

    // ---------- What everyone sees ----------

    /// <summary>Shows it on any player: this one, or a friend whose headset says so.</summary>
    public void CameOff(PlayerBody torn, int side, bool arm, bool handless, Transform into, Func<bool> held, Color gloves, Color cloth, int fingers = 0)
    {
        int limb = (arm ? RemotePlayer.LeftBit : RemotePlayer.LeftHandBit) << side;
        torn.LimbPlace(limb, out Vector3 at, out Quaternion turn);
        torn.SetStage(side, arm ? PlayerBody.ArmOff : PlayerBody.HandOff);
        TornLimb piece = TornLimb.Tear(monster.Torn(limb), at, turn, into, held, torn.Stump(limb));
        if (handless) piece.LoseHand();
        else
        {
            int lost = 0;
            for (int k = 0; k < global::Fingers.Count; k++) if (PlayerBody.FingerIn(fingers, k) != PlayerBody.Whole) lost |= 1 << k;
            piece.LoseFingers(lost);
        }
        piece.Paint(gloves, cloth);
        AudioSource.PlayClipAtPoint(rip, at, arm ? 1f : 0.8f);
    }

    public void HeadCameOff(PlayerBody torn, Transform into, Func<bool> held)
    {
        torn.LimbPlace(RemotePlayer.HeadBit, out Vector3 at, out Quaternion turn);
        torn.Missing |= RemotePlayer.HeadBit;
        TornLimb.Tear(monster.Torn(RemotePlayer.HeadBit), at, turn, into, held, torn.Stump(RemotePlayer.HeadBit));
        AudioSource.PlayClipAtPoint(rip, at);
    }

    // ---------- Growing back ----------

    /// <summary>Bone, inner skin, outer skin and then clothes, for everything that is off.</summary>
    public void Regrow()
    {
        bool any = false;
        foreach (Side side in sides)
        {
            for (int k = 0; k < side.Fingers.Length; k++)
            {
                if (side.Fingers[k] != PlayerBody.FingerOff) continue;
                side.Fingers[k]++;
                side.FingerSince[k] = Time.time;
                any = true;
            }
            if (side.Stage != PlayerBody.HandOff && side.Stage != PlayerBody.ArmOff) continue;
            side.Stage++;
            side.Since = Time.time;
            any = true;
        }
        if (any) AudioSource.PlayClipAtPoint(squelch, eyes.position + Vector3.down * 0.4f, 0.7f);
    }

    void Grow()
    {
        foreach (Side side in sides)
        {
            bool layer = false;
            for (int k = 0; k < side.Fingers.Length; k++)
            {
                if (side.Fingers[k] < PlayerBody.FingerBone || Time.time - side.FingerSince[k] < PlayerBody.GrowSeconds) continue;
                side.FingerSince[k] = Time.time;
                side.Fingers[k] = side.Fingers[k] == PlayerBody.FingerGlove ? PlayerBody.Whole : side.Fingers[k] + 1;
                layer = true;
            }
            if (layer)
            {
                AudioSource.PlayClipAtPoint(squelch, side.At.position, 0.35f);
                Shake(side, 0.4f, 0.1f);
            }
            if (side.Stage == PlayerBody.Whole || side.Stage == PlayerBody.HandOff || side.Stage == PlayerBody.ArmOff) continue;
            Shake(side, 0.12f, 0.05f);
            if (Time.time - side.Since < PlayerBody.GrowSeconds) continue;
            side.Since = Time.time;
            bool done = side.Stage == PlayerBody.ArmOff - 1 || side.Stage == PlayerBody.LastStage;
            side.Stage = done ? PlayerBody.Whole : side.Stage + 1;
            if (!done) AudioSource.PlayClipAtPoint(squelch, side.At.position, 0.5f);
            else Shake(side, 0.8f, 0.15f);
        }
    }

    void MakeWhole()
    {
        foreach (Side side in sides)
        {
            side.Stage = PlayerBody.Whole;
            side.Holds = Hold.Nothing;
            Array.Clear(side.Fingers, 0, side.Fingers.Length);
        }
        HeadOff = false;
    }

    void Apply()
    {
        for (int i = 0; i < 2; i++)
        {
            body.SetStage(i, sides[i].Stage);
            body.SetFingers(i, sides[i].AllFingers);
            // Neither a stump nor a hand without fingers can pick things up.
            bool can = CanGrip(i);
            foreach (XRBaseInteractor tool in sides[i].Tools)
                if (tool != null && tool.enabled != can) tool.enabled = can;
        }
        body.Missing = monster.MyMissing | (HeadOff || CoopLevel.Current.Roulette.IsHeadless((long)MonsterMode.MyId) ? RemotePlayer.HeadBit : 0);

        // A is also the jump button.
        bool block = Active && Lost;
        if (jumping != null && (block || jumpBlocked)) jumping.enabled = !block && !GorillaMove.Active;
        jumpBlocked = block;
    }

    static void Shake(Side side, float strength, float seconds) =>
        InputDevices.GetDeviceAtXRNode(side.Node).SendHapticImpulse(0, strength, seconds);
}
