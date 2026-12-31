using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>The level's side of playing together: what to send about this player, and the friends' bodies.</summary>
[DefaultExecutionOrder(-20)]
public class CoopLevel : MonoBehaviour
{
    [SerializeField] HorrorGame game;
    [SerializeField] Stalker spider;
    [SerializeField] Ghost ghost;
    [Tooltip("The deer or Dr. Bob. Not on every map.")]
    [SerializeField] Chaser chaser;
    [SerializeField] Mannequin mannequin;
    [SerializeField] Flashlight flashlight;
    [SerializeField] PlayerBody body;
    [SerializeField] MonsterMode monster;
    [SerializeField] SelfRip rip;
    [SerializeField] MapVote vote;
    [SerializeField] Roulette roulette;
    [SerializeField] Sandbox sandbox;
    [SerializeField] Race race;
    [SerializeField] SimonSays simon;
    [SerializeField] NightShift night;
    [SerializeField] Survival survival;
    [SerializeField] OwnerGun ownerGun;
    [SerializeField] Finds finds;
    [SerializeField] Transform rig, eyes, leftHand, rightHand;
    [Tooltip("A friend's body, switched off. Each friend gets a copy.")]
    [SerializeField] RemotePlayer friend;

    [Header("Broken bottles and mugs")]
    [SerializeField] Transform level;
    [SerializeField] Material toxic;
    [SerializeField] Mesh ball;
    [Tooltip("The wall in front of the game modes. Only the hospital has it.")]
    [SerializeField] SwingOpen lever;

    [Tooltip("Switched off. Everyone who has a pet gets a copy.")]
    [SerializeField] Pet petModel;

    LooseThing[] things;
    Pet myPet;
    public Pet PetModel => petModel;
    public Pet MyPet => myPet;
    public Transform Eyes => eyes;

    public Transform LeftHand => leftHand;
    public Transform RightHand => rightHand;
    public SwingOpen Lever => lever;

    /// <summary>This player threw it, and it broke.</summary>
    public void Break(LooseThing thing, Vector3 at)
    {
        int id = System.Array.IndexOf(things, thing);
        if (id < 0 || id > 255) return;
        Coop.SendBreak((byte)id, at);
        Broke(id, at);
    }

    public void Broke(int id, Vector3 at)
    {
        if (id < things.Length && things[id] != null && things[id].gameObject.activeSelf) Puddle.Spill(things[id], at, level, toxic, ball);
    }

    public static CoopLevel Current { get; private set; }
    /// <summary>What had been taken in the lobby before this player joined it.</summary>
    public static int[] StartWith { get; set; }
    /// <summary>The secret wall was open already.</summary>
    public static bool StartOpen { get; set; }

    public HorrorGame Game => game;
    public Stalker Spider => spider;
    public Ghost Ghost => ghost;
    public Mannequin Mannequin => mannequin;
    public PlayerBody Body => body;

