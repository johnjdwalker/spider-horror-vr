using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;
using Random = UnityEngine.Random;

/// <summary>
/// Survival on an island of blocks. By day people dig, build and make tools. At night things come out of the ground, and they come through walls.
/// The host, or whoever plays alone, has the island: it is their own, it's saved, and friends visit it. The host moves the creatures and decides
/// about every block, so that two people can't take the same one. Everyone carries their own things and knows their own health.
/// </summary>
public class Survival : MonoBehaviour
{
    public const float DaySeconds = 270f, NightSeconds = 170f, WholeDay = DaySeconds + NightSeconds, Dusk = 20f;
    public const int MostHealth = 10, MostBeasts = 14, MostCarried = 999;
    const float Reach = 4.2f, HitReach = 2.9f, SwingSeconds = 0.42f, SaveEvery = 25f, BeastsEvery = 0.12f;
    const int BatchSize = 300; // blocks in one message, which has to stay small
    const string FileName = "island.bin";
    const byte FileVersion = 1;
    const long Nobody = -2;
    static readonly byte[] Usable = { BlockWorld.Dirt, BlockWorld.Stone, BlockWorld.Log, BlockWorld.Planks, BlockWorld.Bricks, BlockWorld.Leaves, BlockWorld.Torch, BlockWorld.Spikes, BlockWorld.Apple };
    static readonly string[] ToolNames = { "none", "wood", "stone", "iron", "ember" };
    static readonly float[] DigSpeed = { 1f, 1.8f, 2.9f, 4.2f, 6.5f };
    static readonly byte[] HitPower = { 1, 2, 3, 5, 8 };

    /// <summary>What something is made of.</summary>
    public class Recipe
    {
        public string Name;
        public byte Makes;
        public int Count;
        public (byte kind, int count)[] Needs;
    }

    public static readonly Recipe[] Recipes =
    {
        new Recipe { Name = "4 planks", Makes = BlockWorld.Planks, Count = 4, Needs = new[] { (BlockWorld.Log, 1) } },
        new Recipe { Name = "4 torches", Makes = BlockWorld.Torch, Count = 4, Needs = new[] { (BlockWorld.Coal, 1), (BlockWorld.Planks, 1) } },
        new Recipe { Name = "4 bricks", Makes = BlockWorld.Bricks, Count = 4, Needs = new[] { (BlockWorld.Stone, 4) } },
        new Recipe { Name = "2 spikes", Makes = BlockWorld.Spikes, Count = 2, Needs = new[] { (BlockWorld.Iron, 1), (BlockWorld.Planks, 2) } },
    };
    static readonly byte[] ToolStuff = { 0, BlockWorld.Planks, BlockWorld.Stone, BlockWorld.Iron, BlockWorld.Ember };

    class Beast
    {
        public byte Id, Kind;
        public Vector3 Feet, Told; // in the island's metres
        public float Yaw, Health, NextHit, Fall, DigDone, NextChoice, NextSpike;
        public bool Climbs, Digs, Dying;
        public byte Strikes; // goes up with every hit, so that everyone sees them all
        public long Prey = -1;
        public Vector3Int DigAt = Vector3Int.one * -1;
        public NightBeast Look;
        public float Heard;
    }

    [SerializeField] HorrorGame game;
    [SerializeField] Transform eyes, leftHand, rightHand;
    [Tooltip("Only in the hospital's level. The island is made in it.")]
    [SerializeField] GameObject room;
    [SerializeField] Material plain, glow;
    [Tooltip("Next to the left hand.")]
    [SerializeField] TextMesh words;

    BlockWorld world;
    readonly List<Beast> beasts = new List<Beast>();
    readonly int[] bag = new int[BlockWorld.Kinds];
    readonly Dictionary<ushort, byte> placing = new Dictionary<ushort, byte>(); // what this player put down and the host hasn't agreed to yet
    readonly List<(Vector3 at, Vector3 speed, float until, Transform bit)> bits = new List<(Vector3, Vector3, float, Transform)>();
    int pick, sword, day = 1, shownDay, kills;
    byte use = BlockWorld.Dirt, nextId;
    float clock, health = MostHealth, hurtAt = -99f, nextRegen, nextBeasts, nextSpawn, nextSave, nextWords, nextSwing, digShare, nextDigSound, toolUntil, swungAt = -9f, resetUntil, nextTell, startedAt;
    bool alone, leaving, wasNight, asksForNew;
    Vector3Int digging = Vector3Int.one * -1;
    Vector3 handBefore;
    InputAction dig, put, next;
    Transform frame, held, pickModel, swordModel;
    MeshFilter heldShape;
    AudioSource sound;
    AudioClip thud, clunk, chime, sting, smash, growl, howl, squelch, creak;
    XROrigin rig;
    Color dayLight = new Color(1.15f, 1.16f, 1.14f), nightLight = new Color(0.075f, 0.09f, 0.15f), dayFog = new Color(0.50f, 0.56f, 0.58f), nightFog = new Color(0.008f, 0.010f, 0.022f);

    public bool Running { get; private set; }
    static bool OpenNext;
    static long Me => (long)MonsterMode.MyId;
    static bool Boss => !Coop.IsGuest;
    public bool IsNight => clock >= DaySeconds;
    public int Day => day;
    public BlockWorld World => world;
    public int Has(byte kind) => bag[kind];
    /// <summary>Tests read this.</summary>
    public string State => $"day {day} clock {clock:0} {(IsNight ? "NIGHT" : "day")} health {health:0.0} edits {(world == null ? 0 : world.Edits.Count)} pick {pick} sword {sword} bag {string.Join(" ", Enumerable.Range(0, bag.Length).Where(i => bag[i] > 0).Select(i => $"{BlockWorld.Names[i]}:{bag[i]}"))} beasts {string.Join(" ", beasts.Select(b => $"{b.Id}/{(b.Kind == NightBeast.Hound ? "hound" : "hollow")}@{b.Feet:F1}hp{b.Health:0}{(b.Digs ? "D" : "")}{(b.Climbs ? "C" : "")}{(b.Dying ? "x" : "")}"))} kills {kills}";

    void Awake()
    {
        dig = Button("Dig", "RightHand", "TriggerButton", "<Keyboard>/t");
        put = Button("Put Down", "RightHand", "GripButton", "<Keyboard>/y");
        next = Button("Next Thing", "LeftHand", "GripButton", "<Keyboard>/u");
        words.gameObject.SetActive(false);
    }

    static InputAction Button(string name, string hand, string button, string key)
    {
        var action = new InputAction(name, InputActionType.Button, $"<XRController>{{{hand}}}/{{{button}}}");
        action.AddBinding(key);
        action.Enable();
        return action;
    }

    void OnDestroy()
    {
        dig.Dispose();
        put.Dispose();
        next.Dispose();
        if (Running && Boss) Save();
    }

