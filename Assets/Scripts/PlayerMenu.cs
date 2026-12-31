using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR.Interaction.Toolkit.Locomotion.Movement;

/// <summary>
/// A menu above the left hand. X opens it, Y moves down, the left trigger presses a line (keyboard: M, N, Enter).
/// Everyone gets levels, looks and codes. The mod page only exists for the owner: the headset with the key file,
/// and whoever the owner made a co-owner or moderator.
/// </summary>
public class PlayerMenu : MonoBehaviour
{
    // SHA-256 of the key file on the owner's headset. The key itself is not in the game or its source.
    const string OwnerKeyHash = "a16c70d7c13ac756efcb9155fe444393953174b8f64758af998fd4fc21b7a004";

    [SerializeField] GameObject panel;
    [SerializeField] TextMesh text;
    [SerializeField] Transform eyes;
    [SerializeField] HorrorGame game;
    [SerializeField] Flashlight flashlight;
    [SerializeField] Stalker stalker;
    [SerializeField] Ghost ghost;
    [SerializeField] BanHammer hammer;
    [SerializeField] MonsterHammer monsterHammer;
    [SerializeField] MonsterMode monsterMode;
    [SerializeField] Renderer[] body;
    [Tooltip("Where the mod menu can teleport to. The names are shown in the menu.")]
    [SerializeField] Transform[] places;

    class Line
    {
        public Func<string> Label;
        public Action Press;
        public Coop.Role For; // lower ranks don't see the line
    }

    class Page
    {
        public string Title = "";
        /// <summary>Words that change, below the title.</summary>
        public Func<string> Note;
        public readonly List<Line> Lines = new List<Line>();
        /// <summary>The lines this player may use now.</summary>
        public List<Line> Now => Lines.FindAll(line => Coop.MyRole >= line.For);
        public void Add(Func<string> label, Action press, Coop.Role only = Coop.Role.Player) => Lines.Add(new Line { Label = label, Press = press, For = only });
        public void Add(string label, Action press, Coop.Role only = Coop.Role.Player) => Add(() => label, press, only);
    }

    readonly Page main = new Page(), looks = new Page { Title = "MY LOOKS" }, mods = new Page { Title = "MOD MENU" }, teleport = new Page { Title = "TELEPORT" }, monsters = new Page { Title = "MONSTERS" }, players = new Page { Title = "PLAYERS" }, code = new Page { Title = "ENTER A CODE" },
        maps = new Page { Title = "PICK A MAP" }, monster = new Page { Title = "BE THE MONSTER" }, roulette = new Page { Title = "RUSSIAN ROULETTE" }, sandbox = new Page { Title = "SANDBOX" }, tools = new Page { Title = "SANDBOX" }, guns = new Page { Title = "GUNS" }, beasts = new Page { Title = "TURN INTO A MONSTER" },
        friends = new Page { Title = "PLAY ONLINE" }, join = new Page { Title = "JOIN A LOBBY" },
        modes = new Page { Title = "GAME MODES" }, simon = new Page { Title = "SIMON SAYS" }, simonNow = new Page { Title = "SIMON SAYS" }, nightGuard = new Page { Title = "NIGHT GUARD\nStay alive in the old playhouse until 6 AM" }, nightNow = new Page { Title = "NIGHT GUARD" }, survival = new Page { Title = "SURVIVAL\nDig, build and make it through the night" }, survivalNow = new Page { Title = "SURVIVAL" }, making = new Page { Title = "MAKE THINGS" }, racing = new Page { Title = "RACING\n5 laps in under 10 minutes: pick 1 of 3 cosmetics" }, racingNow = new Page { Title = "RACING" }, board = new Page { Note = () => $"{Leaderboard.Title}\n{Leaderboard.Lines()}" },
        servers = new Page { Title = "PUBLIC SERVERS" }, mutes = new Page { Title = "MUTE PLAYERS" };
    readonly int[] digits = new int[4], lobbyDigits = new int[4];
    Page page;
    InputAction open, down, press, run;
    const float RunSpeed = 1.7f;
    bool running;
    ContinuousMoveProvider walking;
    MaterialPropertyBlock tint;
    Color normalAmbient;
    float walkSpeed, monsterSpeed = 1f;
    bool fast, nightVision;
    int selected, spiderScale;
    Coop.Role lastRole;
    string codeResult = "";
    object listed; // the servers the page shows now

