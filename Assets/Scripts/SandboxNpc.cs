using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Someone in the sandbox. They stand still, only this player can see them, and they come apart.</summary>
public class SandboxNpc : MonoBehaviour
{
    public enum Part { Nothing, Head, Chest, Back, Torso, LeftArm, RightArm, LeftLeg, RightLeg }

    const int HitsTaken = 3, MostMarks = 16;
    static readonly Vector3 HeartAt = new Vector3(0f, 0.29f, 0.1f);
    static readonly Bounds TorsoShape = new Bounds(new Vector3(0f, 0.2f, 0f), new Vector3(0.44f, 0.66f, 0.27f));

    RemotePlayer player;
    Sandbox sandbox;
    Transform torso;
    readonly Dictionary<string, GameObject> kit = new Dictionary<string, GameObject>();
    readonly List<GameObject> marks = new List<GameObject>(), loose = new List<GameObject>();
    Ragdoll legsDoll; // after the cut
    bool fell;
    int missing, hits;
    float beat;

    public RemotePlayer Player => player;
    public bool IsDead { get; private set; }
    public bool IsSplit { get; private set; }
    public bool ChestOpen => kit["ChestInside"].activeSelf;
    public bool BackOpen => kit["BackInside"].activeSelf;
    public bool HasHeart { get; private set; } = true;
    public int Hits => hits;
    public Transform Torso => torso;
    public GameObject Heart => kit["Heart"];
    public Vector3 HeartPlace => torso.TransformPoint(HeartAt);

    public static SandboxNpc Stand(RemotePlayer body, Sandbox sandbox, Transform torsoKit, Vector3 feet, Quaternion facing)
    {
        var npc = body.gameObject.AddComponent<SandboxNpc>();
        npc.player = body;
        npc.sandbox = sandbox;
        byte Any(PlayerProgress.Slot slot) => (byte)Random.Range(0, slot.Looks.Length);
        Vector3 Hand(float side) => feet + facing * new Vector3(0.29f * side, 0.86f, 0.05f);
        var pose = new PlayerPose
        {
            Floor = feet.y, Head = feet + Vector3.up * 1.66f, HeadTurn = facing,
            Left = Hand(-1f), LeftTurn = facing * Quaternion.Euler(70f, 0f, 0f), Right = Hand(1f), RightTurn = facing * Quaternion.Euler(70f, 0f, 0f),
            Bare = true, Jacket = (byte)Random.Range(0, PlayerProgress.Jacket.Looks.Length - 1), Gloves = (byte)Random.Range(0, 3), Pants = Any(PlayerProgress.Pants), Shoes = Any(PlayerProgress.Shoes),
            Hat = Random.value < 0.4f ? Any(PlayerProgress.Hat) : (byte)0,
        };
        body.Follow(pose);

        // A body that opens, in place of the plain one
        npc.torso = body.Body.Torso;
        foreach (Renderer plain in npc.torso.GetComponentsInChildren<Renderer>()) plain.enabled = false;
        Transform parts = Instantiate(torsoKit, npc.torso);
        parts.localPosition = Vector3.zero;
        parts.localRotation = Quaternion.identity;
        parts.gameObject.SetActive(true);
        foreach (Transform part in parts) npc.kit[part.name] = part.gameObject;
        npc.Heart.transform.localPosition = HeartAt;
        PlayerProgress.Tint(parts.GetComponentsInChildren<Renderer>(true), new MaterialPropertyBlock(), "Canvas", PlayerProgress.Cloth(pose.Jacket, 0));
        return npc;
    }

    void Update()
    {
        if (!ChestOpen || !HasHeart) return;
        beat += Time.deltaTime * (IsDead ? 0f : 1.3f);
        float pump = Mathf.Max(0f, Mathf.Sin(beat * 2f * Mathf.PI)) + 0.6f * Mathf.Max(0f, Mathf.Sin(beat * 2f * Mathf.PI - 1.2f));
        Heart.transform.localScale = Vector3.one * (1f + 0.09f * pump);
    }

