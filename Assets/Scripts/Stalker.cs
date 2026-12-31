using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The giant spider. Hunts the player through the dark. It freezes and rears up while the flashlight is on it,
/// and disappears to a far corner if the light holds it long enough.
/// </summary>
public class Stalker : MonoBehaviour, IMonster
{
    [SerializeField] HorrorGame game;
    [SerializeField] Flashlight flashlight;
    [SerializeField] SpiderLegs legs;
    [SerializeField] Transform[] hidingSpots;

    [Tooltip("The room the player starts in. The spider stays away while the player is in it.")]
    [SerializeField] Bounds safeRoom;
    [Tooltip("More places where nothing hunts anyone.")]
    [SerializeField] Bounds[] moreSafe = new Bounds[0];
    [Tooltip("Another monster lives on this map. The mod menu can still call the spider.")]
    [SerializeField] bool staysAway;

    [Header("Behaviour")]
    [SerializeField] float secondsBeforeHunting = 15f;
    [SerializeField] float baseSpeed = 1.3f;
    [Tooltip("Extra speed for each fuse the player has taken.")]
    [SerializeField] float speedPerFuse = 0.3f;
    [SerializeField] float catchDistance = 1.2f;
    [SerializeField] float lightSecondsToBanish = 3f;
    [SerializeField] float secondsGoneAfterBanish = 8f;

    NavMeshAgent agent;
    AudioSource skitter, voice;
    bool slides; // arachnophobia mode
    AudioClip hiss;
    bool wasLit, everyoneWasSafe, frozen, hostSaysHunting, hostSaysMoving;
    Vector3 hostPosition, normalSize;
    float hostYaw, hostThreat, hostTime = -1f;
    Transform player;
    float waitUntil;
    float lightSeconds, bannedUntil;

    public float DistanceToPlayer
    {
        get
        {
            Vector3 gap = player.position - transform.position;
            gap.y = 0f;
            return gap.magnitude;
        }
    }

    /// <summary>Holds the spider still. Set from the owner's menu.</summary>
    public bool Frozen
    {
        get => frozen;
        set
        {
            frozen = value;
            if (Coop.IsGuest) Coop.SendMod(Coop.Mod.Freeze, value ? 1f : 0f);
        }
    }
    /// <summary>The spider ignores the player. Set from the owner's menu.</summary>
    public bool CannotSeePlayer { get; set; }

    public bool IsHunting => Coop.IsGuest ? hostSaysHunting : Time.time >= waitUntil;

    void Awake() => normalSize = transform.localScale;

    void Start()
    {
        player = Camera.main.transform;

        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.4f;
        agent.height = 1.2f;
        agent.angularSpeed = 240f;
        agent.acceleration = 20f;

        skitter = MakeVoice();
        slides = NoSpiders.On;
        skitter.clip = slides ? ProceduralSounds.Slime() : ProceduralSounds.Skitter();
        skitter.loop = true;
        voice = MakeVoice();
        hiss = ProceduralSounds.Hiss();

        Hide(secondsBeforeHunting);
        if (!staysAway || hostTime >= 0f) return;
        IsGone = true;
        waitUntil = float.PositiveInfinity;
        gameObject.SetActive(false);
    }

    public bool PlayerIsSafe => IsSafe(player.position);
    public bool IsSafe(Vector3 point) => safeRoom.Contains(point) || moreSafe.Any(room => room.Contains(point)) || MapVote.IsInRoom(point);

    void Update()
    {
        if (slides != NoSpiders.On)
        {
            slides = NoSpiders.On;
            bool wasOn = skitter.isPlaying;
            skitter.clip = slides ? ProceduralSounds.Slime() : ProceduralSounds.Skitter();
            if (wasOn) skitter.Play();
        }
        if (Coop.IsGuest)
        {
            FollowHost();
            return;
        }
        if (!agent.enabled) return; // just left a friend's lobby, and the level is about to reload

        // It gives up when everyone is in the safe room, and only starts again once someone has been out a while.
        bool everyoneSafe = PlayerIsSafe && Coop.Others.All(p => IsSafe(p.Head.position));
        if (everyoneSafe)
        {
            if (!everyoneWasSafe) Hide(secondsBeforeHunting);
            waitUntil = Mathf.Max(bannedUntil, Time.time + secondsBeforeHunting);
        }
        everyoneWasSafe = everyoneSafe;

        Transform prey = Nearest(transform.position, out RemotePlayer friend);
        if (game.IsOver || Frozen || prey == null || !IsHunting)
        {
            Freeze();
            legs.Threat = 0f;
            return;
        }

        bool lit = IsLit(transform.position + Vector3.up * 0.45f) || IsLit(transform.position + Vector3.up * 0.45f + transform.forward * 0.4f);
        legs.Threat = lit ? 1f : 0f;
        if (lit && !wasLit) voice.PlayOneShot(hiss);
        wasLit = lit;
        if (lit)
        {
            Freeze();
            lightSeconds += Time.deltaTime;
            if (lightSeconds >= lightSecondsToBanish)
            {
                Hide(secondsGoneAfterBanish);
                game.SpiderBanished();
            }
            return;
        }

        lightSeconds = Mathf.Max(0f, lightSeconds - Time.deltaTime * 0.5f);
        agent.isStopped = false;
        agent.speed = baseSpeed + speedPerFuse * game.FusesTaken;
        agent.speed *= Puddle.SpeedAt(transform.position);
        agent.SetDestination(new Vector3(prey.position.x, transform.position.y, prey.position.z));
        if (!skitter.isPlaying) skitter.Play();

        if (Flat(prey.position - transform.position) >= catchDistance) return;
        if (friend == null) game.Lose();
        else Coop.SendCaught(friend.Id);
        if (Coop.Online) Hide(secondsGoneAfterBanish);
    }

