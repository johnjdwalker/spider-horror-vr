using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>
/// A little monkey that comes along with its owner. It has moods and does things of its own accord. Squeeze the grip on it to pick it up:
/// it dangles from the hand, or sits on it with the palm up. From further away it jumps to the hand that points at it. Let it go at your shoulder and it sits there, or on top of your head
/// and it stands there. Stroke its head and it is happy. When it sees a monster it clings to the owner's arm.
/// While the owner is the monster it is a little spider, and goes for whoever is near.
/// The owner's game moves it. Everyone else is told where it is and what it does.
/// </summary>
public class Pet : MonoBehaviour
{
    enum Place : byte { Floor, LeftHang, RightHang, LeftPalm, RightPalm, Arm, Spider, Shoulder, RightShoulder, Head } // RightShoulder is only ever sent
    public enum Act : byte { Nothing, Wave, Scratch, Jump, Flip, Dance, Sleep, Peekaboo, Love, Sad, Scared, Look, Laugh, Pout, Surprised, Shy, Wink, Think, Clap, Sneeze, Dizzy, Proud }

    [SerializeField] Transform monkey, body, head;
    [Tooltip("Upper arm and forearm, left then right.")]
    [SerializeField] Transform[] arms;
    [Tooltip("The hands, left then right.")]
    [SerializeField] Transform[] paws;
    [SerializeField] Transform[] lids, brows, tail;
    [SerializeField] Transform smile, mouth;
    [SerializeField] SpiderLegs spider;

    const float Bottom = 0.037f, UpperArm = 0.08f, Forearm = 0.076f, Wrist = 0.0085f, HangRoll = 32f, HopSeconds = 0.32f;
    const float GrabReach = 0.36f, CloseReach = 0.2f, OnMeReach = 0.3f, CallReach = 3.5f, StrokeReach = 0.17f, SeesMonster = 9f, CalmsDown = 4f;
    const float BiteReach = 0.55f, SpiderSees = 8f, BiteEvery = 5f;
    const int XpPerBite = 3;

    /// <summary>What the arms, the legs and the face do. All angles, but for the last ones.</summary>
    struct Figure
    {
        public float Lean, Lift, HeadPitch, HeadYaw, HeadRoll, Spin;
        public Vector3 Left, Right; // forwards from hanging down, outwards, elbow
        public float LeftDown, RightDown, Sits; // 1 for a hand that is flat on the ground, and 1 when it sits on its round bottom instead
        public float Lids, Wink, BrowUp, BrowTilt, Mouth, Smile, Curl;
    }

    int look;
    ushort does;
    Place place;
    Act act;
    float shaken, tickles, actUntil, actSince, nextAct, scaredUntil, nextLook, stillSince, strokes, biteAt, nextPath, nextSound;
    Vector3 at, before, swing, swingSpeed, corner, lastEyes;
    readonly Vector3[] lastHands = new Vector3[2];
    float yaw, speed, gait, floor, steep;
    static readonly Vector3 HandHold = new Vector3(0.165f, 0.205f, 0f); // where its right hand is when it hangs, from its hips
    // The top of a head, or of the hat on it, in the order of the Hat looks
    static readonly Vector3[] HeadTops = { new Vector3(0f, 0.156f, -0.06f), new Vector3(0f, 0.452f, -0.072f), new Vector3(0f, 0.238f, -0.03f), new Vector3(0f, 0.378f, -0.07f), new Vector3(0.05f, 0.44f, -0.11f), new Vector3(0f, 0.16f, -0.06f) };
    int shoulder; // the side it sits on
    Place home; // the shoulder or the head, where it goes back to after a fright
    Place offered; // where it would go if the hand let go now
    int hat, hints;
    float hopSince = -9f;
    Vector3 hopFrom;
    Quaternion hopTurn;
    bool mine;
    Transform eyes;
    readonly Transform[] hands = new Transform[2];
    InputAction[] grips;
    PlayerBody owner;
    Figure now;
    NavMeshPath path;
    Renderer[] parts;
    MaterialPropertyBlock tint;
    AudioSource voice;
    AudioClip chatter, scream;
    float blink = 2f;

    /// <summary>Adds, changes or takes away someone's pet, so that it is the one they picked.</summary>
    public static void Keep(ref Pet pet, int look)
    {
        if (look == 0)
        {
            if (pet != null) Destroy(pet.gameObject);
            pet = null;
            return;
        }
        if (pet == null)
        {
            pet = Instantiate(CoopLevel.Current.PetModel);
            pet.gameObject.SetActive(true);
        }
        pet.look = look;
    }

    void Awake()
    {
        path = new NavMeshPath();
        tint = new MaterialPropertyBlock();
        parts = monkey.GetComponentsInChildren<Renderer>(true);
        voice = gameObject.AddComponent<AudioSource>();
        voice.spatialBlend = 1f;
        voice.minDistance = 0.6f;
        voice.maxDistance = 12f;
        voice.volume = 0.5f;
        chatter = ProceduralSounds.Chatter();
        scream = ProceduralSounds.MonkeyScream();
        nextAct = Time.time + 3f;
    }

    void OnDestroy()
    {
        if (grips != null) foreach (InputAction grip in grips) grip.Dispose();
    }

    public string State => $"{place} {act} at {transform.position:F2}";
    public bool IsSpider => place == Place.Spider;

    // ---------- Its owner's game decides what it does ----------

    public void Mine(Transform myEyes, Transform left, Transform right, float myFloor)
    {
        CoopLevel level = CoopLevel.Current;
        if (!mine)
        {
            mine = true;
            eyes = myEyes;
            hands[0] = left;
            hands[1] = right;
            owner = level.Body;
            grips = new[] { MakeGrip("LeftHand", "n"), MakeGrip("RightHand", "m") };
            floor = myFloor;
            at = Beside(-0.6f);
            stillSince = Time.time;
        }
        floor = myFloor;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        if (level.Monster.IAmMonster && !level.Monster.Disguised) BeSpider();
        else
        {
            if (place == Place.Spider) Put(Place.Floor);
            BeMonkey(dt);
        }
        lastEyes = eyes.position;
        for (int i = 0; i < 2; i++) lastHands[i] = hands[i].position;
        hat = PlayerProgress.Hat.Chosen;
        does = (ushort)((int)(place == Place.Shoulder && shoulder == 1 ? Place.RightShoulder : place) | (int)act << 4);
    }

