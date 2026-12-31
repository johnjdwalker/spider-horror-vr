using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The dungeon, and the skeleton that is locked up in the middle of it.</summary>
public static partial class HorrorLevelBuilder
{
    // ---------- The dungeon ----------
    //
    //   z 48  +----------+-------------+----------+
    //         |  cells   |   cellar    | cave-in  |
    //   z 36  +--  ---  -+-----   -----+--  ---  -+
    //         |            north passage         EXIT
    //   z 32  +---  --+  +-----   -----+  +--  ---+
    //         | guards|  |             |  | crypt |
    //   z 24  +-----  |  |  THE CAGE   |  |  -----+
    //         |torture|  |             |  | crypt |
    //   z 16  +---  --+  +-----   -----+  +--  ---+
    //         |            south passage          |
    //   z 12  +-  --  -+------   ------+-  ---  --+
    //         |  cells |  safe (start) | storage  |
    //   z 0   +--------+---------------+----------+
    //       x 0  12  16 18            30 32  36   48

    const float Deep = 48f;
    static readonly Vector3 CageAt = new Vector3(24f, 0f, 24f);

    static readonly Map Dungeon = new Map
    {
        Scene = "Dungeon",
        Height = 3.2f,
        Start = new Vector3(24f, 0f, 2.4f),
        Exit = new Vector3(Deep, 0f, 34f),
        SafeRoom = new Bounds(new Vector3(24f, 1.5f, 6f), new Vector3(12.2f, 6f, 12.4f)),
        Ambient = new Color(0.165f, 0.155f, 0.15f),
        Fog = new Color(0.008f, 0.007f, 0.006f),
        FogDensity = 0.03f,
        Ceiling = "Stone",
        LurkerName = "skeleton",
        IsSkeleton = true,
        Warning = "A skeleton is locked up in the middle.\nYour first fuse or generator opens its cage.\nThen it always knows where you are.",
        Build = BuildDungeon,
        LooseThings = () =>
        {
            foreach (var (x, z) in new[] { (20.2f, 9.6f), (27.9f, 9.8f) }) Drop("Mug", x, 0.06f, z, 0.35f);
            foreach (var (x, z) in new[] { (19.4f, 2.2f), (4.6f, 14.2f), (34.2f, 20f), (14.2f, 30.6f), (22f, 38.4f), (40.6f, 45.4f) }) Drop("Bottle", x, 0.16f, z, 0.4f);
            foreach (var (x, z) in new[] { (28.6f, 4.4f), (44.6f, 33.2f), (9.6f, 26.2f) }) Drop("LooseBrick", x, 0.06f, z, 1.6f);
        },
        Fuses = new[]
        {
            new Vector3(1.4f, 0f, 1.6f),   // the last cell of the south-west
            new Vector3(46.5f, 0f, 1.5f),  // the far corner of the storage room
            new Vector3(1.4f, 0f, 46.4f),  // the last cell of the north-west
            new Vector3(46.5f, 0f, 46.4f), // behind the cave-in
        },
        Bones = new[]
        {
            new Vector3(1.5f, 0f, 22.4f),  // the torture chamber
            new Vector3(46.4f, 0f, 25.6f), // the crypt
            new Vector3(24f, 0f, 46.5f),   // the cellar
        },
        Batteries = new[] { new Vector3(16.6f, 0f, 1.4f), new Vector3(31.4f, 0f, 10.7f), new Vector3(10.7f, 0f, 30.7f), new Vector3(37.3f, 0f, 17.3f), new Vector3(17.4f, 0f, 46.6f), new Vector3(33.4f, 0f, 46.6f) },
        HidingSpots = new[]
        {
            new Vector3(6f, 0f, 9f), new Vector3(41f, 0f, 9f), new Vector3(14f, 0f, 20f), new Vector3(34f, 0f, 28f), new Vector3(6f, 0f, 20f), new Vector3(42f, 0f, 20f), new Vector3(6f, 0f, 28f), new Vector3(42f, 0f, 28f),
            new Vector3(8f, 0f, 39f), new Vector3(24f, 0f, 41f), new Vector3(41f, 0f, 41f), new Vector3(24f, 0f, 34f), new Vector3(4f, 0f, 34f), new Vector3(4f, 0f, 14f),
        },
        // The first one is inside the cage.
        Lurks = new[]
        {
            (CageAt + Vector3.back * 0.62f, 180f), (new Vector3(6f, 0f, 9f), 90f), (new Vector3(42f, 0f, 9f), 270f), (new Vector3(6f, 0f, 28.4f), 90f), (new Vector3(42f, 0f, 20f), 270f), (new Vector3(8f, 0f, 41f), 180f), (new Vector3(40f, 0f, 41f), 180f), (new Vector3(24f, 0f, 41f), 180f),
        },
        Places = new[]
        {
            ("Safe room door", new Vector3(24f, 0f, 14f)), ("South-west cells", new Vector3(9f, 0f, 9f)), ("Storage", new Vector3(39f, 0f, 8f)), ("The cage", new Vector3(24f, 0f, 18.6f)), ("Torture chamber", new Vector3(6f, 0f, 20f)),
            ("Guard room", new Vector3(6f, 0f, 28f)), ("Crypt", new Vector3(41f, 0f, 21f)), ("Cellar", new Vector3(24f, 0f, 40f)), ("North-west cells", new Vector3(9f, 0f, 39.4f)), ("Exit", new Vector3(44f, 0f, 34f)),
        },
    };

