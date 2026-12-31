using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// The Mannequin. It only moves while nobody looks at it, and then it is fast. Its plastic feet can be heard.
/// Stared at for long enough it gives up, and is gone the next time everyone looks away.
/// </summary>
public class Mannequin : MonoBehaviour, IMonster
{
    [SerializeField] HorrorGame game;
    [SerializeField] Stalker spider; // knows who can be hunted
    [SerializeField] Transform level;
    [SerializeField] MannequinBody body;
    [SerializeField] Transform[] hidingSpots;
    [Tooltip("It does not live on this map. The mod menu can still call it.")]
    [SerializeField] bool staysAway;

    [Header("Visits")]
    [SerializeField] float secondsBeforeFirstVisit = 30f;
    [SerializeField] Vector2 secondsBetweenVisits = new Vector2(30f, 55f);

    [Header("Behaviour")]
    [SerializeField] float baseSpeed = 2.3f;
    [SerializeField] float speedPerFuse = 0.14f;
    [SerializeField] float catchDistance = 0.85f;
    [Tooltip("Half of what a headset shows, and a little more, so that it is never seen moving in the corner of an eye.")]
    [SerializeField, Range(0f, 90f)] float seenAngle = 56f;
    [SerializeField] float seenFrom = 32f;
    [Tooltip("How long it has to be stared at from close by before it gives up. With friends it takes longer.")]
    [SerializeField] float stareAlone = 9f, stareTogether = 18f;
    [SerializeField] float stareDistance = 14f;

    NavMeshAgent agent;
    AudioSource steps, voice;
    AudioClip creak;
    Transform player;
    float nextVisit, bannedUntil, nextPose, stared, hostTime = -1f, hostYaw, myStare = -99f;
    int pose = -1, hostPose;
    bool explained, moving, wasSeen, hostSaysHere, hostSaysMoving;
    Vector3 hostPosition;

    public bool IsHere { get; private set; }
    public bool IsGone { get; private set; }
    public bool IsBanned => Time.time < bannedUntil;
    public float Size => 1.2f;
    public Vector3 Middle => transform.position + Vector3.up * 1.05f;
    /// <summary>Tests read this.</summary>
    public string State => $"{(IsGone ? "gone" : IsHere ? "here" : "away")} at {transform.position:F1} pose {pose} {(moving ? "moving" : "still")} stared {stared:F1}";

    void Awake()
    {
        steps = MakeVoice();
        steps.clip = ProceduralSounds.PlasticSteps();
        steps.loop = true;
        voice = MakeVoice();
        creak = ProceduralSounds.Creak();
        agent = gameObject.AddComponent<NavMeshAgent>();
        agent.radius = 0.28f;
        agent.height = 1.8f;
        agent.angularSpeed = 900f;
        agent.acceleration = 40f;
        agent.enabled = false;
    }

    void Start()
    {
        player = Camera.main.transform;
        if (!IsHere) nextVisit = Time.time + secondsBeforeFirstVisit;
        if (hostTime < 0f) IsGone |= staysAway;
        body.gameObject.SetActive(IsHere);
        Strike(MannequinBody.Standing);
    }

