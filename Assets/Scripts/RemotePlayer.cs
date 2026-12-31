using System.Linq;
using UnityEngine;

/// <summary>A friend in the lobby: a body that follows what their headset sends.</summary>
public class RemotePlayer : MonoBehaviour
{
    public const int LeftBit = 1, RightBit = 2, HeadBit = 4, LeftHandBit = 8, RightHandBit = 16, LeftLegBit = 32, RightLegBit = 64;
    /// <summary>Sent with HeadBit by someone who pulled their own head off.</summary>
    public const int OwnHeadBit = 128;

    [SerializeField] PlayerBody body;
    [SerializeField] Outfit outfit;
    [SerializeField] Transform head, left, right;
    [SerializeField] Light beam;
    [SerializeField] Renderer[] parts;
    [Tooltip("The name above their head.")]
    [SerializeField] TextMesh nameTag;
    [Tooltip("How far from the middle of the body still counts as a hit.")]
    [SerializeField] float bodyRadius = 0.24f;

    const int MostBeams = 4; // drawn at once. A headset can't keep up with nine

    PlayerPose pose;
    bool tooMany;
    float nextName, nextCount;
    float lastHeard;
    MaterialPropertyBlock tint;

    RemoteVoice voice;
    public RemoteVoice Voice => voice != null ? voice : voice = head.gameObject.AddComponent<RemoteVoice>();

    readonly Transform[] heldBy = new Transform[3]; // left arm, right arm, head
    MonsterLook monster;
    Transform ride; // the kart they sit in
    readonly Vector3[] seatAt = new Vector3[3];
    readonly Quaternion[] seatTurn = new Quaternion[3];
    int justLost;
    float justLostUntil;

    public PlayerBody Body => body;
    public bool IsBot => Id >= 1000;
    public PlayerPose Pose => pose;
    /// <summary>Plays the monster, also while they look like a player.</summary>
    public bool IsMonster => pose != null && pose.Monster;
    /// <summary>A monster that looks like one.</summary>
    public bool IsBeast => pose != null && IsBeastIn(pose);
    static bool IsBeastIn(PlayerPose pose) => pose.Monster && pose.Copies == 0;
    /// <summary>The imposter is speaking with someone's voice.</summary>
    public bool Seems { get; set; }
    Pet pet;
    public Pet Pet => pet;
    public bool IsDown => pose == null || pose.Down;
    /// <summary>The monster has hold of them.</summary>
    public bool IsHeld => heldBy[0] != null || heldBy[1] != null || heldBy[2] != null;
    /// <summary>Limbs that were ripped off. Counts one from the moment it comes off here, before their headset has said so.</summary>
    public int Missing => Taken | Pulled(0) | Pulled(1);

    /// <summary>What the monster took, and the head whoever took it.</summary>
    int Taken => ((pose == null ? 0 : pose.Missing) | (Time.time < justLostUntil ? justLost : 0)) & ~OwnHeadBit;

    /// <summary>What the body shows. In roulette a head can also be shot off.</summary>
    int Gone => Taken | (CoopLevel.Current.Roulette.IsHeadless((long)Id) ? HeadBit : 0);

    /// <summary>All of it: what the monster took, what they pulled off and what was shot off.</summary>
    public int Lost => Missing | Gone;

    int Stage(int side) => StageIn(pose, side);
    static int StageIn(PlayerPose pose, int side) => pose == null ? 0 : Mathf.Min(PlayerBody.LastStage, side == 0 ? pose.Limbs & 15 : pose.Limbs >> 4);
    /// <summary>What they pulled off themselves, until it has grown back.</summary>
    int Pulled(int side) => Stage(side) == PlayerBody.Whole ? 0 : (LeftHandBit << side) | (Stage(side) >= PlayerBody.ArmOff ? LeftBit << side : 0);
    /// <summary>The monster can take one leg, and not both.</summary>
    public bool CanLoseLeg => (Taken & (LeftLegBit | RightLegBit)) == 0 && (pose == null || !pose.Legless);

    public ulong Id { get; set; }
    public Transform Head => head;
    /// <summary>How loud they are, from 0 to 1.</summary>
    public float Noise => pose == null ? 0f : pose.Noise / 100f;
    /// <summary>The look of the revolver when it is their turn.</summary>
    public int Gun => pose == null ? 0 : pose.Gun;
    /// <summary>What holds the revolver: 0 nothing, 1 the left hand, 2 the right one.</summary>
    public int GunHand => pose == null ? 0 : Mathf.Min(2, pose.GunHand);
    public bool IsOwner => pose != null && pose.Owner;
    public bool LightOn { get; private set; }
    /// <summary>Someone the spider can go after.</summary>
    public bool CanBeHunted => pose != null && !pose.Monster && !pose.Unseen && !pose.Down && Time.time - lastHeard < 3f;

