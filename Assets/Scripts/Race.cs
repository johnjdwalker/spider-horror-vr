using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Gravity;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Jump;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// Racing in karts at night. Five laps, and whoever makes it in under ten minutes gets to pick one of three things to wear.
/// Alone it can be against bots. In a lobby the host starts the races, and everyone's own game drives their own kart.
/// The track is only in the hospital's level, so a game on another map goes there first.
/// </summary>
[DefaultExecutionOrder(-30)] // the karts move before anyone who sits in them is posed
public class Race : MonoBehaviour
{
    public const int Laps = 5, MostBots = 5, MostKarts = 10;
    public const float MaxSeconds = 600f;
    const float GridSeconds = 6f, JoinSeconds = 14f, ResultSeconds = 30f;
    const float TopSpeed = 15f, Push = 6.5f, Brakes = 13f, Backwards = -3f, Grip = 11f, WallAt = RaceTrack.Half - 0.75f;
    const ulong FirstBot = 1000;
    const int FinishXp = 80, WinXp = 60;
    const string BotsSaved = "race.bots";
    /// <summary>Where the eyes of a driver are, in the kart.</summary>
    static readonly Vector3 Seat = new Vector3(0f, 0.97f, -0.14f);

    enum Phase : byte { Waiting, Grid, Racing, Results }

    class Racer
    {
        public long Who;
        public byte Slot;
        public float Finish = -1f; // seconds, or -1
    }

    class Kart
    {
        public long Who;
        public int Slot, Hint = -1;
        public Transform Root;
        public KartParts Parts;
        public AudioSource Engine;
        public Vector2 At;
        public float Yaw, Speed, Wheel, S, Total, Skill, Lane, NextPose;
        public RemotePlayer Bot;
        // Someone else's: what their game said last
        public Vector2 ToldAt;
        public float ToldYaw, ToldWhen;
    }

    [SerializeField] HorrorGame game;
    [Tooltip("Only in the hospital. Switched off until there is a race.")]
    [SerializeField] GameObject room;
    [SerializeField] Transform eyes, leftHand, rightHand;
    [SerializeField] Flashlight flashlight;
    [SerializeField] PlayerBody body;
    [SerializeField] KartParts kartModel;
    [SerializeField] Transform podium;
    [SerializeField] Prizes prizes;
    [SerializeField] TextMesh[] boards = new TextMesh[0];
    [SerializeField] Color ambient = new Color(0.60f, 0.64f, 0.78f), sky = new Color(0.012f, 0.017f, 0.035f);

    readonly List<Racer> racers = new List<Racer>();
    readonly Dictionary<long, Kart> karts = new Dictionary<long, Kart>();
    Phase phase;
    byte number;
    float ends;
    bool alone;
    Kart mine;
    XROrigin rig;
    CharacterController walker;
    PlayerWalls walls;
    LocomotionProvider[] ways, wereOn;
    Vector3 rigAt;
    Quaternion rigTurn;
    InputAction gas, brake, stick;
    readonly InputAction[] grips = new InputAction[2];
    readonly bool[] holds = new bool[2];
    readonly float[] handAngles = new float[2];
    int laps, shownCount = -1;
    float nextBoard, nextBump;
    bool prizeWaits, leaving;
    float outSince;
    AudioSource sound;
    AudioClip chime, thud, beep, engine;

    /// <summary>Alone: the hospital opens with a race.</summary>
    public static bool OpenNext;

    public static int Bots
    {
        get => Mathf.Clamp(PlayerPrefs.GetInt(BotsSaved, 3), 0, MostBots);
        set { PlayerPrefs.SetInt(BotsSaved, value); PlayerPrefs.Save(); }
    }

    public bool Running { get; private set; }
    /// <summary>This player sits in a kart.</summary>
    public bool Riding => mine != null;
    public Transform MyKart => mine?.Root;
    static long Me => (long)MonsterMode.MyId;
    static bool Boss => !Coop.Online || Coop.IsHost;
    float Left => Mathf.Max(0f, ends - Time.time);
    float Clock => phase == Phase.Racing ? MaxSeconds - Left : 0f;
    Racer Find(long who) => racers.Find(r => r.Who == who);
    public string State => $"{phase} left {Left:0} lap {laps} total {mine?.Total:0} speed {mine?.Speed:0.0} racers {string.Join(",", racers.Select(r => $"{r.Who}@{r.Slot}:{r.Finish:0}"))}";