    static InputAction MakeGrip(string hand, string key)
    {
        var grip = new InputAction("Pick up pet " + hand, InputActionType.Button, $"<XRController>{{{hand}}}/{{GripButton}}");
        grip.AddBinding("<Keyboard>/" + key);
        grip.Enable();
        return grip;
    }

    void BeMonkey(float dt)
    {
        CoopLevel level = CoopLevel.Current;
        if (Time.time > nextLook)
        {
            nextLook = Time.time + 0.2f;
            if (!level.Game.IsDown && SeesAMonster())
            {
                if (Time.time > scaredUntil) voice.PlayOneShot(scream);
                scaredUntil = Time.time + CalmsDown;
            }
        }
        bool scared = Time.time < scaredUntil;
        bool Held(Place where) => where >= Place.LeftHang && where <= Place.RightPalm;

        // Picking it up, and letting go. Whoever is scared stays on the arm.
        for (int i = 0; i < 2 && !scared; i++)
        {
            bool busy = level.Monster.MyMissing != 0 || level.Rip.Active && level.Rip.Holding;
            if (grips[i].WasPressedThisFrame() && !busy && !Held(place) && Wants(i))
            {
                Put(i == 0 ? Place.LeftHang : Place.RightHang);
                InputDevices.GetDeviceAtXRNode(i == 0 ? XRNode.LeftHand : XRNode.RightHand).SendHapticImpulse(0, 0.4f, 0.06f);
                Do(Act.Surprised, 0.9f);
                voice.PlayOneShot(chatter);
                shaken = 0f;
            }
        }
        // There is nowhere else to sit in a kart.
        bool rides = level.Race.Riding;
        if (rides && !Held(place) && place != Place.Head) Put(Place.Shoulder);
        else if (scared) Put(Place.Arm);
        else if (place == Place.Arm)
        {
            Put(home);
            Do(Act.Look, 1.5f);
        }
        else if (!Held(place) && home != Place.Floor)
        {
            // Nobody sits on someone who lies on the floor, or on a head that is off.
            bool gone = level.Game.IsDown || level.Rip.HeadOff;
            if (gone && place == home) Put(Place.Floor);
            else if (!gone && place == Place.Floor && Flat(eyes.position - at).magnitude < 1.2f) Put(home);
        }
        if (Held(place))
        {
            int hand = place == Place.LeftHang || place == Place.LeftPalm ? 0 : 1;
            if (!grips[hand].IsPressed())
            {
                home = SpotFor(hands[hand].position, out int side);
                offered = Place.Floor;
                if (home != Place.Floor)
                {
                    shoulder = side;
                    Put(home);
                    Do(Act.Love, 1.2f);
                    voice.PlayOneShot(chatter);
                    InputDevices.GetDeviceAtXRNode(hand == 0 ? XRNode.LeftHand : XRNode.RightHand).SendHapticImpulse(0, 0.4f, 0.06f);
                }
                else Put(Place.Floor);
            }
            else
            {
                float palm = Vector3.Dot(hand == 0 ? hands[0].right : -hands[1].right, Vector3.up); // 1 with the palm up
                bool sits = place == Place.LeftPalm || place == Place.RightPalm;
                if (palm > (sits ? 0.35f : 0.6f)) Put(hand == 0 ? Place.LeftPalm : Place.RightPalm);
                else Put(hand == 0 ? Place.LeftHang : Place.RightHang);

                // A tick in the hand says that it can be let go here.
                Place spot = SpotFor(hands[hand].position, out _);
                if (spot != offered && spot != Place.Floor)
                {
                    InputDevices.GetDeviceAtXRNode(hand == 0 ? XRNode.LeftHand : XRNode.RightHand).SendHapticImpulse(0, 0.25f, 0.04f);
                    if (hints++ < 5) level.Game.Tell(spot == Place.Head ? "LET GO, AND IT STANDS\nON YOUR HEAD" : "LET GO, AND IT SITS\nON YOUR SHOULDER");
                }
                offered = spot;
            }
        }

        // A hand that strokes its head
        bool stroked = false;
        for (int i = 0; i < 2; i++)
        {
            if (place == (i == 0 ? Place.LeftHang : Place.RightHang) || place == (i == 0 ? Place.LeftPalm : Place.RightPalm)) continue;
            float moved = Vector3.Distance(hands[i].position - lastHands[i], eyes.position - lastEyes) / dt;
            stroked |= Vector3.Distance(hands[i].position, head.position + head.up * 0.1f) < StrokeReach && moved > 0.06f && moved < 3f;
        }
        strokes = Mathf.Clamp(strokes + (stroked ? dt : -0.6f * dt), 0f, 1.2f);
        // Tickled on its tummy, it laughs. Swung around for a while, it gets dizzy.
        bool tickled = false;
        for (int i = 0; i < 2; i++)
        {
            if (place == (i == 0 ? Place.LeftHang : Place.RightHang) || place == (i == 0 ? Place.LeftPalm : Place.RightPalm)) continue;
            float moved = Vector3.Distance(hands[i].position - lastHands[i], eyes.position - lastEyes) / dt;
            tickled |= !stroked && Vector3.Distance(hands[i].position, body.position + body.up * 0.04f) < 0.13f && moved > 0.06f && moved < 3f;
        }
        tickles = Mathf.Clamp(tickles + (tickled ? dt : -0.6f * dt), 0f, 1f);
        if (tickles > 0.25f && !scared)
        {
            if (act != Act.Laugh) voice.PlayOneShot(chatter);
            Do(Act.Laugh, 1.2f);
        }
        shaken = Held(place) ? Mathf.Clamp(shaken + (swingSpeed.magnitude > 1.6f && (place == Place.LeftHang || place == Place.RightHang) ? dt : -0.5f * dt), 0f, 3f) : 0f;
        if (shaken > 1.6f && !scared) Do(Act.Dizzy, 2.8f);
        if (strokes > 0.25f && !scared)
        {
            if (act != Act.Love) voice.PlayOneShot(chatter);
            Do(Act.Love, 1.3f);
        }

        if (place == Place.Floor) Walk(dt);
        else speed = 0f;
        Feel(scared);
    }