    void OnApplicationPause(bool paused)
    {
        if (paused && Running && Boss) Save();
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
        world = room.AddComponent<BlockWorld>();
        world.Setup(plain, glow);
        sound = gameObject.AddComponent<AudioSource>();
        thud = ProceduralSounds.Thud();
        clunk = ProceduralSounds.Clunk();
        chime = ProceduralSounds.Chime();
        sting = ProceduralSounds.Sting();
        smash = ProceduralSounds.Smash();
        growl = ProceduralSounds.Hiss();
        howl = ProceduralSounds.Shriek();
        squelch = ProceduralSounds.Squelch();
        creak = ProceduralSounds.Creak();
        Camera view = Camera.main;
        view.farClipPlane = Mathf.Max(view.farClipPlane, 90f);
        RenderSettings.fog = true;
        MakeHandThings();
        words.gameObject.SetActive(true);
        if (Boss)
        {
            if (!Load()) NewIsland();
        }
        startedAt = Time.time;
    }

    void NewIsland()
    {
        day = 1;
        clock = 0f;
        Array.Clear(bag, 0, bag.Length);
        pick = sword = 0;
        use = BlockWorld.Dirt;
        world.Build(Random.Range(1, 1000000));
        ClearBeasts();
        if (!alone) Coop.TellSurvival();
        Arrive();
    }

    /// <summary>The island is there now.</summary>
    void Arrive()
    {
        Physics.SyncTransforms();
        health = MostHealth;
        shownDay = 0;
        wasNight = IsNight;
        placing.Clear();
        Sky();
        if (!game.IsDown) PutIn();
        game.Tell("SURVIVAL\nRight trigger: dig and hit   Right grip: put down\nLeft grip: next thing   X: make things");
    }

    public void PutIn()
    {
        if (world == null || world.Seed == 0) return;
        health = MostHealth;
        hurtAt = Time.time;
        int seat = Coop.Seat % 5;
        HorrorGame.MovePlayer(world.Home + new Vector3((seat - 2) * 0.9f * (Coop.Online ? 1f : 0f), 0.08f, 0f));
        rig = FindAnyObjectByType<XROrigin>();
        rig.MatchOriginUpCameraForward(Vector3.up, Vector3.forward);
    }

    /// <summary>From the menu, pressed twice.</summary>
    public string NewLabel => Coop.IsGuest ? "This is the host's island" : asksForNew && Time.time < resetUntil ? "SURE? This one will be gone" : "Start a new island";
    public void AskNew()
    {
        if (!Running || Coop.IsGuest) return;
        if (asksForNew && Time.time < resetUntil)
        {
            asksForNew = false;
            NewIsland();
            Save();
            return;
        }
        asksForNew = true;
        resetUntil = Time.time + 6f;
    }

    // ---------- Saving ----------

    static string SavePath => Path.Combine(Application.persistentDataPath, FileName);

    void Save()
    {
        nextSave = Time.time + SaveEvery;
        if (world == null || world.Seed == 0) return;
        try
        {
            string fresh = SavePath + ".new";
            using (var w = new BinaryWriter(File.Create(fresh)))
            {
                w.Write(FileVersion);
                w.Write(world.Seed);
                w.Write(day);
                w.Write(clock);
                w.Write((byte)pick);
                w.Write((byte)sword);
                w.Write((byte)bag.Length);
                foreach (int count in bag) w.Write(count);
                w.Write(world.Edits.Count);
                foreach (var edit in world.Edits)
                {
                    w.Write(edit.Key);
                    w.Write(edit.Value);
                }
            }
            // The old one stays until the new one is whole
            File.Copy(fresh, SavePath, true);
            File.Delete(fresh);
        }
        catch (Exception problem) { Debug.LogWarning($"[Horror] Saving the island: {problem.Message}"); }
    }

    bool Load()
    {
        try
        {
            if (!File.Exists(SavePath)) return false;
            using (var r = new BinaryReader(File.OpenRead(SavePath)))
            {
                if (r.ReadByte() != FileVersion) return false;
                int seed = r.ReadInt32();
                int savedDay = Mathf.Max(1, r.ReadInt32());
                float savedClock = Mathf.Repeat(r.ReadSingle(), WholeDay);
                int savedPick = r.ReadByte() % ToolNames.Length, savedSword = r.ReadByte() % ToolNames.Length;
                var carried = new int[bag.Length];
                for (int i = r.ReadByte() - 1, k = 0; i >= 0; i--, k++)
                {
                    int count = Mathf.Clamp(r.ReadInt32(), 0, MostCarried);
                    if (k < carried.Length) carried[k] = count;
                }
                int edits = r.ReadInt32();
                var changed = new List<(ushort, byte)>();
                for (int i = 0; i < edits; i++) changed.Add((r.ReadUInt16(), r.ReadByte()));
                // Nothing is touched until all of it could be read
                world.Build(seed);
                foreach (var (index, kind) in changed) world.Set(index, kind);
                world.Refresh(int.MaxValue);
                day = savedDay;
                clock = savedClock;
                pick = savedPick;
                sword = savedSword;
                carried.CopyTo(bag, 0);
            }
            if (!alone) Coop.TellSurvival();
            Arrive();
            return true;
        }
        catch (Exception problem)
        {
            Debug.LogWarning($"[Horror] Loading the island: {problem.Message}");
            return false;
        }
    }

    // ---------- What goes to everyone ----------

    /// <summary>The whole island: its seed first, then what was changed, a few hundred blocks at a time.</summary>
    public IEnumerable<Action<BinaryWriter>> Whole()
    {
        if (world == null || world.Seed == 0) yield break;
        var changed = world.Edits.ToArray();
        for (int from = 0; from == 0 || from < changed.Length; from += BatchSize)
        {
            int start = from, count = Mathf.Min(BatchSize, changed.Length - from);
            yield return w =>
            {
                w.Write(start == 0);
                w.Write(world.Seed);
                w.Write((ushort)day);
                w.Write(clock);
                w.Write(start + count >= changed.Length);
                w.Write((ushort)count);
                for (int i = start; i < start + count; i++)
                {
                    w.Write(changed[i].Key);
                    w.Write(changed[i].Value);
                }
            };
        }
    }

    int coming;

    public void Read(BinaryReader r)
    {
        if (room == null) return;
        bool first = r.ReadBoolean();
        int seed = r.ReadInt32();
        day = Mathf.Max(1, (int)r.ReadUInt16());
        clock = Mathf.Clamp(r.ReadSingle(), 0f, WholeDay);
        bool last = r.ReadBoolean();
        Open();
        if (first)
        {
            coming = seed;
            world.Build(seed);
            ClearBeasts();
            Array.Clear(bag, 0, bag.Length);
            pick = sword = 0;
            use = BlockWorld.Dirt;
        }
        if (coming != seed) return;
        for (int i = Mathf.Min(r.ReadUInt16(), (ushort)BatchSize); i > 0; i--) world.Set(r.ReadUInt16(), r.ReadByte());
        if (!last) return;
        world.Refresh(int.MaxValue);
        Arrive();
    }

