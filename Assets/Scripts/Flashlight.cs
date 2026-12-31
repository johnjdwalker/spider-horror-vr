using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Battery-powered flashlight that flickers as it runs down.
/// Put it on a Spot Light. Works on a camera or on a VR hand.
/// Toggle: F key, D-pad up, or the B button on the right VR controller.
/// </summary>
[RequireComponent(typeof(Light))]
public class Flashlight : MonoBehaviour
{
    [Header("Battery")]
    [SerializeField, Min(1f)] float batterySeconds = 180f;
    [SerializeField] bool startsOn = false;

    [Header("Flicker")]
    [Tooltip("Flickering starts when the battery falls below this fraction.")]
    [SerializeField, Range(0f, 1f)] float flickerBelow = 0.25f;
    [SerializeField, Min(0f)] float flickerSpeed = 12f;

    [Header("Sound (optional)")]
    [SerializeField] AudioSource audioSource;
    [SerializeField] AudioClip clickSound;

    Light beam;
    InputAction toggleAction;
    float fullIntensity;
    float secondsLeft;
    bool blocked;

    public bool IsOn { get; private set; }
    /// <summary>Stops the battery running down.</summary>
    public bool Endless { get; set; }
    /// <summary>The hand that holds it is gone, or is a claw. It comes back on afterwards.</summary>
    public bool Blocked
    {
        get => blocked;
        set
        {
            if (blocked == value) return;
            blocked = value;
            SetOn(!value);
        }
    }

    /// <summary>Can be set before the hand holding the light has been tracked for the first time.</summary>
    public Color BeamColor
    {
        set
        {
            if (beam == null) beam = GetComponent<Light>();
            beam.color = value;
        }
    }
    public float Battery01 => secondsLeft / batterySeconds;

    void Awake()
    {
        beam = GetComponent<Light>();
        fullIntensity = beam.intensity;
        secondsLeft = batterySeconds;

        toggleAction = new InputAction("Toggle Flashlight", InputActionType.Button);
        toggleAction.AddBinding("<Keyboard>/f");
        toggleAction.AddBinding("<Gamepad>/dpad/up");
        toggleAction.AddBinding("<XRController>{RightHand}/secondaryButton");

        SetOn(startsOn);
    }

    void OnEnable() => toggleAction.Enable();
    void OnDisable() => toggleAction.Disable();
    void OnDestroy() => toggleAction.Dispose();

    void Update()
    {
        if (!blocked && toggleAction.WasPressedThisFrame())
        {
            if (audioSource != null && clickSound != null)
                audioSource.PlayOneShot(clickSound);
            SetOn(!IsOn);
        }

        if (!IsOn) return;

        if (!Endless) secondsLeft = Mathf.Max(0f, secondsLeft - Time.deltaTime);
        if (secondsLeft <= 0f)
        {
            SetOn(false);
            return;
        }

        beam.intensity = fullIntensity * FlickerAmount();
    }

    /// <summary>True when the light is on, the point is inside the beam and no wall is in the way.</summary>
    public bool Illuminates(Vector3 point)
    {
        return IsOn && InBeam(beam, point);
    }

    public static bool InBeam(Light beam, Vector3 point)
    {
        Transform transform = beam.transform;
        Vector3 toPoint = point - transform.position;
        if (toPoint.magnitude > beam.range) return false;
        if (Vector3.Angle(transform.forward, toPoint) > beam.spotAngle * 0.5f) return false;
        // Things that lie about, or are in the player's hand, do not hide the spider from the light.
        foreach (RaycastHit hit in Physics.RaycastAll(transform.position, toPoint, toPoint.magnitude, ~0, QueryTriggerInteraction.Ignore))
            if (hit.rigidbody == null) return false;
        return true;
    }

    /// <summary>Call this from a battery pickup. 0.5 adds half a battery.</summary>
    public void AddBattery(float fraction)
    {
        secondsLeft = Mathf.Clamp(secondsLeft + fraction * batterySeconds, 0f, batterySeconds);
    }

    void SetOn(bool on)
    {
        IsOn = on && secondsLeft > 0f;
        beam.enabled = IsOn;
    }

    float FlickerAmount()
    {
        if (Battery01 >= flickerBelow) return 1f;
        float weakness = 1f - Battery01 / flickerBelow;
        float noise = Mathf.PerlinNoise(Time.time * flickerSpeed, 0f);
        return Mathf.Lerp(1f, noise, weakness);
    }
}
