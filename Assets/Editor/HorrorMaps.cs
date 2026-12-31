using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The backrooms and the office. The hospital, and everything the maps share, is in HorrorLevelBuilder.cs.</summary>
public static partial class HorrorLevelBuilder
{
    // ---------- The backrooms: a maze of yellow rooms, nine by nine, with the safe room to the south ----------

    const int MazeSize = 9;
    const float Cell = 5f;

    static Vector3 InCell(int column, int row, float x = 0f, float z = 0f) => new Vector3((column + 0.5f) * Cell + x, 0f, (row + 0.5f) * Cell + z);

    static readonly Map Backrooms = new Map
    {
        Scene = "Backrooms",
        HasMannequin = true,
        Height = 2.9f,
        Start = new Vector3(22.5f, 0f, -5.4f),
        Exit = new Vector3(45f, 0f, 37.5f),
        SafeRoom = new Bounds(new Vector3(22.5f, 1.5f, -3.4f), new Vector3(7.2f, 6f, 7.2f)),
        Ambient = new Color(0.62f, 0.57f, 0.38f),
        Fog = new Color(0.13f, 0.11f, 0.05f),
        FogDensity = 0.05f,
        Ceiling = "YellowCeiling",
        Build = BuildBackrooms,
        LooseThings = () =>
        {
            Drop("Mug", 20.4f, 0.83f, -2.4f, 0.35f);
            Drop("TinCan", 20.5f, 0.83f, -3f, 0.3f);
            foreach (var (column, row, what) in new[] { (4, 1, "Bottle"), (1, 2, "TinCan"), (7, 2, "Mug"), (3, 4, "Wrench"), (6, 5, "Bottle"), (1, 7, "LooseBrick"), (5, 7, "TinCan"), (8, 5, "Mug") })
            {
                Vector3 at = InCell(column, row, 1.1f, 0.8f);
                Drop(what, at.x, 0.16f, at.z, what == "LooseBrick" ? 1.6f : 0.4f);
            }
        },
        Fuses = new[] { InCell(0, 8, -1.2f, 1.3f), InCell(8, 0, 1.3f, -1.2f), InCell(0, 3, -1.4f, 0f), InCell(5, 8, 1.2f, 1.4f) },
        Batteries = new[] { InCell(2, 0, 1.3f, -1.4f), InCell(6, 2, -1.3f, 1.3f), InCell(2, 5, 1.4f, 1.3f), InCell(8, 4, 1.4f, -1.3f), InCell(3, 7, -1.4f, 1.3f), InCell(7, 8, 1.3f, 1.3f) },
        HidingSpots = new[] { InCell(0, 7), InCell(8, 8), InCell(8, 1), InCell(0, 1), InCell(4, 8), InCell(8, 5) },
        Places = new[]
        {
            ("Way in", InCell(4, 0)), ("West rooms", InCell(1, 4)), ("Middle", InCell(4, 4)), ("East rooms", InCell(7, 3)),
            ("North west", InCell(1, 8)), ("North east", InCell(7, 8)), ("South west", InCell(1, 0)), ("South east", InCell(7, 0)), ("Exit", InCell(8, 7)),
        },
    };

