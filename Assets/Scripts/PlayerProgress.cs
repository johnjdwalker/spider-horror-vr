using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>XP, levels 1 to 1000, and the looks they unlock. Saved on the headset.</summary>
public static class PlayerProgress
{
    public const int MaxLevel = 1000;

    public class Look
    {
        public readonly string Name;
        public readonly int Level;
        Color color;
        readonly bool rainbow;

        public Look(string name, int level, float r, float g, float b) { Name = name; Level = level; color = new Color(r, g, b); }
        public Look(string name, int level, float brightness)
        {
            Name = name;
            Level = level;
            rainbow = true;
            color = new Color(brightness, brightness, brightness);
        }

        public static Look InCamo(string name, int level)
        {
            var look = new Look(name, level, 1.5f, 1.5f, 1.5f);
            look.color.a = -1f;
            return look;
        }

        public bool FromCode => Level == CodeOnly;
        public bool Unlocked => PlayerMenu.IsOwner || (FromCode ? PlayerPrefs.GetInt("code." + Name, 0) == 1 : PlayerProgress.Level >= Level);
        /// <summary>Rainbow looks change all the time.</summary>
        public Color Now => rainbow ? Color.HSVToRGB(Time.time * 0.12f % 1f, 0.75f, 1f) * color : color;
    }

    public class Slot
    {
        public readonly string Name;
        public readonly Look[] Looks;
        readonly string lookKey; // asked for in every frame, so it is put together once
        /// <summary>These also have to be taken home from the cosmetics room.</summary>
        public readonly bool Shop;
        public Slot(string name, params Look[] looks) : this(name, false, looks) { }
        public Slot(string name, bool shop, params Look[] looks) { Name = name; lookKey = "look." + name; Shop = shop; Looks = looks; }

        string GotName(int look) => $"got.{Name}.{Looks[look].Name}";
        public bool Has(int look) => look == 0 || (Shop ? PlayerPrefs.GetInt(GotName(look), 0) == 1 : Looks[look].Unlocked);

        public void Get(int look)
        {
            PlayerPrefs.SetInt(GotName(look), 1);
            PlayerPrefs.Save();
        }

        public void Choose(int look)
        {
            PlayerPrefs.SetInt(lookKey, look);
            PlayerPrefs.Save();
        }

        public byte Chosen
        {
            get
            {
                int saved = Mathf.Clamp(PlayerPrefs.GetInt(lookKey, 0), 0, Looks.Length - 1);
                return (byte)(Has(saved) ? saved : 0);
            }
        }
        public Look Current => Looks[Chosen];
        public Look At(int index) => Looks[Mathf.Clamp(index, 0, Looks.Length - 1)];

        /// <summary>Moves on to the next look the player has unlocked.</summary>
        public void Next()
        {
            int next = Chosen;
            do next = (next + 1) % Looks.Length; while (!Has(next));
            Choose(next);
        }
    }

    /// <summary>Colours one material of a body, without changing anyone else's.</summary>
    static Texture2D camo;
    static Texture2D Camo => camo != null ? camo : camo = Resources.Load<Texture2D>("Camo");

    /// <summary>A colour whose alpha is below zero stands for camouflage.</summary>
    public static void Tint(Renderer[] body, MaterialPropertyBlock tint, string material, Color color)
    {
        foreach (Renderer part in body)
        {
            part.GetSharedMaterials(worn);
            for (int i = 0; i < worn.Count; i++)
            {
                if (worn[i] == null || NameOf(worn[i]) != material) continue;
                part.GetPropertyBlock(tint, i);
                tint.SetColor(BaseColor, color);
                if (color.a < 0f) tint.SetTexture(BaseMap, Camo);
                else if (tint.HasTexture(BaseMap)) tint.SetTexture(BaseMap, worn[i].GetTexture(BaseMap)); // it was camouflage before
                part.SetPropertyBlock(tint, i);
            }
        }
    }

    // This runs for every part of every body, so it must leave no garbage behind: asking a material for its name makes a new string each time.
    static readonly int BaseColor = Shader.PropertyToID("_BaseColor"), BaseMap = Shader.PropertyToID("_BaseMap");
    static readonly List<Material> worn = new List<Material>();
    static readonly Dictionary<Material, string> names = new Dictionary<Material, string>();

    static string NameOf(Material material)
    {
        if (!names.TryGetValue(material, out string name)) names[material] = name = material.name;
        return name;
    }

    const int CodeOnly = -1;

