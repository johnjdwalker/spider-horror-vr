using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR;

/// <summary>
/// The night guard. An old playhouse has three broken animatronics that walk about after midnight. The guards sit in the office until six:
/// they watch the cameras, close the doors in time, shine a light into the vent and crank up the power. Friends share the jobs, and bots take what is left.
/// The host runs it. A guest's game says which button they pressed, and shows what the host decided.
/// The room is in the hospital's level, far away from everything.
/// </summary>
public class NightShift : MonoBehaviour
{
    enum Phase : byte { Ready, Night, Won, Lost }
    public enum Do : byte { LeftDoor, RightDoor, NextCamera, LastCamera, Crank }

    public const int Nights = 5, MostBots = 3;
    const float ReadySeconds = 9f, HourSeconds = 40f, WonSeconds = 11f, LostSeconds = 10f;
    const float Drain = 0.24f, DoorDrain = 0.6f, PerCrank = 3f, RestartsAt = 6f, AttackSeconds = 1.9f, VentSeconds = 1.3f;
    const int Stage = 0, Party = 1, Halls = 2, Near = 3, Inside = 4;
    const int Left = 0, Right = 1, Vent = 2;
    static readonly float[] StepSeconds = { 15f, 13f, 11f, 9.5f, 8f }, WaitSeconds = { 9f, 8.2f, 7.4f, 6.6f, 6f }, BotMisses = { 0.03f, 0.05f, 0.08f, 0.1f, 0.12f };
    static readonly int[] NightXp = { 80, 120, 170, 230, 300 };
    static readonly string[] Names = { "BUTTONS", "MISS QUILL", "OLD TICK" };
    public static readonly string[] Cameras = { "STAGE", "PARTY ROOM", "WEST HALL", "EAST HALL", "WORKSHOP" };

    class Critter
    {
        public byte At, Path; // where it is, and the way it comes: the left door, the right door or the vent
        public float Next, Since, Lit; // Next and Lit are the host's
        public bool Missed; // the host's: the bot sleeps this time
        public byte ShownAt = 255;
        public float ShownSince;
    }

    [SerializeField] HorrorGame game;
    [SerializeField] Transform eyes;
    [SerializeField] Flashlight flashlight;
    [SerializeField] GameObject room;
    [SerializeField] Transform breakRoom, monitor, vent;
    [Tooltip("The left one, then the right one. They slide down.")]
    [SerializeField] Transform[] doors;
    [SerializeField] HandButton[] buttons;
    [Tooltip("Glow while the door is closed.")]
    [SerializeField] GameObject[] doorLamps;
    [Tooltip("Where each camera hangs.")]
    [SerializeField] Transform[] views;
    [SerializeField] Renderer screen;
    [SerializeField] TextMesh camText, powerText;
    [SerializeField] TextMesh[] boards;
    [SerializeField] AnimatronicLook[] looks;
    [Tooltip("For each animatronic: the stage, the party room, then the hall and the place by the door on the left and on the right, then the workshop and the vent.")]
    [SerializeField] Transform[] spots;
    [Tooltip("Where the bots stand: at the right door, under the vent, at the crank.")]
    [SerializeField] Transform[] posts;
    [SerializeField] Transform crank;
    [SerializeField] Light[] lamps;
    [SerializeField] Color ambient = new Color(0.34f, 0.35f, 0.4f);

    Phase phase, shownPhase = (Phase)255;
    byte night, shownHour = 255, cam;
    int bestNight;
    float ends, power = 100f, nextTell, nextPicture, nextWords, nextBang;
    bool dark, wasOut, alone, leaving;
    readonly bool[] closed = new bool[2], shownClosed = new bool[2];
    readonly float[] closedSince = new float[2], doorDown = new float[2];
    readonly Critter[] critters = { new Critter { Path = Left }, new Critter { Path = Right }, new Critter { Path = Vent } };
    readonly HashSet<long> outs = new HashSet<long>();
    readonly RemotePlayer[] bots = new RemotePlayer[MostBots];
    int botCount;
    float botCrank, nextBotPose, crankTurn;
    long victim = -1;
    Camera spy;
    RenderTexture picture;
    AudioSource sound;
    AudioClip clunk, scream, chime, sting, steps, bang, creak, beep;
    float[] lampPower;
    XROrigin rig;

