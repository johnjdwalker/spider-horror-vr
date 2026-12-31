using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>What hangs off the hospital's starting room: the cosmetics room, the player's locker, the lever with the game modes behind the wall, and the sign.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly string[] HatModels = { "HatParty", "HatHard", "HatTop", "HatWitch", "HatCrown", "HelmetHat" };

    static GameObject Block(string name, string material, Transform parent, Vector3 low, Vector3 high, bool collides = true)
    {
        var mesh = new MeshBuilder();
        mesh.Box(low, high);
        GameObject part = MakeSolid(name, mesh, material, Vector3.zero, false, collides);
        part.transform.SetParent(parent, false);
        return part;
    }

    /// <summary>Letters on a wall. They read the right way for someone who looks along `facing`.</summary>
    static TextMesh WallText(string words, Transform parent, Vector3 at, Vector3 facing, float scale, Color color)
    {
        TextMesh text = MakeText("Sign", parent, scale);
        text.transform.localPosition = at;
        text.transform.localRotation = Quaternion.LookRotation(facing);
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.text = words;
        text.color = color;
        Assign(text.gameObject.AddComponent<SolidText>(), ("look", materials["SignText"]));
        return text;
    }

    static HandButton MakeButton(GameObject on, bool touch, float reach)
    {
        on.AddComponent<XRSimpleInteractable>();
        var button = on.AddComponent<HandButton>();
        var data = new SerializedObject(button);
        data.FindProperty("touch").boolValue = touch;
        data.FindProperty("reach").floatValue = reach;
        data.ApplyModifiedPropertiesWithoutUndo();
        return button;
    }

    static void BuildStartExtras()
    {
        Color pale = new Color(0.95f, 0.9f, 0.8f);
        // Above the way out, beside the screen that says the exit is locked
        Block("Sign Board", "Plastic", level, new Vector3(0.85f, 2.5f, -24.26f), new Vector3(4.15f, 3.3f, -24.2f), false);
        WallText("PRESS X TO OPEN THE MENU\n<size=46>Press B to turn your flashlight off and on</size>\n<size=36>The menu also has an arachnophobia mode</size>", level, new Vector3(2.5f, 2.9f, -24.275f), Vector3.forward, 0.028f, pale);

        BuildCosmeticsRoom(pale);
        BuildLocker(pale);
        BuildModeRoom(pale);
    }

    // ---------- The cosmetics room, through the little door next to the lockers ----------

    static void BuildCosmeticsRoom(Color pale)
    {
        WallAlongX(-45f, -2f, 7f, "Plaster");
        WallAlongZ(-2f, -45f, -34f, "Plaster");
        WallAlongZ(7f, -45f, -34f, "Plaster");
        Slab(-2f, 7f, -45f, -34f, "OfficeCarpet", true);
        Block("Sign Board", "Plastic", level, new Vector3(-1.1f, 2.2f, -33.8f), new Vector3(0.4f, 2.55f, -33.76f), false);
        WallText("COSMETICS", level, new Vector3(-0.35f, 2.375f, -33.745f), Vector3.back, 0.03f, pale);

        FurnishRoom("Cosmetics Room", new Vector3(-2f, 0f, -45f), new Vector3(7f, Height, -34f), () =>
        {
            CeilingLamp(new Vector3(0.4f, 0f, -38f), true);
            CeilingLamp(new Vector3(4.6f, 0f, -38f), true);
            MakeLight("Cosmetics Light", LightType.Point, new Color(1f, 0.93f, 0.82f), 9f, 9f, level, new Vector3(1.2f, 2.7f, -39.6f));
            MakeLight("Cosmetics Light", LightType.Point, new Color(1f, 0.93f, 0.82f), 9f, 9f, level, new Vector3(3.6f, 2.7f, -36.2f));
            CeilingLamp(new Vector3(2.5f, 0f, -42.6f), true);
            MakeLight("Cosmetics Light", LightType.Point, new Color(1f, 0.93f, 0.82f), 9f, 9f, level, new Vector3(2.5f, 2.7f, -42.8f));
        });

        var shop = new GameObject("Cosmetics").transform;
        shop.SetParent(level);
        for (int i = 0; i < 5; i++)
        {
            OnShow(shop, 0, i + 1, new Vector3(-1.05f + i * 0.86f, 0f, -44.3f), 0f);
            OnShow(shop, 2, i + 1, new Vector3(3.15f + i * 0.86f, 0f, -44.3f), 0f);
            OnShow(shop, 1, i + 1, new Vector3(6.35f, 0f, -39.9f + i * 0.98f), 270f);
            OnShow(shop, 3, i + 1, new Vector3(-1.35f, 0f, -39.9f + i * 0.98f), 90f);
            // Clothes back to back in the middle, and shoes along the wall by the door
            OnShow(shop, 4, i + 1, new Vector3(1.15f + i * 0.85f, 0f, -38.3f), 180f);
            OnShow(shop, 5, i + 1, new Vector3(1.15f + i * 0.85f, 0f, -37.6f), 0f);
            OnShow(shop, 6, i + 1, new Vector3(2f + i * 0.86f, 0f, -34.7f), 180f);
            OnShow(shop, 7, i + 1, new Vector3(1.15f + i * 0.85f, 0f, -41.1f), 0f);
        }
        // The new clothes, behind the pets
        OnShow(shop, 4, 6, new Vector3(1.4f, 0f, -41.8f), 180f);
        OnShow(shop, 4, 7, new Vector3(2.35f, 0f, -41.8f), 180f);
        OnShow(shop, 5, 6, new Vector3(3.3f, 0f, -41.8f), 180f);
        OnShow(shop, 0, 6, new Vector3(4.25f, 0f, -41.8f), 180f);
        WallText("NEW CLOTHES", level, new Vector3(2.85f, 2.47f, -41.485f), Vector3.forward, 0.036f, pale);
        Block("Partition", "PlatformGray", level, new Vector3(0.75f, 0f, -41.48f), new Vector3(4.95f, 2.3f, -41.42f));
        Block("Sign Board", "Plastic", level, new Vector3(1.9f, 2.3f, -41.48f), new Vector3(3.8f, 2.62f, -41.42f), false);
        WallText("PETS", level, new Vector3(2.85f, 2.47f, -41.415f), Vector3.back, 0.036f, pale);
        Block("Partition", "PlatformGray", level, new Vector3(0.75f, 0f, -37.98f), new Vector3(4.95f, 2.3f, -37.92f));
        Block("Sign Board", "Plastic", level, new Vector3(1.9f, 2.3f, -37.98f), new Vector3(3.8f, 2.62f, -37.92f), false);
        WallText("HOODIES", level, new Vector3(2.85f, 2.47f, -37.985f), Vector3.forward, 0.036f, pale);
        WallText("PANTS", level, new Vector3(2.85f, 2.47f, -37.915f), Vector3.back, 0.036f, pale);
        WallText("SNEAKERS", level, new Vector3(3.7f, 2.4f, -34.22f), Vector3.forward, 0.04f, pale);
        WallText("HATS", level, new Vector3(0.7f, 2.45f, -44.78f), Vector3.back, 0.04f, pale);
        WallText("REVOLVERS\n<size=36>for Russian roulette</size>", level, new Vector3(4.9f, 2.4f, -44.78f), Vector3.back, 0.04f, pale);
        WallText("WATCHES", level, new Vector3(6.78f, 2.45f, -37.9f), Vector3.right, 0.04f, pale);
        WallText("MONSTER SKINS\n<size=36>for Be the Monster</size>", level, new Vector3(-1.78f, 2.4f, -37.9f), Vector3.left, 0.04f, pale);
    }

    /// <summary>A stand with one thing on it. Its front is along z, turned by yaw.</summary>
    static void OnShow(Transform shop, int slot, int look, Vector3 at, float yaw)
    {
        Transform stand = new GameObject($"Show {slot} {look}").transform;
        stand.SetParent(shop, false);
        stand.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        Block("Stand", "PlatformGray", stand, new Vector3(-0.27f, 0f, -0.27f), new Vector3(0.27f, 1f, 0.27f));
        GameObject face = Block("Get", "PlatformGray", stand, new Vector3(-0.17f, 0.76f, 0.27f), new Vector3(0.17f, 0.9f, 0.31f), false);
        face.AddComponent<BoxCollider>();
        Color white = new Color(1f, 1f, 1f);
        TextMesh word = WallText("GET", stand, new Vector3(0f, 0.83f, 0.314f), Vector3.back, 0.0125f, white);
        TextMesh sign = WallText("", stand, new Vector3(0f, 1.74f, 0f), Vector3.back, 0.0095f, white);
        Transform figure = MakeFigure(stand, slot, look, new Vector3(0f, 1.24f, 0f), 1f);
        Finish(stand.gameObject, slot, look, false, figure, sign, word, MakeButton(face, true, 2.5f), face.GetComponent<Renderer>());
    }

    /// <summary>A thing to look at, about 25 cm big, that turns around its middle.</summary>
    static Transform MakeFigure(Transform parent, int slot, int look, Vector3 at, float size)
    {
        Transform figure = MakePoint("Figure", parent, at);
        figure.localScale = Vector3.one * size;
        if (slot == 0) MakeModel(HatModels[look - 1], figure).transform.localPosition = new Vector3(0f, -0.24f, 0.07f); // made to sit on a head
        else if (slot == 1)
        {
            Transform watch = MakeModel("Watch", figure).transform;
            watch.localScale = Vector3.one * 2.4f;
            watch.localRotation = Quaternion.Euler(50f, 0f, 0f);
        }
        else if (slot == 2)
        {
            Transform gun = MakeModel("RevolverSmall", figure).transform;
            gun.localScale = Vector3.one * 1.1f;
            gun.localPosition = new Vector3(0f, 0.02f, -0.08f);
        }
        else if (slot == 4)
        {
            Transform top = MakePoint("Top", figure, new Vector3(0f, -0.07f, 0f));
            top.localScale = Vector3.one * 0.36f;
            MakeModel(Outfit.IsSoldier(look) ? "PlayerTorso" : "Hoodie", top);
            if (Outfit.IsSoldier(look)) MakeModel("SoldierVest", top);
            if (Outfit.HasGorilla(look)) MakeModel("GorillaPrint", top);
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 shoulder = new Vector3(0.2f * s, 0.43f, -0.012f), down = new Vector3(0.28f * s, -1f, 0.05f).normalized;
                foreach (var (model, along) in new[] { ("PlayerUpperArm", 0f), ("PlayerForearm", 0.29f) })
                    MakeModel(model, top).transform.SetLocalPositionAndRotation(shoulder + down * along, Quaternion.LookRotation(down, Vector3.forward));
            }
        }
        else if (slot == 5)
        {
            Transform both = MakePoint("Pants", figure, new Vector3(0f, 0.115f, 0f));
            both.localScale = Vector3.one * 0.29f;
            foreach (float s in new[] { -1f, 1f })
            {
                Vector3 hip = new Vector3(0.1f * s, 0f, 0f), down = new Vector3(0.05f * s, -1f, 0f).normalized;
                Transform thigh = MakeModel("PlayerThigh", both).transform, shin = MakeModel("PlayerShin", both).transform;
                thigh.SetLocalPositionAndRotation(hip, Quaternion.LookRotation(down, Vector3.forward));
                shin.SetLocalPositionAndRotation(hip + down * 0.44f, thigh.localRotation);
                if (Outfit.HasPockets(look)) OnSide("PantsPocket", thigh, s);
                if (Outfit.HasStripes(look))
                {
                    OnSide("StripeThigh", thigh, s);
                    OnSide("StripeShin", shin, s);
                }
            }
        }
        else if (slot == 6)
        {
            foreach (float s in new[] { -1f, 1f })
            {
                Transform shoe = MakeModel("Sneaker", figure).transform;
                shoe.localScale = Vector3.one * 0.85f;
                shoe.localPosition = new Vector3(0.06f * s, 0f, -0.05f);
            }
        }
        else if (slot == 7)
        {
            Transform monkey = MakePoint("Monkey", figure, new Vector3(0f, -0.23f, 0f));
            MakeMonkey(monkey);
            monkey.localScale = Vector3.one * 1.2f;
        }
        else
        {
            Transform spider = new GameObject("Spider").transform;
            spider.SetParent(figure, false);
            MakeSpiderBody(spider);
            spider.localPosition = new Vector3(0f, -0.23f, 0f);
            spider.localScale = Vector3.one * 0.24f;
        }
        return figure;
    }

    static void Finish(GameObject stand, int slot, int look, bool inLocker, Transform figure, TextMesh sign, TextMesh word, HandButton button, Renderer face)
    {
        var item = stand.AddComponent<CosmeticItem>();
        Assign(item, ("figure", figure), ("sign", sign), ("buttonText", word), ("button", button), ("buttonFace", face), ("game", game));
        var data = new SerializedObject(item);
        data.FindProperty("slot").intValue = slot;
        data.FindProperty("look").intValue = look;
        data.FindProperty("inLocker").boolValue = inLocker;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    // ---------- The player's own locker ----------

    static void BuildLocker(Color pale)
    {
        const float w = 0.8f, d = 0.56f, h = 2.3f;
        Transform locker = new GameObject("My Locker").transform;
        locker.SetParent(level);
        locker.SetPositionAndRotation(new Vector3(-1.79f, 0f, -28.3f), Quaternion.Euler(0f, 90f, 0f)); // its front looks into the room
        Block("Back", "DeskMetal", locker, new Vector3(-w, 0f, 0f), new Vector3(w, h, 0.03f));
        Block("Side", "DeskMetal", locker, new Vector3(-w, 0f, 0.03f), new Vector3(-w + 0.03f, h, d));
        Block("Side", "DeskMetal", locker, new Vector3(w - 0.03f, 0f, 0.03f), new Vector3(w, h, d));
        Block("Top", "DeskMetal", locker, new Vector3(-w + 0.03f, h - 0.03f, 0.03f), new Vector3(w - 0.03f, h, d));
        Block("Bottom", "DeskMetal", locker, new Vector3(-w + 0.03f, 0f, 0.03f), new Vector3(w - 0.03f, 0.08f, d));

        Transform inside = new GameObject("Inside").transform;
        inside.SetParent(locker, false);
        float[] shelf = { 2f, 1.74f, 1.5f, 1.25f, 0.96f, 0.68f, 0.43f, 0.12f }, sizes = { 0.52f, 0.62f, 0.6f, 0.55f, 0.68f, 0.65f, 0.6f, 0.62f };
        MakeLight("Locker Light", LightType.Point, new Color(1f, 0.93f, 0.8f), 1.9f, 2.8f, inside, new Vector3(0f, 1.25f, 0.85f));
        for (int slot = 0; slot < shelf.Length; slot++)
        {
            Block("Shelf", "Metal", inside, new Vector3(-w + 0.03f, shelf[slot] - 0.02f, 0.03f), new Vector3(w - 0.03f, shelf[slot], d - 0.09f), false);
            int count = PlayerProgress.Shop[slot].Looks.Length - 1;
            float step = Mathf.Min(0.29f, 1.46f / count), size = sizes[slot] * Mathf.Min(1f, step / 0.25f);
            for (int i = 0; i < count; i++)
            {
                var place = new GameObject($"Mine {slot} {i + 1}");
                place.transform.SetParent(inside, false);
                place.transform.localPosition = new Vector3(((count - 1) / 2f - i) * step, shelf[slot], 0.25f); // left to right for who looks in
                var box = place.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 0.11f, 0f);
                box.size = new Vector3(step - 0.03f, 0.22f, 0.3f);
                Transform figure = MakeFigure(place.transform, slot, i + 1, new Vector3(0f, 0.23f * size + 0.01f, 0f), size);
                TextMesh sign = WallText("", place.transform, new Vector3(0f, -0.035f, 0.225f), Vector3.back, 0.0058f * Mathf.Min(1f, step / 0.27f), Color.white);
                Finish(place, slot, i + 1, true, figure, sign, null, MakeButton(place, false, 2f), null);
            }
        }

        var buttons = new List<Object>();
        var doors = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            Transform hinge = MakePoint("Door", locker, new Vector3(s * w, 0f, d));
            float near = s > 0 ? -w + 0.004f : 0f, far = s > 0 ? 0f : w - 0.004f;
            GameObject door = Block("Panel", "DeskMetal", hinge, new Vector3(near, 0.02f, 0f), new Vector3(far, h - 0.02f, 0.028f), false);
            door.AddComponent<BoxCollider>();
            float grip = s > 0 ? -w + 0.08f : w - 0.08f;
            Block("Handle", "Metal", hinge, new Vector3(grip - 0.012f, 0.9f, 0.028f), new Vector3(grip + 0.012f, 1.1f, 0.06f), false);
            for (int i = 0; i < 4; i++)
                Block("Vent", "Hollow", hinge, new Vector3((near + far) / 2f - 0.2f, 1.52f + i * 0.06f, 0.028f), new Vector3((near + far) / 2f + 0.2f, 1.54f + i * 0.06f, 0.031f), false);
            buttons.Add(MakeButton(door, false, 2.2f));
            doors.Add(hinge);
        }
        Block("Sign Board", "Plastic", locker, new Vector3(-0.62f, h + 0.05f, 0.05f), new Vector3(0.62f, h + 0.42f, 0.09f), false);
        WallText("MY LOCKER\n<size=42>Squeeze grip on it to open</size>", locker, new Vector3(0f, h + 0.235f, 0.095f), Vector3.back, 0.019f, pale);

        var open = locker.gameObject.AddComponent<SwingOpen>();
        AssignList(open, "buttons", buttons);
        AssignList(open, "parts", doors);
        Swing(open, false, 0.7f, new[] { new Vector3(0f, -112f, 0f), new Vector3(0f, 112f, 0f) }, new Vector3[2]);
        Assign(open, ("inside", inside.gameObject));

        // A head beside it shows the hat that is on.
        Transform bust = new GameObject("Hat Stand").transform;
        bust.SetParent(level);
        bust.SetPositionAndRotation(new Vector3(-1.45f, 0f, -26.85f), Quaternion.Euler(0f, 90f, 0f));
        Block("Post", "PlatformGray", bust, new Vector3(-0.16f, 0f, -0.16f), new Vector3(0.16f, 1.27f, 0.16f));
        Transform head = MakeModel("PlayerHead", bust).transform;
        head.localPosition = new Vector3(0f, 1.52f, 0.02f);
        AddOutfit(bust.gameObject, head, null, true);
    }

    static void Swing(SwingOpen open, bool shared, float seconds, Vector3[] turns, Vector3[] moves)
    {
        var data = new SerializedObject(open);
        foreach (var (field, values) in new[] { ("turns", turns), ("moves", moves) })
        {
            SerializedProperty list = data.FindProperty(field);
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).vector3Value = values[i];
        }
        data.FindProperty("shared").boolValue = shared;
        data.FindProperty("seconds").floatValue = seconds;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>Something on the outside of a leg. It is made for the right one.</summary>
    static GameObject OnSide(string model, Transform leg, float side)
    {
        GameObject part = MakeModel(model, leg);
        part.transform.localScale = new Vector3(side, 1f, 1f);
        return part;
    }

    /// <summary>Hats for a head and a watch for a left forearm. Either can be left out.</summary>
    static Outfit AddOutfit(GameObject on, Transform head, Transform forearm, bool mine, Transform body = null)
    {
        var outfit = on.AddComponent<Outfit>();
        var hats = new List<Object>();
        if (head != null)
            foreach (string model in HatModels)
            {
                GameObject hat = MakeModel(model, head);
                hat.SetActive(false);
                hats.Add(hat);
            }
        AssignList(outfit, "hats", hats);
        if (forearm != null)
        {
            GameObject watch = MakeModel("Watch", forearm);
            watch.transform.localPosition = new Vector3(0f, 0f, 0.185f);
            watch.SetActive(false);
            Assign(outfit, ("watch", watch));
        }
        if (body != null)
        {
            Transform torso = FindPart(body, "PlayerTorso");
            AssignList(outfit, "plainTorso", torso.GetComponentsInChildren<Renderer>());
            GameObject hoodie = MakeModel("Hoodie", torso);
            hoodie.SetActive(false);
            GameObject gorilla = MakeModel("GorillaPrint", torso), vest = MakeModel("SoldierVest", torso);
            gorilla.SetActive(false);
            vest.SetActive(false);
            Assign(outfit, ("hoodie", hoodie), ("gorilla", gorilla), ("vest", vest));
            var lists = new Dictionary<string, List<Object>> { ["boots"] = new List<Object>(), ["pockets"] = new List<Object>(), ["stripes"] = new List<Object>(), ["sneakers"] = new List<Object>() };
            void Hide(string list, GameObject part)
            {
                part.SetActive(false);
                lists[list].Add(part);
            }
            foreach (float s in new[] { -1f, 1f })
            {
                string side = s < 0f ? "Left" : "Right";
                Transform thigh = FindPart(body, $"{side} Thigh"), boot = FindPart(body, $"{side} Boot");
                lists["boots"].AddRange(boot.GetComponentsInChildren<Renderer>());
                Hide("sneakers", MakeModel("Sneaker", boot));
                Hide("pockets", OnSide("PantsPocket", thigh, s));
                Hide("stripes", OnSide("StripeThigh", thigh, s));
                Hide("stripes", OnSide("StripeShin", FindPart(body, $"{side} Shin"), s));
            }
            foreach (var list in lists) AssignList(outfit, list.Key, list.Value);
        }
        var data = new SerializedObject(outfit);
        data.FindProperty("mine").boolValue = mine;
        data.ApplyModifiedPropertiesWithoutUndo();
        return outfit;
    }

    // ---------- The lever, and the game modes behind the wall ----------

    static SwingOpen modeWall;

    static void BuildModeRoom(Color pale)
    {
        WallAlongX(-34f, 7f, 19f, "Concrete");
        WallAlongX(-28.4f, 7f, 19f, "Concrete");
        WallAlongZ(19f, -34f, -28.4f, "Concrete");
        Slab(7f, 19f, -34f, -28.4f, "DiamondPlate", false);
        var above = new MeshBuilder();
        above.Box(new Vector3(7f, Height, -34f), new Vector3(19f, Height + 0.2f, -28.4f));
        MakeSolid("Ceiling", above, "CeilingTile", Vector3.zero, true);

        // The same plaster as the wall around it, so it only shows once it moves
        GameObject wall = Block("Secret Wall", "Plaster", level, new Vector3(6.8f, 0f, -30.9f), new Vector3(7.2f, 2.4f, -29.1f));

        Transform plate = new GameObject("Lever").transform;
        plate.SetParent(level);
        plate.SetPositionAndRotation(new Vector3(6.8f, 1.15f, -28.2f), Quaternion.Euler(0f, 270f, 0f));
        Block("Plate", "Metal", plate, new Vector3(-0.11f, -0.2f, 0f), new Vector3(0.11f, 0.2f, 0.03f), false);
        Block("Slot", "Hollow", plate, new Vector3(-0.02f, -0.15f, 0.03f), new Vector3(0.02f, 0.15f, 0.032f), false);
        Transform arm = MakePoint("Arm", plate, new Vector3(0f, 0f, 0.02f));
        arm.localRotation = Quaternion.Euler(-48f, 0f, 0f); // up
        var rod = new MeshBuilder();
        Tube(rod, Vector3.zero, new Vector3(0f, 0f, 0.27f), 0.013f, 0.013f, 10);
        GameObject stick = MakeSolid("Rod", rod, "Metal", Vector3.zero, false, false);
        stick.transform.SetParent(arm, false);
        var knob = new MeshBuilder();
        Tube(knob, new Vector3(0f, 0f, 0.25f), new Vector3(0f, 0f, 0.29f), 0.03f, 0.04f, 14);
        Tube(knob, new Vector3(0f, 0f, 0.29f), new Vector3(0f, 0f, 0.34f), 0.04f, 0.022f, 14);
        GameObject red = MakeSolid("Knob", knob, "DeerEye", Vector3.zero, false, false);
        red.transform.SetParent(arm, false);
        var hold = new GameObject("Hold");
        hold.transform.SetParent(plate, false);
        var box = hold.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 0f, 0.14f);
        box.size = new Vector3(0.26f, 0.62f, 0.32f);
        WallText("GAME MODES\n<size=42>Grip the lever</size>", plate, new Vector3(0f, 0.36f, 0.012f), Vector3.back, 0.013f, new Color(0.08f, 0.02f, 0.02f));

        modeWall = plate.gameObject.AddComponent<SwingOpen>();
        AssignList(modeWall, "buttons", new Object[] { MakeButton(hold, false, 2.2f) });
        AssignList(modeWall, "parts", new Object[] { arm, wall.transform });
        Swing(modeWall, true, 1.6f, new[] { new Vector3(96f, 0f, 0f), Vector3.zero }, new[] { Vector3.zero, Vector3.down * 2.38f });

        ModeDoor("RUSSIAN ROULETTE", Coop.Kind.Roulette, new Vector3(18.45f, 0f, -29.85f), 0f, "LiquidGreen", new Color(0.3f, 1f, 0.4f), pale);
        ModeDoor("BE THE MONSTER", Coop.Kind.Monsters, new Vector3(18.45f, 0f, -32.55f), 0f, "DeerEye", new Color(1f, 0.18f, 0.1f), pale);
        ModeDoor("SANDBOX", Coop.Kind.Sandbox, new Vector3(9.3f, 0f, -33.45f), 90f, "PadBlue", new Color(0.35f, 0.6f, 1f), pale);
        ModeDoor("SIMON SAYS", Coop.Kind.SimonSays, new Vector3(12.3f, 0f, -33.45f), 90f, "PadYellow", new Color(1f, 0.8f, 0.25f), pale);
        ModeDoor("RACING", Coop.Kind.Racing, new Vector3(15.3f, 0f, -33.45f), 90f, "Lamp", new Color(1f, 0.95f, 0.85f), pale);
        ModeDoor("NIGHT GUARD", Coop.Kind.NightGuard, new Vector3(12.3f, 0f, -28.95f), 270f, "LiquidPink", new Color(1f, 0.3f, 0.65f), pale);
        ModeDoor("SURVIVAL", Coop.Kind.Survival, new Vector3(15.3f, 0f, -28.95f), 270f, "Lamp", new Color(1f, 0.6f, 0.3f), pale);
        const string how = "Walk in to join a lobby, or make your own\n<size=48>To play alone, press X and pick Game modes</size>";
        WallText(how, level, new Vector3(18.78f, 3.05f, -31.2f), Vector3.right, 0.02f, pale);
        WallText(how, level, new Vector3(12.3f, 3.05f, -33.78f), Vector3.back, 0.022f, pale);
        foreach (float x in new[] { 9.4f, 15.2f }) MakeLight("Mode Room Light", LightType.Point, new Color(1f, 0.85f, 0.65f), 4f, 8f, level, new Vector3(x, 2.8f, -30.9f));
    }

    static void ModeDoor(string words, Coop.Kind kind, Vector3 at, float yaw, string glow, Color light, Color pale)
    {
        const float w = 0.65f, h = 2.2f;
        Transform door = new GameObject(words).transform;
        door.SetParent(level);
        door.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        Block("Post", "Gunmetal", door, new Vector3(-0.1f, 0f, -w - 0.14f), new Vector3(0.12f, h, -w));
        Block("Post", "Gunmetal", door, new Vector3(-0.1f, 0f, w), new Vector3(0.12f, h, w + 0.14f));
        Block("Beam", "Gunmetal", door, new Vector3(-0.1f, h, -w - 0.14f), new Vector3(0.12f, h + 0.16f, w + 0.14f));
        Block("Glow", glow, door, new Vector3(0.09f, 0f, -w), new Vector3(0.11f, h, w), false);
        WallText(words, door, new Vector3(-0.112f, h + 0.08f, 0f), Vector3.right, 0.0165f, pale);
        MakeLight("Door Light", LightType.Point, light, 3f, 4f, door, new Vector3(-0.7f, 1.4f, 0f));
        Block("Sign Plate", "Hollow", door, new Vector3(0.05f, 1.22f, -0.5f), new Vector3(0.075f, 1.78f, 0.5f), false);
        var way = door.gameObject.AddComponent<ModeDoor>();
        Assign(way, ("game", game), ("sign", WallText("", door, new Vector3(0.045f, 1.5f, 0f), Vector3.right, 0.02f, Color.white)));
        var data = new SerializedObject(way);
        data.FindProperty("kind").enumValueIndex = (int)kind;
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