    // The first look of each slot is free. Glove and jacket colours tint the cloth, so they can go above 1.
    public static readonly Slot Beam = new Slot("Flashlight",
        new Look("Warm white", 1, 1f, 0.95f, 0.82f), new Look("Ice blue", 5, 0.6f, 0.82f, 1f),
        new Look("Toxic green", 25, 0.55f, 1f, 0.5f), new Look("Purple", 75, 0.78f, 0.5f, 1f),
        new Look("Blood moon", 200, 1f, 0.35f, 0.28f), new Look("Rainbow", 500, 1f),
        new Look("Spider hunter", CodeOnly, 1f, 0.62f, 0.2f));
    public static readonly Slot Gloves = new Slot("Gloves",
        new Look("Leather", 1, 1.35f, 1.35f, 1.35f), new Look("Blood red", 10, 2.6f, 0.35f, 0.3f),
        new Look("Bone white", 40, 4f, 4f, 4f), new Look("Toxic", 120, 1.2f, 4f, 0.8f),
        new Look("Gold", 300, 5f, 3.2f, 0.7f), new Look("Rainbow", 750, 4f),
        new Look("Ghost blue", CodeOnly, 1.6f, 3f, 5f));
    public static readonly Slot Jacket = new Slot("Jacket",
        new Look("Canvas", 1, 1.2f, 1.2f, 1.2f), new Look("Navy", 15, 0.4f, 0.6f, 1.5f),
        new Look("Hazard orange", 50, 2.4f, 0.95f, 0.25f), new Look("Blackout", 150, 0.22f, 0.22f, 0.24f),
        new Look("Royal purple", 400, 1.1f, 0.35f, 1.9f), new Look("Rainbow", 1000, 2.2f));
    // From the cosmetics room. The colours of a hat, a watch and a revolver are paint; those of a monster tint its picture.
    public static readonly Slot Hat = new Slot("Hat", true,
        new Look("No hat", 1, 1f, 1f, 1f), new Look("Party hat", 2, 0.75f, 0.12f, 0.5f), new Look("Hard hat", 8, 0.85f, 0.5f, 0.03f),
        new Look("Top hat", 20, 0.03f, 0.03f, 0.035f), new Look("Witch hat", 60, 0.13f, 0.035f, 0.2f), new Look("Crown", 150, 0.95f, 0.6f, 0.1f),
        new Look("Combat helmet", 32, 1f, 1f, 1f));
    public static readonly Slot Watch = new Slot("Watch", true,
        new Look("No watch", 1, 1f, 1f, 1f), new Look("Silver watch", 3, 0.6f, 0.6f, 0.62f), new Look("Gold watch", 30, 0.95f, 0.6f, 0.1f),
        new Look("Blood watch", 90, 0.6f, 0.02f, 0.02f), new Look("Toxic watch", 180, 0.2f, 0.95f, 0.15f), new Look("Rainbow watch", 450, 1f));
    public static readonly Slot Gun = new Slot("Revolver", true,
        new Look("Steel", 1, 0.2f, 0.21f, 0.23f), new Look("Golden gun", 12, 0.95f, 0.6f, 0.1f), new Look("Blood gun", 45, 0.5f, 0.015f, 0.015f),
        new Look("Bone gun", 80, 0.75f, 0.7f, 0.58f), new Look("Toxic gun", 160, 0.15f, 0.8f, 0.12f), new Look("Rainbow gun", 600, 1f));
    public static readonly Slot Monster = new Slot("Monster skin", true,
        new Look("Normal", 1, 1f, 1f, 1f), new Look("Bone white", 6, 5f, 5f, 4.8f), new Look("Blood", 35, 5f, 0.45f, 0.4f),
        new Look("Toxic", 100, 1.2f, 5.5f, 0.8f), new Look("Solid gold", 250, 6.5f, 4f, 0.7f), new Look("Rainbow", 800, 6f));
    // A hoodie's colour goes over the sleeves too. Hoodies and pants tint the cloth, sneakers are painted.
    public static readonly Slot Hoodie = new Slot("Hoodie", true,
        new Look("No hoodie", 1, 1f, 1f, 1f), new Look("Gray hoodie", 4, 2.4f, 2.4f, 2.8f), new Look("Red hoodie", 18, 3f, 0.35f, 0.35f),
        new Look("Pink hoodie", 55, 4.2f, 1.2f, 3f), new Look("Toxic hoodie", 130, 0.8f, 3.6f, 0.5f), new Look("Rainbow hoodie", 550, 3.4f),
        new Look("Green gorilla hoodie", 9, 0.75f, 0.75f, 0.85f), Look.InCamo("Soldier jacket", 28));
    public static readonly Slot Pants = new Slot("Pants", true,
        new Look("Blue jeans", 1, 1.3f, 1.3f, 1.3f), new Look("Black jeans", 5, 0.4f, 0.4f, 0.45f), new Look("Cargo pants", 22, 2.6f, 1.9f, 0.7f),
        new Look("Red track pants", 65, 4f, 0.35f, 0.25f), new Look("Toxic track pants", 140, 1.2f, 4f, 0.4f), new Look("Rainbow pants", 650, 4f), Look.InCamo("Soldier pants", 24));
    public static readonly Slot Shoes = new Slot("Shoes", true,
        new Look("Boots", 1, 1f, 1f, 1f), new Look("White sneakers", 6, 0.75f, 0.75f, 0.74f), new Look("Black sneakers", 16, 0.03f, 0.03f, 0.035f),
        new Look("Red sneakers", 48, 0.6f, 0.02f, 0.02f), new Look("Gold sneakers", 110, 0.95f, 0.6f, 0.1f), new Look("Rainbow sneakers", 350, 0.9f));
    public static readonly Slot Pet = new Slot("Pet", true,
        new Look("No pet", 1, 1f, 1f, 1f), new Look("Purple monkey", 1, 0.485f, 0.43f, 0.53f), new Look("Snow monkey", 14, 0.82f, 0.82f, 0.86f),
        new Look("Golden monkey", 70, 0.75f, 0.42f, 0.06f), new Look("Toxic monkey", 170, 0.12f, 0.6f, 0.08f), new Look("Rainbow monkey", 400, 0.8f));
    /// <summary>What the cosmetics room has.</summary>
    public static readonly Slot[] Shop = { Hat, Watch, Gun, Monster, Hoodie, Pants, Shoes, Pet };
    public static readonly Slot[] Slots = { Beam, Gloves, Jacket, Hoodie, Pants, Shoes, Hat, Watch, Gun, Monster, Pet };