    public bool Running { get; private set; }
    /// <summary>Set before the hospital loads, to start there.</summary>
    static bool OpenNext;
    /// <summary>How many bots there are when you play alone. With friends, bots fill up to three guards.</summary>
    public static int Bots { get => PlayerPrefs.GetInt("night.bots", 2); set => PlayerPrefs.SetInt("night.bots", value); }

    static long Me => (long)MonsterMode.MyId;
    float TimeLeft => Mathf.Max(0f, ends - Time.time);
    int Hour => phase == Phase.Night ? Mathf.Clamp((int)((HourSeconds * 6f - TimeLeft) / HourSeconds), 0, 5) : phase == Phase.Won ? 6 : 0;
    bool IsOut => outs.Contains(Me);
    public bool IsOutOfIt(long who) => outs.Contains(who);
    /// <summary>Tests read this.</summary>
    public string State => $"{phase} night {night + 1} left {TimeLeft:0} hour {Hour} power {power:0.0}{(dark ? " DARK" : "")} doors {(closed[0] ? 1 : 0)}{(closed[1] ? 1 : 0)} cam {cam} critters {string.Join(" ", critters.Select(c => $"{c.At}/{c.Path}"))} outs {string.Join(",", outs)} bots {botCount} victim {victim}";

    void Awake()
    {
        if (room == null) return;
        room.SetActive(false);
        sound = gameObject.AddComponent<AudioSource>();
        clunk = ProceduralSounds.Clunk();
        scream = ProceduralSounds.Screech();
        chime = ProceduralSounds.Chime();
        sting = ProceduralSounds.Sting();
        steps = ProceduralSounds.PlasticSteps();
        bang = ProceduralSounds.Bang();
        creak = ProceduralSounds.Creak();
        beep = ProceduralSounds.Beep();
        lampPower = System.Array.ConvertAll(lamps, l => l.intensity);
        for (int i = 0; i < buttons.Length; i++)
        {
            var what = (Do)i;
            buttons[i].Pressed += () => Press(what);
        }
    }

    void OnDestroy()
    {
        if (picture != null) picture.Release();
        foreach (RemotePlayer bot in bots) if (bot != null) Destroy(bot.gameObject);
    }

    // ---------- In ----------

    public static void PlayAlone()
    {
        OpenNext = true;
        GameMap.Load(0);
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
        RenderSettings.fog = false;
        MakeSpy();
        if (!game.IsDown) PutIn();
    }

    public void PutIn()
    {
        bool isOut = IsOut && phase == Phase.Night;
        Vector3 aside = Vector3.right * (((Coop.Seat % 5) - 2) * 0.95f);
        HorrorGame.MovePlayer(isOut ? breakRoom.position + aside : room.transform.position + new Vector3(0f, 0.05f, -1.2f - Coop.Seat / 5) + aside);
        rig = FindAnyObjectByType<XROrigin>();
        rig.MatchOriginUpCameraForward(Vector3.up, Vector3.forward);
    }

    // ---------- Buttons ----------

    void Press(Do what)
    {
        if (!Running || IsOut) return;
        if (what == Do.Crank) crankTurn += 120f;
        sound.PlayOneShot(clunk, 0.5f);
        if (Coop.IsGuest) Coop.SendNight((byte)what);
        else Pressed(what);
    }

    /// <summary>The host: someone pressed a button in the office.</summary>
    public void Pressed(Do what)
    {
        if (!Running || phase != Phase.Night) return;
        switch (what)
        {
            case Do.LeftDoor:
            case Do.RightDoor:
                if (dark) break;
                Close((int)what, !closed[(int)what]);
                break;
            case Do.NextCamera:
                cam = (byte)((cam + 1) % Cameras.Length);
                break;
            case Do.LastCamera:
                cam = (byte)((cam + Cameras.Length - 1) % Cameras.Length);
                break;
            case Do.Crank:
                power = Mathf.Min(100f, power + PerCrank);
                break;
        }
        Tell();
    }

    void Close(int door, bool shut)
    {
        closed[door] = shut;
        closedSince[door] = Time.time;
    }

    // ---------- The host, or the player who is alone ----------

    public void HostTick()
    {
        if (room == null || Running && alone)
        {
            Coop.ChangeMap(0); // the room is in the hospital's level
            return;
        }
        Open();
        Tick();
    }

    IEnumerable<long> Humans => alone ? new[] { Me } : Coop.PlayerIds;