    /// <summary>Where the creatures are, several times a second.</summary>
    public void WriteBeasts(BinaryWriter w)
    {
        w.Write(clock);
        w.Write((ushort)day);
        w.Write((byte)beasts.Count);
        foreach (Beast b in beasts)
        {
            w.Write(b.Id);
            w.Write((byte)(b.Kind | (b.Climbs ? 2 : 0) | (b.Digs ? 4 : 0) | (b.Dying ? 8 : 0)));
            w.Write((ushort)Mathf.Clamp(b.Feet.x * 256f, 0f, 65535f));
            w.Write((ushort)Mathf.Clamp(b.Feet.y * 256f, 0f, 65535f));
            w.Write((ushort)Mathf.Clamp(b.Feet.z * 256f, 0f, 65535f));
            w.Write((byte)(Mathf.Repeat(b.Yaw, 360f) / 360f * 255f));
            w.Write(b.Strikes);
        }
    }

    public void ReadBeasts(BinaryReader r)
    {
        if (!Running || world.Seed == 0) return;
        clock = Mathf.Clamp(r.ReadSingle(), 0f, WholeDay);
        day = Mathf.Max(1, (int)r.ReadUInt16());
        int count = Mathf.Min(r.ReadByte(), MostBeasts + 8);
        var there = new HashSet<byte>();
        for (int i = 0; i < count; i++)
        {
            byte id = r.ReadByte(), flags = r.ReadByte();
            var at = new Vector3(r.ReadUInt16(), r.ReadUInt16(), r.ReadUInt16()) / 256f;
            float yaw = r.ReadByte() / 255f * 360f;
            byte strikes = r.ReadByte();
            there.Add(id);
            Beast b = beasts.Find(x => x.Id == id);
            if (b == null) beasts.Add(b = new Beast { Id = id, Kind = (byte)(flags & 1), Feet = at, Strikes = strikes });
            b.Told = at;
            b.Yaw = yaw;
            b.Climbs = (flags & 2) != 0;
            b.Digs = (flags & 4) != 0;
            b.Dying = (flags & 8) != 0;
            if (b.Strikes != strikes)
            {
                b.Strikes = strikes;
                if (b.Look != null) b.Look.Strike();
            }
        }
        for (int i = beasts.Count - 1; i >= 0; i--)
            if (!there.Contains(beasts[i].Id)) Remove(beasts[i]);
    }

    // ---------- Blocks. The host has the last word ----------

    /// <summary>The host: somebody wants a block gone, or put there.</summary>
    public void Wants(long who, ushort index, byte to)
    {
        if (!Running || to >= BlockWorld.Kinds) return;
        Vector3Int c = BlockWorld.CellOf(index);
        if (!BlockWorld.Inside(c.x, c.y, c.z)) return;
        byte now = world.At(c);
        bool near = who == Nobody || Vector3.Distance(HeadOf(who), world.CentreOf(c)) < Reach + 3f;
        bool fine = near && (to == BlockWorld.Air ? now != BlockWorld.Air && now != BlockWorld.Rock && now != BlockWorld.Fire : now == BlockWorld.Air && Array.IndexOf(Usable, to) >= 0 && to != BlockWorld.Apple && IsFree(c, to));
        // Whoever was too late hears what is there instead, and gets their block back
        if (!fine) who = who == Me ? Me : who;
        if (!alone) Coop.TellBlock(index, fine ? to : now, fine ? who : -1);
        Became(index, fine ? to : now, fine ? who : -1);
    }

    /// <summary>A block changed. If this player did it, they get what comes out of it.</summary>
    public void Became(ushort index, byte to, long who)
    {
        if (!Running || world.Seed == 0 || index >= BlockWorld.Width * BlockWorld.Width * BlockWorld.Height || to >= BlockWorld.Kinds) return;
        Vector3Int c = BlockWorld.CellOf(index);
        byte was = world.At(c);
        if (placing.TryGetValue(index, out byte mine) && !(who == Me && to == mine && was == BlockWorld.Air))
        {
            placing.Remove(index);
            Give(mine, 1);
        }
        else placing.Remove(index);
        if (was == to) return;
        world.Set(index, to);
        Vector3 at = world.CentreOf(c);
        if (to != BlockWorld.Air)
        {
            AudioSource.PlayClipAtPoint(thud, at, 0.5f);
            return;
        }
        AudioSource.PlayClipAtPoint(was == BlockWorld.Leaves || was == BlockWorld.Grass || was == BlockWorld.Dirt ? squelch : was == BlockWorld.Log || was == BlockWorld.Planks ? creak : clunk, at, 0.6f);
        Crumble(at, was);
        if (who != Me) return;
        switch (was)
        {
            case BlockWorld.Grass: Give(BlockWorld.Dirt, 1); break;
            case BlockWorld.Leaves:
                Give(BlockWorld.Leaves, 1);
                if (Random.value < 0.22f)
                {
                    Give(BlockWorld.Apple, 1);
                    game.Tell("An apple!\nEat it when you are hurt");
                }
                break;
            default:
                if (pick >= NeedsPick(was)) Give(was, 1);
                break;
        }
    }

    /// <summary>The pickaxe it takes to get anything out of it.</summary>
    static int NeedsPick(byte kind) => kind switch { BlockWorld.Stone => 1, BlockWorld.Bricks => 1, BlockWorld.Coal => 1, BlockWorld.Iron => 2, BlockWorld.Ember => 3, _ => 0 };

    static float Hardness(byte kind) => kind switch
    {
        BlockWorld.Leaves => 0.3f, BlockWorld.Torch => 0.15f, BlockWorld.Dirt => 0.7f, BlockWorld.Grass => 0.75f, BlockWorld.Planks => 1.5f, BlockWorld.Log => 1.8f, BlockWorld.Spikes => 1.2f,
        BlockWorld.Stone => 3f, BlockWorld.Coal => 3.2f, BlockWorld.Bricks => 4f, BlockWorld.Iron => 4.5f, BlockWorld.Ember => 6f, _ => 1e9f,
    };

    void Give(byte kind, int count) => bag[kind] = Mathf.Clamp(bag[kind] + count, 0, MostCarried);

    /// <summary>Nobody stands in the way, and there is something next to it.</summary>
    bool IsFree(Vector3Int c, byte kind)
    {
        if (kind != BlockWorld.Torch && kind != BlockWorld.Spikes)
        {
            var place = new Bounds(world.CentreOf(c), Vector3.one * 0.96f);
            bool Hits(Vector3 head, float floor) => place.Intersects(new Bounds(new Vector3(head.x, (head.y + floor) / 2f, head.z), new Vector3(0.36f, Mathf.Max(0.3f, head.y - floor + 0.1f), 0.36f)));
            if (Hits(eyes.position, FloorOfMe)) return false;
            foreach (RemotePlayer p in Coop.Others) if (Hits(p.Head.position, p.Pose != null ? p.Pose.Floor : p.Head.position.y - 1.6f)) return false;
            foreach (Beast b in beasts) if (place.Contains(world.transform.TransformPoint(b.Feet + Vector3.up * 0.5f))) return false;
        }
        if (kind == BlockWorld.Torch || kind == BlockWorld.Spikes) return world.IsSolid(c.x, c.y - 1, c.z);
        return world.IsSolid(c.x, c.y - 1, c.z) || world.IsSolid(c.x, c.y + 1, c.z) || world.IsSolid(c.x + 1, c.y, c.z) || world.IsSolid(c.x - 1, c.y, c.z) || world.IsSolid(c.x, c.y, c.z + 1) || world.IsSolid(c.x, c.y, c.z - 1);
    }

