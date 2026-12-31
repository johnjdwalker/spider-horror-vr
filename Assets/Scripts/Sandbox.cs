using System.Collections.Generic;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>
/// The sandbox: a bright test room with people who are not real. X opens its menu. They stand still, and the player can
/// punch them, pull them apart and shoot them, as a person or as any monster. Alone, or in a lobby, where everyone only sees their own.
/// </summary>
[DefaultExecutionOrder(-10)] // before MonsterMode, which leaves a hand alone that has hold of something here
public class Sandbox : MonoBehaviour
{
    public const int MostNpcs = 8;
    const ulong FirstNpc = 3000;
    const float PunchSpeed = 1.5f, PunchAgain = 0.35f, HeartReach = 0.15f, HeartPull = 0.17f, TorsoReach = 0.09f, SplitPull = 0.34f, MonsterPull = 0.45f;
    /// <summary>The middle of the floor is the middle of the room.</summary>
    public const float HalfWidth = 8f, HalfDepth = 6f;

    [SerializeField] HorrorGame game;
    [SerializeField] MonsterMode monster;
    [SerializeField] GameObject room;
    [SerializeField] Transform eyes, leftHand, rightHand;
    [Tooltip("The parts of a body that opens. Switched off.")]
    [SerializeField] Transform torsoKit;
    [SerializeField] GameObject redMark, boneWound;
    [Tooltip("In the order of Guns, without the first one.")]
    [SerializeField] GameObject[] guns;
    [Tooltip("What sits in the fist, and the end of the barrel, for each gun.")]
    [SerializeField] Vector3[] handles, muzzles;
    [SerializeField] Light flash;
    [SerializeField] Color ambient = new Color(0.92f, 0.92f, 0.95f);

    public static readonly string[] Guns = { "no gun", "revolver", "shotgun", "machine pistol" };
    public const int Revolver = 1, Shotgun = 2, MachinePistol = 3;

    class Hand
    {
        public Transform At;
        public XRNode Node;
        public InputAction Grip;
        public Vector3 Before;
        public float NextPunch;
        public SandboxNpc Heart, Torso; // what it has hold of
        public Vector3 Start;
    }

    readonly List<SandboxNpc> npcs = new List<SandboxNpc>();
    readonly Dictionary<ulong, (GameObject gun, int which)> others = new Dictionary<ulong, (GameObject, int)>();
    Hand[] hands;
    InputAction fire;
    AudioSource sound;
    AudioClip punch, splat, bang, rip, scream;
    Color normalAmbient;
    ulong next = FirstNpc;
    float nextShot, flashUntil, kick, nextCry;

    public bool Running { get; private set; }
    public int Gun { get; private set; }
    /// <summary>The right hand holds a gun, not a flashlight.</summary>
    public bool GunOut => Running && Gun > 0 && !monster.IAmMonster;
    public int Count => npcs.Count;
    public IReadOnlyList<SandboxNpc> Npcs => npcs;
    public IEnumerable<RemotePlayer> Bodies => npcs.Where(n => n != null).Select(n => n.Player);
    public GameObject RedMark => redMark;
    public GameObject BoneWound => boneWound;
    public Vector3 Middle => room.transform.position;
    /// <summary>A hand is pulling at someone's body, so it doesn't take a limb.</summary>
    public bool Takes(int side) => hands[side].Heart != null || hands[side].Torso != null;

    void Awake()
    {
        room.SetActive(false);
        hands = new[] { MakeHand(leftHand, XRNode.LeftHand, "LeftHand", "j"), MakeHand(rightHand, XRNode.RightHand, "RightHand", "h") };
        fire = new InputAction("Fire", InputActionType.Button, "<XRController>{RightHand}/{TriggerButton}");
        fire.AddBinding("<Keyboard>/t");
        fire.Enable();
        sound = gameObject.AddComponent<AudioSource>();
        punch = ProceduralSounds.Thud();
        splat = ProceduralSounds.Squelch();
        bang = ProceduralSounds.Bang();
        rip = ProceduralSounds.Rip();
        scream = ProceduralSounds.Shriek();
        Application.onBeforeRender += Carry;
    }

    static Hand MakeHand(Transform at, XRNode node, string name, string key)
    {
        var hand = new Hand { At = at, Node = node, Grip = new InputAction("Pull Apart " + name, InputActionType.Button, $"<XRController>{{{name}}}/{{GripButton}}") };
        hand.Grip.AddBinding("<Keyboard>/" + key);
        hand.Grip.Enable();
        return hand;
    }

