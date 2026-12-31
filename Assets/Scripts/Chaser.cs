using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// A monster that lives on one map: the deer in the forest, Dr. Bob in the laboratory or the Listener in the city. It keeps to itself until someone
/// is close enough to be seen. Then it looks at them, screeches or laughs, and runs after them until it loses them.
/// The Listener in the city has no eyes: it only knows where the last voice came from, and goes there.
/// </summary>
public class Chaser : MonoBehaviour, IMonster
{
    public enum Mood : byte { Alone, Wandering, Noticing, Chasing }

    [SerializeField] protected HorrorGame game;
    [SerializeField] protected Stalker spider; // knows who can be hunted
    [SerializeField] Transform level;
    [Tooltip("The part that can be seen.")]
    [SerializeField] protected Transform figure;
    [SerializeField] protected ChaserLook look;
    [Tooltip("Where it stands around. It faces the way each spot does.")]
    [SerializeField] protected Transform[] spots;
    [Tooltip("What the mod menu calls it.")]
    [SerializeField] string title = "deer";
    [SerializeField] bool laughs;
    [Tooltip("Blind. Goes after voices instead.")]
    [SerializeField] bool hears;
    [SerializeField] string cameNews = "IT SAW YOU\nRun!", loseText = "IT CAUGHT YOU";

    [Header("Behaviour")]
    [SerializeField] float seesFrom = 14f;
    [SerializeField] protected float noticeSeconds = 1.6f;
    [SerializeField] float wanderSpeed = 0.9f, chaseSpeed = 3.4f, speedPerFuse = 0.1f;
    [SerializeField] float losesYouAfter = 5f;
    [SerializeField] protected float catchDistance = 1.1f;
    [SerializeField] float eyeHeight = 1.9f;
    [SerializeField] Vector2 secondsAlone = new Vector2(10f, 22f);

    // The Listener: how far it hears a whisper and a shout, and how long it waits where the voice was.
    const float HearsWhisper = 9f, HearsShout = 46f, WaitsThere = 2.5f;
    Vector3 heardAt;
    float heardLast;

    protected NavMeshAgent agent;
    protected AudioSource voice;
    AudioSource steps;
    protected AudioClip cry;
    AudioClip step;
    protected AudioClip Step { set => step = value; }
    protected float ChaseSpeed => chaseSpeed;
    protected Transform player;
    protected Mood mood;
    protected float speed;
    protected Vector3 lastOutside;
    float moodSince, moodUntil, lastSaw, bannedUntil, nextLaugh, stride, hostTime = -1f;
    protected int spot = -1;
    Vector3 hostPosition, before;
    float hostYaw;

    public string Title => title;
    public bool IsChasing => mood == Mood.Chasing && !IsGone;
    public float DistanceToPlayer => Vector3.Distance(new Vector3(player.position.x, 0f, player.position.z), new Vector3(transform.position.x, 0f, transform.position.z));
    /// <summary>It goes after voices, so everyone's microphone matters here.</summary>
    public bool Hears => hears;
    public bool IsGone { get; protected set; }
    public bool IsBanned => Time.time < bannedUntil;
    public float Size => 1.5f;
    public Vector3 Middle => transform.position + Vector3.up * 1.2f;

    protected virtual void Start()
    {
        player = Camera.main.transform;
        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.4f;
        agent.height = 1.8f;
        agent.angularSpeed = 400f;
        agent.acceleration = 14f;
        voice = MakeVoice(3f, 30f);
        steps = MakeVoice(1.5f, 18f);
        cry = laughs ? ProceduralSounds.Laugh() : hears ? ProceduralSounds.Clicks() : ProceduralSounds.Screech();
        step = ProceduralSounds.Thud();
        nextLaugh = Time.time + 6f;
        before = lastOutside = transform.position;
        GoTo(Farthest(), true);
        Feel(Mood.Alone);
    }