    AudioSource MakeVoice()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 1f;
        source.minDistance = 1.5f;
        source.maxDistance = 16f;
        source.playOnAwake = false;
        return source;
    }

    void Update()
    {
        if (Coop.IsGuest) FollowHost();
        else Hunt();
        bool walks = IsHere && moving;
        if (walks != steps.isPlaying)
        {
            if (walks) steps.Play();
            else steps.Stop();
        }
        if (body.gameObject.activeSelf != IsHere) body.gameObject.SetActive(IsHere);
        if (explained || !IsHere || game.IsDown || Vector3.Distance(player.position, Middle) > 11f || !Sees(player, Middle)) return;
        explained = true;
        game.MannequinCame();
    }

    // ---------- What it does. With friends, only the host's game runs this ----------

    void Hunt()
    {
        if (game.IsOver || IsGone)
        {
            Stop();
            return;
        }
        Transform prey = spider.Nearest(transform.position, out RemotePlayer friend);
        if (prey != null && spider.IsSafe(prey.position)) prey = null;
        if (!IsHere)
        {
            // The wait only runs down while there is someone to visit.
            if (prey == null || spider.Frozen) nextVisit += Time.deltaTime;
            else if (Time.time >= nextVisit && !IsBanned) Appear(prey);
            return;
        }

        bool seen = AnyoneSees(out bool close);
        if (seen && !wasSeen && moving) voice.PlayOneShot(creak, 0.8f); // caught in the middle of a step
        wasSeen = seen;
        if (seen)
        {
            Stop();
            if (close) stared += Time.deltaTime;
            return;
        }
        if (stared >= (Coop.Online && Coop.Others.Any() ? stareTogether : stareAlone))
        {
            Leave();
            game.MannequinGone();
            return;
        }
        stared = Mathf.Max(0f, stared - 0.25f * Time.deltaTime);
        if (prey == null || spider.Frozen)
        {
            Stop();
            return;
        }

        float gap = Flat(prey.position - transform.position);
        if (!agent.enabled) Wake();
        if (!agent.enabled) return;
        agent.isStopped = false;
        agent.speed = (baseSpeed + speedPerFuse * game.FusesTaken) * Puddle.SpeedAt(transform.position);
        agent.SetDestination(new Vector3(prey.position.x, transform.position.y, prey.position.z));
        moving = true;
        if (Time.time >= nextPose)
        {
            nextPose = Time.time + 0.45f;
            Strike(gap < 3f ? MannequinBody.Reaching : Random.Range(1, MannequinBody.Walking));
        }
        if (gap < 3f && pose != MannequinBody.Reaching) Strike(MannequinBody.Reaching);
        if (gap >= catchDistance) return;
        if (friend == null) game.Lose("THE MANNEQUIN GOT YOU");
        else Coop.SendCaught(friend.Id);
        if (Coop.Online) Leave();
    }

    static float Flat(Vector3 gap) => new Vector2(gap.x, gap.z).magnitude;

    void Wake()
    {
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit floor, 2f, NavMesh.AllAreas)) return;
        transform.position = floor.position;
        agent.enabled = true;
    }

    void Stop()
    {
        moving = false;
        // Switched off, it cannot slide or turn by even a hair.
        if (agent.enabled) agent.enabled = false;
    }

    void Strike(int which)
    {
        if (pose == which) return;
        pose = which;
        body.Set(which);
    }

    // ---------- Who looks at it ----------

    bool AnyoneSees(out bool close)
    {
        bool seen = close = false;
        if (!game.IsDown && Sees(player, transform.position))
        {
            seen = true;
            close = IsClose(player);
            if (close) myStare = Time.time;
        }
        foreach (RemotePlayer friend in Coop.Others)
        {
            if (friend.IsBot || friend.IsDown || friend.IsMonster || !Sees(friend.Head, transform.position)) continue;
            seen = true;
            close |= IsClose(friend.Head);
        }
        return seen;
    }

    bool IsClose(Transform eyes) => Vector3.Distance(eyes.position, Middle) < stareDistance;

    /// <summary>In view, with no wall in between. Its head, its middle and its legs all count.</summary>
    bool Sees(Transform eyes, Vector3 feet)
    {
        Vector3 from = eyes.position, ahead = eyes.forward, to = Middle - from;
        if (to.magnitude > seenFrom) return false;
        // So close that a part of it is in view even when its middle is not
        float wide = seenAngle + Mathf.Atan2(0.45f, Mathf.Max(0.3f, to.magnitude)) * Mathf.Rad2Deg;
        if (Vector3.Angle(ahead, to) > wide && Vector3.Angle(ahead, to + Vector3.up * 0.65f) > wide) return false;
        CoopLevel here = CoopLevel.Current;
        Vector3 aside = Vector3.Cross(Vector3.up, to).normalized * 0.25f, ground = transform.position;
        return here.IsClear(from, ground + Vector3.up * 1.6f) || here.IsClear(from, ground + Vector3.up * 1.05f + aside) || here.IsClear(from, ground + Vector3.up * 1.05f - aside)
            || here.IsClear(from, ground + Vector3.up * 0.35f);
    }

    // ---------- Coming and going ----------

    void Appear(Transform prey)
    {
        // Not too near, and never where someone would see it pop up.
        Vector3 best = Vector3.zero;
        float bestScore = float.NegativeInfinity;
        foreach (Transform spot in hidingSpots)
        {
            float far = Flat(spot.position - prey.position);
            if (far < 9f || spider.IsSafe(spot.position)) continue;
            transform.position = spot.position;
            if (AnyoneSees(out _)) continue;
            float score = -Mathf.Abs(far - 16f) + Random.Range(0f, 8f);
            if (score <= bestScore) continue;
            bestScore = score;
            best = spot.position;
        }
        if (float.IsInfinity(bestScore))
        {
            nextVisit = Time.time + 3f;
            return;
        }
        transform.position = best;
        stared = 0f;
        wasSeen = false;
        IsHere = true;
    }

    void Leave()
    {
        Stop();
        IsHere = false;
        stared = 0f;
        nextVisit = Time.time + Random.Range(secondsBetweenVisits.x, secondsBetweenVisits.y);
    }

    // ---------- Playing with friends ----------

    public void WriteState(BinaryWriter w)
    {
        PlayerPose.Put(w, transform.position);
        w.Write(transform.eulerAngles.y);
        w.Write((byte)Mathf.Max(0, pose));
        w.Write((byte)((IsHere ? 1 : 0) | (IsGone ? 2 : 0) | (moving ? 4 : 0)));
    }

    public void ReadState(BinaryReader r)
    {
        hostPosition = PlayerPose.Vector(r);
        hostYaw = r.ReadSingle();
        hostPose = r.ReadByte();
        byte flags = r.ReadByte();
        hostSaysHere = (flags & 1) != 0;
        IsGone = (flags & 2) != 0;
        hostSaysMoving = (flags & 4) != 0;
        hostTime = Time.time;
    }

    void FollowHost()
    {
        if (hostTime < 0f) return;
        if (agent.enabled) agent.enabled = false;
        bool sees = IsHere && !game.IsDown && Sees(player, transform.position);
        if (sees && IsClose(player)) myStare = Time.time;
        if (hostSaysHere != IsHere)
        {
            if (!hostSaysHere && Time.time - myStare < 4f && !IsGone && !game.IsDown) game.MannequinGone();
            IsHere = hostSaysHere;
            Put();
            return;
        }
        if (!IsHere) return;
        // The news is a moment old, so it could be caught moving. It waits until this player looks away too.
        float behind = Vector3.Distance(transform.position, hostPosition);
        moving = hostSaysMoving && !sees;
        if (sees && behind < 1.2f) return;
        float share = behind > 3f ? 1f : 1f - Mathf.Exp(-14f * Time.deltaTime);
        transform.SetPositionAndRotation(Vector3.Lerp(transform.position, hostPosition, share), Quaternion.Euler(0f, hostYaw, 0f));
        Strike(hostPose);
    }

    void Put()
    {
        transform.SetPositionAndRotation(hostPosition, Quaternion.Euler(0f, hostYaw, 0f));
        Strike(hostPose);
    }

    // ---------- The owner's hammers and menu ----------

    public void Ban(float seconds)
    {
        bannedUntil = Time.time + seconds;
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.BanMannequin, seconds);
            return;
        }
        Leave();
        nextVisit = bannedUntil;
    }

    public void Vanish()
    {
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.VanishMannequin, 1f);
            return;
        }
        Leave();
        IsGone = true;
    }

    /// <summary>Brings it back after the monster hammer, or calls it to a map where it does not live.</summary>
    public void BringBack()
    {
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.ReturnMannequin, 1f);
            return;
        }
        IsGone = false;
        bannedUntil = 0f;
        if (!IsHere) nextVisit = Time.time + 3f;
    }
}