    static void BuildBackrooms()
    {
        const string wall = "Wallpaper";
        float size = MazeSize * Cell;
        // Outside walls and the safe room
        WallAlongX(0f, 0f, size, wall, Doorway(21.6f, 23.4f));
        WallAlongX(size, 0f, size, wall);
        WallAlongZ(0f, 0f, size, wall);
        WallAlongZ(size, 0f, size, wall, Doorway(36.1f, 38.9f, 2.75f));
        WallAlongX(-7f, 19f, 26f, wall);
        WallAlongZ(19f, -7f, 0f, wall);
        WallAlongZ(26f, -7f, 0f, wall);
        Slab(19f, 26f, -7f, 0f, "Carpet", true);
        for (int i = 0; i < 3; i++) for (int j = 0; j < 3; j++) Slab(i * size / 3f, (i + 1) * size / 3f, j * size / 3f, (j + 1) * size / 3f, "Carpet", true);
        Slab(size, size + 2f, 35f, 40f, "Carpet", true);
        Stripe(22.5f, 0f, 1.8f, false);
        Stripe(size - 0.3f, 37.5f, 2.8f, true);

        // Every room can be reached: first a maze without any loops, then many of its walls come out again.
        // east[c, r] is the wall between a room and the next one to the east, north[c, r] the one to the north.
        var east = new bool[MazeSize, MazeSize];
        var north = new bool[MazeSize, MazeSize];
        for (int c = 0; c < MazeSize; c++) for (int r = 0; r < MazeSize; r++) { east[c, r] = c < MazeSize - 1; north[c, r] = r < MazeSize - 1; }
        var seen = new bool[MazeSize, MazeSize];
        var path = new Stack<(int c, int r)>();
        path.Push((4, 0));
        seen[4, 0] = true;
        while (path.Count > 0)
        {
            var (c, r) = path.Peek();
            var ways = new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }
                .Where(w => c + w.Item1 >= 0 && c + w.Item1 < MazeSize && r + w.Item2 >= 0 && r + w.Item2 < MazeSize && !seen[c + w.Item1, r + w.Item2]).ToList();
            if (ways.Count == 0)
            {
                path.Pop();
                continue;
            }
            var (dc, dr) = ways[random.Next(ways.Count)];
            if (dc != 0) east[Mathf.Min(c, c + dc), r] = false;
            else north[c, Mathf.Min(r, r + dr)] = false;
            seen[c + dc, r + dr] = true;
            path.Push((c + dc, r + dr));
        }
        for (int c = 0; c < MazeSize; c++)
            for (int r = 0; r < MazeSize; r++)
            {
                if (random.NextDouble() < 0.3) east[c, r] = false;
                if (random.NextDouble() < 0.3) north[c, r] = false;
            }

        // Walls in a row are one long wall. Some have a doorway cut in them.
        for (int line = 0; line < MazeSize - 1; line++)
        {
            Runs(i => east[line, i], (from, to, holes) => WallAlongZ((line + 1) * Cell, from, to, wall, holes));
            Runs(i => north[i, line], (from, to, holes) => WallAlongX((line + 1) * Cell, from, to, wall, holes));
        }
        // A pillar here and there in the open
        for (int c = 0; c < MazeSize - 1; c++)
            for (int r = 0; r < MazeSize - 1; r++)
            {
                if (east[c, r] || east[c, r + 1] || north[c, r] || north[c + 1, r]) continue;
                var pillar = new MeshBuilder();
                pillar.Box(new Vector3(-0.45f, 0f, -0.45f), new Vector3(0.45f, Height, 0.45f));
                MakeSolid("Pillar", pillar, wall, new Vector3((c + 1) * Cell, 0f, (r + 1) * Cell), true);
            }

        // Flat light from everywhere. A faint sun from one side keeps the walls from all looking the same.
        Light sun = MakeLight("Even Light", LightType.Directional, new Color(1f, 0.93f, 0.66f), 0.6f, 10f, level, Vector3.zero);
        sun.transform.rotation = Quaternion.Euler(62f, 28f, 0f);
        for (int c = 0; c < MazeSize; c++)
            for (int r = 0; r < MazeSize; r++)
            {
                Vector3 at = InCell(c, r);
                bool works = random.NextDouble() < 0.68;
                CeilingLamp(at, works);
                if (works && (c + r) % 3 == 0)
                    FurnishRoom($"Room {c} {r}", at - new Vector3(2.5f, 0f, 2.5f), at + new Vector3(2.5f, Height, 2.5f),
                        () => MakeLight("Lamp", LightType.Point, new Color(1f, 0.92f, 0.6f), 5f, 7f, level, at + Vector3.up * 2.3f));
            }
        CeilingLamp(new Vector3(22.5f, 0f, -3.5f), true);
        MakeLight("Safe Light", LightType.Point, new Color(1f, 0.9f, 0.62f), 6f, 9f, level, new Vector3(22.5f, 2.2f, -3.5f));

