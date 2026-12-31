using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Runs the level: counts fuses, opens the exit, and handles winning, losing and messages.</summary>
public class HorrorGame : MonoBehaviour
{
    const int MessageLayer = 5; // Unity's built-in UI layer

    [SerializeField] Flashlight flashlight;
    [SerializeField] Stalker stalker;
    [Tooltip("The deer or Dr. Bob, on the maps that have one.")]
    [SerializeField] Chaser chaser;
    [Tooltip("What the player has to know about the monster of this map.")]
    [SerializeField, TextArea] string warning = "The spider cannot move in your light,\nand it never enters this room.";
    [SerializeField] Transform exitDoor;
    [SerializeField] Light exitLight;
    [SerializeField] TextMesh message;

    [Header("Rules")]
    [SerializeField] int fusesNeeded = 4;
    [SerializeField] int generatorsNeeded = 4;
    [SerializeField, Range(0f, 1f)] float batteryPickupAmount = 0.5f;
    [SerializeField] float exitDistance = 1.9f;

    [Header("XP")]
    [SerializeField] int xpPerFuse = 25;
    [SerializeField] int xpPerGenerator = 35;
    [SerializeField] int xpPerMannequin = 30;
    [SerializeField] int xpPerBone = 30;
    [SerializeField] int xpPerBattery = 10;
    [SerializeField] int xpPerBanish = 15;
    [SerializeField] int xpPerStalker = 30;
    [SerializeField] int xpForEscaping = 100;

    AudioSource ambience, effects;
    AudioClip heartbeat, chime, sting;
    Vector3 exitPoint;
    float nextHeartbeat;
    Coroutine showing;

    const int GiftedFuse = 1000; // numbers from here on are fuses from the mod menu
    const int GeneratorId = 2000000; // and from here on they are generators that run
    Generator[] generators;
    readonly HashSet<int> taken = new HashSet<int>();
    Pickup[] pickups;
    Vector3 start;

    /// <summary>The number of each fuse and battery taken this round, by anyone.</summary>
    public IEnumerable<int> Taken => taken;
    public int FusesTaken => taken.Count(IsFuse);
    public int GeneratorsOn => taken.Count(id => id >= GeneratorId);
    /// <summary>Only the dungeon has bones to find.</summary>
    public int BonesTaken => taken.Count(IsBone);
    public int BonesNeeded => bonesNeeded;
    int bonesNeeded;
    /// <summary>Enough fuses, enough generators, and all the bones.</summary>
    public bool ExitIsOpen => FusesTaken >= fusesNeeded && GeneratorsOn >= generatorsNeeded && BonesTaken >= bonesNeeded;
    /// <summary>Tests read this.</summary>
    public string Progress => $"fuses {FusesTaken} generators {GeneratorsOn} bones {BonesTaken} of {bonesNeeded} open {ExitIsOpen}";
    public bool IsOver { get; private set; }
    /// <summary>Caught while playing with friends, and not back on their feet yet.</summary>
    public bool IsDown { get; private set; }

    void Awake()
    {
        exitPoint = exitDoor.position;
        start = FindAnyObjectByType<XROrigin>().transform.position;
        // The same order on every headset, so a number means the same thing to everyone.
        pickups = FindObjectsByType<Pickup>(FindObjectsInactive.Include)
            .OrderBy(p => p.transform.position.x).ThenBy(p => p.transform.position.z).ToArray();

        generators = FindObjectsByType<Generator>(FindObjectsInactive.Include)
            .OrderBy(g => g.transform.position.x).ThenBy(g => g.transform.position.z).ToArray();
        generatorsNeeded = Mathf.Min(generatorsNeeded, generators.Length);
        bonesNeeded = pickups.Count(p => p.What == Pickup.Kind.Bone);

        ambience = gameObject.AddComponent<AudioSource>();
        ambience.clip = ProceduralSounds.Drone();
        ambience.loop = true;
        ambience.volume = 0.35f;
        ambience.Play();

        effects = gameObject.AddComponent<AudioSource>();
        heartbeat = ProceduralSounds.Heartbeat();
        chime = ProceduralSounds.Chime();
        sting = ProceduralSounds.Sting();
    }

    void Start() => Show($"FUSE OUT\nFind {fusesNeeded} fuses and crank up {generatorsNeeded} generators\n{(bonesNeeded > 0 ? $"and collect {bonesNeeded} bones " : "")}to open the exit.\n{warning}", 9f);

