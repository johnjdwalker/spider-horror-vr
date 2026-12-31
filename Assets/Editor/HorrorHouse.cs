using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>A normal house, where one of the people in it is not a player.</summary>
public static partial class HorrorLevelBuilder
{
    // ---------- The house ----------
    //
    //   z 18  +----------------+-----------+-----------+
    //         |  living room   |  kitchen  |  laundry  |
    //         |               open        door         |
    //   z 9   |                |           +---door----+
    //   z 8.4 +---open---------+---open----+           |
    //   z 6   |          hall             door garage  EXIT
    //         +-door-+-door-+-door---------+           |
    //         | your | bath |  bedroom     |           |
    //   z 0   | room |      |              |           |
    //         +------+------+--------------+-----------+
    //       x 0      7     11.5            19          27

    static readonly Map House = new Map
    {
        Scene = "House",
        Height = 2.7f,
        Start = new Vector3(4.6f, 0f, 1.6f),
        Exit = new Vector3(27f, 0f, 4.5f),
        SafeRoom = new Bounds(new Vector3(3.5f, 1.5f, 3f), new Vector3(7.2f, 6f, 6.1f)),
        Ambient = new Color(0.2f, 0.19f, 0.185f),
        Fog = new Color(0.012f, 0.013f, 0.018f),
        FogDensity = 0.022f,
        Ceiling = "HouseCeiling",
        LurkerName = "imposter",
        IsImposter = true,
        Warning = "One of the people in this house is NOT a player. Squeeze grip on it to catch it.\nIt can copy your voice. Nothing is kept after the round.",
        Build = BuildHouse,
        LooseThings = () =>
        {
            foreach (var (x, z) in new[] { (13f, 16.9f), (14.1f, 16.9f) }) Drop("Mug", x, 1.03f, z, 0.35f);
            Drop("Mug", 5.6f, 0.55f, 13.6f, 0.35f);
            Drop("Bottle", 5.1f, 0.62f, 13.8f, 0.4f);
            Drop("Bottle", 15.6f, 0.96f, 12.2f, 0.4f);
            foreach (var (x, z) in new[] { (25.8f, 1.2f), (20f, 7.8f), (24f, 16.9f) }) Drop("TinCan", x, 0.08f, z, 0.3f);
            Drop("Wrench", 21.2f, 0.05f, 6.2f, 0.7f);
            Drop("Doll", 17.6f, 0.1f, 1.4f, 0.4f);
        },
        Fuses = new[]
        {
            new Vector3(18f, 0f, 0.9f),    // the other bedroom
            new Vector3(1.1f, 0f, 16.9f),  // corner of the living room
            new Vector3(25.8f, 0f, 16.9f), // the laundry
            new Vector3(20f, 0f, 1.1f),    // the garage
        },
        Batteries = new[] { new Vector3(10.6f, 0f, 5.2f), new Vector3(18.2f, 0f, 9.2f), new Vector3(9.8f, 0f, 9.3f), new Vector3(20f, 0f, 16.8f), new Vector3(26.2f, 0f, 8f), new Vector3(12.3f, 0f, 0.9f) },
        HidingSpots = new[] { new Vector3(15f, 0f, 3.6f), new Vector3(3f, 0f, 11f), new Vector3(15f, 0f, 10.4f), new Vector3(22f, 0f, 14f), new Vector3(23f, 0f, 7f) },
        Lurks = new[]
        {
            (new Vector3(15.6f, 0f, 4.4f), 300f), (new Vector3(8.6f, 0f, 15.6f), 180f), (new Vector3(16.8f, 0f, 14.8f), 200f), (new Vector3(22.4f, 0f, 14.4f), 220f), (new Vector3(24f, 0f, 6.6f), 270f), (new Vector3(9f, 0f, 3.2f), 0f),
        },
        Places = new[]
        {
            ("Hall", new Vector3(8f, 0f, 7.2f)), ("Living room", new Vector3(4.2f, 0f, 10f)), ("Kitchen", new Vector3(14.8f, 0f, 9.8f)), ("Bathroom", new Vector3(8.8f, 0f, 4.8f)),
            ("Bedroom", new Vector3(13.2f, 0f, 4.4f)), ("Laundry", new Vector3(20.6f, 0f, 12.7f)), ("Garage", new Vector3(22.7f, 0f, 7.4f)), ("Exit", new Vector3(24.6f, 0f, 4.5f)),
        },
    };

