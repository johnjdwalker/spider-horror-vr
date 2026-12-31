using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Simon Says on four numbers. When Simon says a number, everyone has to stand on it in time. When it wasn't Simon who said it, going there is a mistake.
/// Simon also wants moves, like a hand in the air. The headset and the controllers show whether someone does them.
/// One mistake and you are out until the next round. The host says the orders, and everyone's own game checks where they stand.
/// The room is only in the hospital's level, so a game on another map goes there first.
/// </summary>
public class SimonSays : MonoBehaviour
{
    public const float PadSize = 2.3f, PadApart = 1.25f;
    const float PickSeconds = 25f, HurrySeconds = 4f, ReadySeconds = 5f, JudgeSeconds = 2f, ResultSeconds = 9f;

    public static readonly string[] Levels = { "REALLY EASY", "MEDIUM", "HARD", "IMPOSSIBLE" };
    static readonly int[] Turns = { 8, 12, 15, 20 };
    /// <summary>For one number, and for every number after that.</summary>
    static readonly float[] Seconds = { 5f, 3.6f, 2.8f, 2.1f }, MoreSeconds = { 0f, 2f, 1.7f, 1.35f };
    static readonly float[] Tricks = { 0f, 0.22f, 0.35f, 0.42f };
    /// <summary>What Simon wants besides numbers. In an order they come after the four numbers.</summary>
    static readonly string[] Moves = { "RAISE YOUR LEFT HAND", "RAISE YOUR RIGHT HAND", "RAISE BOTH HANDS", "DUCK DOWN", "TOUCH YOUR HEAD", "PUT YOUR HANDS TOGETHER", "HOLD YOUR ARMS OUT", "LOOK UP", "TURN AROUND" };
    const int FirstMove = 4, Duck = 3, Turn = 8;
    const float MoveShare = 0.5f, MoveSeconds = 0.6f;
    static readonly int[] WinXp = { 40, 90, 170, 350 };

    enum Phase : byte { Picking, Ready, Order, Judging, Results }

    class Player
    {
        public long Who;
        public bool Out;
    }

    [SerializeField] HorrorGame game;
    [Tooltip("Only in the hospital. Switched off until someone plays.")]
    [SerializeField] GameObject room;
    [SerializeField] Transform eyes;
    [Tooltip("The numbers 1 to 4.")]
    [SerializeField] Transform[] pads = new Transform[0];
    [SerializeField] TextMesh[] boards = new TextMesh[0];
    [Tooltip("Simon: two eyes and a mouth.")]
    [SerializeField] Transform[] face = new Transform[0];
    [SerializeField] Transform gallery;
    [SerializeField] Color ambient = new Color(0.42f, 0.4f, 0.46f);

    readonly List<Player> players = new List<Player>();
    readonly List<byte> steps = new List<byte>();
    Phase phase;
    byte number, turn, level;
    bool says;
    float ends;
    bool alone, leaving, voted;
    int stepAt, padAtStart, lastPad, lastMove = -1;
    bool didMove, startedSo;
    float moveHeld, tall;
    Vector3 startWay;
    bool judged, wasOut, passed;
    float orderCame;
    AudioSource sound;
    AudioClip beep, chime, wrong;
    Phase shownPhase = (Phase)255;
    int shownTurn = -1, shownNumber = -1;
    Vector3[] faceSize;
    XROrigin rig;
    float talkUntil, nextWords;

    /// <summary>Alone: the hospital opens with this.</summary>
    public static bool OpenNext;

    public bool Running { get; private set; }
    static long Me => (long)MonsterMode.MyId;
    float Left => Mathf.Max(0f, ends - Time.time);
    Player Find(long who) => players.Find(p => p.Who == who);
    public string State => $"{phase} left {Left:0.0} level {level} turn {turn} {(says ? "simon" : "trick")} {string.Join(",", steps)}{(didMove ? " done" : "")} out {string.Join(",", players.Where(p => p.Out).Select(p => p.Who))} of {players.Count} pad {PadAt(eyes.position)}";