    /// <summary>Squeezing the grip picks it up from close by, and from further away when that hand points at it. Then it comes jumping.</summary>
    bool Wants(int hand)
    {
        CoopLevel level = CoopLevel.Current;
        Vector3 from = hands[hand].position, foot = transform.position, top = head.position + head.up * 0.12f, along = top - foot;
        Vector3 nearest = foot + along * Mathf.Clamp01(Vector3.Dot(from - foot, along) / Mathf.Max(along.sqrMagnitude, 1e-4f));
        float gap = Vector3.Distance(from, nearest);
        // Whoever pulls themselves apart has other things to take hold of near their head and shoulders.
        if (gap < (level.Rip.Active || level.Sandbox.Running ? CloseReach : place != Place.Floor ? OnMeReach : GrabReach)) return true;
        if (place != Place.Floor || gap > CallReach || level.Rip.Active || level.Roulette.Running || level.Sandbox.Running || level.Race.Riding) return false;
        Vector3 way = Middle - from;
        if (Vector3.Angle(hands[hand].forward, way) > 24f || !level.IsClear(eyes.position, Middle)) return false;
        // Something else that can be taken comes first.
        foreach (RaycastHit hit in Physics.SphereCastAll(from, 0.05f, hands[hand].forward, 2.6f, ~0, QueryTriggerInteraction.Collide))
            if (hit.collider.GetComponentInParent<UnityEngine.XR.Interaction.Toolkit.Interactables.XRBaseInteractable>() != null) return false;
        return true;
    }

    /// <summary>Where it goes when the hand lets go there: on the head, on a shoulder, or on the floor.</summary>
    Place SpotFor(Vector3 hand, out int side)
    {
        Vector3 ahead = Flat(owner.Torso.forward).normalized, off = hand - eyes.position;
        float right = Vector3.Dot(off, Vector3.Cross(Vector3.up, ahead)), front = Vector3.Dot(off, ahead);
        side = right < 0f ? 0 : 1;
        if (off.y > 0.07f && Flat(off).magnitude < 0.32f) return Place.Head;
        bool beside = off.y > -0.42f && off.y < 0.2f && Mathf.Abs(right) > 0.07f && Mathf.Abs(right) < 0.48f && front > -0.32f && front < 0.2f;
        return beside ? Place.Shoulder : Place.Floor;
    }

    void Feel(bool scared)
    {
        CoopLevel level = CoopLevel.Current;
        if (scared) Do(Act.Scared, 0.3f);
        else if (act == Act.Scared) Do(Act.Nothing, 0f);
        bool ownerHurt = level.Game.IsDown || level.Monster.MyMissing != 0 || level.Rip.Limbs != 0 || level.Rip.Fingers != 0;
        if (ownerHurt && act != Act.Love && !scared) Do(Act.Sad, 1f);
        if ((eyes.position - lastEyes).magnitude > 0.25f * Time.deltaTime + 0.002f) stillSince = Time.time;
        if (Time.time < actUntil) return;
        if (act != Act.Nothing)
        {
            Do(Act.Nothing, 0f);
            nextAct = Time.time + Random.Range(2.5f, 7f);
        }
        if (speed > 0.15f || Time.time < nextAct) return;
        if (Stands)
        {
            if (place == Place.Floor && Time.time - stillSince > 45f && Random.value < 0.6f) Do(Act.Sleep, 9f);
            else
            {
                var tricks = new[] { Act.Wave, Act.Scratch, Act.Jump, Act.Flip, Act.Dance, Act.Peekaboo, Act.Look, Act.Laugh, Act.Pout, Act.Surprised, Act.Shy, Act.Wink, Act.Think, Act.Clap, Act.Sneeze, Act.Proud };
                Do(tricks[Random.Range(0, tricks.Length)], 2.6f);
            }
        }
        else
        {
            bool hangs = place == Place.LeftHang || place == Place.RightHang;
            var tricks = hangs ? new[] { Act.Look, Act.Laugh, Act.Wink, Act.Sneeze } : new[] { Act.Look, Act.Wave, Act.Scratch, Act.Laugh, Act.Shy, Act.Wink, Act.Think, Act.Clap, Act.Sneeze };
            Do(tricks[Random.Range(0, tricks.Length)], 2.4f);
        }
        if (act != Act.Sleep && Random.value < 0.6f) voice.PlayOneShot(chatter, 0.7f);
    }

    void Do(Act what, float seconds)
    {
        actUntil = Time.time + seconds;
        if (act == what) return;
        act = what;
        actSince = Time.time;
    }

