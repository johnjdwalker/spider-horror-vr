using System.Collections.Generic;
using UnityEngine;

/// <summary>Three things to wear on three stands. The player gets to keep the one they choose.</summary>
public class Prizes : MonoBehaviour
{
    const int XpInstead = 150;

    [SerializeField] HorrorGame game;
    [SerializeField] HandButton[] buttons = new HandButton[0];
    [SerializeField] TextMesh[] signs;
    [Tooltip("What turns round goes here.")]
    [SerializeField] Transform[] places;
    [SerializeField] GameObject[] stands = new GameObject[0];

    readonly PlayerProgress.Slot[] slots = new PlayerProgress.Slot[3];
    readonly int[] looks = new int[3];
    readonly Renderer[][] parts = new Renderer[3][];
    MaterialPropertyBlock tint;
    AudioSource sound;
    AudioClip chime;

    /// <summary>They have not chosen yet.</summary>
    public bool Open { get; private set; }
    public string State => Open ? string.Join(", ", System.Array.ConvertAll(new[] { 0, 1, 2 }, i => slots[i] == null ? "-" : slots[i].Looks[looks[i]].Name)) : "closed";

    void Awake()
    {
        tint = new MaterialPropertyBlock();
        sound = gameObject.AddComponent<AudioSource>();
        chime = ProceduralSounds.Chime();
        for (int i = 0; i < buttons.Length; i++)
        {
            int which = i;
            buttons[i].Pressed += () => Pick(which);
        }
        foreach (GameObject stand in stands) stand.SetActive(false);
    }

    /// <summary>Puts out three things the player doesn't have, whatever their level is.</summary>
    public void Offer()
    {
        Clear();
        var left = new List<(PlayerProgress.Slot slot, int look)>();
        foreach (PlayerProgress.Slot slot in PlayerProgress.Shop)
            for (int look = 1; look < slot.Looks.Length; look++)
                if (!slot.Has(look)) left.Add((slot, look));
        for (int i = 0; i < 3 && left.Count > 0; i++)
        {
            int n = Random.Range(0, left.Count);
            (slots[i], looks[i]) = left[n];
            left.RemoveAt(n);
            stands[i].SetActive(true);
            signs[i].text = $"{slots[i].Looks[looks[i]].Name.ToUpper()}\n<size=44>{slots[i].Name.ToLower()}</size>";
            CosmeticItem item = CosmeticItem.OnShow(slots[i], looks[i]);
            if (item == null) continue;
            Transform figure = Instantiate(item.Figure, places[i]);
            figure.gameObject.SetActive(true); // hidden while nobody is near it
            figure.gameObject.SetActive(true);
            figure.localPosition = Vector3.zero;
            parts[i] = figure.GetComponentsInChildren<Renderer>(true);
            Open = true;
        }
        if (Open) return;
        game.Tell($"You have every cosmetic already\n{PlayerProgress.Award(XpInstead)}");
    }

    public void Pick(int i)
    {
        if (!Open || slots[i] == null) return;
        PlayerProgress.Look look = slots[i].Looks[looks[i]];
        slots[i].Get(looks[i]);
        slots[i].Choose(looks[i]);
        sound.PlayOneShot(chime);
        game.Tell($"YOU GOT {look.Name.ToUpper()}\nYou are wearing it now");
        Open = false;
        for (int k = 0; k < 3; k++)
        {
            if (k != i) stands[k].SetActive(false);
            else signs[k].text = $"{look.Name.ToUpper()}\n<size=44>yours</size>";
        }
    }

    /// <summary>The next race starts. Someone who didn't choose gets one of the three.</summary>
    public void Close()
    {
        if (Open) for (int i = 0; i < 3 && Open; i++) if (slots[i] != null) Pick(i);
        Clear();
    }

    void Clear()
    {
        Open = false;
        for (int i = 0; i < 3; i++)
        {
            slots[i] = null;
            parts[i] = null;
            foreach (Transform old in places[i]) Destroy(old.gameObject);
            stands[i].SetActive(false);
        }
    }

    void Update()
    {
        for (int i = 0; i < 3; i++)
        {
            if (parts[i] == null) continue;
            places[i].Rotate(0f, 25f * Time.deltaTime, 0f);
            CosmeticItem.Paint(parts[i], tint, slots[i], looks[i]);
        }
    }
}
