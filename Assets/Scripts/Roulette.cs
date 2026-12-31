using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

/// <summary>
/// Russian roulette around a green table. Everyone sits in a chair and stays there until they leave the lobby.
/// The game picks who starts, and the revolver slides over to them. They pick it up and point it at someone, or at themselves.
/// After every shot, blank or not, it goes to the next player around the table. The drum is
/// spun before every shot, so each one is live one time in six. Whoever gets the live shot loses their head and drops like a rag doll. They look on
/// from behind their chair until the next round, and the last one left wins.
/// The host decides everything and sends the whole table to everyone each time something changes.
/// </summary>
[DefaultExecutionOrder(-40)] // after PlayerWalls, before the bodies are posed
public class Roulette : MonoBehaviour
{
    public const int Chairs = 10;
    const int Chambers = 6;
    const float StartSeconds = 6f, ChooseSeconds = 30f, AimSeconds = 0.45f, ResultSeconds = 3f, WonSeconds = 8f;
    const float PointAngle = 14f, SelfAngle = 42f, GrabDistance = 0.3f, GrabFrom = 1.5f;
    /// <summary>From the middle of the table to the eyes of who sits there, and how high those are.</summary>
    public const float SeatRadius = 1.42f, SeatedEyes = 1.24f;
    static readonly Vector3 Handle = new Vector3(0f, -0.05f, -0.085f); // where a hand holds the revolver
    static readonly int[] Around = { 0, 5, 2, 7, 4, 9, 1, 6, 3, 8 }; // the first two sit opposite each other
    const int WinXp = 60, OutXp = 10;

    enum Phase : byte { Waiting, Choosing, Aiming, Result, Won }

    class Seat
    {
        public long Who = -1;
        public bool In;
        public bool Shot; // lies there without a head until the next round
    }

    [SerializeField] HorrorGame game;
    [SerializeField] GameObject room;
    [SerializeField] Transform eyes;
    [SerializeField] Transform revolver, muzzle, drum, marker;
    [SerializeField] Light flash;
    [SerializeField] TextMesh board;
    [Tooltip("What the look of a revolver colours.")]
    [SerializeField] Renderer[] steel;
    [SerializeField] Mesh puff;
    [SerializeField] Material smoke;
    [SerializeField] Color ambient = new Color(0.36f, 0.33f, 0.3f);

    readonly Seat[] seats = Enumerable.Range(0, Chairs).Select(_ => new Seat()).ToArray();
    Phase phase;
    long turn = -1, target = -1;
    bool live;
    int lastSeat = -1; // the host's, counted around the table
    float ends, flashUntil, drumTurn;
    long pointed = -1;
    int mySeat = -1;
    bool iAmShot;
    MaterialPropertyBlock tint;
    readonly InputAction[] grips = new InputAction[2], fires = new InputAction[2]; // left and right
    int hand = -1; // the one that holds the revolver
    Vector3 seatedRig;
    Unity.XR.CoreUtils.XROrigin rig;
    CharacterController walker;
    LocomotionProvider[] ways;
    AudioSource sound;
    AudioClip click, bang, chime, splat;

    public bool Running { get; private set; }
    static long Me => (long)Coop.LocalId;
    float Left => Mathf.Max(0f, ends - Time.time);
    IEnumerable<long> Alive => seats.Where(s => s.Who >= 0 && s.In).Select(s => s.Who);
    bool MyTurn => phase == Phase.Choosing && turn == Me;
    bool CanHold => turn == Me && (phase == Phase.Choosing || phase == Phase.Aiming || phase == Phase.Result);
    /// <summary>For the others: 0 is not holding the revolver, 1 is in the left hand, 2 in the right.</summary>
    public byte GunHand => (byte)(hand + 1);
    /// <summary>Got the live shot this round.</summary>
    public bool IsHeadless(long who) => Running && seats.Any(s => s.Who == who && s.Shot);
    /// <summary>Where the chairs are around.</summary>
    public Vector3 Middle => room.transform.position;

    void Awake()
    {
        room.SetActive(false);
        sound = gameObject.AddComponent<AudioSource>();
        click = ProceduralSounds.Clunk();
        bang = ProceduralSounds.Bang();
        chime = ProceduralSounds.Chime();
        splat = ProceduralSounds.Squelch();
        for (int side = 0; side < 2; side++)
        {
            string which = side == 0 ? "{LeftHand}" : "{RightHand}";
            grips[side] = new InputAction("Take Revolver", InputActionType.Button, $"<XRController>{which}/{{GripButton}}");
            fires[side] = new InputAction("Fire Revolver", InputActionType.Button, $"<XRController>{which}/{{TriggerButton}}");
        }
        grips[1].AddBinding("<Keyboard>/h");
        fires[1].AddBinding("<Keyboard>/t");
        foreach (InputAction action in grips.Concat(fires)) action.Enable();
        Application.onBeforeRender += Carry;
    }