    void Awake()
    {
        if (room != null) room.SetActive(false);
        gas = Pull("Gas", "RightHand", "<Keyboard>/upArrow");
        brake = Pull("Brake", "LeftHand", "<Keyboard>/downArrow");
        stick = new InputAction("Steer", InputActionType.Value, "<XRController>{LeftHand}/{Primary2DAxis}");
        stick.AddBinding("<XRController>{RightHand}/{Primary2DAxis}");
        stick.AddCompositeBinding("2DVector").With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");
        for (int i = 0; i < 2; i++) grips[i] = new InputAction("Hold Wheel", InputActionType.Button, $"<XRController>{{{(i == 0 ? "LeftHand" : "RightHand")}}}/{{GripButton}}");
        foreach (InputAction action in new[] { gas, brake, stick, grips[0], grips[1] }) action.Enable();
        sound = gameObject.AddComponent<AudioSource>();
        chime = ProceduralSounds.Chime();
        thud = ProceduralSounds.Thud();
        beep = ProceduralSounds.Beep();
        Application.onBeforeRender += SitStill;
    }

    static InputAction Pull(string name, string hand, string key)
    {
        var action = new InputAction(name, InputActionType.Value, $"<XRController>{{{hand}}}/{{Trigger}}", expectedControlType: "Axis");
        action.AddBinding(key);
        return action;
    }

    void OnDestroy()
    {
        Application.onBeforeRender -= SitStill;
        foreach (InputAction action in new[] { gas, brake, stick, grips[0], grips[1] }) action.Dispose();
    }

    // ---------- Starting ----------

    /// <summary>From the menu. The level loads afresh, so nothing that was going on there is in the way.</summary>
    public static void PlayAlone()
    {
        OpenNext = true;
        GameMap.Load(0);
    }

    public void Again()
    {
        if (alone && phase == Phase.Results) StartGrid();
    }

    void Open()
    {
        if (Running) return;
        Running = true;
        if (CoopLevel.Current.Monster.IAmMonster) CoopLevel.Current.Monster.Changed(-1);
        alone = !Coop.Online;
        room.SetActive(true);
        Physics.SyncTransforms();
        RenderSettings.ambientLight = ambient;
        RenderSettings.fogColor = sky;
        RenderSettings.fogDensity = 0.0055f;
        RenderSettings.fog = true;
        Camera view = Camera.main;
        view.backgroundColor = sky;
        view.farClipPlane = Mathf.Max(view.farClipPlane, 330f);
        rig = FindAnyObjectByType<XROrigin>();
        walker = rig.GetComponentInChildren<CharacterController>();
        walls = rig.GetComponentInChildren<PlayerWalls>();
        ways = FindObjectsByType<LocomotionProvider>(FindObjectsInactive.Include).ToArray();
        wereOn = ways.Where(w => w.enabled || w is ContinuousMoveProvider || w is JumpProvider || w is GravityProvider).ToArray(); // gorilla movement keeps the last three off
        engine = ProceduralSounds.Engine();
    }

    /// <summary>The host of a racing lobby, every frame.</summary>
    public void HostTick()
    {
        if (room == null || Running && alone)
        {
            Coop.ChangeMap(0); // the track is in the hospital's level
            return;
        }
        Open();
        Tick();
    }

    /// <summary>Whoever decides: the host, or the player who is alone.</summary>
    void Tick()
    {
        bool changed = Sync();
        if (alone)
        {
            if (phase == Phase.Waiting) { StartGrid(); return; }
        }
        else if (racers.Count < 2 && phase != Phase.Waiting && !(phase == Phase.Racing && racers.Count == 1 && racers[0].Finish < 0f && number > 0 && raceHadFriends))
        {
            Go(Phase.Waiting, JoinSeconds);
            changed = true;
        }
        if (phase == Phase.Waiting)
        {
            if (racers.Count < 2 || Coop.Others.Count() + 1 < racers.Count) ends = Time.time + JoinSeconds;
            else if (!waitingTold) { waitingTold = true; changed = true; }
            if (racers.Count < 2) waitingTold = false;
            if (Left <= 0f) { StartGrid(); return; }
        }
        else if (phase == Phase.Grid && Left <= 0f)
        {
            Go(Phase.Racing, MaxSeconds);
            changed = true;
        }
        else if (phase == Phase.Racing && (Left <= 0f || racers.All(r => r.Finish >= 0f) || alone && Find(Me) is Racer me && me.Finish >= 0f))
        {
            Go(Phase.Results, ResultSeconds);
            changed = true;
        }
        else if (phase == Phase.Results && !alone && Left <= 0f)
        {
            Go(Phase.Waiting, JoinSeconds);
            waitingTold = false;
            changed = true;
        }
        if (changed) Tell();
    }

    bool waitingTold, raceHadFriends;