    void Update()
    {
        if (IsOver || IsDown) return;

        // The heartbeat speeds up as the monster gets close.
        float near = stalker.IsHunting && !stalker.IsGone ? stalker.DistanceToPlayer : 10f;
        if (chaser != null && chaser.IsChasing) near = Mathf.Min(near, chaser.DistanceToPlayer);
        if (near < 10f && Time.time >= nextHeartbeat)
        {
            float closeness = 1f - near / 10f;
            effects.PlayOneShot(heartbeat, Mathf.Lerp(0.3f, 1f, closeness));
            nextHeartbeat = Time.time + Mathf.Lerp(1.4f, 0.5f, closeness);
        }

        Vector3 gap = Camera.main.transform.position - exitPoint;
        gap.y = 0f;
        if (!IsMonster && ExitIsOpen && gap.magnitude < exitDistance)
        {
            Coop.SendEscaped();
            Escape();
        }
    }

    void Escape() => StartCoroutine(End($"YOU ESCAPED\n{PlayerProgress.Award(xpForEscaping)}", chime));

    public void FriendEscaped()
    {
        if (IsOver) return;
        if (IsMonster) StartCoroutine(End("THEY GOT AWAY", sting));
        else Escape();
    }

    /// <summary>The monster took everyone's head at least once.</summary>
    public void MonsterWon()
    {
        if (IsOver) return;
        if (IsMonster) StartCoroutine(End($"YOU WIN\nYou got everybody\n{PlayerProgress.Award(xpForEscaping)}", chime));
        else StartCoroutine(End("THE MONSTER WINS\nIt got everybody", sting));
    }

    bool IsFuse(int id) => id >= GiftedFuse && id < GeneratorId || id < GiftedFuse && pickups[id].What == Pickup.Kind.Fuse;

    bool IsBone(int id) => id >= 0 && id < GiftedFuse && pickups[id].What == Pickup.Kind.Bone;

    static bool IsMonster => CoopLevel.Current.Monster.IAmMonster;

    /// <summary>This player took something. The monster can't.</summary>
    public bool Take(Pickup what)
    {
        if (IsMonster) return false;
        int id = System.Array.IndexOf(pickups, what);
        if (!taken.Add(id)) return true;
        Coop.SendTaken(id);
        if (what.What == Pickup.Kind.Fuse) FuseTaken();
        else if (what.What == Pickup.Kind.Bone) BoneTaken();
        else TakeBattery();
        return true;
    }

    /// <summary>A friend took something. Fuses are shared, a battery is theirs.</summary>
    public void TakenByFriend(int id)
    {
        if (id < 0 || id < GiftedFuse && id >= pickups.Length || !taken.Add(id)) return;
        if (id < GiftedFuse) pickups[id].gameObject.SetActive(false);
        if (id >= GeneratorId) GeneratorStarted(id);
        else if (IsFuse(id)) FuseTaken();
        else if (IsBone(id)) BoneTaken();
    }

    /// <summary>Taken before this player joined.</summary>
    public void AlreadyTaken(int id)
    {
        if (id < 0 || id < GiftedFuse && id >= pickups.Length || !taken.Add(id)) return;
        if (id < GiftedFuse) pickups[id].gameObject.SetActive(false);
        if (id >= GeneratorId) SwitchOn(id);
        if (ExitIsOpen) Unlock();
    }

    void FuseTaken()
    {
        string xp = PlayerProgress.Award(xpPerFuse);
        effects.PlayOneShot(chime);
        if (FusesTaken <= fusesNeeded) TellProgress(xp);
    }

    void BoneTaken()
    {
        effects.PlayOneShot(chime);
        TellProgress(PlayerProgress.Award(xpPerBone));
    }

    /// <summary>For the owner's menu.</summary>
    public void GiveBone()
    {
        Pickup next = pickups.FirstOrDefault(p => p.What == Pickup.Kind.Bone && p.gameObject.activeSelf);
        if (next != null && Take(next)) next.gameObject.SetActive(false);
    }

    /// <summary>This player cranked it until it ran.</summary>
    public void StartGenerator(Generator which)
    {
        int id = GeneratorId + System.Array.IndexOf(generators, which);
        if (id < GeneratorId || !taken.Add(id)) return;
        Coop.SendTaken(id);
        GeneratorStarted(id);
    }