    void OnDestroy()
    {
        Application.onBeforeRender -= Carry;
        foreach (InputAction action in grips.Concat(fires)) action.Dispose();
    }

    void Open()
    {
        if (Running) return;
        Running = true;
        room.SetActive(true);
        Physics.SyncTransforms();
        RenderSettings.ambientLight = ambient;
        RenderSettings.fog = false;
    }

    // ---------- The host runs the table ----------

    public void HostTick()
    {
        bool changed = !Running;
        Open();
        changed |= SeatPlayers();
        int here = seats.Count(s => s.Who >= 0);
        if (here < 2 && phase != Phase.Waiting)
        {
            foreach (Seat seat in seats) seat.Shot = false;
            Go(Phase.Waiting, StartSeconds);
            changed = true;
        }
        else if (phase == Phase.Waiting)
        {
            // Everyone who is connected has to have loaded the room first.
            if (here < 2 || Coop.Others.Count() + 1 < here) ends = Time.time + StartSeconds;
            else if (Left <= 0f) { NewRound(); changed = true; }
        }
        else if ((phase == Phase.Choosing || phase == Phase.Aiming) && (!Alive.Contains(turn) || phase == Phase.Aiming && !Alive.Contains(target)))
        {
            NextTurn(); // someone left in the middle of it
            changed = true;
        }
        else if (Left <= 0f)
        {
            Next();
            changed = true;
        }
        if (changed) Tell();
    }

    bool SeatPlayers()
    {
        bool changed = false;
        foreach (Seat seat in seats)
            if (seat.Who >= 0 && !Coop.IsConnected(seat.Who))
            {
                seat.Who = -1;
                seat.In = seat.Shot = false;
                changed = true;
            }
        foreach (long who in Coop.PlayerIds)
        {
            if (seats.Any(s => s.Who == who)) continue;
            Seat free = seats.FirstOrDefault(s => s.Who < 0);
            if (free == null) break;
            free.Who = who;
            free.In = free.Shot = false; // plays from the next round on
            changed = true;
        }
        return changed;
    }

    void Go(Phase to, float seconds)
    {
        phase = to;
        ends = Time.time + seconds;
    }

    void NewRound()
    {
        foreach (Seat seat in seats)
        {
            seat.In = seat.Who >= 0;
            seat.Shot = false;
        }
        lastSeat = -1;
        NextTurn();
    }

    void NextTurn()
    {
        long[] all = Alive.ToArray();
        target = -1;
        if (all.Length < 2)
        {
            turn = all.Length == 1 ? all[0] : -1;
            Go(Phase.Won, WonSeconds);
            return;
        }
        turn = NextTo(all);
        Go(Phase.Choosing, ChooseSeconds);
    }

    /// <summary>The next one around the table who is still in, also when the last one just left or lost their head. By chance at the start of a round.</summary>
    long NextTo(long[] all)
    {
        if (lastSeat < 0) lastSeat = Around[Random.Range(0, Chairs)];
        for (int step = 1; step <= Chairs; step++)
        {
            int place = (lastSeat + step) % Chairs, seat = System.Array.IndexOf(Around, place);
            if (!seats[seat].In || !all.Contains(seats[seat].Who)) continue;
            lastSeat = place;
            return seats[seat].Who;
        }
        return all[0];
    }

    void Next()
    {
        switch (phase)
        {
            case Phase.Choosing:
                NextTurn(); // took too long
                break;
            case Phase.Aiming:
                live = Random.Range(0, Chambers) == 0;
                if (live)
                {
                    Seat hit = seats.First(s => s.Who == target);
                    hit.In = false;
                    hit.Shot = true;
                }
                Go(Phase.Result, ResultSeconds);
                break;
            case Phase.Result:
                NextTurn();
                break;
            case Phase.Won:
                Go(Phase.Waiting, 2f);
                break;
        }
    }

    /// <summary>Someone made their choice. Only counts when it is their turn.</summary>
    public void Choose(long who, long at)
    {
        if (!Running || phase != Phase.Choosing || who != turn || !Alive.Contains(at)) return;
        target = at;
        Go(Phase.Aiming, AimSeconds);
        Tell();
    }

    void Tell()
    {
        Coop.TellRoulette();
        Changed();
    }

    // ---------- What goes to everyone ----------

