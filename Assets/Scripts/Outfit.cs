using UnityEngine;

/// <summary>The hat and the watch on a body, in the colours of the look that was picked.</summary>
public class Outfit : MonoBehaviour
{
    [Tooltip("In the order of the Hat looks, without the first one, which is no hat. Empty on the player's own body.")]
    [SerializeField] GameObject[] hats = new GameObject[0];
    [SerializeField] GameObject watch;
    [Tooltip("The body and the boots that a hoodie and sneakers take the place of.")]
    [SerializeField] Renderer[] plainTorso = new Renderer[0], boots = new Renderer[0];
    [SerializeField] GameObject hoodie;
    [Tooltip("The gorilla on the front of its hoodie, and the vest over the soldier's jacket.")]
    [SerializeField] GameObject gorilla, vest;
    [SerializeField] GameObject[] pockets = new GameObject[0], stripes = new GameObject[0], sneakers = new GameObject[0];
    [Tooltip("Shows what this player wears. A friend's body is told what to show.")]
    [SerializeField] bool mine;

    MaterialPropertyBlock tint;
    Renderer[] watchParts;

    void Update()
    {
        if (mine) Show(PlayerProgress.Hat.Chosen, PlayerProgress.Watch.Chosen, PlayerProgress.Hoodie.Chosen, PlayerProgress.Pants.Chosen, PlayerProgress.Shoes.Chosen);
    }

    static void Switch(GameObject[] all, bool on)
    {
        foreach (GameObject one in all) if (one.activeSelf != on) one.SetActive(on);
    }

    static void Switch(Renderer[] all, bool on)
    {
        foreach (Renderer one in all) if (one.enabled != on) one.enabled = on;
    }

    public static bool HasPockets(int pants) => pants == 2 || pants == 6;
    public static bool HasStripes(int pants) => pants > 2 && pants < 6;
    public static bool HasGorilla(int top) => top == 6;
    /// <summary>A jacket under a vest, so no hood.</summary>
    public static bool IsSoldier(int top) => top == 7;

    /// <summary>Gloves, sleeves, pants and shoes in the colours that were picked.</summary>
    public static void Paint(Renderer[] parts, MaterialPropertyBlock tint, int gloves, int jacket, int top, int pants, int shoes)
    {
        PlayerProgress.Tint(parts, tint, "Leather", PlayerProgress.Gloves.At(gloves).Now);
        PlayerProgress.Tint(parts, tint, "Canvas", PlayerProgress.Cloth(jacket, top));
        PlayerProgress.Tint(parts, tint, "Denim", PlayerProgress.Pants.At(pants).Now);
        if (shoes > 0) PlayerProgress.Tint(parts, tint, "Sneaker", PlayerProgress.Shoes.At(shoes).Now);
    }

    public void Show(int hat, int watchLook, int top, int pants, int shoes)
    {
        if (hoodie != null)
        {
            bool hood = top > 0 && !IsSoldier(top);
            if (hoodie.activeSelf != hood) hoodie.SetActive(hood);
            if (gorilla.activeSelf != HasGorilla(top)) gorilla.SetActive(HasGorilla(top));
            if (vest.activeSelf != IsSoldier(top)) vest.SetActive(IsSoldier(top));
            Switch(plainTorso, !hood);
            Switch(pockets, HasPockets(pants));
            Switch(stripes, HasStripes(pants));
            Switch(sneakers, shoes > 0);
            Switch(boots, shoes == 0);
        }
        tint ??= new MaterialPropertyBlock();
        for (int i = 0; i < hats.Length; i++)
        {
            bool on = hat == i + 1;
            if (hats[i].activeSelf != on) hats[i].SetActive(on);
        }
        if (watch == null) return;
        if (watch.activeSelf != watchLook > 0) watch.SetActive(watchLook > 0);
        if (watchLook == 0) return;
        watchParts ??= watch.GetComponentsInChildren<Renderer>(true);
        PaintWatch(watchParts, tint, PlayerProgress.Watch.At(watchLook).Now);
    }

    public static void PaintWatch(Renderer[] parts, MaterialPropertyBlock tint, Color color)
    {
        PlayerProgress.Tint(parts, tint, "WatchCase", color);
        PlayerProgress.Tint(parts, tint, "WatchBand", color * 0.3f);
    }

    // What the skins colour on the Stalker, the deer and Dr. Bob, and its own colour
    static readonly (string material, Color own, float share)[] Painted =
    {
        ("GhostDress", new Color(0.72f, 0.74f, 0.74f), 0.2f), ("Fur", new Color(0.11f, 0.066f, 0.038f), 0.07f), ("FurPale", new Color(0.24f, 0.18f, 0.12f), 0.13f), ("Coat", new Color(0.55f, 0.56f, 0.54f), 0.15f),
        ("ListenerSkin", new Color(0.33f, 0.285f, 0.25f), 0.12f), ("WalkerSkin", new Color(0.62f, 0.58f, 0.53f), 0.18f),
    };

    /// <summary>The first look of a monster is its own colour. The spider's picture is dark, so its colours are much brighter than the robot's paint.</summary>
    public static void PaintMonster(Renderer[] parts, MaterialPropertyBlock tint, int look)
    {
        Color color = PlayerProgress.Monster.At(look).Now;
        PlayerProgress.Tint(parts, tint, "Spider", look == 0 ? new Color(1.25f, 1.25f, 1.25f) : color);
        PlayerProgress.Tint(parts, tint, "SpiderPale", look == 0 ? new Color(0.25f, 0.17f, 0.1f) : color * 0.12f);
        PlayerProgress.Tint(parts, tint, "Blob", look == 0 ? new Color(0.075f, 0.022f, 0.115f) : color * 0.1f);
        PlayerProgress.Tint(parts, tint, "RobotPaint", look == 0 ? new Color(0.45f, 0.28f, 0.03f) : color * 0.12f);
        foreach (var (material, own, share) in Painted) PlayerProgress.Tint(parts, tint, material, look == 0 ? own : color * share);
    }
}