    public void Follow(PlayerPose now)
    {
        bool first = pose == null;
        PlayerPose before = pose;
        if (now.Copies > 0) DressAsCopied(now);
        pose = now;
        lastHeard = Time.time;
        Transform rode = ride;
        ride = now.Riding ? CoopLevel.Current.Race.KartFor(this, now) : null;
        if (rode != null && !now.Riding) CoopLevel.Current.Race.GotOut(Id);
        body.Ride = ride;
        if (ride != null && rode != ride || rode != null && ride == null) Move(1f);
        else if (ride == null && !now.Riding) if (first || Vector3.Distance(head.position, now.Head) > 2f) Move(1f);
        bool beast = IsBeastIn(now);
        body.Hidden = beast;
        body.Creep = now.Creep;
        body.Legless = now.Legless;
        body.FreeRight = now.Bare;
        body.RightClosed = now.RightGrip;
        body.Missing = Gone;
        for (int side = 0; side < 2; side++)
        {
            FollowArm(side, first ? -1 : StageIn(before, side), first ? 0 : FingersIn(before, side));
            FollowFingers(side, first ? -1 : FingersIn(before, side));
        }
        if (!first && (now.Missing & OwnHeadBit) != 0 && (before.Missing & OwnHeadBit) == 0)
            CoopLevel.Current.Rip.HeadCameOff(body, right, () => this != null && pose.RightGrip);
        if (beast != (monster != null))
        {
            if (monster != null) Destroy(monster.gameObject);
            monster = beast ? CoopLevel.Current.Monster.MakeLook() : null;
            if (monster != null) monster.Wear(head, left, right, false);
        }
        if (monster != null) monster.Show(now.Kind, now.Sawing, now.Skin);
        outfit.Show(now.Hat, now.Watch, now.Hoodie, now.Pants, now.Shoes);
        body.HandClosed = now.FistClosed;
        body.GunInRight = now.GunHand == 2;
        body.TorchOn = now.LightOn;
        LightOn = now.LightOn && !now.Down && !beast;
        beam.enabled = LightOn && !tooMany;
        beam.color = PlayerProgress.Beam.At(now.Beam).Now;
        tint ??= new MaterialPropertyBlock();
        Outfit.Paint(parts, tint, now.Gloves, now.Jacket, now.Hoodie, now.Pants, now.Shoes);
        CoopLevel.Current.FollowThings(now);
        if (!IsBot) Pet.Keep(ref pet, now.Pet);
        if (pet != null) pet.Follow(now, beast, body, head, left, right);
        FallOrStand();
    }

    /// <summary>The same clothes as whoever they look like, as far as that player is still here.</summary>
    static void DressAsCopied(PlayerPose now)
    {
        ulong who = (ulong)(now.Copies - 1);
        if (who == MonsterMode.MyId) now.DressAs(CoopLevel.Current.MyClothes());
        else
        {
            RemotePlayer copied = Coop.Others.FirstOrDefault(p => p.Id == who);
            if (copied != null && copied.pose != null && copied.pose.Copies == 0) now.DressAs(copied.pose);
        }
    }

    /// <summary>When something has come off since the last time, everyone sees it come off.</summary>
    void FollowArm(int side, int before, int fingersBefore)
    {
        int now = Stage(side);
        bool arm = now == PlayerBody.ArmOff;
        if (before >= 0 && now != before && (arm || now == PlayerBody.HandOff))
        {
            int by = 1 - side;
            CoopLevel.Current.Rip.CameOff(body, side, arm, before != PlayerBody.Whole, HandAt(by), () => this != null && (by == 0 ? pose.LeftGrip : pose.RightGrip),
                PlayerProgress.Gloves.At(pose.Gloves).Now, PlayerProgress.Cloth(pose.Jacket, pose.Hoodie), fingersBefore);
        }
        else body.SetStage(side, now);
    }

    static int FingersIn(PlayerPose pose, int side) => (int)(pose.Fingers >> side * 15 & 0x7fff);

    void FollowFingers(int side, int before)
    {
        int now = FingersIn(pose, side), by = 1 - side;
        for (int k = 0; k < Fingers.Count && before >= 0; k++)
            if (PlayerBody.FingerIn(now, k) == PlayerBody.FingerOff && PlayerBody.FingerIn(before, k) != PlayerBody.FingerOff)
                CoopLevel.Current.Rip.FingerCameOff(body, side, k, now, HandAt(by), () => this != null && (by == 0 ? pose.LeftGrip : pose.RightGrip), PlayerProgress.Gloves.At(pose.Gloves).Now);
        body.SetFingers(side, now);
    }