    public void Write(BinaryWriter w)
    {
        w.Write((byte)phase);
        w.Write(turn);
        w.Write(target);
        w.Write((byte)(live ? 1 : 0));
        w.Write(Left);
        foreach (Seat seat in seats)
        {
            w.Write(seat.Who);
            w.Write((byte)((seat.In ? 1 : 0) | (seat.Shot ? 2 : 0)));
        }
    }

    public void Read(BinaryReader r)
    {
        phase = (Phase)Mathf.Min(r.ReadByte(), (byte)Phase.Won);
        turn = r.ReadInt64();
        target = r.ReadInt64();
        live = r.ReadByte() != 0;
        ends = Time.time + Mathf.Clamp(r.ReadSingle(), 0f, 60f);
        foreach (Seat seat in seats)
        {
            seat.Who = r.ReadInt64();
            byte state = r.ReadByte();
            seat.In = (state & 1) != 0;
            seat.Shot = (state & 2) != 0;
        }
        Open();
        Changed();
    }

    // ---------- What everyone sees ----------

    Phase shownPhase = Phase.Won;
    long shownTurn = -2, shownTarget = -2;

    void Changed()
    {
        bool isNew = phase != shownPhase || turn != shownTurn || target != shownTarget;
        shownPhase = phase;
        shownTurn = turn;
        shownTarget = target;
        if (isNew) Show();

        int seat = System.Array.FindIndex(seats, s => s.Who == Me);
        bool shot = seat >= 0 && seats[seat].Shot;
        if (seat == mySeat && shot == iAmShot) return;
        if (shot && !iAmShot) CoopLevel.Current.Fall(true, false);
        else if (!shot && iAmShot) CoopLevel.Current.GetUp(); // a new round, back at the table
        iAmShot = shot;
        mySeat = seat;
        PutIn();
    }

    void Show()
    {
        if (phase == Phase.Choosing && turn == Me)
        {
            sound.PlayOneShot(chime, 0.6f);
            Shake(0.5f, 0.15f);
        }
        if (phase == Phase.Result)
        {
            Shake(live ? 1f : 0.3f, live ? 0.25f : 0.06f);
            AudioSource.PlayClipAtPoint(live ? bang : click, revolver.position);
            if (live)
            {
                flashUntil = Time.time + 0.09f;
                Puff(muzzle.position, 14, 0.25f);
                if (Find(target, out Vector3 head)) BlowOff(head);
            }
        }
        if (phase != Phase.Won) return;
        sound.PlayOneShot(chime);
        if (turn == Me) game.Tell($"YOU WIN\n{PlayerProgress.Award(WinXp)}");
    }

    /// <summary>The head bursts. Whoever it belonged to is in the dark for a moment.</summary>
    void BlowOff(Vector3 head)
    {
        Vector3 from = turn == target ? Vector3.ProjectOnPlane(Middle - head, Vector3.up) : muzzle.forward;
        Gore.Burst(target == Me ? head + Vector3.down * 0.05f + eyes.forward * 0.18f : head, turn == target ? Vector3.up - from.normalized * 0.3f : from.normalized + Vector3.up * 0.5f);
        AudioSource.PlayClipAtPoint(splat, head);
        if (target != Me) return;
        game.GoDark(0f, 0.3f); // while the view goes to behind the chair
        game.Tell($"YOUR HEAD GOT BLOWN OFF\nYou are back when the next round starts\n{PlayerProgress.Award(OutXp)}");
    }

    /// <summary>Into the chair, facing the table.</summary>
    public void PutIn()
    {
        if (mySeat < 0) return;
        if (rig == null)
        {
            rig = FindAnyObjectByType<Unity.XR.CoreUtils.XROrigin>();
            walker = rig.GetComponentInChildren<CharacterController>();
            ways = FindObjectsByType<LocomotionProvider>(FindObjectsInactive.Include);
        }
        HoldStill();
        Vector3 way = SeatWay(mySeat);
        rig.MatchOriginUpCameraForward(Vector3.up, -way);
        rig.MoveCameraToWorldLocation(SeatPlace(mySeat));
        seatedRig = rig.transform.position;
    }

    void HoldStill()
    {
        foreach (LocomotionProvider provider in ways) if (provider != null && provider.enabled) provider.enabled = false;
        if (walker != null && walker.enabled) walker.enabled = false;
    }

    /// <summary>Nobody gets out of their chair. They can lean and look around, but if they walk away in their real room, they are put back.</summary>
    void StaySeated()
    {
        if (mySeat < 0 || rig == null) return;
        HoldStill();
        rig.transform.position = seatedRig;
        Vector3 away = eyes.position - SeatPlace(mySeat);
        float height = Mathf.Abs(away.y);
        away.y = 0f;
        if (away.magnitude > 0.5f || height > 0.4f) PutIn();
    }