    void Awake()
    {
        if (room != null) room.SetActive(false);
        sound = gameObject.AddComponent<AudioSource>();
        beep = ProceduralSounds.Beep();
        chime = ProceduralSounds.Chime();
        wrong = ProceduralSounds.Sting();
        faceSize = System.Array.ConvertAll(face, f => f.localScale);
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
        if (!game.IsDown) PutIn();
    }

    public void PutIn()
    {
        bool isOut = Find(Me) is Player me && me.Out;
        if (isOut) HorrorGame.MovePlayer(gallery.position + new Vector3(0f, 0.05f, ((Coop.Seat % 5) - 2) * 1.1f));
        else HorrorGame.MovePlayer(room.transform.position + new Vector3(0f, 0.08f, -3.1f) + HorrorGame.SeatAt(0.9f, -0.75f));
        rig = FindAnyObjectByType<XROrigin>();
        rig.MatchOriginUpCameraForward(Vector3.up, isOut ? Vector3.right : Vector3.forward);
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

    void Tick()
    {
        bool changed = Sync();
        switch (phase)
        {
            case Phase.Picking:
                int[] votes = Votes().ToArray();
                bool all = votes.Length >= Coop.PlayersHere && votes.All(v => v >= 0);
                if (shownPhase != Phase.Picking) { Go(Phase.Picking, PickSeconds); changed = true; }
                else if (all && !voted)
                {
                    voted = true;
                    ends = Mathf.Min(ends, Time.time + HurrySeconds);
                    changed = true;
                }
                else if (!all && voted)
                {
                    voted = false;
                    ends = Time.time + PickSeconds; // someone stepped off again
                    changed = true;
                }
                else if (Left <= 0f)
                {
                    int[] counts = Enumerable.Range(0, 4).Select(i => votes.Count(v => v == i)).ToArray();
                    if (counts.Max() == 0) ends = Time.time + PickSeconds;
                    else
                    {
                        int[] best = Enumerable.Range(0, 4).Where(i => counts[i] == counts.Max()).ToArray();
                        level = (byte)best[Random.Range(0, best.Length)];
                        number++;
                        turn = 0;
                        lastPad = -1;
                        foreach (Player player in players) player.Out = false;
                        Go(Phase.Ready, ReadySeconds);
                    }
                    changed = true;
                }
                break;
            case Phase.Ready:
                if (Left > 0f) break;
                NextOrder();
                changed = true;
                break;
            case Phase.Order:
                if (Left > 0f) break;
                Go(Phase.Judging, JudgeSeconds);
                changed = true;
                break;
            case Phase.Judging:
                if (Left > 0f) break;
                int still = players.Count(p => !p.Out);
                if (still == 0 || still == 1 && hadMany || turn >= Turns[level]) Go(Phase.Results, ResultSeconds);
                else NextOrder();
                changed = true;
                break;
            case Phase.Results:
                if (Left > 0f) break;
                voted = false;
                foreach (Player player in players) player.Out = false;
                Go(Phase.Picking, PickSeconds);
                changed = true;
                break;
        }
        if (changed) Tell();
    }

    bool hadMany;

    bool Sync()
    {
        List<long> here = alone ? new List<long> { Me } : Coop.PlayerIds.ToList();
        bool changed = players.RemoveAll(p => !here.Contains(p.Who)) > 0;
        foreach (long who in here)
        {
            if (Find(who) != null) continue;
            players.Add(new Player { Who = who, Out = phase != Phase.Picking }); // whoever comes in later watches first
            changed = true;
        }
        if (phase == Phase.Ready) hadMany = players.Count(p => !p.Out) > 1;
        return changed;
    }

    void NextOrder()
    {
        turn++;
        says = Random.value >= Tricks[level] || turn == 1;
        int count = !says ? 1 : level == 2 && Random.value < 0.4f ? 2 : level == 3 ? Random.Range(1, 4) : 1;
        steps.Clear();
        if (turn > 1 && Random.value < MoveShare)
        {
            int move;
            do move = Random.Range(0, Moves.Length); while (move == lastMove);
            lastMove = move;
            steps.Add((byte)(FirstMove + move));
            Go(Phase.Order, Seconds[level] + (move == Turn ? 2f : 1f) * MoveSeconds);
            return;
        }
        lastMove = -1;
        for (int i = 0; i < count; i++)
        {
            int next;
            do next = Random.Range(0, 4); while (next == (i == 0 ? lastPad : steps[i - 1]));
            steps.Add((byte)next);
        }
        if (says) lastPad = steps[count - 1];
        Go(Phase.Order, Seconds[level] + MoreSeconds[level] * (count - 1));
    }

    void Go(Phase to, float seconds)
    {
        phase = to;
        ends = Time.time + seconds;
    }

    void Tell()
    {
        if (!alone) Coop.TellSimon();
        Changed();
    }

    /// <summary>The host: someone's game says they made a mistake.</summary>
    public void Fell(long who, byte round, byte when)
    {
        Player player = Find(who);
        if (!Running || player == null || player.Out || round != number || when != turn || phase != Phase.Order && phase != Phase.Judging) return;
        player.Out = true;
        Tell();
    }

    // ---------- What goes to everyone ----------

    public void Write(BinaryWriter w)
    {
        w.Write((byte)phase);
        w.Write(number);
        w.Write(turn);
        w.Write(level);
        w.Write(says);
        w.Write((byte)steps.Count);
        foreach (byte step in steps) w.Write(step);
        w.Write(Left);
        w.Write((byte)players.Count);
        foreach (Player player in players)
        {
            w.Write(player.Who);
            w.Write(player.Out);
        }
    }

    public void Read(BinaryReader r)
    {
        if (room == null) return;
        phase = (Phase)Mathf.Min(r.ReadByte(), (byte)Phase.Results);
        number = r.ReadByte();
        turn = r.ReadByte();
        level = (byte)Mathf.Min(r.ReadByte(), Levels.Length - 1);
        says = r.ReadBoolean();
        steps.Clear();
        for (int i = Mathf.Min(r.ReadByte(), 4); i > 0; i--) steps.Add((byte)Mathf.Min(r.ReadByte(), FirstMove + Moves.Length - 1));
        ends = Time.time + Mathf.Clamp(r.ReadSingle(), 0f, 60f);
        players.Clear();
        for (int i = Mathf.Min(r.ReadByte(), 32); i > 0; i--) players.Add(new Player { Who = r.ReadInt64(), Out = r.ReadBoolean() });
        Open();
        Changed();
    }

    // ---------- Everyone ----------

    void Changed()
    {
        bool isNew = phase != shownPhase || number != shownNumber || turn != shownTurn;
        shownPhase = phase;
        shownNumber = number;
        shownTurn = turn;
        nextWords = 0f;
        bool isOut = Find(Me) is Player me && me.Out;
        if (isOut != wasOut)
        {
            wasOut = isOut;
            if (!game.IsDown) PutIn();
            if (isOut && phase != Phase.Results)
            {
                sound.PlayOneShot(wrong, 0.6f);
                game.Tell(turn == 0 || !judged ? "YOU ARE IN THE NEXT ROUND\nWatch from here" : $"YOU ARE OUT\n{Why()}\n{PlayerProgress.Award(4 + turn * (level + 1) * 2)}");
            }
        }
        if (!isNew) return;
        switch (phase)
        {
            case Phase.Picking:
                game.Tell("SIMON SAYS\nStand on a number to pick how hard it is");
                break;
            case Phase.Ready:
                sound.PlayOneShot(chime);
                judged = false;
                game.Tell($"{Levels[level]}\nOnly do it when SIMON SAYS so");
                break;
            case Phase.Order:
                orderCame = Time.time;
                talkUntil = Time.time + 0.9f;
                stepAt = 0;
                judged = passed = false;
                padAtStart = PadAt(eyes.position);
                didMove = false;
                moveHeld = 0f;
                startWay = Vector3.ProjectOnPlane(eyes.forward, Vector3.up);
                startedSo = IsMove && Doing(steps[0] - FirstMove);
                sound.PlayOneShot(beep);
                break;
            case Phase.Judging:
                Judge();
                break;
            case Phase.Results:
                bool won = !isOut && Find(Me) != null;
                if (won) sound.PlayOneShot(chime);
                game.Tell(won ? $"YOU WIN\n{Levels[level]}\n{PlayerProgress.Award(WinXp[level] + turn * (level + 1) * 2)}" : Winners());
                break;
        }
    }

    string Why() => says ? IsMove ? $"You had to {Moves[steps[0] - FirstMove].ToLower()}" : steps.Count == 1 ? $"You had to be on {steps[0] + 1}" : $"It was {string.Join(", then ", steps.Select(s => s + 1))}" : "Simon didn't say so";

    string Winners()
    {
        long[] left = players.Where(p => !p.Out).Select(p => p.Who).ToArray();
        return left.Length == 0 ? "NOBODY WINS" : $"{string.Join(" and ", left.Select(Name))} {(left.Length == 1 && left[0] != Me ? "WINS" : "WIN")}";
    }

    static string Name(long who) => who == Me ? "YOU" : Coop.NameOf((ulong)who).ToUpper();

    int PadAt(Vector3 head)
    {
        for (int i = 0; i < pads.Length; i++)
        {
            Vector3 gap = head - pads[i].position;
            if (Mathf.Abs(gap.x) < PadSize / 2f + 0.05f && Mathf.Abs(gap.z) < PadSize / 2f + 0.05f) return i;
        }
        return -1;
    }

    IEnumerable<int> Votes()
    {
        yield return PadAt(eyes.position);
        foreach (RemotePlayer other in Coop.Others) yield return PadAt(other.Head.position);
    }

    /// <summary>Time is up. Every player's own game knows best where they stood.</summary>
    void Judge()
    {
        if (judged) return;
        judged = true;
        if (!(Find(Me) is Player me) || me.Out || steps.Count == 0) return;
        Follow();
        int pad = PadAt(eyes.position);
        passed = IsMove ? didMove == says : says ? stepAt >= steps.Count && pad == steps[steps.Count - 1] : pad != steps[0] || padAtStart == steps[0];
        if (passed) InputDevices.GetDeviceAtXRNode(XRNode.LeftHand).SendHapticImpulse(0, 0.3f, 0.08f);
        else if (Coop.IsGuest) Coop.SendSimonOut(number, turn);
        else Fell(Me, number, turn);
    }

    /// <summary>The numbers have to be visited one after the other.</summary>
    void Follow()
    {
        if (IsMove) FollowMove();
        else if (says && stepAt < steps.Count && PadAt(eyes.position) == steps[stepAt]) stepAt++;
    }

    bool IsMove => steps.Count > 0 && steps[0] >= FirstMove;

    /// <summary>A move counts once it is held for a moment. A hand that was still up from before is no mistake.</summary>
    void FollowMove()
    {
        bool now = Doing(steps[0] - FirstMove);
        moveHeld = now ? moveHeld + Time.deltaTime : 0f;
        if (!now) startedSo = false;
        if (didMove || startedSo && !says || moveHeld < (says ? 0.12f : 0.3f)) return;
        didMove = true;
        if (!says) return;
        sound.PlayOneShot(beep, 0.6f);
        foreach (XRNode node in new[] { XRNode.LeftHand, XRNode.RightHand }) InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0, 0.3f, 0.08f);
    }

