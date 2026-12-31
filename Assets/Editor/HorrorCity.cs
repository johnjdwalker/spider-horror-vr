using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The ruined city, where the blind Listener walks between the wrecks.</summary>
public static partial class HorrorLevelBuilder
{
    // ---------- The city ----------
    //
    //   z 56  +-----+-------+--------+-----------+
    //         |alley|  A    | street |  bus stop |
    //         |     |       |        |           |
    //   z 42  +     +-------+        +           |
    //         |        cross street             EXIT
    //   z 30  +-------+-----+        +-----+     +
    //         |  B    |     |  main  |  A  |     |
    //         +-------+--+  | street +-----+     |
    //         |ruined shop| |        |  C  | yard|
    //   z 0   +-----------+-+-start--+-----+-----+
    //       x 0             22       34          56

    const float Town = 56f;

    static readonly Map City = new Map
    {
        Scene = "City",
        Height = 3.2f,
        Start = new Vector3(28f, 0f, 2f),
        Exit = new Vector3(Town, 0f, 36f),
        SafeRoom = new Bounds(new Vector3(28f, 1.5f, 3.5f), new Vector3(10.2f, 6f, 7.6f)),
        Ambient = new Color(0.42f, 0.44f, 0.52f),
        Fog = new Color(0.045f, 0.047f, 0.056f),
        FogDensity = 0.034f,
        OpenSky = true,
        LurkerName = "Listener",
        IsListener = true,
        Warning = "Something out there is blind, but it hears you TALK.\nStay quiet near it. It never comes into this shop.",
        Build = BuildCity,
        LooseThings = () =>
        {
            foreach (var (x, z) in new[] { (30.4f, 2.2f), (30.8f, 2f) }) Drop("TinCan", x, 1.12f, z, 0.3f);
            foreach (var (x, z) in new[] { (26.2f, 13f), (31f, 25f), (12f, 34f), (40f, 38f), (25f, 47f), (8f, 21f), (46f, 25f), (37.5f, 48f) }) Drop("Bottle", x, 0.16f, z, 0.4f);
            foreach (var (x, z) in new[] { (29f, 17f), (18f, 38f), (43f, 33f), (15.4f, 15f) }) Drop("TinCan", x, 0.08f, z, 0.3f);
            foreach (var (x, z) in new[] { (24.4f, 22f), (20.4f, 31.6f), (36f, 41f), (14f, 20f) }) Drop("LooseBrick", x, 0.07f, z, 1.6f);
        },
        Fuses = new[]
        {
            new Vector3(7.4f, 0f, 8.6f),  // back of the ruined shop
            new Vector3(3.4f, 0f, 53.2f),  // end of the alley
            new Vector3(51.8f, 0f, 53f),   // behind the bus stop
            new Vector3(52.6f, 0f, 4.2f),  // the yard
        },
        Batteries = new[] { new Vector3(24f, 0f, 19.5f), new Vector3(3.4f, 0f, 35.8f), new Vector3(32.4f, 0f, 52.4f), new Vector3(41.4f, 0f, 47.4f), new Vector3(51.6f, 0f, 22f), new Vector3(18.6f, 0f, 21.6f) },
        HidingSpots = new[] { new Vector3(10f, 0f, 36f), new Vector3(28f, 0f, 50f), new Vector3(46f, 0f, 49.4f), new Vector3(50f, 0f, 9f), new Vector3(28f, 0f, 22f), new Vector3(5f, 0f, 50f) },
        Lurks = new[]
        {
            (new Vector3(28f, 0f, 35f), 180f), (new Vector3(9f, 0f, 37.6f), 90f), (new Vector3(28.4f, 0f, 50f), 180f), (new Vector3(47f, 0f, 36f), 270f),
            (new Vector3(42.6f, 0f, 51f), 220f), (new Vector3(51f, 0f, 12f), 0f), (new Vector3(5.4f, 0f, 45.4f), 180f), (new Vector3(16f, 0f, 24.6f), 90f),
        },
        Places = new[]
        {
            ("Shop door", new Vector3(28f, 0f, 9f)), ("Main street", new Vector3(28f, 0f, 21f)), ("Crossing", new Vector3(28f, 0f, 36f)), ("Ruined shop", new Vector3(21f, 0f, 12f)),
            ("West street", new Vector3(8f, 0f, 36f)), ("Alley", new Vector3(6.6f, 0f, 45f)), ("Bus stop", new Vector3(44f, 0f, 51f)), ("Yard", new Vector3(50f, 0f, 6f)), ("Exit", new Vector3(52f, 0f, 36f)),
        },
    };