    AudioSource MakeVoice(float near, float far)
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 1f;
        source.minDistance = near;
        source.maxDistance = far;
        source.playOnAwake = false;
        return source;
    }

    void Update()
    {
        if (Coop.IsGuest) FollowHost();
        else if (agent.enabled) Think();
        Show();
    }

    // ---------- What it does. With friends, only the host's game runs this ----------

    protected virtual void Think()
    {
        if (game.IsOver || IsGone || spider.Frozen || IsBanned)
        {
            Stop();
            return;
        }
        // It can't go into the safe room, not even after somebody who has just run in.
        if (spider.IsSafe(transform.position)) agent.Warp(lastOutside);
        else lastOutside = transform.position;

        if (hears)
        {
            Listen();
            return;
        }
        Transform prey = spider.Nearest(transform.position, out RemotePlayer friend);
        if (prey != null && spider.IsSafe(prey.position)) prey = null;
        bool sees = prey != null && CanSee(prey.position);
        if (sees) lastSaw = Time.time;

        switch (mood)
        {
            case Mood.Alone:
                Stop();
                Turn(spots[spot].forward, 2f);
                if (sees) Feel(Mood.Noticing);
                else if (Time.time > moodUntil)
                {
                    GoTo(Random.Range(0, spots.Length), false);
                    Feel(Mood.Wandering);
                }
                break;
            case Mood.Wandering:
                agent.isStopped = false;
                agent.speed = wanderSpeed;
                if (sees) Feel(Mood.Noticing);
                else if (!agent.pathPending && agent.remainingDistance < 0.4f || Time.time > moodUntil) Feel(Mood.Alone);
                break;
            case Mood.Noticing:
                Stop();
                if (prey == null) Feel(Mood.Alone);
                else
                {
                    Turn(prey.position - transform.position, 5f);
                    if (Time.time > moodUntil) Feel(Mood.Chasing);
                }
                break;
            case Mood.Chasing:
                if (prey == null || Time.time - lastSaw > losesYouAfter)
                {
                    GoTo(Random.Range(0, spots.Length), false);
                    Feel(Mood.Wandering);
                    break;
                }
                agent.isStopped = false;
                agent.speed = chaseSpeed + speedPerFuse * game.FusesTaken;
                agent.speed *= Puddle.SpeedAt(transform.position);
                agent.SetDestination(new Vector3(prey.position.x, transform.position.y, prey.position.z));
                Vector3 gap = prey.position - transform.position;
                gap.y = 0f;
                if (gap.magnitude >= catchDistance) break;
                Catch(friend);
                break;
        }
    }

    /// <summary>It never looks. A voice turns its head, and then it runs to where the voice was. Whoever stands in its way is caught.</summary>
    void Listen()
    {
        float loudest = 0f;
        void Hear(Vector3 at, float noise)
        {
            if (noise <= 0f || spider.IsSafe(at)) return;
            float loud = Mathf.Lerp(HearsWhisper, HearsShout, noise) / Mathf.Max(Flat(at - transform.position), 0.1f);
            if (loud < 1f || loud <= loudest) return;
            loudest = loud;
            heardAt = at;
        }
        if (!spider.CannotSeePlayer && !game.IsDown) Hear(player.position, Voice.Noise);
        foreach (RemotePlayer friend in CoopLevel.Prey) Hear(friend.Head.position, friend.Noise);
        bool heard = loudest > 0f;
        if (heard) heardLast = Time.time;

        switch (mood)
        {
            case Mood.Alone:
                Stop();
                if (heard) Feel(Mood.Noticing);
                else if (Time.time > moodUntil)
                {
                    GoTo(Random.Range(0, spots.Length), false);
                    Feel(Mood.Wandering);
                }
                break;
            case Mood.Wandering:
                agent.isStopped = false;
                agent.speed = wanderSpeed;
                if (heard) Feel(Mood.Noticing);
                else if (!agent.pathPending && agent.remainingDistance < 0.4f || Time.time > moodUntil) Feel(Mood.Alone);
                break;
            case Mood.Noticing:
                Stop();
                Turn(heardAt - transform.position, 6f);
                if (Time.time > moodUntil) Feel(Mood.Chasing);
                break;
            case Mood.Chasing:
                agent.isStopped = false;
                agent.speed = (chaseSpeed + speedPerFuse * game.FusesTaken) * Puddle.SpeedAt(transform.position);
                agent.SetDestination(new Vector3(heardAt.x, transform.position.y, heardAt.z));
                Transform near = spider.Nearest(transform.position, out RemotePlayer other);
                if (near != null && !spider.IsSafe(near.position) && Flat(near.position - transform.position) < catchDistance)
                {
                    Catch(other);
                    break;
                }
                bool there = !agent.pathPending && agent.remainingDistance < 0.5f;
                if (there && Time.time - heardLast > WaitsThere || Time.time - heardLast > 14f) Feel(Mood.Alone); // nobody here. It stands and listens
                break;
        }
    }

    protected static float Flat(Vector3 gap) => new Vector2(gap.x, gap.z).magnitude;

    protected void Catch(RemotePlayer friend)
    {
        if (friend == null) game.Lose(loseText);
        else Coop.SendCaught(friend.Id);
        GoTo(Farthest(), true);
        Feel(Mood.Alone);
    }

    protected bool CanSee(Vector3 eyes)
    {
        Vector3 from = transform.position + Vector3.up * eyeHeight, way = eyes - from;
        if (way.magnitude > seesFrom) return false;
        foreach (RaycastHit hit in Physics.RaycastAll(from, way, way.magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (hit.transform.IsChildOf(level) && hit.distance < way.magnitude - 0.3f) return false;
        return true;
    }

    protected void Feel(Mood now)
    {
        SetMood(now);
        moodUntil = Time.time + (now == Mood.Alone ? Random.Range(secondsAlone.x, secondsAlone.y) : now == Mood.Noticing ? noticeSeconds : 40f);
        if (now != Mood.Chasing) return;
        lastSaw = Time.time;
    }

    /// <summary>What everyone sees and hears of the change.</summary>
    void SetMood(Mood now)
    {
        if (mood == now) return;
        mood = now;
        moodSince = Time.time;
        if (now != Mood.Noticing) return;
        voice.Stop();
        voice.PlayOneShot(cry);
        if (hears) Voice.Deafen(cry.length + 0.2f); // the microphone hears the headset's speakers
        nextLaugh = Time.time + 7f;
        if (Vector3.Distance(player.position, transform.position) < seesFrom + 2f && !game.IsDown) game.Tell(cameNews);
    }

    protected void Stop()
    {
        if (!agent.isOnNavMesh) return;
        agent.isStopped = true;
        agent.velocity = Vector3.zero;
    }

    protected void Turn(Vector3 way, float quick)
    {
        way.y = 0f;
        if (way.sqrMagnitude > 0.001f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(way), 1f - Mathf.Exp(-quick * Time.deltaTime));
    }

    protected int Farthest()
    {
        int best = 0;
        for (int i = 1; i < spots.Length; i++)
            if ((spots[i].position - player.position).sqrMagnitude > (spots[best].position - player.position).sqrMagnitude) best = i;
        return best;
    }

    protected void GoTo(int which, bool now)
    {
        spot = which;
        if (now)
        {
            agent.Warp(spots[spot].position);
            transform.rotation = spots[spot].rotation;
            before = lastOutside = transform.position;
        }
        else if (agent.isOnNavMesh) agent.SetDestination(spots[spot].position);
    }

    // ---------- How it looks and sounds ----------

    protected virtual bool Seen => !IsGone && !(IsBanned && !Coop.IsGuest);
    /// <summary>How fast it runs after someone.</summary>
    protected float RunSpeed => (chaseSpeed + speedPerFuse * game.FusesTaken) * Puddle.SpeedAt(transform.position);

    protected virtual void Show()
    {
        bool seen = Seen;
        if (figure.gameObject.activeSelf != seen) figure.gameObject.SetActive(seen);
        Vector3 moved = transform.position - before;
        before = transform.position;
        if (moved.magnitude > 1.5f) moved = Vector3.zero; // it was put somewhere else
        speed = Mathf.Lerp(speed, moved.magnitude / Mathf.Max(Time.deltaTime, 0.001f), 10f * Time.deltaTime);
        if (!seen) return;

        Transform near = player;
        foreach (RemotePlayer other in Coop.Others)
            if ((other.Head.position - transform.position).sqrMagnitude < (near.position - transform.position).sqrMagnitude) near = other.Head;
        look.Pose(mood, Time.time - moodSince, speed, moved.magnitude, hears ? transform.position + transform.forward * 5f + Vector3.up * 1.4f : near.position);

        stride += moved.magnitude;
        if (stride > (mood == Mood.Chasing ? 1.1f : 0.7f))
        {
            stride = 0f;
            steps.pitch = Random.Range(0.85f, 1.15f);
            steps.PlayOneShot(step, mood == Mood.Chasing ? 1f : 0.4f);
        }
        if (!laughs || mood == Mood.Noticing || Time.time < nextLaugh) return;
        nextLaugh = Time.time + Random.Range(6f, 11f);
        voice.PlayOneShot(cry, mood == Mood.Chasing ? 1f : 0.55f);
    }

    // ---------- Playing with friends ----------

    public virtual void WriteState(BinaryWriter w)
    {
        PlayerPose.Put(w, transform.position);
        w.Write(transform.eulerAngles.y);
        w.Write((byte)((int)mood | (IsGone || IsBanned ? 16 : 0)));
    }

    public virtual void ReadState(BinaryReader r)
    {
        hostPosition = PlayerPose.Vector(r);
        hostYaw = r.ReadSingle();
        int flags = r.ReadByte();
        IsGone = (flags & 16) != 0;
        if (voice != null) SetMood((Mood)(flags & 3));
        hostTime = Time.time;
    }

    void FollowHost()
    {
        if (agent.enabled) agent.enabled = false;
        if (hostTime < 0f) return;
        float share = Vector3.Distance(transform.position, hostPosition) > 3f ? 1f : 1f - Mathf.Exp(-12f * Time.deltaTime);
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, hostPosition, share), Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, hostYaw, 0f), share));
    }

    // ---------- The owner's hammers and menu ----------

    public virtual void Ban(float seconds)
    {
        bannedUntil = Time.time + seconds;
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.BanChaser, seconds);
            return;
        }
        GoTo(Farthest(), true);
        Feel(Mood.Alone);
    }

    public virtual void Vanish()
    {
        if (Coop.IsGuest) Coop.SendMod(Coop.Mod.VanishChaser, 1f);
        else IsGone = true;
    }

    public virtual void BringBack()
    {
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.ReturnChaser, 1f);
            return;
        }
        if (!IsGone) return;
        IsGone = false;
        bannedUntil = 0f;
        GoTo(Farthest(), true);
        Feel(Mood.Alone);
    }
}