        Solid("Desk", new Vector3(20.2f, 0f, -2.8f), 270f);
        Place("OfficeChair", new Vector3(21.3f, 0f, -2.9f), 70f);
        Place("Papers", new Vector3(23.8f, 0f, -4.6f), 30f);
        foreach (var (c, r, turn) in new[] { (3, 2, 40f), (6, 4, 190f), (1, 6, 260f), (7, 6, 120f), (4, 6, 10f) }) Place("OfficeChair", InCell(c, r, 0.9f, -0.7f), turn);
        Topple("OfficeChair", InCell(2, 3, -0.8f, 0.6f), 130f);
        foreach (var (c, r) in new[] { (5, 1), (0, 5), (8, 6), (3, 8) }) Place("Papers", InCell(c, r, -0.6f, 0.5f), 77f * c);
        Solid("Locker", InCell(8, 3, 2.05f, 1.2f), 270f);
        Solid("Bed", InCell(0, 6, -1.3f, 0.2f), 4f);
        Place("Rubble", InCell(5, 5, 1.2f, 1.1f), 50f, 1.1f);
    }

    /// <summary>Joins the walls that follow each other. Long ones get a doorway, so there is always a way round.</summary>
    static void Runs(System.Func<int, bool> isWall, System.Action<float, float, Opening[]> build)
    {
        int from = -1;
        for (int i = 0; i <= MazeSize; i++)
        {
            bool wall = i < MazeSize && isWall(i);
            if (wall && from < 0) from = i;
            if (wall || from < 0) continue;
            var holes = new List<Opening>();
            for (int k = from; k < i; k++)
                if (i - from >= 3 && (k - from) % 3 == 1)
                {
                    float middle = (k + 0.5f) * Cell;
                    holes.Add(Doorway(middle - 0.9f, middle + 0.9f, 2.3f));
                }
            build(from * Cell, i * Cell, holes.ToArray());
            from = -1;
        }
    }

    static void CeilingLamp(Vector3 at, bool works)
    {
        var lamp = new MeshBuilder();
        lamp.Box(new Vector3(-0.3f, -0.03f, -0.6f), new Vector3(0.3f, 0.02f, 0.6f));
        MakeSolid("Ceiling Lamp", lamp, works ? "CeilingLamp" : "DeadLamp", new Vector3(at.x, Height, at.z), true, false);
    }

    // ---------- The office ----------
    //
    //   z 27  +---- cubicles ----+-- boss --+--+
    //         |                  door      door |
    //   z 18  |                  +----------+  |  z 20 +-------+
    //         |                  | meeting  |  door    | store |
    //   z 11  +--door-----door---+---door---+  |  z 11 +-------+
    //         |        corridor            open|
    //   z 8   +-door-+----door---+---door---+  |
    //         | safe | break room| servers door EXIT
    //   z 0   +------+-----------+----------+--+
    //       x 0      8          18         26  30      38

    static readonly Map Office = new Map
    {
        Scene = "Office",
        HasMannequin = true,
        Height = 3f,
        Start = new Vector3(4f, 0f, 1.6f),
        Exit = new Vector3(30f, 0f, 5.5f),
        SafeRoom = new Bounds(new Vector3(4f, 1.5f, 4f), new Vector3(8.2f, 6f, 8.2f)),
        Ambient = new Color(0.19f, 0.2f, 0.22f),
        Fog = new Color(0.008f, 0.010f, 0.013f),
        FogDensity = 0.03f,
        Build = BuildOffice,
        LooseThings = () =>
        {
            Drop("Mug", 6.6f, 0.83f, 4.3f, 0.35f);
            Drop("Bottle", 6.7f, 0.92f, 4.8f, 0.4f);
            foreach (var (x, z) in new[] { (3.4f, 15.7f), (8.6f, 20.7f), (13.9f, 25.4f), (22f, 14.3f), (22f, 24.4f), (11.5f, 3.4f), (14.6f, 3.6f) }) Drop("Mug", x, 0.95f, z, 0.35f);
            Drop("TinCan", 11.1f, 0.95f, 3.6f, 0.3f);
            Drop("TinCan", 9f, 0.08f, 9.2f, 0.3f);
            Drop("Wrench", 24.6f, 0.05f, 6.6f, 0.7f);
            Drop("LooseBrick", 32f, 0.07f, 12.4f, 1.6f);
            Drop("Bottle", 28.6f, 0.16f, 20f, 0.4f);
        },
        Fuses = new[]
        {
            new Vector3(1.2f, 0f, 25.8f),  // far corner of the cubicles
            new Vector3(24.7f, 0f, 25.7f), // the boss's office
            new Vector3(36.7f, 0f, 18.7f), // back of the store room
            new Vector3(19.2f, 0f, 1.2f),  // behind the servers
        },
        Batteries = new[] { new Vector3(16.9f, 0f, 12.2f), new Vector3(24.9f, 0f, 16.8f), new Vector3(9f, 0f, 1.1f), new Vector3(28.9f, 0f, 25.9f), new Vector3(31.2f, 0f, 19f), new Vector3(1.1f, 0f, 12.2f) },
        HidingSpots = new[] { new Vector3(16.6f, 0f, 25.6f), new Vector3(28f, 0f, 23f), new Vector3(34f, 0f, 14f), new Vector3(24.5f, 0f, 3.5f), new Vector3(2f, 0f, 22f), new Vector3(20f, 0f, 20f) },
        Places = new[]
        {
            ("Corridor", new Vector3(10f, 0f, 9.5f)), ("Cubicles", new Vector3(9f, 0f, 12.2f)), ("Break room", new Vector3(12.8f, 0f, 6.6f)), ("Meeting room", new Vector3(21.8f, 0f, 12f)),
            ("Boss's office", new Vector3(19.4f, 0f, 22.8f)), ("Server room", new Vector3(21.8f, 0f, 7f)), ("Store room", new Vector3(32f, 0f, 15f)), ("East hall", new Vector3(28f, 0f, 14.8f)), ("Exit", new Vector3(28f, 0f, 5.5f)),
        },
    };

    static void BuildOffice()
    {
        const string wall = "OfficeWall";
        WallAlongX(0f, 0f, 30f, wall);
        WallAlongX(8f, 0f, 26f, wall, Doorway(3.2f, 4.8f), Doorway(12f, 13.6f), Doorway(21f, 22.6f));
        WallAlongX(11f, 0f, 26f, wall, Doorway(3f, 5f), Doorway(13f, 15f), Doorway(21f, 22.6f));
        WallAlongX(18f, 18f, 26f, wall);
        WallAlongX(27f, 0f, 30f, wall);
        WallAlongX(11f, 30f, 38f, wall);
        WallAlongX(20f, 30f, 38f, wall);
        WallAlongZ(0f, 0f, 27f, wall, Window(13f, 17f), Window(20f, 24f));
        WallAlongZ(8f, 0f, 8f, wall);
        WallAlongZ(18f, 0f, 8f, wall);
        WallAlongZ(18f, 11f, 27f, wall, Window(12.5f, 16.5f), Doorway(22f, 23.6f));
        WallAlongZ(26f, 0f, 27f, wall, Doorway(2f, 3.6f), Doorway(8.3f, 10.7f), Doorway(24f, 25.6f));
        WallAlongZ(30f, 0f, 27f, wall, Doorway(4.1f, 6.9f, 2.8f), Doorway(14f, 15.6f));
        WallAlongZ(38f, 11f, 20f, wall);
        Slab(0f, 8f, 0f, 8f, "OfficeCarpet", true);
        Slab(8f, 18f, 0f, 8f, "BigTile", true);
        Slab(18f, 26f, 0f, 8f, "BigTile", true);
        Slab(0f, 26f, 8f, 11f, "OfficeCarpet", true);
        Slab(0f, 18f, 11f, 27f, "OfficeCarpet", true);
        Slab(18f, 26f, 11f, 27f, "OfficeCarpet", true);
        Slab(26f, 30f, 0f, 27f, "OfficeCarpet", true);
        Slab(30f, 38f, 11f, 20f, "Concrete", true);
        Slab(30f, 32f, 3f, 8f, "Concrete", true);
        Pane(false, 0f, 13f, 17f);
        Pane(false, 0f, 20f, 24f);
        Pane(false, 18f, 12.5f, 14.5f);
        Stripe(4f, 8f, 1.6f, false);
        Stripe(29.7f, 5.5f, 2.8f, true);
        Stripe(30f, 14.8f, 1.6f, true);

        FurnishRoom("Reception", new Vector3(0f, 0f, 0f), new Vector3(8f, Height, 8f), () =>
        {
            CeilingLamp(new Vector3(4f, 0f, 4f), true);
            MakeLight("Safe Light", LightType.Point, new Color(1f, 0.88f, 0.7f), 8f, 11f, level, new Vector3(4f, 2.4f, 4f));
            Solid("Desk", new Vector3(6.7f, 0f, 4.5f), 90f);
            Place("OfficeChair", new Vector3(5.7f, 0f, 4.6f), 250f);
            Place("Monitor", new Vector3(6.8f, 0.76f, 3.9f), 270f);
            foreach (float z in new[] { 2.4f, 3.4f, 4.4f }) Place("OfficeChair", new Vector3(0.8f, 0f, z), 90f + Range(-12f, 12f));
            Solid("Shelf", new Vector3(1.4f, 0f, 7.45f), 0f);
            Place("Papers", new Vector3(2.6f, 0f, 5.8f), 20f);
        });
        FurnishRoom("Corridor", new Vector3(0f, 0f, 8f), new Vector3(30f, Height, 11f), () =>
        {
            foreach (float x in new[] { 3f, 9f, 15f, 21f }) CeilingLamp(new Vector3(x, 0f, 9.5f), x == 9f || x == 21f);
            foreach (float x in new[] { 9f, 21f }) MakeLight("Corridor Light", LightType.Point, new Color(0.8f, 0.9f, 1f), 5f, 9f, level, new Vector3(x, 2.5f, 9.5f));
            Topple("OfficeChair", new Vector3(17.4f, 0f, 9.9f), 60f);
            Place("Papers", new Vector3(6f, 0f, 9.4f), 100f);
            MakeCobweb(new Vector3(0.2f, Height, 9.5f), Vector3.right, 1.2f);
        });
        FurnishRoom("Cubicles", new Vector3(0f, 0f, 11f), new Vector3(18f, Height, 27f), FurnishCubicles);
        FurnishRoom("Break Room", new Vector3(8f, 0f, 0f), new Vector3(18f, Height, 8f), () =>
        {
            Solid("CanteenTable", new Vector3(12.8f, 0f, 3.5f), 0f);
            Solid("Shelf", new Vector3(16f, 0f, 0.55f), 180f);
            Solid("Sink", new Vector3(13f, 0f, 0.22f), 0f);
            Solid("Locker", new Vector3(17.5f, 0f, 3f), 270f);
            Solid("Locker", new Vector3(17.5f, 0f, 4f), 270f);
            Place("Cocoon", new Vector3(9.4f, Height, 6.4f), 40f, 0.9f);
            MakeBulb(new Vector3(12.8f, Height, 4f), 0.55f, 9f);
            MakeCobweb(new Vector3(8.2f, Height, 3f), Vector3.right, 1.5f);
        });
        FurnishRoom("Server Room", new Vector3(18f, 0f, 0f), new Vector3(26f, Height, 8f), () =>
        {
            // Two rows of cabinets, with small lights on them
            foreach (float z in new[] { 2.6f, 5.2f })
                for (int i = 0; i < 4; i++) Solid("Locker", new Vector3(20.2f + i * 0.95f, 0f, z), 0f);
            MakeLight("Server Lights", LightType.Point, new Color(0.25f, 0.6f, 1f), 4f, 6f, level, new Vector3(21.5f, 1.7f, 3.9f));
            MakeAlarm(new Vector3(25.78f, 2.3f, 6f), Vector3.left);
            MakeScreen(new Vector3(18.22f, 1.6f, 4.4f), Vector3.right);
        });
        FurnishRoom("Meeting Room", new Vector3(18f, 0f, 11f), new Vector3(26f, Height, 18f), () =>
        {
            Solid("Desk", new Vector3(21.2f, 0f, 14.6f), 0f);
            Solid("Desk", new Vector3(22.8f, 0f, 14.6f), 0f);
            foreach (float x in new[] { 20.8f, 22f, 23.2f })
            {
                Place("OfficeChair", new Vector3(x, 0f, 13.6f), Range(-25f, 25f));
                Place("OfficeChair", new Vector3(x, 0f, 15.7f), 180f + Range(-25f, 25f));
            }
            Place("Papers", new Vector3(21.4f, 0.765f, 14.6f), 40f, 0.6f);
            MakeScreen(new Vector3(22f, 1.6f, 17.72f), Vector3.back);
            MakeBulb(new Vector3(22f, Height, 14.6f), 0.7f, 8f);
            MakeCobweb(new Vector3(25.8f, Height, 13f), Vector3.left, 1.5f);
        });
        FurnishRoom("Boss's Office", new Vector3(18f, 0f, 18f), new Vector3(26f, Height, 27f), () =>
        {
            Solid("Desk", new Vector3(22f, 0f, 24.6f), 180f, 1.15f);
            Place("OfficeChair", new Vector3(22.1f, 0f, 25.8f), 190f, 1.1f);
            Place("Monitor", new Vector3(21.6f, 0.87f, 24.6f), 10f);
            Solid("Bookcase", new Vector3(20.2f, 0f, 18.5f), 0f);
            Solid("Bookcase", new Vector3(23.4f, 0f, 18.5f), 0f);
            Solid("Drawers", new Vector3(19f, 0f, 26.4f), 180f, 0.6f);
            Place("EggSacs", new Vector3(25.2f, 0f, 19.2f), 80f, 1.2f);
            MakeBulb(new Vector3(22f, Height, 22f), 0.45f, 9f);
            MakeCobweb(new Vector3(22f, Height, 26.8f), Vector3.back, 1.8f);
        });
        FurnishRoom("Store Room", new Vector3(30f, 0f, 11f), new Vector3(38f, Height, 20f), () =>
        {
            Solid("Crate", new Vector3(37f, 0f, 12.2f), 5f, 1.5f);
            Solid("Crate", new Vector3(35.4f, 0f, 12.1f), -8f, 1.3f);
            Solid("LongCrate", new Vector3(33.8f, 0f, 19.2f), 3f);
            Solid("Shelf", new Vector3(34f, 0f, 15.6f), 90f);
            Solid("Barrel", new Vector3(37.2f, 0f, 14f), 10f);
            Place("Planks", new Vector3(32f, 0f, 17.4f), 60f);
            MakeBulb(new Vector3(33f, Height, 14f), 0.6f, 9f);
        });
        FurnishRoom("East Hall", new Vector3(26f, 0f, 0f), new Vector3(30f, Height, 27f), () =>
        {
            foreach (float z in new[] { 5.5f, 13f, 20f }) CeilingLamp(new Vector3(28f, 0f, z), z != 13f);
            MakeLight("Exit Hall Light", LightType.Point, new Color(0.8f, 0.9f, 1f), 5f, 9f, level, new Vector3(28f, 2.5f, 5.5f));
            MakeLight("North Hall Light", LightType.Point, new Color(0.8f, 0.9f, 1f), 4f, 9f, level, new Vector3(28f, 2.5f, 20f));
            Solid("Crate", new Vector3(29.2f, 0f, 1f), 10f, 1.2f);
            Place("Papers", new Vector3(27.6f, 0f, 17f), 10f);
            MakeCobweb(new Vector3(28f, Height, 26.8f), Vector3.back, 1.5f);
        });
    }

    static void FurnishCubicles()
    {
        // Three rows of three. Each has walls on three sides and is open to the south.
        int count = 0;
        foreach (float z in new[] { 15.6f, 20.6f, 25.3f })
            foreach (float x in new[] { 3.4f, 8.6f, 13.9f })
            {
                if (x < 5f && z > 25f) continue; // room for the fuse
                var walls = new MeshBuilder();
                walls.Box(new Vector3(-1.45f, 0f, 0.62f), new Vector3(1.45f, 1.45f, 0.70f));
                walls.Box(new Vector3(-1.45f, 0f, -1.2f), new Vector3(-1.37f, 1.45f, 0.62f));
                walls.Box(new Vector3(1.37f, 0f, -1.2f), new Vector3(1.45f, 1.45f, 0.62f));
                MakeSolid("Cubicle", walls, "Fabric", new Vector3(x, 0f, z), true);
                Vector3 at = new Vector3(x, 0f, z + 0.1f);
                Solid("Desk", at, 0f);
                Vector3 seat = at + new Vector3(Range(-0.2f, 0.3f), 0f, -0.9f);
                if (count == 3) Topple("OfficeChair", seat + Vector3.back * 0.3f, 210f);
                else Place("OfficeChair", seat, Range(-60f, 60f));
                if (count % 3 != 1) Place("Monitor", at + new Vector3(0.25f, 0.76f, 0.12f), 180f + Range(-20f, 20f));
                if (count % 2 == 0) Place("Papers", at + new Vector3(-0.35f, 0.765f, 0f), Range(0f, 360f), 0.6f);
                count++;
            }
        foreach (float x in new[] { 6f, 12f })
            foreach (float z in new[] { 13f, 18f, 23f }) CeilingLamp(new Vector3(x, 0f, z), x == 6f && z == 18f);
        MakeLight("Cubicle Light", LightType.Point, new Color(0.8f, 0.9f, 1f), 11f, 13f, level, new Vector3(6f, 2.5f, 18f));
        MakeBulb(new Vector3(14.4f, Height, 13.4f), 0.5f, 9f);
        // Moonlight through the windows
        foreach (float z in new[] { 15f, 22f })
        {
            Light moon = MakeLight("Moonlight", LightType.Spot, new Color(0.6f, 0.73f, 1f), 55f, 20f, level, new Vector3(0.5f, 2.7f, z));
            moon.transform.LookAt(new Vector3(11f, 0f, z + 1f));
            moon.spotAngle = 95f;
            moon.innerSpotAngle = 25f;
        }
        Place("Papers", new Vector3(6f, 0f, 22.6f), 40f);
        Place("Papers", new Vector3(11.4f, 0f, 14f), 160f);
        Place("Cocoon", new Vector3(16.4f, Height, 24.8f), 20f, 0.85f);
        MakeCobweb(new Vector3(9f, Height, 26.8f), Vector3.back, 1.9f);
        MakeCobweb(new Vector3(17.8f, Height, 19.6f), Vector3.left, 1.6f);
    }
}
