using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

/// <summary>
/// The feature of the house: someone in it is not a player. It looks like one of you, walks along with you and says back what you said.
/// Then its nails grow, and its arm, and in the end it is a pale skinwalker that chases one of you down. After that there is a next one.
/// Squeeze the grip on it to find it out in time.
/// </summary>
public class Imposter : Chaser
{
    enum Phase : byte { Hidden, Among, Turning, Hunting }

    const ulong DisguiseId = 2000;
    const int LastStage = 3;
    const float FirstSeconds = 16f, StageSeconds = 32f, HuntSeconds = 28f, HiddenSeconds = 14f, FoundSeconds = 40f, GivesUpSeconds = 4f;
    const int XpForFinding = 40;

    static readonly float[] Pitch = { 1f, 0.93f, 0.8f, 0.64f };

    Phase phase, shown;
    float until, nextSay, nextChoice, lostSince, nextPose, talkUntil;
    ulong who, sayer, finder;
    int stage, says, finds, heardSays, seenFinds;
    long prey = -1;
    Transform follow;
    RemotePlayer disguise;
    AudioSource mouth;
    AudioClip breath;
    bool leftHeld, rightHeld, toldOnce;
    Quaternion hands = Quaternion.identity;

    static ulong Me => MonsterMode.MyId;
    /// <summary>Animals notice before people do.</summary>
    public bool IsCreepy => phase > Phase.Among || phase == Phase.Among && stage >= 2;
    public RemotePlayer Disguise => disguise;
    public int Stage => stage;

    protected override void Start()
    {
        base.Start();
        breath = ProceduralSounds.Breath();
        until = Time.time + FirstSeconds;
    }

    // ---------- What it does. With friends, only the host's game runs this ----------

    protected override void Think()
    {
        if (game.IsOver || IsGone || spider.Frozen || IsBanned)
        {
            Stop();
            return;
        }
        if (spider.IsSafe(transform.position)) agent.Warp(lastOutside);
        else lastOutside = transform.position;

        switch (phase)
        {
            case Phase.Hidden:
                Stop();
                if (Time.time > until && People().Any()) Appear();
                break;
            case Phase.Among:
                Mingle();
                break;
            case Phase.Turning:
                Stop();
                Transform sees = Target(out _);
                if (sees != null) Turn(sees.position - transform.position, 6f);
                if (Time.time < until) return;
                phase = Phase.Hunting;
                until = Time.time + HuntSeconds;
                lostSince = -1f;
                Feel(Mood.Chasing);
                break;
            case Phase.Hunting:
                Hunt();
                break;
        }
    }

    /// <summary>Everyone it can get at: up, and outside of the safe room.</summary>
    List<(ulong id, Transform head, RemotePlayer friend)> People()
    {
        var all = new List<(ulong, Transform, RemotePlayer)>();
        if (!spider.CannotSeePlayer && !game.IsDown && !CoopLevel.Current.Monster.IAmMonster && !spider.IsSafe(player.position)) all.Add((Me, player, null));
        foreach (RemotePlayer friend in CoopLevel.Prey)
            if (!spider.IsSafe(friend.Head.position)) all.Add((friend.Id, friend.Head, friend));
        return all;
    }

    Transform Target(out RemotePlayer friend)
    {
        var found = People().FirstOrDefault(p => (long)p.id == prey);
        friend = found.friend;
        return found.head;
    }

    void Appear()
    {
        ulong[] ids = Coop.Online ? Coop.PlayerIds.Select(id => (ulong)id).ToArray() : new[] { Me };
        who = ids[Random.Range(0, ids.Length)];
        // Out of a room nobody is near, as if it had been there all along
        var people = People();
        int[] far = Enumerable.Range(0, spots.Length).OrderByDescending(i => people.Min(p => Flat(p.head.position - spots[i].position))).Take(3).ToArray();
        GoTo(far[Random.Range(0, far.Length)], true);
        phase = Phase.Among;
        stage = 0;
        follow = null;
        nextChoice = 0f;
        until = Time.time + StageSeconds;
        nextSay = Time.time + 7f;
    }