    void GeneratorStarted(int id)
    {
        SwitchOn(id);
        effects.PlayOneShot(chime);
        TellProgress(PlayerProgress.Award(xpPerGenerator));
    }

    void SwitchOn(int id)
    {
        if (id - GeneratorId < generators.Length) generators[id - GeneratorId].Run();
    }

    void TellProgress(string xp)
    {
        if (!ExitIsOpen)
        {
            Show($"Fuses {Mathf.Min(FusesTaken, fusesNeeded)} of {fusesNeeded}\nGenerators {GeneratorsOn} of {generatorsNeeded}\n{(bonesNeeded > 0 ? $"Bones {BonesTaken} of {bonesNeeded}\n" : "")}{xp}", 3.5f);
            return;
        }
        if (unlocked) return;
        Show($"The exit is open. Run.\n{xp}", 4f);
        Unlock();
    }

    bool unlocked;
    void Unlock()
    {
        if (unlocked) return;
        unlocked = true;
        exitLight.color = Color.green;
        StartCoroutine(OpenExit());
    }

    /// <summary>For the owner's menu.</summary>
    public void GiveGenerator()
    {
        Generator next = generators.FirstOrDefault(g => !g.IsOn);
        if (next != null) StartGenerator(next);
    }

    /// <summary>For the owner's menu. Does nothing once there are enough.</summary>
    public void GiveFuse()
    {
        if (FusesTaken >= fusesNeeded) return;
        int id = GiftedFuse + Random.Range(0, 1000000);
        taken.Add(id);
        Coop.SendTaken(id);
        FuseTaken();
    }

    void TakeBattery()
    {
        flashlight.AddBattery(batteryPickupAmount);
        effects.PlayOneShot(chime);
        Show($"Battery {Mathf.RoundToInt(flashlight.Battery01 * 100f)}%\n{PlayerProgress.Award(xpPerBattery)}", 2f);
    }

    public void SpiderBanished() => Show($"The spider ran off\n{PlayerProgress.Award(xpPerBanish)}", 2f);

    public void StalkerCame() => Show("THE STALKER IS HERE\nFace it and switch your light\noff and on, again and again", 5f);
    public void StalkerGone() => Show($"The Stalker is gone, for now\n{PlayerProgress.Award(xpPerStalker)}", 2.5f);

    /// <summary>Comes together with the news of the first fuse or generator, and matters more.</summary>
    public void SkeletonOut() => Show("THE CAGE IS OPEN\nThe skeleton is out, and it always\nknows where you are. RUN!", 5f);

    public void MannequinCame() => Show("THE MANNEQUIN\nIt only moves when nobody is looking.\nKeep staring until it gives up", 6f);
    public void MannequinGone() => Show($"The mannequin is gone, for now\n{PlayerProgress.Award(xpPerMannequin)}", 2.5f);

    public void MonsterBanned() => Show("BANNED", 2f);
    public void MonsterGone() => Show("The monster is gone\nYour mod menu can bring it back", 3f);

    public void Lose(string what = "IT CAUGHT YOU")
    {
        if (Coop.Online) CaughtTogether(what);
        else if (IsOver || IsDown) return;
        else if (Heart) StartCoroutine(WakeUpLater(what, false, true));
        else StartCoroutine(End(what, sting));
    }

    /// <summary>With friends the round goes on: a caught player wakes up in the safe room.</summary>
    public void CaughtTogether(string what = "IT CAUGHT YOU")
    {
        if (!IsOver && !IsDown) StartCoroutine(WakeUpLater(what, false, Heart));
    }

    /// <summary>The monster took this player's head.</summary>
    public void LoseHead()
    {
        if (!IsOver && !IsDown) StartCoroutine(WakeUpLater("YOUR HEAD CAME OFF", true, Heart));
    }

    /// <summary>Uses up the health heart, if this player has one.</summary>
    static bool Heart => CoopLevel.Current.Finds.UseHeart();

    /// <summary>This player is the monster, and someone they got had a health heart.</summary>
    public void BeatByHeart()
    {
        if (IsOver || IsDown) return;
        GoToStart();
        Show("THEY DIDN'T DIE\nA health heart saved them,\nand you are back at the start", 4f);
    }

    /// <summary>Nothing to see but the message, for a moment.</summary>
    public void GoDark(float after, float seconds) => StartCoroutine(Dark(after, seconds));