    static Vector3 SeatWay(int seat) => Quaternion.Euler(0f, Around[seat] * 360f / Chairs + 180f, 0f) * Vector3.forward;
    /// <summary>Where the eyes are. Someone without a head looks on from behind their chair.</summary>
    Vector3 SeatPlace(int seat) => Middle + SeatWay(seat) * (seats[seat].Shot ? SeatRadius + 1.05f : SeatRadius) + Vector3.up * (seats[seat].Shot ? SeatedEyes + 0.4f : SeatedEyes);

    static void Shake(float strength, float seconds)
    {
        foreach (XRNode node in new[] { XRNode.LeftHand, XRNode.RightHand })
            InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0, strength, seconds);
    }

    bool Find(long who, out Vector3 head)
    {
        head = eyes.position;
        if (who == Me) return true;
        RemotePlayer other = Coop.Others.FirstOrDefault(p => (long)p.Id == who);
        if (other != null) head = other.Head.position;
        return other != null;
    }

    static string Name(long who) => who == Me ? "You" : Coop.NameOf((ulong)who);

    void Update()
    {
        if (!Running) return;
        TakeOrDrop();
        pointed = MyTurn && hand >= 0 ? Pointed() : -1;
        // The left trigger also presses the lines of the menu.
        if (pointed >= 0 && fires[hand].WasPressedThisFrame() && !(hand == 0 && PlayerMenu.IsOpen)) Coop.RouletteShot(pointed);
        Paint();
        board.text = Words() + (mySeat >= 0 && !seats[mySeat].In && phase != Phase.Waiting && phase != Phase.Won ? "\n<size=36>You play in the next round</size>" : "") + "\n<size=30>To get up, press X and choose Leave lobby</size>";
        board.transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(board.transform.position - eyes.position, Vector3.up));

        long marked = MyTurn ? pointed : phase == Phase.Aiming ? target : -1;
        bool mark = marked >= 0 && marked != Me && Find(marked, out _);
        marker.gameObject.SetActive(mark);
        if (mark)
        {
            Find(marked, out Vector3 head);
            marker.position = head + Vector3.up * (0.62f + 0.04f * Mathf.Sin(Time.time * 6f));
            marker.rotation = Quaternion.Euler(0f, Time.time * 140f, 0f);
        }
        flash.enabled = Time.time < flashUntil;
    }

    static Transform Hand(int side) => side == 0 ? CoopLevel.Current.LeftHand : CoopLevel.Current.RightHand;

    /// <summary>Squeeze the grip near the revolver, or while pointing at it, to pick it up. Let go to put it down.</summary>
    void TakeOrDrop()
    {
        if (hand >= 0 && (!CanHold || !grips[hand].IsPressed())) hand = -1;
        if (hand >= 0 || !CanHold) return;
        for (int side = 0; side < 2; side++)
        {
            if (!grips[side].WasPressedThisFrame()) continue;
            Vector3 to = revolver.position - Hand(side).position;
            if (to.magnitude > GrabDistance && (to.magnitude > GrabFrom || Vector3.Angle(Hand(side).forward, to) > 25f)) continue;
            hand = side;
            Shake(0.5f, 0.08f);
            AudioSource.PlayClipAtPoint(click, revolver.position, 0.4f);
            return;
        }
    }

    /// <summary>Who the barrel points at. Turned towards their own head or chest, that is this player.</summary>
    long Pointed()
    {
        Vector3 from = Hand(hand).position, barrel = Hand(hand).forward;
        float self = Mathf.Min(Vector3.Angle(barrel, eyes.position - from), Vector3.Angle(barrel, eyes.position + Vector3.down * 0.4f - from));
        if (self < SelfAngle) return Me;
        long best = -1;
        float smallest = PointAngle;
        foreach (long who in Alive)
        {
            if (who == Me || !Find(who, out Vector3 head)) continue;
            float angle = Mathf.Min(Vector3.Angle(barrel, head - from), Vector3.Angle(barrel, head + Vector3.down * 0.4f - from));
            if (angle >= smallest) continue;
            smallest = angle;
            best = who;
        }
        return best;
    }

    void LateUpdate()
    {
        if (!Running) return;
        StaySeated();
        Carry();
        if (Holder() == null) Rest();
        if (phase == Phase.Aiming) drumTurn += Time.deltaTime * 420f / AimSeconds; // spun before every shot
        drum.localRotation = Quaternion.Euler(0f, 0f, drumTurn);
    }

    /// <summary>The hand of whoever has picked it up.</summary>
    Transform Holder()
    {
        if (hand >= 0) return Hand(hand);
        if (turn < 0 || turn == Me) return null;
        RemotePlayer other = Coop.Others.FirstOrDefault(p => (long)p.Id == turn);
        return other == null || other.GunHand == 0 ? null : other.HandAt(other.GunHand - 1);
    }

    [BeforeRenderOrder(150)] // after the controllers have moved
    void Carry()
    {
        if (!Running) return;
        Transform holder = Holder();
        if (holder == null) return;
        revolver.rotation = holder.rotation;
        revolver.position = holder.position - holder.rotation * Vector3.Scale(Handle, revolver.localScale);
    }

    /// <summary>It lies on its side on the table, in front of whoever's turn it is.</summary>
    void Rest()
    {
        int seat = phase == Phase.Waiting || phase == Phase.Won ? -1 : System.Array.FindIndex(seats, s => s.Who == turn && turn >= 0);
        Vector3 way = seat < 0 ? Vector3.back : SeatWay(seat);
        Vector3 at = Middle + Vector3.up * 0.818f + way * (seat < 0 ? 0f : 0.76f);
        Quaternion lying = Quaternion.LookRotation(Vector3.Cross(Vector3.up, way)) * Quaternion.Euler(0f, 0f, 90f);
        float share = 1f - Mathf.Exp(-6f * Time.deltaTime);
        revolver.SetPositionAndRotation(Vector3.Lerp(revolver.position, at, share), Quaternion.Slerp(revolver.rotation, lying, share));
    }

    /// <summary>The revolver has the look of whoever's turn it is.</summary>
    void Paint()
    {
        RemotePlayer other = turn == Me ? null : Coop.Others.FirstOrDefault(p => (long)p.Id == turn);
        int look = turn == Me ? PlayerProgress.Gun.Chosen : other != null ? other.Gun : 0;
        tint ??= new MaterialPropertyBlock();
        PlayerProgress.Tint(steel, tint, "GunSteel", PlayerProgress.Gun.At(look).Now);
    }

    string Words()
    {
        int seconds = Mathf.CeilToInt(Left);
        const string small = "\n<size=40>The drum is spun every time: 1 in 6 is live</size>";
        switch (phase)
        {
            case Phase.Waiting:
                return seats.Count(s => s.Who >= 0) < 2 ? "WAITING FOR PLAYERS\n<size=40>It starts when someone joins</size>" : $"RUSSIAN ROULETTE\n<size=40>Starting in {seconds}</size>";
            case Phase.Choosing:
                if (!MyTurn) return $"{Name(turn).ToUpper()} HAS THE GUN  {seconds}{small}";
                string aim = hand < 0 ? "Squeeze grip to pick up the gun"
                    : pointed == Me ? "POINTED AT YOU: pull the trigger to risk it"
                    : pointed >= 0 ? $"POINTED AT {Name(pointed).ToUpper()}: pull the trigger"
                    : "Point it at a player, or at yourself";
                return $"YOUR TURN  {seconds}\n<size=40>{aim}</size>{small}";
            case Phase.Aiming:
                return "...";
            case Phase.Result:
                if (live) return $"BANG\n<size=40>{Name(target)} {(target == Me ? "are" : "is")} out</size>";
                return $"CLICK\n<size=40>A blank. {Name(target)} {(target == Me ? "are" : "is")} safe, and the next one goes</size>";
            default:
                return turn < 0 ? "NOBODY WINS" : $"{Name(turn).ToUpper()} {(turn == Me ? "WIN" : "WINS")}\n<size=40>A new round starts soon</size>";
        }
    }

    void Puff(Vector3 at, int amount, float size)
    {
        var holder = new GameObject("Smoke");
        holder.transform.position = at;
        var cloud = holder.AddComponent<ParticleSystem>();
        cloud.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = cloud.main;
        main.loop = false;
        main.duration = 0.3f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, size);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.06f, size * 0.22f);
        main.gravityModifier = -0.05f;
        main.maxParticles = amount;
        main.stopAction = ParticleSystemStopAction.Destroy;
        ParticleSystem.EmissionModule emission = cloud.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)amount) });
        ParticleSystem.ShapeModule shape = cloud.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = size * 0.35f;
        ParticleSystem.SizeOverLifetimeModule shrink = cloud.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0f)));
        var look = holder.GetComponent<ParticleSystemRenderer>();
        look.renderMode = ParticleSystemRenderMode.Mesh;
        look.mesh = puff;
        look.sharedMaterial = smoke;
        look.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        cloud.Play();
    }
}