    void OnDestroy()
    {
        if (Doll != null) Destroy(Doll.gameObject);
        if (monster != null) Destroy(monster.gameObject);
        if (pet != null) Destroy(pet.gameObject);
    }

    void Update()
    {
        if (pose == null) return;
        Move(1f - Mathf.Exp(-18f * Time.deltaTime));
        if (Time.time > nextCount) CountBeams();
        if (Time.time > nextName) Name();
        nameTag.transform.position = head.position + Vector3.up * Mathf.Max(0.38f, pet == null ? 0f : pet.AboveHead);
        nameTag.transform.rotation = Quaternion.LookRotation(nameTag.transform.position - Camera.main.transform.position);
    }

    /// <summary>The words over their head. A few times a second is enough.</summary>
    void Name()
    {
        nextName = Time.time + 0.1f;
        // Someone who looks like another player also has their name.
        bool copies = pose.Copies > 0;
        ulong called = copies ? (ulong)(pose.Copies - 1) : Id;
        RemotePlayer real = copies ? Coop.Others.FirstOrDefault(p => p.Id == called) : this;
        Coop.Role role = called == MonsterMode.MyId ? Coop.MyRole : real != null ? Coop.RoleOf(real) : Coop.Role.Player;
        string name = Coop.IsMuted(called) ? $"{Coop.NameOf(called)} (muted)" : Seems || voice != null && voice.Talking ? $"((( {Coop.NameOf(called)} )))" : Coop.NameOf(called);
        if (IsBot && !copies) nameTag.text = "";
        else if (IsBeast) nameTag.text = $"{name}\n<color=#ff2a1a>MONSTER</color>";
        else if (role == Coop.Role.Player) nameTag.text = name;
        else nameTag.text = $"{(role == Coop.Role.Owner ? Rainbow("OWNER") : Coop.RoleName(role))}\n{name}";
    }

    /// <summary>Only the closest flashlights are drawn. The others still work on the monsters.</summary>
    void CountBeams()
    {
        nextCount = Time.time + Random.Range(0.2f, 0.35f);
        Vector3 viewer = Camera.main.transform.position;
        float mine = Vector3.Distance(viewer, head.position);
        tooMany = Coop.Others.Count(p => p != this && p.LightOn && Vector3.Distance(viewer, p.Head.position) < mine) >= MostBeams;
        beam.enabled = LightOn && !tooMany;
    }

    /// <summary>Every letter its own colour, and the colours run along the word.</summary>
    static string Rainbow(string word)
    {
        var letters = new System.Text.StringBuilder("<size=90><b>");
        for (int i = 0; i < word.Length; i++)
        {
            Color color = Color.HSVToRGB(Mathf.Repeat(Time.time * 0.35f - i * 0.13f, 1f), 0.85f, 1f);
            letters.Append($"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{word[i]}</color>");
        }
        return letters.Append("</b></size>").ToString();
    }

    // ---------- What the monster does to them ----------

    /// <summary>The shoulder or the neck.</summary>
    public Vector3 Joint(int limb) => limb == HeadBit ? head.position + Vector3.down * 0.2f : body.Shoulder(limb - 1);

    public float DistanceTo(int limb, Vector3 point)
    {
        if (limb == HeadBit) return Vector3.Distance(point, head.position + Vector3.down * 0.03f);
        Vector3 shoulder = Joint(limb), along = (limb == LeftBit ? left : right).position - shoulder;
        float share = Mathf.Clamp01(Vector3.Dot(point - shoulder, along) / Mathf.Max(along.sqrMagnitude, 1e-4f));
        return Vector3.Distance(point, shoulder + along * share);
    }

    /// <summary>How far a point is from the limb itself, for the chainsaw.</summary>
    public float SawDistance(int limb, Vector3 point)
    {
        switch (limb)
        {
            case HeadBit: return Vector3.Distance(point, head.position);
            case LeftBit: return body.DistanceToArm(0, point);
            case RightBit: return body.DistanceToArm(1, point);
            case LeftHandBit: return Vector3.Distance(point, left.position);
            case RightHandBit: return Vector3.Distance(point, right.position);
            default: return body.DistanceToLeg(limb == LeftLegBit ? 0 : 1, point);
        }
    }

    public void Hold(int limb, Transform hand)
    {
        int part = limb == HeadBit ? 2 : limb - 1;
        if (Doll != null && hand != null) Doll.Take(hand, limb);
        else if (Doll != null && heldBy[part] != null) Doll.Leave(heldBy[part]);
        heldBy[part] = hand;
    }