    void OnDestroy()
    {
        if (legsDoll != null) Destroy(legsDoll.gameObject);
        foreach (GameObject one in loose) if (one != null) Destroy(one);
    }

    // ---------- Where something touches them ----------

    /// <summary>What a point is in, or closest to. Nothing if it is further than `reach` from all of it.</summary>
    public Part At(Vector3 point, float reach)
    {
        var found = Part.Nothing;
        float best = reach;
        void Try(Part part, float distance)
        {
            if (distance >= best) return;
            best = distance;
            found = part;
        }
        PlayerBody body = player.Body;
        int off = player.Missing;
        // Half of someone has no chest to hit: the cut is in the way.
        Vector3 at = torso.InverseTransformPoint(point);
        Vector3 inside = TorsoShape.ClosestPoint(at);
        float gap = Vector3.Distance(at, inside);
        if (gap < 1e-4f) gap = -0.05f;
        Try(at.y < 0.1f || IsSplit ? Part.Torso : at.z > 0f ? Part.Chest : Part.Back, gap);
        if ((off & RemotePlayer.HeadBit) == 0) Try(Part.Head, Vector3.Distance(point, player.Head.position - player.Head.up * 0.02f) - 0.12f);
        for (int side = 0; side < 2; side++)
        {
            if ((off & RemotePlayer.LeftBit << side) == 0) Try(Part.LeftArm + side, body.DistanceToArm(side, point) - 0.05f);
            if ((off & RemotePlayer.LeftLegBit << side) == 0) Try(Part.LeftLeg + side, body.DistanceToLeg(side, point) - 0.08f);
        }
        return found;
    }

    public bool TouchesTorso(Vector3 point, float reach)
    {
        Vector3 at = torso.InverseTransformPoint(point);
        return Vector3.Distance(at, TorsoShape.ClosestPoint(at)) < reach;
    }

    // ---------- What happens to them ----------

    /// <summary>A punch: the chest and the back open up, and anywhere else a red wound shows the bone.</summary>
    public void Punch(Vector3 point, Vector3 way)
    {
        Part part = At(point, 0.12f);
        if (part == Part.Nothing) return;
        bool opened = part == Part.Chest ? OpenChest(way) : part == Part.Back && OpenBack(way);
        if (!opened) Mark(part, point, way, true);
        Hurt(1, point, way, 1.6f);
    }

    /// <summary>One bullet, or one pellet.</summary>
    public void Shot(Vector3 point, Vector3 way, int harm)
    {
        Part part = At(point, 0.03f);
        if (part == Part.Nothing) return;
        if (part == Part.Head && harm > 0)
        {
            Gore.Burst(player.Head.position, -way + Vector3.up * 0.6f);
            sandbox.Splat(point);
            Lose(RemotePlayer.HeadBit);
            return;
        }
        Mark(part, point, way, false);
        Hurt(harm, point, way, 1.2f);
    }

    public void Hurt(int harm, Vector3 point, Vector3 way, float push)
    {
        hits += harm;
        if (hits > HitsTaken && !IsDead) Die(way * push);
        else
        {
            Ragdoll doll = player.Doll;
            if (legsDoll != null && (doll == null || legsDoll.Distance(point) < doll.Distance(point))) doll = legsDoll;
            if (doll != null) doll.Hit(point, way * push);
        }
    }

    public bool OpenChest(Vector3 way) => Open("Chest", way, Vector3.forward);
    public bool OpenBack(Vector3 way) => Open("Back", way, Vector3.back);

