using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// The Stalker: a pale ghost in a white dress. It turns up near a player and drifts after them, through walls too.
/// Light alone does not stop it. It leaves when someone faces it and switches their flashlight off and on many times.
/// </summary>
public class Ghost : MonoBehaviour, IMonster
{
    [SerializeField] HorrorGame game;
    [SerializeField] Flashlight flashlight;
    [SerializeField] Stalker spider;
    [SerializeField] Transform level;
    [Tooltip("The part that can be seen. The rest stays on, so it can come back.")]
    [SerializeField] Transform figure;

    [Tooltip("Another monster lives on this map. The mod menu can still call the Stalker.")]
    [SerializeField] bool staysAway;

    [Header("Visits")]
    [SerializeField] float secondsBeforeFirstVisit = 40f;
    [SerializeField] Vector2 secondsBetweenVisits = new Vector2(35f, 65f);
    [SerializeField] float appearDistance = 9f;

    [Header("Behaviour")]
    [SerializeField] float baseSpeed = 0.85f;
    [SerializeField] float speedPerFuse = 0.12f;
    [SerializeField] float catchDistance = 0.75f;
    [Tooltip("Turning the light off is one switch and turning it on is another.")]
    [SerializeField] int switchesToLeave = 10;
    [SerializeField] float secondsToForgetSwitches = 2.5f;
    [SerializeField] float switchDistance = 13f;
    [SerializeField, Range(0f, 90f)] float facingAngle = 35f;
    [SerializeField] float stopAfterSwitch = 0.55f;

    const float LeavingSeconds = 0.6f;

    readonly Dictionary<ulong, bool> friendLights = new Dictionary<ulong, bool>();
    AudioSource breath, voice;
    AudioClip shriek;
    Transform player;
    bool wasOn, explained, hostSaysHere;
    int switches;
    float nextVisit, lastSwitch = -99f, mySwitch = -99f, bannedUntil, leftAt = -99f, hostTime = -1f;
    Vector3 hostPosition;

    public bool IsHere { get; private set; }
    public bool IsGone { get; private set; }
    public bool IsBanned => Time.time < bannedUntil;
    public float Size => 1.3f; // tall and thin, so the hammers reach it as easily as a big spider
    public Vector3 Middle => transform.position + Vector3.up * 1.2f;
    /// <summary>How close it is to being driven off, from 0 to 1.</summary>
    float Fear => Mathf.Clamp01((float)switches / switchesToLeave);

    void Start()
    {
        player = Camera.main.transform;
        breath = MakeVoice();
        breath.clip = ProceduralSounds.Breath();
        breath.loop = true;
        voice = MakeVoice();
        shriek = ProceduralSounds.Shriek();
        wasOn = flashlight.IsOn;
        nextVisit = Time.time + secondsBeforeFirstVisit;
        figure.gameObject.SetActive(false);
        if (hostTime < 0f) IsGone = staysAway;
    }

    AudioSource MakeVoice()
    {
        var source = gameObject.AddComponent<AudioSource>();
        source.spatialBlend = 1f;
        source.minDistance = 1.5f;
        source.maxDistance = 18f;
        source.playOnAwake = false;
        return source;
    }

    void Update()
    {
        CountMySwitches();
        if (Coop.IsGuest) FollowHost();
        else Haunt();
        Look();
    }

    // ---------- What it does. With friends, only the host's game runs this ----------

    void Haunt()
    {
        CountFriendsSwitches();
        if (game.IsOver || IsGone) return;

        Transform prey = spider.Nearest(transform.position, out RemotePlayer friend);
        if (prey != null && spider.IsSafe(prey.position)) prey = null;
        if (!IsHere)
        {
            // The wait only runs down while there is someone to visit.
            if (prey == null || spider.Frozen) nextVisit += Time.deltaTime;
            else if (Time.time >= nextVisit && !IsBanned) Appear(PickSomeone());
            return;
        }
        if (prey == null)
        {
            Leave(false);
            return;
        }
        if (switches > 0 && Time.time - lastSwitch > secondsToForgetSwitches) switches = 0;
        if (switches >= switchesToLeave)
        {
            Leave(true);
            return;
        }

        Vector3 to = prey.position - transform.position;
        to.y = 0f;
        if (to.sqrMagnitude > 0.001f) transform.rotation = Quaternion.LookRotation(to);
        if (spider.Frozen || Time.time - lastSwitch < stopAfterSwitch) return;
        float speed = baseSpeed + speedPerFuse * game.FusesTaken;
        transform.position += Vector3.ClampMagnitude(to, speed * Time.deltaTime);

        if (to.magnitude >= catchDistance) return;
        if (friend == null) game.Lose();
        else Coop.SendCaught(friend.Id);
        if (Coop.Online) Leave(false);
    }

    /// <summary>Anyone out of the safe room, so it does not always go for the same player.</summary>
    Transform PickSomeone()
    {
        var all = CoopLevel.Prey.Select(p => p.Head).Where(h => !spider.IsSafe(h.position)).ToList();
        if (!spider.CannotSeePlayer && !game.IsDown && !spider.IsSafe(player.position)) all.Add(player);
        return all[Random.Range(0, all.Count)];
    }

