using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds the room for Simon Says: four big numbers on the floor, Simon's face on the wall, and a place to watch for who is out.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly Vector3 SimonAt = new Vector3(-40f, 0f, -160f);

    static SimonSays MakeSimonRoom(Transform eyes)
    {
        var simon = game.gameObject.AddComponent<SimonSays>();
        Assign(simon, ("game", game), ("eyes", eyes));
        if (map != Hospital) return simon; // it goes to the hospital first

        Transform room = new GameObject("Simon Room").transform;
        room.SetParent(level);
        room.position = SimonAt;
        const float w = 6f, d = 5.2f, h = 4.4f;
        Block("Floor", "PlatformGray", room, new Vector3(-w, -0.3f, -d), new Vector3(w, 0f, d));
        Block("Ceiling", "Plastic", room, new Vector3(-w, h, -d), new Vector3(w, h + 0.3f, d));
        foreach (float s in new[] { -1f, 1f })
        {
            Block("Wall", "Plastic", room, new Vector3(s > 0 ? w : -w - 0.4f, 0f, -d - 0.4f), new Vector3(s > 0 ? w + 0.4f : -w, h, d + 0.4f));
            Block("Wall", "Plastic", room, new Vector3(-w, 0f, s > 0 ? d : -d - 0.4f), new Vector3(w, h, s > 0 ? d + 0.4f : -d));
        }
        // Checkered below, like a play room gone wrong
        var squares = new MeshBuilder();
        for (int x = 0; x < 12; x++)
            for (int y = 0; y < 2; y++)
                foreach (float s in new[] { -1f, 1f })
                    if ((x + y) % 2 == 0)
                    {
                        float left = -w + x, low = y * 0.5f, z = s * d;
                        squares.Box(new Vector3(left, low, s > 0 ? z - 0.02f : z), new Vector3(left + 1f, low + 0.5f, s > 0 ? z : z + 0.02f));
                    }
        for (int z = 0; z < 10; z++)
            for (int y = 0; y < 2; y++)
                foreach (float s in new[] { -1f, 1f })
                    if ((z + y) % 2 == 0)
                    {
                        float near = -5f + z, low = y * 0.5f, x = s * w;
                        squares.Box(new Vector3(s > 0 ? x - 0.02f : x, low, near), new Vector3(s > 0 ? x : x + 0.02f, low + 0.5f, near + 1f));
                    }
        MakeSolid("Squares", squares, "Pillow", Vector3.zero, false, false).transform.SetParent(room, false);

        var pads = new List<Object>();
        string[] colors = { "PadRed", "PadBlue", "PadGreen", "PadYellow" };
        const float size = SimonSays.PadSize / 2f, apart = SimonSays.PadApart;
        for (int i = 0; i < 4; i++)
        {
            var at = new Vector3(i % 2 == 0 ? -apart : apart, 0f, i < 2 ? apart : -apart);
            GameObject pad = Block($"Number {i + 1}", colors[i], room, new Vector3(-size, 0f, -size), new Vector3(size, 0.04f, size));
            pad.transform.localPosition = at + Vector3.right * 0.9f; // the place to watch takes up some room on the left
            TextMesh digit = WallText($"{i + 1}", pad.transform, new Vector3(0f, 0.045f, 0f), Vector3.down, 0.26f, Color.white);
            digit.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            pads.Add(pad.transform);
        }

        // For who is out
        Transform gallery = MakePoint("Gallery", room, new Vector3(-4.7f, 0f, 0f));
        Block("Rail", "PadRed", room, new Vector3(-3.3f, 0f, -d), new Vector3(-3.15f, 0.8f, d));
        var stop = new GameObject("Rail Stop");
        stop.transform.SetParent(room, false);
        stop.transform.localPosition = new Vector3(-3.22f, 2f, 0f);
        stop.AddComponent<BoxCollider>().size = new Vector3(0.2f, 4f, d * 2f);

        // Simon
        Color pale = new Color(0.95f, 0.9f, 0.8f);
        Transform face = MakePoint("Simon", room, new Vector3(0.9f, 3.45f, d - 0.03f));
        Block("Frame", "Gunmetal", face, new Vector3(-0.95f, -0.72f, -0.06f), new Vector3(0.95f, 0.72f, 0.03f), false);
        Block("Screen", "Hollow", face, new Vector3(-0.88f, -0.65f, -0.075f), new Vector3(0.88f, 0.65f, -0.05f), false);
        var parts = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            Transform eye = MakePoint("Eye", face, new Vector3(s * 0.38f, 0.2f, -0.08f));
            var iris = new MeshBuilder();
            Tube(iris, new Vector3(0f, 0f, 0.01f), new Vector3(0f, 0f, -0.02f), 0.19f, 0.16f, 20);
            GameObject glow = MakeSolid("Iris", iris, "DeerEye", Vector3.zero, false, false);
            glow.transform.SetParent(eye, false);
            var middle = new MeshBuilder();
            Tube(middle, new Vector3(0f, 0f, -0.019f), new Vector3(0f, 0f, -0.024f), 0.07f, 0.06f, 14);
            MakeSolid("Pupil", middle, "Hollow", Vector3.zero, false, false).transform.SetParent(eye, false);
            parts.Add(eye);
        }
        Transform mouth = MakePoint("Mouth", face, new Vector3(0f, -0.32f, -0.08f));
        Block("Lips", "DeerEye", mouth, new Vector3(-0.42f, -0.06f, -0.015f), new Vector3(0.42f, 0.06f, 0.01f), false);
        parts.Add(mouth);

        var boards = new List<Object>
        {
            WallText("", room, new Vector3(0.9f, 1.75f, d - 0.05f), Vector3.forward, 0.05f, pale),
            WallText("", room, new Vector3(0.9f, 2.6f, -d + 0.05f), Vector3.back, 0.06f, pale),
            WallText("", room, new Vector3(w - 0.05f, 2.6f, 0f), Vector3.right, 0.06f, pale),
            WallText("", room, new Vector3(-w + 0.05f, 2.9f, 0f), Vector3.left, 0.05f, pale),
        };
        foreach (float z in new[] { -2.4f, 2.4f }) MakeLight("Lamp", LightType.Point, new Color(1f, 0.95f, 0.88f), 8f, 11f, room, new Vector3(0.6f, 3.7f, z));

        Assign(simon, ("room", room.gameObject), ("gallery", gallery));
        AssignList(simon, "pads", pads);
        AssignList(simon, "boards", boards);
        AssignList(simon, "face", parts);
        room.gameObject.SetActive(false);
        return simon;
    }
}