    void Tick()
    {
        if (shownPhase == (Phase)255) StartNight(0);
        switch (phase)
        {
            case Phase.Ready:
                if (TimeLeft > 0f) break;
                phase = Phase.Night;
                ends = Time.time + HourSeconds * 6f;
                for (int i = 0; i < critters.Length; i++) critters[i].Next = Time.time + 5f + i * 7f;
                Tell();
                break;
            case Phase.Night:
                RunNight();
                break;
            default:
                if (TimeLeft > 0f) break;
                StartNight(phase == Phase.Won ? Mathf.Min(night + 1, Nights - 1) : night);
                break;
        }
    }

    void StartNight(int which)
    {
        night = (byte)which;
        phase = Phase.Ready;
        ends = Time.time + ReadySeconds;
        power = 100f;
        dark = false;
        cam = 0;
        victim = -1;
        outs.Clear();
        closed[0] = closed[1] = false;
        foreach (Critter critter in critters) critter.At = Stage;
        botCount = alone ? Bots : Mathf.Clamp(3 - Humans.Count(), 0, MostBots);
        Tell();
    }

    void RunNight()
    {
        float dt = Time.deltaTime;
        power = Mathf.Max(0f, power - dt * (Drain + (closed[0] ? DoorDrain : 0f) + (closed[1] ? DoorDrain : 0f)));
        if (!dark && power <= 0f)
        {
            dark = true; // without power nothing holds the doors
            closed[0] = closed[1] = false;
            Tell();
        }
        else if (dark && power >= RestartsAt)
        {
            dark = false;
            Tell();
        }
        RunBots(dt);
        foreach (Critter critter in critters) Move(critter, dt);
        if (Humans.All(outs.Contains))
        {
            phase = Phase.Lost;
            ends = Time.time + LostSeconds;
            Tell();
        }
        else if (TimeLeft <= 0f)
        {
            phase = Phase.Won;
            ends = Time.time + WonSeconds;
            Tell();
        }
        else if (Time.time > nextTell) Tell();
    }

    static int CameraOn(Critter c) => c.At == Stage ? 0 : c.At == Party ? 1 : c.At != Halls ? -1 : c.Path == Left ? 2 : c.Path == Right ? 3 : 4;

    void Move(Critter critter, float dt)
    {
        float step = StepSeconds[night] * (dark ? 0.35f : 1f);
        if (critter.At == Inside)
        {
            if (Time.time < critter.Next) return;
            if (victim >= 0) outs.Add(victim);
            victim = -1;
            SendBack(critter, Stage);
            Tell();
            return;
        }
        if (critter.At == Near)
        {
            if (critter.Path == Vent)
            {
                critter.Lit = Mathf.Max(0f, critter.Lit + (IsVentLit() ? dt : -0.3f * dt));
                if (critter.Lit > VentSeconds)
                {
                    SendBack(critter, Party);
                    Tell();
                    return;
                }
            }
            if (Time.time < critter.Next) return;
            if (critter.Path != Vent && closed[critter.Path])
            {
                power = Mathf.Max(0f, power - 1.5f); // it hammers on the door before it leaves
                SendBack(critter, Random.value < 0.5f ? Party : Stage);
                Tell();
                return;
            }
            if (critters.Any(c => c.At == Inside))
            {
                critter.Next = Time.time + 2f; // one at a time
                return;
            }
            var there = Humans.Where(h => !outs.Contains(h)).Concat(Enumerable.Range(0, botCount).Select(i => (long)(1000 + i)).Where(b => !outs.Contains(b))).ToArray();
            if (there.Length == 0) return;
            victim = there[Random.Range(0, there.Length)];
            critter.At = Inside;
            critter.Next = Time.time + AttackSeconds;
            Tell();
            return;
        }
        if (Time.time < critter.Next) return;
        // They hold still for a camera that looks at them. Only for so long, or one screen would keep them all night.
        if (!dark && CameraOn(critter) == cam && Random.value < 0.75f)
        {
            critter.Next = Time.time + 3f;
            return;
        }
        if (critter.At == Halls && Random.value < 0.15f) critter.At = Party;
        else
        {
            if (critter.At == Party && critter.Path != Vent)
            {
                int way = Random.Range(0, 2);
                if (critters.Any(c => c != critter && c.Path == way && c.At >= Halls)) way = 1 - way;
                if (critters.Any(c => c != critter && c.Path == way && c.At >= Halls))
                {
                    critter.Next = Time.time + 2f;
                    return;
                }
                critter.Path = (byte)way;
            }
            critter.At++;
        }
        critter.Lit = 0f;
        critter.Missed = Random.value < BotMisses[night];
        critter.Since = Time.time;
        critter.Next = Time.time + (critter.At == Near ? WaitSeconds[night] * (dark ? 0.5f : 1f) + (critter.Path == Vent ? 2f : 0f) : step * Random.Range(0.7f, 1.3f));
        Tell();
    }