    float FloorOfMe => rig != null ? rig.transform.position.y : eyes.position.y - 1.6f;

    void Ask(Vector3Int c, byte to)
    {
        ushort index = BlockWorld.IndexOf(c.x, c.y, c.z);
        if (Boss) Wants(Me, index, to);
        else Coop.AskBlock(index, to);
    }

    public bool Dig(Vector3Int c)
    {
        byte kind = world.At(c);
        if (kind == BlockWorld.Air || kind == BlockWorld.Rock || kind == BlockWorld.Fire || !BlockWorld.Inside(c.x, c.y, c.z)) return false;
        Ask(c, BlockWorld.Air);
        return true;
    }

    public bool Put(Vector3Int c)
    {
        if (use == BlockWorld.Apple) return Eat();
        if (bag[use] <= 0 || !BlockWorld.Inside(c.x, c.y, c.z) || world.At(c) != BlockWorld.Air || !IsFree(c, use)) return false;
        ushort index = BlockWorld.IndexOf(c.x, c.y, c.z);
        if (placing.ContainsKey(index)) return false;
        placing[index] = use;
        bag[use]--;
        Ask(c, use);
        return true;
    }

    public bool Eat()
    {
        if (bag[BlockWorld.Apple] <= 0 || health >= MostHealth) return false;
        bag[BlockWorld.Apple]--;
        health = Mathf.Min(MostHealth, health + 4f);
        sound.PlayOneShot(squelch, 0.7f);
        game.Tell("Much better");
        return true;
    }

    public void Use(byte kind) => use = kind;

    /// <summary>The next thing this player has any of.</summary>
    void NextThing()
    {
        int at = Array.IndexOf(Usable, use);
        for (int i = 1; i <= Usable.Length; i++)
        {
            byte kind = Usable[(at + i) % Usable.Length];
            if (bag[kind] <= 0) continue;
            use = kind;
            break;
        }
        sound.PlayOneShot(clunk, 0.25f);
    }

    // ---------- Making things ----------

    static string NeedWords(IEnumerable<(byte kind, int count)> needs) => string.Join(" + ", needs.Select(n => $"{n.count} {BlockWorld.Names[n.kind].ToLower()}"));
    bool CanPay(IEnumerable<(byte kind, int count)> needs) => needs.All(n => bag[n.kind] >= n.count);

    public string RecipeLabel(int i) => $"{(CanPay(Recipes[i].Needs) ? "MAKE " : "")}{Recipes[i].Name}  ({NeedWords(Recipes[i].Needs)})   you have {bag[Recipes[i].Makes]}";

    public bool Make(int i)
    {
        Recipe recipe = Recipes[i];
        if (!Running || !Pay(recipe.Needs)) return false;
        Give(recipe.Makes, recipe.Count);
        use = recipe.Makes;
        return true;
    }

    static (byte, int)[] ToolNeeds(int level, bool isSword) => level == 1 ? new[] { (BlockWorld.Planks, isSword ? 4 : 5) } : new[] { (ToolStuff[level], isSword ? 2 : 3), (BlockWorld.Planks, isSword ? 1 : 2) };

    public string ToolLabel(bool isSword)
    {
        int now = isSword ? sword : pick;
        string what = isSword ? "sword" : "pickaxe";
        if (now == ToolNames.Length - 1) return $"Your {what} is the best there is";
        var needs = ToolNeeds(now + 1, isSword);
        return $"{(CanPay(needs) ? "MAKE " : "")}{ToolNames[now + 1]} {what}  ({NeedWords(needs)})   now: {ToolNames[now]}";
    }

    public bool MakeTool(bool isSword)
    {
        int now = isSword ? sword : pick;
        if (!Running || now == ToolNames.Length - 1 || !Pay(ToolNeeds(now + 1, isSword))) return false;
        if (isSword) sword++;
        else pick++;
        DressTools();
        toolUntil = Time.time + 2f;
        game.Tell($"You made {(now + 1 == 3 || now + 1 == 4 ? "an" : "a")} {ToolNames[now + 1]} {(isSword ? "sword" : "pickaxe")}\n{PlayerProgress.Award(10 * (now + 1))}");
        return true;
    }

    bool Pay((byte kind, int count)[] needs)
    {
        if (!CanPay(needs))
        {
            game.Tell($"You need {NeedWords(needs)}");
            return false;
        }
        foreach (var (kind, count) in needs) bag[kind] -= count;
        sound.PlayOneShot(clunk, 0.7f);
        return true;
    }

    // ---------- Every frame ----------

    /// <summary>The host of a survival lobby.</summary>
    public void HostTick()
    {
        if (room == null || Running && alone)
        {
            Coop.ChangeMap(0); // the island is in the hospital's level
            return;
        }
        Open();
        Tick();
    }

    void Update()
    {
        if (OpenNext && !game.IsOver) // not in Start, because the rest of the level has to be ready
        {
            OpenNext = false;
            if (!Coop.Online && room != null) Open();
        }
        if (!Running || world.Seed == 0) return;
        if (alone && !Coop.Online) Tick();
        else if (alone)
        {
            if (Coop.IsHost && !Coop.InSurvival && !leaving) Coop.ChangeMap(GameMap.Current);
            leaving = true;
            return;
        }
        if (Coop.IsGuest) clock = Mathf.Min(clock + Time.deltaTime, WholeDay);
        Sky();
        NewDay();
        ShowBeasts();
        MoveBits();
        if (!game.IsDown && !game.IsOver) Hands();
        else HideHands();
        if (Time.time > nextRegen && Time.time - hurtAt > 9f && health < MostHealth && !game.IsDown)
        {
            nextRegen = Time.time + 6f;
            health = Mathf.Min(MostHealth, health + 1f);
        }
        if (Time.time < nextWords) return;
        nextWords = Time.time + 0.2f;
        Write();
    }

    /// <summary>The host, or the player who is alone.</summary>
    void Tick()
    {
        clock += Time.deltaTime;
        if (clock >= WholeDay)
        {
            clock = 0f;
            day++;
        }
        if (IsNight && clock < WholeDay - 12f) Spawn();
        for (int i = beasts.Count - 1; i >= 0; i--) Run(beasts[i], Time.deltaTime);
        if (!alone && Time.time > nextBeasts)
        {
            nextBeasts = Time.time + BeastsEvery;
            Coop.TellBeasts();
        }
        if (Time.time > nextSave) Save();
    }

    /// <summary>1 in the middle of the day and 0 at night, with some time in between.</summary>
    float Brightness => clock < Dusk ? clock / Dusk * 0.5f + 0.5f : clock < DaySeconds - Dusk ? 1f : clock < DaySeconds + Dusk ? 1f - (clock - DaySeconds + Dusk) / (2f * Dusk) : clock > WholeDay - Dusk ? 0.5f - (WholeDay - clock) / Dusk * 0.5f : 0f;