    void OnDestroy()
    {
        Application.onBeforeRender -= Carry;
        foreach (Hand hand in hands) hand.Grip.Dispose();
        fire.Dispose();
    }

    // ---------- In and out ----------

    public void Open()
    {
        if (Running || game.IsOver) return;
        if (!Coop.Online)
        {
            CoopLevel.Current.Vote.Cancel();
            if (monster.IAmMonster) monster.Changed(-1);
        }
        Running = true;
        room.SetActive(true);
        Physics.SyncTransforms();
        normalAmbient = RenderSettings.ambientLight;
        RenderSettings.ambientLight = ambient;
        RenderSettings.fog = false;
        if (!game.IsDown) PutIn();
        game.Tell("SANDBOX\nPress X to spawn someone");
    }

    public void PutIn()
    {
        HorrorGame.MovePlayer(room.transform.position + new Vector3(0f, 0.05f, -4.6f) + HorrorGame.SeatAt(1.6f, 1.2f));
        FindAnyObjectByType<XROrigin>().MatchOriginUpCameraForward(Vector3.up, Vector3.forward);
    }

    /// <summary>Back to the map. Only for someone who plays alone: leaving a lobby loads the level again.</summary>
    public void Close()
    {
        if (!Running) return;
        Clear();
        Gun = 0;
        monster.BeInSandbox(-1);
        foreach (GameObject gun in guns) gun.SetActive(false);
        Running = false;
        RenderSettings.ambientLight = normalAmbient;
        RenderSettings.fog = true;
        if (!game.IsDown) game.GoToStart();
        room.SetActive(false);
    }

    // ---------- The menu ----------

    public void Spawn()
    {
        npcs.RemoveAll(n => n == null);
        if (npcs.Count >= MostNpcs)
        {
            Remove(npcs.FirstOrDefault(n => n.IsDead) ?? npcs[0]);
        }
        // In front of the player, with room round them
        Vector3 ahead = Vector3.ProjectOnPlane(eyes.forward, Vector3.up).normalized, aside = Vector3.Cross(Vector3.up, ahead);
        if (ahead == Vector3.zero) ahead = Vector3.forward;
        Vector3 best = Middle;
        float widest = -1f;
        foreach (float far in new[] { 1.6f, 2.5f, 3.4f })
            foreach (float off in new[] { 0f, 1f, -1f, 2f, -2f })
            {
                Vector3 spot = eyes.position + ahead * far + aside * off - Middle;
                spot = Middle + new Vector3(Mathf.Clamp(spot.x, 0.8f - HalfWidth, HalfWidth - 0.8f), 0f, Mathf.Clamp(spot.z, 0.8f - HalfDepth, HalfDepth - 0.8f));
                float space = Mathf.Min(0.9f, npcs.Select(n => Flat(n.Torso.position - spot)).Append(Flat(eyes.position - spot) - 0.4f).Min());
                if (space <= widest + 0.05f) continue;
                widest = space;
                best = spot;
            }
        Vector3 look = Vector3.ProjectOnPlane(eyes.position - best, Vector3.up);
        Add(best, look.sqrMagnitude < 0.01f ? Quaternion.identity : Quaternion.LookRotation(look));
    }

    static float Flat(Vector3 way) => new Vector2(way.x, way.z).magnitude;

    public SandboxNpc Add(Vector3 feet, Quaternion facing)
    {
        SandboxNpc npc = SandboxNpc.Stand(CoopLevel.Current.AddPlayer(next++), this, torsoKit, feet, facing);
        npcs.Add(npc);
        sound.PlayOneShot(punch, 0.4f);
        return npc;
    }

    void Remove(SandboxNpc npc)
    {
        npcs.Remove(npc);
        if (npc != null) Destroy(npc.gameObject);
    }

    /// <summary>Everyone, and everything that came off them.</summary>
    public void Clear()
    {
        foreach (SandboxNpc npc in npcs.ToArray()) Remove(npc);
        foreach (TornLimb limb in FindObjectsByType<TornLimb>(FindObjectsInactive.Exclude)) Destroy(limb.gameObject);
        foreach (Hand hand in hands) hand.Heart = hand.Torso = null;
    }

