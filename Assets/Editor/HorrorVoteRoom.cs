using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Builds the white pillow room where everyone votes for a map. Each map has its own copy, far away from the rest.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly Vector3 VoteRoomAt = new Vector3(0f, 0f, -160f);
    const float VoteWidth = 15.6f, VoteDepth = 7.2f, VoteHeight = 3.6f, PillowSize = 1.2f;

    static MapVote MakeVoteRoom(MonsterMode monster, Transform eyes)
    {
        Transform room = new GameObject("Pillow Room").transform;
        room.SetParent(level);
        room.position = VoteRoomAt;

        var padding = new GameObject("Pillows");
        padding.transform.SetParent(room, false);
        padding.AddComponent<MeshFilter>().sharedMesh = SaveMesh("PillowRoomWider", MakePillows);
        padding.AddComponent<MeshRenderer>().sharedMaterial = materials["Pillow"];

        // Flat walls to bump into, just inside the pillows.
        void Side(string name, Vector3 middle, Vector3 size)
        {
            var side = new GameObject(name);
            side.transform.SetParent(room, false);
            side.transform.localPosition = middle;
            side.AddComponent<BoxCollider>().size = size;
        }
        float w = VoteWidth / 2f, d = VoteDepth / 2f, h = VoteHeight;
        Side("Floor", new Vector3(0f, -0.48f, 0f), new Vector3(VoteWidth + 2f, 1f, VoteDepth + 2f)); // its top is at 0.02
        Side("Ceiling", new Vector3(0f, h + 0.4f, 0f), new Vector3(VoteWidth + 2f, 1f, VoteDepth + 2f));
        foreach (float s in new[] { -1f, 1f })
        {
            Side("Wall", new Vector3(s * (w + 0.38f), h / 2f, 0f), new Vector3(1f, h + 1f, VoteDepth + 2f));
            Side("Wall", new Vector3(0f, h / 2f, s * (d + 0.38f)), new Vector3(VoteWidth + 2f, h + 1f, 1f));
        }

        const float size = 1.38f;
        var platforms = new List<Object>();
        var signs = new List<Object>();
        void Choice(string name, float x, float letters, List<Object> pads, List<Object> words)
        {
            var mesh = new MeshBuilder();
            mesh.Box(new Vector3(-size / 2f, 0f, -size / 2f), new Vector3(size / 2f, 0.12f, size / 2f));
            GameObject platform = MakeSolid($"Platform {name}", mesh, "PlatformGray", VoteRoomAt + new Vector3(x, 0.01f, 1.1f), false);
            platform.transform.SetParent(room);
            pads.Add(platform.transform);
            words.Add(MakeSign($"Sign {name}", room, new Vector3(x, 1.98f, 3.2f), letters));
        }
        for (int i = 0; i < GameMap.Names.Length; i++) Choice(GameMap.Names[i], (i - (GameMap.Names.Length - 1) / 2f) * 1.7f, 0.0205f, platforms, signs);
        // The second vote: how many monsters
        var ways = new List<Object>();
        var waySigns = new List<Object>();
        foreach (Coop.Way way in System.Enum.GetValues(typeof(Coop.Way))) Choice($"Way {way}", ((int)way - 1) * 3.3f, 0.033f, ways, waySigns);
        TextMesh board = MakeSign("Board", room, new Vector3(0f, 3.02f, 3.25f), 0.034f);

        foreach (float x in new[] { -4.4f, 4.4f })
            MakeLight("Lamp", LightType.Point, new Color(1f, 0.98f, 0.94f), 3.2f, 9f, room, new Vector3(x, 2.9f, -0.6f));

        var vote = game.gameObject.AddComponent<MapVote>();
        Assign(vote, ("game", game), ("monster", monster), ("room", room.gameObject), ("eyes", eyes), ("board", board));
        AssignList(vote, "platforms", platforms);
        AssignList(vote, "signs", signs);
        AssignList(vote, "ways", ways);
        AssignList(vote, "waySigns", waySigns);
        room.gameObject.SetActive(false);
        return vote;
    }

    static TextMesh MakeSign(string name, Transform room, Vector3 at, float scale)
    {
        TextMesh sign = MakeText(name, room, scale);
        sign.transform.localPosition = at;
        sign.anchor = TextAnchor.MiddleCenter;
        sign.alignment = TextAlignment.Center;
        sign.color = new Color(0.03f, 0.03f, 0.035f);
        return sign;
    }

    /// <summary>The inside of the room: squares that bulge like cushions.</summary>
    static Mesh MakePillows()
    {
        const int steps = 6;
        var vertices = new List<Vector3>();
        var triangles = new List<int>();

        // From one corner of a side, along it and up it, with the pillows bulging into the room.
        void Side(Vector3 corner, Vector3 along, Vector3 up, float length, float height, float bulge)
        {
            Vector3 inwards = Vector3.Cross(up, along);
            for (int column = 0; column < Mathf.RoundToInt(length / PillowSize); column++)
                for (int row = 0; row < Mathf.RoundToInt(height / PillowSize); row++)
                {
                    int first = vertices.Count;
                    for (int i = 0; i <= steps; i++)
                        for (int j = 0; j <= steps; j++)
                        {
                            float u = (float)i / steps, v = (float)j / steps;
                            float puff = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Mathf.PI * u) * Mathf.Sin(Mathf.PI * v)), 0.6f) * bulge;
                            vertices.Add(corner + along * ((column + u) * PillowSize) + up * ((row + v) * PillowSize) + inwards * puff);
                        }
                    for (int i = 0; i < steps; i++)
                        for (int j = 0; j < steps; j++)
                        {
                            int a = first + i * (steps + 1) + j, b = a + 1, c = a + steps + 2, d = a + steps + 1;
                            triangles.AddRange(new[] { a, b, c, a, c, d });
                        }
                }
        }

        float w = VoteWidth / 2f, d2 = VoteDepth / 2f, h = VoteHeight;
        Side(new Vector3(-w, 0f, d2), Vector3.right, Vector3.up, VoteWidth, h, 0.13f);
        Side(new Vector3(w, 0f, -d2), Vector3.left, Vector3.up, VoteWidth, h, 0.13f);
        Side(new Vector3(-w, 0f, -d2), Vector3.forward, Vector3.up, VoteDepth, h, 0.13f);
        Side(new Vector3(w, 0f, d2), Vector3.back, Vector3.up, VoteDepth, h, 0.13f);
        Side(new Vector3(-w, 0f, -d2), Vector3.right, Vector3.forward, VoteWidth, VoteDepth, 0.035f);
        Side(new Vector3(-w, h, d2), Vector3.right, Vector3.back, VoteWidth, VoteDepth, 0.1f);
        return new Mesh { name = "PillowRoom", vertices = vertices.ToArray(), uv = vertices.Select(v => new Vector2(v.x + v.z, v.y)).ToArray(), triangles = triangles.ToArray() };
    }
}
