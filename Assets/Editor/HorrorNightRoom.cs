using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The old playhouse for the night guard, and the goggles and the heart that lie on every map.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly Vector3 NightAt = new Vector3(70f, 0f, -240f);

    static NightShift MakeNightRoom(Transform eyes, Flashlight flashlight)
    {
        var night = game.gameObject.AddComponent<NightShift>();
        Assign(night, ("game", game), ("eyes", eyes), ("flashlight", flashlight));
        if (map != Hospital) return night; // it goes to the hospital first

        Transform room = new GameObject("Night Room").transform;
        room.SetParent(level);
        room.position = NightAt;
        const float h = 3.2f;
        Color pale = new Color(0.95f, 0.9f, 0.8f);
        void Wall(string material, float x0, float y0, float z0, float x1, float y1, float z1, bool collides = true) => Block("Wall", material, room, new Vector3(x0, y0, z0), new Vector3(x1, y1, z1), collides);

        // Floors and ceilings: the office with the break room behind it, the halls, the workshop and the party room
        Wall("PlatformGray", -7.2f, -0.3f, -8.3f, 7.2f, 0f, 14.3f);
        Wall("BigTile", -7.2f, -0.3f, 14.3f, 7.2f, 0f, 25.3f);
        Wall("CeilingTile", -7.2f, h, -8.3f, 7.2f, h + 0.3f, 25.3f);
        foreach (float s in new[] { -1f, 1f })
        {
            void Side(string material, float x0, float y0, float z0, float x1, float y1, float z1) => Wall(material, s > 0f ? x0 : -x1, y0, z0, s > 0f ? x1 : -x0, y1, z1);
            // The office wall with its doorway
            Side("Plaster", 4f, 0f, -8f, 4.3f, h, 0.5f);
            Side("Plaster", 4f, 0f, 1.9f, 4.3f, h, 14.3f);
            Side("Plaster", 4f, 2.2f, 0.5f, 4.3f, h, 1.9f);
            Side("Gunmetal", 3.97f, 0f, 0.4f, 4.33f, 2.3f, 0.5f);
            Side("Gunmetal", 3.97f, 0f, 1.9f, 4.33f, 2.3f, 2f);
            Side("Gunmetal", 3.97f, 2.2f, 0.4f, 4.33f, 2.3f, 2f);
            Side("PadRed", 4.305f, 0f, 2.05f, 4.32f, 1f, 14.3f);
            // Hall and party room
            Side("Plaster", 6.9f, 0f, -0.6f, 7.2f, h, 25.3f);
            Side("PadBlue", 6.88f, 0f, -0.6f, 6.9f, 1f, 14.3f);
            Side("Plaster", 4.3f, 0f, -0.9f, 7.2f, h, -0.6f);
            // Nobody walks out of the office
            var stop = new GameObject("Door Stop");
            stop.transform.SetParent(room, false);
            stop.transform.localPosition = new Vector3(s * 4.25f, 1.6f, 1.2f);
            stop.AddComponent<BoxCollider>().size = new Vector3(0.1f, 3.2f, 1.5f);
        }
        Wall("Plaster", -4f, 0f, 14f, 4f, h, 14.3f);
        Wall("Plaster", -7.2f, 0f, 25f, 7.2f, h, 25.3f);
        Wall("Plaster", -4.3f, 0f, -8.3f, 4.3f, h, -8f);
        // The wall with the vent
        const float v = 0.55f, low = 2.15f, high = 2.85f;
        Wall("Plaster", -4f, 0f, 4f, -v, h, 4.3f);
        Wall("Plaster", v, 0f, 4f, 4f, h, 4.3f);
        Wall("Plaster", -v, 0f, 4f, v, low, 4.3f);
        Wall("Plaster", -v, high, 4f, v, h, 4.3f);
        foreach (float x in new[] { -v, v - 0.05f }) Wall("Gunmetal", x, low, 3.95f, x + 0.05f, high, 4.3f, false);
        foreach (float y in new[] { low, high - 0.05f }) Wall("Gunmetal", -v, y, 3.95f, v, y + 0.05f, 4.3f, false);
        // Behind it, a duct down the workshop's wall
        foreach (float x in new[] { -0.75f, 0.7f }) Wall("Corrugated", x, 0f, 4.3f, x + 0.05f, h, 5.3f);
        Wall("Corrugated", -0.75f, 0f, 5.3f, 0.75f, h, 5.35f);
        // The wall to the break room, with a window for whoever is out
        Wall("Plaster", -4f, 0f, -4.3f, 4f, 1f, -4f);
        Wall("Plaster", -4f, 2.3f, -4.3f, 4f, h, -4f);
        Wall("Plaster", -4f, 1f, -4.3f, -2.6f, 2.3f, -4f);
        Wall("Plaster", 2.6f, 1f, -4.3f, 4f, 2.3f, -4f);
        Block("Window", "ShopGlass", room, new Vector3(-2.6f, 1f, -4.17f), new Vector3(2.6f, 2.3f, -4.13f));

        // The doors: heavy steel that drops down
        var doors = new List<Object>();
        var doorLamps = new List<Object>();
        var buttons = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            Transform frame = MakePoint(s < 0f ? "Left Door" : "Right Door", room, new Vector3(s * 4.15f, 0f, 1.2f));
            Transform door = MakePoint("Door", frame, Vector3.up * 2.25f);
            Block("Steel", "Corrugated", door, new Vector3(-0.05f, 0f, -0.7f), new Vector3(0.05f, 2.2f, 0.7f), false);
            for (int i = 0; i < 4; i++) Block("Bar", "RobotPaint", door, new Vector3(-0.065f, 0.12f + i * 0.6f, -0.7f), new Vector3(0.065f, 0.2f + i * 0.6f, 0.7f), false);
            doors.Add(door);
            Transform panel = MakePoint("Door Button", room, new Vector3(s * 3.98f, 1.3f, -0.15f));
            panel.localRotation = Quaternion.LookRotation(new Vector3(-s, 0f, 0f));
            Block("Plate", "Gunmetal", panel, new Vector3(-0.13f, -0.2f, -0.01f), new Vector3(0.13f, 0.2f, 0.02f), false);
            buttons.Add(PushButton(panel, new Vector3(0f, -0.03f, 0.02f), "PadRed", "DOOR", pale));
            GameObject lamp = Block("Closed Lamp", "DeerEye", panel, new Vector3(-0.05f, 0.24f, 0f), new Vector3(0.05f, 0.29f, 0.03f), false);
            lamp.SetActive(false);
            doorLamps.Add(lamp);
        }

        // The desk with the cameras
        Transform desk = MakePoint("Desk", room, new Vector3(0f, 0f, 3.1f));
        Block("Top", "DeskMetal", desk, new Vector3(-1.3f, 0.74f, -0.4f), new Vector3(1.3f, 0.8f, 0.45f));
        foreach (float x in new[] { -1.25f, 1.05f }) Block("Drawers", "DeskMetal", desk, new Vector3(x, 0f, -0.32f), new Vector3(x + 0.2f, 0.74f, 0.4f));
        Transform monitor = MakePoint("Monitor", desk, new Vector3(0f, 1.24f, 0.2f));
        Block("Case", "Gunmetal", monitor, new Vector3(-0.56f, -0.38f, 0.01f), new Vector3(0.56f, 0.38f, 0.3f), false);
        Block("Foot", "Gunmetal", monitor, new Vector3(-0.2f, -0.44f, 0.02f), new Vector3(0.2f, -0.37f, 0.28f), false);
        Block("Dead Screen", "Hollow", monitor, new Vector3(-0.5f, -0.24f, 0f), new Vector3(0.5f, 0.34f, 0.012f), false);
        var glass = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(glass.GetComponent<Collider>());
        glass.name = "Picture";
        glass.transform.SetParent(monitor, false);
        glass.transform.localPosition = new Vector3(0f, 0.05f, -0.004f);
        glass.transform.localScale = new Vector3(0.94f, 0.54f, 1f);
        glass.GetComponent<MeshRenderer>().sharedMaterial = materials["Screen"];
        TextMesh camText = WallText("", monitor, new Vector3(0f, -0.305f, -0.002f), Vector3.forward, 0.0095f, pale);
        Transform keys = MakePoint("Camera Buttons", desk, new Vector3(0f, 0.81f, -0.2f));
        keys.localRotation = Quaternion.Euler(-65f, 180f, 0f);
        Object next = PushButton(MakePoint("Next", keys, new Vector3(-0.2f, 0f, 0f)), Vector3.zero, "PadGreen", "NEXT", pale), last = PushButton(MakePoint("Last", keys, new Vector3(0.2f, 0f, 0f)), Vector3.zero, "PadGreen", "LAST", pale);
        buttons.Add(next);
        buttons.Add(last);

        // The power, and its crank
        Transform box = MakePoint("Power Box", room, new Vector3(-3.98f, 1.25f, -2.6f));
        box.localRotation = Quaternion.LookRotation(Vector3.right);
        Block("Case", "Gunmetal", box, new Vector3(-0.42f, -0.62f, 0f), new Vector3(0.42f, 0.62f, 0.16f), false);
        TextMesh powerText = WallText("", box, new Vector3(0f, 0.33f, 0.165f), Vector3.back, 0.0125f, pale);
        Transform crank = MakePoint("Crank", box, new Vector3(0f, -0.25f, 0.16f));
        var arm = new MeshBuilder();
        Tube(arm, Vector3.zero, new Vector3(0f, 0f, 0.06f), 0.045f, 0.045f, 14);
        arm.Box(new Vector3(-0.026f, -0.01f, 0.04f), new Vector3(0.026f, 0.21f, 0.068f));
        MakeSolid("Arm", arm, "RobotPaint", Vector3.zero, false, false).transform.SetParent(crank, false);
        var grip = new MeshBuilder();
        Tube(grip, new Vector3(0f, 0.18f, 0.06f), new Vector3(0f, 0.18f, 0.19f), 0.03f, 0.03f, 12);
        MakeSolid("Grip", grip, "PadRed", Vector3.zero, false, false).transform.SetParent(crank, false);
        var hold = new GameObject("Crank Hold");
        hold.transform.SetParent(box, false);
        var space = hold.AddComponent<BoxCollider>();
        space.center = new Vector3(0f, -0.25f, 0.24f);
        space.size = new Vector3(0.5f, 0.5f, 0.2f);
        buttons.Add(MakeButton(hold, true, 1.8f));
        WallText("Grip or hit the crank", box, new Vector3(0f, -0.56f, 0.165f), Vector3.back, 0.0065f, pale);

        // Signs in the office
        foreach (var (at, half) in new[] { (new Vector3(-2.4f, 2.45f, 3.99f), new Vector3(1.05f, 0.4f, 0.004f)), (new Vector3(2.45f, 1.75f, 3.99f), new Vector3(1.3f, 0.48f, 0.004f)), (new Vector3(0f, 2.75f, -3.99f), new Vector3(1.05f, 0.36f, 0.004f)), (new Vector3(0f, 2.75f, -4.31f), new Vector3(1.05f, 0.36f, 0.004f)) })
            Block("Plate", "Hollow", room, at - half, at + half, false);
        var boards = new List<Object>
        {
            WallText("", room, new Vector3(-2.4f, 2.45f, 3.98f), Vector3.forward, 0.026f, new Color(1f, 0.35f, 0.3f)),
            WallText("", room, new Vector3(0f, 2.75f, -3.98f), Vector3.back, 0.026f, new Color(1f, 0.35f, 0.3f)),
            WallText("", room, new Vector3(0f, 2.75f, -4.32f), Vector3.forward, 0.026f, new Color(1f, 0.35f, 0.3f)),
        };
        WallText("RULES FOR THE GUARD\n<size=44>1  Close the door when one stands in it\n2  Shine your light at the one in the vent\n3  They hold still while a camera is on them\n4  Closed doors eat power. Crank for more</size>", room, new Vector3(2.45f, 1.75f, 3.98f), Vector3.forward, 0.02f, pale);
        WallText("VENT", room, new Vector3(0f, 2.98f, 3.98f), Vector3.forward, 0.014f, pale);
        WallText("YOU ARE OUT FOR TONIGHT\n<size=44>Watch your friends. You are back when the night is over</size>", room, new Vector3(0f, 0.7f, -4.32f), Vector3.forward, 0.017f, pale);
        foreach (float x in new[] { -1.5f, 1.5f }) Block("Bench", "DeskMetal", room, new Vector3(x - 0.7f, 0.4f, -7.7f), new Vector3(x + 0.7f, 0.46f, -7.2f));

        // The halls: posters and a leaking pipe
        foreach (float s in new[] { -1f, 1f })
        {
            WallText(s < 0f ? "BUTTONS\n<size=50>loves to play</size>" : "MISS QUILL\n<size=50>needs a hug</size>", room, new Vector3(s * 6.87f, 1.75f, 5.4f), new Vector3(s, 0f, 0f), 0.024f, new Color(0.8f, 0.2f, 0.2f));
            WallText("SEE YOU SOON", room, new Vector3(s * 4.33f, 1.8f, 8.8f), new Vector3(-s, 0f, 0f), 0.026f, new Color(0.7f, 0.6f, 0.2f));
        }

        // The workshop: a bench with spare parts
        Block("Bench", "DeskMetal", room, new Vector3(1.6f, 0f, 9f), new Vector3(3.6f, 0.85f, 10.2f), false);
        Spare("CritterHeadB", "QuillFur", room, new Vector3(2.2f, 0.86f, 9.6f), new Vector3(0f, 200f, 12f));
        Spare("CritterArm", "OwlFur", room, new Vector3(2.8f, 0.95f, 9.5f), new Vector3(0f, 60f, 0f));
        Spare("CritterFore", "BadgerFur", room, new Vector3(3.1f, 0.94f, 9.9f), new Vector3(0f, 250f, 0f));
        Spare("CritterHeadA", "BadgerFur", room, new Vector3(-3f, 0f, 12.6f), new Vector3(-70f, 150f, 0f));
        Spare("CritterThigh", "BadgerFur", room, new Vector3(-2.2f, 0.08f, 11.8f), new Vector3(0f, 20f, 0f));
        Block("Shelf", "Gunmetal", room, new Vector3(-3.95f, 1.2f, 7f), new Vector3(-3.5f, 1.26f, 11f), false);

        // The party room with the stage
        Block("Stage", "PlatformGray", room, new Vector3(-4.6f, 0f, 21.6f), new Vector3(4.6f, 0.5f, 25f), false);
        Block("Edge", "Gold", room, new Vector3(-4.6f, 0.42f, 21.56f), new Vector3(4.6f, 0.5f, 21.6f), false);
        Block("Back", "PadBlue", room, new Vector3(-4.6f, 0.5f, 24.9f), new Vector3(4.6f, h, 24.98f), false);
        foreach (float s in new[] { -1f, 1f })
            for (int i = 0; i < 5; i++)
            {
                var fold = new MeshBuilder();
                float x = s * (4.5f - i * 0.24f);
                Tube(fold, new Vector3(x, 0.5f, 21.9f), new Vector3(x - s * 0.1f * i, h, 21.9f), 0.16f, 0.13f, 9);
                MakeSolid("Curtain", fold, "PadRed", Vector3.zero, false, false).transform.SetParent(room, false);
            }
        WallText("THE PLAYHOUSE", room, new Vector3(0f, 2.75f, 24.88f), Vector3.forward, 0.06f, new Color(1f, 0.8f, 0.25f));
        string[] paints = { "PadRed", "PadYellow", "PadGreen", "PadBlue" };
        int paint = 0;
        foreach (float x in new[] { -3.6f, 0f, 3.6f })
        {
            Block("Table", "White", room, new Vector3(x - 0.7f, 0.7f, 16f), new Vector3(x + 0.7f, 0.76f, 19.4f), false);
            foreach (float z in new[] { 16.3f, 19.1f }) Block("Leg", "Gunmetal", room, new Vector3(x - 0.06f, 0f, z - 0.06f), new Vector3(x + 0.06f, 0.7f, z + 0.06f), false);
            for (int i = 0; i < 4; i++)
            {
                var hat = new MeshBuilder();
                var at = new Vector3(x + (i % 2 == 0 ? -0.42f : 0.42f), 0.76f, 16.5f + i * 0.8f);
                Tube(hat, at, at + new Vector3(0f, 0.26f, i == 2 ? 0.06f : 0f), 0.09f, 0.004f, 12);
                MakeSolid("Party Hat", hat, paints[paint++ % 4], Vector3.zero, false, false).transform.SetParent(room, false);
            }
        }
        for (int i = 0; i < 22; i++) // little flags on a string
        {
            float x = -6.6f + i * 0.63f, y = 2.75f + 0.22f * Mathf.Cos(i * Mathf.PI / 5.5f);
            var flag = new MeshBuilder();
            Vector3 a = new Vector3(x - 0.13f, y, 15.2f), b = new Vector3(x + 0.13f, y, 15.2f), c = new Vector3(x, y - 0.3f, 15.2f);
            flag.Quad(a, b, c, a, Vector2.zero, Vector2.right, Vector2.one, Vector2.zero);
            flag.Quad(b, a, c, b, Vector2.zero, Vector2.right, Vector2.one, Vector2.zero);
            MakeSolid("Flag", flag, paints[i % 4], Vector3.zero, false, false).transform.SetParent(room, false);
        }

        var lamps = new List<Object>
        {
            MakeLight("Office Lamp", LightType.Point, new Color(1f, 0.86f, 0.66f), 13f, 10f, room, new Vector3(0f, 2.9f, -0.4f)),
            MakeLight("West Lamp", LightType.Point, new Color(0.7f, 0.85f, 1f), 8f, 9f, room, new Vector3(-5.6f, 2.8f, 3.1f)),
            MakeLight("East Lamp", LightType.Point, new Color(0.7f, 0.85f, 1f), 8f, 9f, room, new Vector3(5.6f, 2.8f, 3.1f)),
            MakeLight("Stage Lamp", LightType.Point, new Color(1f, 0.45f, 0.5f), 15f, 11f, room, new Vector3(0f, 2.7f, 20.4f)),
            MakeLight("Party Lamp", LightType.Point, new Color(0.6f, 0.65f, 1f), 9f, 11f, room, new Vector3(0f, 2.9f, 16.6f)),
            MakeLight("Workshop Lamp", LightType.Point, new Color(0.65f, 1f, 0.7f), 8f, 10f, room, new Vector3(1f, 2.9f, 9.4f)),
        };
        MakeLight("Break Lamp", LightType.Point, new Color(0.6f, 0.7f, 1f), 6f, 7f, room, new Vector3(0f, 2.9f, -6.2f));

        Transform View(string name, Vector3 at, Vector3 to)
        {
            Transform view = MakePoint(name, room, at);
            view.localRotation = Quaternion.LookRotation(to - at);
            return view;
        }
        var views = new List<Object>
        {
            View("Camera 1", new Vector3(-3.4f, 2.7f, 17.6f), new Vector3(0.3f, 1.4f, 23.4f)),
            View("Camera 2", new Vector3(6.4f, 2.8f, 21f), new Vector3(-1.5f, 1f, 16.6f)),
            View("Camera 3", new Vector3(-4.7f, 2.8f, 12.9f), new Vector3(-5.8f, 1.2f, 5.5f)),
            View("Camera 4", new Vector3(4.7f, 2.8f, 12.9f), new Vector3(5.8f, 1.2f, 5.5f)),
            View("Camera 5", new Vector3(-3.6f, 2.8f, 13.4f), new Vector3(0.9f, 1f, 8.2f)),
        };

        Transform Spot(Vector3 at, float yaw)
        {
            Transform spot = MakePoint("Spot", room, at);
            spot.localRotation = Quaternion.Euler(0f, yaw, 0f);
            return spot;
        }
        var spots = new List<Object>();
        var looks = new List<Object>();
        string[] furs = { "BadgerFur", "QuillFur", "OwlFur" };
        for (int i = 0; i < 3; i++)
        {
            float x = (i - 1) * 1.75f;
            spots.Add(Spot(new Vector3(x, 0.5f, 23.3f), 180f - x * 6f));
            spots.Add(Spot(new Vector3(new[] { -5.2f, 1.8f, -1.8f }[i], 0f, new[] { 17f, 20.2f, 15.4f }[i]), new[] { 70f, 100f, 60f }[i]));
            spots.Add(Spot(new Vector3(-5.8f, 0f, 6.8f), 25f));
            spots.Add(Spot(new Vector3(-4.85f, 0f, 1.25f), 96f));
            spots.Add(Spot(new Vector3(5.8f, 0f, 6.8f), -25f));
            spots.Add(Spot(new Vector3(4.85f, 0f, 1.25f), 264f));
            spots.Add(Spot(new Vector3(0.6f, 0f, 7.6f), -35f));
            spots.Add(Spot(new Vector3(0f, 0.84f, 4.62f), 180f));
            looks.Add(MakeAnimatronic("ABC"[i].ToString(), furs[i], room));
        }
        Transform right = Spot(new Vector3(3.45f, 0f, -0.15f), 90f), under = Spot(new Vector3(1.55f, 0f, 1.2f), -20f), winds = Spot(new Vector3(-3.3f, 0f, -2.6f), 270f);

        Assign(night, ("room", room.gameObject), ("breakRoom", MakePoint("Break Room", room, new Vector3(0f, 0.05f, -5.4f))), ("monitor", monitor), ("vent", MakePoint("Vent", room, new Vector3(0f, 2.5f, 3.9f))),
            ("screen", glass.GetComponent<MeshRenderer>()), ("camText", camText), ("powerText", powerText), ("crank", crank));
        AssignList(night, "doors", doors);
        AssignList(night, "buttons", buttons);
        AssignList(night, "doorLamps", doorLamps);
        AssignList(night, "views", views);
        AssignList(night, "boards", boards);
        AssignList(night, "looks", looks);
        AssignList(night, "spots", spots);
        AssignList(night, "posts", new Object[] { right, under, winds });
        AssignList(night, "lamps", lamps);
        room.gameObject.SetActive(false);
        return night;
    }

    /// <summary>A big round button that a hand can hit. It looks along the parent's forward.</summary>
    static HandButton PushButton(Transform on, Vector3 at, string material, string words, Color color)
    {
        Transform button = MakePoint("Button", on, at);
        var ring = new MeshBuilder();
        Tube(ring, Vector3.zero, new Vector3(0f, 0f, 0.015f), 0.082f, 0.076f, 20);
        MakeSolid("Ring", ring, "Metal", Vector3.zero, false, false).transform.SetParent(button, false);
        var cap = new MeshBuilder();
        Tube(cap, new Vector3(0f, 0f, 0.01f), new Vector3(0f, 0f, 0.045f), 0.062f, 0.054f, 20);
        MakeSolid("Cap", cap, material, Vector3.zero, false, false).transform.SetParent(button, false);
        WallText(words, button, new Vector3(0f, 0.125f, 0.004f), Vector3.back, 0.0085f, color);
        var hold = new GameObject("Hold");
        hold.transform.SetParent(button, false);
        var space = hold.AddComponent<BoxCollider>();
        space.center = new Vector3(0f, 0f, 0.03f);
        space.size = new Vector3(0.17f, 0.17f, 0.08f);
        return MakeButton(hold, true, 1.8f);
    }

    /// <summary>MakeModel, with the fur in another colour. The limbs are the same for all three.</summary>
    static Transform Furry(string model, string fur, Transform on, Vector3 at)
    {
        Transform part = MakeModel(model, on).transform;
        part.localPosition = at;
        foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>())
            renderer.sharedMaterials = renderer.sharedMaterials.Select(m => m == materials["BadgerFur"] ? materials[fur] : m).ToArray();
        return part;
    }

    static void Spare(string model, string fur, Transform room, Vector3 at, Vector3 turn) => Furry(model, fur, room, at).localRotation = Quaternion.Euler(turn);

    static AnimatronicLook MakeAnimatronic(string which, string fur, Transform room)
    {
        Transform root = MakePoint($"Animatronic {which}", room, Vector3.zero);
        Transform body = Furry($"CritterBody{which}", fur, root, new Vector3(0f, 0.815f, 0f));
        Transform head = Furry($"CritterHead{which}", fur, body, new Vector3(0f, 0.62f, 0.02f));
        Transform jaw = Furry($"CritterJaw{which}", fur, head, new Vector3(0f, which == "A" ? 0.075f : which == "B" ? 0.082f : 0.092f, 0.03f));
        var arms = new List<Object>();
        var legs = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            Transform arm = Furry("CritterArm", fur, body, new Vector3(0.215f * s, 0.5f, 0f));
            arms.Add(arm);
            arms.Add(Furry("CritterFore", fur, arm, Vector3.forward * 0.3f));
            Transform leg = Furry("CritterThigh", fur, root, new Vector3(0.1f * s, 0.835f, 0f)); // the legs stay where they are when the body leans
            legs.Add(leg);
            legs.Add(Furry("CritterShin", fur, leg, Vector3.forward * 0.36f));
        }
        var look = root.gameObject.AddComponent<AnimatronicLook>();
        Assign(look, ("body", body), ("head", head), ("jaw", jaw));
        AssignList(look, "arms", arms);
        AssignList(look, "legs", legs);
        return look;
    }

    // ---------- What lies about on every map ----------

    static Finds MakeFinds(Transform eyes, Transform left, Transform right)
    {
        var finds = game.gameObject.AddComponent<Finds>();
        HandButton Item(string name, string model, float size, Color glow)
        {
            var item = new GameObject(name);
            item.transform.SetParent(game.transform);
            Transform shape = MakeModel(model, item.transform).transform;
            shape.localScale = Vector3.one * size;
            item.AddComponent<BoxCollider>().size = new Vector3(0.3f, 0.34f, 0.3f);
            item.GetComponent<BoxCollider>().isTrigger = true;
            MakeLight($"{name} Glow", LightType.Point, glow, 0.9f, 3f, item.transform, Vector3.up * 0.25f);
            return MakeButton(item, true, 2.4f);
        }
        HandButton goggles = Item("Night Vision Goggles", "GogglesItem", 1.25f, new Color(0.3f, 1f, 0.45f)), heart = Item("Health Heart", "HeartItem", 1.25f, new Color(1f, 0.15f, 0.2f));

        // The rims, close to the eyes. A ring with a big round hole for both of them.
        Transform rims = MakePoint("Goggle Rims", eyes, new Vector3(0f, 0f, 0.3f));
        var ring = new MeshBuilder();
        const int sides = 40;
        for (int i = 0; i < sides; i++)
        {
            Vector3 On(int k, float size, float ahead) => new Vector3(Mathf.Cos(k * Mathf.PI * 2f / sides) * size * 1.12f, Mathf.Sin(k * Mathf.PI * 2f / sides) * size, ahead);
            ring.Quad(On(i, 0.30f, 0.03f), On(i, 0.75f, -0.05f), On(i + 1, 0.75f, -0.05f), On(i + 1, 0.30f, 0.03f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
            ring.Quad(On(i + 1, 0.30f, 0.03f), On(i + 1, 0.75f, -0.05f), On(i, 0.75f, -0.05f), On(i, 0.30f, 0.03f), Vector2.zero, Vector2.up, Vector2.one, Vector2.right);
        }
        MakeSolid("Rim", ring, "Hollow", Vector3.zero, false, false).transform.SetParent(rims, false);

        var spots = new List<Object>();
        foreach (var (name, at) in map.Places)
        {
            if (map.SafeRoom.Contains(at + Vector3.up) || map.MoreSafe.Any(b => b.Contains(at + Vector3.up)) || Vector3.Distance(at, map.Exit) < 4f || Vector3.Distance(at, map.Start) < 6f) continue;
            Transform spot = MakePoint($"Find Spot {name}", game.transform, Vector3.zero);
            spot.position = at + Vector3.up * 1.15f;
            spots.Add(spot);
        }
        Debug.Log($"[Horror] {map.Scene}: {spots.Count} places for the goggles and the heart");
        Assign(finds, ("game", game), ("eyes", eyes), ("leftHand", left), ("rightHand", right), ("goggles", goggles), ("heart", heart), ("rims", rims.gameObject));
        AssignList(finds, "spots", spots);
        return finds;
    }
}