    void SendBack(Critter critter, int to)
    {
        critter.At = (byte)to;
        critter.Lit = 0f;
        critter.Next = Time.time + StepSeconds[night] * Random.Range(0.8f, 1.4f);
    }

    bool IsVentLit()
    {
        if (!IsOut && flashlight.Illuminates(vent.position)) return true;
        return Coop.Others.Any(p => !outs.Contains((long)p.Id) && p.Illuminates(vent.position));
    }

    // ---------- Bots. Each has one job, and now and then one falls asleep ----------

    bool BotHas(int job) => job < botCount && !outs.Contains(1000 + job);

    void RunBots(float dt)
    {
        if (BotHas(0) && !dark)
        {
            Critter there = critters.FirstOrDefault(c => c.At == Near && c.Path == Right);
            bool danger = there != null && !there.Missed && Time.time - there.Since > 1.8f;
            if (danger && !closed[Right]) { Close(Right, true); Tell(); }
            else if (there == null && closed[Right] && Time.time - closedSince[Right] > 4f) { Close(Right, false); Tell(); }
        }
        Critter owl = critters[2];
        if (BotHas(1) && owl.At == Near && !owl.Missed && Time.time - owl.Since > 2.2f) owl.Lit += 1.4f * dt;
        if (BotHas(2) && power < 70f && Time.time > botCrank)
        {
            botCrank = Time.time + 4f;
            power += PerCrank;
        }
    }

    void Tell()
    {
        nextTell = Time.time + 1f;
        if (!alone) Coop.TellNight();
        Changed();
    }

    // ---------- What goes to everyone ----------

    public void Write(BinaryWriter w)
    {
        w.Write((byte)phase);
        w.Write(night);
        w.Write(TimeLeft);
        w.Write(power);
        w.Write((byte)((closed[0] ? 1 : 0) | (closed[1] ? 2 : 0) | (dark ? 4 : 0) | botCount << 3));
        w.Write(cam);
        w.Write(victim);
        foreach (Critter critter in critters)
        {
            w.Write(critter.At);
            w.Write(critter.Path);
        }
        w.Write((byte)outs.Count);
        foreach (long who in outs) w.Write(who);
    }

    public void Read(BinaryReader r)
    {
        if (room == null) return;
        phase = (Phase)Mathf.Min(r.ReadByte(), (byte)Phase.Lost);
        night = (byte)Mathf.Min(r.ReadByte(), Nights - 1);
        ends = Time.time + Mathf.Clamp(r.ReadSingle(), 0f, 600f);
        power = Mathf.Clamp(r.ReadSingle(), 0f, 100f);
        int flags = r.ReadByte();
        closed[0] = (flags & 1) != 0;
        closed[1] = (flags & 2) != 0;
        dark = (flags & 4) != 0;
        botCount = Mathf.Min(flags >> 3, MostBots);
        cam = (byte)Mathf.Min(r.ReadByte(), Cameras.Length - 1);
        victim = r.ReadInt64();
        foreach (Critter critter in critters)
        {
            critter.At = (byte)Mathf.Min(r.ReadByte(), Inside);
            critter.Path = (byte)Mathf.Min(r.ReadByte(), Vent);
        }
        outs.Clear();
        for (int i = Mathf.Min(r.ReadByte(), 32); i > 0; i--) outs.Add(r.ReadInt64());
        Open();
        Changed();
    }

    // ---------- Everyone ----------