    void Sky()
    {
        float light = Mathf.SmoothStep(0f, 1f, Brightness);
        RenderSettings.ambientLight = Color.Lerp(nightLight, dayLight, light);
        Color fog = Color.Lerp(nightFog, dayFog, light);
        // Under the ground there is no daylight in the air either
        Vector3Int c = world.CellAt(eyes.position);
        if (c.y < world.TopOf(c.x, c.z) - 2) fog *= 0.15f;
        shownFog = Color.Lerp(shownFog, fog, 1f - Mathf.Exp(-3f * Time.deltaTime));
        RenderSettings.fogColor = shownFog;
        RenderSettings.fogDensity = Mathf.Lerp(0.05f, 0.022f, light);
        Camera.main.backgroundColor = shownFog;
    }

    Color shownFog = new Color(0.36f, 0.42f, 0.45f);

    void NewDay()
    {
        if (IsNight && !wasNight)
        {
            wasNight = true;
            sound.PlayOneShot(howl, 0.6f);
            game.Tell($"NIGHT {day}\nThey come out of the ground now.\nStay in the light, or behind stone");
        }
        else if (!IsNight && wasNight)
        {
            wasNight = false;
            sound.PlayOneShot(chime);
            if (Time.time - startedAt > 30f) game.Tell($"DAY {day}\nYou made it through the night\n{PlayerProgress.Award(60 + 20 * Mathf.Min(day, 12))}");
        }
        if (shownDay != day)
        {
            shownDay = day;
            if (pick > 0 || sword > 0) DressTools();
        }
    }

    // ---------- This player's hands ----------

    void MakeHandThings()
    {
        // A frame round the block they point at
        var bars = new List<(Vector3, Vector3, BlockWorld.Tile)>();
        const float h = 0.5f, t = 0.012f;
        for (int a = 0; a < 3; a++)
            for (int i = 0; i < 4; i++)
            {
                Vector3 low = Vector3.zero, high = Vector3.zero;
                int b = (a + 1) % 3, c = (a + 2) % 3;
                low[a] = -h; high[a] = h;
                low[b] = (i % 2 == 0 ? -h : h) - t; high[b] = low[b] + 2f * t;
                low[c] = (i / 2 == 0 ? -h : h) - t; high[c] = low[c] + 2f * t;
                bars.Add((low, high, BlockWorld.Tile.Bone));
            }
        frame = Thing("Block Frame", world.transform, BlockWorld.BoxMesh(bars));
        held = Thing("Chosen Block", leftHand, null);
        heldShape = held.GetComponent<MeshFilter>();
        held.localPosition = new Vector3(0f, 0.1f, 0.1f);
        pickModel = Thing("Pickaxe", rightHand, null);
        swordModel = Thing("Sword", rightHand, null);
        DressTools();
        HideHands();
    }

    Transform Thing(string name, Transform on, Mesh mesh)
    {
        var thing = new GameObject(name);
        thing.transform.SetParent(on, false);
        thing.AddComponent<MeshFilter>().sharedMesh = mesh;
        var skin = thing.AddComponent<MeshRenderer>();
        skin.sharedMaterial = world.Blocks;
        skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        skin.allowOcclusionWhenDynamic = false;
        return thing.transform;
    }

    void DressTools()
    {
        BlockWorld.Tile Stuff(int level) => level == 1 ? BlockWorld.Tile.Planks : level == 2 ? BlockWorld.Tile.Stone : level == 3 ? BlockWorld.Tile.Metal : BlockWorld.Tile.Ember;
        BlockWorld.Tile wood = BlockWorld.Tile.Bark, p = Stuff(Mathf.Max(pick, 1)), s = Stuff(Mathf.Max(sword, 1));
        // They point ahead of the hand
        pickModel.GetComponent<MeshFilter>().sharedMesh = BlockWorld.BoxMesh(new[]
        {
            (new Vector3(-0.016f, -0.016f, -0.12f), new Vector3(0.016f, 0.016f, 0.48f), wood),
            (new Vector3(-0.022f, -0.09f, 0.42f), new Vector3(0.022f, 0.09f, 0.47f), p),
            (new Vector3(-0.018f, 0.09f, 0.39f), new Vector3(0.018f, 0.16f, 0.44f), p), (new Vector3(-0.018f, -0.16f, 0.39f), new Vector3(0.018f, -0.09f, 0.44f), p),
            (new Vector3(-0.012f, 0.16f, 0.35f), new Vector3(0.012f, 0.21f, 0.4f), p), (new Vector3(-0.012f, -0.21f, 0.35f), new Vector3(0.012f, -0.16f, 0.4f), p),
        });
        swordModel.GetComponent<MeshFilter>().sharedMesh = BlockWorld.BoxMesh(new[]
        {
            (new Vector3(-0.016f, -0.016f, -0.1f), new Vector3(0.016f, 0.016f, 0.07f), wood),
            (new Vector3(-0.02f, -0.08f, 0.07f), new Vector3(0.02f, 0.08f, 0.1f), wood),
            (new Vector3(-0.009f, -0.032f, 0.1f), new Vector3(0.009f, 0.032f, 0.62f), s), (new Vector3(-0.007f, -0.018f, 0.62f), new Vector3(0.007f, 0.018f, 0.7f), s),
        });
    }

    void HideHands()
    {
        if (frame == null) return;
        frame.gameObject.SetActive(false);
        held.gameObject.SetActive(false);
        pickModel.gameObject.SetActive(false);
        swordModel.gameObject.SetActive(false);
        digShare = 0f;
    }

    void Hands()
    {
        bool open = PlayerMenu.IsOpen;
        Vector3 from = rightHand.position, way = rightHand.forward;
        Beast near = Aimed(from, way, HitReach);
        bool hits = world.Point(from, way, Reach, out Vector3Int cell, out Vector3Int before);
        if (near != null && hits && Vector3.Distance(from, world.CentreOf(cell)) < Vector3.Distance(from, MiddleOf(near)) - 0.9f) near = null; // behind a wall
        bool reachable = hits && near == null;

        // Hitting: with the trigger, or by swinging at it
        Vector3 hand = rightHand.parent.localPosition;
        float speed = (hand - handBefore).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
        handBefore = hand;
        Beast swung = speed > 1.8f && speed < 30f ? beasts.Where(b => !b.Dying && Vector3.Distance(MiddleOf(b), from + way * 0.35f) < 0.75f).FirstOrDefault() : null;
        Beast target = swung ?? (dig.IsPressed() ? near : null);
        if (target != null && Time.time > nextSwing && !CoopLevel.Current.OwnerGun.IsOut) Strike(target);

        if (dig.IsPressed() && reachable && !CoopLevel.Current.OwnerGun.IsOut) DigOn(cell);
        else digShare = 0f;
        if (put.WasPressedThisFrame())
        {
            if (use == BlockWorld.Apple) Eat();
            else if (hits && Put(before)) Buzz(XRNode.RightHand, 0.4f, 0.05f);
        }
        if (next.WasPressedThisFrame() && !NearPet) NextThing();

        frame.gameObject.SetActive(reachable && world.At(cell) != BlockWorld.Rock);
        if (reachable)
        {
            frame.position = world.CentreOf(cell);
            frame.localScale = Vector3.one * (1.012f - 0.8f * Mathf.Clamp01(digShare));
        }
        if (dig.IsPressed() || near != null) toolUntil = Mathf.Max(toolUntil, Time.time + 0.5f);
        bool blade = near != null && sword > 0 || Time.time - swungAt < 0.5f && sword > 0, tool = Time.time < toolUntil;
        float chop = Time.time - swungAt < 0.3f ? Mathf.Sin((Time.time - swungAt) / 0.3f * Mathf.PI) : digShare > 0f ? 0.5f + 0.5f * Mathf.Sin(Time.time * 13f) : 0f;
        pickModel.gameObject.SetActive(tool && !blade && pick > 0);
        swordModel.gameObject.SetActive(tool && blade);
        pickModel.localRotation = swordModel.localRotation = Quaternion.Euler(-40f + 55f * chop, 0f, 0f);
        bool any = bag[use] > 0;
        held.gameObject.SetActive(any && !open);
        if (!any) return;
        heldShape.sharedMesh = world.SmallOf(use);
        held.localScale = Vector3.one * (use == BlockWorld.Torch ? 0.2f : 0.085f);
        held.localRotation = Quaternion.Euler(0f, Time.time * 40f, 0f);
    }