    static float Flat(Vector3 gap) => new Vector2(gap.x, gap.z).magnitude;

    /// <summary>The closest player a monster there can go after. The friend is null when that is this player.</summary>
    public Transform Nearest(Vector3 from, out RemotePlayer friend)
    {
        friend = null;
        Transform nearest = null;
        float best = float.PositiveInfinity;
        if (!CannotSeePlayer && !game.IsDown && !(Coop.Online && PlayerIsSafe))
        {
            nearest = player;
            best = Flat(player.position - from);
        }
        foreach (RemotePlayer other in CoopLevel.Prey)
        {
            float distance = Flat(other.Head.position - from);
            if (distance >= best || IsSafe(other.Head.position)) continue;
            best = distance;
            nearest = other.Head;
            friend = other;
        }
        return nearest;
    }

    bool IsLit(Vector3 point) => flashlight.Illuminates(point) || Coop.Others.Any(p => p.Illuminates(point));

    // ---------- Playing with friends: the host's spider is the real one ----------

    public void WriteState(BinaryWriter w)
    {
        PlayerPose.Put(w, transform.position);
        w.Write(transform.eulerAngles.y);
        w.Write(legs.Threat);
        w.Write(Size / normalSize.y);
        w.Write((byte)((IsHunting ? 1 : 0) | (skitter != null && skitter.isPlaying ? 2 : 0) | (IsGone ? 4 : 0)));
    }

    public void ReadState(BinaryReader r)
    {
        hostPosition = PlayerPose.Vector(r);
        hostYaw = r.ReadSingle();
        hostThreat = r.ReadSingle();
        transform.localScale = normalSize * r.ReadSingle();
        byte flags = r.ReadByte();
        hostSaysHunting = (flags & 1) != 0;
        hostSaysMoving = (flags & 2) != 0;
        IsGone = (flags & 4) != 0;
        hostTime = Time.time;
        if (gameObject.activeSelf == IsGone) gameObject.SetActive(!IsGone);
    }

    void FollowHost()
    {
        if (agent.enabled) agent.enabled = false;
        if (hostTime < 0f) return;
        bool far = Vector3.Distance(transform.position, hostPosition) > 3f; // it hid somewhere else
        float share = far ? 1f : 1f - Mathf.Exp(-14f * Time.deltaTime);
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, hostPosition, share),
            Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, hostYaw, 0f), share));
        if (hostThreat > 0.5f && legs.Threat < 0.5f) voice.PlayOneShot(hiss);
        legs.Threat = hostThreat;
        if (hostSaysMoving && !skitter.isPlaying) skitter.Play();
        if (!hostSaysMoving && skitter.isPlaying) skitter.Pause();
    }

    /// <summary>A guest who owns the game used their mod menu.</summary>
    public void Apply(Coop.Mod what, float value)
    {
        switch (what)
        {
            case Coop.Mod.Freeze: Frozen = value > 0.5f; break;
            case Coop.Mod.SpiderSize: SetSize(Mathf.Clamp(value, 0.2f, 2f)); break;
            case Coop.Mod.BanSpider: Ban(Mathf.Clamp(value, 0f, 120f)); break;
            case Coop.Mod.Vanish: Vanish(); break;
            case Coop.Mod.Return: BringBack(); break;
        }
    }

    public void SetSize(float times)
    {
        if (Coop.IsGuest) Coop.SendMod(Coop.Mod.SpiderSize, times);
        else transform.localScale = normalSize * times;
    }

    AudioSource MakeVoice()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 1f;
        source.minDistance = 1.5f;
        source.maxDistance = 15f;
        source.volume = 0.8f;
        return source;
    }

    /// <summary>Hit by the owner's hammer: gone for a while, whatever it was doing.</summary>
    public void Ban(float seconds)
    {
        if (Coop.IsGuest)
        {
            bannedUntil = Time.time + seconds;
            Coop.SendMod(Coop.Mod.BanSpider, seconds);
            return;
        }
        Hide(seconds);
        bannedUntil = waitUntil;
    }

    /// <summary>Gone until it is brought back or the level starts again.</summary>
    public void Vanish()
    {
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.Vanish, 1f);
            return;
        }
        IsGone = true;
        waitUntil = float.PositiveInfinity;
        gameObject.SetActive(false);
    }

    /// <summary>Undoes the monster hammer. It starts far away from the player.</summary>
    public void BringBack()
    {
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.Return, 1f);
            return;
        }
        if (!IsGone) return;
        IsGone = false;
        bannedUntil = 0f;
        gameObject.SetActive(true);
        Hide(3f);
    }

    public bool IsGone { get; private set; }
    public float Size => transform.localScale.y;
    public Vector3 Middle => transform.position + Vector3.up * (0.45f * Size);
    public bool IsBanned => Time.time < bannedUntil;

    void Freeze()
    {
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
        if (skitter.isPlaying) skitter.Pause();
    }

    void Hide(float seconds)
    {
        Transform farthest = hidingSpots[0];
        foreach (Transform spot in hidingSpots)
            if ((spot.position - player.position).sqrMagnitude > (farthest.position - player.position).sqrMagnitude)
                farthest = spot;

        agent.Warp(farthest.position);
        lightSeconds = 0f;
        waitUntil = Mathf.Max(bannedUntil, Time.time + seconds);
    }
}