    static void BuildDungeon()
    {
        const string wall = "Stone";
        const float door = 2.5f;
        Slab(0f, Deep, 0f, Deep, "DungeonFloor", true);
        WallAlongX(0f, 0f, Deep, wall);
        WallAlongX(Deep, 0f, Deep, wall);
        WallAlongZ(0f, 0f, Deep, wall);
        WallAlongZ(Deep, 0f, Deep, wall, Doorway(32.6f, 35.4f, 2.8f));

        // The passages, with the rooms to the south of them and to the north
        WallAlongX(12f, 0f, Deep, wall, Doorway(3f, 5.4f, door), Doorway(12.4f, 14.8f, door), Doorway(22.8f, 25.2f, door), Doorway(33f, 35.4f, door), Doorway(43f, 45.4f, door));
        WallAlongZ(18f, 0f, 12f, wall);
        WallAlongZ(30f, 0f, 12f, wall);
        WallAlongX(36f, 0f, Deep, wall, Doorway(3f, 5.4f, door), Doorway(11.4f, 13.8f, door), Doorway(22.4f, 25.6f, door), Doorway(34.6f, 37f, door), Doorway(43f, 45.4f, door));
        WallAlongZ(16f, 36f, Deep, wall, Doorway(41f, 43.4f, door));
        WallAlongZ(32f, 36f, Deep, wall, Doorway(41f, 43.4f, door));

        // Two rooms on the west side and two on the east side, each with three ways out
        foreach (float x0 in new[] { 0f, 36f })
        {
            float way = x0 == 0f ? 5f : 40.8f, between = x0 == 0f ? 8f : 38f;
            WallAlongX(16f, x0, x0 + 12f, wall, Doorway(way, way + 2.4f, door));
            WallAlongX(32f, x0, x0 + 12f, wall, Doorway(way, way + 2.4f, door));
            WallAlongX(24f, x0, x0 + 12f, wall, Doorway(between, between + 2.4f, door));
            WallAlongZ(x0 == 0f ? 12f : 36f, 16f, 32f, wall, Doorway(19f, 21.4f, door), Doorway(27f, 29.4f, door));
        }

        // The hall in the middle: a way in on every side, and four pillars to run around
        foreach (float z in new[] { 16f, 32f }) WallAlongX(z, 16f, 32f, wall, Doorway(22.4f, 25.6f, 2.8f));
        foreach (float x in new[] { 16f, 32f }) WallAlongZ(x, 16f, 32f, wall, Doorway(22.4f, 25.6f, 2.8f));
        foreach (float x in new[] { 19.6f, 28.4f })
            foreach (float z in new[] { 19.6f, 28.4f }) Pillar(x, z);

        Stripe(Deep - 0.4f, 34f, 2.8f, true);
        Stripe(24f, 12f, 2.4f, false);

        FurnishDungeon();
        Light gloom = MakeLight("Gloom", LightType.Directional, new Color(0.55f, 0.6f, 0.75f), 0.16f, 10f, level, Vector3.zero);
        gloom.transform.rotation = Quaternion.Euler(55f, 30f, 0f);
    }