    static readonly (string name, float size)[] SpiderSizes = { ("normal", 1f), ("tiny", 0.35f), ("giant", 1.7f) };

    public static bool IsOwner { get; private set; }
    public static bool IsOpen { get; private set; }

    void Awake()
    {
        open = Button("Open Menu", "<XRController>{LeftHand}/primaryButton", "<Keyboard>/m");
        down = Button("Menu Down", "<XRController>{LeftHand}/secondaryButton", "<Keyboard>/n");
        press = Button("Menu Press", "<XRController>{LeftHand}/{TriggerButton}", "<Keyboard>/enter");
        run = Button("Run", "<XRController>{LeftHand}/{Primary2DAxisClick}", "<Keyboard>/rightShift");
        tint = new MaterialPropertyBlock();
        IsOwner = HasOwnerKey();
        panel.SetActive(false);
        IsOpen = false;
    }

    static InputAction Button(string name, string controller, string key)
    {
        var action = new InputAction(name, InputActionType.Button, controller);
        action.AddBinding(key);
        return action;
    }

    void OnEnable() { open.Enable(); down.Enable(); press.Enable(); run.Enable(); }
    void OnDisable() { open.Disable(); down.Disable(); press.Disable(); run.Disable(); }
    void OnDestroy() { open.Dispose(); down.Dispose(); press.Dispose(); run.Dispose(); }