    static void BuildHouse()
    {
        const string wall = "HouseWall";
        WallAlongX(0f, 0f, 27f, wall, Window(2.2f, 4.4f), Window(14f, 16.4f));
        WallAlongX(6f, 0f, 19f, wall, Doorway(3f, 4.4f, 2.2f), Doorway(8f, 9.3f, 2.2f), Doorway(13f, 14.3f, 2.2f));
        WallAlongX(8.4f, 0f, 19f, wall, Doorway(3f, 5.4f), Doorway(14f, 15.6f));
        WallAlongX(18f, 0f, 27f, wall, Window(2f, 5f), Window(7f, 9.4f), Window(13.6f, 15.6f));
        WallAlongZ(0f, 0f, 18f, wall, Window(10.6f, 13.6f));
        WallAlongZ(7f, 0f, 6f, wall);
        WallAlongZ(11.5f, 0f, 6f, wall);
        WallAlongZ(11f, 8.4f, 18f, wall, Doorway(11f, 14f));
        WallAlongZ(19f, 0f, 18f, wall, Doorway(6.6f, 7.9f, 2.2f), Doorway(12f, 13.4f, 2.2f));
        WallAlongX(9f, 19f, 27f, "Plaster", Doorway(22f, 23.4f, 2.2f));
        WallAlongZ(27f, 0f, 18f, "Plaster", Doorway(3.1f, 5.9f, 2.8f - 0.1f));
        foreach (var (x0, x1, z0, z1, floor) in new[]
        {
            (0f, 7f, 0f, 6f, "OfficeCarpet"), (7f, 11.5f, 0f, 6f, "BigTile"), (11.5f, 19f, 0f, 6f, "OfficeCarpet"), (0f, 19f, 6f, 8.4f, "WoodFloor"), (0f, 11f, 8.4f, 18f, "WoodFloor"),
            (11f, 19f, 8.4f, 18f, "BigTile"), (19f, 27f, 0f, 9f, "Concrete"), (19f, 27f, 9f, 18f, "BigTile"), (27f, 30f, 2f, 7f, "Concrete"),
        }) Slab(x0, x1, z0, z1, floor, true);
        Pane(true, 0f, 2.2f, 4.4f);
        Pane(true, 0f, 14f, 16.4f);
        Pane(true, 18f, 2f, 5f);
        Pane(true, 18f, 7f, 9.4f);
        Pane(true, 18f, 13.6f, 15.6f);
        Pane(false, 0f, 10.6f, 13.6f);
        Stripe(26.7f, 4.5f, 2.8f, true);

        // Skirting boards, so that the walls don't just stop
        void Board(float x0, float z0, float x1, float z1) => Block("Skirting", "White", level, new Vector3(x0, 0f, z0), new Vector3(x1, 0.11f, z1), false);
        foreach (var (x0, x1, z) in new[] { (0.2f, 3f, 8.62f), (5.4f, 10.8f, 8.62f), (0.2f, 10.8f, 17.78f), (0.2f, 3f, 6.22f), (4.4f, 8f, 6.22f), (9.3f, 13f, 6.22f), (14.3f, 18.8f, 6.22f), (0.2f, 3f, 8.18f), (5.4f, 14f, 8.18f), (15.6f, 18.8f, 8.18f), (0.2f, 6.8f, 0.22f), (11.7f, 18.8f, 0.22f) })
            Board(x0, z - 0.02f, x1, z + 0.02f);
        foreach (var (x, z0, z1) in new[] { (0.22f, 0.2f, 5.8f), (6.78f, 0.2f, 5.8f), (0.22f, 8.6f, 17.8f), (10.78f, 8.6f, 11f), (10.78f, 14f, 17.8f), (11.72f, 0.2f, 5.8f), (18.78f, 0.2f, 5.8f) })
            Board(x - 0.02f, z0, x + 0.02f, z1);

        // Doors stand open against the walls. Hinge, then which way the door runs
        foreach (var (x, z, yaw) in new[] { (4.4f, 6.3f, 5f), (8f, 5.7f, 100f), (13f, 5.7f, 95f), (18.7f, 6.6f, 185f), (19.3f, 13.4f, 265f), (22f, 9.3f, 262f) }) Place("HouseDoor", new Vector3(x, 0f, z), yaw);

        Color warm = new Color(1f, 0.8f, 0.55f), cool = new Color(0.65f, 0.78f, 1f);
        FurnishRoom("Your Room", new Vector3(0f, 0f, 0f), new Vector3(7f, Height, 6f), () =>
        {
            Solid("HouseBed", new Vector3(1.3f, 0f, 1.35f), 0f);
            Solid("Wardrobe", new Vector3(6.4f, 0f, 1.4f), 270f);
            Solid("Desk", new Vector3(0.75f, 0f, 4.7f), 270f);
            Place("DiningChair", new Vector3(1.6f, 0f, 4.6f), 260f);
            Stand("FloorLamp", 2.6f, 0.6f, 0f, false);
            Curtains(true, 0.21f, 2.2f, 4.4f, 0f);
            Place("FamilyPicture", new Vector3(6.79f, 1.65f, 3.6f), 270f);
            MakeLight("Safe Light", LightType.Point, warm, 6f, 8f, level, new Vector3(3.4f, 2.3f, 3.2f));
        });
        FurnishRoom("Bathroom", new Vector3(7f, 0f, 0f), new Vector3(11.5f, Height, 6f), () =>
        {
            Solid("Bathtub", new Vector3(8.2f, 0f, 0.72f), 0f);
            Solid("Toilet", new Vector3(10.9f, 0f, 2.1f), 270f);
            Solid("Sink", new Vector3(11.28f, 0f, 3.6f), 270f);
            CeilingLamp(new Vector3(9.2f, 0f, 3f), true);
            MakeLight("Bathroom Light", LightType.Point, new Color(0.85f, 0.95f, 1f), 4f, 6f, level, new Vector3(9.2f, 2.3f, 3f));
        });
        FurnishRoom("Bedroom", new Vector3(11.5f, 0f, 0f), new Vector3(19f, Height, 6f), () =>
        {
            Solid("HouseBed", new Vector3(15.2f, 0f, 1.3f), 0f);
            Solid("Crib", new Vector3(18.2f, 0f, 4.8f), 270f);
            Solid("Wardrobe", new Vector3(12.2f, 0f, 3.2f), 90f);
            Solid("Drawers", new Vector3(16.8f, 0f, 5.4f), 180f);
            Curtains(true, 0.21f, 14f, 16.4f, 0f);
            Place("FamilyPicture", new Vector3(18.79f, 1.6f, 2.6f), 270f);
            MakeBulb(new Vector3(15.2f, Height, 3.2f), 0.55f, 5f);
        });
        FurnishRoom("Hall", new Vector3(0f, 0f, 6f), new Vector3(19f, Height, 8.4f), () =>
        {
            foreach (float x in new[] { 6.4f, 10.8f, 16.8f }) Place("FamilyPicture", new Vector3(x, 1.6f, 8.19f), 180f);
            Stand("HousePlant", 0.8f, 7.4f, 20f);
            Solid("Drawers", new Vector3(11.4f, 0f, 7.96f), 180f);
            foreach (float x in new[] { 3.6f, 10f, 16.4f }) CeilingLamp(new Vector3(x, 0f, 7.2f), x != 10f);
            MakeLight("Hall Light", LightType.Point, warm, 4f, 7f, level, new Vector3(3.6f, 2.3f, 7.2f));
            MakeLight("Hall Light", LightType.Point, warm, 4f, 7f, level, new Vector3(16.4f, 2.3f, 7.2f));
        });
        FurnishRoom("Living Room", new Vector3(0f, 0f, 8.4f), new Vector3(11f, Height, 18f), () =>
        {
            Solid("TvStand", new Vector3(5.4f, 0f, 17.4f), 180f);
            Solid("Sofa", new Vector3(5.4f, 0f, 12f), 0f);
            Solid("Sofa", new Vector3(1.4f, 0f, 14.4f), 90f, 0.85f);
            Solid("CoffeeTable", new Vector3(5.4f, 0f, 13.7f), 0f);
            Block("Rug", "HatBand", level, new Vector3(3.2f, 0f, 12.6f), new Vector3(7.6f, 0.012f, 15.6f), false);
            Solid("Bookcase", new Vector3(10.4f, 0f, 16f), 270f);
            Stand("FloorLamp", 8.3f, 12f, 0f);
            Stand("FloorLamp", 0.8f, 10f, 0f);
            Stand("HousePlant", 10.2f, 14.7f, 200f);
            Curtains(true, 17.79f, 2f, 5f, 180f);
            Curtains(true, 17.79f, 7f, 9.4f, 180f);
            Curtains(false, 0.21f, 10.6f, 13.6f, 90f);
            Place("FamilyPicture", new Vector3(0.21f, 1.65f, 15.6f), 90f);
            Place("FamilyPicture", new Vector3(8.4f, 1.6f, 8.61f), 0f);
            MakeLight("Lamp Light", LightType.Point, warm, 5f, 7f, level, new Vector3(8.3f, 1.75f, 12.3f));
            MakeLight("Lamp Light", LightType.Point, warm, 4f, 6f, level, new Vector3(1f, 1.75f, 10.2f));
            MakeLight("Tv Light", LightType.Point, cool, 2.4f, 5f, level, new Vector3(5.4f, 1.1f, 16.4f));
        });
        FurnishRoom("Kitchen", new Vector3(11f, 0f, 8.4f), new Vector3(19f, Height, 18f), () =>
        {
            Solid("KitchenCounter", new Vector3(13.4f, 0f, 17.48f), 180f);
            Solid("Stove", new Vector3(15f, 0f, 17.48f), 180f);
            Solid("KitchenCounter", new Vector3(16.6f, 0f, 17.48f), 180f);
            Solid("Fridge", new Vector3(18.4f, 0f, 17.4f), 180f);
            Solid("DiningTable", new Vector3(15f, 0f, 12.4f), 0f);
            foreach (var (x, z, yaw) in new[] { (14.5f, 11.6f, 0f), (15.5f, 11.5f, 8f), (14.5f, 13.3f, 176f) }) Place("DiningChair", new Vector3(x, 0f, z), yaw);
            Topple("DiningChair", new Vector3(17f, 0f, 14f), 130f);
            CeilingLamp(new Vector3(15f, 0f, 12.6f), true);
            MakeLight("Kitchen Light", LightType.Point, new Color(1f, 0.92f, 0.8f), 6f, 8f, level, new Vector3(15f, 2.3f, 13.4f));
        });
        FurnishRoom("Laundry", new Vector3(19f, 0f, 9f), new Vector3(27f, Height, 18f), () =>
        {
            foreach (float x in new[] { 22f, 22.75f, 23.5f }) Solid("Washer", new Vector3(x, 0f, 17.45f), 180f);
            Solid("Shelf", new Vector3(26.5f, 0f, 13.4f), 270f);
            Solid("Shelf", new Vector3(26.5f, 0f, 11.2f), 270f);
            Solid("Crate", new Vector3(20f, 0f, 9.8f), 7f, 1.3f);
            Block("Line", "Paper", level, new Vector3(20f, 2.05f, 14.98f), new Vector3(26f, 2.06f, 14.99f), false);
            foreach (float x in new[] { 21f, 22.4f, 24.3f }) Block("Sheet", "Linen", level, new Vector3(x, 0.7f, 14.97f), new Vector3(x + 1.1f, 2.06f, 15f), false);
            MakeBulb(new Vector3(22.8f, Height, 12.6f), 0.7f, 6f);
            MakeCobweb(new Vector3(26.8f, Height, 16f), Vector3.left, 1.1f);
        });
        FurnishRoom("Garage", new Vector3(19f, 0f, 0f), new Vector3(27f, Height, 9f), () =>
        {
            Wreck(Stand("CarSedan", 23.4f, 1.6f, 90f), new Color(0.62f, 0.66f, 0.7f));
            Solid("Shelf", new Vector3(24.6f, 0f, 8.5f), 180f);
            Solid("Barrel", new Vector3(26.3f, 0f, 7f), 30f);
            Solid("Crate", new Vector3(19.8f, 0f, 4.2f), 12f, 1.4f);
            MakeBulb(new Vector3(22.6f, Height, 5.4f), 0.4f, 7f);
        });

        // The garden, as far as the light from the windows reaches
        var grass = new MeshBuilder();
        grass.Box(new Vector3(-16f, -0.4f, -16f), new Vector3(46f, -0.21f, 34f));
        MakeSolid("Garden", grass, "Ground", Vector3.zero, true, false);
        foreach (var (x, z) in new[] { (3f, -4f), (8f, -7f), (15f, -4.6f), (20f, -8f), (2f, 23f), (7f, 21.6f), (14.6f, 22.4f), (20f, 24f), (-4.6f, 11f), (-5f, 15f), (-7f, 5f) }) Grow(x > 6f ? "TreeBare" : "TreePine", new Vector3(x, -0.2f, z), Range(0.7f, 1f));
        foreach (var (x, z) in new[] { (4.6f, -1.4f), (13.4f, -1.3f), (6f, 19.4f), (12.8f, 19.5f), (-1.4f, 9.8f), (-1.5f, 14.2f) }) Grow("Bush", new Vector3(x, -0.2f, z), Range(0.8f, 1.1f));
        Light moon = MakeLight("Moon", LightType.Directional, new Color(0.5f, 0.62f, 1f), 0.5f, 10f, level, Vector3.zero);
        moon.transform.rotation = Quaternion.Euler(35f, 205f, 0f);
        moon.shadows = LightShadows.Soft;
    }

    /// <summary>One on each side of a window.</summary>
    static void Curtains(bool alongX, float line, float from, float to, float yaw)
    {
        foreach (float at in new[] { from - 0.05f, to + 0.05f }) Place("Curtain", alongX ? new Vector3(at, 0.92f, line) : new Vector3(line, 0.92f, at), yaw);
    }
}