    /// <summary>Everyone who is here has a place on the grid.</summary>
    bool Sync()
    {
        List<long> here = alone ? new List<long> { Me } : Coop.PlayerIds.ToList();
        if (alone) for (int i = 0; i < Bots; i++) here.Add((long)FirstBot + i);
        int before = racers.Count;
        bool changed = racers.RemoveAll(r => !here.Contains(r.Who)) > 0;
        foreach (long who in here)
        {
            if (Find(who) != null) continue;
            byte slot = 0;
            while (racers.Any(r => r.Slot == slot)) slot++;
            racers.Add(new Racer { Who = who, Slot = slot });
            changed = true;
        }
        return changed;
    }

    void StartGrid()
    {
        number++;
        raceHadFriends = racers.Count > 1;
        // Another place on the grid in every race
        int shift = Random.Range(0, racers.Count);
        for (int i = 0; i < racers.Count; i++)
        {
            racers[i].Finish = -1f;
            racers[i].Slot = (byte)((i + shift) % racers.Count);
        }
        Go(Phase.Grid, GridSeconds);
        Tell();
    }

    void Go(Phase to, float seconds)
    {
        phase = to;
        ends = Time.time + seconds;
    }

    void Tell()
    {
        if (!alone) Coop.TellRace();
        Changed();
    }

    // ---------- What goes to everyone ----------

    public void Write(BinaryWriter w)
    {
        w.Write((byte)phase);
        w.Write(number);
        w.Write(Left);
        w.Write((byte)racers.Count);
        foreach (Racer racer in racers)
        {
            w.Write(racer.Who);
            w.Write(racer.Slot);
            w.Write(racer.Finish);
        }
    }

    public void Read(BinaryReader r)
    {
        if (room == null) return;
        phase = (Phase)Mathf.Min(r.ReadByte(), (byte)Phase.Results);
        number = r.ReadByte();
        ends = Time.time + Mathf.Clamp(r.ReadSingle(), 0f, MaxSeconds);
        racers.Clear();
        for (int i = Mathf.Min(r.ReadByte(), MostKarts); i > 0; i--) racers.Add(new Racer { Who = r.ReadInt64(), Slot = r.ReadByte(), Finish = r.ReadSingle() });
        Open();
        Changed();
    }

    /// <summary>The host: someone says they are home.</summary>
    public void Finished(long who, byte race, float seconds)
    {
        Racer racer = Find(who);
        if (!Running || phase != Phase.Racing || race != number || racer == null || racer.Finish >= 0f) return;
        racer.Finish = Mathf.Clamp(seconds, 1f, MaxSeconds);
        Tell();
    }

    // ---------- What happens here ----------

    Phase shownPhase = (Phase)255;
    byte shownNumber;

    void Changed()
    {
        Racer me = Find(Me);
        if (me == null) return;
        bool isNew = phase != shownPhase || number != shownNumber;
        bool newRace = number != shownNumber || shownPhase == (Phase)255;
        shownPhase = phase;
        shownNumber = number;
        if (newRace && phase != Phase.Results || phase == Phase.Waiting && isNew && !prizes.Open || mine == null && phase == Phase.Grid && isNew)
        {
            LeavePrizes();
            MakeBots();
            GetIn(me.Slot);
        }
        else if (mine != null && mine.Slot != me.Slot && phase == Phase.Waiting) GetIn(me.Slot);
        else if (phase == Phase.Results && mine == null && !prizes.Open && me.Finish < 0f) GetIn(me.Slot);
        if (!isNew) return;
        shownCount = -1;
        if (phase == Phase.Waiting) game.Tell(alone ? "" : "RACING\nYou can drive around until it starts\nRight trigger: gas   Left trigger: brake");
        else if (phase == Phase.Grid) game.Tell($"{Laps} LAPS IN UNDER 10 MINUTES\nRight trigger: gas   Left trigger: brake\nSteer with the stick or grip the wheel");
        else if (phase == Phase.Results && me.Finish < 0f) game.Tell("TOO SLOW\nTry again in the next race");
    }

    // ---------- Karts ----------

    static Vector2 GridAt(int slot, out float back)
    {
        back = 4f + slot / 2 * 5f + slot % 2 * 2.2f;
        return RaceTrack.At(-back) + RaceTrack.Right(RaceTrack.Along(-back)) * (slot % 2 == 0 ? -1.9f : 1.9f);
    }