    /// <summary>A model that stands where it is put. Its many copies share one mesh, like the trees.</summary>
    static GameObject Stand(string model, float x, float z, float yaw, bool solid = true, float scale = 1f)
    {
        GameObject thing = Grow(model, new Vector3(x, 0f, z), scale);
        thing.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        if (solid) AddBox(thing);
        return thing;
    }

    static void BuildCity()
    {
        var road = new MeshBuilder();
        road.Box(new Vector3(-10f, -0.2f, -10f), new Vector3(Town + 14f, 0f, Town + 10f));
        MakeSolid("Ground", road, "Asphalt", Vector3.zero, true);

        // Pavements round the four blocks, low enough to walk onto
        foreach (var (x0, z0, x1, z1) in new[] { (0f, 0f, 21.6f, 29.6f), (34.4f, 0f, Town, 29.6f), (0f, 42.4f, 21.6f, Town), (34.4f, 42.4f, Town, Town) })
            Block("Pavement", "Concrete", level, new Vector3(x0, 0f, z0), new Vector3(x1, 0.05f, z1));
        // Worn white lines
        foreach (float z in new[] { 11f, 15f, 19f, 23f, 27f, 45f, 49f, 53f }) Block("Line", "PlatformGray", level, new Vector3(27.92f, 0f, z), new Vector3(28.08f, 0.006f, z + 1.9f), false);
        foreach (float x in new[] { 2f, 6f, 10f, 14f, 18f, 37f, 41f, 45f, 49f }) Block("Line", "PlatformGray", level, new Vector3(x, 0f, 35.92f), new Vector3(x + 1.9f, 0.006f, 36.08f), false);
        for (int i = 0; i < 8; i++) Block("Crossing", "PlatformGray", level, new Vector3(22.9f + i * 1.4f, 0f, 28.4f), new Vector3(23.6f + i * 1.4f, 0.006f, 30.2f), false);

        // The edge of the map: fences of steel, with houses behind them
        const float fence = 3.4f;
        WallAlongX(0f, 0f, Town, "Corrugated", fence);
        WallAlongX(Town, 0f, Town, "Corrugated", fence);
        WallAlongZ(0f, 0f, Town, "Corrugated", fence);
        WallAlongZ(Town, 0f, Town, "Corrugated", fence, Doorway(34.6f, 37.4f, 2.8f));
        Stripe(Town - 0.4f, 36f, 2.8f, true);
        foreach (float z in new[] { 34.3f, 37.7f }) Block("Gate Post", "Metal", level, new Vector3(Town - 0.35f, 0f, z - 0.15f), new Vector3(Town + 0.35f, 3.8f, z + 0.15f));

        // The corner shop where you start
        WallAlongX(7f, 23f, 33f, "Brick", Window(23.9f, 26.4f), Doorway(27.2f, 28.8f, 2.3f), Window(29.6f, 32.1f));
        WallAlongX(0.3f, 23f, 33f, "Plaster");
        WallAlongZ(23f, 0.3f, 7f, "Plaster");
        WallAlongZ(33f, 0.3f, 7f, "Plaster");
        Slab(22.8f, 33.2f, 0f, 7.2f, "BigTile", true);
        Block("Floor", "BigTile", level, new Vector3(23.1f, 0f, 0.4f), new Vector3(32.9f, 0.02f, 6.9f), false);
        Block("Shop Sign", "HatBand", level, new Vector3(23f, 3.2f, 7f), new Vector3(33f, 3.95f, 7.3f), false);
        WallText("CORNER SHOP", level, new Vector3(28f, 3.58f, 7.32f), Vector3.back, 0.075f, new Color(0.95f, 0.9f, 0.75f));
        Pane(true, 7f, 23.9f, 25.2f);
        Pane(true, 7f, 30.8f, 32.1f);
        Stripe(28f, 7f, 1.6f, false);
        MakeLight("Safe Light", LightType.Point, new Color(1f, 0.85f, 0.62f), 7f, 10f, level, new Vector3(28f, 2.5f, 3.6f));
        CeilingLamp(new Vector3(28f, 0f, 3.6f), true);
        Solid("Shelf", new Vector3(23.6f, 0f, 2.4f), 90f);
        Solid("Shelf", new Vector3(23.6f, 0f, 4.4f), 90f);
        Solid("Shelf", new Vector3(26f, 0f, 0.95f), 0f);
        Solid("Drawers", new Vector3(30.6f, 0f, 2.1f), 180f);
        Solid("Crate", new Vector3(32.2f, 0f, 6f), 9f, 1.3f);
        Place("Papers", new Vector3(28.6f, 0f, 4.8f), 40f);

        // Houses. Their open ground floors are full of rubble, so nobody gets in.
        foreach (var (model, x, z, yaw) in new[]
        {
            ("BuildingB", 6.6f, 23.2f, 90f), ("BuildingA", 40.8f, 23.2f, 270f), ("BuildingC", 40.8f, 10.9f, 270f), ("BuildingA", 15.2f, 49f, 90f),
        }) Building(model, x, z, yaw);
        // The city goes on beyond the fence.
        foreach (var (model, x, z, yaw) in new[]
        {
            ("BuildingA", 8f, -7.4f, 0f), ("BuildingB", 22f, -7.6f, 0f), ("BuildingC", 36f, -7.4f, 0f), ("BuildingA", 49f, -7.6f, 0f), ("BuildingB", 9f, 63.6f, 180f), ("BuildingA", 24f, 64f, 180f), ("BuildingB", 38f, 63.6f, 180f),
            ("BuildingC", 51f, 63.4f, 180f), ("BuildingB", -7.6f, 14f, 90f), ("BuildingA", -7.6f, 28f, 90f), ("BuildingB", -7.6f, 43f, 90f), ("BuildingA", 64f, 10f, 270f), ("BuildingB", 64f, 24f, 270f), ("BuildingB", 65f, 47f, 270f),
        }) Building(model, x, z, yaw);

        BuildRuinedShop();
        WallAlongX(48f, 0f, 9f, "Brick", 2.6f, Doorway(5.6f, 7.6f, 2.6f)); // halfway down the alley
        foreach (var (x, z) in new[] { (39.4f, 51.6f), (49.4f, 51f), (53.6f, 46.4f), (48f, 26f), (54f, 16f), (17.6f, 25.2f) }) Grow("TreeBare", new Vector3(x, 0f, z), Range(0.7f, 0.95f), 0.42f);

        // Wrecks. Most are rusty; the paint of the rest has faded.
        Color[] paints = { new Color(0.55f, 0.6f, 0.62f), new Color(0.75f, 0.28f, 0.2f), new Color(0.35f, 0.48f, 0.62f), new Color(0.8f, 0.72f, 0.5f), new Color(0.4f, 0.5f, 0.38f) };
        int count = 0;
        foreach (var (model, x, z, yaw) in new[]
        {
            ("CarSedan", 24.4f, 13.4f, 6f), ("CarBurnt", 31.4f, 18.6f, 162f), ("CarSedan", 25.4f, 25.2f, 38f), ("CarSedan", 32.2f, 10.8f, 184f), ("CarBurnt", 24.6f, 33.4f, 74f), ("CarSedan", 31.6f, 38.6f, 118f),
            ("CarSedan", 14.6f, 32.4f, 92f), ("CarSedan", 5.8f, 39.4f, 266f), ("CarBurnt", 18.4f, 39.6f, 81f), ("CarSedan", 41f, 32.2f, 95f), ("CarSedan", 45.6f, 39.8f, 262f), ("CarBurnt", 25f, 46.4f, 12f), ("CarSedan", 31.4f, 47.6f, 172f),
            ("CarSedan", 37.4f, 4.4f, 84f),
        }) Wreck(Stand(model, x, z, yaw), paints[count++ % paints.Length]);
        Wreck(Stand("Bus", 41.4f, 45.4f, 97f), new Color(0.85f, 0.62f, 0.3f));

        // Where the army once stopped people
        foreach (var (x, z, yaw) in new[] { (23.8f, 29.4f, 4f), (26f, 29.7f, -7f), (31.8f, 30.2f, 12f), (34.6f, 33f, 82f), (21.4f, 34.6f, 95f), (52.4f, 33f, 8f), (52.6f, 39.4f, -9f), (24.4f, 54f, 3f), (29.8f, 54.4f, -5f) }) Stand("Barrier", x, z, yaw);
        foreach (var (x, z, scale) in new[] { (21f, 27f, 0.85f), (35.4f, 27.8f, 0.8f), (20.6f, 44f, 0.7f), (2f, 31f, 0.7f), (54f, 28.4f, 0.65f) })
            AddBox(Stand("RubbleBig", x, z, Range(0f, 360f), false, scale));
        foreach (var (x, z) in new[] { (22.4f, 16.8f), (33.6f, 22.4f), (12f, 30.4f), (38.6f, 41.2f), (22.6f, 50.8f), (34.2f, 44f), (47f, 30.6f), (9f, 42f), (50f, 14f), (54f, 41.6f) }) Stand("StreetRubble", x, z, Range(0f, 360f), false, Range(0.7f, 1.1f));

        // Street furniture. Only three lamps still get power.
        int lamps = 0;
        foreach (var (x, z, yaw) in new[] { (22f, 11.6f, 0f), (34f, 16.4f, 180f), (22f, 24f, 0f), (34f, 29f, 180f), (13f, 42f, 90f), (6f, 30f, 270f), (45f, 42f, 90f), (22f, 51f, 0f), (42f, 30f, 270f) })
        {
            Stand("StreetLamp", x, z, yaw, false);
            Block("Lamp Post", "Metal", level, new Vector3(x - 0.09f, 0f, z - 0.09f), new Vector3(x + 0.09f, 3f, z + 0.09f));
            if (lamps++ % 3 != 0) continue;
            Vector3 under = new Vector3(x, 5.4f, z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(1.85f, 0f, 0f);
            Light light = MakeLight("Street Light", LightType.Spot, new Color(1f, 0.72f, 0.42f), 60f, 13f, level, under);
            light.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            light.spotAngle = 105f;
            light.innerSpotAngle = 40f;
        }
        foreach (var (x, z, yaw) in new[] { (22.2f, 30.2f, 180f), (33.8f, 41.8f, 0f) }) Stand("TrafficLight", x, z, yaw);
        foreach (var (x, z) in new[] { (21.2f, 20.4f), (35f, 42.8f), (21.9f, 46.6f) }) Stand("Hydrant", x, z, 90f);
        foreach (var (x, z, yaw) in new[] { (1.6f, 49.4f, 90f), (7.4f, 55f, 180f), (54.6f, 9.6f, 270f), (14.6f, 26.4f, 180f), (54.6f, 50f, 270f) }) Stand("Dumpster", x, z, yaw);
        foreach (var (x, z) in new[] { (44.8f, 2f), (45.7f, 2.4f), (9.4f, 31.2f), (39f, 53.8f) }) Solid("Barrel", new Vector3(x, 0f, z), Range(0f, 360f));

        // The bus stop
        Block("Shelter", "Metal", level, new Vector3(43f, 0f, 54.6f), new Vector3(47f, 2.4f, 54.68f));
        Block("Shelter", "Metal", level, new Vector3(42.9f, 2.4f, 53f), new Vector3(47.1f, 2.48f, 54.9f));
        foreach (float x in new[] { 43f, 46.92f }) Block("Shelter", "Metal", level, new Vector3(x, 0f, 53.1f), new Vector3(x + 0.08f, 2.4f, 53.18f));
        Block("Bench", "Wood", level, new Vector3(43.4f, 0.4f, 54f), new Vector3(46.6f, 0.48f, 54.45f));

        for (int i = 0; i < 90; i++)
        {
            // Weeds come up along the walls and in the cracks.
            var at = new Vector3(Range(0.6f, Town - 0.6f), 0f, Range(8f, Town - 0.6f));
            if (at.x > 23f && at.x < 33f && i % 3 != 0) continue;
            Grow("Grass", at, Range(0.5f, 1.1f));
        }
        foreach (var (x, z) in new[] { (1.4f, 41f), (54.4f, 31.4f), (20.6f, 54.4f), (35.6f, 53.4f), (39f, 1.4f), (50f, 1.6f) }) Grow("Bush", new Vector3(x, 0f, z), Range(0.8f, 1.3f));

        Light moon = MakeLight("Moon", LightType.Directional, new Color(0.62f, 0.7f, 0.92f), 1.2f, 10f, level, Vector3.zero);
        moon.transform.rotation = Quaternion.Euler(42f, 205f, 0f);
    }

    static void Building(string model, float x, float z, float yaw)
    {
        GameObject house = Stand(model, x, z, yaw, false);
        var box = house.AddComponent<BoxCollider>();
        box.center = new Vector3(0f, 6f, 0f);
        box.size = new Vector3(12.2f, 12f, 12.2f);
    }

    /// <summary>Each wreck gets its own paint.</summary>
    static void Wreck(GameObject car, Color paint) => Assign(car.AddComponent<Tinted>(), "CarPaint", paint);

    static void Assign(Tinted on, string material, Color color)
    {
        var data = new SerializedObject(on);
        data.FindProperty("material").stringValue = material;
        data.FindProperty("color").colorValue = color;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    /// <summary>The one house you can go into, west of the main street. Its front and half its roof are gone.</summary>
    static void BuildRuinedShop()
    {
        const float x0 = 6f, x1 = 20f, z0 = 7f, z1 = 16.4f;
        WallAlongX(z0, x0, x1, "Brick", Window(12f, 15f));
        WallAlongX(z1, x0, x1, "Brick", Window(14f, 17f));
        WallAlongZ(x0, z0, z1, "Brick");
        WallAlongZ(x1, z0, z1, "Brick", Doorway(8.4f, 10f), Doorway(12.6f, 15f, 2.5f));
        WallAlongZ(12.6f, z0, z1, "Plaster", Doorway(12.6f, 14.4f));
        Block("Floor", "BigTile", level, new Vector3(x0 + 0.2f, 0.05f, z0 + 0.2f), new Vector3(x1 - 0.2f, 0.06f, z1 - 0.2f), false);
        Block("Ceiling", "CeilingTile", level, new Vector3(x0 - 0.2f, 3.2f, z0 - 0.2f), new Vector3(13.4f, 3.42f, z1 + 0.2f));
        Block("Beam", "Rust", level, new Vector3(13.4f, 3f, 9f), new Vector3(x1 + 0.2f, 3.2f, 9.2f));
        Block("Beam", "Rust", level, new Vector3(13.4f, 3f, 14f), new Vector3(x1 + 0.2f, 3.2f, 14.2f));
        FurnishRoom("Ruined Shop", new Vector3(x0, 0f, z0), new Vector3(x1, 3.2f, z1), () =>
        {
            MakeBulb(new Vector3(9.4f, 3.2f, 12f), 0.8f, 7f);
            foreach (float z in new[] { 9.6f, 11.6f }) Solid("Shelf", new Vector3(15.4f, 0f, z), 90f);
            Topple("Shelf", new Vector3(17.2f, 0f, 15.2f), 100f);
            Solid("Shelf", new Vector3(6.6f, 0f, 14.4f), 90f);
            Solid("Fridge", new Vector3(11.8f, 0f, 7.7f), 0f);
            Stand("StreetRubble", 17.6f, 8.2f, 60f, false, 0.8f);
            Stand("StreetRubble", 13.9f, 15.6f, 200f, false, 0.7f);
            Place("Papers", new Vector3(10.8f, 0.06f, 13.4f), 30f);
            MakeCobweb(new Vector3(6.2f, 3.2f, 10f), Vector3.right, 1.4f);
        });
    }
}