    float HeadHeight => rig == null ? 0f : rig.transform.InverseTransformPoint(eyes.position).y;

    bool Doing(int move)
    {
        // The controllers themselves, because the hands of the game can reach further.
        Vector3 head = eyes.position, left = CoopLevel.Current.LeftHand.parent.position, right = CoopLevel.Current.RightHand.parent.position;
        bool leftUp = left.y > head.y + 0.05f, rightUp = right.y > head.y + 0.05f;
        Vector3 apart = right - left, middle = head - eyes.forward * 0.08f;
        switch (move)
        {
            case 0: return leftUp && !rightUp;
            case 1: return rightUp && !leftUp;
            case 2: return leftUp && rightUp;
            case Duck: return HeadHeight < tall - 0.3f;
            case 4: return Mathf.Min((left - middle).magnitude, (right - middle).magnitude) < 0.27f;
            case 5: return apart.magnitude < 0.2f;
            case 6: return new Vector2(apart.x, apart.z).magnitude > 1.05f && Mathf.Min(left.y, right.y) > head.y - 0.6f;
            case 7: return eyes.forward.y > 0.6f;
            default: return Vector3.Angle(startWay, Vector3.ProjectOnPlane(eyes.forward, Vector3.up)) > 125f;
        }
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
            if (Coop.IsHost && !Coop.InSimon && !leaving) Coop.ChangeMap(GameMap.Current);
            leaving = true;
            return;
        }
        // How tall they are, sitting or standing. It slowly forgets, for whoever sits down in between.
        tall = Mathf.Max(HeadHeight, tall - 0.03f * Time.deltaTime);
        if (phase == Phase.Order)
        {
            if (Left > 0f) Follow();
            else Judge();
        }
        Look();
        if (Time.time < nextWords) return;
        nextWords = Time.time + 0.1f;
        string words = Words();
        foreach (TextMesh board in boards) board.text = words;
    }

    void Look()
    {
        bool talks = Time.time < talkUntil;
        float blink = Time.time % 4.3f < 0.12f ? 0.1f : 1f;
        for (int i = 0; i < face.Length; i++)
        {
            float tall = i < 2 ? blink : talks ? 1.6f + 1.4f * Mathf.Sin(Time.time * 34f) : 0.5f;
            face[i].localScale = Vector3.Scale(faceSize[i], new Vector3(1f, tall, 1f));
        }
    }

    string Words()
    {
        int seconds = Mathf.CeilToInt(Left);
        switch (phase)
        {
            case Phase.Picking:
                int[] votes = Votes().ToArray();
                string list = "";
                for (int i = 0; i < 4; i++)
                {
                    int count = votes.Count(v => v == i);
                    list += $"\n{i + 1}  {Levels[i]}{(count > 0 ? $"   ({count})" : "")}";
                }
                return $"HOW HARD?  STAND ON A NUMBER\n<size=52>{list.TrimStart('\n')}</size>\n{(voted ? seconds.ToString() : " ")}";
            case Phase.Ready:
                return $"{Levels[level]}\n<size=46>If SIMON SAYS it, do it. If not, don't</size>\n<size=120>{seconds}</size>";
            case Phase.Order:
                bool gone = level == 3 && Time.time > orderCame + 0.7f + 0.35f * steps.Count;
                string order = steps.Count == 0 ? "" : IsMove ? Moves[steps[0] - FirstMove] : steps.Count == 1 ? $"STAND ON {steps[0] + 1}" : string.Join(", THEN ", steps.Select(s => s + 1));
                return gone ? $"<size=120>?</size>\n{Left:0.0}" : $"{(says ? "SIMON SAYS\n" : "")}<size=92>{order}</size>\n{Left:0.0}";
            case Phase.Judging:
                int still = players.Count(p => !p.Out);
                return $"{(!says ? "SIMON DIDN'T SAY SO" : IsMove ? $"IT WAS: {Moves[steps[0] - FirstMove]}" : steps.Count == 1 ? $"IT WAS {steps[0] + 1}" : $"IT WAS {string.Join(", ", steps.Select(s => s + 1))}")}\n<size=46>Turn {turn} of {Turns[level]}   {(players.Count > 1 ? $"{still} of {players.Count} still in" : "")}</size>";
            default:
                return $"{Winners()}\n<size=46>{Levels[level]}   {turn} of {Turns[level]} turns</size>";
        }
    }
}
