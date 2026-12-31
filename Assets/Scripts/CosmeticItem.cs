using UnityEngine;

/// <summary>One hat, watch, revolver or monster on show: in the cosmetics room to get, or in the locker to put on.</summary>
public class CosmeticItem : MonoBehaviour
{
    [Tooltip("Its place in PlayerProgress.Shop.")]
    [SerializeField] int slot;
    [SerializeField] int look;
    [SerializeField] bool inLocker;
    [Tooltip("What turns round, and is hidden in the locker until the player has it.")]
    [SerializeField] Transform figure;
    [SerializeField] TextMesh sign, buttonText;
    [SerializeField] HandButton button;
    [SerializeField] Renderer buttonFace;
    [SerializeField] HorrorGame game;

    MaterialPropertyBlock tint, face;
    Renderer[] parts;
    AudioSource sound;
    AudioClip yes, no;
    const float SeenFrom = 6.5f;

    float next;
    bool near;

    PlayerProgress.Slot Slot => PlayerProgress.Shop[slot];
    PlayerProgress.Look Look => Slot.Looks[look];

    void Awake()
    {
        tint = new MaterialPropertyBlock();
        face = new MaterialPropertyBlock();
        parts = figure.GetComponentsInChildren<Renderer>(true);
        sound = gameObject.AddComponent<AudioSource>();
        sound.spatialBlend = 1f;
        yes = ProceduralSounds.Chime();
        no = ProceduralSounds.Clunk();
        button.Pressed += Press;
    }

    void Press()
    {
        if (inLocker)
        {
            if (!Slot.Has(look)) return;
            bool on = Slot.Chosen != look;
            Slot.Choose(on ? look : 0);
            sound.PlayOneShot(no);
            game.Tell(on ? $"{Look.Name}\nis on" : $"{Look.Name}\nis off");
        }
        else if (Slot.Has(look)) game.Tell($"You have {Look.Name}\nPut it on at your locker");
        else if (!Look.Unlocked)
        {
            sound.PlayOneShot(no);
            game.Tell($"You need level {Look.Level}\nYou are level {PlayerProgress.Level}");
        }
        else
        {
            Slot.Get(look);
            sound.PlayOneShot(yes);
            game.Tell($"YOU GOT {Look.Name.ToUpper()}\nPut it on at your locker");
        }
    }

    void Update()
    {
        if (near && figure.gameObject.activeSelf) figure.Rotate(0f, 25f * Time.deltaTime, 0f, Space.World);
        // There are more than a hundred of these, so each only looks a few times a second, and not all at the same moment.
        if (Time.time < next) return;
        next = Time.time + Random.Range(0.12f, 0.2f);
        float gap = (Camera.main.transform.position - transform.position).sqrMagnitude;
        near = gap < SeenFrom * SeenFrom;
        if (!inLocker && figure.gameObject.activeSelf != near) figure.gameObject.SetActive(near); // all of them at once are more than a headset can draw
        if (!near) return;
        bool has = Slot.Has(look);
        if (inLocker)
        {
            if (figure.gameObject.activeSelf != has) figure.gameObject.SetActive(has);
            sign.text = !has ? "" : Slot.Chosen == look ? $"{Look.Name}\n<color=#5dff6a>ON</color>" : Look.Name;
            if (!has) return;
        }
        else
        {
            sign.text = has ? $"{Look.Name.ToUpper()}\n<size=44>yours</size>" : $"{Look.Name.ToUpper()}\n<size=44>level {Look.Level}</size>";
            buttonText.text = has ? "GOT IT" : Look.Unlocked ? "GET" : "LOCKED";
            face.SetColor("_BaseColor", has ? new Color(0.12f, 0.2f, 0.3f) : Look.Unlocked ? new Color(0.05f, 0.45f, 0.1f) : new Color(0.3f, 0.05f, 0.04f));
            buttonFace.SetPropertyBlock(face);
        }
        Paint(parts, tint, Slot, look);
    }

    public Transform Figure => figure;

    /// <summary>The one in the cosmetics room, to make a copy of. Only the hospital has them.</summary>
    public static CosmeticItem OnShow(PlayerProgress.Slot slot, int look) =>
        System.Array.Find(FindObjectsByType<CosmeticItem>(FindObjectsInactive.Include), i => !i.inLocker && i.Slot == slot && i.look == look);

    public static void Paint(Renderer[] parts, MaterialPropertyBlock tint, PlayerProgress.Slot now, int look)
    {
        PlayerProgress.Look Look = now.Looks[look];
        if (now == PlayerProgress.Hat) PlayerProgress.Tint(parts, tint, "Hat", Look.Now);
        else if (now == PlayerProgress.Watch) Outfit.PaintWatch(parts, tint, Look.Now);
        else if (now == PlayerProgress.Gun) PlayerProgress.Tint(parts, tint, "GunSteel", Look.Now);
        else if (now == PlayerProgress.Hoodie) PlayerProgress.Tint(parts, tint, "Canvas", Look.Now);
        else if (now == PlayerProgress.Pants) PlayerProgress.Tint(parts, tint, "Denim", Look.Now);
        else if (now == PlayerProgress.Shoes) PlayerProgress.Tint(parts, tint, "Sneaker", Look.Now);
        else if (now == PlayerProgress.Pet) PlayerProgress.Tint(parts, tint, "MonkeyFur", Look.Now);
        else Outfit.PaintMonster(parts, tint, look);
    }
}