    public void LoseNow(int limb)
    {
        justLost = Taken | limb;
        justLostUntil = Time.time + 1f;
        body.Missing = Gone;
    }

    /// <summary>For the sandbox: what is off this body.</summary>
    public void Keep(int missing)
    {
        pose.Missing = (byte)missing;
        body.Missing = Gone;
    }

    /// <summary>Limp, because they are dead or were caught. Null for someone who stands.</summary>
    public Ragdoll Doll { get; private set; }

    /// <summary>Everything hangs loose from here on. Half a body falls from what it hangs on.</summary>
    public Ragdoll GoLimp(Ragdoll.Shape shape = Ragdoll.Shape.Whole, GameObject root = null)
    {
        StandUp();
        body.enabled = false;
        Doll = Ragdoll.Make(this, shape, root);
        for (int i = 0; i < heldBy.Length; i++) if (heldBy[i] != null) Doll.Take(heldBy[i], i == 2 ? HeadBit : 1 << i);
        return Doll;
    }

    public void StandUp()
    {
        if (Doll == null) return;
        Doll.Release();
        Doll = null;
    }

    /// <summary>Caught, or without a head.</summary>
    bool IsLimp(PlayerPose now) => !IsBeastIn(now) && (now.Down || (Lost & HeadBit) != 0);

    void FallOrStand()
    {
        bool limp = IsLimp(pose);
        if (limp == (Doll != null)) return;
        if (limp)
        {
            GoLimp().Push(Vector3.ProjectOnPlane(Random.insideUnitSphere, Vector3.up).normalized * 0.8f - head.forward * 0.3f);
            return;
        }
        StandUp();
        Move(1f);
        body.enabled = true;
    }

    /// <summary>For the sandbox: the body stays in the shape it has now, and can be knocked over.</summary>
    public void Freeze()
    {
        body.enabled = false;
        enabled = false;
    }

    public Transform HandAt(int side) => side == 0 ? left : right;
    public bool Grips(int side) => pose != null && pose.Monster && (side == 0 ? pose.LeftGrip : pose.RightGrip);

    void Move(float share)
    {
        if (Doll != null) return;
        if (pose.Riding)
        {
            if (ride == null) return; // their track isn't here
            transform.position = ride.position;
            for (int i = 0; i < 3; i++)
            {
                seatAt[i] = Vector3.Lerp(seatAt[i], i == 0 ? pose.Left : i == 1 ? pose.Right : pose.Head, share);
                seatTurn[i] = Quaternion.Slerp(share == 1f ? Quaternion.identity : seatTurn[i], i == 0 ? pose.LeftTurn : i == 1 ? pose.RightTurn : pose.HeadTurn, share);
                (i == 2 ? head : HandAt(i)).SetPositionAndRotation(ride.TransformPoint(seatAt[i]), ride.rotation * seatTurn[i]);
            }
            return;
        }
        Vector3 floor = new Vector3(pose.Head.x, pose.Floor, pose.Head.z);
        transform.position = floor; // the body measures its height from here
        bool headless = (Missing & HeadBit) != 0; // they drop in a heap
        Ease(head, headless ? new Vector3(pose.Head.x, 0.42f, pose.Head.z) : pose.Head, pose.HeadTurn, headless ? share * 0.4f : share);
        for (int side = 0; side < 2; side++)
        {
            Transform hand = HandAt(side);
            Vector3 at = side == 0 ? pose.Left : pose.Right;
            Quaternion turn = side == 0 ? pose.LeftTurn : pose.RightTurn;
            if (heldBy[side] != null) hand.position = heldBy[side].position; // the arm stretches as it is pulled
            else Ease(hand, headless ? new Vector3(at.x, 0.12f, at.z) : at, turn, share);
        }
    }

    static void Ease(Transform part, Vector3 at, Quaternion turn, float share) =>
        part.SetPositionAndRotation(Vector3.Lerp(part.position, at, share), Quaternion.Slerp(part.rotation, turn, share));

    public bool Illuminates(Vector3 point) => LightOn && Flashlight.InBeam(beam, point);

    /// <summary>The hitbox: a column from the feet to the top of the head.</summary>
    public bool IsHit(Vector3 point, float radius)
    {
        if (pose == null) return false;
        Vector3 top = head.position + Vector3.up * 0.1f;
        if (point.y > top.y + radius || point.y < pose.Floor - radius) return false;
        Vector3 aside = point - top;
        aside.y = 0f;
        return aside.magnitude < bodyRadius + radius;
    }
}
