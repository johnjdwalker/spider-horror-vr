using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>
/// Be the Monster: one player turns into the monster. Squeeze the grip on someone's arm or head and pull, and it comes off.
/// The others still have to find the fuses and get out. On their own, a player gets people to hunt.
/// </summary>
public class MonsterMode : MonoBehaviour
{
    const int BotCount = 4;
    const ulong FirstBot = 1000;
    const float GrabHead = 0.34f, GrabArm = 0.3f, PullDistance = 0.38f, RegrowSeconds = 3f;

    [SerializeField] HorrorGame game;
    [SerializeField] Stalker spider;
    [SerializeField] Ghost ghost;
    [SerializeField] Flashlight flashlight;
    [SerializeField] PlayerBody body;
    [SerializeField] PlayerMenu menu;
    [SerializeField] Transform eyes, leftHand, rightHand;
    [Tooltip("Switched off. Whoever is the monster wears a copy.")]
    [SerializeField] MonsterLook look;
    [SerializeField] TornLimb tornLeft, tornRight, tornHead, tornLeftHand, tornRightHand, tornLeg;
    [Tooltip("Where people to hunt can go.")]
    [SerializeField] Transform[] places;

    class Hand
    {
        public Transform At;
        public XRNode Node;
        public InputAction Grip;
        public RemotePlayer Who;
        public int Limb;
        public Vector3 Start; // where it took hold, from the shoulder or the neck
    }

    const float ArmlessSeconds = 20f;
    float armless;
    const float CutSeconds = 0.3f;
    static readonly float[] Blade = { 0.18f, 0.26f, 0.34f, 0.42f, 0.5f, 0.58f, 0.66f, 0.74f, 0.8f }; // along the chainsaw, from the hand
    /// <summary>What the chainsaw cuts, and how close the blade has to be. The body is not in it.</summary>
    static readonly (int limb, float reach)[] Cuts =
    {
        (RemotePlayer.LeftHandBit, 0.1f), (RemotePlayer.RightHandBit, 0.1f), (RemotePlayer.LeftBit, 0.1f), (RemotePlayer.RightBit, 0.1f),
        (RemotePlayer.LeftLegBit, 0.12f), (RemotePlayer.RightLegBit, 0.12f), (RemotePlayer.HeadBit, 0.17f),
    };
    const int Legs = RemotePlayer.LeftLegBit | RemotePlayer.RightLegBit;

    readonly List<Bot> bots = new List<Bot>();
    Hand[] hands;
    MonsterLook mine;
    AudioSource sounds;
    AudioClip rip, scream;
    Color normalAmbient;
    bool anyone, spiderWasGone, ghostWasGone, mannequinWasGone, chaserWasGone, wasDown;
    float safeSince = -1f, aloneWin;
    int heads;
    InputAction saw;
    RemotePlayer cutting;
    float cut;

    static Chaser Chaser => CoopLevel.Current.Chaser;
    /// <summary>Which monster to be.</summary>
    public static readonly string[] Kinds = { "spider", "CHAINSAW ROBOT", "the Stalker", "the deer", "Dr. Bob", "the Listener", "the MIMIC" };
    public const int RobotKind = 1, StalkerKind = 2, DeerKind = 3, BobKind = 4, ListenerKind = 5, MimicKind = 6;
    static int forced = -1; // in a shapeshifter round everyone's choice waits
    public static int Kind
    {
        get => forced >= 0 ? forced : Mathf.Clamp(PlayerPrefs.GetInt("monster.kind", PlayerPrefs.GetInt("monster.robot", 0)), 0, Kinds.Length - 1);
        set { PlayerPrefs.SetInt("monster.kind", value % Kinds.Length); PlayerPrefs.Save(); }
    }
    /// <summary>The robot has a chainsaw for a right hand.</summary>
    public static bool Robot => Kind == RobotKind;
    /// <summary>Playing the mimic, and looking like a player right now.</summary>
    public bool Disguised => IAmMonster && Kind == MimicKind && copying > 0;
    /// <summary>The player this one looks like, plus one.</summary>
    public ushort Copying => Disguised ? copying : (ushort)0;
    ushort copying, copiedLast;
    float nextChange;
    AudioClip change;

