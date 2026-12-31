using UnityEngine;

/// <summary>What a player looks like as the monster: a big spider with two clawed arms, a robot with a claw and a chainsaw, the Stalker, the deer or Dr. Bob.</summary>
public class MonsterLook : MonoBehaviour
{
    [SerializeField] Transform spider, robot;
    [Tooltip("Upper arm, forearm and claw. Left side first, then right.")]
    [SerializeField] Transform[] arms;
    [Tooltip("The same for the robot, with the chainsaw last.")]
    [SerializeField] Transform[] robotArms;
    [SerializeField] SpiderLegs legs;
    [SerializeField] Transform stalker;
    [SerializeField] DeerLook deer;
    [SerializeField] BobLook bob;
    [Tooltip("The blind one from the city, and what the mimic really is.")]
    [SerializeField] ListenerLook listener, walker;
    [SerializeField] float behindHead = 0.75f, robotBehindHead = 0.24f;
    [SerializeField] float armPart = 0.62f;

    Transform eyes, left, right;
    AudioSource engine;
    MaterialPropertyBlock tint;
    Renderer[] parts;
    int kind;
    bool isMine, sawing;
    float yaw, speed, chasingFor;
    Vector3 lastAt;

    bool IsRobot => kind == MonsterMode.RobotKind;
    ChaserLook Walker => kind == MonsterMode.DeerKind ? deer : kind == MonsterMode.BobKind ? bob : kind == MonsterMode.ListenerKind ? listener : kind == MonsterMode.MimicKind ? walker : (ChaserLook)null;
    Transform Figure => IsRobot ? robot : kind == MonsterMode.StalkerKind ? stalker : Walker != null ? Walker.transform : spider;

    public void Wear(Transform head, Transform leftHand, Transform rightHand, bool mine)
    {
        isMine = mine;
        eyes = head;
        left = leftHand;
        right = rightHand;
        yaw = eyes.eulerAngles.y;
        gameObject.SetActive(true);
        parts = GetComponentsInChildren<Renderer>(true);
        tint = new MaterialPropertyBlock();
        Transform saw = robotArms[5];
        engine = saw.gameObject.AddComponent<AudioSource>();
        engine.clip = ProceduralSounds.Chainsaw();
        engine.loop = true;
        engine.spatialBlend = 1f;
        engine.minDistance = 1.5f;
        engine.maxDistance = 25f;
        // From inside, only the shadow of what stands where the player stands
        if (isMine)
            foreach (Transform figure in new[] { stalker, deer.transform, bob.transform, listener.transform, walker.transform })
                foreach (Renderer part in figure.GetComponentsInChildren<Renderer>(true)) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
        lastAt = eyes.position;
        SetKind(0);
        LateUpdate();
    }

    /// <summary>1 makes it rear up.</summary>
    public float Threat { set => legs.Threat = value; }

    public void Show(int which, bool saws, int skin)
    {
        which = Mathf.Clamp(which, 0, MonsterMode.Kinds.Length - 1);
        if (which != kind) SetKind(which);
        sawing = IsRobot && saws;
        Outfit.PaintMonster(parts, tint, skin);
        if (isBlob != NoSpiders.On) ShowArms(NoSpiders.On);
        if (isBlob && kind == 0) PlayerProgress.Tint(parts, tint, "Spider", new Color(2.6f, 0.9f, 3.6f)); // its claws
        if (isMine && skin == 0 && kind >= MonsterMode.StalkerKind)
        {
            // The hands of whoever plays them
            PlayerProgress.Tint(parts, tint, "Spider", kind == MonsterMode.StalkerKind ? new Color(3.6f, 3.8f, 4f) : kind == MonsterMode.DeerKind ? new Color(2.6f, 1.6f, 0.95f) : kind == MonsterMode.BobKind ? new Color(4.6f, 3.3f, 2.6f) : new Color(4.4f, 4.1f, 3.8f));
            PlayerProgress.Tint(parts, tint, "SpiderPale", new Color(0.3f, 0.28f, 0.27f));
            PlayerProgress.Tint(parts, tint, "Blob", new Color(0.24f, 0.21f, 0.19f)); // their arms in arachnophobia mode
        }
        if (!IsRobot) return;
        if (!engine.isPlaying) engine.Play();
        engine.volume = Mathf.MoveTowards(engine.volume, sawing ? 1f : 0.16f, 5f * Time.deltaTime);
        engine.pitch = Mathf.MoveTowards(engine.pitch, sawing ? 1.25f : 0.55f, 3f * Time.deltaTime);
    }

    bool isBlob;
    /// <summary>In arachnophobia mode the arms aren't a spider's legs.</summary>
    void ShowArms(bool blob)
    {
        isBlob = blob;
        foreach (int i in new[] { 0, 1, 3, 4 })
        {
            arms[i].GetChild(0).gameObject.SetActive(!blob);
            arms[i].GetChild(1).gameObject.SetActive(blob);
        }
    }

