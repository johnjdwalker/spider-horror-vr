using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Playing together. One player starts a lobby and gets a four digit code, up to nine friends join with it.
/// A public server is a lobby that everyone's game lists, so anybody can join it without the code.
/// The host's game moves the spider. Everyone sends where their head and hands are, and what they took or hold.
/// It outlives the level, which reloads for each round.
/// </summary>
public class Coop : MonoBehaviour
{
    const int MaxPlayers = 10;
    const string Channel = "horror";
    const string BannedKey = "banned.players", RolesKey = "roles.", MineKey = "my.role";
    const float SendEvery = 1f / 20f, SendEveryInCrowd = 1f / 13f; // the host sends everyone to everyone
    const int Crowd = 6;
    const int GiveUpAfter = 45; // seconds
    // No lobby is private to the service, because a private one may not let a friend who left come back.
    // The game only lists the ones that carry the public mark.
    // Goes up when the level or the messages change, so that two different versions of the game can't end up in one lobby.
    const int Rules = 12;
    const string PublicMark = "public", MapMark = "map", ModeMark = "mode";
    const int MostListed = 8;
    const string Region = "us-central1"; // left out, every region gets measured first, which took a minute

    enum Say : byte { Pose, Spider, Welcome, Taken, Caught, Escaped, Mod, Ban, Banned, Left, GiveRole, Roles, Voice, Monster, Rip, Map, Vote, Roulette, Shoot, Break, Lever, MonsterWon, Bite, Expose, Race, Finish, Simon, SimonOut, MyRole, Night, NightDo, Saved, Door, Island, Beasts, Block, SurvivalHit, SurvivalKill, SurvivalHurt, OwnerShot }
    /// <summary>What a lobby is for. All but the first two play their own rounds and pick their own place.</summary>
    public enum Kind { Normal, Monsters, Roulette, Sandbox, SimonSays, Racing, NightGuard, Survival }
    /// <summary>What a player may do. Each one can do everything the ones before it can.</summary>
    public enum Role : byte { Player, Moderator, CoOwner, Owner }
    public enum Mod : byte { Freeze, SpiderSize, BanSpider, Vanish, Return, BanGhost, VanishGhost, ReturnGhost, BanChaser, VanishChaser, ReturnChaser, BanMannequin, VanishMannequin, ReturnMannequin }

    static Coop instance;

    readonly Dictionary<ulong, RemotePlayer> others = new Dictionary<ulong, RemotePlayer>();
    readonly Dictionary<ulong, Role> roles = new Dictionary<ulong, Role>(); // given by the owner. The host decides, and tells everyone
    ISession session;
    NetworkManager network;
    CoopLevel level;
    float nextSend;
    byte round;
    long second = -1; // the other one, when two play the monster
    /// <summary>How a Be the Monster round is played.</summary>
    public enum Way : byte { One, Two, Shapeshifter }
    /// <summary>Two monsters need more than three players.</summary>
    public const int ForTwo = 4;
    Way way, wayNext;
    long monster = -1, monsterNext = -1, lastMonster = -1; // the second one is who will be it once the map they voted for has loaded
    bool keepVoting; // the host's: friends are playing Be the Monster, so a round is followed by the next vote
    readonly HashSet<long> caught = new HashSet<long>(); // the host's: who lost their head in this round
    float wonAt = -1f;
    readonly HashSet<ulong> muted = new HashSet<ulong>(); // only for this player, and only until they leave the lobby
    bool leaving, betweenRounds;
    int attempt; // goes up when a try to connect starts or is given up
    readonly List<(ulong from, byte[] message)> waiting = new List<(ulong, byte[])>();

    public static string Status { get; private set; } = "";
    public static string Code { get; private set; } = "";
    public static bool Busy { get; private set; }
    /// <summary>The lobby this player is in is a public server.</summary>
    public static bool IsPublic { get; private set; }
    /// <summary>In a server where every round is Be the Monster: vote, play, and back to the padded room.</summary>
    public static bool InMonsterServer => Playing == Kind.Monsters;
    public static bool InRoulette => Playing == Kind.Roulette;
    public static bool InSandbox => Playing == Kind.Sandbox;
    public static bool InSimon => Playing == Kind.SimonSays;
    public static bool InNight => Playing == Kind.NightGuard;
    public static bool InSurvival => Playing == Kind.Survival;
    public static bool InRace => Playing == Kind.Racing;
    public static bool HasOwnMode => Playing != Kind.Normal;
    static Kind Playing { get; set; }
    /// <summary>The public servers with room, as of the last look.</summary>
    public static IReadOnlyList<ISessionInfo> Servers { get; private set; } = new List<ISessionInfo>();
    public static bool Online => instance != null && instance.network != null && instance.network.IsListening && instance.session != null;
    /// <summary>In someone else's lobby: their game moves the spider.</summary>
    public static bool IsGuest => Online && !instance.network.IsHost;
    public static bool IsHost => Online && instance.network.IsHost;
    public static IEnumerable<RemotePlayer> Others => instance == null ? Enumerable.Empty<RemotePlayer>() : instance.others.Values.Where(p => p != null);
    public static int PlayerCount => Online ? 1 + instance.others.Count : 1;
    /// <summary>0 for the host, then 1, 2, 3 in the order people joined.</summary>
    public static int Seat => Online ? (int)(instance.network.LocalClientId % (ulong)Size) : 0;
    /// <summary>How many people fit in this lobby.</summary>
    public static int Size => Online ? instance.session.MaxPlayers : MaxPlayers;
    /// <summary>Everyone who is connected, also those whose level is still loading. Only the host knows about those.</summary>
    public static int PlayersHere => IsHost ? instance.network.ConnectedClientsIds.Count : PlayerCount;

    public static ulong LocalId => Online ? instance.network.LocalClientId : 0;
    /// <summary>Who is the monster in this lobby, or -1.</summary>
    public static long MonsterId => instance == null ? -1 : instance.monster;
    /// <summary>The other monster in a round with two, or -1.</summary>
    public static long SecondMonster => instance == null ? -1 : instance.second;
    public static bool IsMonster(long who) => who >= 0 && instance != null && (who == instance.monster || who == instance.second);

    /// <summary>What this player may do right now.</summary>
    public static Role MyRole => PlayerMenu.IsOwner ? Role.Owner : (Role)Mathf.Max(Kept, 0);
    /// <summary>The role the owner gave this player, or -1 if they never got one. It stays on their headset until the owner changes it.</summary>
    static int Kept => kept ??= Mathf.Clamp(PlayerPrefs.GetInt(MineKey, -1), -1, (int)Role.CoOwner);
    static int? kept;
    public static Role RoleOf(RemotePlayer player) => player.IsOwner ? Role.Owner : instance.GivenRole(player.Id);
    /// <summary>The host is player 1.</summary>
    public static string NameOf(ulong id) => $"Player {id + 1}";
    public static string RoleName(Role role) => role == Role.CoOwner ? "CO-OWNER" : role.ToString().ToUpper();
    Role GivenRole(ulong who) => roles.TryGetValue(who, out Role role) ? role : Role.Player;