    bool NearPet => CoopLevel.Current.MyPet != null && Vector3.Distance(CoopLevel.Current.MyPet.transform.position, leftHand.position) < 0.35f;

    void DigOn(Vector3Int cell)
    {
        byte kind = world.At(cell);
        if (cell != digging)
        {
            digging = cell;
            digShare = 0f;
        }
        int level = pick;
        float speed = DigSpeed[level];
        if (NeedsPick(kind) > level) speed *= 0.45f;
        else if (NeedsPick(kind) == 0) speed = 1f + (speed - 1f) * 0.5f;
        digShare += Time.deltaTime * speed / Hardness(kind);
        if (Time.time > nextDigSound)
        {
            nextDigSound = Time.time + 0.24f;
            sound.PlayOneShot(NeedsPick(kind) > 0 ? clunk : thud, 0.22f);
            Buzz(XRNode.RightHand, 0.25f, 0.04f);
        }
        if (digShare < 1f) return;
        digShare = 0f;
        nextDigSound = 0f;
        digging = Vector3Int.one * -1;
        if (NeedsPick(kind) > pick) game.Tell($"You need {(NeedsPick(kind) == 3 ? "an" : "a")} {ToolNames[NeedsPick(kind)]} pickaxe\nto get anything out of that");
        Dig(cell);
    }

    static void Buzz(XRNode node, float strength, float seconds) => InputDevices.GetDeviceAtXRNode(node).SendHapticImpulse(0, strength, seconds);

    // ---------- The creatures ----------

    Vector3 MiddleOf(Beast b) => world.transform.TransformPoint((b.Look != null ? b.Look.transform.localPosition : b.Feet) + Vector3.up * (b.Kind == NightBeast.Hound ? 0.6f : 1.1f));

    Beast Aimed(Vector3 from, Vector3 way, float reach)
    {
        Beast best = null;
        float closest = reach;
        foreach (Beast b in beasts)
        {
            if (b.Dying) continue;
            Vector3 to = MiddleOf(b) - from;
            float ahead = Vector3.Dot(to, way);
            if (ahead < 0f || ahead > closest) continue;
            Vector3 off = to - way * ahead;
            if (new Vector2(off.x, off.z).magnitude > 0.5f || Mathf.Abs(off.y) > (b.Kind == NightBeast.Hound ? 0.6f : 1f)) continue;
            closest = ahead;
            best = b;
        }
        return best;
    }

    void Strike(Beast b)
    {
        nextSwing = Time.time + SwingSeconds;
        swungAt = Time.time;
        toolUntil = Time.time + 0.8f;
        Buzz(XRNode.RightHand, 0.8f, 0.1f);
        if (b.Look != null) b.Look.Hurt();
        AudioSource.PlayClipAtPoint(thud, MiddleOf(b), 0.8f);
        if (Boss) Hit(Me, b.Id, HitPower[sword]);
        else Coop.SendSurvivalHit(b.Id, HitPower[sword]);
    }

    /// <summary>The host: somebody hit one of them.</summary>
    public void Hit(long who, byte id, byte power)
    {
        Beast b = beasts.Find(x => x.Id == id);
        if (!Running || b == null || b.Dying || Vector3.Distance(HeadOf(who), MiddleOf(b)) > HitReach + 3f) return;
        b.Health -= Mathf.Min(power, HitPower[HitPower.Length - 1]);
        // It is thrown back
        Vector3 away = b.Feet - world.transform.InverseTransformPoint(HeadOf(who));
        away.y = 0f;
        Shove(b, away.normalized * 0.7f);
        b.NextHit = Mathf.Max(b.NextHit, Time.time + 0.5f);
        if (b.Health > 0f) return;
        b.Dying = true;
        AudioSource.PlayClipAtPoint(growl, MiddleOf(b), 0.8f);
        if (who == Me) Killed();
        else Coop.TellSurvivalKill((ulong)who);
    }

    /// <summary>This player finished one off.</summary>
    public void Killed()
    {
        kills++;
        game.Tell($"{PlayerProgress.Award(12)}");
    }

    void Shove(Beast b, Vector3 by)
    {
        Vector3 to = b.Feet + by;
        int x = Mathf.FloorToInt(to.x), y = Mathf.FloorToInt(b.Feet.y + 0.1f), z = Mathf.FloorToInt(to.z);
        if (BlockWorld.Inside(x, y, z) && !world.IsSolid(x, y, z) && !world.IsSolid(x, y + 1, z)) b.Feet = to;
    }

    IEnumerable<long> Everyone => alone ? new[] { Me } : Coop.PlayerIds;

    Vector3 HeadOf(long who)
    {
        if (who == Me) return eyes.position;
        RemotePlayer friend = Coop.Others.FirstOrDefault(p => (long)p.Id == who);
        return friend != null ? friend.Head.position : Vector3.one * -9999f;
    }

    bool CanBeHunted(long who)
    {
        if (who == Me) return !game.IsDown && !CoopLevel.Current.Spider.CannotSeePlayer;
        RemotePlayer friend = Coop.Others.FirstOrDefault(p => (long)p.Id == who);
        return friend != null && friend.CanBeHunted && world.CellAt(friend.Head.position).y >= 0;
    }