    void Start()
    {
        walking = FindAnyObjectByType<ContinuousMoveProvider>();
        walkSpeed = walking.moveSpeed;
        normalAmbient = RenderSettings.ambientLight;
        SetSpeed();

        main.Add("My looks", () => Open(looks));
        foreach (PlayerProgress.Slot slot in PlayerProgress.Slots) looks.Add(() => $"{slot.Name}: {slot.Current.Name}", slot.Next);
        looks.Add("Back", () => Open(main));
        main.Add("Enter a code", () => { codeResult = ""; Open(code); });

        AddDigits(code, digits);
        code.Add("Try this code", () => codeResult = PlayerProgress.Redeem(string.Concat(digits)));
        code.Add("Back", () => Open(main));

        main.Add(() => $"Movement: {(GorillaMove.Chosen ? "GORILLA TAG" : "walking")}", () => GorillaMove.Chosen = !GorillaMove.Chosen);
        main.Add(() => $"Gorilla arms: {GorillaMove.ArmsName}", GorillaMove.NextArms);
        main.Add(() => $"Rip your limbs off: {OnOff(SelfRip.On)}", () =>
        {
            SelfRip.On = !SelfRip.On;
            if (SelfRip.On) game.Tell(SelfRip.How);
        });
        main.Add(() => $"Arachnophobia mode: {OnOff(NoSpiders.On)}", () =>
        {
            NoSpiders.On = !NoSpiders.On;
            game.Tell(NoSpiders.On ? "ARACHNOPHOBIA MODE\nYou see a slime blob instead" : "The spiders are back");
        });
        NoSpiders.Apply();
        main.Add(() => $"Map: {GameMap.Names[GameMap.Current]}", () => Open(maps));
        for (int i = 0; i < GameMap.Names.Length; i++)
        {
            int map = i;
            maps.Add(() => $"{GameMap.Names[map]}{(map == GameMap.Current ? "   (you are here)" : "")}", () => { if (!InTheWay()) GameMap.Choose(map); });
        }
        maps.Add(() => Coop.InSandbox || Coop.InSimon || Coop.InRace || Coop.InNight || Coop.InSurvival ? "There are no other maps in this game mode" : Coop.InRoulette ? "There are no maps in Russian roulette" : Coop.InMonsterServer ? "The vote picks the map here" : Coop.IsGuest ? "The host of the lobby picks the map" : "Back", () => Open(main));
        main.Add("Game modes", () => Open(modes));
        main.Add("Leaderboard", () => Open(board));
        board.Add("Back", () => Open(main));
        modes.Add("Be the Monster", () => Open(monster));
        monster.Add(() => Coop.Online ? monsterMode.Label : "Join a public server", () => { if (Coop.Online) monsterMode.Press(); else { Open(friends); Coop.JoinAnyServer(Coop.Kind.Monsters); } });
        monster.Add(() => Coop.Online ? "Leave lobby" : "Make a public server", () => { if (Coop.Online) Coop.Leave(); else { Open(friends); Coop.StartLobby(true, Coop.Kind.Monsters); } });
        monster.Add(() => Coop.Online ? "Mute players" : monsterMode.AloneLabel, () => { if (Coop.Online) { ListVoices(); Open(mutes); } else monsterMode.Press(); });
        monster.Add(() => $"Monster: {MonsterMode.Kinds[MonsterMode.Kind]}", () => MonsterMode.Kind++);
        monster.Add(() => $"Cheese mode: {OnOff(Gore.Cheese)}", () => Gore.Cheese = !Gore.Cheese);
        monster.Add("Back", () => Open(modes));

        modes.Add("Russian roulette", () => Open(roulette));
        roulette.Add(() => Coop.Online ? "Leave lobby" : "Join a random lobby", () => { if (Coop.Online) Coop.Leave(); else { Open(friends); Coop.JoinAnyServer(Coop.Kind.Roulette); } });
        roulette.Add(() => Coop.Online ? "Mute players" : "Make a lobby", () => { if (Coop.Online) { ListVoices(); Open(mutes); } else { Open(friends); Coop.StartLobby(true, Coop.Kind.Roulette); } });
        roulette.Add("Back", () => Open(modes));

        Sandbox box = CoopLevel.Current.Sandbox;
        modes.Add("Sandbox", () => Open(box.Running ? tools : sandbox));
        sandbox.Add("Play alone", () => { if (Coop.Online) game.Tell("You are in a lobby\nLeave it first"); else if (!InTheWay()) { box.Open(); Open(tools); } });
        sandbox.Add("Make a public lobby", () => { if (Coop.Online) game.Tell("You are in a lobby\nLeave it first"); else { Open(friends); Coop.StartLobby(true, Coop.Kind.Sandbox); } });
        sandbox.Add("Join any public lobby", () => { if (Coop.Online) game.Tell("You are in a lobby\nLeave it first"); else { Open(friends); Coop.JoinAnyServer(Coop.Kind.Sandbox); } });
        sandbox.Add("Back", () => Open(modes));

        AddMode(simon, "Simon Says", Coop.Kind.SimonSays, SimonSays.PlayAlone);
        simon.Add("Back", () => Open(modes));
        AddMode(racing, "Racing", Coop.Kind.Racing, Race.PlayAlone);
        racing.Add(() => $"Bots when you play alone: {Race.Bots}", () => Race.Bots = (Race.Bots + 1) % (Race.MostBots + 1));
        racing.Add("Back", () => Open(modes));
        AddMode(nightGuard, "Night guard", Coop.Kind.NightGuard, NightShift.PlayAlone);
        nightGuard.Add(() => $"Bots when you play alone: {NightShift.Bots}", () => NightShift.Bots = (NightShift.Bots + 1) % (NightShift.MostBots + 1));
        nightGuard.Add("Back", () => Open(modes));
        AddMode(survival, "Survival", Coop.Kind.Survival, Survival.PlayAlone);
        survival.Add("Back", () => Open(modes));
        modes.Add("Back", () => Open(main));
        void Inside(Page now)
        {
            now.Add(() => Coop.Online ? "Mute players" : $"Cheese mode: {OnOff(Gore.Cheese)}", () => { if (Coop.Online) { ListVoices(); Open(mutes); } else Gore.Cheese = !Gore.Cheese; });
            now.Add("Leaderboard", () => Open(board));
            now.Add("Movement, looks and more", () => Open(main));
            now.Add("LEAVE", () => { Open(main); if (Coop.Online) Coop.Leave(); else GameMap.Load(0); });
        }
        racingNow.Add(() => Coop.Online ? $"{Coop.PlayerCount} of {Coop.Size} players are here" : "Race again", () => { if (!Coop.Online) CoopLevel.Current.Race.Again(); });
        racingNow.Add(() => Coop.Online ? "The next race starts by itself" : $"Bots in the next race: {Race.Bots}", () => { if (!Coop.Online) Race.Bots = (Race.Bots + 1) % (Race.MostBots + 1); });
        Inside(racingNow);
        Inside(simonNow);
        nightNow.Add(() => Coop.Online ? $"{Coop.PlayerCount} of {Coop.Size} players are here" : $"Bots from the next night on: {NightShift.Bots}", () => { if (!Coop.Online) NightShift.Bots = (NightShift.Bots + 1) % (NightShift.MostBots + 1); });
        Inside(nightNow);
        Survival island = CoopLevel.Current.Survival;
        survivalNow.Add("MAKE THINGS", () => Open(making));
        survivalNow.Add(() => $"Eat an apple   ({island.Has(BlockWorld.Apple)})", () => island.Eat());
        Inside(survivalNow);
        survivalNow.Add(() => island.NewLabel, island.AskNew);
        making.Add(() => island.ToolLabel(false), () => island.MakeTool(false));
        making.Add(() => island.ToolLabel(true), () => island.MakeTool(true));
        for (int i = 0; i < Survival.Recipes.Length; i++)
        {
            int recipe = i;
            making.Add(() => island.RecipeLabel(recipe), () => island.Make(recipe));
        }
        making.Add("Back", () => Open(survivalNow));

        tools.Add(() => $"Spawn NPC   ({box.Count} of {Sandbox.MostNpcs})", box.Spawn);
        tools.Add(() => $"Guns: {Sandbox.Guns[box.Gun]}", () => Open(guns));
        tools.Add(() => $"Monster: {(monsterMode.IAmMonster ? MonsterMode.Kinds[MonsterMode.Kind] : "you are a person")}", () => Open(beasts));
        tools.Add("Remove all NPCs", box.Clear);
        tools.Add(() => Coop.Online ? "Mute players" : $"Cheese mode: {OnOff(Gore.Cheese)}", () => { if (Coop.Online) { ListVoices(); Open(mutes); } else Gore.Cheese = !Gore.Cheese; });
        tools.Add("Movement, looks and more", () => Open(main));
        tools.Add("LEAVE", () => { Open(main); if (Coop.Online) Coop.Leave(); else box.Close(); });
        for (int i = 0; i < Sandbox.Guns.Length; i++)
        {
            int gun = i;
            guns.Add(() => $"{Sandbox.Guns[gun]}{(box.Gun == gun ? "   (in your hand)" : "")}", () => { box.Take(gun); Open(tools); });
        }
        guns.Add("Back", () => Open(tools));
        beasts.Add("a person", () => { box.Become(-1); Open(tools); });
        for (int i = 0; i < MonsterMode.Kinds.Length; i++)
        {
            int kind = i;
            beasts.Add(MonsterMode.Kinds[kind], () => { box.Become(kind); Open(tools); });
        }
        beasts.Add("Back", () => Open(tools));

        main.Add("Play online", () => Open(friends));
        main.Add(() => Voice.Label, Voice.Press);
        friends.Add(() => Coop.Online ? $"{(Coop.IsPublic ? "PUBLIC SERVER" : "LOBBY CODE")} {Coop.Code}    {Coop.PlayerCount} of {Coop.Size} players" : "Public servers",
            () => { if (!Coop.Online) { ListServers(); Open(servers); Coop.FindServers(); } });
        friends.Add(() => Coop.Online ? "Mute players" : "Start a lobby for friends", () => { if (Coop.Online) { ListVoices(); Open(mutes); } else Coop.StartLobby(); });
        friends.Add(() => Coop.Online ? "Leave lobby" : "Join with a code", () => { if (Coop.Online) Coop.Leave(); else Open(join); });
        friends.Add(() => Voice.Label, Voice.Press);
        friends.Add("Back", () => Open(main));
        AddDigits(join, lobbyDigits);
        join.Add("Join", () => { Open(friends); Coop.Join(string.Concat(lobbyDigits)); });
        join.Add("Back", () => Open(friends));

        ListServers();

        AddMods();
        lastRole = Coop.MyRole;
        page = main;
    }