    void Appear(Transform prey)
    {
        // Somewhere it can be seen from: as far off as the walls allow, and never right on top of them.
        Vector3 eyes = prey.position, best = Vector3.zero;
        float bestScore = float.NegativeInfinity, turn = Random.Range(0f, 360f);
        for (int i = 0; i < 16; i++)
        {
            Vector3 way = Quaternion.Euler(0f, turn + i * 22.5f, 0f) * Vector3.forward;
            float free = appearDistance;
            foreach (RaycastHit hit in Physics.RaycastAll(eyes, way, appearDistance, ~0, QueryTriggerInteraction.Ignore))
                if (hit.transform.IsChildOf(level)) free = Mathf.Min(free, hit.distance - 0.5f);
            Vector3 spot = eyes + way * free;
            if (free < 3.5f || spider.IsSafe(spot)) continue;
            float score = Mathf.Min(free, 7f) + Random.Range(0f, 2f);
            if (score <= bestScore) continue;
            bestScore = score;
            best = spot;
        }
        if (bestScore < 0f)
        {
            nextVisit = Time.time + 4f; // too tight here
            return;
        }
        // Everything in the level is on one floor.
        transform.position = new Vector3(best.x, 0f, best.z);
        switches = 0;
        lastSwitch = -99f;
        Show();
    }

    void Show()
    {
        IsHere = true;
        voice.PlayOneShot(shriek, 0.35f);
        breath.Play();
    }

    void Leave(bool scared)
    {
        nextVisit = Time.time + Random.Range(secondsBetweenVisits.x, secondsBetweenVisits.y);
        Hide(scared);
    }

    void Hide(bool scared)
    {
        if (!IsHere) return;
        IsHere = false;
        switches = 0;
        leftAt = Time.time;
        breath.Stop();
        if (!scared) return;
        voice.PlayOneShot(shriek);
        if (Time.time - mySwitch < 2f) game.StalkerGone();
    }

    // ---------- Switching the light at it ----------

    void CountMySwitches()
    {
        if (flashlight.IsOn == wasOn) return;
        wasOn = flashlight.IsOn;
        if (!IsHere || !Faces(player)) return;
        mySwitch = Time.time;
        if (!Coop.IsGuest) AddSwitch();
    }

    void CountFriendsSwitches()
    {
        foreach (RemotePlayer friend in Coop.Others)
        {
            bool on = friend.LightOn;
            bool changed = friendLights.TryGetValue(friend.Id, out bool before) && before != on;
            friendLights[friend.Id] = on;
            if (changed && IsHere && Faces(friend.Head)) AddSwitch();
        }
    }

    void AddSwitch()
    {
        switches++;
        lastSwitch = Time.time;
    }

    bool Faces(Transform eyes)
    {
        Vector3 to = Middle - eyes.position, ahead = eyes.forward;
        to.y = ahead.y = 0f;
        return to.magnitude < switchDistance && Vector3.Angle(ahead, to) < facingAngle;
    }

    // ---------- How it looks ----------

    void Look()
    {
        float going = (Time.time - leftAt) / LeavingSeconds;
        bool seen = IsHere || going < 1f && !IsGone;
        if (figure.gameObject.activeSelf != seen) figure.gameObject.SetActive(seen);
        if (!seen) return;

        // It hangs in the air, shakes as the light gets to it, and is pulled up thin when it goes.
        float shake = 0.05f * Fear;
        float hang = 0.05f * Mathf.Sin(Time.time * 1.7f);
        figure.localPosition = new Vector3(Random.Range(-shake, shake), hang, Random.Range(-shake, shake));
        figure.localRotation = Quaternion.Euler(3f * Mathf.Sin(Time.time * 0.9f), 0f, 4f * Mathf.Sin(Time.time * 1.3f) + Random.Range(-1f, 1f) * 9f * Fear);
        float thin = IsHere ? 1f : Mathf.Clamp01(1f - going);
        figure.localScale = new Vector3(thin, 1f + 0.6f * (1f - thin), thin);

        if (explained || !IsHere || Vector3.Distance(player.position, Middle) > 10f) return;
        explained = true;
        game.StalkerCame();
    }

    // ---------- Playing with friends ----------

    public void WriteState(BinaryWriter w)
    {
        PlayerPose.Put(w, transform.position);
        w.Write(transform.eulerAngles.y);
        w.Write((byte)switches);
        w.Write((byte)((IsHere ? 1 : 0) | (IsGone ? 2 : 0)));
    }

    public void ReadState(BinaryReader r)
    {
        hostPosition = PlayerPose.Vector(r);
        float yaw = r.ReadSingle();
        int count = r.ReadByte();
        byte flags = r.ReadByte();
        hostSaysHere = (flags & 1) != 0;
        IsGone = (flags & 2) != 0;
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (hostSaysHere) switches = count;
        hostTime = Time.time;
    }

    void FollowHost()
    {
        if (hostTime < 0f) return;
        if (hostSaysHere && !IsHere)
        {
            transform.position = hostPosition;
            Show();
        }
        // Nearly enough switches the last time we heard means it was driven off.
        else if (!hostSaysHere && IsHere) Hide(!IsGone && switches >= switchesToLeave - 2);
        if (IsHere) transform.position = Vector3.Lerp(transform.position, hostPosition, 1f - Mathf.Exp(-12f * Time.deltaTime));
    }

    // ---------- The owner's hammers and menu ----------

    public void Ban(float seconds)
    {
        bannedUntil = Time.time + seconds;
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.BanGhost, seconds);
            return;
        }
        Hide(true);
        nextVisit = bannedUntil;
    }

    public void Vanish()
    {
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.VanishGhost, 1f);
            return;
        }
        Hide(false);
        IsGone = true;
    }

    /// <summary>Brings it back after the monster hammer, or calls it over early. It turns up a few seconds later.</summary>
    public void BringBack()
    {
        if (Coop.IsGuest)
        {
            Coop.SendMod(Coop.Mod.ReturnGhost, 1f);
            return;
        }
        IsGone = false;
        bannedUntil = 0f;
        if (!IsHere) nextVisit = Time.time + 3f;
    }
}