    IEnumerator Dark(float after, float seconds)
    {
        yield return new WaitForSeconds(after);
        if (IsOver || IsDown) yield break;
        Camera view = Camera.main;
        int normal = view.cullingMask;
        view.cullingMask = 1 << MessageLayer;
        yield return new WaitForSeconds(seconds);
        if (!IsOver && !IsDown) view.cullingMask = normal;
    }

    IEnumerator WakeUpLater(string what, bool headless, bool saved)
    {
        var rig = FindAnyObjectByType<XROrigin>().transform;
        Vector3 spot = new Vector3(Camera.main.transform.position.x, rig.position.y, Camera.main.transform.position.z);
        IsDown = true;
        effects.PlayOneShot(sting);
        Camera view = Camera.main;
        int normal = view.cullingMask;
        CoopLevel.Current.Fall(headless, true);
        Show(saved ? $"{what}\nBut your health heart still beats..." : $"{what}\nYou wake up {(CoopLevel.Current.Sandbox.Running ? "in one piece" : CoopLevel.Current.Night.Running ? "in the break room" : CoopLevel.Current.Survival.Running ? "by the campfire" : "in the safe room")}", 5f);
        yield return null;
        if (saved) Coop.SendSaved();
        yield return new WaitForSeconds(3.6f); // time to see their own body fall
        view.cullingMask = 1 << MessageLayer;
        yield return new WaitForSeconds(1.4f);
        CoopLevel.Current.GetUp();
        if (IsOver) yield break;
        if (saved)
        {
            MovePlayer(spot);
            effects.PlayOneShot(heartbeat);
            Show("YOU DIDN'T DIE\nYou woke up in the same spot, and\nthe monster is back where it started", 5f);
        }
        else if (CoopLevel.Current.Sandbox.Running) CoopLevel.Current.Sandbox.PutIn();
        else if (CoopLevel.Current.Roulette.Running) CoopLevel.Current.Roulette.PutIn();
        else if (CoopLevel.Current.Simon.Running) CoopLevel.Current.Simon.PutIn();
        else if (CoopLevel.Current.Night.Running) CoopLevel.Current.Night.PutIn();
        else if (CoopLevel.Current.Survival.Running) CoopLevel.Current.Survival.PutIn();
        else if (CoopLevel.Current.Vote.Running) CoopLevel.Current.Vote.PutIn();
        else GoToStart();
        view.cullingMask = normal;
        IsDown = false;
    }

    /// <summary>Puts the player in the safe room, a step apart from their friends.</summary>
    public void GoToStart()
    {
        MovePlayer(start + SeatAt(0.9f, 1f));
    }

    /// <summary>Rows of five, starting in the middle, so that nobody stands inside a friend.</summary>
    public static Vector3 SeatAt(float aside, float ahead)
    {
        int column = Coop.Seat % 5, row = Coop.Seat / 5;
        return new Vector3((column + 1) / 2 * (column % 2 == 0 ? -aside : aside), 0f, row * ahead);
    }

    public static void MovePlayer(Vector3 floor)
    {
        var origin = FindAnyObjectByType<XROrigin>();
        var controller = origin.GetComponentInChildren<CharacterController>();
        // A character controller ignores being moved from outside while it is on.
        if (controller != null) controller.enabled = false;
        origin.MoveCameraToWorldLocation(floor + Vector3.up * origin.CameraInOriginSpaceHeight);
        if (controller != null) controller.enabled = true;
    }

    public void Tell(string news) => Show(news, 3f);

    IEnumerator OpenExit()
    {
        Vector3 closed = exitDoor.position;
        for (float t = 0f; t < 1f; t += Time.deltaTime / 3f)
        {
            exitDoor.position = closed + Vector3.up * (2.9f * t);
            yield return null;
        }
    }

    IEnumerator End(string text, AudioClip sound)
    {
        IsOver = true;
        effects.PlayOneShot(sound);
        ambience.Stop();
        Show(text, 60f);

        // Black out everything except the message, then start again.
        Camera.main.cullingMask = 1 << MessageLayer;
        yield return new WaitForSeconds(5f);
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    void Show(string text, float seconds)
    {
        if (IsOver && seconds < 60f) return; // leave the ending on screen
        if (showing != null) StopCoroutine(showing);
        showing = StartCoroutine(ShowFor(text, seconds));
    }

    IEnumerator ShowFor(string text, float seconds)
    {
        message.text = NoSpiders.Words(text);
        yield return new WaitForSeconds(seconds);
        message.text = "";
    }
}