    void SetKind(int now)
    {
        kind = now;
        foreach (Transform figure in new[] { spider, robot, stalker, deer.transform, bob.transform, listener.transform, walker.transform }) figure.gameObject.SetActive(figure == Figure);
        // The others have no claws of their own to see, but whoever plays them needs hands.
        foreach (Transform part in arms) part.gameObject.SetActive(kind == 0 || isMine && !IsRobot);
        foreach (Transform part in robotArms) part.gameObject.SetActive(IsRobot);
        engine.volume = 0.16f;
        engine.pitch = 0.55f;
    }

    void LateUpdate()
    {
        if (eyes == null) return;
        Vector3 ahead = eyes.forward - eyes.up * Mathf.Clamp(eyes.forward.y, -1f, 1f);
        float wanted = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
        float turn = Mathf.DeltaAngle(yaw, wanted);
        if (Mathf.Abs(turn) > 30f) yaw = wanted - Mathf.Sign(turn) * 30f;
        yaw = Mathf.LerpAngle(yaw, wanted, Time.deltaTime * 3f);
        Quaternion facing = Quaternion.Euler(0f, yaw, 0f);
        Vector3 at = eyes.position - facing * Vector3.forward * (IsRobot ? robotBehindHead : kind == 0 ? behindHead : 0.08f);
        at.y = 0f; // every map is on one floor
        Figure.SetPositionAndRotation(at, facing);
        if (kind >= MonsterMode.StalkerKind) Move(facing);
        bool isRobot = IsRobot;

        Transform[] now = isRobot ? robotArms : arms;
        for (int side = 0; side < 2; side++)
        {
            Transform hand = side == 0 ? left : right;
            float out_ = side == 0 ? -1f : 1f;
            Vector3 shoulder = isRobot ? at + facing * new Vector3(0.35f * out_, 1.26f, 0f) : at + facing * new Vector3(0.28f * out_, 0f, 0.5f) + Vector3.up * 0.95f;
            Vector3 end = hand.position;
            if (side == 1 && sawing) end += Random.insideUnitSphere * 0.007f;
            Vector3 span = end - shoulder;
            float reach = Mathf.Clamp(span.magnitude, 0.1f, 3f), part = Mathf.Max(isRobot ? 0.4f : armPart, reach * 0.501f);
            Vector3 way = span.normalized;
            Vector3 bend = Vector3.ProjectOnPlane(facing * new Vector3(out_, isRobot ? -0.8f : 0.6f, 0f), way).normalized;
            Vector3 elbow = shoulder + way * (reach / 2f) + bend * Mathf.Sqrt(Mathf.Max(0f, part * part - reach * reach / 4f));
            Place(now[side * 3], shoulder, elbow, bend, part);
            Place(now[side * 3 + 1], elbow, end, bend, part);
            now[side * 3 + 2].SetPositionAndRotation(end, hand.rotation);
        }
    }

    void Move(Quaternion facing)
    {
        float dt = Mathf.Max(Time.deltaTime, 1e-4f), moved = Vector3.ProjectOnPlane(eyes.position - lastAt, Vector3.up).magnitude;
        lastAt = eyes.position;
        if (moved > 1f) moved = 0f; // teleported
        speed = Mathf.Lerp(speed, moved / dt, 1f - Mathf.Exp(-8f * dt));
        if (kind == MonsterMode.StalkerKind)
        {
            // Hangs a little above the floor and sways
            stalker.position += Vector3.up * (0.05f + 0.03f * Mathf.Sin(Time.time * 1.7f));
            stalker.rotation = facing * Quaternion.Euler(Mathf.Min(10f, speed * 4f) + 3f * Mathf.Sin(Time.time * 0.9f), 0f, 4f * Mathf.Sin(Time.time * 1.3f));
            return;
        }
        bool chasing = speed > 1.6f || chasingFor > 0f && speed > 0.9f;
        chasingFor = chasing ? chasingFor + dt : 0f;
        Walker.Pose(chasing ? Chaser.Mood.Chasing : Chaser.Mood.Wandering, chasingFor, speed, moved, eyes.position + eyes.forward * 5f);
        if (kind == MonsterMode.BobKind) bob.Reach(left.position, right.position);
        else if (Walker is ListenerLook tall) tall.Reach(left.position, right.position);
    }

    void Place(Transform part, Vector3 from, Vector3 to, Vector3 up, float length)
    {
        part.SetPositionAndRotation(from, Quaternion.LookRotation(to - from, up));
        part.localScale = new Vector3(1.15f, 1.15f, length / armPart);
    }
}