    public const float BiteSeconds = 2.5f;
    float bittenUntil;
    bool shapeshifter;

    public bool Sawing => IAmMonster && Robot && saw.IsPressed();

    public bool IAmMonster { get; private set; }
    /// <summary>The limbs this player has lost.</summary>
    public int MyMissing { get; private set; }
    public bool LeftGrip => hands[0].Grip.IsPressed();
    public bool RightGrip => !Robot && hands[1].Grip.IsPressed(); // the robot has its chainsaw there
    public static ulong MyId => Coop.Online ? Coop.LocalId : 0;
    static Sandbox Box => CoopLevel.Current.Sandbox;
    /// <summary>Whom this player can pull apart. In the sandbox that is never a real player.</summary>
    IEnumerable<RemotePlayer> Victims => Box.Running ? Box.Bodies : Coop.Others.Concat(bots.Where(b => b != null).Select(b => b.GetComponent<RemotePlayer>()));
    public bool Holds(int side) => hands[side].Who != null;
    public bool HasHand(int side) => IAmMonster || CoopLevel.Current.Rip.CanGrip(side);

    static MapVote Vote => CoopLevel.Current.Vote;

    public string Label
    {
        get
        {
            string itsHim = !anyone ? "" : shapeshifter ? "One of you is a shapeshifter" : Coop.SecondMonster >= 0 ? $"{Coop.NameOf((ulong)Coop.MonsterId)} and {Coop.NameOf((ulong)Coop.SecondMonster)} are the monsters" : $"{Coop.NameOf((ulong)Coop.MonsterId)} is the monster";
            if (Coop.InRoulette) return "Not in Russian roulette";
            if (Coop.InRace || Coop.InSimon || Coop.InNight) return "Not in this game mode";
            if (Box.Running) return "Pick a monster in the sandbox menu";
            if (Coop.InMonsterServer) return Vote.Running ? "Vote in the padded room" : IAmMonster ? "End the round and vote again" : anyone ? itsHim : "A round is starting";
            if (Vote.Running) return Vote.Asker == (long)MyId ? "Call off the vote" : Coop.IsHost ? "Stop and play normally" : "Vote for a map first";
            return IAmMonster ? Coop.Online ? "End the round and vote again" : "Turn back into a person" : anyone ? itsHim : "Turn into the monster";
        }
    }

    public string AloneLabel => IAmMonster || Vote.Running ? Label : "Play alone";

    void Awake()
    {
        hands = new[]
        {
            new Hand { At = leftHand, Node = XRNode.LeftHand, Grip = new InputAction("Rip Left", InputActionType.Button, "<XRController>{LeftHand}/{GripButton}") },
            new Hand { At = rightHand, Node = XRNode.RightHand, Grip = new InputAction("Rip Right", InputActionType.Button, "<XRController>{RightHand}/{GripButton}") },
        };
        foreach (Hand hand in hands) hand.Grip.Enable();
        saw = new InputAction("Chainsaw", InputActionType.Button, "<XRController>{RightHand}/{TriggerButton}");
        saw.AddBinding("<Keyboard>/t");
        saw.Enable();
        sounds = gameObject.AddComponent<AudioSource>();
        rip = ProceduralSounds.Rip();
        scream = ProceduralSounds.Shriek();
        change = ProceduralSounds.Squelch();
        forced = -1;
    }

    void OnDestroy()
    {
        foreach (Hand hand in hands) hand.Grip.Dispose();
        saw.Dispose();
    }

