using UnityEngine;

/// <summary>The locker's doors, or the lever with its secret wall: squeeze the grip on it, and things move to their open place and back.</summary>
public class SwingOpen : MonoBehaviour
{
    [SerializeField] HandButton[] buttons;
    [SerializeField] Transform[] parts;
    [Tooltip("How far each part turns and moves when it opens.")]
    [SerializeField] Vector3[] turns, moves;
    [SerializeField] float seconds = 0.6f;
    [Tooltip("Friends in the lobby see it open too.")]
    [SerializeField] bool shared;
    [SerializeField] GameObject inside;

    Vector3[] from;
    Quaternion[] turnedFrom;
    float open;
    AudioSource sound;
    AudioClip creak;

    public bool IsOpen { get; private set; }

    void Awake()
    {
        from = new Vector3[parts.Length];
        turnedFrom = new Quaternion[parts.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            from[i] = parts[i].localPosition;
            turnedFrom[i] = parts[i].localRotation;
        }
        sound = gameObject.AddComponent<AudioSource>();
        sound.spatialBlend = 1f;
        sound.maxDistance = 15f;
        creak = ProceduralSounds.Clunk();
        foreach (HandButton button in buttons) button.Pressed += Toggle;
        if (inside != null) inside.SetActive(false);
    }

    void Toggle()
    {
        Set(!IsOpen);
        if (shared) Coop.SendLever(IsOpen);
    }

    public void Set(bool now)
    {
        if (IsOpen == now) return;
        IsOpen = now;
        sound.PlayOneShot(creak);
        if (now && inside != null) inside.SetActive(true);
    }

    void Update()
    {
        float wanted = IsOpen ? 1f : 0f;
        if (open == wanted) return;
        open = Mathf.MoveTowards(open, wanted, Time.deltaTime / seconds);
        float share = Mathf.SmoothStep(0f, 1f, open);
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i].localPosition = from[i] + moves[i] * share;
            parts[i].localRotation = turnedFrom[i] * Quaternion.Euler(turns[i] * share);
        }
        if (open == 0f && inside != null) inside.SetActive(false);
    }
}