    static void Pillar(float x, float z)
    {
        Block("Pillar", "Stone", level, new Vector3(x - 0.45f, 0f, z - 0.45f), new Vector3(x + 0.45f, Height, z + 0.45f));
        Block("Pillar Foot", "Stone", level, new Vector3(x - 0.6f, 0f, z - 0.6f), new Vector3(x + 0.6f, 0.3f, z + 0.6f));
        Block("Pillar Top", "Stone", level, new Vector3(x - 0.6f, Height - 0.35f, z - 0.6f), new Vector3(x + 0.6f, Height, z + 0.6f));
    }

    /// <summary>On a wall, with the way it sticks out.</summary>
    static void Torch(float x, float z, Vector3 outward, float brightness = 7f)
    {
        Quaternion turn = Quaternion.LookRotation(outward);
        Vector3 at = new Vector3(x, 1.85f, z) + outward * (WallThickness / 2f);
        Place("WallTorch", at, turn.eulerAngles.y);
        GameObject flame = MakeModel("Flame", level);
        flame.transform.SetPositionAndRotation(at + turn * new Vector3(0f, 0.15f, 0.182f), turn);
        Light light = MakeLight("Torch Light", LightType.Point, new Color(1f, 0.58f, 0.24f), brightness, 8.5f, flame.transform, new Vector3(0f, 0.2f, 0.12f));
        var flicker = light.gameObject.AddComponent<BulbFlicker>();
        var data = new SerializedObject(flicker);
        data.FindProperty("glass").objectReferenceValue = flame.GetComponentInChildren<Renderer>();
        data.FindProperty("damage").floatValue = 0.12f;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>A wall of bars, 3 m wide for each step.</summary>
    static void Bars(float x, float z, bool alongX, float length = 3f)
    {
        GameObject bars = Place("BarsPanel", new Vector3(x, 0f, z), alongX ? 0f : 90f);
        bars.transform.localScale = new Vector3(length / 3f, 1f, 1f);
        AddBox(bars);
    }

    static void FurnishDungeon()
    {
        FurnishRoom("Start", new Vector3(18f, 0f, 0f), new Vector3(30f, 3f, 12f), () =>
        {
            Torch(20.6f, 12f, Vector3.back, 9f);
            Torch(27.4f, 12f, Vector3.back, 9f);
            Torch(24f, 0f, Vector3.forward, 7f);
        });
        Solid("Barrel", new Vector3(18.9f, 0f, 0.9f), 20f);
        Solid("Barrel", new Vector3(19.8f, 0f, 0.8f), 80f);
        Solid("LongCrate", new Vector3(28.9f, 0f, 9.6f), 90f);
        Solid("CanteenTable", new Vector3(20.2f, 0f, 9.4f), 90f);

        // The hall, with its cage
        FurnishRoom("Hall", new Vector3(16f, 0f, 16f), new Vector3(32f, 3f, 32f), () =>
        {
            Torch(18.6f, 16f, Vector3.forward);
            Torch(29.4f, 32f, Vector3.back);
            Torch(16f, 29.6f, Vector3.right);
            Torch(32f, 18.4f, Vector3.left);
        });
        MakeCage();
        foreach (var (x, z, yaw) in new[] { (17.3f, 17.2f, 40f), (30.6f, 30.8f, 220f) }) Place("BonePile", new Vector3(x, 0f, z), yaw);
        foreach (var (x, z) in new[] { (16.2f, 20f), (16.2f, 27.6f) }) MakeCobweb(new Vector3(x, Height, z), Vector3.right, 1.5f);

        // Cells in the south-west and the north-west. Their doors have been open for a long time.
        FurnishRoom("South-west", new Vector3(0f, 0f, 0f), new Vector3(18f, 3f, 12f), () =>
        {
            Torch(9f, 12f, Vector3.back);
            Torch(18f, 7.4f, Vector3.left);
        });
        FurnishRoom("North-west", new Vector3(0f, 0f, 36f), new Vector3(16f, 3f, 48f), () =>
        {
            Torch(8.4f, 36f, Vector3.forward);
            Torch(16f, 45.6f, Vector3.left);
        });
        foreach (var (back, front, into) in new[] { (0.2f, 4.4f, 1f), (47.8f, 43.6f, -1f) })
        {
            foreach (float x in new[] { 4.6f, 9.2f, 13.8f }) Bars(x, (back + front) / 2f, false, 4.2f);
            foreach (float x in new[] { 0.95f, 5.55f, 10.15f }) Bars(x, front, true, 1.5f);
            foreach (float x in new[] { 3.95f, 8.55f, 13.15f }) Bars(x, front, true, 1.3f);
            Place("Shackles", new Vector3(6.9f, 2.4f, back), into > 0f ? 0f : 180f);
            Place("Shackles", new Vector3(11.5f, 2.4f, back), into > 0f ? 0f : 180f);
            Place("BonePile", new Vector3(7.8f, 0f, back + into * 0.8f), 130f * into);
            Place("Planks", new Vector3(12f, 0f, back + into * 1.2f), 20f);
        }

        // Storage
        FurnishRoom("Storage", new Vector3(30f, 0f, 0f), new Vector3(48f, 3f, 12f), () =>
        {
            Torch(38f, 0f, Vector3.forward);
            Torch(39.4f, 12f, Vector3.back);
        });
        foreach (var (x, z) in new[] { (31.2f, 0.9f), (32.1f, 0.8f), (31.3f, 1.8f), (43f, 0.9f), (43.9f, 1f), (47f, 6.4f), (47.1f, 7.3f) }) Solid("Barrel", new Vector3(x, 0f, z), Range(0f, 360f));
        foreach (var (x, z, yaw, scale) in new[] { (35.6f, 5.4f, 8f, 1.5f), (36.9f, 5.2f, -12f, 1.2f), (35.7f, 6.7f, 40f, 1.1f), (42.4f, 6.8f, 70f, 1.6f), (43.7f, 7.2f, 12f, 1.1f) }) Solid("Crate", new Vector3(x, 0f, z), yaw, scale);
        Solid("LongCrate", new Vector3(38.8f, 0f, 3f), 85f);
        MakeCobweb(new Vector3(47.8f, Height, 9.6f), Vector3.left, 1.6f);

        // The torture chamber, and the guards' room behind it
        FurnishRoom("Torture", new Vector3(0f, 0f, 16f), new Vector3(12f, 3f, 24f), () => Torch(0f, 18.4f, Vector3.right));
        FurnishRoom("Guards", new Vector3(0f, 0f, 24f), new Vector3(12f, 3f, 32f), () => Torch(0f, 28f, Vector3.right));
        Solid("OperatingTable", new Vector3(3.4f, 0f, 19.8f), 90f);
        foreach (float x in new[] { 2.8f, 4.4f }) Place("Shackles", new Vector3(x, 2.5f, 23.8f), 180f);
        Place("BonePile", new Vector3(10.6f, 0f, 17.4f), 75f);
        Bars(9.6f, 18.2f, false, 2.6f);
        Solid("CanteenTable", new Vector3(4.2f, 0f, 28f), 0f);
        Solid("Bookcase", new Vector3(2.4f, 0f, 24.45f), 0f);
        Solid("Barrel", new Vector3(1f, 0f, 31f), 50f);
        Solid("Barrel", new Vector3(1.9f, 0f, 31.2f), 10f);

        // The crypt
        FurnishRoom("Crypt", new Vector3(36f, 0f, 16f), new Vector3(48f, 3f, 24f), () => Torch(48f, 20f, Vector3.left));
        FurnishRoom("Far Crypt", new Vector3(36f, 0f, 24f), new Vector3(48f, 3f, 32f), () => Torch(48f, 29.6f, Vector3.left));
        foreach (var (x, z, yaw) in new[] { (45.9f, 17.9f, 90f), (45.9f, 22f, 90f), (41.6f, 28f, 0f), (44f, 28f, 0f) }) Solid("Coffin", new Vector3(x, 0f, z), yaw);
        Place("BonePile", new Vector3(37.2f, 0f, 30.6f), 160f);
        Place("BonePile", new Vector3(43.6f, 0f, 16.9f), 10f);
        MakeCobweb(new Vector3(47.8f, Height, 25.4f), Vector3.left, 1.7f);
        MakeCobweb(new Vector3(38f, Height, 23.8f), Vector3.back, 1.4f);

        // The cellar
        FurnishRoom("Cellar", new Vector3(16f, 0f, 36f), new Vector3(32f, 3f, 48f), () =>
        {
            Torch(20.4f, 36f, Vector3.forward);
            Torch(28f, 48f, Vector3.back);
        });
        foreach (float x in new[] { 19.4f, 28.6f })
            for (int i = 0; i < 4; i++) Solid("Barrel", new Vector3(x, 0f, 41.6f + i * 0.95f), Range(0f, 360f), 1.15f);
        Solid("Shelf", new Vector3(30.9f, 0f, 38.4f), 90f);
        Solid("Shelf", new Vector3(17.1f, 0f, 38.6f), 90f);
        MakeCobweb(new Vector3(16.2f, Height, 37.6f), Vector3.right, 1.5f);

        // Where the roof came down
        FurnishRoom("Cave-in", new Vector3(32f, 0f, 36f), new Vector3(48f, 3f, 48f), () =>
        {
            Torch(40f, 36f, Vector3.forward);
            Torch(32f, 45.8f, Vector3.right);
        });
        Solid("RubbleBig", new Vector3(41.4f, 0f, 44.2f), 30f, 1.1f);
        Solid("Boulder", new Vector3(43.9f, 0f, 45.9f), 80f, 0.9f);
        Solid("Boulder", new Vector3(37.8f, 0f, 46f), 200f, 0.7f);
        foreach (var (x, z, yaw) in new[] { (38.6f, 43.4f, 10f), (44.6f, 42.6f, 120f), (35f, 40f, 60f) }) Place("Rubble", new Vector3(x, 0f, z), yaw, 1.2f);

        // The passages
        FurnishRoom("South Passage", new Vector3(0f, 0f, 12f), new Vector3(48f, 3f, 16f), () =>
        {
            Torch(9.8f, 16f, Vector3.back, 6f);
            Torch(38.6f, 16f, Vector3.back, 6f);
        });
        FurnishRoom("North Passage", new Vector3(0f, 0f, 32f), new Vector3(48f, 3f, 36f), () =>
        {
            Torch(9.6f, 32f, Vector3.forward, 6f);
            Torch(29.4f, 36f, Vector3.back, 6f);
            Torch(46f, 36f, Vector3.back, 7f);
        });
        FurnishRoom("West Passage", new Vector3(12f, 0f, 16f), new Vector3(16f, 3f, 32f), () => Torch(12f, 24.2f, Vector3.right, 6f));
        FurnishRoom("East Passage", new Vector3(32f, 0f, 16f), new Vector3(36f, 3f, 32f), () => Torch(36f, 24.2f, Vector3.left, 6f));
        Place("Rubble", new Vector3(1.4f, 0f, 13.2f), 50f);
        Place("BonePile", new Vector3(47f, 0f, 14.8f), 260f);
        Solid("Crate", new Vector3(0.9f, 0f, 35f), 12f, 1.2f);
    }

    static Transform cageDoor;

    /// <summary>
    /// The bars are solid, so the skeleton's paths only lead out through the gap in front. The door is kept out of the level,
    /// because the paths are worked out while it is still shut.
    /// </summary>
    static void MakeCage()
    {
        GameObject cage = MakeModel("Cage", level);
        cage.transform.SetPositionAndRotation(CageAt, Quaternion.Euler(0f, 180f, 0f));
        void Side(Vector3 middle, Vector3 size)
        {
            var box = cage.AddComponent<BoxCollider>();
            box.center = middle;
            box.size = size;
        }
        Side(new Vector3(0f, 1.35f, -1.2f), new Vector3(2.5f, 2.7f, 0.1f));
        foreach (float s in new[] { -1f, 1f })
        {
            Side(new Vector3(1.2f * s, 1.35f, 0f), new Vector3(0.1f, 2.7f, 2.5f));
            Side(new Vector3(0.93f * s, 1.35f, 1.2f), new Vector3(0.56f, 2.7f, 0.1f));
        }
        cageDoor = MakePoint("Cage Door", game.transform, Vector3.zero);
        cageDoor.SetPositionAndRotation(cage.transform.TransformPoint(new Vector3(-0.65f, 0f, 1.2f)), cage.transform.rotation);
        MakeModel("CageDoor", cageDoor);
        var shut = cageDoor.gameObject.AddComponent<BoxCollider>();
        shut.center = new Vector3(0.65f, 1.3f, 0f);
        shut.size = new Vector3(1.3f, 2.5f, 0.08f);
        MakeLight("Cage Light", LightType.Point, new Color(1f, 0.25f, 0.12f), 2.2f, 4.5f, level, CageAt + Vector3.up * 2.5f);
    }

    static SkeletonLook MakeSkeleton(Transform parent)
    {
        Transform figure = new GameObject("Skeleton Body").transform;
        figure.SetParent(parent, false);
        Transform hip = Part("SkBody", figure, new Vector3(0f, 0.97f, 0f)), head = Part("SkHead", hip, new Vector3(0f, 0.615f, 0.004f)), jaw = Part("SkJaw", head, new Vector3(0f, 0.052f, 0.022f));
        var limbs = new Dictionary<string, List<Object>> { ["upper"] = new List<Object>(), ["fore"] = new List<Object>(), ["thigh"] = new List<Object>(), ["shin"] = new List<Object>() };
        foreach (float side in new[] { -1f, 1f })
        {
            Transform upper = Part("SkUpper", hip, new Vector3(side * 0.185f, 0.485f, 0f)), thigh = Part("SkThigh", hip, new Vector3(side * 0.088f, -0.07f, 0f));
            limbs["upper"].Add(upper);
            limbs["fore"].Add(Part("SkFore", upper, new Vector3(0f, -0.285f, 0f)));
            limbs["thigh"].Add(thigh);
            limbs["shin"].Add(Part("SkShin", thigh, new Vector3(0f, -0.43f, 0f)));
        }
        var look = figure.gameObject.AddComponent<SkeletonLook>();
        Assign(look, ("hip", hip), ("head", head), ("jaw", jaw));
        foreach (var (name, parts) in limbs) AssignList(look, name, parts);
        return look;
    }
}
