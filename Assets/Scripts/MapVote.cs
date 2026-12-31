using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// The white pillow room before a Be the Monster round. Everyone stands on the gray platform of the map they want.
/// The map with the most votes is loaded, and whoever asked for the round is the monster there.
/// With friends the host decides, and tells everyone when it starts, how it ended, or that it was called off.
/// </summary>
public class MapVote : MonoBehaviour
{
    public const float Seconds = 30f;
    /// <summary>Stands for a player who is drawn when the vote ends, as in a Be the Monster server.</summary>
    public const long Anyone = long.MaxValue;
    const float HurrySeconds = 5f; // once everyone has picked
    const float ResultSeconds = 3.5f, WaySeconds = 20f;

    [SerializeField] HorrorGame game;
    [SerializeField] MonsterMode monster;
    [Tooltip("Switched off until there is a vote.")]
    [SerializeField] GameObject room;
    [SerializeField] Transform eyes;
    [Tooltip("One for each map, in the order of GameMap.Names.")]
    [SerializeField] Transform[] platforms;
    [SerializeField] TextMesh[] signs;
    [Tooltip("For the second vote, in the order of Coop.Way.")]
    [SerializeField] Transform[] ways;
    [SerializeField] TextMesh[] waySigns;
    [SerializeField] TextMesh board;
    [SerializeField] float platformSize = 1.5f;
    [SerializeField] Color light = new Color(0.72f, 0.72f, 0.74f);

    static Coop.Way wayNext;
    static bool monsterNext; // alone: the player starts the next level as the monster

    /// <summary>Alone: a round ended, so the next level starts with a vote.</summary>
    public static bool VoteNext;

    AudioSource sound;
    AudioClip chime;
    Color normalAmbient, signColour;
    float ends, loadAt, hurryEnds = float.PositiveInfinity, notBefore;
    int winner = -1, way = -1, stage, shownSeconds = -1;
    /// <summary>0 while the map is chosen, 1 for the monsters.</summary>
    public int Stage => stage;
    public int WayWon => way;

    public bool Running { get; private set; }
    /// <summary>Who will be the monster.</summary>
    public long Asker { get; private set; } = -1;
    public int Winner => winner;
    public float Left => Mathf.Max(0f, Mathf.Min(ends, hurryEnds) - Time.time);

    /// <summary>Nothing hunts anyone in the pillow room. It is far away from every map.</summary>
    public static bool IsInRoom(Vector3 point) => point.z < -130f;

    void Awake()
    {
        room.SetActive(false);
        signColour = signs[0].color;
        sound = gameObject.AddComponent<AudioSource>();
        chime = ProceduralSounds.Chime();
    }

    // ---------- Starting and stopping ----------

    public void Open(long asker, float seconds = Seconds)
    {
        if (Running || game.IsOver) return;
        Running = true;
        Asker = asker;
        winner = way = -1;
        shownSeconds = -1;
        notBefore = 0f;
        ShowSide(0);
        ends = Time.time + seconds;
        hurryEnds = float.PositiveInfinity;
        room.SetActive(true);
        Physics.SyncTransforms();
        normalAmbient = RenderSettings.ambientLight;
        RenderSettings.ambientLight = light;
        RenderSettings.fog = false;
        if (!game.IsDown) PutIn(); // someone who was caught wakes up here instead
        game.Tell("VOTE FOR A MAP\nStand on a gray platform");
    }

    /// <summary>Puts this player in the room, a step apart from their friends and facing the platforms.</summary>
    public void PutIn()
    {
        HorrorGame.MovePlayer(room.transform.position + new Vector3(0f, 0.05f, -2.4f) + HorrorGame.SeatAt(1.3f, 1.2f));
        FindAnyObjectByType<XROrigin>().MatchOriginUpCameraForward(Vector3.up, Vector3.forward);
    }