    void Changed()
    {
        nextWords = 0f;
        if (IsOut && !wasOut && phase != Phase.Ready) game.CaughtTogether("IT GOT YOU");
        wasOut = IsOut;
        for (int i = 0; i < 2; i++)
        {
            if (closed[i] == shownClosed[i]) continue;
            shownClosed[i] = closed[i];
            AudioSource.PlayClipAtPoint(bang, doors[i].position, 0.7f);
        }
        for (int i = 0; i < critters.Length; i++) Show(i);
        if (phase == shownPhase) return;
        shownPhase = phase;
        shownHour = 255;
        switch (phase)
        {
            case Phase.Ready:
                flashlight.AddBattery(1f);
                if (!game.IsDown) PutIn();
                game.Tell(night == 0 ? "NIGHT GUARD\nStay alive until 6 AM. Close the doors, watch\nthe cameras, light the vent, crank the power" : $"NIGHT {night + 1}\nThey are faster now");
                break;
            case Phase.Night:
                sound.PlayOneShot(beep);
                break;
            case Phase.Won:
                sound.PlayOneShot(chime);
                game.Tell($"6 AM\nYou made it through night {night + 1}{(night == Nights - 1 ? ", the last one!" : "")}\n{PlayerProgress.Award(IsOut ? NightXp[night] / 3 : NightXp[night])}");
                break;
            case Phase.Lost:
                sound.PlayOneShot(sting, 0.7f);
                if (!game.IsDown) game.Tell($"NIGHT {night + 1} IS LOST\nThey got everybody. Try it again");
                break;
        }
    }

    Transform SpotOf(int i, Critter c) => spots[i * 8 + (c.At == Stage ? 0 : c.At == Party ? 1 : c.Path * 2 + (c.At == Halls ? 2 : 3))];

    void Show(int i)
    {
        Critter critter = critters[i];
        if (critter.At == critter.ShownAt) return;
        byte was = critter.ShownAt;
        critter.ShownAt = critter.At;
        critter.ShownSince = Time.time;
        AnimatronicLook look = looks[i];
        look.Attacks = critter.At == Inside;
        look.Mood = critter.At == Near ? 2 : critter.At == Halls ? 1 : 0;
        if (critter.At == Inside)
        {
            sound.PlayOneShot(scream, 0.9f);
            return; // Update brings it to whoever it wants
        }
        Transform spot = SpotOf(i, critter);
        look.transform.SetPositionAndRotation(spot.position, spot.rotation);
        look.Twitch();
        if (phase != Phase.Night || was == 255) return;
        // They are heard more than seen
        Vector3 from = critter.At == Near ? critter.Path == Vent ? vent.position : doors[critter.Path].position : spot.position;
        AudioSource.PlayClipAtPoint(critter.Path == Vent && critter.At >= Halls ? creak : steps, from, critter.At == Near ? 1f : 0.7f);
        if (was == Near && critter.Path != Vent && closed[critter.Path]) AudioSource.PlayClipAtPoint(bang, doors[critter.Path].position, 1f);
    }