    void Mingle()
    {
        if (Time.time > until)
        {
            if (stage == LastStage)
            {
                var near = People().OrderBy(p => Flat(p.head.position - transform.position)).ToList();
                if (near.Count > 0) TurnOn((long)near[0].id);
                else until = Time.time + 4f;
                return;
            }
            stage++;
            until = Time.time + StageSeconds;
        }
        if (Time.time > nextChoice)
        {
            nextChoice = Time.time + Random.Range(7f, 15f);
            var people = People();
            follow = people.Count > 0 && Random.value < 0.55f + 0.12f * stage ? people[Random.Range(0, people.Count)].head : null;
            if (follow == null) GoTo(Random.Range(0, spots.Length), false);
        }
        if (follow != null && spider.IsSafe(follow.position)) nextChoice = 0f; // they went in without it
        if (follow != null)
        {
            Vector3 gap = follow.position - transform.position;
            float apart = Flat(gap), close = 2.3f - 0.35f * stage;
            if (apart > close + 0.5f)
            {
                agent.isStopped = false;
                agent.speed = apart > 6f ? 2.5f : 1.5f;
                agent.SetDestination(new Vector3(follow.position.x, transform.position.y, follow.position.z));
            }
            else if (apart < close)
            {
                Stop();
                Turn(gap, 4f);
            }
        }
        else
        {
            agent.isStopped = false;
            agent.speed = 1.4f;
        }
        if (Time.time < nextSay) return;
        nextSay = Time.time + Random.Range(8f, 15f) - 1.5f * stage;
        says++;
        var others = People();
        sayer = others.Count == 0 || Random.value < 0.65f ? who : others[Random.Range(0, others.Count)].id;
    }

    void TurnOn(long target)
    {
        prey = target;
        phase = Phase.Turning;
        until = Time.time + noticeSeconds;
        Feel(Mood.Noticing);
    }

    void Hunt()
    {
        Transform target = Target(out RemotePlayer friend);
        if (target == null)
        {
            Stop();
            if (lostSince < 0f) lostSince = Time.time;
            if (Time.time - lostSince > GivesUpSeconds) Hide(HiddenSeconds);
            return;
        }
        lostSince = -1f;
        if (Time.time > until)
        {
            Hide(HiddenSeconds);
            return;
        }
        agent.isStopped = false;
        agent.speed = RunSpeed;
        agent.SetDestination(new Vector3(target.position.x, transform.position.y, target.position.z));
        if (Flat(target.position - transform.position) >= catchDistance) return;
        Catch(friend);
        Hide(HiddenSeconds);
    }

    void Hide(float seconds)
    {
        phase = Phase.Hidden;
        until = Time.time + seconds;
        GoTo(Farthest(), true);
        Feel(Mood.Alone);
    }

    /// <summary>The host: this player squeezed its arm. Late on, that is a bad idea.</summary>
    public void Found(ulong by)
    {
        if (phase != Phase.Among || IsGone || IsBanned) return;
        if (stage == LastStage)
        {
            TurnOn((long)by);
            return;
        }
        finder = by;
        finds++;
        Hide(FoundSeconds);
    }

    // ---------- What everyone sees and hears ----------

    protected override bool Seen => base.Seen && phase >= Phase.Turning;

    protected override void Show()
    {
        base.Show();
        bool here = phase == Phase.Among && base.Seen;
        if (phase != shown)
        {
            if (phase == Phase.Among && !game.IsDown) game.Tell(toldOnce ? "SOMEONE NEW IS NOT A PLAYER\nFind out who" : "ONE OF THE PEOPLE IN THIS HOUSE\nIS NOT A PLAYER\nGrip it to find it out");
            toldOnce |= phase == Phase.Among;
            shown = phase;
        }
        if (finds != seenFinds)
        {
            seenFinds = finds;
            game.Tell(finder == Me ? $"YOU FOUND THE IMPOSTER\n{PlayerProgress.Award(XpForFinding)}" : $"{Coop.NameOf(finder)} FOUND THE IMPOSTER");
        }
        if (!here)
        {
            if (disguise != null) Destroy(disguise.gameObject);
            disguise = null;
            heardSays = says;
            return;
        }
        if (disguise == null)
        {
            disguise = CoopLevel.Current.AddPlayer(DisguiseId);
            mouth = disguise.Head.gameObject.AddComponent<AudioSource>();
            mouth.spatialBlend = 1f;
            mouth.minDistance = 2f;
            mouth.maxDistance = 25f;
            nextPose = 0f;
        }
        if (Time.time > nextPose)
        {
            nextPose = Time.time + 0.05f;
            disguise.Follow(MakePose());
        }
        disguise.Seems = Time.time < talkUntil;
        if (says != heardSays)
        {
            heardSays = says;
            Speak();
        }
        Grip();
    }

    void Speak()
    {
        AudioClip words = Echo.Say(sayer == Me ? Echo.Me : sayer) ?? Echo.Say(who == Me ? Echo.Me : who);
        if (words == null && stage < 2) return; // nobody has said anything yet
        mouth.pitch = Pitch[stage] * Random.Range(0.97f, 1.03f);
        mouth.PlayOneShot(words != null ? words : breath, stage == 0 ? 0.8f : 1f);
        float lasts = (words != null ? words.length : breath.length) / mouth.pitch;
        Voice.Deafen(lasts + 0.2f); // or it would hear itself
        if (words != null) talkUntil = Time.time + lasts;
    }

