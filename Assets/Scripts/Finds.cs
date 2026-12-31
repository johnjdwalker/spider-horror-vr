using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

/// <summary>
/// Two special things that lie somewhere on every map, in another place each round: night vision goggles and a health heart.
/// Everyone finds their own, so nobody misses out. The heart saves its owner's life once.
/// </summary>
public class Finds : MonoBehaviour
{
    const float LiftReach = 0.24f, ClosestApart = 7f;

    [SerializeField] HorrorGame game;
    [SerializeField] Transform eyes, leftHand, rightHand;
    [SerializeField] HandButton goggles, heart;
    [Tooltip("The rims in front of the eyes.")]
    [SerializeField] GameObject rims;
    [SerializeField] Transform[] spots;
    [SerializeField] int xp = 40;

    readonly Transform[] things = new Transform[2];
    InputAction[] grips;
    AudioSource sound;
    AudioClip chime, click, beat;
    Color ambient, fog;
    float density;
    bool seesGreen;

    public bool HasHeart { get; private set; }
    public bool HasGoggles { get; private set; }
    /// <summary>The goggles are over the eyes.</summary>
    public bool GogglesOn { get; private set; }
    /// <summary>Tests read this.</summary>
    public string State => $"goggles at {goggles.transform.position:F1} has {HasGoggles} on {GogglesOn}, heart at {heart.transform.position:F1} has {HasHeart}";

    void Awake()
    {
        things[0] = goggles.transform;
        things[1] = heart.transform;
        goggles.Pressed += TakeGoggles;
        heart.Pressed += TakeHeart;
        rims.SetActive(false);
        sound = gameObject.AddComponent<AudioSource>();
        chime = ProceduralSounds.Chime();
        click = ProceduralSounds.Clunk();
        beat = ProceduralSounds.Heartbeat();
        grips = new[] { Grip("LeftHand", "g"), Grip("RightHand", "g") };
        Scatter();
    }

    static InputAction Grip(string hand, string key)
    {
        var grip = new InputAction("Goggles " + hand, InputActionType.Button, $"<XRController>{{{hand}}}/{{GripButton}}");
        if (hand == "RightHand") grip.AddBinding("<Keyboard>/" + key);
        grip.Enable();
        return grip;
    }

    void OnDestroy()
    {
        foreach (InputAction grip in grips) grip.Dispose();
    }

    /// <summary>In a lobby everyone finds them in the same places.</summary>
    void Scatter()
    {
        var chance = Coop.Online ? new System.Random(Coop.RoundSeed) : new System.Random();
        Transform first = spots[chance.Next(spots.Length)];
        Transform[] far = spots.Where(s => Vector3.Distance(s.position, first.position) > ClosestApart).ToArray();
        if (far.Length == 0) far = spots.Where(s => s != first).ToArray();
        goggles.transform.position = first.position;
        heart.transform.position = far[chance.Next(far.Length)].position;
    }

    void TakeGoggles()
    {
        if (CoopLevel.Current.Monster.IAmMonster || HasGoggles) return;
        HasGoggles = true;
        goggles.gameObject.SetActive(false);
        sound.PlayOneShot(chime);
        Wear(true);
        game.Tell($"NIGHT VISION GOGGLES\nSqueeze the grip next to your eyes\nto lift them up or put them down\n{PlayerProgress.Award(xp)}");
    }

    void TakeHeart()
    {
        if (CoopLevel.Current.Monster.IAmMonster || HasHeart) return;
        HasHeart = true;
        heart.gameObject.SetActive(false);
        sound.PlayOneShot(chime);
        sound.PlayOneShot(beat);
        game.Tell($"HEALTH HEART\n100% more health: the first time\nyou die, you don't\n{PlayerProgress.Award(xp)}");
    }

    /// <summary>They just died. True if the heart brings them back.</summary>
    public bool UseHeart()
    {
        if (!HasHeart || InMode) return false;
        HasHeart = false;
        sound.PlayOneShot(beat);
        return true;
    }

    /// <summary>The modes with their own place have their own light and their own rules.</summary>
    static bool InMode
    {
        get
        {
            CoopLevel level = CoopLevel.Current;
            return level.Sandbox.Running || level.Roulette.Running || level.Race.Running || level.Simon.Running || level.Night.Running || level.Survival.Running || level.Vote.Running;
        }
    }

    void Update()
    {
        foreach (Transform thing in things)
        {
            if (!thing.gameObject.activeSelf) continue;
            thing.rotation = Quaternion.Euler(0f, Time.time * 50f, 0f);
            Transform model = thing.GetChild(0);
            model.localPosition = Vector3.up * (0.04f * Mathf.Sin(Time.time * 1.7f));
            if (thing == things[1]) model.localScale = Vector3.one * (1.25f + 0.12f * Mathf.Max(0f, Mathf.Sin(Time.time * 5f)));
        }
        if (!HasGoggles) return;
        if (InMode || CoopLevel.Current.Monster.IAmMonster)
        {
            if (GogglesOn) Wear(false);
            return;
        }
        for (int i = 0; i < 2; i++)
        {
            if (!grips[i].WasPressedThisFrame()) continue;
            bool key = Application.isEditor && Keyboard.current != null && Keyboard.current.gKey.isPressed;
            Transform hand = i == 0 ? leftHand : rightHand;
            if (!key && Vector3.Distance(hand.position, eyes.position) > LiftReach) continue;
            Wear(!GogglesOn);
            InputDevices.GetDeviceAtXRNode(i == 0 ? XRNode.LeftHand : XRNode.RightHand).SendHapticImpulse(0, 0.3f, 0.05f);
            break;
        }
    }

    void Wear(bool on)
    {
        if (GogglesOn == on) return;
        GogglesOn = on;
        rims.SetActive(on);
        sound.PlayOneShot(click, 0.6f);
        if (on)
        {
            ambient = RenderSettings.ambientLight;
            fog = RenderSettings.fogColor;
            density = RenderSettings.fogDensity;
            RenderSettings.ambientLight = new Color(0.28f, 1.25f, 0.36f);
            RenderSettings.fogColor = new Color(0.01f, 0.05f, 0.015f);
            RenderSettings.fogDensity = density * 0.45f;
        }
        else if (!InMode)
        {
            RenderSettings.ambientLight = ambient;
            RenderSettings.fogColor = fog;
            RenderSettings.fogDensity = density;
        }
    }
}