    void Put(Place where)
    {
        if (place == where) return;
        bool fromAbove = place != Place.Floor && where == Place.Floor;
        if (where != Place.Floor && where != Place.Spider && place != Place.Spider)
        {
            hopSince = Time.time;
            hopFrom = transform.position;
            hopTurn = transform.rotation;
        }
        place = where;
        swing = Vector3.down * 0.3f;
        swingSpeed = Vector3.zero;
        if (!fromAbove) return;
        at = transform.position; // it lets itself down from there
        nextPath = 0f;
    }

    Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);
    Vector3 Beside(float ahead)
    {
        Vector3 way = Flat(eyes.forward).sqrMagnitude > 0.01f ? Flat(eyes.forward).normalized : Vector3.forward;
        Vector3 spot = Flat(eyes.position) + way * ahead + Vector3.Cross(Vector3.up, way) * -0.55f;
        return new Vector3(spot.x, floor, spot.z);
    }

    /// <summary>Beside its owner, and in front of them when they stand still, so that they can see what it does.</summary>
    void Walk(float dt)
    {
        bool still = Time.time - stillSince > 1.2f;
        Vector3 goal = Beside(still ? 0.75f : 0.1f), gap = Flat(goal - at), toOwner = Flat(eyes.position - at);
        if (toOwner.magnitude > 7f || at.y > floor + 3f || at.y < floor - 1f)
        {
            at = Beside(-0.6f); // it was left behind, or its owner is somewhere else now
            speed = 0f;
            nextPath = 0f;
            return;
        }
        // Looking around should not make it run in circles.
        bool go = speed > 0.05f ? gap.magnitude > 0.18f : gap.magnitude > (still ? 0.95f : 0.6f) || toOwner.magnitude < 0.32f;
        if (go) Step(goal, Mathf.Clamp(gap.magnitude * 2.2f, 0.9f, 4.6f), dt);
        else
        {
            speed = Mathf.MoveTowards(speed, 0f, 9f * dt);
            yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(toOwner.x, toOwner.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-6f * dt));
        }
        at.y = Mathf.MoveTowards(at.y, floor, 2.6f * dt);
        if (go && act != Act.Nothing && act != Act.Love && act != Act.Sad) Do(Act.Nothing, 0f);
    }

    /// <summary>Around furniture and through doors where the level has ways to walk, and straight on where it has none.</summary>
    void Step(Vector3 goal, float fast, float dt)
    {
        if (Time.time > nextPath)
        {
            nextPath = Time.time + 0.3f;
            corner = goal;
            if (NavMesh.SamplePosition(at, out NavMeshHit from, 0.8f, NavMesh.AllAreas) && NavMesh.SamplePosition(goal, out NavMeshHit to, 0.8f, NavMesh.AllAreas)
                && NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) && path.corners.Length > 2) corner = path.corners[1];
        }
        Vector3 way = Flat(corner - at);
        if (way.magnitude < 0.12f)
        {
            corner = goal;
            nextPath = 0f;
            way = Flat(goal - at);
        }
        speed = Mathf.MoveTowards(speed, fast, 12f * dt);
        at += Vector3.ClampMagnitude(way.normalized * speed * dt, way.magnitude);
        if (way.sqrMagnitude > 1e-4f) yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-11f * dt));
    }

    /// <summary>On the floor or a head.</summary>
    bool Stands => place == Place.Floor || place == Place.Head;
    bool Hangs => place == Place.LeftHang || place == Place.RightHang;
    /// <summary>How far above their eyes a name has to be, to stay clear of a monkey on that head.</summary>
    public float AboveHead => place == Place.Head ? HeadTop.y + 0.54f : 0f;
    Vector3 HeadTop => HeadTops[Mathf.Clamp(hat, 0, HeadTops.Length - 1)];
    Vector3 Middle => transform.position + transform.up * (Stands ? 0.17f : 0.1f);

    bool SeesAMonster()
    {
        CoopLevel level = CoopLevel.Current;
        if (MapVote.IsInRoom(eyes.position) || level.Roulette.Running || level.Sandbox.Running || level.Race.Running || level.Simon.Running || level.Night.Running || level.Survival.Running || level.Spider.IsSafe(eyes.position)) return false;
        bool Near(Vector3 monster) => Vector3.Distance(monster, eyes.position) < SeesMonster && level.IsClear(eyes.position, monster);
        if (!level.Spider.IsGone && level.Spider.IsHunting && Near(level.Spider.Middle)) return true;
        if (level.Ghost.IsHere && Near(level.Ghost.Middle)) return true;
        Chaser chaser = level.Chaser;
        if (chaser != null && !chaser.IsGone && !chaser.IsBanned && (!(chaser is Imposter imposter) || imposter.IsCreepy) && Near(chaser.Middle)) return true;
        return Coop.Others.Any(p => p.IsBeast && Near(p.Head.position));
    }

    void BeSpider()
    {
        CoopLevel level = CoopLevel.Current;
        Put(Place.Spider);
        Do(Act.Nothing, 0f);
        at.y = floor;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        RemotePlayer prey = Time.time < biteAt ? null : level.Monster.Bitable.Where(p => Flat(p.Head.position - at).magnitude < SpiderSees).OrderBy(p => Flat(p.Head.position - at).sqrMagnitude).FirstOrDefault();
        if (Flat(eyes.position - at).magnitude > 11f) at = Beside(-0.6f);
        if (prey == null)
        {
            Vector3 goal = Beside(0.6f);
            if (Flat(goal - at).magnitude > (speed > 0.05f ? 0.25f : 0.7f)) Step(goal, 3f, dt);
            else speed = 0f;
            return;
        }
        Vector3 feet = new Vector3(prey.Head.position.x, floor, prey.Head.position.z);
        Step(feet, 3.5f, dt);
        if (Flat(feet - at).magnitude > BiteReach) return;
        biteAt = Time.time + BiteEvery;
        var bot = prey.GetComponent<Bot>();
        if (bot != null) bot.Bitten();
        else Coop.SendBite(prey.Id);
        voice.PlayOneShot(scream, 0.6f);
        level.Game.Tell($"YOUR LITTLE SPIDER BIT SOMEONE\n{PlayerProgress.Award(XpPerBite)}");
    }

    public void Write(PlayerPose pose)
    {
        pose.Pet = (byte)look;
        pose.PetDoes = does;
        pose.PetAt = transform.position;
        pose.PetYaw = yaw;
    }

    // ---------- A friend's pet ----------

    Vector3 wantedAt;
    float wantedYaw;
    bool told;

    public void Follow(PlayerPose pose, bool ownerIsBeast, PlayerBody theirs, Transform theirEyes, Transform left, Transform right)
    {
        eyes = theirEyes;
        hands[0] = left;
        hands[1] = right;
        owner = theirs; // not found through the head: that hangs in a ragdoll while they are down
        hat = pose.Hat;
        var where = (Place)Mathf.Min(pose.PetDoes & 15, (int)Place.Head);
        if (where == Place.Shoulder || where == Place.RightShoulder) shoulder = where == Place.RightShoulder ? 1 : 0;
        if (where == Place.RightShoulder) where = Place.Shoulder;
        var what = (Act)Mathf.Min(pose.PetDoes >> 4, (int)Act.Proud);
        if (told && (what == Act.Scared) != (act == Act.Scared) && what == Act.Scared) voice.PlayOneShot(scream);
        if (where != place) Put(where);
        Do(what, 1f);
        wantedAt = pose.PetAt;
        wantedYaw = pose.PetYaw;
        floor = pose.Floor;
        if (told && Vector3.Distance(at, wantedAt) < 3f) return;
        at = wantedAt;
        yaw = wantedYaw;
        told = true;
    }

    void Ease(float dt)
    {
        float share = 1f - Mathf.Exp(-12f * dt);
        Vector3 was = at;
        at = Vector3.Lerp(at, wantedAt, share);
        yaw = Mathf.LerpAngle(yaw, wantedYaw, share);
        speed = Mathf.Lerp(speed, Flat(at - was).magnitude / dt, 0.2f);
    }

    // ---------- How it looks ----------

    void LateUpdate()
    {
        if (eyes == null) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        if (!mine) Ease(dt);
        bool isSpider = place == Place.Spider;
        if (monkey.gameObject.activeSelf == isSpider) monkey.gameObject.SetActive(!isSpider);
        if (spider.gameObject.activeSelf != isSpider) spider.gameObject.SetActive(isSpider);
        if (isSpider)
        {
            transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            spider.Threat = mine && Time.time < biteAt - BiteEvery + 0.8f ? 1f : 0f;
            return;
        }
        PlayerProgress.Tint(parts, tint, "MonkeyFur", PlayerProgress.Pet.At(look).Now);
        Figure wanted = Wanted(dt);
        Blend(ref now, wanted, 1f - Mathf.Exp(-13f * dt));
        Stand(dt);
        Apply();
    }

    Figure Wanted(float dt)
    {
        float t = Time.time, since = t - actSince, breathing = Mathf.Sin(t * 2.6f);
        gait += speed * dt * 18f;
        float going = Mathf.Clamp01(speed / 0.8f), step = Mathf.Sin(gait) * going;
        // It stands and walks on its hands, because it has no legs. The hand that swings forwards is lifted by the elbow.
        float swings = Mathf.Cos(gait) * going, leftUp = Mathf.Max(0f, swings), rightUp = Mathf.Max(0f, -swings);
        var f = new Figure
        {
            Lean = 8f + 12f * going + 1.5f * breathing * (1f - going), HeadPitch = -3f - 8f * going, HeadYaw = 14f * Mathf.Sin(t * 0.7f) * (1f - going), HeadRoll = 4f * Mathf.Sin(t * 0.9f) + 5f * step,
            Left = new Vector3(12f + 12f * going + 34f * step - 18f * leftUp, 16f, 16f + 46f * leftUp), Right = new Vector3(12f + 12f * going - 34f * step - 18f * rightUp, 16f, 16f + 46f * rightUp),
            LeftDown = 1f - leftUp, RightDown = 1f - rightUp,
            Smile = 1f, Curl = 24f + 4f * breathing, BrowUp = 0.2f,
        };
        switch (place)
        {
            case Place.LeftHang:
            case Place.RightHang:
                // One hand holds on. The rest dangles.
                float kick = 14f * Mathf.Sin(t * 2.1f);
                f = new Figure { Smile = 1f, BrowUp = 0.4f, HeadPitch = -12f, HeadYaw = 10f * Mathf.Sin(t * 0.8f), HeadRoll = -8f, Curl = 14f + 6f * Mathf.Sin(t * 1.4f), Left = new Vector3(20f + kick, 30f, 24f), Right = new Vector3(180f, 45f, 0f) };
                break;
            case Place.LeftPalm:
            case Place.RightPalm:
                f.Lean = 4f;
                f.Left = f.Right = Reach(0.06f, 0.022f, 0.085f);
                f.LeftDown = f.RightDown = 0f;
                break;
            case Place.Shoulder:
                // One hand on its owner's head
                f.Lean = 3f;
                Vector3 lap = Reach(0.05f, 0.03f, 0.085f), holds = Reach(0.105f, 0.105f, 0.05f);
                f.Left = shoulder == 0 ? lap : holds;
                f.Right = shoulder == 0 ? holds : lap;
                f.LeftDown = f.RightDown = 0f;
                f.HeadYaw = 20f * Mathf.Sin(t * 0.55f) + (shoulder == 0 ? 8f : -8f);
                break;
            case Place.Head:
                // Up there it takes some balance
                float sway = Mathf.Sin(t * 1.7f);
                f.Left = new Vector3(10f, 4f + 3f * sway, 20f);
                f.Right = new Vector3(10f, 4f - 3f * sway, 20f);
                f.HeadRoll = 7f * sway;
                f.HeadYaw = 26f * Mathf.Sin(t * 0.6f);
                break;
            case Place.Arm:
                // It sits on the arm (or clings to it, if the arm hangs down) and looks up at its owner.
                float shake = 2.5f * Mathf.Sin(t * 43f);
                f = new Figure { Lean = Mathf.Lerp(26f, 4f, steep), HeadPitch = -34f + shake, HeadYaw = 26f * Mathf.Sin(t * 1.7f) + shake, Curl = 34f, Smile = 0f };
                f.Left = f.Right = Vector3.Lerp(Reach(0.06f, 0.005f, 0.095f), Reach(0.05f, 0.09f, 0.105f), steep);
                break;
        }
        bool feet = Stands;
        if (feet && NeedsBothHands(act))
        {
            f.Sits = 1f;
            f.LeftDown = f.RightDown = 0f;
            f.Lean = 6f;
        }
        else if (feet && (act == Act.Wave || act == Act.Scratch || act == Act.Wink))
        {
            f.LeftDown = 0f; // it stands on the other one
            f.Right = new Vector3(16f, 6f, 14f);
            f.Lean = 10f;
        }
        float wave = Mathf.Sin(t * 11f);
        switch (act)
        {
            case Act.Wave:
                f.Left = new Vector3(150f, 34f + 18f * wave, 14f);
                f.HeadRoll = 9f;
                f.Mouth = 0.5f;
                break;
            case Act.Scratch:
                f.Left = Reach(0.088f + 0.01f * Mathf.Sin(t * 17f), 0.19f, 0.004f);
                f.HeadRoll = -14f;
                f.BrowTilt = 0.5f;
                f.Smile = 0.6f;
                break;
            case Act.Jump:
                float hop = Mathf.Abs(Mathf.Sin(since * 5.4f));
                if (feet) f.Lift = 0.17f * hop;
                f.Left = f.Right = new Vector3(120f + 35f * hop, 50f, 10f);
                f.Mouth = 0.8f;
                f.BrowUp = 1f;
                break;
            case Act.Flip:
                float turn = Mathf.Clamp01((since - 0.35f) / 0.6f);
                if (feet)
                {
                    f.Spin = -360f * Mathf.SmoothStep(0f, 1f, turn);
                    f.Lift = 0.34f * Mathf.Sin(Mathf.PI * turn);
                }
                if (turn >= 1f) f.Left = f.Right = new Vector3(155f, 52f, 5f); // ta-da
                f.Mouth = turn >= 1f ? 0.7f : 0f;
                break;
            case Act.Dance:
                float beat = Mathf.Sin(since * 7.4f);
                f.Left = new Vector3(100f + 50f * beat, 46f, 24f);
                f.Right = new Vector3(100f - 50f * beat, 46f, 24f);
                f.HeadRoll = 16f * beat;
                f.Lift = feet ? 0.03f * Mathf.Abs(beat) : 0f;
                f.Mouth = 0.4f;
                break;
            case Act.Peekaboo:
                bool boo = since > 1.4f;
                f.Left = f.Right = boo ? Reach(0.115f, 0.15f, 0.07f) : Reach(0.036f, 0.13f, 0.1f);
                f.HeadPitch = boo ? -8f : 26f;
                f.Mouth = boo ? 1f : 0f;
                f.BrowUp = boo ? 1f : 0f;
                break;
            case Act.Sleep:
                bool yawns = since < 1.6f;
                f.Lids = yawns ? 0.6f : 1f;
                f.Mouth = yawns ? Mathf.Sin(Mathf.Clamp01(since / 1.6f) * Mathf.PI) : 0f;
                f.HeadPitch = yawns ? -16f : 26f + 5f * Mathf.Sin(t * 1.5f);
                f.HeadYaw = 0f;
                f.HeadRoll = yawns ? 0f : 12f;
                f.Lean = 14f;
                f.Left = f.Right = Reach(0.035f, 0.03f, 0.09f);
                break;
            case Act.Love:
                f.Lids = 0.92f;
                f.HeadRoll = 15f * Mathf.Sin(t * 3f);
                f.HeadPitch = -12f;
                f.BrowUp = 0.7f;
                f.Curl += 12f * Mathf.Sin(t * 5f);
                break;
            case Act.Sad:
                f.BrowTilt = 1f;
                f.Lids = 0.35f;
                f.Smile = -1f;
                f.HeadPitch = 24f;
                f.HeadYaw = 5f * Mathf.Sin(t * 1.1f);
                if (feet && speed < 0.1f) { f.Lean = 18f; f.Left = f.Right = new Vector3(20f, 8f, 26f); }
                break;
            case Act.Scared:
                f.BrowUp = 1.3f;
                f.BrowTilt = 0.8f;
                f.Mouth = 0.65f + 0.35f * Mathf.Sin(t * 19f);
                f.Smile = 0f;
                break;
            case Act.Look:
                f.HeadYaw = 52f * Mathf.Sin(since * 2.4f);
                f.HeadRoll = 12f * Mathf.Sin(since * 1.2f);
                f.BrowUp = 0.8f;
                break;
            case Act.Laugh:
                float ha = Mathf.Abs(Mathf.Sin(since * 13f));
                f.Lids = 1f;
                f.Mouth = 0.6f + 0.4f * ha;
                f.BrowUp = 1f;
                f.HeadPitch = -14f + 7f * ha;
                f.HeadRoll = 7f * Mathf.Sin(since * 3f);
                if (feet) f.Lift = 0.012f * ha;
                f.Left = Reach(0.034f, 0.035f, 0.088f); // holds its tummy
                if (!Hangs) f.Right = f.Left;
                break;
            case Act.Pout:
                f.BrowTilt = -1.1f;
                f.BrowUp = -0.5f;
                f.Smile = -1f;
                f.Lids = 0.22f;
                f.HeadYaw = 26f * Mathf.Clamp01(since * 3f);
                f.HeadPitch = 6f;
                f.Left = Reach(0f, 0.05f, 0.092f); // arms folded
                f.Right = Reach(0f, 0.064f, 0.1f);
                break;
            case Act.Surprised:
                f.BrowUp = 1.6f;
                f.Mouth = 1.1f;
                f.HeadPitch = -10f;
                f.HeadYaw = 0f;
                f.Left = Reach(0.1f, 0.14f, 0.06f);
                if (!Hangs) f.Right = f.Left;
                if (feet) f.Lift = 0.06f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(since / 0.3f));
                break;
            case Act.Shy:
                f.Lids = 0.45f;
                f.HeadPitch = 14f;
                f.HeadYaw = 22f * Mathf.Sin(since * 1.3f);
                f.HeadRoll = 12f;
                f.BrowUp = 0.6f;
                f.BrowTilt = 0.4f;
                f.Left = f.Right = Reach(0.062f, 0.108f, 0.08f); // hands on its cheeks
                break;
            case Act.Wink:
                f.Wink = since > 0.35f && since < 1.1f || since > 1.5f && since < 1.8f ? 1f : 0f;
                f.HeadRoll = 12f;
                f.HeadYaw = 0f;
                f.BrowUp = 0.8f;
                if (!Hangs) f.Left = new Vector3(96f, 40f, 30f);
                break;
            case Act.Think:
                f.Right = Reach(0.026f, 0.082f, 0.095f); // a hand on its chin
                f.Left = Reach(0.006f, 0.045f, 0.088f);
                f.HeadPitch = -16f;
                f.HeadYaw = 20f + 6f * Mathf.Sin(since * 2f);
                f.HeadRoll = -8f;
                f.BrowTilt = -0.4f;
                f.BrowUp = 0.7f;
                f.Smile = 0.35f;
                break;
            case Act.Clap:
                float clap = Mathf.Abs(Mathf.Sin(since * 9f));
                f.Left = f.Right = Reach(0.012f + 0.05f * clap, 0.085f, 0.115f);
                f.Mouth = 0.6f;
                f.BrowUp = 1f;
                if (feet) f.Lift = 0.014f * clap;
                break;
            case Act.Sneeze:
                bool sneezes = since > 1.1f && since < 1.55f;
                float itch = Mathf.Clamp01(since / 1.1f);
                f.Lids = sneezes ? 1f : since < 1.1f ? 0.75f * itch : 0.1f;
                f.Mouth = sneezes ? 0.9f : since < 1.1f ? 0.7f * itch : 0f;
                f.HeadPitch = sneezes ? 34f : since < 1.1f ? -28f * itch : 0f;
                f.HeadYaw = 0f;
                f.BrowUp = since < 1.1f ? itch * 1.2f : 0.2f;
                f.BrowTilt = 0.5f * itch;
                break;
            case Act.Dizzy:
                f.HeadRoll = 24f * Mathf.Sin(since * 4.2f);
                f.HeadPitch = 16f * Mathf.Cos(since * 4.2f);
                f.HeadYaw = 0f;
                f.Lids = 0.5f + 0.2f * Mathf.Sin(since * 6f);
                f.Mouth = 0.35f;
                f.BrowTilt = 0.8f;
                break;
            case Act.Proud:
                f.HeadPitch = -20f;
                f.HeadYaw = 0f;
                f.Lids = 0.85f;
                f.BrowUp = 0.9f;
                f.Left = f.Right = Reach(0.082f, 0.004f, 0.006f); // hands on its hips
                break;
        }
        if (act != Act.Sleep && act != Act.Scared && act != Act.Surprised)
        {
            if (t > blink) blink = t + Random.Range(1.4f, 4.5f);
            if (blink - t < 0.13f) f.Lids = 1f;
        }
        f.Left = Signed(f.Left);
        f.Right = Signed(f.Right);
        return f;
    }

    static bool NeedsBothHands(Act act) => act == Act.Jump || act == Act.Flip || act == Act.Dance || act == Act.Peekaboo || act == Act.Sleep || act == Act.Laugh || act == Act.Pout
        || act == Act.Surprised || act == Act.Shy || act == Act.Think || act == Act.Clap || act == Act.Proud;

    /// <summary>Outwards is the other way round for an arm that points up. Done before blending, so that an arm never jumps on its way there.</summary>
    static Vector3 Signed(Vector3 arm) => new Vector3(arm.x, arm.x > 90f ? -arm.y : arm.y, arm.z);

    /// <summary>The arm that brings a wrist somewhere: outwards from the middle, up from the hips and forwards, in metres.</summary>
    static Vector3 Reach(float aside, float up, float ahead)
    {
        Vector3 way = new Vector3(aside, up, ahead) - Shoulder;
        float length = Mathf.Clamp(way.magnitude, 0.03f, UpperArm + Forearm - 0.001f), flat = new Vector2(way.x, way.y).magnitude;
        bool above = way.y > 0f;
        float elbow = Mathf.Acos(Mathf.Clamp((length * length - UpperArm * UpperArm - Forearm * Forearm) / (2f * UpperArm * Forearm), -1f, 1f));
        float forwards = Mathf.Atan2(way.z, above ? -flat : flat);
        if (forwards < 0f) forwards += above ? 2f * Mathf.PI : 0f;
        forwards = (forwards - Mathf.Atan2(Forearm * Mathf.Sin(elbow), UpperArm + Forearm * Mathf.Cos(elbow))) * Mathf.Rad2Deg;
        float outwards = Mathf.Atan2(above ? -way.x : way.x, Mathf.Abs(way.y)) * Mathf.Rad2Deg;
        return new Vector3(forwards, forwards > 90f ? -outwards : outwards, elbow * Mathf.Rad2Deg);
    }

    static readonly Vector3 Shoulder = new Vector3(0.046f, 0.086f, -0.002f);

    /// <summary>How far below its hips a hand is.</summary>
    static float Below(Vector3 arm, float side, Quaternion lean) => Wrist - (lean * (new Vector3(side * Shoulder.x, Shoulder.y, Shoulder.z) + Quaternion.Euler(0f, 0f, side * arm.y) * Quaternion.Euler(90f - arm.x, 0f, 0f) * (Vector3.forward * UpperArm + Quaternion.Euler(-arm.z, 0f, 0f) * (Vector3.forward * Forearm)))).y;

    static void Blend(ref Figure a, Figure b, float s)
    {
        a.Lean = Mathf.Lerp(a.Lean, b.Lean, s); a.HeadPitch = Mathf.Lerp(a.HeadPitch, b.HeadPitch, s); a.HeadYaw = Mathf.Lerp(a.HeadYaw, b.HeadYaw, s); a.HeadRoll = Mathf.Lerp(a.HeadRoll, b.HeadRoll, s);
        a.Lift = b.Lift; a.Spin = b.Spin; // these have their own timing
        a.Left = Vector3.Lerp(a.Left, b.Left, s); a.Right = Vector3.Lerp(a.Right, b.Right, s);
        a.LeftDown = Mathf.Lerp(a.LeftDown, b.LeftDown, s); a.RightDown = Mathf.Lerp(a.RightDown, b.RightDown, s); a.Sits = Mathf.Lerp(a.Sits, b.Sits, s);
        a.Wink = Mathf.Lerp(a.Wink, b.Wink, Mathf.Min(1f, s * 2f)); a.Lids = Mathf.Lerp(a.Lids, b.Lids, Mathf.Min(1f, s * 2f)); a.BrowUp = Mathf.Lerp(a.BrowUp, b.BrowUp, s); a.BrowTilt = Mathf.Lerp(a.BrowTilt, b.BrowTilt, s); a.Mouth = Mathf.Lerp(a.Mouth, b.Mouth, s); a.Smile = Mathf.Lerp(a.Smile, b.Smile, s); a.Curl = Mathf.Lerp(a.Curl, b.Curl, s);
    }

    /// <summary>Puts the whole monkey where it is: on its hands, in a hand or on an arm.</summary>
    void Stand(float dt)
    {
        int hand = place == Place.LeftHang || place == Place.LeftPalm ? 0 : 1;
        switch (place)
        {
            case Place.LeftHang:
            case Place.RightHang:
                // A weight on a string, that the hand drags along
                Vector3 hold = hands[hand].position;
                Vector3 pulled = before == Vector3.zero ? Vector3.zero : Vector3.ClampMagnitude(hold - before, 0.2f);
                before = hold;
                swing -= pulled;
                swingSpeed = (swingSpeed + Vector3.down * 9.8f * dt) * Mathf.Exp(-1.5f * dt);
                Vector3 was = swing;
                swing = (swing + swingSpeed * dt).normalized * 0.3f;
                swingSpeed = Vector3.ClampMagnitude((swing - was) / dt, 4f);
                Vector3 up = -swing.normalized, front = Vector3.ProjectOnPlane(eyes.position - hold, up);
                Quaternion turned = Quaternion.LookRotation(front.sqrMagnitude > 1e-4f ? front : Vector3.forward, up);
                yaw = turned.eulerAngles.y;
                turned *= Quaternion.Euler(0f, 0f, HangRoll);
                Go(hold - turned * HandHold, turned);
                return;
            case Place.LeftPalm:
            case Place.RightPalm:
                Vector3 seat = hands[hand].position + Vector3.up * 0.06f, view = Flat(eyes.position - seat);
                yaw = Mathf.LerpAngle(yaw, Mathf.Atan2(view.x, view.z) * Mathf.Rad2Deg, 1f - Mathf.Exp(-8f * dt));
                Go(seat, Quaternion.Euler(0f, yaw, 0f));
                break;
            case Place.Shoulder:
                Vector3 ahead = Flat(owner.Torso.forward).normalized;
                float side = shoulder == 0 ? -1f : 1f;
                Go(owner.Shoulder(shoulder) + Vector3.up * 0.135f + owner.Torso.right * (0.035f * side) - ahead * 0.01f, Quaternion.LookRotation(ahead, Vector3.up));
                yaw = transform.eulerAngles.y;
                break;
            case Place.Head:
                // It sways along with the head, and stays more upright than that.
                Vector3 nose = Flat(eyes.forward).sqrMagnitude > 0.05f ? Flat(eyes.forward) : Flat(owner.Torso.forward), tall = Vector3.Slerp(Vector3.up, eyes.up, 0.55f);
                Go(eyes.TransformPoint(HeadTop), Quaternion.LookRotation(Vector3.ProjectOnPlane(nose, tall), tall));
                yaw = transform.eulerAngles.y;
                break;
            case Place.Arm:
                Vector3 elbow = owner.Elbow(0), wrist = hands[0].position, along = (wrist - elbow).normalized;
                if (along.sqrMagnitude < 0.5f) along = hands[0].forward;
                Vector3 middle = Vector3.Lerp(elbow, wrist, 0.45f), facing = Flat(eyes.position - middle).normalized;
                steep = Mathf.InverseLerp(0.5f, 0.95f, Mathf.Abs(along.y));
                Vector3 off = Vector3.ProjectOnPlane(Vector3.up * 1.6f - facing, along).normalized;
                Go(middle + off * 0.082f + Vector3.down * (0.05f * steep), Quaternion.LookRotation(facing, Vector3.up));
                yaw = eyes.eulerAngles.y;
                break;
            default:
                transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
                break;
        }
        before = hands[hand].position;
        if (!mine) return;
        if (place != Place.Floor) at = transform.position;
    }

    /// <summary>It jumps to a new place in a little arc.</summary>
    void Go(Vector3 to, Quaternion turn)
    {
        float share = (Time.time - hopSince) / HopSeconds;
        if (share < 1f)
        {
            to = Vector3.Lerp(hopFrom, to, share) + Vector3.up * (0.16f * Mathf.Sin(share * Mathf.PI));
            turn = Quaternion.Slerp(hopTurn, turn, share);
        }
        transform.SetPositionAndRotation(to, turn);
    }

    void Apply()
    {
        float hips = 0f;
        Quaternion lean = Quaternion.Euler(now.Lean, 0f, 0f), spin = Quaternion.Euler(now.Spin, 0f, 0f);
        if (Stands)
        {
            float left = Below(now.Left, -1f, lean) * now.LeftDown, right = Below(now.Right, 1f, lean) * now.RightDown;
            hips = Mathf.Max(Bottom, Mathf.Lerp(Mathf.Max(left, right), Bottom, now.Sits)) + now.Lift;
        }
        // A flip goes round the middle of its body.
        body.localPosition = Vector3.up * (hips + 0.07f) + spin * (Vector3.down * 0.07f);
        body.localRotation = spin * lean;
        if (!Stands) body.localPosition = Vector3.zero;
        head.localRotation = Quaternion.Euler(now.HeadPitch - now.Lean, now.HeadYaw, now.HeadRoll);
        bool rightHangs = place == Place.LeftHang || place == Place.RightHang;
        for (int side = 0; side < 2; side++)
        {
            float s = side == 0 ? -1f : 1f;
            Vector3 arm = side == 0 ? now.Left : now.Right;
            arms[side * 2].localRotation = Quaternion.Euler(0f, 0f, s * arm.y) * Quaternion.Euler(90f - arm.x, 0f, 0f);
            arms[side * 2 + 1].localRotation = Quaternion.Euler(-arm.z, 0f, 0f);
            // Flat on the ground, or in line with the forearm and the palm turned in
            Quaternion free = arms[side * 2 + 1].rotation * Quaternion.Euler(0f, 0f, -s * 80f) * Quaternion.Euler(8f, 0f, 0f);
            paws[side].rotation = Quaternion.Slerp(free, transform.rotation * Quaternion.Euler(0f, s * 22f, 0f), Stands ? side == 0 ? now.LeftDown : now.RightDown : 0f);
            lids[side].localRotation = Quaternion.Euler(Mathf.Lerp(-74f, 75f, side == 1 ? Mathf.Max(now.Lids, now.Wink) : now.Lids), 0f, 0f);
            brows[side].localPosition = new Vector3(s * 0.024f, 0.0865f + 0.004f * now.BrowUp, 0.0515f);
            brows[side].localRotation = Quaternion.Euler(0f, 0f, -s * 24f * now.BrowTilt);
        }
        float open = Mathf.Clamp01(now.Mouth);
        mouth.localScale = Vector3.one * Mathf.Max(0.01f, open);
        smile.localScale = new Vector3(1f, now.Smile, 1f) * (open > 0.15f ? 0.01f : 1f);
        for (int i = 0; i < tail.Length; i++) tail[i].localRotation = Quaternion.Euler(i == 0 ? 20f - now.Lean : -now.Curl * (0.4f + 0.2f * i), 9f * Mathf.Sin(Time.time * 2.4f - i * 0.6f), 0f);
    }
}