    /// <summary>No wall or furniture between two points.</summary>
    public bool IsClear(Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        foreach (RaycastHit hit in Physics.RaycastAll(from, way, way.magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (hit.transform.IsChildOf(level) && hit.distance < way.magnitude - 0.3f) return false;
        return true;
    }
    public MonsterMode Monster => monster;
    public SelfRip Rip => rip;
    public Chaser Chaser => chaser;
    /// <summary>The imposter of this map says back what people said.</summary>
    public bool Copies => chaser is Imposter;
    /// <summary>The microphone matters on this map, also without friends.</summary>
    public bool Listens => chaser != null && (chaser.Hears || Copies);
    public MapVote Vote => vote;
    public Roulette Roulette => roulette;
    public Sandbox Sandbox => sandbox;
    public Race Race => race;
    public SimonSays Simon => simon;
    public NightShift Night => night;
    public Survival Survival => survival;
    public OwnerGun OwnerGun => ownerGun;
    public Finds Finds => finds;

    /// <summary>Someone's health heart brought them back. The monsters are far away again, and leave everyone alone for a moment. Only the host's game does this.</summary>
    public void MonstersHome()
    {
        const float rest = 9f;
        if (!spider.IsGone && !spider.IsBanned) spider.Ban(rest);
        if (ghost.IsHere && !ghost.IsGone) ghost.Ban(rest * 2f);
        if (mannequin.IsHere && !mannequin.IsGone) mannequin.Ban(rest * 2f);
        if (chaser != null && !chaser.IsGone && !chaser.IsBanned) chaser.Ban(rest);
    }


    public void WriteMonsters(BinaryWriter w)
    {
        spider.WriteState(w);
        ghost.WriteState(w);
        mannequin.WriteState(w);
        if (chaser != null) chaser.WriteState(w);
    }

    public void ReadMonsters(BinaryReader r)
    {
        spider.ReadState(r);
        ghost.ReadState(r);
        mannequin.ReadState(r);
        if (chaser != null) chaser.ReadState(r);
    }

    /// <summary>A guest who owns the game used their mod menu.</summary>
    public void Apply(Coop.Mod what, float value)
    {
        switch (what)
        {
            case Coop.Mod.BanGhost: ghost.Ban(Mathf.Clamp(value, 0f, 120f)); break;
            case Coop.Mod.VanishGhost: ghost.Vanish(); break;
            case Coop.Mod.ReturnGhost: ghost.BringBack(); break;
            case Coop.Mod.BanMannequin: mannequin.Ban(Mathf.Clamp(value, 0f, 120f)); break;
            case Coop.Mod.VanishMannequin: mannequin.Vanish(); break;
            case Coop.Mod.ReturnMannequin: mannequin.BringBack(); break;
            case Coop.Mod.BanChaser: if (chaser != null) chaser.Ban(Mathf.Clamp(value, 0f, 120f)); break;
            case Coop.Mod.VanishChaser: if (chaser != null) chaser.Vanish(); break;
            case Coop.Mod.ReturnChaser: if (chaser != null) chaser.BringBack(); break;
            default: spider.Apply(what, value); break;
        }
    }

    void Awake()
    {
        Current = this;
        Echo.Forget(); // nothing anyone said outlives the level
        // The same order on every headset, so a number means the same thing to everyone.
        things = FindObjectsByType<LooseThing>(FindObjectsInactive.Include)
            .OrderBy(t => t.name).ThenBy(t => t.transform.position.x).ThenBy(t => t.transform.position.z).ToArray();
        Coop.LevelReady(this);
    }

    void Start()
    {
        if (Coop.Online) game.GoToStart();
        if (StartWith == null) return;
        foreach (int id in StartWith) game.AlreadyTaken(id);
        StartWith = null;
        if (StartOpen && lever != null) lever.Set(true);
        StartOpen = false;
    }

    void OnDestroy() => Echo.Forget();

    /// <summary>What this player wears, for someone who looks like them.</summary>
    public PlayerPose MyClothes() => new PlayerPose
    {
        Beam = PlayerProgress.Beam.Chosen, Gloves = PlayerProgress.Gloves.Chosen, Jacket = PlayerProgress.Jacket.Chosen, Hat = PlayerProgress.Hat.Chosen, Watch = PlayerProgress.Watch.Chosen,
        Hoodie = PlayerProgress.Hoodie.Chosen, Pants = PlayerProgress.Pants.Chosen, Shoes = PlayerProgress.Shoes.Chosen,
    };

    void Update()
    {
        Pet.Keep(ref myPet, PlayerProgress.Pet.Chosen);
        if (myPet != null) myPet.Mine(eyes, leftHand, rightHand, MyFloor);
    }

    float MyFloor => roulette.Running ? roulette.Middle.y : rig.position.y;

    // ---------- This player's own body, when they die ----------

    const ulong OwnCorpse = 5000; // bots have numbers from 1000, and their names aren't shown
    const float StepBack = 1.3f;
    RemotePlayer corpse;
    Renderer[] unseen;
    Vector3 watchFrom;
    bool holdStill;
    /// <summary>Their body lies there, limp.</summary>
    public RemotePlayer Corpse => corpse;

    /// <summary>
    /// The body drops and tumbles like a rag doll, and the player looks on from a step behind it. The view itself never tumbles,
    /// because that makes people sick in a headset.
    /// </summary>
    public void Fall(bool headless, bool stepBack)
    {
        GetUp();
        StartCoroutine(Drop(headless));
        unseen = body.GetComponentsInChildren<Renderer>(true).Concat(leftHand.GetComponentsInChildren<Renderer>(true)).Concat(rightHand.GetComponentsInChildren<Renderer>(true)).ToArray();
        foreach (Renderer one in unseen) one.forceRenderingOff = true;
        holdStill = stepBack;
        if (!stepBack) return;
        Vector3 back = -Vector3.ProjectOnPlane(eyes.forward, Vector3.up).normalized * StepBack;
        float free = StepBack;
        foreach (RaycastHit hit in Physics.SphereCastAll(eyes.position, 0.2f, back, StepBack, ~0, QueryTriggerInteraction.Ignore))
            if (hit.transform.IsChildOf(level)) free = Mathf.Min(free, Mathf.Max(0f, hit.distance - 0.05f));
        watchFrom = rig.position + back.normalized * free;
        rig.position = watchFrom;
    }

    System.Collections.IEnumerator Drop(bool headless)
    {
        PlayerPose pose = MyPose();
        pose.Down = pose.LightOn = pose.Riding = pose.Monster = false;
        pose.Things.Clear();
        pose.Copies = pose.Pet = 0;
        pose.Missing = (byte)(pose.Missing & ~(RemotePlayer.HeadBit | RemotePlayer.OwnHeadBit));
        corpse = AddPlayer(OwnCorpse);
        corpse.Follow(pose);
        yield return null; // so that the body has the right shape before it goes limp
        if (corpse == null) yield break;
        if (headless) corpse.Keep(pose.Missing | RemotePlayer.HeadBit);
        pose.Down = true;
        corpse.Follow(pose);
    }

    /// <summary>In one piece again.</summary>
    public void GetUp()
    {
        holdStill = false;
        if (corpse != null) Destroy(corpse.gameObject);
        corpse = null;
        if (unseen != null) foreach (Renderer one in unseen) if (one != null) one.forceRenderingOff = false;
        unseen = null;
    }

    void LateUpdate()
    {
        if (holdStill) rig.position = watchFrom;
    }

    public RemotePlayer AddPlayer(ulong id)
    {
        RemotePlayer added = Instantiate(friend);
        added.name = $"Friend {id}";
        added.Id = id;
        added.gameObject.SetActive(true);
        return added;
    }

    public PlayerPose MyPose()
    {
        var pose = new PlayerPose
        {
            Floor = MyFloor, GunHand = sandbox.GunOut || ownerGun.IsOut ? (byte)2 : roulette.GunHand,
            Head = eyes.position, HeadTurn = eyes.rotation,
            Left = leftHand.position, LeftTurn = leftHand.rotation,
            Right = rightHand.position, RightTurn = rightHand.rotation,
            LightOn = flashlight.IsOn, FistClosed = body.HandClosed, Unseen = spider.CannotSeePlayer, Owner = PlayerMenu.IsOwner, Down = game.IsDown,
            Legless = GorillaMove.Active, Monster = monster.IAmMonster, LeftGrip = monster.LeftGrip, RightGrip = monster.RightGrip, Missing = (byte)(monster.MyMissing | (rip.HeadOff ? RemotePlayer.HeadBit | RemotePlayer.OwnHeadBit : 0)), Limbs = rip.Limbs, Fingers = rip.Fingers, Bare = rip.Active || sandbox.Running || simon.Running,
            Score = PlayerProgress.Score, Level = (ushort)PlayerProgress.Level,
            Beam = PlayerProgress.Beam.Chosen, Gloves = PlayerProgress.Gloves.Chosen, Jacket = PlayerProgress.Jacket.Chosen,
            Hat = PlayerProgress.Hat.Chosen, Watch = PlayerProgress.Watch.Chosen, Gun = PlayerProgress.Gun.Chosen, Skin = PlayerProgress.Monster.Chosen,
            Hoodie = PlayerProgress.Hoodie.Chosen, Pants = PlayerProgress.Pants.Chosen, Shoes = PlayerProgress.Shoes.Chosen,
            Kind = (byte)(sandbox.GunOut ? sandbox.Gun : ownerGun.IsOut ? Sandbox.Revolver : MonsterMode.Kind), Sawing = monster.Sawing, Noise = (byte)Mathf.RoundToInt(Voice.Noise * 100f), Copies = monster.Copying,
        };
        if (myPet != null) myPet.Write(pose);
        if (race.Riding) race.Fill(pose);
        for (int i = 0; i < things.Length && pose.Things.Count < 6; i++)
            if (things[i] != null && things[i].IsMine)
                pose.Things.Add(new PlayerPose.Held { Thing = (byte)i, At = things[i].transform.position, Turn = things[i].transform.rotation });
        return pose;
    }

    public void FollowThings(PlayerPose pose)
    {
        foreach (PlayerPose.Held held in pose.Things)
            if (held.Thing < things.Length && things[held.Thing] != null) things[held.Thing].FollowFriend(held.At, held.Turn);
    }

    /// <summary>Everyone the spider can go after. Without friends, that is just this player.</summary>
    public static IEnumerable<RemotePlayer> Prey => Coop.Others.Where(p => p.CanBeHunted);
}