    static Coop Get()
    {
        if (instance == null) instance = new GameObject("Coop").AddComponent<Coop>();
        return instance;
    }

    void Awake() => DontDestroyOnLoad(gameObject);

    // ---------- Starting, joining and leaving ----------

    public static void StartLobby(bool open = false, Kind kind = Kind.Normal) => Get().Run((me, mine) => me.Make(open, kind, mine));

    async Task Make(bool open, Kind kind, int mine, string wanted = null)
    {
        // Another lobby may already have the number, so try a few.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            string code = attempt == 0 && wanted != null ? wanted : NewCode();
            var options = new SessionOptions { MaxPlayers = MaxPlayers, IsPrivate = false, Name = "Horror" };
            if (open)
            {
                options.SessionProperties[PublicMark] = new SessionProperty(Rules.ToString(), VisibilityPropertyOptions.Public, PropertyIndex.String1);
                options.SessionProperties[MapMark] = new SessionProperty(GameMap.Current.ToString());
                if (kind != Kind.Normal) options.SessionProperties[ModeMark] = new SessionProperty(kind.ToString());
            }
            ISession made = await MultiplayerService.Instance.CreateOrJoinSessionAsync(IdFor(code), options.WithRelayNetwork(Region).WithPlayerMapping());
            if (!made.IsHost)
            {
                await made.LeaveAsync();
                continue;
            }
            if (await Joined(made, code, mine)) Status = open ? "Your server is open. Anyone can join and hear you.\nIt closes when you leave." : "Tell your friends the code";
            return;
        }
        Status = "Could not find a free code, try again";
    }

    static string NewCode() => UnityEngine.Random.Range(1000, 10000).ToString();

    public static void Join(string code) => Get().Run(async (me, mine) =>
    {
        ISession found = await MultiplayerService.Instance.JoinSessionByIdAsync(IdFor(code), new JoinSessionOptions().WithPlayerMapping());
        if (await me.Joined(found, code, mine)) Status = IsPublic ? InPublic : "You are in";
    });

    // ---------- Public servers ----------

    const string InPublic = "You are in. Everyone here can hear you.\nYou can mute people in this menu.";

    public static string NameOf(ISessionInfo server)
    {
        int map = server.Properties != null && server.Properties.TryGetValue(MapMark, out SessionProperty mark) && int.TryParse(mark.Value, out int number) ? number : 0;
        Kind kind = KindOf(server.Properties);
        return $"{(kind != Kind.Normal ? Title(kind) : GameMap.Names[Mathf.Clamp(map, 0, GameMap.Names.Length - 1)])} {CodeOf(server)}    {server.MaxPlayers - server.AvailableSlots} of {server.MaxPlayers} players";
    }

    public static string Title(Kind kind) => kind switch
    {
        Kind.Monsters => "Be the Monster",
        Kind.Roulette => "Roulette",
        Kind.Sandbox => "Sandbox",
        Kind.SimonSays => "Simon Says",
        Kind.Racing => "Racing",
        Kind.NightGuard => "Night Guard",
        Kind.Survival => "Survival",
        _ => "Normal",
    };

    static Kind KindOf(IReadOnlyDictionary<string, SessionProperty> marks) =>
        marks != null && marks.TryGetValue(ModeMark, out SessionProperty mark) && Enum.TryParse(mark.Value, out Kind kind) ? kind : Kind.Normal;
    static string CodeOf(ISessionInfo server) => server.Id.Substring(server.Id.LastIndexOf('-') + 1);

    /// <summary>Looks for public servers. The menu shows what it finds.</summary>
    public static void FindServers() => Get().Run(async (me, mine) =>
    {
        Status = "Looking...";
        await FillServers();
        if (mine == me.attempt) Status = Servers.Count == 0 ? "No public servers right now.\nOpen one, and others can join you." : "";
    });

    static async Task<List<ISessionInfo>> FillServers()
    {
        var wanted = new QuerySessionsOptions { Count = 25 };
        wanted.FilterOptions.Add(new FilterOption(FilterField.StringIndex1, Rules.ToString(), FilterOperation.Equal));
        wanted.FilterOptions.Add(new FilterOption(FilterField.AvailableSlots, "0", FilterOperation.Greater));
        QuerySessionsResults found = await MultiplayerService.Instance.QuerySessionsAsync(wanted);
        // The ones with the most people first, because that is where the fun is.
        var open = found.Sessions.Where(s => s.AvailableSlots > 0 && s.Id.StartsWith(IdFor(""))).OrderByDescending(s => s.MaxPlayers - s.AvailableSlots).ToList();
        Servers = open.Take(MostListed).ToList();
        return open;
    }

    public static void JoinServer(ISessionInfo server) => Join(CodeOf(server));

    /// <summary>Into any public server of that kind with room, or a new one if there is none.</summary>
    public static void JoinAnyServer(Kind kind = Kind.Normal) => Get().Run(async (me, mine) =>
    {
        if (!await me.JoinOpen(kind, mine) && mine == me.attempt) await me.Make(true, kind, mine);
    });

    /// <summary>False if there is no server of that kind with room.</summary>
    async Task<bool> JoinOpen(Kind kind, int mine)
    {
        List<ISessionInfo> open = await FillServers();
        foreach (ISessionInfo server in open.Where(s => KindOf(s.Properties) == kind).Take(3))
        {
            if (mine != attempt) return true;
            try
            {
                ISession found = await MultiplayerService.Instance.JoinSessionByIdAsync(server.Id, new JoinSessionOptions().WithPlayerMapping());
                if (await Joined(found, CodeOf(server), mine)) Status = InPublic;
                return true;
            }
            catch (SessionException gone) when (gone.Error != SessionError.RateLimitExceeded)
            {
                Debug.Log($"[Horror] Server {CodeOf(server)} can't be joined: {gone.Error}"); // it filled up or closed just now
            }
        }
        return false;
    }

    // ---------- The doors of the game modes room ----------

    const float DoorLook = 12f, InviteSeconds = 1800f, FreshSeconds = 40f;
    /// <summary>Lobbies that people from this player's server went to. They stay known after that server closed.</summary>
    static readonly Dictionary<Kind, (string code, float at)> invites = new Dictionary<Kind, (string, float)>();
    static List<ISessionInfo> doorLobbies = new List<ISessionInfo>();
    static float nextDoorLook;
    static bool looking;

    /// <summary>Someone stands near the doors. Asks now and then which lobbies there are, without a word on the menu.</summary>
    public static async void LookForDoors()
    {
        if (looking || Busy || Time.realtimeSinceStartup < nextDoorLook) return;
        looking = true;
        try
        {
            await SignIn();
            doorLobbies = await FillServers();
        }
        catch (Exception problem) { Debug.LogWarning($"[Horror] Doors: {problem.Message}"); }
        nextDoorLook = Time.realtimeSinceStartup + DoorLook;
        looking = false;
    }

    static ISessionInfo DoorLobby(Kind kind)
    {
        string code = Invite(kind);
        return doorLobbies.FirstOrDefault(s => CodeOf(s) == code) ?? doorLobbies.FirstOrDefault(s => KindOf(s.Properties) == kind);
    }

    /// <summary>The code of the lobby that someone from this player's server went to, or null.</summary>
    static string Invite(Kind kind)
    {
        if (!invites.TryGetValue(kind, out var invite)) return null;
        float age = Time.realtimeSinceStartup - invite.at;
        // The list doesn't show it in the first moments. Later on a missing one is full or gone.
        bool there = age < FreshSeconds || doorLobbies.Any(s => CodeOf(s) == invite.code);
        return age < InviteSeconds && there ? invite.code : null;
    }

    public static bool DoorIsOpen(Kind kind) => Invite(kind) != null || DoorLobby(kind) != null;

    public static string DoorSign(Kind kind)
    {
        ISessionInfo lobby = DoorLobby(kind);
        string code = Invite(kind);
        if (lobby == null && code == null) return "WALK IN\n<size=60>Make a lobby</size>";
        string many = lobby == null ? "" : $"\n{lobby.MaxPlayers - lobby.AvailableSlots} of {lobby.MaxPlayers} players";
        return $"JOIN<size=60>\n{(code != null ? "Your friends' lobby" : "Open lobby")}{many}</size>";
    }

    /// <summary>
    /// Through a door, also out of a server: into the lobby of that mode that has room, or a new one. Whoever stays behind sees it on their door.
    /// </summary>
    public static async void GoThrough(Kind kind)
    {
        Coop me = Get();
        if (Busy) return;
        string code = Invite(kind);
        bool made = false;
        if (Online)
        {
            Busy = true;
            Status = "Connecting...";
            try
            {
                if (code == null)
                {
                    doorLobbies = await FillServers();
                    ISessionInfo open = DoorLobby(kind);
                    code = open != null ? CodeOf(open) : NewCode();
                    made = open == null;
                }
                SendToAll(Say.Door, w =>
                {
                    w.Write(LocalId);
                    w.Write((byte)kind);
                    w.Write(code);
                });
                await Task.Delay(500); // a host's server closes when they go, so let the message out first
                if (me.session != null) await me.Close("");
            }
            catch (Exception problem) { Debug.LogWarning($"[Horror] Door: {problem.Message}"); }
            Busy = false;
        }
        me.Run(async (_, mine) =>
        {
            // A friend may still be making theirs
            for (int again = 0; code != null && !made && again < 3 && mine == me.attempt; again++)
            {
                try
                {
                    ISession found = await MultiplayerService.Instance.JoinSessionByIdAsync(IdFor(code), new JoinSessionOptions().WithPlayerMapping());
                    if (await me.Joined(found, code, mine)) Status = InPublic;
                    return;
                }
                catch (SessionException gone) when (gone.Error != SessionError.RateLimitExceeded)
                {
                    Debug.Log($"[Horror] Lobby {code} behind the door: {gone.Error}");
                    if (!invites.TryGetValue(kind, out var invite) || Time.realtimeSinceStartup - invite.at > FreshSeconds) break;
                    await Task.Delay(2500);
                }
            }
            if (!made) invites.Remove(kind);
            if (!made && await me.JoinOpen(kind, mine)) return;
            if (mine == me.attempt) await me.Make(true, kind, mine, made ? code : null);
        }, () =>
        {
            if (!Online && me.level != null) me.level.Game.Tell(Status == "" ? "That did not work\nWalk in again" : Status);
        });
    }

    /// <summary>The list says which map a server is on.</summary>
    async void TellMap(int map)
    {
        if (!IsPublic || session == null) return;
        try
        {
            IHostSession mine = session.AsHost();
            mine.SetProperty(MapMark, new SessionProperty(map.ToString()));
            await mine.SavePropertiesAsync();
        }
        catch (Exception problem) { Debug.LogWarning($"[Horror] Telling the map: {problem.Message}"); }
    }

    // ---------- Muting others. Nobody else notices ----------

    public static bool IsMuted(ulong who) => instance != null && instance.muted.Contains(who);

    public static void Mute(ulong who, bool on)
    {
        if (on) Get().muted.Add(who);
        else Get().muted.Remove(who);
    }

    public static async void Leave()
    {
        if (instance == null || instance.session == null) return;
        await instance.Close("You left the lobby");
    }

    static string IdFor(string code) => $"spider-horror-{Rules}-{code}";

    async void Run(Func<Coop, int, Task> work, Action after = null)
    {
        if (Busy || Online) return;
        Busy = true;
        Status = "Connecting...";
        try
        {
            Task job = Connect(work, ++attempt);
            if (await Task.WhenAny(job, Task.Delay(GiveUpAfter * 1000)) == job) await job;
            else
            {
                attempt++;
                _ = job.ContinueWith(late => Debug.LogWarning($"[Horror] Multiplayer, after giving up: {late.Exception?.GetBaseException().Message}"), TaskContinuationOptions.OnlyOnFaulted);
                if (network != null)
                {
                    NetworkManager old = network;
                    network = null;
                    old.Shutdown();
                    Destroy(old.gameObject);
                }
                Status = "That took too long, try again";
                Debug.LogWarning("[Horror] Multiplayer: gave up waiting");
            }
        }
        catch (Exception problem)
        {
            Status = Explain(problem);
            Debug.LogWarning($"[Horror] Multiplayer: {problem}");
        }
        Busy = false;
        after?.Invoke();
    }

    static Task signing;

    // The doors and the menu can both ask for this at the same moment, and signing in twice at once fails.
    static Task SignIn()
    {
        bool signedIn = UnityServices.State == ServicesInitializationState.Initialized && AuthenticationService.Instance.IsSignedIn;
        if (signing == null || (signing.IsCompleted && !signedIn)) signing = SignInOnce();
        return signing;
    }

    static async Task SignInOnce()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized) await UnityServices.InitializeAsync();
        if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    async Task Connect(Func<Coop, int, Task> work, int mine)
    {
        float began = Time.realtimeSinceStartup;
        while (looking) await Task.Delay(100); // two sign ins at once fail
        await SignIn();
        float signedIn = Time.realtimeSinceStartup;
        for (int again = 1; mine == attempt; again++)
        {
            MakeNetwork();
            try
            {
                await work(this, mine);
                Debug.Log($"[Horror] Multiplayer: sign in {signedIn - began:F1}s, lobby {Time.realtimeSinceStartup - signedIn:F1}s, tries {again}");
                return;
            }
            catch (SessionException tooFast) when (tooFast.Error == SessionError.RateLimitExceeded && again < 4)
            {
                await Task.Delay(1500 * again); // a wrong code and then the right one, straight after each other
            }
        }
    }

    static string Explain(Exception problem)
    {
        if (Application.internetReachability == NetworkReachability.NotReachable) return "This headset is not on the internet";
        if (problem is SessionException trouble)
            switch (trouble.Error)
            {
                case SessionError.SessionNotFound: return "That lobby isn't there.\nDo you both have the newest game?";
                case SessionError.Forbidden: return "You can't join that lobby";
            }
        return "That didn't work, try again";
    }

    void MakeNetwork()
    {
        waiting.Clear();
        if (network != null) return;
        var holder = new GameObject("Network");
        var transport = holder.AddComponent<UnityTransport>();
        network = holder.AddComponent<NetworkManager>();
        network.NetworkConfig = new NetworkConfig { NetworkTransport = transport, EnableSceneManagement = false, ConnectionApproval = false };
        network.OnServerStarted += Listen;
        network.OnClientStarted += Listen;
        network.OnClientConnectedCallback += Connected;
        network.OnClientDisconnectCallback += Disconnected;
    }

    void Listen() => network.CustomMessagingManager.RegisterNamedMessageHandler(Channel, Receive);

    async Task<bool> Joined(ISession made, string code, int mine)
    {
        if (mine != attempt)
        {
            await made.LeaveAsync(); // it came through after we gave up on it
            return false;
        }
        if (!network.IsListening)
        {
            Status = "You can't join that lobby"; // banned: the host threw us straight out
            return false;
        }
        session = made;
        Code = code;
        PlayerProgress.Score = 0; // everyone starts at nothing in a new server
        IsPublic = made.Properties != null && made.Properties.ContainsKey(PublicMark);
        Playing = KindOf(made.Properties);
        if (made.IsHost && level != null)
        {
            // What they did on their own does not go on in front of friends.
            level.Vote.Cancel();
            if (level.Monster.IAmMonster) level.Monster.Changed(-1);
        }
        session.RemovedFromSession += () => Lost("You were removed from the lobby");
        session.Deleted += () => Lost("The lobby closed");
        if (made.IsHost) made.PlayerJoined += KeepOut;
        return true;
    }

    async void Lost(string why)
    {
        if (session != null && !leaving) await Close(why);
    }

    async Task Close(string why)
    {
        if (leaving) return;
        leaving = true;
        ISession old = session;
        try { await old.LeaveAsync(); }
        catch (Exception problem) { Debug.LogWarning($"[Horror] Leaving: {problem.Message}"); }
        if (network != null && network.IsListening) network.Shutdown();
        session = null;
        Code = "";
        IsPublic = false;
        PlayerProgress.Score = 0;
        Playing = Kind.Normal;
        muted.Clear();
        foreach (RemotePlayer other in others.Values) if (other != null) Destroy(other.gameObject);
        others.Clear();
        waiting.Clear();
        roles.Clear();
        monster = second = monsterNext = lastMonster = -1;
        way = wayNext = Way.One;
        keepVoting = false;
        round = 0;
        leaving = false;
        Status = why;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex); // back to a game of their own
    }

    void Connected(ulong who)
    {
        if (network == null || !network.IsHost || who == network.LocalClientId) return;
        Send(Say.Welcome, w =>
        {
            w.Write(round);
            w.Write((byte)GameMap.Current);
            int[] taken = level.Game.Taken.ToArray();
            w.Write((byte)taken.Length);
            foreach (int id in taken) w.Write(id);
            w.Write(level.Lever != null && level.Lever.IsOpen);
        }, who);
        TellRoles();
        if (monster >= 0) Send(Say.Monster, WriteMonster, who);
        if (level.Vote.Running) Send(Say.Vote, level.Vote.Write, who);
        if (level.Roulette.Running) Send(Say.Roulette, level.Roulette.Write, who);
        if (level.Race.Running && InRace) Send(Say.Race, level.Race.Write, who);
        if (level.Simon.Running && InSimon) Send(Say.Simon, level.Simon.Write, who);
        if (level.Night.Running && InNight) Send(Say.Night, level.Night.Write, who);
        if (level.Survival.Running && InSurvival) foreach (Action<BinaryWriter> part in level.Survival.Whole()) Send(Say.Island, part, who);
        level.Game.Tell($"{NameOf(who)} joined");
    }

    void Disconnected(ulong who)
    {
        if (network == null) return; // a try we gave up on
        if (who == network.LocalClientId || !network.IsHost)
        {
            Lost("The lobby closed");
            return;
        }
        Forget(who);
        SendToGuests(Say.Left, w => w.Write(who));
        if (level != null)
        {
            if ((long)who == second) TellMonster(monster, -1, Way.One);
            else if ((long)who == monster && second >= 0) TellMonster(second, -1, Way.One); // the other one goes on
            else Choose(who, -1); // if they were the monster
        }
        if (level != null) level.Game.Tell($"{NameOf(who)} left");
    }

    void Forget(ulong who)
    {
        if (!others.TryGetValue(who, out RemotePlayer gone))
        {
            roles.Remove(who);
            return;
        }
        if (gone != null) Destroy(gone.gameObject);
        others.Remove(who);
        roles.Remove(who);
    }

    // ---------- Be the Monster. The host decides who it is ----------

    public static void AskMonster(bool on)
    {
        if (!Online) return;
        long wanted = on ? (long)LocalId : -1;
        if (IsHost) instance.Choose(LocalId, wanted);
        else instance.Send(Say.Monster, w => w.Write(wanted), NetworkManager.ServerClientId);
    }

    void Choose(ulong asker, long wanted)
    {
        if (betweenRounds || HasOwnMode && wanted >= 0) return;
        MapVote vote = level.Vote;
        if (vote.Running)
        {
            // Only whoever asked for it can call it off, and between rounds the host can.
            bool hostStops = keepVoting && !HasOwnMode && asker == LocalId;
            if (wanted >= 0 || vote.Asker != (long)asker && !hostStops) return;
            keepVoting = false;
            vote.Cancel();
            TellVote();
            return;
        }
        // Only one at a time, and only the monster can stop being it.
        if (wanted == monster || wanted >= 0 && (monster >= 0 || wanted != (long)asker) || wanted < 0 && !IsMonster((long)asker)) return;
        if (wanted >= 0)
        {
            vote.Open(wanted); // everyone picks the map first
            if (vote.Running) TellVote();
        }
        else TellMonster(wanted);
    }

    /// <summary>In a Be the Monster server chance decides, but never the same player twice in a row.</summary>
    public static long DrawMonster()
    {
        var all = instance.network.ConnectedClientsIds.Select(id => (long)id).ToList();
        if (all.Count > 1) all.Remove(instance.lastMonster);
        return all[UnityEngine.Random.Range(0, all.Count)];
    }

    /// <summary>
    /// The host, in a Be the Monster server or once friends started playing it: whenever there is no round,
    /// everyone goes to the padded room to vote.
    /// </summary>
    void KeepRoundsGoing()
    {
        if (!InMonsterServer && PlayersHere < 2) return; // the friends left
        if (monster >= 0 && PlayerIds.All(IsMonster)) TellMonster(-1); // nobody left to hunt
        if (monster >= 0 || level.Vote.Running) return;
        level.Vote.Open(MapVote.Anyone);
        if (level.Vote.Running) TellVote();
    }

    void TellMonster(long now, long other = -1, Way how = Way.One)
    {
        if (now >= 0) lastMonster = now;
        if (monster < 0 || now < 0) caught.Clear();
        wonAt = -1f;
        SetMonster(now, other, how);
        SendToGuests(Say.Monster, WriteMonster);
    }

    void WriteMonster(BinaryWriter w)
    {
        w.Write(monster);
        w.Write(second);
        w.Write((byte)way);
    }

    /// <summary>The host's vote started, ended or was called off.</summary>
    public static void TellVote()
    {
        if (IsHost) instance.SendToGuests(Say.Vote, instance.level.Vote.Write);
    }

    /// <summary>The vote is over: everyone goes to that map, and there this player is the monster.</summary>
    public static void StartMonsterRound(int map, long who, Way how)
    {
        ChangeMap(map);
        instance.monsterNext = who;
        instance.wayNext = how;
        instance.keepVoting = true;
    }

    void NoteHead(ulong victim, int limb)
    {
        if (limb == RemotePlayer.HeadBit) caught.Add((long)victim);
    }

    /// <summary>The host: the monster wins once it took everyone's head.</summary>
    void WatchForMonsterWin()
    {
        bool all = monster >= 0 && PlayersHere > 1 && PlayerIds.All(id => IsMonster(id) || caught.Contains(id)) && !PlayerIds.All(IsMonster);
        if (!all) wonAt = -1f;
        else if (wonAt < 0f) wonAt = Time.time + 3f; // time to see the last one come off
        else if (Time.time > wonAt)
        {
            SendToGuests(Say.MonsterWon, w => w.Write(round));
            NextRound();
            level.Game.MonsterWon();
        }
    }

    void SetMonster(long now, long other, Way how)
    {
        monster = now;
        second = now < 0 ? -1 : other;
        way = how;
        level.Monster.Changed(now, second, how);
    }

    /// <summary>The little spider of a monster bit this player.</summary>
    public static void SendBite(ulong victim) => SendToAll(Say.Bite, w => { w.Write(LocalId); w.Write(victim); });
    /// <summary>A guest has hold of the imposter.</summary>
    public static void SendExpose() => instance.Send(Say.Expose, w => { }, NetworkManager.ServerClientId);

    public static void SendRip(ulong victim, byte limb, byte side)
    {
        if (IsHost) instance.NoteHead(victim, limb);
        if (Online) SendToAll(Say.Rip, w => { w.Write(LocalId); w.Write(victim); w.Write(limb); w.Write(side); });
    }

    public static void SendBreak(byte thing, Vector3 at) => SendToAll(Say.Break, w => { w.Write(instance.round); w.Write(thing); PlayerPose.Put(w, at); });
    public static void SendLever(bool open) => SendToAll(Say.Lever, w => w.Write(open));

    // ---------- Russian roulette. The host runs the table ----------

    public static IEnumerable<long> PlayerIds => instance.network.ConnectedClientsIds.Select(id => (long)id);
    public static bool IsConnected(long who) => instance.network.ConnectedClientsIds.Contains((ulong)who);

    public static void TellRoulette() => instance.SendToGuests(Say.Roulette, instance.level.Roulette.Write);

    /// <summary>This player chose who the revolver goes to. It can be themselves.</summary>
    public static void RouletteShot(long at)
    {
        if (IsHost) instance.level.Roulette.Choose((long)LocalId, at);
        else instance.Send(Say.Shoot, w => w.Write(at), NetworkManager.ServerClientId);
    }

    // ---------- Racing and Simon Says. The host runs them, and everyone's own game says how they did ----------

    public static void TellRace() => instance.SendToGuests(Say.Race, instance.level.Race.Write);
    public static void SendFinish(byte race, float seconds) => instance.Send(Say.Finish, w => { w.Write(race); w.Write(seconds); }, NetworkManager.ServerClientId);
    public static void TellSimon() => instance.SendToGuests(Say.Simon, instance.level.Simon.Write);
    public static void SendSimonOut(byte round, byte turn) => instance.Send(Say.SimonOut, w => { w.Write(round); w.Write(turn); }, NetworkManager.ServerClientId);

    // ---------- The night guard. The host runs it, and guests say what they press ----------

    public static void TellNight() => instance.SendToGuests(Say.Night, instance.level.Night.Write);
    public static void SendNight(byte what) => instance.Send(Say.NightDo, w => w.Write(what), NetworkManager.ServerClientId);

    // ---------- Survival. The host has the island, and the last word about every block ----------

    public static void TellSurvival()
    {
        if (IsHost) foreach (Action<BinaryWriter> part in instance.level.Survival.Whole()) instance.SendToGuests(Say.Island, part);
    }

    public static void TellBeasts() => instance.SendToGuests(Say.Beasts, instance.level.Survival.WriteBeasts, sure: false);
    public static void TellBlock(ushort index, byte to, long who) => instance.SendToGuests(Say.Block, w => { w.Write(index); w.Write(to); w.Write(who); });
    public static void AskBlock(ushort index, byte to) => instance.Send(Say.Block, w => { w.Write(index); w.Write(to); }, NetworkManager.ServerClientId);
    public static void SendSurvivalHit(byte beast, byte power) => instance.Send(Say.SurvivalHit, w => { w.Write(beast); w.Write(power); }, NetworkManager.ServerClientId);
    public static void TellSurvivalKill(ulong who) => instance.Send(Say.SurvivalKill, w => { }, who);
    public static void TellSurvivalHurt(ulong who, float harm) => instance.Send(Say.SurvivalHurt, w => w.Write(harm), who);

    // ---------- The health heart ----------

    /// <summary>The same on everyone's headset, and another one each round.</summary>
    public static int RoundSeed => Code.Aggregate(17, (sum, letter) => sum * 31 + letter) + instance.round * 7919;

    /// <summary>This player's heart brought them back: the monsters go back to where they came from.</summary>
    public static void SendSaved()
    {
        if (Online && IsHost) instance.caught.Remove((long)LocalId);
        if (!IsGuest) CoopLevel.Current.MonstersHome();
        if (Online) SendToAll(Say.Saved, w => w.Write(LocalId));
    }

    // ---------- Maps. The host chooses ----------

    public static void ChangeMap(int map)
    {
        instance.keepVoting = false; // the host picked a map to play normally. A vote sets this again
        instance.NextRound();
        instance.SendToGuests(Say.Map, w => { w.Write(instance.round); w.Write((byte)map); });
        instance.TellMap(map);
        GameMap.Load(map);
    }

    // ---------- Bans, kept on the host's headset ----------

    static List<string> BannedPlayers => PlayerPrefs.GetString(BannedKey, "").Split(',').Where(id => id != "").ToList();
    public static int BannedCount => BannedPlayers.Count;

    public static void UnbanEveryone()
    {
        PlayerPrefs.DeleteKey(BannedKey);
        PlayerPrefs.Save();
    }

    async void KeepOut(string playerId)
    {
        if (!BannedPlayers.Contains(playerId)) return;
        try { await session.AsHost().RemovePlayerAsync(playerId); }
        catch (Exception problem) { Debug.LogWarning($"[Horror] Keeping out: {problem.Message}"); }
    }

    /// <summary>The ban hammer hit this player.</summary>
    public static void BanPlayer(RemotePlayer who)
    {
        if (!Online || !MayBan(MyRole, RoleOf(who))) return;
        if (IsHost) instance.BanNow(who.Id);
        else instance.Send(Say.Ban, w => w.Write(who.Id), NetworkManager.ServerClientId);
    }

    async void BanNow(ulong who)
    {
        if (who == network.LocalClientId || !others.ContainsKey(who)) return;
        if (!session.TryGetPlayerId(who, out string playerId)) return;
        var list = BannedPlayers;
        if (!list.Contains(playerId)) list.Add(playerId);
        PlayerPrefs.SetString(BannedKey, string.Join(",", list));
        PlayerPrefs.Save();
        Send(Say.Banned, w => { }, who);
        Forget(who);
        level.Game.Tell("BANNED");
        try
        {
            await Task.Delay(500); // long enough for them to be told
            await session.AsHost().RemovePlayerAsync(playerId);
        }
        catch (Exception problem) { Debug.LogWarning($"[Horror] Banning: {problem.Message}"); }
        if (network != null && network.IsHost && network.ConnectedClientsIds.Contains(who)) network.DisconnectClient(who);
    }

    /// <summary>Only the owner has the ban hammer.</summary>
    static bool MayBan(Role by, Role who) => by == Role.Owner && by > who;

    /// <summary>What it takes to do this to everyone's monsters.</summary>
    static Role Needs(Mod what) => what switch
    {
        Mod.Vanish or Mod.VanishGhost or Mod.VanishChaser or Mod.VanishMannequin => Role.Moderator, // the monster hammer
        Mod.Freeze or Mod.SpiderSize => Role.CoOwner,
        _ => Role.Owner,
    };

    // ---------- The owner's revolver ----------

    const ulong NoOne = ulong.MaxValue;

    /// <summary>The owner fired, and maybe hit someone. The host passes it on, so that everyone hears it.</summary>
    public static void OwnerShoots(RemotePlayer hit)
    {
        ulong target = hit == null ? NoOne : hit.Id;
        if (IsHost && MyRole != Role.Owner) return;
        if (IsHost) instance.PassShot(LocalId, target);
        else instance.Send(Say.OwnerShot, w => { w.Write(LocalId); w.Write(target); }, NetworkManager.ServerClientId);
    }

    void PassShot(ulong shooter, ulong target)
    {
        SendToGuests(Say.OwnerShot, w => { w.Write(shooter); w.Write(target); });
        ShotHere(shooter, target);
    }

    void ShotHere(ulong shooter, ulong target)
    {
        if (shooter == network.LocalClientId) return;
        level.OwnerGun.Heard(shooter);
        if (target == network.LocalClientId && !level.Roulette.Running && !level.Race.Running) level.Game.CaughtTogether("THE OWNER SHOT YOU");
    }

    // ---------- Roles. Only the owner gives them ----------

    public static void GiveRole(RemotePlayer who, Role role)
    {
        if (!Online || !PlayerMenu.IsOwner || who.IsOwner) return;
        if (IsHost) instance.SetRole(who.Id, role);
        else instance.Send(Say.GiveRole, w => { w.Write(who.Id); w.Write((byte)role); }, NetworkManager.ServerClientId);
    }

    void SetRole(ulong who, Role role)
    {
        if (role > Role.CoOwner || who != network.LocalClientId && !others.ContainsKey(who)) return;
        roles[who] = role;
        // Kept only when the owner is the host: a friend's headset should not remember who runs someone else's game.
        if (PlayerMenu.IsOwner && session.TryGetPlayerId(who, out string playerId))
        {
            PlayerPrefs.SetInt(RolesKey + playerId, (int)role);
            PlayerPrefs.Save();
        }
        if (who == network.LocalClientId) KeepMyRole(role);
        TellRoles();
        level.Game.Tell($"{NameOf(who)}: {RoleName(role)}");
    }

    void TellRoles()
    {
        if (!PlayerMenu.IsOwner && MyRole != Role.Player) roles[network.LocalClientId] = MyRole; // the host may have a role too
        SendToGuests(Say.Roles, w =>
        {
            w.Write((byte)roles.Count);
            foreach (var given in roles) { w.Write(given.Key); w.Write((byte)given.Value); }
        });
    }

    /// <summary>The owner gave this player a role, or took it away. Remembered for the next time they play.</summary>
    void KeepMyRole(Role role)
    {
        if (PlayerMenu.IsOwner || Kept == (int)role) return;
        bool news = MyRole != role;
        kept = (int)role;
        PlayerPrefs.SetInt(MineKey, (int)role);
        PlayerPrefs.Save();
        if (news) TellMyRole(role);
    }

    /// <summary>Someone who just joined says which role they have. Players who got one before headsets kept it are in the owner's own list.</summary>
    void HasRole(ulong who, int role)
    {
        if (role < 0 && session != null && session.TryGetPlayerId(who, out string playerId)) role = PlayerPrefs.GetInt(RolesKey + playerId, -1);
        if (role >= 0) roles[who] = (Role)Mathf.Min(role, (int)Role.CoOwner);
        TellRoles();
    }

    void TellMyRole(Role role) => level.Game.Tell(role == Role.Player ? "You are a normal player again" : $"You are now a {RoleName(role)}\nLook in your menu");

    // ---------- What the level tells everyone ----------

    /// <summary>The level has loaded, for the first time or for a new round.</summary>
    public static void LevelReady(CoopLevel now)
    {
        Coop me = Get();
        me.level = now;
        me.betweenRounds = false;
        me.others.Clear(); // their bodies went with the old level, and come back with their next message
    }

    public static void SendTaken(int id) => SendToAll(Say.Taken, w => { w.Write(instance.round); w.Write(id); });

    public static void SendEscaped()
    {
        if (!Online) return;
        SendToAll(Say.Escaped, w => w.Write(instance.round));
        instance.NextRound();
    }

    public static void SendMod(Mod what, float value) => instance.Send(Say.Mod, w => { w.Write((byte)what); w.Write(value); }, NetworkManager.ServerClientId);
    public static void SendCaught(ulong who) => instance.Send(Say.Caught, w => { }, who);

    /// <summary>A piece of what this player is saying. A lost piece is not sent again, because it would come too late.</summary>
    public static void SendVoice(byte[] sound)
    {
        if (!Online || instance.others.Count == 0) return;
        void Write(BinaryWriter w)
        {
            w.Write(instance.network.LocalClientId);
            w.Write((ushort)sound.Length);
            w.Write(sound);
        }
        if (IsHost) instance.SendToGuests(Say.Voice, Write, sure: false);
        else if (instance.network.IsConnectedClient) instance.Send(Say.Voice, Write, NetworkManager.ServerClientId, false);
    }

    static void SendToAll(Say what, Action<BinaryWriter> write)
    {
        if (!Online) return;
        if (IsHost) instance.SendToGuests(what, write);
        else instance.Send(what, write, NetworkManager.ServerClientId); // the host passes it on
    }

    void SendToGuests(Say what, Action<BinaryWriter> write, ulong except = ulong.MaxValue, bool sure = true)
    {
        byte[] message = Pack(what, write);
        foreach (ulong guest in network.ConnectedClientsIds)
            if (guest != network.LocalClientId && guest != except) Send(message, guest, sure);
    }

    void Send(Say what, Action<BinaryWriter> write, ulong to, bool sure = true) => Send(Pack(what, write), to, sure);

    static byte[] Pack(Say what, Action<BinaryWriter> write)
    {
        using (var memory = new MemoryStream())
        using (var writer = new BinaryWriter(memory))
        {
            writer.Write((byte)what);
            write(writer);
            return memory.ToArray();
        }
    }

    void Send(byte[] message, ulong to, bool sure)
    {
        using (var writer = new FastBufferWriter(message.Length + 8, Allocator.Temp))
        {
            writer.WriteValueSafe(message);
            network.CustomMessagingManager.SendNamedMessage(Channel, to, writer, sure ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
        }
    }

    void NextRound()
    {
        round++;
        monster = second = monsterNext = -1; // a new round starts without one
        caught.Clear();
        wonAt = -1f;
        betweenRounds = true;
    }

    void Update()
    {
        while (Ready && waiting.Count > 0) // one of them may take us to another level, and the rest is for there
        {
            var (from, message) = waiting[0];
            waiting.RemoveAt(0);
            Read(from, message);
        }
        if (IsHost && level != null && !betweenRounds && monsterNext >= 0)
        {
            long who = monsterNext;
            monsterNext = -1;
            if (network.ConnectedClientsIds.Contains((ulong)who)) // they may have left meanwhile
            {
                var rest = PlayerIds.Where(id => id != who).ToList();
                bool two = wayNext == Way.Two && rest.Count >= ForTwo - 1;
                TellMonster(who, two ? rest[UnityEngine.Random.Range(0, rest.Count)] : -1, wayNext == Way.Two && !two ? Way.One : wayNext);
            }
        }
        if (IsHost && level != null && !betweenRounds && !level.Game.IsOver)
        {
            WatchForMonsterWin();
            if (!betweenRounds && monsterNext < 0 && (InMonsterServer || keepVoting)) KeepRoundsGoing();
        }
        if (IsHost && InRoulette && level != null && !betweenRounds) level.Roulette.HostTick();
        if (IsHost && InRace && level != null && !betweenRounds) level.Race.HostTick();
        if (IsHost && InNight && level != null && !betweenRounds) level.Night.HostTick();
        if (IsHost && InSurvival && level != null && !betweenRounds) level.Survival.HostTick();
        if (IsHost && InSimon && level != null && !betweenRounds) level.Simon.HostTick();
        if (!Online || level == null || Time.unscaledTime < nextSend) return;
        nextSend = Time.unscaledTime + (PlayerCount >= Crowd ? SendEveryInCrowd : SendEvery);

        PlayerPose mine = level.MyPose();
        if (IsHost)
        {
            SendToGuests(Say.Pose, w => { w.Write(network.LocalClientId); mine.Write(w); }, sure: false);
            SendToGuests(Say.Spider, level.WriteMonsters, sure: false);
        }
        else if (network.IsConnectedClient)
        {
            Send(Say.Pose, w => { w.Write(network.LocalClientId); mine.Write(w); }, NetworkManager.ServerClientId, false);
        }
    }

    // ---------- What everyone tells us ----------

    void Receive(ulong sender, FastBufferReader payload)
    {
        payload.ReadValueSafe(out byte[] message);
        if (message.Length == 0) return;
        if (Ready && waiting.Count == 0) Read(sender, message);
        else if ((Say)message[0] != Say.Pose && (Say)message[0] != Say.Spider && (Say)message[0] != Say.Voice && (Say)message[0] != Say.Beasts) waiting.Add((sender, message));
    }

    /// <summary>The level is there, and we are really in the lobby. The host's first words can come before we know that ourselves.</summary>
    bool Ready => level != null && !betweenRounds && session != null;

    void Read(ulong sender, byte[] message)
    {
        try
        {
            using (var memory = new MemoryStream(message))
            using (var reader = new BinaryReader(memory)) Handle(sender, (Say)reader.ReadByte(), reader, message);
        }
        catch (EndOfStreamException) { Debug.LogWarning("[Horror] A message was cut short"); }
    }

    void Handle(ulong sender, Say what, BinaryReader r, byte[] message)
    {
        bool host = network.IsHost;
        bool fromHost = sender == NetworkManager.ServerClientId;
        switch (what)
        {
            case Say.Pose:
                ulong who = r.ReadUInt64();
                if (host && who != sender) return; // nobody moves anybody else
                if (who == network.LocalClientId) return;
                if (!others.TryGetValue(who, out RemotePlayer other) || other == null)
                    others[who] = other = level.AddPlayer(who);
                other.Follow(PlayerPose.Read(r));
                if (host) PassOn(message, sender, false);
                break;
            case Say.Voice:
                ulong talker = r.ReadUInt64();
                if (host && talker != sender || talker == network.LocalClientId) return;
                byte[] sound = r.ReadBytes(r.ReadUInt16());
                if (!muted.Contains(talker) && others.TryGetValue(talker, out RemotePlayer speaking) && speaking != null)
                {
                    speaking.Voice.Hear(sound);
                    if (level.Copies) Echo.Hear(talker, VoiceCode.Unpack(sound), true);
                }
                if (host) PassOn(message, sender, false);
                break;
            case Say.Spider:
                if (!host && fromHost) level.ReadMonsters(r);
                break;
            case Say.Welcome:
                if (host || !fromHost) return;
                round = r.ReadByte();
                int map = r.ReadByte();
                var taken = new int[r.ReadByte()];
                for (int i = 0; i < taken.Length; i++) taken[i] = r.ReadInt32();
                CoopLevel.StartWith = taken;
                CoopLevel.StartOpen = r.ReadBoolean();
                betweenRounds = true;
                Send(Say.MyRole, w => w.Write((sbyte)Kept), NetworkManager.ServerClientId);
                GameMap.Load(map); // start fresh, in the host's round
                break;
            case Say.Taken:
                if (r.ReadByte() != round) return;
                level.Game.TakenByFriend(r.ReadInt32());
                if (host) PassOn(message, sender, true);
                break;
            case Say.Monster:
                long monsterNow = r.ReadInt64();
                if (host) Choose(sender, monsterNow);
                else if (fromHost) SetMonster(monsterNow, r.ReadInt64(), (Way)Mathf.Min(r.ReadByte(), (byte)Way.Shapeshifter));
                break;
            case Say.Roulette:
                if (!host && fromHost) level.Roulette.Read(r);
                break;
            case Say.Shoot:
                if (host) level.Roulette.Choose((long)sender, r.ReadInt64());
                break;
            case Say.Race:
                if (!host && fromHost) level.Race.Read(r);
                break;
            case Say.Finish:
                if (host) level.Race.Finished((long)sender, r.ReadByte(), r.ReadSingle());
                break;
            case Say.Simon:
                if (!host && fromHost) level.Simon.Read(r);
                break;
            case Say.SimonOut:
                if (host) level.Simon.Fell((long)sender, r.ReadByte(), r.ReadByte());
                break;
            case Say.Night:
                if (!host && fromHost) level.Night.Read(r);
                break;
            case Say.NightDo:
                if (host && !level.Night.IsOutOfIt((long)sender)) level.Night.Pressed((NightShift.Do)r.ReadByte());
                break;
            case Say.Island:
                if (!host && fromHost) level.Survival.Read(r);
                break;
            case Say.Beasts:
                if (!host && fromHost) level.Survival.ReadBeasts(r);
                break;
            case Say.Block:
                ushort block = r.ReadUInt16();
                byte becomes = r.ReadByte();
                if (host) level.Survival.Wants((long)sender, block, becomes);
                else if (fromHost) level.Survival.Became(block, becomes, r.ReadInt64());
                break;
            case Say.SurvivalHit:
                if (host) level.Survival.Hit((long)sender, r.ReadByte(), r.ReadByte());
                break;
            case Say.SurvivalKill:
                if (!host && fromHost && level.Survival.Running) level.Survival.Killed();
                break;
            case Say.SurvivalHurt:
                if (!host && fromHost) level.Survival.Hurt(r.ReadSingle());
                break;
            case Say.Saved:
                ulong saved = r.ReadUInt64();
                if (host && saved != sender) return;
                if (host)
                {
                    caught.Remove((long)saved);
                    level.MonstersHome();
                }
                if (level.Monster.IAmMonster) level.Game.BeatByHeart();
                if (host) PassOn(message, sender, true);
                break;
            case Say.Vote:
                if (!host && fromHost) level.Vote.Read(r);
                break;
            case Say.Rip:
                ulong beast = r.ReadUInt64(), victim = r.ReadUInt64();
                int limb = r.ReadByte();
                byte side = r.ReadByte();
                if (host && beast != sender || !IsMonster((long)beast) || IsMonster((long)victim) || side > 1 || limb == 0 || limb > 64 || (limb & limb - 1) != 0) return;
                level.Monster.Ripped(beast, victim, limb, side);
                if (host) NoteHead(victim, limb);
                if (host) PassOn(message, sender, true);
                break;
            case Say.Bite:
                ulong biter = r.ReadUInt64(), bitten = r.ReadUInt64();
                if (host && biter != sender || !IsMonster((long)biter) || IsMonster((long)bitten)) return;
                if (bitten == network.LocalClientId) level.Monster.Bitten();
                if (host) PassOn(message, sender, true);
                break;
            case Say.Expose:
                if (host && level.Chaser is Imposter imposter) imposter.Found(sender);
                break;
            case Say.Break:
                if (r.ReadByte() != round) return;
                int broken = r.ReadByte();
                level.Broke(broken, PlayerPose.Vector(r));
                if (host) PassOn(message, sender, true);
                break;
            case Say.Lever:
                if (level.Lever != null) level.Lever.Set(r.ReadBoolean());
                if (host) PassOn(message, sender, true);
                break;
            case Say.Map:
                if (host || !fromHost) return;
                NextRound();
                round = r.ReadByte();
                CoopLevel.StartWith = null;
                GameMap.Load(r.ReadByte());
                break;
            case Say.Escaped:
                if (r.ReadByte() != round) return;
                NextRound();
                if (host) PassOn(message, sender, true);
                level.Game.FriendEscaped();
                break;
            case Say.MonsterWon:
                if (host || !fromHost || r.ReadByte() != round) return;
                NextRound();
                level.Game.MonsterWon();
                break;
            case Say.Caught:
                if (!host && fromHost) level.Game.CaughtTogether();
                break;
            case Say.Mod:
                var wanted = (Mod)r.ReadByte();
                if (host && RoleOf(sender) >= Needs(wanted)) level.Apply(wanted, r.ReadSingle());
                break;
            case Say.OwnerShot:
                ulong shooter = r.ReadUInt64(), struck = r.ReadUInt64();
                if (host && RoleOf(sender) == Role.Owner) PassShot(sender, struck);
                else if (!host && fromHost) ShotHere(shooter, struck);
                break;
            case Say.Ban:
                ulong target = r.ReadUInt64();
                if (host && target != network.LocalClientId && MayBan(RoleOf(sender), RoleOf(target))) BanNow(target);
                break;
            case Say.GiveRole:
                ulong chosen = r.ReadUInt64();
                if (host && RoleOf(sender) == Role.Owner && RoleOf(chosen) != Role.Owner) SetRole(chosen, (Role)r.ReadByte());
                break;
            case Say.Roles:
                if (host || !fromHost) return;
                roles.Clear();
                for (int i = r.ReadByte(); i > 0; i--)
                {
                    ulong player = r.ReadUInt64();
                    roles[player] = (Role)Mathf.Min(r.ReadByte(), (byte)Role.CoOwner);
                }
                if (roles.TryGetValue(network.LocalClientId, out Role mine)) KeepMyRole(mine);
                break;
            case Say.MyRole:
                if (host) HasRole(sender, r.ReadSByte());
                break;
            case Say.Banned:
                if (!host && fromHost) Lost("You were banned from that lobby");
                break;
            case Say.Door:
                ulong went = r.ReadUInt64();
                if (host && went != sender) return;
                var door = (Kind)Mathf.Min(r.ReadByte(), (byte)Kind.Survival);
                string behind = r.ReadString();
                if (behind.Length != 4 || !behind.All(char.IsDigit)) return;
                invites[door] = (behind, Time.realtimeSinceStartup);
                level.Game.Tell($"{NameOf(went)} went to\n{Title(door)}\nWalk into that door to join");
                if (host) PassOn(message, sender, true);
                break;
            case Say.Left:
                if (!host && fromHost) Forget(r.ReadUInt64());
                break;
        }
    }

    Role RoleOf(ulong who)
    {
        if (who == network.LocalClientId) return MyRole;
        return others.TryGetValue(who, out RemotePlayer player) && player != null ? RoleOf(player) : GivenRole(who);
    }

    void PassOn(byte[] message, ulong from, bool sure)
    {
        foreach (ulong guest in network.ConnectedClientsIds)
            if (guest != network.LocalClientId && guest != from) Send(message, guest, sure);
    }
}