    void Spawn()
    {
        if (Time.time < nextSpawn) return;
        long[] prey = Everyone.Where(CanBeHunted).ToArray();
        int most = Mathf.Min(MostBeasts, 2 + day + prey.Length);
        nextSpawn = Time.time + Mathf.Max(2.5f, 11f - day * 0.8f) * Random.Range(0.7f, 1.2f);
        if (prey.Length == 0 || beasts.Count(b => !b.Dying) >= most) return;
        Vector3 at = world.transform.InverseTransformPoint(HeadOf(prey[Random.Range(0, prey.Length)]));
        for (int i = 0; i < 12; i++)
        {
            float turn = Random.value * Mathf.PI * 2f, far = Random.Range(11f, 19f);
            int x = Mathf.FloorToInt(at.x + Mathf.Cos(turn) * far), z = Mathf.FloorToInt(at.z + Mathf.Sin(turn) * far);
            if (x < 1 || z < 1 || x > BlockWorld.Width - 2 || z > BlockWorld.Width - 2) continue;
            int y = world.TopOf(x, z);
            byte ground = world.At(x, y - 1, z);
            if (ground != BlockWorld.Grass && ground != BlockWorld.Dirt && ground != BlockWorld.Stone) continue; // never on somebody's roof
            if (IsLit(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), 6f)) continue;
            Summon(day >= 2 && Random.value < 0.4f ? NightBeast.Hound : NightBeast.Hollow, new Vector3(x + 0.5f, y, z + 0.5f));
            return;
        }
    }

    bool IsLit(Vector3 at, float within)
    {
        int r = Mathf.CeilToInt(within);
        Vector3Int c = Vector3Int.FloorToInt(at);
        for (int y = -2; y <= 2; y++)
            for (int z = -r; z <= r; z++)
                for (int x = -r; x <= r; x++)
                {
                    byte kind = world.At(c.x + x, c.y + y, c.z + z);
                    if ((kind == BlockWorld.Torch || kind == BlockWorld.Fire) && x * x + z * z <= within * within) return true;
                }
        return false;
    }

    public void Summon(byte kind, Vector3 feet)
    {
        do nextId++; while (beasts.Any(b => b.Id == nextId));
        beasts.Add(new Beast { Id = nextId, Kind = kind, Feet = feet, Told = feet, Health = (kind == NightBeast.Hound ? 5f : 8f) + Mathf.Min(day, 10) * 0.7f, NextHit = Time.time + 1.6f, NextChoice = 0f });
    }

    void Run(Beast b, float dt)
    {
        if (b.Dying || !IsNight)
        {
            b.Dying = true;
            b.Digs = b.Climbs = false;
            if (b.Look != null && b.Look.IsGone) Remove(b);
            return;
        }
        if (Time.time > b.NextChoice)
        {
            b.NextChoice = Time.time + 1f;
            Vector3 here = world.transform.TransformPoint(b.Feet);
            b.Prey = Everyone.Where(CanBeHunted).OrderBy(who => (HeadOf(who) - here).sqrMagnitude).DefaultIfEmpty(-1).First();
        }
        b.Digs = false;
        int x = Mathf.FloorToInt(b.Feet.x), z = Mathf.FloorToInt(b.Feet.z), y = Mathf.FloorToInt(b.Feet.y + 0.05f);
        if (world.At(x, y, z) == BlockWorld.Spikes && Time.time > b.NextSpike)
        {
            b.NextSpike = Time.time + 0.5f;
            b.Health -= 1.5f;
            if (b.Look != null) b.Look.Hurt();
            if (b.Health <= 0f) { b.Dying = true; return; }
        }
        float ground = world.GroundBelow(x, y, z);
        if (b.Prey < 0 || !CanBeHunted(b.Prey))
        {
            b.Climbs = false;
            Drop(b, ground, dt);
            return;
        }
        Vector3 prey = world.transform.InverseTransformPoint(HeadOf(b.Prey));
        Vector3 way = prey - b.Feet;
        float up = way.y - 1.4f; // how much higher they stand
        way.y = 0f;
        float far = way.magnitude;
        way = far > 0.01f ? way / far : Vector3.forward;
        b.Yaw = Mathf.MoveTowardsAngle(b.Yaw, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 260f * dt);
        bool slowed = IsStanding(b, BlockWorld.Spikes);
        float speed = (b.Kind == NightBeast.Hound ? 2.7f : 1.55f) * (1f + Mathf.Min(day, 10) * 0.03f) * (slowed ? 0.35f : 1f);

        float close = b.Kind == NightBeast.Hound ? 1.25f : 1.45f;
        if (far < close && Mathf.Abs(up) < 1.5f && !WallBetween(b.Feet + Vector3.up * 1f, prey))
        {
            b.Climbs = false;
            Drop(b, ground, dt);
            if (Time.time < b.NextHit) return;
            b.NextHit = Time.time + (b.Kind == NightBeast.Hound ? 1f : 1.4f);
            b.Strikes++;
            if (b.Look != null) b.Look.Strike();
            float harm = b.Kind == NightBeast.Hound ? 1.5f : 2.5f;
            if (b.Prey == Me) Hurt(harm);
            else Coop.TellSurvivalHurt((ulong)b.Prey, harm);
            return;
        }

        // They keep a little apart, so that they don't walk as one
        Vector3 push = Vector3.zero;
        foreach (Beast o in beasts)
        {
            if (o == b || o.Dying) continue;
            Vector3 gap = b.Feet - o.Feet;
            gap.y = 0f;
            if (gap.sqrMagnitude < 0.8f) push += (gap.sqrMagnitude < 0.001f ? new Vector3(Random.value - 0.5f, 0f, Random.value - 0.5f) : gap.normalized) * 0.7f;
        }
        Vector3 go = (way + push).normalized * (speed * dt);
        if (far < 0.35f) go = Vector3.zero; // straight below or above them
        Vector3 ahead = b.Feet + go.normalized * 0.45f;
        int ax = Mathf.FloorToInt(ahead.x), az = Mathf.FloorToInt(ahead.z);
        bool moved = ax != x || az != z;
        bool foot = moved && Blocked(ax, y, az), chest = moved && Blocked(ax, y + 1, az);

        if (!foot && !chest)
        {
            b.Climbs = false;
            b.Feet += go;
            // Under somebody who dug down or stands on a pillar
            if (far < 0.9f && up < -1.2f) DigThrough(b, new Vector3Int(x, y - 1, z), dt);
            else if (far < 0.9f && up > 1.2f) DigThrough(b, FirstAbove(x, y, z), dt);
            Drop(b, world.GroundBelow(Mathf.FloorToInt(b.Feet.x), y, Mathf.FloorToInt(b.Feet.z)), dt);
            return;
        }
        if (foot && !chest && !Blocked(ax, y + 2, az) && !Blocked(x, y + 2, z))
        {
            // One block high: it gets up there
            b.Climbs = b.Kind == NightBeast.Hound;
            b.Fall = 0f;
            b.Feet = new Vector3(b.Feet.x, Mathf.Min(b.Feet.y + 3.2f * dt, y + 1.02f), b.Feet.z);
            if (b.Feet.y >= y + 1f) b.Feet += go.normalized * 0.12f;
            return;
        }
        if (b.Kind == NightBeast.Hound && ax >= 0 && az >= 0 && ax < BlockWorld.Width && az < BlockWorld.Width && y < BlockWorld.Height - 2 && !world.IsSolid(x, y + 1, z) && (up > 0.5f || world.TopOf(ax, az) - y < 6))
        {
            b.Climbs = true; // straight up the wall
            b.Fall = 0f;
            b.Feet += Vector3.up * (1.5f * dt);
            return;
        }
        b.Climbs = false;
        Drop(b, ground, dt);
        DigThrough(b, new Vector3Int(ax, chest ? y + 1 : y, az), dt);
    }

    bool IsStanding(Beast b, byte on) => world.At(Mathf.FloorToInt(b.Feet.x), Mathf.FloorToInt(b.Feet.y + 0.05f), Mathf.FloorToInt(b.Feet.z)) == on;
    /// <summary>The edge of the island stops them too.</summary>
    bool Blocked(int x, int y, int z) => x < 0 || z < 0 || x >= BlockWorld.Width || z >= BlockWorld.Width || world.IsSolid(x, y, z);

    Vector3Int FirstAbove(int x, int y, int z)
    {
        for (int i = y + 1; i < BlockWorld.Height; i++) if (world.IsSolid(x, i, z)) return new Vector3Int(x, i, z);
        return Vector3Int.one * -1;
    }

    bool WallBetween(Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        for (float t = 0.15f; t < 1f; t += 0.15f)
        {
            Vector3Int c = Vector3Int.FloorToInt(from + way * t);
            if (world.IsSolid(c.x, c.y, c.z)) return true;
        }
        return false;
    }

    static void Drop(Beast b, float ground, float dt)
    {
        if (b.Feet.y <= ground + 0.02f)
        {
            b.Feet.y = Mathf.Max(b.Feet.y, ground);
            b.Fall = 0f;
            return;
        }
        b.Fall = Mathf.Min(b.Fall + 12f * dt, 14f);
        b.Feet.y = Mathf.Max(ground, b.Feet.y - b.Fall * dt);
    }

    void DigThrough(Beast b, Vector3Int c, float dt)
    {
        byte kind = world.At(c);
        if (!BlockWorld.IsFull(kind) || kind == BlockWorld.Rock || !BlockWorld.Inside(c.x, c.y, c.z)) return;
        b.Digs = true;
        if (b.DigAt != c)
        {
            b.DigAt = c;
            b.DigDone = 0f;
        }
        // Wood holds them for a few seconds, and stone for much longer
        b.DigDone += dt * (b.Kind == NightBeast.Hound ? 0.5f : 1f) / (Hardness(kind) * (NeedsPick(kind) > 0 ? 4.5f : 2.6f));
        if (Time.time > b.Heard)
        {
            b.Heard = Time.time + 0.7f;
            AudioSource.PlayClipAtPoint(thud, world.CentreOf(c), 0.7f);
        }
        if (b.DigDone < 1f) return;
        b.DigDone = 0f;
        Wants(Nobody, BlockWorld.IndexOf(c.x, c.y, c.z), BlockWorld.Air);
    }

    /// <summary>One of them got this player.</summary>
    public void Hurt(float harm)
    {
        if (!Running || game.IsDown || game.IsOver) return;
        health -= Mathf.Clamp(harm, 0f, MostHealth);
        hurtAt = Time.time;
        nextWords = 0f;
        sound.PlayOneShot(squelch, 0.9f);
        sound.PlayOneShot(growl, 0.6f);
        Buzz(XRNode.LeftHand, 0.9f, 0.2f);
        Buzz(XRNode.RightHand, 0.9f, 0.2f);
        if (health > 0f) return;
        health = 0f;
        game.CaughtTogether(IsNight ? $"NIGHT {day} GOT YOU" : "THEY GOT YOU");
    }

    void ShowBeasts()
    {
        for (int i = beasts.Count - 1; i >= 0; i--)
        {
            Beast b = beasts[i];
            if (b.Look == null)
            {
                b.Look = NightBeast.Make(b.Kind, world);
                if (Time.time - startedAt > 3f) AudioSource.PlayClipAtPoint(growl, world.transform.TransformPoint(b.Feet), 0.8f);
            }
            if (!Boss) b.Feet = Vector3.Distance(b.Feet, b.Told) > 4f ? b.Told : Vector3.Lerp(b.Feet, b.Told, 1f - Mathf.Exp(-9f * Time.deltaTime));
            b.Look.Sinks = b.Dying;
            b.Look.Digs = b.Digs;
            Vector3 head = eyes.position;
            float closest = (head - b.Look.transform.position).sqrMagnitude;
            foreach (RemotePlayer p in Coop.Others)
            {
                float far = (p.Head.position - b.Look.transform.position).sqrMagnitude;
                if (far >= closest) continue;
                closest = far;
                head = p.Head.position;
            }
            b.Look.Show(b.Feet, b.Yaw, head, b.Climbs);
        }
    }

    void Remove(Beast b)
    {
        if (b.Look != null) Destroy(b.Look.gameObject);
        beasts.Remove(b);
    }

    void ClearBeasts()
    {
        for (int i = beasts.Count - 1; i >= 0; i--) Remove(beasts[i]);
    }

    // ---------- Bits of a broken block ----------

    void Crumble(Vector3 at, byte kind)
    {
        if ((at - eyes.position).sqrMagnitude > 400f) return;
        while (bits.Count > 18)
        {
            Destroy(bits[0].bit.gameObject);
            bits.RemoveAt(0);
        }
        for (int i = 0; i < 6; i++)
        {
            Transform bit = Thing("Bit", world.transform, world.SmallOf(kind));
            bit.localScale = Vector3.one * Random.Range(0.07f, 0.14f);
            bit.rotation = Random.rotation;
            bits.Add((at + Random.insideUnitSphere * 0.3f, new Vector3(Random.Range(-1f, 1f), Random.Range(0.8f, 2.4f), Random.Range(-1f, 1f)), Time.time + Random.Range(0.5f, 0.9f), bit));
        }
    }

    void MoveBits()
    {
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            var (at, speed, until, bit) = bits[i];
            if (Time.time > until)
            {
                Destroy(bit.gameObject);
                bits.RemoveAt(i);
                continue;
            }
            speed += Vector3.down * (9f * Time.deltaTime);
            at += speed * Time.deltaTime;
            bit.position = at;
            bits[i] = (at, speed, until, bit);
        }
    }

    // ---------- Words next to the left hand ----------

    void Write()
    {
        bool open = PlayerMenu.IsOpen;
        words.gameObject.SetActive(!open && !game.IsDown);
        if (open || game.IsDown) return;
        int full = Mathf.CeilToInt(health);
        float left = IsNight ? WholeDay - clock : DaySeconds - clock;
        string time = $"{(int)left / 60}:{(int)left % 60:00}";
        string colour = health < 3.5f ? "#ff3020" : "#ff7060";
        words.text = $"<color={colour}>HEALTH {new string('|', full * 2)}</color><color=#503030>{new string('|', (MostHealth - full) * 2)}</color>\n"
            + (IsNight ? $"<color=#8090ff>NIGHT {day}</color>  sun in {time}" : $"<color=#ffd070>DAY {day}</color>  night in {time}")
            + (bag[use] > 0 ? $"\n{BlockWorld.Names[use]}: {bag[use]}{(use == BlockWorld.Apple ? "   right grip: eat" : "")}" : "\nYour hands are empty");
    }

    void LateUpdate()
    {
        if (Running && words.gameObject.activeSelf) words.transform.rotation = Quaternion.LookRotation(words.transform.position - eyes.position);
    }
}