    public void Take(int gun)
    {
        if (monster.IAmMonster) monster.BeInSandbox(-1);
        Gun = gun;
        for (int i = 0; i < guns.Length; i++) guns[i].SetActive(i + 1 == Gun);
        nextShot = Time.time + 0.2f;
        Carry();
    }

    /// <summary>One of MonsterMode.Kinds, or -1 for a person.</summary>
    public void Become(int kind)
    {
        if (kind >= 0) Take(0);
        foreach (Hand hand in hands) hand.Heart = hand.Torso = null;
        monster.BeInSandbox(kind);
    }

    // ---------- Every frame ----------

    void Update()
    {
        if (!Running)
        {
            if (Coop.InSandbox && Coop.Online) Open();
            return;
        }
        if (Coop.Online && !Coop.InSandbox)
        {
            Close(); // they joined their friends
            return;
        }
        npcs.RemoveAll(n => n == null);
        if (game.IsDown || game.IsOver) return;
        for (int i = 0; i < 2; i++)
        {
            Fist(i);
            Pull(i);
        }
        if (GunOut && Time.time >= nextShot && (Gun == MachinePistol ? fire.IsPressed() : fire.WasPressedThisFrame())) Fire();
    }

    void LateUpdate()
    {
        if (!Running) return;
        kick = Mathf.MoveTowards(kick, 0f, Time.deltaTime * 6f);
        flash.enabled = Time.time < flashUntil;
        Carry();
        ShowOthers();
    }

    bool IsSaw(int i) => i == 1 && monster.IAmMonster && MonsterMode.Robot;
    bool IsFree(int i) => !Takes(i) && !monster.Holds(i) && !(i == 1 && GunOut) && !IsSaw(i) && monster.HasHand(i);

    /// <summary>A hand that moves fast enough, into someone, is a punch. Walking into them is not.</summary>
    void Fist(int i)
    {
        Hand hand = hands[i];
        Vector3 at = hand.At.parent.localPosition;
        Vector3 speed = (at - hand.Before) / Mathf.Max(Time.deltaTime, 0.001f);
        hand.Before = at;
        if (speed.magnitude < PunchSpeed || speed.magnitude > 30f || Time.time < hand.NextPunch || !IsFree(i)) return;
        Vector3 way = hand.At.parent.parent.TransformDirection(speed).normalized;
        foreach (SandboxNpc npc in npcs)
        {
            SandboxNpc.Part part = npc.At(hand.At.position, 0.09f);
            if (part == SandboxNpc.Part.Nothing) continue;
            // Out of the body again is not a second punch.
            bool body = part == SandboxNpc.Part.Chest || part == SandboxNpc.Part.Back || part == SandboxNpc.Part.Torso;
            if (body && Vector3.Dot(way, npc.Torso.position + npc.Torso.up * 0.25f - hand.At.position) < -0.05f) continue;
            Punch(i, npc, hand.At.position, way);
            return;
        }
    }

    public void Punch(int i, SandboxNpc npc, Vector3 at, Vector3 way)
    {
        hands[i].NextPunch = Time.time + PunchAgain;
        AudioSource.PlayClipAtPoint(punch, at);
        Shake(i, 0.9f, 0.12f);
        npc.Punch(at, way);
    }