    public void Cancel()
    {
        if (!Running) return;
        Running = false;
        Asker = -1;
        RenderSettings.ambientLight = normalAmbient;
        RenderSettings.fog = true;
        if (!game.IsDown) game.GoToStart();
        room.SetActive(false);
        game.Tell("The vote was called off");
    }

    // ---------- Voting: first for a map, then for how many monsters ----------

    Transform[] Pads => stage == 0 ? platforms : ways;
    TextMesh[] Words => stage == 0 ? signs : waySigns;

    /// <summary>The platform someone stands on, or -1.</summary>
    int VoteAt(Vector3 head)
    {
        for (int i = 0; i < Pads.Length; i++)
        {
            Vector3 gap = head - Pads[i].position;
            if (Mathf.Abs(gap.x) < platformSize / 2f && Mathf.Abs(gap.z) < platformSize / 2f) return CanPick(i) ? i : -1;
        }
        return -1;
    }

    bool CanPick(int choice) => stage == 0 || choice != (int)Coop.Way.Two || Coop.PlayersHere >= Coop.ForTwo;

    IEnumerable<int> Votes()
    {
        yield return game.IsDown ? -1 : VoteAt(eyes.position);
        foreach (RemotePlayer other in Coop.Others) yield return other.IsDown ? -1 : VoteAt(other.Head.position);
    }

    void Update()
    {
        if (monsterNext) // not in Start, because the rest of the level has to be ready
        {
            monsterNext = false;
            if (!Coop.Online) monster.Changed(0, -1, wayNext);
        }
        if (VoteNext && !game.IsOver) // the level that just ended leaves it for the next one
        {
            VoteNext = false;
            if (!Coop.Online) Open(0);
        }
        if (!Running) return;
        if (Result >= 0)
        {
            if (Coop.IsGuest || Time.time < loadAt) return;
            if (stage == 0)
            {
                SecondVote(WaySeconds);
                Coop.TellVote();
                return;
            }
            Running = false;
            if (Coop.IsHost) Coop.StartMonsterRound(winner, Asker, (Coop.Way)way);
            else
            {
                monsterNext = true;
                wayNext = (Coop.Way)way;
                GameMap.Load(winner);
            }
            return;
        }

        int[] votes = Votes().ToArray();
        bool waiting = Asker == Anyone && Coop.PlayersHere < 2; // nobody to hunt yet
        if (waiting) ends = Time.time + Seconds;
        if (waiting || votes.Length < Coop.PlayersHere || votes.Any(v => v < 0)) hurryEnds = float.PositiveInfinity; // or someone stepped off again, or is still loading
        else if (float.IsInfinity(hurryEnds)) hurryEnds = Mathf.Max(Time.time + HurrySeconds, notBefore);
        var counts = new int[Pads.Length];
        foreach (int vote in votes) if (vote >= 0) counts[vote]++;
        for (int i = 0; i < counts.Length; i++)
        {
            string voted = $"\n<size=100>{counts[i]}</size> {(counts[i] == 1 ? "vote" : "votes")}";
            Words[i].text = (stage == 0 ? SignFor(i) : $"{WayNames[i]}\n<size=40>{(CanPick(i) ? WayHints[i] : "needs 4 players")}</size>") + voted;
            Words[i].color = i == votes[0] ? new Color(0.02f, 0.4f, 0.1f) : signColour;
        }
        int seconds = waiting ? -2 : Mathf.CeilToInt(Left);
        if (seconds != shownSeconds)
        {
            shownSeconds = seconds;
            board.text = waiting ? "WAITING FOR PLAYERS\n<size=44>The vote starts when someone joins</size>" : $"{(stage == 0 ? "VOTE FOR A MAP" : "HOW MANY MONSTERS?")}\n<size=44>Stand on a gray platform</size>\n<size=110>{seconds}</size>";
        }
        if (Coop.IsGuest || Left > 0f) return;

        // A tie is settled by chance, and so is a vote nobody took part in. Nobody asked for a second monster then.
        if (stage == 1 && Asker == Anyone) Asker = Coop.DrawMonster();
        int most = counts.Max();
        int[] best = Enumerable.Range(0, counts.Length).Where(i => counts[i] == most && CanPick(i)).ToArray();
        int won = stage == 1 && most == 0 ? 0 : best[Random.Range(0, best.Length)];
        if (stage == 0) ShowWinner(won);
        else ShowWay(won);
        Coop.TellVote();
    }

