using System.Linq;
using UnityEngine;

/// <summary>
/// The skeleton of the dungeon. It is locked in a cage until the first fuse is taken or the first generator runs.
/// From then on it always knows where everybody is, and comes for whoever is nearest. It never gives up, but it isn't fast.
/// Every fuse, generator and bone makes it a little faster.
/// </summary>
public class Skeleton : Chaser
{
    [Tooltip("Turns about its own up when the cage opens.")]
    [SerializeField] Transform cageDoor;
    [SerializeField] float doorOpens = 118f;
    [SerializeField] float speedPerFind = 0.07f;
    [Tooltip("How long it stays away after it caught a friend, or after the ban hammer.")]
    [SerializeField] float restSeconds = 8f;

    const float GetsOutAfter = 1.1f, DoorSeconds = 0.9f;
    const float Startled = 2.2f;

    Quaternion shut;
    Collider shutBox;
    AudioSource door;
    AudioClip bang, creak, rattle;
    bool wasOut, hunted;
    bool inside; // in the cage. The floor it can walk on ends at the door, so it is put there and steps out by itself
    float outSince = -99f, restUntil, nextRattle;

    /// <summary>The same for everyone in the lobby, because fuses and generators are.</summary>
    bool IsOut => game.FusesTaken + game.GeneratorsOn > 0;
    float Speed => (baseChase + speedPerFind * (game.FusesTaken + game.GeneratorsOn + game.BonesTaken)) * Puddle.SpeedAt(transform.position);
    float baseChase;
    /// <summary>Tests read this.</summary>
    public string State => $"{(IsOut ? "out" : "caged")} {mood} at {transform.position:F1} speed {speed:F1} gap {DistanceToPlayer:F1}";

    protected override void Start()
    {
        shut = cageDoor.localRotation;
        shutBox = cageDoor.GetComponent<Collider>();
        base.Start();
        baseChase = ChaseSpeed;
        cry = ProceduralSounds.Rattle();
        bang = ProceduralSounds.Bang();
        creak = ProceduralSounds.Creak();
        rattle = ProceduralSounds.Clunk();
        door = cageDoor.gameObject.AddComponent<AudioSource>();
        door.spatialBlend = 1f;
        door.minDistance = 3f;
        door.maxDistance = 45f;
        Step = ProceduralSounds.BoneStep();
        LockUp();
        wasOut = IsOut;
        if (wasOut) outSince = Time.time - 10f; // it got out before this player joined
    }

    /// <summary>Back behind the bars.</summary>
    void LockUp()
    {
        GoTo(0, true);
        if (IsOut) return;
        inside = true;
        hunted = false;
        agent.updatePosition = false;
        transform.position = lastOutside = spots[0].position;
    }

    /// <summary>From the cage to the floor in front of it. True once it is out.</summary>
    bool StepOut()
    {
        if (!inside) return true;
        Vector3 floor = agent.nextPosition;
        transform.position = Vector3.MoveTowards(transform.position, floor, 1.2f * Time.deltaTime);
        if ((transform.position - floor).sqrMagnitude > 0.0004f) return false;
        inside = false;
        agent.Warp(floor);
        agent.updatePosition = true;
        return true;
    }

    /// <summary>Before it is put somewhere else.</summary>
    void LetOut()
    {
        if (!inside) return;
        inside = false;
        agent.updatePosition = true;
    }

    /// <summary>Someone who hides in the open cage can be reached from its door.</summary>
    bool InCage(Vector3 at)
    {
        Vector3 gap = at - spots[0].position;
        return Mathf.Abs(gap.x) < 1.2f && gap.z > -0.6f && gap.z < 1.9f;
    }

    // ---------- What it does. With friends, only the host's game runs this ----------

    protected override void Think()
    {
        if (game.IsOver || IsGone || spider.Frozen || IsBanned)
        {
            Stop();
            return;
        }
        if (!IsOut || Time.time < outSince + GetsOutAfter)
        {
            Stop();
            return;
        }
        if (!inside && spider.IsSafe(transform.position)) agent.Warp(lastOutside);
        else lastOutside = transform.position;

        Transform prey = spider.Nearest(transform.position, out RemotePlayer friend);
        if (prey != null && spider.IsSafe(prey.position)) prey = null;
        if (Time.time < restUntil) prey = null;

        if (!hunted)
        {
            hunted = true;
            Feel(Mood.Noticing);
        }
        if (mood == Mood.Noticing)
        {
            Stop();
            if (Time.time > outSince + DoorSeconds + GetsOutAfter) StepOut();
            if (prey != null) Turn(prey.position - transform.position, 5f);
            if (!inside && Time.time > outSince + GetsOutAfter + Startled) Feel(Mood.Chasing);
            return;
        }
        if (prey == null)
        {
            // Nobody outside the safe room. It wanders, so that nobody finds it waiting at their door.
            if (mood != Mood.Wandering)
            {
                GoTo(Random.Range(0, spots.Length), false);
                Feel(Mood.Wandering);
            }
            else if (!agent.pathPending && agent.remainingDistance < 0.6f) GoTo(Random.Range(0, spots.Length), false);
            agent.isStopped = false;
            agent.speed = 1.3f;
            return;
        }
        if (mood != Mood.Chasing) Feel(Mood.Chasing);
        agent.isStopped = false;
        agent.speed = Speed;
        agent.SetDestination(new Vector3(prey.position.x, transform.position.y, prey.position.z));
        if (Flat(prey.position - transform.position) >= (InCage(prey.position) ? 2.8f : catchDistance)) return;
        Catch(friend);
        restUntil = Time.time + restSeconds;
    }

    // ---------- How it looks and sounds. Everyone runs this ----------

    protected override void Show()
    {
        bool isOut = IsOut;
        if (isOut && !wasOut)
        {
            outSince = Time.time;
            door.PlayOneShot(bang);
            door.PlayOneShot(creak, 0.8f);
            if (!IsGone) game.SkeletonOut();
        }
        wasOut = isOut;
        if (shutBox.enabled == isOut) shutBox.enabled = !isOut; // it can't push anyone as it swings
        float open = Mathf.Clamp01((Time.time - outSince) / DoorSeconds);
        if (!isOut) open = 0f;
        cageDoor.localRotation = shut * Quaternion.Euler(0f, doorOpens * open * open * (3f - 2f * open), 0f);

        var bones = (SkeletonLook)look;
        bones.Caged = !isOut;
        base.Show();
        if (bones.Shaking && Seen && Time.time > nextRattle)
        {
            nextRattle = Time.time + 0.13f;
            voice.pitch = Random.Range(1.2f, 1.7f);
            voice.PlayOneShot(rattle, 0.35f);
        }
        else if (!bones.Shaking) voice.pitch = 1f;
    }

    public override void Ban(float seconds)
    {
        LetOut();
        base.Ban(seconds);
        if (Coop.IsGuest) return;
        if (!IsOut) LockUp();
    }

    public override void BringBack()
    {
        LetOut();
        base.BringBack();
        if (Coop.IsGuest) return;
        if (!IsOut) LockUp();
    }
}