    void Grip()
    {
        CoopLevel level = CoopLevel.Current;
        bool left = level.Monster.LeftGrip, right = level.Monster.RightGrip;
        bool squeezed = left && !leftHeld && disguise.IsHit(level.LeftHand.position, 0.14f) || right && !rightHeld && disguise.IsHit(level.RightHand.position, 0.14f);
        leftHeld = left;
        rightHeld = right;
        if (!squeezed || game.IsDown || level.Monster.IAmMonster) return;
        if (Coop.IsGuest) Coop.SendExpose();
        else Found(Me);
    }

    /// <summary>Stands and walks like a player does, only less and less so.</summary>
    PlayerPose MakePose()
    {
        Vector3 feet = transform.position;
        feet.y = 0f;
        float t = Time.time, going = Mathf.Clamp01(speed), swing = going * Mathf.Sin(t * (5f + going * 2f));
        Quaternion facing = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        float odd = stage / (float)LastStage;
        // The head tips over, and now and then it jerks.
        float jerk = stage >= 2 && Mathf.PerlinNoise(t * 1.3f, 4f) > 0.66f ? Random.Range(-14f, 14f) : 0f;
        float tilt = 34f * odd * Mathf.Sin(t * 0.35f + 1f) + jerk;
        Quaternion head = facing * Quaternion.Euler(3f + 8f * odd + 3f * Mathf.Sin(t * 0.7f), (1f - odd) * 24f * Mathf.Sin(t * 0.43f) * Mathf.Sin(t * 0.19f), tilt);
        bool torch = stage == 0 || stage == 1 && Mathf.PerlinNoise(t * 5f, 9f) > 0.42f;
        bool bare = stage >= 2;
        float reach = 0.1f * odd * Mathf.Sin(t * 0.8f);
        Vector3 leftAt = feet + facing * new Vector3(-0.27f, 0.9f - 0.05f * odd, 0.09f + 0.2f * swing + reach);
        Vector3 rightAt = feet + facing * (bare ? new Vector3(0.31f, 0.86f - 0.16f * (stage - 1), 0.1f - 0.2f * swing) : new Vector3(0.22f, 1.13f + 0.02f * swing, 0.36f));
        Quaternion down = facing * Quaternion.Euler(72f, 0f, 0f);
        hands = Quaternion.Slerp(hands, facing * Quaternion.Euler(9f + 6f * Mathf.Sin(t * 0.9f), 13f * Mathf.Sin(t * 0.6f), 0f), 0.3f);
        return new PlayerPose
        {
            Copies = (ushort)(who + 1), Floor = 0f, Creep = stage,
            Head = feet + facing * new Vector3(0.05f * odd * Mathf.Sin(t * 0.35f + 1f), 1.68f - 0.05f * odd + 0.018f * Mathf.Abs(swing), 0.05f * odd), HeadTurn = head,
            Left = leftAt, LeftTurn = down, Right = rightAt, RightTurn = bare ? down : hands,
            LightOn = torch, Bare = bare,
        };
    }

    // ---------- Playing with friends ----------

    public override void WriteState(BinaryWriter w)
    {
        base.WriteState(w);
        w.Write((byte)((int)phase | stage << 2));
        w.Write((byte)who);
        w.Write((byte)sayer);
        w.Write((byte)says);
        w.Write((byte)finder);
        w.Write((byte)finds);
    }

    public override void ReadState(BinaryReader r)
    {
        base.ReadState(r);
        int now = r.ReadByte();
        phase = (Phase)(now & 3);
        stage = Mathf.Min(LastStage, now >> 2);
        who = r.ReadByte();
        sayer = r.ReadByte();
        says = r.ReadByte();
        finder = r.ReadByte();
        finds = r.ReadByte();
        if (joined) return;
        joined = true; // what happened before this player came is not news
        heardSays = says;
        seenFinds = finds;
    }

    bool joined;

    public override void Ban(float seconds)
    {
        base.Ban(seconds);
        if (Coop.IsGuest) return;
        phase = Phase.Hidden;
        until = Time.time + seconds;
    }

    public override void Vanish()
    {
        base.Vanish();
        if (!Coop.IsGuest) phase = Phase.Hidden;
    }

    public override void BringBack()
    {
        base.BringBack();
        if (Coop.IsGuest) return;
        phase = Phase.Hidden;
        until = Time.time + 3f;
    }

    void OnDestroy()
    {
        if (disguise != null) Destroy(disguise.gameObject);
    }
}