    /// <summary>The menu's line. Becoming the monster starts with a vote on the map.</summary>
    public void Press()
    {
        if (Box.Running) return;
        if (CoopLevel.Current.Race.Running || CoopLevel.Current.Simon.Running || CoopLevel.Current.Night.Running || CoopLevel.Current.Survival.Running)
        {
            game.Tell("Leave this game mode first");
            return;
        }
        if (Coop.InMonsterServer && !IAmMonster) return; // there the game draws who is next
        if (Coop.Online) Coop.AskMonster(!IAmMonster && !Vote.Running);
        else if (Vote.Running) Vote.Cancel();
        else if (IAmMonster) Changed(-1);
        else Vote.Open(0);
    }

    static Mannequin Doll => CoopLevel.Current.Mannequin;
    static string How => Kind == MimicKind ? "You look like a player. Fool them, then pull\nthe right trigger to turn into the skinwalker" : Robot ? "Hold the right trigger and saw off their limbs" : "Grip an arm or a head, and pull";

    /// <summary>Someone became the monster, or nobody is any more (-1).</summary>
    public void Changed(long id, long second = -1, Coop.Way way = Coop.Way.One)
    {
        bool now = id >= 0, me = now && ((ulong)id == MyId || second >= 0 && (ulong)second == MyId);
        shapeshifter = now && way == Coop.Way.Shapeshifter;
        forced = shapeshifter ? MimicKind : -1;
        // Their own game's monsters stay out of it.
        if (now != anyone && !Coop.IsGuest)
        {
            if (now)
            {
                spiderWasGone = spider.IsGone;
                ghostWasGone = ghost.IsGone;
                spider.Vanish();
                ghost.Vanish();
                mannequinWasGone = Doll.IsGone;
                Doll.Vanish();
                chaserWasGone = Chaser == null || Chaser.IsGone;
                if (!chaserWasGone) Chaser.Vanish();
            }
            else
            {
                if (!spiderWasGone) spider.BringBack();
                if (!ghostWasGone) ghost.BringBack();
                if (!mannequinWasGone) Doll.BringBack();
                if (!chaserWasGone) Chaser.BringBack();
            }
        }
        anyone = now;
        if (me != IAmMonster) Become(me);
        string both = second < 0 ? "" : $"{Coop.NameOf((ulong)id)} AND {Coop.NameOf((ulong)second)} ARE THE MONSTERS";
        if (me && second >= 0) game.Tell($"{both}\n{How}");
        else if (now && !me && shapeshifter) game.Tell("ONE OF YOU IS A SHAPESHIFTER\nFuses, generators, and trust nobody");
        else if (now && second >= 0) game.Tell($"{both}\nFuses, generators, and get out");
        else if (me) game.Tell(Coop.Online ? $"YOU ARE THE MONSTER\n{How}" : $"YOU ARE THE MONSTER\nHunt them down. {How}");
        else if (now) game.Tell($"{Coop.NameOf((ulong)id)} IS THE MONSTER\nFuses, generators, and get out");
        else game.Tell("The monster is a person again");
    }

    void Become(bool monster)
    {
        IAmMonster = monster;
        heads = 0;
        Regrow();
        copying = monster && Kind == MimicKind ? (ushort)(MyId + 1) : (ushort)0; // starts out as itself
        copiedLast = copying;
        body.Hidden = monster && copying == 0;
        if (monster)
        {
            normalAmbient = RenderSettings.ambientLight;
            RenderSettings.ambientLight = normalAmbient * 1.6f + new Color(0.16f, 0.03f, 0.02f); // sees in the dark
            mine = MakeLook();
            mine.Wear(eyes, leftHand, rightHand, true);
            mine.gameObject.SetActive(copying == 0);
        }
        else
        {
            RenderSettings.ambientLight = normalAmbient;
            Destroy(mine.gameObject);
            menu.MonsterSpeed = 1f;
            foreach (Hand hand in hands) LetGo(hand);
        }

        foreach (Bot bot in bots) if (bot != null) Destroy(bot.gameObject);
        bots.Clear();
        if (!monster || Coop.Online || Box.Running) return;
        for (int i = 0; i < BotCount; i++)
            bots.Add(Bot.Add(CoopLevel.Current.AddPlayer(FirstBot + (ulong)i), places, eyes, i + 1));
    }