    Kart MakeKart(long who, int slot)
    {
        if (karts.TryGetValue(who, out Kart kart) && kart.Root != null) { kart.Slot = slot; kart.Parts.Dress(slot, who == Me); }
        else
        {
            KartParts parts = Instantiate(kartModel, room.transform);
            parts.gameObject.SetActive(true);
            karts[who] = kart = new Kart { Who = who, Slot = slot, Parts = parts, Root = parts.transform, Engine = parts.gameObject.AddComponent<AudioSource>() };
            parts.Dress(slot, who == Me);
            kart.Engine.clip = engine;
            kart.Engine.loop = true;
            kart.Engine.spatialBlend = who == Me ? 0f : 1f;
            kart.Engine.minDistance = 2.5f;
            kart.Engine.maxDistance = 60f;
            kart.Engine.rolloffMode = AudioRolloffMode.Linear;
            kart.Engine.volume = who == Me ? 0.16f : 0.3f;
            kart.Engine.time = Random.value * 0.4f;
            kart.Engine.Play();
        }
        return kart;
    }

    void Place(Kart kart)
    {
        kart.At = GridAt(kart.Slot, out float back);
        Vector2 along = RaceTrack.Along(-back);
        kart.Yaw = Mathf.Atan2(along.x, along.y) * Mathf.Rad2Deg;
        kart.Speed = kart.Wheel = 0f;
        kart.Hint = -1;
        RaceTrack.Locate(kart.At, ref kart.Hint, out kart.S, out _, out _);
        kart.Total = -back;
        Show(kart, 0f);
    }

    void Show(Kart kart, float metres)
    {
        kart.Root.localPosition = new Vector3(kart.At.x, 0f, kart.At.y);
        kart.Root.localRotation = Quaternion.Euler(0f, kart.Yaw, 0f);
        kart.Parts.Move(kart.Wheel, metres);
        kart.Engine.pitch = Mathf.Lerp(kart.Engine.pitch, 0.65f + 1.35f * Mathf.Abs(kart.Speed) / TopSpeed, 0.15f);
    }

    void Remove(long who)
    {
        if (!karts.TryGetValue(who, out Kart kart)) return;
        if (kart.Root != null) Destroy(kart.Root.gameObject);
        if (kart.Bot != null) Destroy(kart.Bot.gameObject);
        karts.Remove(who);
    }

    // ---------- This player ----------

    void GetIn(int slot)
    {
        mine = MakeKart(Me, slot);
        Place(mine);
        laps = 0;
        holds[0] = holds[1] = false;
        body.Ride = mine.Root;
        flashlight.Blocked = true;
        HoldStill();
        Recenter();
    }

    void HoldStill()
    {
        foreach (LocomotionProvider way in ways) if (way != null && way.enabled) way.enabled = false;
        if (walker != null && walker.enabled) walker.enabled = false;
        if (walls != null && walls.enabled) walls.enabled = false;
    }

    /// <summary>Wherever the player is in their own room, their head is over the seat and looks ahead.</summary>
    void Recenter()
    {
        Vector3 head = rig.transform.InverseTransformPoint(eyes.position);
        Vector3 ahead = rig.transform.InverseTransformDirection(eyes.forward - eyes.up * Mathf.Clamp(eyes.forward.y, -1f, 1f));
        rigTurn = Quaternion.Euler(0f, -Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, 0f);
        rigAt = Seat - rigTurn * head;
        Sit();
    }

    void Sit() => rig.transform.SetPositionAndRotation(mine.Root.TransformPoint(rigAt), mine.Root.rotation * rigTurn);

    [BeforeRenderOrder(-50)]
    void SitStill()
    {
        if (mine != null && rig != null) Sit();
    }

    void GetOut(Vector3 at, float yaw)
    {
        if (mine == null) return;
        Remove(Me);
        mine = null;
        body.Ride = null;
        rig.transform.rotation = Quaternion.identity;
        HorrorGame.MovePlayer(at);
        rig.MatchOriginUpCameraForward(Vector3.up, Quaternion.Euler(0f, yaw, 0f) * Vector3.forward);
        foreach (LocomotionProvider way in wereOn) if (way != null) way.enabled = true;
        if (walker != null) walker.enabled = true;
        if (walls != null) walls.enabled = true;
    }

    float Steering(float dt)
    {
        // Hands on the wheel turn it. Otherwise the stick does.
        Transform wheel = mine.Parts.SteeringWheel;
        Quaternion face = mine.Root.rotation * Quaternion.Euler(KartParts.WheelTilt, 0f, 0f);
        float turned = 0f;
        int hands = 0;
        for (int i = 0; i < 2; i++)
        {
            Vector3 at = Quaternion.Inverse(face) * ((i == 0 ? leftHand : rightHand).position - wheel.position);
            float angle = Mathf.Atan2(at.x, at.y) * Mathf.Rad2Deg;
            if (grips[i].WasPressedThisFrame() && at.magnitude < 0.3f)
            {
                holds[i] = true;
                handAngles[i] = angle;
                InputDevices.GetDeviceAtXRNode(i == 0 ? XRNode.LeftHand : XRNode.RightHand).SendHapticImpulse(0, 0.4f, 0.05f);
            }
            if (!grips[i].IsPressed()) holds[i] = false;
            if (!holds[i]) continue;
            turned += Mathf.DeltaAngle(handAngles[i], angle);
            handAngles[i] = angle;
            hands++;
        }
        if (hands > 0) return Mathf.Clamp(mine.Wheel + turned / hands, -100f, 100f);
        float push = stick.ReadValue<Vector2>().x;
        return Mathf.MoveTowards(mine.Wheel, (Mathf.Abs(push) < 0.12f ? 0f : push) * 100f, 420f * dt);
    }