    /// <summary>The colour of the sleeves and the hood: the hoodie's if there is one, or the jacket's.</summary>
    public static Color Cloth(int jacket, int hoodie) => hoodie > 0 ? Hoodie.At(hoodie).Now : Jacket.At(jacket).Now;

    static readonly Dictionary<string, Look> Codes = new Dictionary<string, Look> { ["1031"] = Beam.Looks.Last(), ["8888"] = Gloves.Looks.Last() };

    static int Xp => PlayerPrefs.GetInt("xp", 0);

    public static int Level
    {
        get
        {
            if (PlayerMenu.IsOwner) return MaxLevel;
            int level = 1;
            while (level < MaxLevel && Xp >= XpToReach(level + 1)) level++;
            return level;
        }
    }

    /// <summary>The total XP a level takes. The first levels come quickly: one escape is worth about five.</summary>
    static int XpToReach(int level) => 40 * (level - 1) + (level - 1) * (level - 1) / 10;

    public static string LevelText => Level >= MaxLevel ? $"LEVEL {MaxLevel}  MAX" : $"LEVEL {Level}   {XpToReach(Level + 1) - Xp} XP to go";

    /// <summary>For the leaderboard: the XP earned in this server, also by someone who has every level.</summary>
    public static int Score { get; set; }

    /// <summary>Adds XP and returns a line to show the player, naming any new level and look.</summary>
    public static string Award(int amount)
    {
        Score += amount;
        int before = Level;
        if (before >= MaxLevel) return "";
        PlayerPrefs.SetInt("xp", Xp + amount);
        PlayerPrefs.Save();
        int now = Level;
        string line = $"+{amount} XP";
        if (now > before) line += $"\nLEVEL {now}";
        foreach (Slot slot in Slots)
            foreach (Look look in slot.Looks)
                if (!look.FromCode && look.Level > before && look.Level <= now) line += slot.Shop ? $"\nIn the cosmetics room: {look.Name}" : $"\nUnlocked: {look.Name} {slot.Name.ToLower()}";
        return line;
    }

    /// <summary>Tries a code the player typed in and says what happened.</summary>
    public static string Redeem(string code)
    {
        if (!Codes.TryGetValue(code, out Look look)) return "That code does nothing";
        if (look.Unlocked) return $"You already have {look.Name}";
        PlayerPrefs.SetInt("code." + look.Name, 1);
        PlayerPrefs.Save();
        return $"Unlocked: {look.Name}";
    }

    public static string NextUnlock()
    {
        Look next = Slots.SelectMany(slot => slot.Looks).Where(look => !look.FromCode && !look.Unlocked).OrderBy(look => look.Level).FirstOrDefault();
        return next == null ? "Everything unlocked" : $"Next: {next.Name} at level {next.Level}";
    }
}