    /// <summary>In the sandbox anyone can be any monster, and a person again (-1). Nobody else's game changes.</summary>
    public void BeInSandbox(int kind)
    {
        if (kind >= 0) Kind = kind;
        if (kind >= 0 != IAmMonster) Become(kind >= 0);
        if (kind >= 0) game.Tell($"YOU ARE {(kind == 0 || kind == RobotKind ? "THE " : "")}{Kinds[kind].ToUpper()}\n{How}");
    }

    public MonsterLook MakeLook() => Instantiate(look);

    /// <summary>A copy of a limb, for one that comes off.</summary>
    public TornLimb Torn(int limb)
    {
        switch (limb)
        {
            case RemotePlayer.HeadBit: return tornHead;
            case RemotePlayer.LeftBit: return tornLeft;
            case RemotePlayer.RightBit: return tornRight;
            case RemotePlayer.LeftHandBit: return tornLeftHand;
            case RemotePlayer.RightHandBit: return tornRightHand;
            default: return tornLeg;
        }
    }

    void Update()
    {
        // The hand with the light is gone, or is a claw, or has put it away.
        if (!IAmMonster) menu.MonsterSpeed = (MyMissing & Legs) != 0 ? 0.6f : Time.time < bittenUntil ? 0.55f : 1f; // hopping, or a little spider on the leg
        flashlight.Blocked = IAmMonster && !Disguised || (MyMissing & (RemotePlayer.RightBit | RemotePlayer.RightHandBit)) != 0 || CoopLevel.Current.Rip.Active || Box.Running || CoopLevel.Current.Race.Riding || CoopLevel.Current.Simon.Running;
        if (IAmMonster) Hunt();
        else if (Box.Running && !game.IsDown) PullLimbs();
        else foreach (Hand hand in hands) LetGo(hand);
        if (IAmMonster && !Coop.Online && !game.IsOver && bots.Count > 0 && bots.All(b => b.Down))
        {
            aloneWin += Time.deltaTime;
            if (aloneWin > 3f)
            {
                MapVote.VoteNext = true;
                game.MonsterWon();
            }
        }
        if (MyMissing == 0)
        {
            armless = 0f;
            return;
        }
        // Someone who moves on their arms can't get to the safe room without them.
        const int arms = RemotePlayer.LeftBit | RemotePlayer.RightBit;
        armless = GorillaMove.Active && !game.IsDown && (MyMissing & arms) == arms ? armless + Time.deltaTime : 0f;
        if (armless > ArmlessSeconds)
        {
            Regrow();
            game.Tell("YOUR ARMS GREW BACK");
            return;
        }

        // Arms grow back in the safe room, and everything does after waking up in it.
        bool wokeUp = wasDown && !game.IsDown;
        wasDown = game.IsDown;
        if (game.IsDown || !spider.IsSafe(eyes.position)) safeSince = -1f;
        else if (safeSince < 0f) safeSince = Time.time;
        if (wokeUp || safeSince >= 0f && Time.time - safeSince > RegrowSeconds) Regrow();
    }

    void Regrow()
    {
        MyMissing = 0;
        body.Missing = 0;
        wasDown = false;
        safeSince = -1f;
    }

    // ---------- The monster's side ----------