    Vector3 HeadOf(long who)
    {
        if (who == Me) return eyes.position;
        if (who >= 1000 && who < 1000 + MostBots) return bots[who - 1000] != null ? bots[who - 1000].Head.position : posts[who - 1000].position + Vector3.up * 1.6f;
        RemotePlayer friend = Coop.Others.FirstOrDefault(p => (long)p.Id == who);
        return friend != null ? friend.Head.position : room.transform.position + Vector3.up * 1.6f;
    }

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
            if (Coop.IsHost && !Coop.InNight && !leaving) Coop.ChangeMap(GameMap.Current);
            leaving = true;
            return;
        }
        if (Coop.IsGuest && phase == Phase.Night) power = Mathf.Max(0f, power - Time.deltaTime * (Drain + (closed[0] ? DoorDrain : 0f) + (closed[1] ? DoorDrain : 0f)));
        ShowOffice();
        ShowAttack();
        ShowBots();
        TakePicture();
        if (Time.time < nextWords) return;
        nextWords = Time.time + 0.2f;
        Words();
    }

    void ShowOffice()
    {
        for (int i = 0; i < 2; i++)
        {
            doorDown[i] = Mathf.MoveTowards(doorDown[i], closed[i] ? 1f : 0f, 5f * Time.deltaTime);
            Vector3 at = doors[i].localPosition;
            at.y = 2.25f * (1f - doorDown[i]);
            doors[i].localPosition = at;
            if (doorLamps[i].activeSelf != closed[i]) doorLamps[i].SetActive(closed[i]);
        }
        // The first lamp is the office's own. All of them flicker when something is close, and die without power.
        bool near = critters.Any(c => c.At >= Near);
        for (int i = 0; i < lamps.Length; i++)
        {
            float flicker = i == 0 ? near ? 0.75f + 0.25f * Mathf.PerlinNoise(Time.time * 9f, 0f) : 1f : 0.7f + 0.3f * Mathf.PerlinNoise(Time.time * 5f, i * 7f);
            lamps[i].intensity = lampPower[i] * (dark ? i == 0 ? 0.04f : 0.12f : flicker);
        }
        crankTurn = Mathf.Max(0f, crankTurn - Mathf.Max(60f, crankTurn * 4f) * Time.deltaTime);
        crank.localRotation = Quaternion.Euler(0f, 0f, -crankTurn * 3f);
    }

    void ShowAttack()
    {
        for (int i = 0; i < critters.Length; i++)
        {
            Critter critter = critters[i];
            if (critter.At != Inside || victim < 0) continue;
            Vector3 head = HeadOf(victim);
            Vector3 from = critter.Path == Vent ? vent.position : doors[critter.Path].parent.TransformPoint(new Vector3(0f, 0f, 0f));
            float share = Mathf.Clamp01((Time.time - critter.ShownSince) / (AttackSeconds * 0.45f));
            Vector3 way = victim == Me ? Vector3.ProjectOnPlane(eyes.forward, Vector3.up).normalized : Vector3.ProjectOnPlane(from - head, Vector3.up).normalized;
            if (way.sqrMagnitude < 0.1f) way = Vector3.forward;
            // Right in front of their face
            Vector3 to = head + way * 0.72f + Vector3.down * 1.62f;
            Vector3 start = new Vector3(from.x, room.transform.position.y, from.z);
            looks[i].transform.SetPositionAndRotation(Vector3.Lerp(start, to, 1f - (1f - share) * (1f - share)), Quaternion.LookRotation(share < 0.6f ? to - start + way * -0.01f : -way));
            if (victim == Me) lamps[0].intensity = lampPower[0] * (Mathf.Repeat(Time.time * 14f, 1f) < 0.5f ? 1.6f : 0.5f);
            if (victim == Me) foreach (XRNode node in new[] { XRNode.LeftHand, XRNode.RightHand }) InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0, 0.7f, 0.05f);
        }
        for (int i = 0; i < critters.Length; i++) looks[i].LookAt = critters[i].At == Inside && victim >= 0 ? HeadOf(victim) : critters[i].At >= Halls ? eyes.position : (Vector3?)null;
    }

    void ShowBots()
    {
        for (int i = 0; i < bots.Length; i++)
        {
            bool wanted = i < botCount;
            if (wanted == (bots[i] != null)) continue;
            if (wanted) bots[i] = CoopLevel.Current.AddPlayer((ulong)(1000 + i));
            else Destroy(bots[i].gameObject);
        }
        if (Time.time < nextBotPose) return;
        nextBotPose = Time.time + 0.05f;
        for (int i = 0; i < bots.Length; i++) if (bots[i] != null) Pose(i);
    }

    void Pose(int i)
    {
        Transform post = posts[i];
        float t = Time.time + i * 3.7f;
        bool down = outs.Contains(1000 + i);
        Vector3 feet = post.position;
        Quaternion body = post.rotation;
        bool busy = i == 0 ? closed[Right] : i == 1 ? critters[2].At == Near : crankTurn > 1f || power < 70f;
        Vector3 head = feet + Vector3.up * (1.67f + 0.01f * Mathf.Sin(t * 1.6f));
        Vector3 aim = i == 1 ? vent.position : post.position + post.forward * 2f + Vector3.up * 1.5f + post.right * Mathf.Sin(t * 0.5f);
        Quaternion look = Quaternion.LookRotation(aim - head);
        Vector3 right = feet + body * new Vector3(0.27f, 0.98f, 0.16f), left = feet + body * new Vector3(-0.27f, 0.95f, 0.1f);
        Quaternion rightTurn = body * Quaternion.Euler(20f, 0f, 0f), leftTurn = body * Quaternion.Euler(60f, 0f, 0f);
        if (i == 0 && busy) left = feet + body * new Vector3(-0.1f, 1.28f, 0.5f);
        if (i == 1)
        {
            right = feet + body * new Vector3(0.24f, 1.25f, 0.3f);
            rightTurn = Quaternion.LookRotation(aim - right);
        }
        if (i == 2 && busy && !down)
        {
            left = feet + body * (new Vector3(-0.05f, 1.05f, 0.46f) + new Vector3(Mathf.Sin(t * 7f), Mathf.Cos(t * 7f), 0f) * 0.12f);
            crankTurn = Mathf.Max(crankTurn, 20f);
        }
        bots[i].Follow(new PlayerPose
        {
            Floor = feet.y, Head = head, HeadTurn = Quaternion.Slerp(body, look, 0.8f), Left = left, LeftTurn = leftTurn, Right = right, RightTurn = rightTurn,
            LightOn = !down && i == 1, FistClosed = i == 2 && busy, Down = down, Jacket = (byte)((i + 2) % PlayerProgress.Jacket.Looks.Length), Hat = (byte)(i == 0 ? 2 : 0), Gloves = (byte)i,
        });
    }

    // ---------- The camera screen ----------

    void MakeSpy()
    {
        if (spy != null) return;
        spy = new GameObject("Spy Camera").AddComponent<Camera>();
        spy.transform.SetParent(room.transform, false);
        spy.enabled = false;
        spy.fieldOfView = 74f;
        spy.nearClipPlane = 0.08f;
        spy.farClipPlane = 30f;
        spy.clearFlags = CameraClearFlags.SolidColor;
        spy.backgroundColor = Color.black;
        spy.useOcclusionCulling = false;
        spy.stereoTargetEye = StereoTargetEyeMask.None;
        spy.allowHDR = false;
        spy.cullingMask = ~(1 << 5);
        var more = spy.GetUniversalAdditionalCameraData();
        more.allowXRRendering = false;
        more.renderShadows = false;
        more.renderPostProcessing = false;
        picture = new RenderTexture(320, 200, 16) { name = "Night Cameras" };
        spy.targetTexture = picture;
        screen.material.SetTexture("_BaseMap", picture);
    }

    /// <summary>A few pictures a second, and only for someone who stands near the screen. Drawing it all the time would be too much for a headset.</summary>
    void TakePicture()
    {
        bool off = dark || phase == Phase.Lost;
        if (screen.enabled == off) screen.enabled = !off;
        if (off || Time.time < nextPicture || (eyes.position - monitor.position).sqrMagnitude > 16f || Vector3.Dot(eyes.forward, monitor.position - eyes.position) < 0f) return;
        nextPicture = Time.time + 0.22f;
        spy.transform.SetPositionAndRotation(views[cam].position, views[cam].rotation * Quaternion.Euler(0f, 11f * Mathf.Sin(Time.time * 0.4f), 0f));
        spy.enabled = true; // for the next frame only
        shotAt = Time.frameCount;
    }

    int shotAt = -1;

    void LateUpdate()
    {
        if (spy != null && spy.enabled && Time.frameCount > shotAt) spy.enabled = false;
    }

    void Words()
    {
        int hour = Hour;
        string clock = $"{(hour == 0 ? 12 : hour)} AM";
        if (phase == Phase.Night && hour != shownHour)
        {
            if (shownHour != 255)
            {
                sound.PlayOneShot(beep, 0.6f);
                flashlight.AddBattery(0.3f);
            }
            shownHour = (byte)hour;
        }
        bool moves = critters.Any(c => CameraOn(c) == cam);
        camText.text = dark ? "NO POWER" : $"CAMERA {cam + 1}   {Cameras[cam]}{(moves ? "\n<color=#ff5040>SOMETHING IS HERE</color>" : "\n ")}";
        int bars = Mathf.CeilToInt(power / 10f);
        powerText.text = $"POWER {Mathf.CeilToInt(power)}%\n<color={(power < 25f ? "#ff4030" : "#60ff80")}>{new string('|', bars * 2)}</color>\n<size=40>{(dark ? "CRANK IT UP" : closed[0] || closed[1] ? "Closed doors use it up fast" : "Crank to get more")}</size>";
        int guards = Humans2 - outs.Count(o => o < 1000) + Enumerable.Range(0, botCount).Count(BotHas);
        string words = phase switch
        {
            Phase.Ready => $"NIGHT {night + 1} of {Nights}\n<size=48>Starts in {Mathf.CeilToInt(TimeLeft)}</size>",
            Phase.Night => $"{clock}\n<size=48>Night {night + 1}   {guards} on guard</size>",
            Phase.Won => $"6 AM\n<size=48>Night {night + 1} is over</size>",
            _ => $"NIGHT {night + 1} IS LOST\n<size=48>Again in {Mathf.CeilToInt(TimeLeft)}</size>",
        };
        foreach (TextMesh board in boards) board.text = words;
    }

    int Humans2 => alone ? 1 : Coop.PlayerCount;
}