    void Drive(float dt)
    {
        bool stopped = phase == Phase.Grid;
        float go = stopped ? 0f : gas.ReadValue<float>(), stop = stopped ? 1f : PlayerMenu.IsOpen ? 0f : brake.ReadValue<float>();
        if (stopped) mine.Speed = 0f;
        mine.Wheel = Steering(dt);
        float hit = Step(mine, go, stop, mine.Wheel / 100f, dt);
        if (hit > 1.5f) Bump(Mathf.Clamp01(hit / 9f));
        HoldStill();
        Sit();
        // They walked off in their own room.
        Vector3 away = mine.Root.InverseTransformPoint(eyes.position) - Seat;
        if (new Vector2(away.x, away.z).magnitude > 0.6f || Mathf.Abs(away.y) > 0.5f) Recenter();

        if (phase != Phase.Racing) return;
        int now = Mathf.FloorToInt(mine.Total / RaceTrack.Length);
        if (now <= laps) return;
        laps = now;
        sound.PlayOneShot(chime);
        if (laps < Laps) game.Tell(laps == Laps - 1 ? $"LAST LAP\n{Time2(Clock)}" : $"LAP {laps + 1} OF {Laps}\n{Time2(Clock)}");
        else Home(Clock);
    }

    void Bump(float strength)
    {
        if (Time.time < nextBump) return;
        nextBump = Time.time + 0.3f;
        sound.PlayOneShot(thud, 0.3f + 0.5f * strength);
        foreach (XRNode node in new[] { XRNode.LeftHand, XRNode.RightHand }) InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0, 0.3f + 0.6f * strength, 0.12f);
    }

    /// <summary>Five laps are done, in time.</summary>
    void Home(float seconds)
    {
        Racer me = Find(Me);
        if (me == null || me.Finish >= 0f) return;
        int place = 1 + racers.Count(r => r.Finish >= 0f);
        string xp = PlayerProgress.Award(FinishXp + (place == 1 && racers.Count > 1 ? WinXp : 0));
        game.Tell($"{(racers.Count > 1 ? $"{Place(place).ToUpper()} PLACE" : "YOU MADE IT")}   {Time2(seconds)}\nPick one of the three\n{xp}");
        Vector3 back = podium.TransformPoint(new Vector3(0f, 0.05f, -1.7f));
        GetOut(back, podium.eulerAngles.y);
        prizes.Offer();
        prizeWaits = true;
        outSince = Time.time;
        if (Boss) Finished(Me, number, seconds);
        else
        {
            me.Finish = seconds;
            Coop.SendFinish(number, seconds);
        }
    }

    void LeavePrizes()
    {
        if (prizeWaits) prizes.Close();
        prizeWaits = false;
    }

    // ---------- How a kart moves ----------

    /// <summary>Returns how hard it hit something.</summary>
    float Step(Kart kart, float go, float stop, float steer, float dt)
    {
        dt = Mathf.Min(dt, 0.05f);
        float hit = 0f;
        if (kart.Speed >= 0f && stop > 0.05f && (kart.Speed > 0.3f || go > 0.1f)) kart.Speed = Mathf.Max(0f, kart.Speed - Brakes * stop * dt);
        else if (stop > 0.05f && go < 0.1f) kart.Speed = Mathf.MoveTowards(kart.Speed, phase == Phase.Grid ? 0f : Backwards * stop, 4f * dt);
        kart.Speed += go * Push * (1f - Mathf.Max(0f, kart.Speed) / TopSpeed * 0.92f) * dt;
        kart.Speed = Mathf.MoveTowards(kart.Speed, 0f, (0.35f + 0.045f * Mathf.Abs(kart.Speed) * (go > 0.1f ? 0.4f : 2.2f)) * dt);
        // Slow karts turn on a dime, and fast ones only as far as the tyres hold.
        float most = Mathf.Min(1.5f * Mathf.Clamp01(Mathf.Abs(kart.Speed) / 2.5f), Grip / Mathf.Max(Mathf.Abs(kart.Speed), 1f));
        kart.Yaw += steer * most * Mathf.Sign(kart.Speed) * Mathf.Rad2Deg * dt;
        if (Mathf.Abs(steer) > 0.75f && kart.Speed > 9f) kart.Speed -= 2.2f * dt; // sliding tyres
        Vector2 way = Way(kart.Yaw);
        kart.At += way * kart.Speed * dt;

        foreach (Kart other in karts.Values)
        {
            if (other == kart || other.Root == null) continue;
            Vector2 gap = kart.At - other.At;
            float near = gap.magnitude;
            if (near > 1.55f) continue;
            Vector2 apart = near < 0.05f ? RaceTrack.Right(way) : gap / near;
            float into = Mathf.Max(0f, -Vector2.Dot(way * kart.Speed - Way(other.Yaw) * other.Speed, apart));
            kart.At += apart * ((1.55f - near) * 0.6f);
            kart.Speed -= Vector2.Dot(way, -apart) * into * 0.5f;
            hit = Mathf.Max(hit, into);
        }

        RaceTrack.Locate(kart.At, ref kart.Hint, out float s, out float aside, out Vector2 along);
        if (Mathf.Abs(aside) > WallAt)
        {
            Vector2 right = RaceTrack.Right(along);
            kart.At -= right * (aside - Mathf.Sign(aside) * WallAt);
            float into = Vector2.Dot(way, right) * Mathf.Sign(aside) * Mathf.Sign(kart.Speed);
            if (into > 0f)
            {
                hit = Mathf.Max(hit, into * Mathf.Abs(kart.Speed));
                kart.Speed *= Mathf.Clamp01(1f - into * (0.45f + 2.5f * dt));
                // The wall turns it along the road again.
                float straight = Mathf.Atan2(along.x, along.y) * Mathf.Rad2Deg + (Vector2.Dot(way, along) < 0f ? 180f : 0f);
                kart.Yaw = Mathf.LerpAngle(kart.Yaw, straight, 1f - Mathf.Exp(-5f * dt));
            }
        }
        float moved = s - kart.S;
        if (moved > RaceTrack.Length / 2f) moved -= RaceTrack.Length;
        if (moved < -RaceTrack.Length / 2f) moved += RaceTrack.Length;
        kart.S = s;
        kart.Total += moved;
        Show(kart, kart.Speed * dt);
        return hit;
    }

    static Vector2 Way(float yaw) => new Vector2(Mathf.Sin(yaw * Mathf.Deg2Rad), Mathf.Cos(yaw * Mathf.Deg2Rad));

    // ---------- Bots ----------

    void MakeBots()
    {
        foreach (long who in karts.Keys.Where(k => k != Me && (alone || k >= (long)FirstBot)).ToArray()) Remove(who);
        if (!alone) return;
        foreach (Racer racer in racers.Where(r => r.Who != Me))
        {
            Kart kart = MakeKart(racer.Who, racer.Slot);
            int i = (int)(racer.Who - (long)FirstBot);
            kart.Skill = 0.8f + 0.045f * i + Random.Range(-0.02f, 0.02f);
            kart.Lane = Random.Range(-1.7f, 1.7f);
            kart.Bot = CoopLevel.Current.AddPlayer((ulong)racer.Who);
            Place(kart);
            Pose(kart);
        }
    }

    void DriveBot(Kart kart, float dt)
    {
        Racer racer = Find(kart.Who);
        bool home = racer != null && racer.Finish >= 0f;
        float ahead = 4f + Mathf.Abs(kart.Speed) * 0.55f;
        Vector2 along = RaceTrack.Along(kart.S + ahead);
        Vector2 goal = RaceTrack.At(kart.S + ahead) + RaceTrack.Right(along) * (kart.Lane + 0.9f * Mathf.Sin(kart.Total * 0.02f + kart.Skill * 40f));
        Vector2 to = goal - kart.At;
        float wanted = Mathf.DeltaAngle(kart.Yaw, Mathf.Atan2(to.x, to.y) * Mathf.Rad2Deg);
        float fastest = TopSpeed * kart.Skill;
        for (float look = 0f; look < 26f; look += 3f)
            fastest = Mathf.Min(fastest, Mathf.Sqrt(Grip * 0.72f * kart.Skill / Mathf.Max(RaceTrack.Bend(kart.S + look), 0.01f)) + look * 0.32f);
        if (home) fastest = Mathf.Min(fastest, 5f);
        bool go = phase == Phase.Racing || phase == Phase.Results;
        kart.Wheel = Mathf.MoveTowards(kart.Wheel, Mathf.Clamp(wanted * 4.5f, -100f, 100f), 380f * dt);
        if (!go) kart.Speed = 0f;
        Step(kart, go && kart.Speed < fastest ? 1f : 0f, !go ? 1f : Mathf.Clamp01((kart.Speed - fastest - 0.4f) * 0.5f), kart.Wheel / 100f, dt);
        if (phase == Phase.Racing && !home && racer != null && kart.Total >= Laps * RaceTrack.Length) Finished(kart.Who, number, Clock);
        if (Time.time >= kart.NextPose) Pose(kart);
    }

    void Pose(Kart kart)
    {
        kart.NextPose = Time.time + 0.1f;
        int i = (int)(kart.Who - (long)FirstBot);
        // Hands on the wheel, the head looks into the bend
        Vector3 wheel = kart.Root.InverseTransformPoint(kart.Parts.SteeringWheel.position);
        Quaternion face = Quaternion.Euler(KartParts.WheelTilt, 0f, 0f);
        Vector3 Hand(float side)
        {
            Quaternion turned = Quaternion.Euler(0f, 0f, side * 78f * -1f - Mathf.Clamp(kart.Wheel, -45f, 45f));
            return wheel + face * (turned * Vector3.up * 0.14f);
        }
        kart.Bot.Follow(new PlayerPose
        {
            Riding = true, KartAt = kart.At, KartYaw = kart.Yaw, KartSpeed = kart.Speed, KartWheel = kart.Wheel, KartTotal = kart.Total,
            Floor = room.transform.position.y, Head = Seat, HeadTurn = Quaternion.Euler(4f, kart.Wheel * 0.16f, 0f),
            Left = Hand(-1f), LeftTurn = Quaternion.Euler(-25f, 12f, 0f), Right = Hand(1f), RightTurn = Quaternion.Euler(-25f, -12f, 0f), RightGrip = true,
            FistClosed = true, Bare = true, Jacket = (byte)(1 + i % 4), Gloves = (byte)(i % 3), Hat = (byte)(1 + i % 5), Pants = (byte)(i % 3), Shoes = (byte)(i % 4),
        });
    }

    // ---------- Friends ----------

    /// <summary>The kart someone sits in, from what their game says. Null if the track isn't here.</summary>
    public Transform KartFor(RemotePlayer who, PlayerPose pose)
    {
        if (room == null || !Running) return null;
        long id = (long)who.Id;
        if (karts.TryGetValue(id, out Kart kart) && kart.Root != null)
        {
            if (kart.Bot != null) return kart.Root; // driven here
        }
        else
        {
            kart = MakeKart(id, Find(id)?.Slot ?? 0);
            kart.At = pose.KartAt;
            kart.Yaw = pose.KartYaw;
        }
        Racer racer = Find(id);
        if (racer != null && racer.Slot != kart.Slot)
        {
            kart.Slot = racer.Slot;
            kart.Parts.Dress(kart.Slot, false);
        }
        kart.ToldAt = pose.KartAt;
        kart.ToldYaw = pose.KartYaw;
        kart.ToldWhen = Time.time;
        kart.Speed = pose.KartSpeed;
        kart.Wheel = pose.KartWheel;
        kart.Total = pose.KartTotal;
        if ((kart.At - kart.ToldAt).magnitude > 8f)
        {
            kart.At = kart.ToldAt;
            kart.Yaw = kart.ToldYaw;
            Show(kart, 0f);
        }
        return kart.Root;
    }

    public void GotOut(ulong who)
    {
        if (karts.TryGetValue((long)who, out Kart kart) && kart.Bot == null) Remove((long)who);
    }

    /// <summary>Between two messages a kart goes on the way it went.</summary>
    void Ease(Kart kart, float dt)
    {
        float age = Mathf.Min(Time.time - kart.ToldWhen, 0.35f);
        Vector2 now = kart.ToldAt + Way(kart.ToldYaw) * kart.Speed * age;
        kart.At = Vector2.Lerp(kart.At + Way(kart.Yaw) * kart.Speed * dt, now, 1f - Mathf.Exp(-9f * dt));
        kart.Yaw = Mathf.LerpAngle(kart.Yaw, kart.ToldYaw, 1f - Mathf.Exp(-12f * dt));
        Show(kart, kart.Speed * dt);
    }

    public void Fill(PlayerPose pose)
    {
        if (mine == null) return;
        pose.Riding = true;
        pose.Bare = true;
        pose.RightGrip = body.RightClosed;
        pose.KartAt = mine.At;
        pose.KartYaw = mine.Yaw;
        pose.KartSpeed = mine.Speed;
        pose.KartWheel = mine.Wheel;
        pose.KartTotal = mine.Total;
        Quaternion back = Quaternion.Inverse(mine.Root.rotation);
        pose.Head = mine.Root.InverseTransformPoint(pose.Head);
        pose.Left = mine.Root.InverseTransformPoint(pose.Left);
        pose.Right = mine.Root.InverseTransformPoint(pose.Right);
        pose.HeadTurn = back * pose.HeadTurn;
        pose.LeftTurn = back * pose.LeftTurn;
        pose.RightTurn = back * pose.RightTurn;
        pose.Floor = room.transform.position.y;
    }

    // ---------- Every frame ----------

    void Update()
    {
        if (OpenNext && !game.IsOver) // not in Start, because the rest of the level has to be ready
        {
            OpenNext = false;
            if (!Coop.Online && room != null) Open();
        }
        if (!Running) return;
        if (alone && !Coop.Online) Tick();
        else if (alone)
        {
            // They joined friends. A guest goes where the host is by itself, and a host starts the hospital afresh.
            if (Coop.IsHost && !Coop.InRace && !leaving) Coop.ChangeMap(GameMap.Current);
            leaving = true;
            return;
        }
        float dt = Time.deltaTime;
        if (mine != null) Drive(dt);
        else if (prizes.Open) outSince = Time.time;
        else if (phase == Phase.Waiting && Time.time > outSince + 4f && Find(Me) is Racer me) GetIn(me.Slot); // it is all handed out, and they can drive again
        foreach (Kart kart in karts.Values.ToArray())
        {
            if (kart == mine) continue;
            if (kart.Bot != null) DriveBot(kart, dt);
            else if (!Coop.Others.Any(p => (long)p.Id == kart.Who)) Remove(kart.Who);
            else Ease(kart, dt);
        }
        Count();
        if (Time.time < nextBoard) return;
        nextBoard = Time.time + 0.1f;
        Write();
    }

    void Count()
    {
        int now = phase == Phase.Grid ? Mathf.CeilToInt(Left - 1f) : phase == Phase.Racing && Clock < 1f ? 0 : -1;
        if (now == shownCount) return;
        shownCount = now;
        if (now < 0 || now > 3) return;
        sound.PlayOneShot(beep, now == 0 ? 1f : 0.6f);
        if (now == 0) sound.PlayOneShot(chime);
        game.Tell(now == 0 ? "GO!" : now.ToString());
    }

    /// <summary>Who is where: those who are home first, by their time, and then by how far they got.</summary>
    List<Racer> Order() => racers.OrderBy(r => r.Finish >= 0f ? r.Finish : 1e6f - (karts.TryGetValue(r.Who, out Kart kart) ? kart.Total : -100f)).ToList();

    static string Place(int place) => place == 1 ? "1st" : place == 2 ? "2nd" : place == 3 ? "3rd" : $"{place}th";
    static string Time2(float seconds) => $"{(int)seconds / 60}:{(int)seconds % 60:00}";
    static string Name(long who) => who == Me ? "You" : who >= (long)FirstBot ? $"Bot {who - (long)FirstBot + 1}" : Coop.NameOf((ulong)who);

    void Write()
    {
        List<Racer> order = Order();
        if (mine != null)
        {
            int place = 1 + order.FindIndex(r => r.Who == Me);
            string kmh = $"{Mathf.Abs(mine.Speed) * 3.6f:0} km/h";
            mine.Parts.Dash.text = phase == Phase.Racing ? $"LAP {Mathf.Clamp(laps + 1, 1, Laps)}/{Laps}   {(racers.Count > 1 ? Place(place) : "")}\n{Time2(Clock)}   {kmh}"
                : phase == Phase.Grid ? "GET READY" : phase == Phase.Results ? "RACE OVER" : racers.Count < 2 ? $"FREE DRIVING\n{kmh}" : $"STARTS IN {Mathf.CeilToInt(Left)}\n{kmh}";
        }
        string head = phase == Phase.Waiting ? racers.Count < 2 ? "WAITING FOR PLAYERS" : $"NEXT RACE IN {Mathf.CeilToInt(Left)}" : phase == Phase.Grid ? "GET READY" : phase == Phase.Racing ? $"{Time2(Clock)} OF 10:00" : "RESULTS";
        string list = "";
        for (int i = 0; i < order.Count; i++)
        {
            Racer racer = order[i];
            int lap = karts.TryGetValue(racer.Who, out Kart kart) ? Mathf.Clamp(Mathf.FloorToInt(kart.Total / RaceTrack.Length) + 1, 1, Laps) : 1;
            list += $"\n{i + 1}.  {Name(racer.Who)}   {(racer.Finish >= 0f ? Time2(racer.Finish) : phase == Phase.Racing ? $"lap {lap}" : phase == Phase.Results ? "not in yet" : "")}";
        }
        string foot = phase == Phase.Results && alone ? "\n<size=40>Press X to race again</size>" : "";
        foreach (TextMesh board in boards) board.text = $"{head}\n<size=46>{list.TrimStart('\n')}</size>{foot}";
    }
}