    bool Open(string side, Vector3 way, Vector3 outwards)
    {
        if (kit[side + "Inside"].activeSelf) return false;
        kit[side + "Inside"].SetActive(true);
        kit[side + "Patch"].SetActive(false);
        if (side == "Chest" && HasHeart) Heart.SetActive(true);
        Vector3 at = torso.TransformPoint(new Vector3(0f, 0.3f, 0f) + outwards * 0.12f);
        Gore.Splash(at, torso.TransformDirection(outwards) + Vector3.up * 0.3f);
        sandbox.Splat(at);
        // The marks that were on it
        foreach (GameObject mark in marks)
            if (mark != null && mark.transform.parent == torso && mark.transform.localPosition.z * outwards.z > 0f && Mathf.Abs(mark.transform.localPosition.x) < 0.11f && mark.transform.localPosition.y > 0.15f) Destroy(mark);
        return true;
    }

    /// <summary>A bullet leaves something red. A punch tears the skin, so that the bone can be seen.</summary>
    void Mark(Part part, Vector3 point, Vector3 way, bool punched)
    {
        Transform on = part == Part.Head ? player.Body.HeadPart : part == Part.LeftArm || part == Part.RightArm ? player.Body.ArmPart(part - Part.LeftArm, point) : part == Part.LeftLeg || part == Part.RightLeg ? player.Body.LegPart(part - Part.LeftLeg, point) : torso;
        // Onto the skin: from the middle of the part outwards, to where it was hit
        Vector3 middle, axis;
        float thick;
        if (on == torso)
        {
            Vector3 local = torso.InverseTransformPoint(point);
            local.y = Mathf.Clamp(local.y, -0.08f, 0.48f);
            middle = torso.TransformPoint(new Vector3(0f, local.y, 0f));
            axis = torso.up;
            Vector3 aside = new Vector3(local.x, 0f, local.z).normalized;
            thick = 1f / Mathf.Sqrt(aside.x * aside.x / (0.175f * 0.175f) + aside.z * aside.z / (0.125f * 0.125f));
        }
        else if (part == Part.Head)
        {
            middle = player.Head.position - player.Head.forward * 0.06f;
            axis = Vector3.zero;
            thick = 0.1f;
        }
        else
        {
            axis = on.forward;
            middle = on.position + axis * Mathf.Max(0.03f, Vector3.Dot(point - on.position, axis));
            thick = part == Part.LeftArm || part == Part.RightArm ? 0.045f : 0.07f;
        }
        Vector3 out_ = point - middle;
        if (axis != Vector3.zero) out_ = Vector3.ProjectOnPlane(out_, axis);
        if (out_.magnitude < 0.005f) out_ = -way;
        out_.Normalize();
        Vector3 at = middle + out_ * thick;
        if (punched)
        {
            // The same place again makes the wound bigger
            GameObject same = marks.FirstOrDefault(m => m != null && m.transform.parent == on && m.name == "Wound" && Vector3.Distance(m.transform.position, at) < 0.07f);
            if (same != null)
            {
                if (same.transform.localScale.x < 1.6f) same.transform.localScale *= 1.2f;
                Gore.Splash(at, out_, 30);
                sandbox.Splat(at);
                return;
            }
        }
        // The bone lies along the limb. In the belly it is a rib, across.
        Vector3 along = part == Part.Head ? on.up : on == torso ? torso.right + torso.up * 0.25f : axis;
        GameObject mark = punched
            ? Instantiate(sandbox.BoneWound, at, Quaternion.LookRotation(out_, along) * Quaternion.Euler(0f, 0f, Random.Range(-12f, 12f)), on)
            : Instantiate(sandbox.RedMark, at, Quaternion.LookRotation(out_) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f)), on);
        mark.name = punched ? "Wound" : "Mark";
        if (punched)
        {
            mark.transform.localScale *= on == torso ? 1.25f : part == Part.LeftLeg || part == Part.RightLeg ? 1.2f : 1f;
            PlayerProgress.Tint(mark.GetComponentsInChildren<Renderer>(true), new MaterialPropertyBlock(), "Canvas", PlayerProgress.Cloth(player.Pose.Jacket, 0));
            sandbox.Splat(at);
        }
        mark.SetActive(true);
        marks.Add(mark);
        if (marks.Count > MostMarks)
        {
            if (marks[0] != null) Destroy(marks[0]);
            marks.RemoveAt(0);
        }
        Gore.Splash(at, out_, punched ? 40 : 14);
    }

    /// <summary>A limb that came off. Without a head they are dead.</summary>
    public void Lose(int limb)
    {
        missing |= limb;
        player.Keep(missing);
        if (limb == RemotePlayer.HeadBit) Die(-transform.forward * 0.4f);
    }

    /// <summary>The heart is out.</summary>
    public GameObject TakeHeart()
    {
        HasHeart = false;
        GameObject heart = Heart;
        heart.transform.SetParent(null, true);
        loose.Add(heart);
        Gore.Splash(HeartPlace, torso.forward);
        Die(-torso.forward * 0.3f, 1.1f);
        return heart;
    }

    /// <summary>They go limp and fall, the way they were pushed.</summary>
    public void Die(Vector3 push, float after = 0f)
    {
        if (IsDead) return;
        IsDead = true;
        if (after > 0f) StartCoroutine(Later(after, () => FallOver(push)));
        else FallOver(push);
    }

    System.Collections.IEnumerator Later(float seconds, System.Action what)
    {
        yield return new WaitForSeconds(seconds);
        what();
    }

    void FallOver(Vector3 push)
    {
        if (IsSplit || fell) return;
        fell = true;
        player.Freeze();
        player.GoLimp().Push(push);
        sandbox.Cry(player.Head.position);
    }

    /// <summary>In half at the waist. The top half is moved about by whoever pulled.</summary>
    public GameObject Split()
    {
        IsSplit = IsDead = true;
        player.Freeze();
        StopAllCoroutines();
        player.StandUp(); // the parts are sorted out again below
        kit["InsidesTop"].SetActive(true);
        kit["InsidesBottom"].SetActive(true);

        var legs = new GameObject("Bottom Half");
        legs.transform.SetPositionAndRotation(torso.position, torso.rotation);
        loose.Add(legs);
        foreach (Transform cap in torso.Cast<Transform>().Where(t => t.GetComponentInChildren<ParticleSystem>() != null && t.localPosition.y < 0f).ToArray()) cap.SetParent(legs.transform, true);
        kit["TorsoBottom"].transform.SetParent(legs.transform, true);
        kit["InsidesBottom"].transform.SetParent(legs.transform, true);
        foreach (GameObject mark in marks) if (mark != null && mark.transform.parent == torso && mark.transform.localPosition.y < 0.1f) mark.transform.SetParent(legs.transform, true);
        foreach (Transform part in player.Body.LegParts) part.SetParent(legs.transform, true);
        // They stand for a moment, and then the knees give way
        StartCoroutine(Later(fell ? 0f : 0.6f, () =>
        {
            legsDoll = Ragdoll.Make(player, Ragdoll.Shape.Bottom, legs);
            legsDoll.Push(legs.transform.forward * (Random.value < 0.5f ? 1.2f : -1.2f));
        }));

        var top = new GameObject("Top Half");
        top.transform.SetPositionAndRotation(torso.position, torso.rotation);
        loose.Add(top);
        foreach (Transform part in transform.Cast<Transform>().ToArray()) part.SetParent(top.transform, true);
        player.GoLimp(Ragdoll.Shape.Top, top);
        Gore.Strings(kit["InsidesTop"].transform, legs.transform);
        Vector3 waist = torso.TransformPoint(new Vector3(0f, 0.1f, 0f));
        Gore.Splash(waist, Vector3.up, 120);
        Gore.Splash(waist, Vector3.down, 80);
        sandbox.Splat(waist);
        sandbox.Cry(player.Head.position);
        return top;
    }

    public static readonly Bounds TopShape = new Bounds(new Vector3(0f, 0.36f, 0f), new Vector3(0.42f, 0.62f, 0.24f));
}