    void Hunt()
    {
        if (Kind == MimicKind && saw.WasPressedThisFrame() && !PlayerMenu.IsOpen && Time.time > nextChange) Shift();
        if (Kind != MimicKind && copying > 0) // picked another monster in the menu
        {
            copying = 0;
            Dress();
        }
        if (Disguised)
        {
            menu.MonsterSpeed = 1f;
            return;
        }
        bool lit = Coop.Others.Any(p => p.Illuminates(eyes.position) || p.Illuminates(eyes.position + Vector3.down * 0.7f));
        menu.MonsterSpeed = lit ? 0.45f : 1.5f;
        mine.Show(Kind, Sawing, PlayerProgress.Monster.Chosen);
        Saw();
        mine.Threat = lit || hands.Any(h => h.Who != null) ? 1f : 0f;

        PullLimbs();
    }

    /// <summary>Grip and pull. In the sandbox people do it as well.</summary>
    void PullLimbs()
    {
        for (int i = 0; i < 2; i++)
        {
            Hand hand = hands[i];
            bool free = IAmMonster ? !(Robot && i == 1) : HasHand(i) && !(Box.GunOut && i == 1) && !CoopLevel.Current.Rip.Holding;
            if (hand.Grip.WasPressedThisFrame() && free && !Box.Takes(i)) Grab(hand);
            if (hand.Who == null) continue;
            if (!hand.Grip.IsPressed() || !CanTouch(hand.Who) || (hand.Who.Missing & hand.Limb) != 0)
            {
                LetGo(hand);
                continue;
            }
            Vector3 reach = hand.At.position - hand.Who.Joint(hand.Limb);
            // A limp body comes along with the hand, so only a hard pull takes something off.
            float pulled = hand.Who.Doll != null ? reach.magnitude - hand.Start.magnitude : Vector3.Distance(reach, hand.Start);
            Shake(hand, Mathf.Clamp01(0.2f + pulled / PullDistance * 0.6f), 0.05f);
            if (pulled > PullDistance) RipOff(hand);
        }
    }

    /// <summary>The mimic: from a player into the skinwalker, and from that into the next player.</summary>
    void Shift()
    {
        nextChange = Time.time + 0.6f;
        if (copying > 0) copying = 0;
        else
        {
            var looks = Coop.Others.Where(p => !p.IsMonster).Select(p => (ushort)(p.Id + 1)).Append((ushort)(MyId + 1)).OrderBy(id => id).ToList();
            copying = looks.FirstOrDefault(id => id > copiedLast);
            if (copying == 0) copying = looks[0];
            copiedLast = copying;
        }
        Dress();
        game.Tell(copying == 0 ? "YOU ARE THE SKINWALKER\nGrip an arm or a head, and pull" : copying == MyId + 1 ? "YOU LOOK LIKE YOURSELF AGAIN" : $"YOU LOOK LIKE {Coop.NameOf((ulong)copying - 1).ToUpper()}");
    }

    void Dress()
    {
        foreach (Hand hand in hands) LetGo(hand);
        body.Hidden = copying == 0;
        mine.gameObject.SetActive(copying == 0);
        AudioSource.PlayClipAtPoint(change, eyes.position);
    }

    /// <summary>The little spider of the monster has bitten this player: slow for a moment.</summary>
    public void Bitten()
    {
        if (IAmMonster || game.IsDown) return;
        bittenUntil = Time.time + BiteSeconds;
        foreach (Hand hand in hands) Shake(hand, 0.7f, 0.25f);
        sounds.PlayOneShot(change);
        game.Tell("A LITTLE SPIDER BIT YOU");
    }

    /// <summary>Whom a little spider can go for.</summary>
    public IEnumerable<RemotePlayer> Bitable => Victims.Where(CanTouch);

    bool CanTouch(RemotePlayer who) => who != null && !who.IsMonster && !who.IsDown && (Box.Running || !spider.IsSafe(who.Head.position));

    /// <summary>In the sandbox: a limb right at the hand, rather than the body.</summary>
    public bool IsLimbNear(Vector3 at) => Nearest(at, 0.2f, 0.12f, out _) != null;