    /// <summary>The lines every game mode with its own place has.</summary>
    void AddMode(Page page, string name, Coop.Kind kind, Action alone)
    {
        bool Free()
        {
            if (Coop.Online) game.Tell("You are in a lobby\nLeave it first");
            return !Coop.Online;
        }
        modes.Add(name, () => Open(CoopLevel.Current.Race.Running && kind == Coop.Kind.Racing ? racingNow : CoopLevel.Current.Simon.Running && kind == Coop.Kind.SimonSays ? simonNow : CoopLevel.Current.Night.Running && kind == Coop.Kind.NightGuard ? nightNow : CoopLevel.Current.Survival.Running && kind == Coop.Kind.Survival ? survivalNow : page));
        page.Add("Play alone", () => { if (Free()) alone(); });
        page.Add("Make a public lobby", () => { if (Free()) { Open(friends); Coop.StartLobby(true, kind); } });
        page.Add("Join any public lobby", () => { if (Free()) { Open(friends); Coop.JoinAnyServer(kind); } });
    }

    /// <summary>Another game mode is going on.</summary>
    bool InTheWay()
    {
        bool busy = CoopLevel.Current.Race.Running || CoopLevel.Current.Simon.Running || CoopLevel.Current.Night.Running || CoopLevel.Current.Survival.Running;
        if (busy) game.Tell("Leave this game mode first");
        return busy;
    }