    /// <summary>Grip and pull: the heart, or with both hands the whole body. MonsterMode does the limbs.</summary>
    void Pull(int i)
    {
        Hand hand = hands[i], other = hands[1 - i];
        Vector3 at = hand.At.position;
        if (!hand.Grip.IsPressed())
        {
            LetGo(hand);
            return;
        }
        if (hand.Grip.WasPressedThisFrame() && IsFree(i))
        {
            hand.Heart = npcs.Where(n => n.ChestOpen && n.HasHeart && Vector3.Distance(n.HeartPlace, at) < HeartReach && other.Heart != n).OrderBy(n => Vector3.Distance(n.HeartPlace, at)).FirstOrDefault();
            if (hand.Heart != null) hand.Start = at;
            // An arm or a head is easier to get hold of than the body behind it.
            else if (!monster.IsLimbNear(at))
            {
                hand.Torso = npcs.FirstOrDefault(n => !n.IsSplit && n.TouchesTorso(at, TorsoReach));
                if (hand.Torso != null)
                {
                    hand.Start = at;
                    if (hand.Torso.Player.Doll != null) hand.Torso.Player.Doll.Take(hand.At, 0);
                    if (other.Torso == hand.Torso) other.Start = hand.Start = new Vector3(Vector3.Distance(at, other.At.position), 0f, 0f);
                }
            }
            if (Takes(i)) Shake(i, 0.6f, 0.08f);
        }

        if (hand.Heart != null)
        {
            Vector3 place = hand.Heart.HeartPlace, way = at - hand.Start;
            float pulled = way.magnitude;
            hand.Heart.Heart.transform.position = place + Vector3.ClampMagnitude(way, HeartPull);
            Shake(i, Mathf.Clamp01(0.2f + pulled / HeartPull * 0.6f), 0.05f);
            if (pulled > HeartPull) TakeHeart(i, hand.Heart);
        }
        else if (hand.Torso != null && !hand.Torso.IsSplit)
        {
            bool both = other.Torso == hand.Torso;
            // A monster is strong enough to do it with one hand.
            float share = both ? (Vector3.Distance(at, other.At.position) - hand.Start.x) / SplitPull : monster.IAmMonster ? Vector3.Distance(at, hand.Start) / MonsterPull : 0f;
            if (share > 0.1f) Shake(i, Mathf.Clamp01(share * 0.8f), 0.05f);
            if (share >= 1f) Split(!both || at.y >= other.At.position.y ? i : 1 - i, hand.Torso);
        }
    }

    void LetGo(Hand hand)
    {
        if (hand.Heart != null && hand.Heart.HasHeart) hand.Heart.Heart.transform.position = hand.Heart.HeartPlace; // it slips back in
        if (hand.Torso != null)
        {
            Hand other = hand == hands[0] ? hands[1] : hands[0];
            if (other.Torso == hand.Torso) other.Start = other.At.position;
            if (hand.Torso.Player.Doll != null) hand.Torso.Player.Doll.Leave(hand.At);
        }
        hand.Heart = hand.Torso = null;
    }

    public void TakeHeart(int i, SandboxNpc npc)
    {
        GameObject heart = npc.TakeHeart();
        Gore.Strings(npc.Torso, heart.transform);
        HeldPiece.Hold(heart, hands[i].At, () => hands[i].Grip.IsPressed(), new Bounds(Vector3.zero, new Vector3(0.08f, 0.11f, 0.07f)), 0.5f);
        hands[i].Heart = null;
        AudioSource.PlayClipAtPoint(rip, heart.transform.position, 0.7f);
        Splat(heart.transform.position);
        Shake(i, 1f, 0.3f);
        game.Tell("YOU PULLED THE HEART OUT");
    }

    /// <summary>In half: this hand keeps the top.</summary>
    public void Split(int i, SandboxNpc npc)
    {
        foreach (Hand hand in hands) if (hand.Torso == npc) hand.Torso = null;
        GameObject top = npc.Split();
        HeldPiece.Hold(top, hands[i].At, () => hands[i].Grip.IsPressed(), SandboxNpc.TopShape, 20f);
        AudioSource.PlayClipAtPoint(rip, top.transform.position);
        Shake(0, 1f, 0.4f);
        Shake(1, 1f, 0.4f);
        game.Tell("RIPPED IN HALF");
    }

    public void Splat(Vector3 at) => AudioSource.PlayClipAtPoint(splat, at);

    public void Cry(Vector3 at)
    {
        if (Time.time < nextCry) return;
        nextCry = Time.time + 0.5f;
        AudioSource.PlayClipAtPoint(scream, at, 0.5f);
    }

    void Shake(int i, float strength, float seconds) => InputDevices.GetDeviceAtXRNode(hands[i].Node).SendHapticImpulse(0, strength, seconds);

    // ---------- Guns ----------

    [BeforeRenderOrder(150)] // after the controllers have moved
    void Carry()
    {
        if (GunOut) Place(guns[Gun - 1].transform, Gun, rightHand.position, rightHand.rotation * Quaternion.Euler(-14f * kick, 0f, 0f));
    }

    void Place(Transform gun, int which, Vector3 at, Quaternion turn) => gun.SetPositionAndRotation(at - turn * Vector3.Scale(handles[which - 1], gun.localScale), turn);