    RemotePlayer Nearest(Vector3 at, float headReach, float armReach, out int limb)
    {
        float best = 1f; // compared as a share of how close each part has to be
        RemotePlayer found = null;
        limb = 0;
        foreach (RemotePlayer who in Victims)
        {
            if (!CanTouch(who)) continue;
            foreach (int part in new[] { RemotePlayer.HeadBit, RemotePlayer.LeftBit, RemotePlayer.RightBit })
            {
                if ((who.Missing & part) != 0) continue;
                // The arm as it is bent, or the straight line that a friend's arm stretches along
                float share = Mathf.Min(who.DistanceTo(part, at), who.SawDistance(part, at)) / (part == RemotePlayer.HeadBit ? headReach : armReach);
                if (share >= best) continue;
                best = share;
                found = who;
                limb = part;
            }
        }
        return found;
    }

    void Grab(Hand hand)
    {
        bool person = !IAmMonster;
        RemotePlayer found = Nearest(hand.At.position, person ? 0.2f : GrabHead, person ? 0.14f : GrabArm, out int limb);
        if (found == null) return;
        hand.Who = found;
        hand.Limb = limb;
        hand.Start = hand.At.position - found.Joint(limb);
        found.Hold(limb, hand.At);
        Shake(hand, 0.6f, 0.08f);
    }

    static void LetGo(Hand hand)
    {
        if (hand.Who != null) hand.Who.Hold(hand.Limb, null);
        hand.Who = null;
    }

    void RipOff(Hand hand)
    {
        RemotePlayer who = hand.Who;
        int limb = hand.Limb;
        byte side = (byte)(hand == hands[0] ? 0 : 1);
        TakeOff(who, limb, side, "RIPPED OFF");
        LetGo(hand);
        Shake(hand, 1f, 0.3f);
    }

    /// <summary>The chainsaw goes through any limb it is held against for a moment. It does nothing to the body.</summary>
    void Saw()
    {
        if (!Sawing)
        {
            cutting = null;
            return;
        }
        Hand hand = hands[1];
        Shake(hand, 0.25f, 0.05f);
        RemotePlayer found = null;
        int limb = 0;
        float best = 1f;
        foreach (RemotePlayer who in Victims)
        {
            if (!CanTouch(who)) continue;
            foreach (float along in Blade)
            {
                Vector3 point = hand.At.TransformPoint(0f, 0f, along);
                foreach (var (part, reach) in Cuts)
                {
                    // Nobody loses both legs: they have to stand on something.
                    if ((who.Missing & part) != 0 || (part & Legs) != 0 && !who.CanLoseLeg) continue;
                    float share = who.SawDistance(part, point) / reach;
                    if (share >= best) continue;
                    best = share;
                    found = who;
                    limb = part;
                }
            }
        }
        if (found != cutting)
        {
            cutting = found;
            cut = 0f;
        }
        if (found == null) return;
        cut += Time.deltaTime;
        Shake(hand, 0.9f, 0.05f);
        if (cut < CutSeconds) return;
        cut = 0f;
        TakeOff(found, limb, 1, "SAWN OFF");
    }

    void TakeOff(RemotePlayer who, int limb, byte side, string how)
    {
        Ripped(MyId, who.Id, limb, side);
        var bot = who.GetComponent<Bot>();
        var npc = who.GetComponent<SandboxNpc>();
        if (npc != null)
        {
            npc.Lose(limb);
            game.Tell($"{Name(limb)} {how}"); // no XP for this
            return;
        }
        if (bot != null) bot.Lose(limb);
        else Coop.SendRip(who.Id, (byte)limb, side);
        if (limb == RemotePlayer.HeadBit) heads++;
        bool arm = limb == RemotePlayer.LeftBit || limb == RemotePlayer.RightBit;
        game.Tell((limb == RemotePlayer.HeadBit ? $"HEAD {how}\nThat makes {heads}" : $"{Name(limb)} {how}") + "\n" + PlayerProgress.Award(limb == RemotePlayer.HeadBit ? 25 : arm ? 10 : 5));
    }