    static void AddDigits(Page to, int[] numbers)
    {
        for (int i = 0; i < numbers.Length; i++)
        {
            int place = i;
            to.Add(() => $"Number {place + 1}:  {numbers[place]}", () => numbers[place] = (numbers[place] + 1) % 10);
        }
    }

    static string Hash(string words)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(words))).Replace("-", "").ToLowerInvariant();
    }

    void AddMods()
    {
        // Moderators get super speed and the monster hammer. Co-owners get all but what only the owner has: the ban hammer, the revolver,
        // calling monsters, giving fuses, generators and bones, and choosing who has which role.
        const Coop.Role all = Coop.Role.CoOwner, mine = Coop.Role.Owner;
        main.Add("MOD MENU", () => Open(mods), Coop.Role.Moderator);
        mods.Add("Players: moderators and co-owners", () => { ListPlayers(); Open(players); }, Coop.Role.Owner);
        mods.Add(() => $"Fly: {OnOff(walking.enableFly)}", () => { walking.enableFly = !walking.enableFly; SetSpeed(); }, all);
        mods.Add("Teleport", () => Open(teleport), all);
        mods.Add(() => $"Super speed: {OnOff(fast)}", () => { fast = !fast; SetSpeed(); }, Coop.Role.Moderator);
        mods.Add(() => $"Night vision: {OnOff(nightVision)}", () =>
        {
            SetNightVision(!nightVision);
        }, all);
        mods.Add("Monsters", () => Open(monsters), all);
        monsters.Add(() => $"Invisible to monsters: {OnOff(stalker.CannotSeePlayer)}", () => stalker.CannotSeePlayer = !stalker.CannotSeePlayer);
        monsters.Add(() => $"Freeze monsters: {OnOff(stalker.Frozen)}", () => stalker.Frozen = !stalker.Frozen);
        AddMonster("spider", stalker);
        AddMonster("Stalker", ghost);
        AddMonster("Mannequin", CoopLevel.Current.Mannequin);
        Chaser chaser = CoopLevel.Current.Chaser;
        if (chaser != null) AddMonster(chaser.Title, chaser);
        monsters.Add("Call the Stalker now", ghost.BringBack, mine);
        monsters.Add(() => $"Spider size: {SpiderSizes[spiderScale].name}", () =>
        {
            spiderScale = (spiderScale + 1) % SpiderSizes.Length;
            stalker.SetSize(SpiderSizes[spiderScale].size);
        });
        monsters.Add("Back", () => Open(mods));
        mods.Add(() => $"Endless flashlight: {OnOff(flashlight.Endless)}", () => flashlight.Endless = !flashlight.Endless, all);
        AddHammer("Ban hammer", hammer, mine);
        AddHammer("Monster hammer", monsterHammer, Coop.Role.Moderator);
        mods.Add(() => $"Revolver: {OnOff(CoopLevel.Current.OwnerGun.Wanted)}", CoopLevel.Current.OwnerGun.Switch, mine);
        mods.Add(() => $"Unban everyone ({Coop.BannedCount})", Coop.UnbanEveryone, Coop.Role.Owner);
        mods.Add("Give me a fuse", game.GiveFuse, mine);
        mods.Add("Give me a generator", game.GiveGenerator, mine);
        if (game.BonesNeeded > 0) mods.Add("Give me a bone", game.GiveBone, mine);
        mods.Add("Back", () => Open(main));

        foreach (Transform place in places) teleport.Add(place.name, () => { if (!InTheWay()) HorrorGame.MovePlayer(place.position); });
        teleport.Add("Back", () => Open(mods));
    }

    void SetNightVision(bool on)
    {
        nightVision = on;
        RenderSettings.ambientLight = on ? new Color(0.45f, 0.75f, 0.5f) : normalAmbient;
    }

    /// <summary>One line for each friend. Pressing it moves them on to the next role.</summary>
    void ListPlayers()
    {
        players.Lines.Clear();
        foreach (RemotePlayer friend in Coop.Others.OrderBy(p => p.Id))
        {
            RemotePlayer who = friend;
            players.Add(() => who == null ? "(left)" : $"{Coop.NameOf(who.Id)}: {Coop.RoleName(Coop.RoleOf(who))}", () =>
            {
                if (who != null) Coop.GiveRole(who, (Coop.Role)(((int)Coop.RoleOf(who) + 1) % (int)Coop.Role.Owner));
            });
        }
        if (players.Lines.Count == 0) players.Add("Nobody has joined you yet", () => { });
        players.Add("Look again", ListPlayers);
        players.Add("Back", () => Open(mods));
    }

    void ListServers()
    {
        listed = Coop.Servers;
        if (page == servers) selected = 0;
        servers.Lines.Clear();
        servers.Add("Join any server", () => { Open(friends); Coop.JoinAnyServer(); });
        servers.Add("Open a public server", () => { Open(friends); Coop.StartLobby(true); });
        foreach (var found in Coop.Servers)
        {
            var server = found;
            servers.Add(Coop.NameOf(server), () => { Open(friends); Coop.JoinServer(server); });
        }
        servers.Add("Look again", Coop.FindServers);
        servers.Add("Back", () => Open(friends));
    }

    /// <summary>One line for each player. Muting only changes what this headset plays.</summary>
    void ListVoices()
    {
        mutes.Lines.Clear();
        RemotePlayer[] all = Coop.Others.OrderBy(p => p.Id).ToArray();
        foreach (RemotePlayer other in all)
        {
            ulong who = other.Id;
            mutes.Add(() => $"{Coop.NameOf(who)}: {(Coop.IsMuted(who) ? "MUTED" : "you can hear them")}", () => Coop.Mute(who, !Coop.IsMuted(who)));
        }
        if (all.Length == 0) mutes.Add("Nobody else is here", () => { });
        else mutes.Add("Mute everyone", () => { foreach (RemotePlayer other in Coop.Others.ToArray()) Coop.Mute(other.Id, true); });
        mutes.Add("Look again", ListVoices);
        mutes.Add("Back", () => Open(friends));
    }

    /// <summary>Someone who loses a role loses what it switched on.</summary>
    void RoleChanged(Coop.Role now)
    {
        if (now < lastRole)
        {
            if (now < Coop.Role.CoOwner)
            {
                walking.enableFly = flashlight.Endless = stalker.CannotSeePlayer = false;
                SetSpeed();
                if (nightVision) SetNightVision(false);
                hammer.PutAway();
            }
            if (now < Coop.Role.Moderator)
            {
                fast = false;
                SetSpeed();
                monsterHammer.PutAway();
            }
        }
        lastRole = now;
        Open(main);
    }

    void AddMonster(string name, IMonster monster) =>
        monsters.Add(() => !monster.IsGone ? $"Remove the {name}" : Coop.MyRole == Coop.Role.Owner ? $"Bring the {name} back" : $"The {name} is gone", () =>
        {
            if (!monster.IsGone) monster.Vanish();
            else if (Coop.MyRole == Coop.Role.Owner) monster.BringBack();
        });

    void AddHammer(string name, OwnerHammer tool, Coop.Role only) =>
        mods.Add(() => $"{name}: {OnOff(tool.IsOut)}", () => { if (tool.IsOut) tool.PutAway(); else tool.TakeOut(); }, only);

    void Update()
    {
        Run();
        Wear();
        if (Coop.MyRole != lastRole) RoleChanged(Coop.MyRole);
        if (open.WasPressedThisFrame())
        {
            panel.SetActive(!panel.activeSelf);
            // While playing one of the modes, "Leave lobby" is right there.
            Open(CoopLevel.Current.Sandbox.Running ? tools : CoopLevel.Current.Race.Running ? racingNow : CoopLevel.Current.Simon.Running ? simonNow : CoopLevel.Current.Night.Running ? nightNow : CoopLevel.Current.Survival.Running ? survivalNow : Coop.InRoulette ? roulette : Coop.InMonsterServer || Coop.Online && (Coop.MonsterId >= 0 || CoopLevel.Current.Vote.Running) ? monster : main);
        }
        IsOpen = panel.activeSelf;
        if (!panel.activeSelf) return;
        if (listed != (object)Coop.Servers) ListServers();
        if (down.WasPressedThisFrame()) selected = (selected + 1) % page.Now.Count;
        if (press.WasPressedThisFrame()) page.Now[selected].Press();
        Write();
    }

    void LateUpdate()
    {
        if (panel.activeSelf) panel.transform.rotation = Quaternion.LookRotation(panel.transform.position - eyes.position);
    }

    void Open(Page next)
    {
        page = next;
        selected = 0;
    }

    public static bool Running { get; private set; }

    /// <summary>Holding the left stick in runs. The monster is quick enough already.</summary>
    void Run()
    {
        bool wanted = run.IsPressed() && monsterSpeed == 1f;
        if (wanted == running) return;
        running = Running = wanted;
        SetSpeed();
    }

    /// <summary>The monster is quick, but not with a light on it.</summary>
    public float MonsterSpeed
    {
        set
        {
            if (monsterSpeed == value) return;
            monsterSpeed = value;
            SetSpeed();
        }
    }

    void SetSpeed()
    {
        walking.moveSpeed = walkSpeed * (fast ? 2.5f : 1f) * (walking.enableFly ? 1.5f : 1f) * (running ? RunSpeed : 1f) * monsterSpeed;
        GorillaMove.Strength = (fast ? 1.5f : 1f) * Mathf.Min(monsterSpeed, 1.15f);
    }
    static string OnOff(bool on) => on ? "ON" : "off";

    void Write()
    {
        var sheet = new StringBuilder();
        if (page == main) sheet.Append($"{(Coop.MyRole > Coop.Role.Player ? Coop.RoleName(Coop.MyRole) + "   " : "")}{PlayerProgress.LevelText}\n{PlayerProgress.NextUnlock()}");
        else sheet.Append(page.Title);
        if (page.Note != null) sheet.Append(page.Note());
        sheet.Append('\n');
        List<Line> lines = page.Now;
        selected = Mathf.Min(selected, lines.Count - 1);
        for (int i = 0; i < lines.Count; i++) sheet.Append($"\n{(i == selected ? "> " : "   ")}{lines[i].Label()}");
        if (page == code && codeResult != "") sheet.Append($"\n\n{codeResult}");
        if ((page == friends || page == servers) && Coop.Status != "") sheet.Append($"\n\n{Coop.Status}");
        sheet.Append("\n\nY: down   Trigger: press   X: close\nB on your right hand: flashlight");
        text.text = NoSpiders.Words(sheet.ToString());
        text.characterSize = Mathf.Min(1f, 20f / text.text.Split('\n').Length); // long pages get smaller letters, so they fit
    }

    void Wear()
    {
        flashlight.BeamColor = PlayerProgress.Beam.Current.Now;
        Outfit.Paint(body, tint, PlayerProgress.Gloves.Chosen, PlayerProgress.Jacket.Chosen, PlayerProgress.Hoodie.Chosen, PlayerProgress.Pants.Chosen, PlayerProgress.Shoes.Chosen);
    }

    static bool HasOwnerKey()
    {
        if (Application.isEditor) return PlayerPrefs.GetInt("editor.guest", 0) == 0; // tests can turn this off
        try
        {
            string path = Path.Combine(Application.persistentDataPath, "owner.key");
            if (!File.Exists(path)) return false;
            return Hash(File.ReadAllText(path).Trim()) == OwnerKeyHash;
        }
        catch (Exception problem)
        {
            Debug.LogWarning($"[Horror] Could not read the owner key: {problem.Message}");
            return false;
        }
    }
}