    /// <summary>The guns of the others in the lobby.</summary>
    void ShowOthers()
    {
        foreach (RemotePlayer other in Coop.Others)
        {
            int which = other.IsMonster || other.Pose == null || other.GunHand != 2 ? 0 : Mathf.Clamp(other.Pose.Kind, 0, guns.Length);
            others.TryGetValue(other.Id, out var now);
            if (now.which != which)
            {
                if (now.gun != null) Destroy(now.gun);
                now = (which == 0 ? null : Instantiate(guns[which - 1], room.transform), which);
                if (now.gun != null) now.gun.SetActive(true);
                others[other.Id] = now;
            }
            if (now.gun != null) Place(now.gun.transform, which, other.HandAt(1).position, other.HandAt(1).rotation);
        }
        foreach (ulong gone in others.Keys.Where(id => !Coop.Others.Any(p => p.Id == id)).ToArray())
        {
            if (others[gone].gun != null) Destroy(others[gone].gun);
            others.Remove(gone);
        }
    }

    public void Fire()
    {
        if (!GunOut) return;
        Transform gun = guns[Gun - 1].transform;
        Vector3 muzzle = gun.TransformPoint(muzzles[Gun - 1]);
        nextShot = Time.time + (Gun == Shotgun ? 0.75f : Gun == Revolver ? 0.3f : 0.09f);
        flash.transform.position = muzzle + gun.forward * 0.08f;
        flashUntil = Time.time + 0.045f;
        kick = Mathf.Min(1.4f, kick + (Gun == MachinePistol ? 0.25f : 1f));
        sound.pitch = Gun == Shotgun ? 0.78f : Gun == Revolver ? 1f : 1.35f;
        sound.PlayOneShot(bang, Gun == MachinePistol ? 0.45f : 0.9f);
        Shake(1, Gun == MachinePistol ? 0.5f : 1f, Gun == Shotgun ? 0.2f : 0.08f);
        if (Gun != Shotgun)
        {
            Bullet(muzzle, gun.forward, out _, Gun == Revolver ? 2 : 1);
            return;
        }
        // Many pellets: where most of them land something gives way.
        var landed = new Dictionary<(SandboxNpc who, SandboxNpc.Part part), int>();
        for (int i = 0; i < 9; i++)
        {
            Vector2 off = i == 0 ? Vector2.zero : Random.insideUnitCircle * 3.2f;
            SandboxNpc hit = Bullet(muzzle, gun.rotation * Quaternion.Euler(off.x, off.y, 0f) * Vector3.forward, out SandboxNpc.Part part, 1);
            if (hit == null) continue;
            landed.TryGetValue((hit, part), out int already);
            landed[(hit, part)] = already + 1;
        }
        foreach (var (where, pellets) in landed)
        {
            if (pellets < 3) continue;
            if (where.part == SandboxNpc.Part.Chest) where.who.OpenChest(gun.forward);
            else if (where.part == SandboxNpc.Part.Back) where.who.OpenBack(gun.forward);
            else if (where.part == SandboxNpc.Part.LeftArm) monster.BlowOff(where.who, RemotePlayer.LeftBit, gun.forward);
            else if (where.part == SandboxNpc.Part.RightArm) monster.BlowOff(where.who, RemotePlayer.RightBit, gun.forward);
            else if (where.part >= SandboxNpc.Part.LeftLeg && where.who.Player.CanLoseLeg) monster.BlowOff(where.who, where.part == SandboxNpc.Part.LeftLeg ? RemotePlayer.LeftLegBit : RemotePlayer.RightLegBit, gun.forward);
        }
    }

    /// <summary>Walks along the line until it is in someone. The walls are further away than any of them.</summary>
    SandboxNpc Bullet(Vector3 from, Vector3 way, out SandboxNpc.Part part, int harm)
    {
        part = SandboxNpc.Part.Nothing;
        var near = npcs.Where(n => DistanceToLine(n.Torso.position, from, way) < 1.4f).ToArray();
        if (near.Length == 0) return null;
        for (float far = 0f; far < 18f; far += 0.025f)
        {
            Vector3 at = from + way * far;
            foreach (SandboxNpc npc in near)
            {
                if ((at - npc.Torso.position).sqrMagnitude > 2f || (part = npc.At(at, 0.01f)) == SandboxNpc.Part.Nothing) continue;
                npc.Shot(at, way, harm);
                return npc;
            }
        }
        return null;
    }

    static float DistanceToLine(Vector3 point, Vector3 from, Vector3 way) => Vector3.Distance(point, from + way * Mathf.Max(0f, Vector3.Dot(point - from, way)));
}