    /// <summary>Shot off, so nobody holds it.</summary>
    public void BlowOff(SandboxNpc npc, int limb, Vector3 way)
    {
        RemotePlayer who = npc.Player;
        if ((who.Missing & limb) != 0) return;
        who.Body.LimbPlace(limb, out Vector3 at, out Quaternion turn);
        who.LoseNow(limb);
        npc.Lose(limb);
        var push = new GameObject("Push").transform;
        push.SetPositionAndRotation(at + way * 0.2f, turn);
        Destroy(push.gameObject, 0.1f); // and then it falls
        TornLimb piece = TornLimb.Tear(Torn(limb), at, turn, push, () => false, who.Body.Stump(limb));
        piece.Paint(PlayerProgress.Gloves.At(who.Pose.Gloves).Now, PlayerProgress.Cloth(who.Pose.Jacket, who.Pose.Hoodie));
        AudioSource.PlayClipAtPoint(rip, at);
        Gore.Splash(at, way);
    }

    static string Name(int limb) => limb == RemotePlayer.HeadBit ? "HEAD" : (limb & Legs) != 0 ? "LEG" : (limb & (RemotePlayer.LeftHandBit | RemotePlayer.RightHandBit)) != 0 ? "HAND" : "ARM";

    static void Shake(Hand hand, float strength, float seconds) =>
        InputDevices.GetDeviceAtXRNode(hand.Node).SendHapticImpulse(0, strength, seconds);

    // ---------- What everyone sees ----------

    /// <summary>A limb came off someone, maybe this player.</summary>
    public void Ripped(ulong monster, ulong victim, int limb, byte side)
    {
        bool byMe = monster == MyId, isMe = victim == MyId && !byMe;
        RemotePlayer who = isMe ? null : Victims.FirstOrDefault(p => p.Id == victim);
        RemotePlayer beast = byMe ? null : Coop.Others.FirstOrDefault(p => p.Id == monster);
        if (!isMe && who == null || !byMe && beast == null) return;
        PlayerBody torn = isMe ? body : who.Body;

        Transform hand = byMe ? hands[side].At : beast.HandAt(side);
        System.Func<bool> held;
        if (byMe) held = () => (IAmMonster || Box.Running) && hands[side].Grip.IsPressed() && !(Robot && side == 1);
        else held = () => beast != null && beast.Grips(side);

        bool handless = ((isMe ? MyMissing : who.Missing) & limb << 3) != 0 && limb < RemotePlayer.HeadBit; // an arm whose hand was off already
        torn.LimbPlace(limb, out Vector3 at, out Quaternion turn);
        if (isMe)
        {
            MyMissing |= limb;
            body.Missing = MyMissing;
        }
        else who.LoseNow(limb);
        TornLimb piece = TornLimb.Tear(Torn(limb), at, turn, hand, held, torn.Stump(limb));
        if (handless) piece.LoseHand();
        if (Box.Running && who != null) piece.Paint(PlayerProgress.Gloves.At(who.Pose.Gloves).Now, PlayerProgress.Cloth(who.Pose.Jacket, who.Pose.Hoodie));

        AudioSource.PlayClipAtPoint(rip, at);
        AudioSource.PlayClipAtPoint(scream, at, 0.6f);
        if (!isMe) return;
        if (limb == RemotePlayer.HeadBit) game.LoseHead();
        else if (GorillaMove.Active && !CoopLevel.Current.Rip.HasArm(0) && !CoopLevel.Current.Rip.HasArm(1)) game.Tell($"NO ARMS, SO YOU CAN'T MOVE\nThey grow back in {ArmlessSeconds:0} seconds");
        else game.Tell($"YOUR {Name(limb)} CAME OFF\nIt grows back in the safe room");
    }
}