    int Result => stage == 0 ? winner : way;

    static readonly string[] WayNames = { "1 MONSTER", "2 MONSTERS", "SHAPESHIFTER" };
    static readonly string[] WayHints = { "everyone against one", "they hunt together", "looks like one of you" };

    static string SignFor(int map) => map == 0 ? $"{GameMap.Names[0].ToUpper()}\n<size=40>the normal map</size>" : $"{GameMap.Names[map].ToUpper()}\n<size=40> </size>";

    void ShowWinner(int map)
    {
        winner = map;
        loadAt = Time.time + ResultSeconds;
        sound.PlayOneShot(chime);
        board.text = $"{GameMap.Names[map].ToUpper()} WINS\n<size=44>Now vote for the monsters</size>";
        game.Tell($"{GameMap.Names[map].ToUpper()} WINS");
    }

    /// <summary>The map is chosen. Three other platforms take the place of those of the maps.</summary>
    void SecondVote(float seconds)
    {
        ShowSide(1);
        way = -1;
        shownSeconds = -1;
        ends = Time.time + seconds;
        notBefore = Time.time + 8f;
        hurryEnds = float.PositiveInfinity;
        if (!game.IsDown && !game.IsOver) game.Tell("HOW MANY MONSTERS?\nStand on a gray platform");
    }

    void ShowSide(int now)
    {
        stage = now;
        for (int i = 0; i < platforms.Length; i++) { platforms[i].gameObject.SetActive(now == 0); signs[i].gameObject.SetActive(now == 0); }
        for (int i = 0; i < ways.Length; i++) { ways[i].gameObject.SetActive(now == 1); waySigns[i].gameObject.SetActive(now == 1); }
    }

    void ShowWay(int won)
    {
        way = won;
        loadAt = Time.time + ResultSeconds;
        sound.PlayOneShot(chime);
        bool me = Asker == (long)MonsterMode.MyId;
        string who = won == (int)Coop.Way.Shapeshifter ? me ? "You are the shapeshifter. Tell nobody" : "It looks like one of you"
            : me ? "You are the monster" : won == (int)Coop.Way.Two ? $"{Coop.NameOf((ulong)Asker)} is one of them" : $"{Coop.NameOf((ulong)Asker)} is the monster";
        board.text = won == (int)Coop.Way.Shapeshifter ? $"{WayNames[won]}\n<size=44>It looks like one of you</size>" : $"{WayNames[won]}\n<size=44>{who}</size>"; // others can read the board
        game.Tell($"{WayNames[won]}\n{who}");
    }

    // ---------- With friends ----------

    public void Write(BinaryWriter w)
    {
        w.Write(Running ? Asker : -1L);
        w.Write(Left);
        w.Write((sbyte)winner);
        w.Write((byte)stage);
        w.Write((sbyte)way);
    }

    /// <summary>What the host said about the vote.</summary>
    public void Read(BinaryReader r)
    {
        long asker = r.ReadInt64();
        float left = Mathf.Clamp(r.ReadSingle(), 0f, Seconds);
        int won = r.ReadSByte(), side = r.ReadByte(), monsters = r.ReadSByte();
        if (asker < 0)
        {
            Cancel();
            return;
        }
        Open(asker, left);
        Asker = asker;
        ends = Time.time + left;
        if (!Running || won < 0 || won >= platforms.Length) return;
        if (winner != won)
        {
            if (side == 0) ShowWinner(won);
            else winner = won;
        }
        if (side == 0) return;
        if (stage == 0) SecondVote(left);
        if (monsters >= 0 && monsters < ways.Length && way < 0) ShowWay(monsters);
    }
}
