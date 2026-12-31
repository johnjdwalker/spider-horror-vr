using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The normal city: clean, lit, and nobody lives in it. Also the mannequins, and the generators of every map.</summary>
public static partial class HorrorLevelBuilder
{
    // ---------- The normal city ----------
    //
    //   z 64  +------+      +-----------+      +------+
    //         | flats| west |supermarket| east | flats|
    //   z 50  +------+      +-----------+      +------+
    //         |            north street             EXIT
    //   z 42  +------+      +-----------+      +------+
    //         | flats|street|   park    |street| flats|
    //   z 22  +------+      +-----------+      +------+
    //         |            south street                |
    //   z 14  +------+      +---cafe----+      +------+
    //         | flats|      |  (start)  |      | flats|
    //   z 0   +------+------+-----------+------+------+
    //       x 0     14     22          42     50     64

    const float Suburb = 64f;

    static readonly Map NormalCity = new Map
    {
        Scene = "NormalCity",
        Height = 3.2f,
        Start = new Vector3(32f, 0f, 2.4f),
        Exit = new Vector3(Suburb, 0f, 46f),
        SafeRoom = new Bounds(new Vector3(32f, 1.5f, 4f), new Vector3(10.2f, 6f, 8.4f)),
        Ambient = new Color(0.5f, 0.5f, 0.58f),
        Fog = new Color(0.085f, 0.09f, 0.11f),
        FogDensity = 0.026f,
        OpenSky = true,
        HasMannequin = true,
        OnlyMannequin = true,
        Warning = "A nice, clean city. But nobody lives here.\nOne of the mannequins moves when nobody looks.\nIt never comes into this cafe.",
        Build = BuildNormalCity,
        LooseThings = () =>
        {
            foreach (var (x, z) in new[] { (28.4f, 2.6f), (35.5f, 5.5f) }) Drop("Mug", x, 0.83f, z, 0.35f);
            foreach (var (x, z) in new[] { (29.2f, 56.4f), (35f, 60.6f) }) Drop("TinCan", x, 0.08f, z, 0.3f);
            foreach (var (x, z) in new[] { (25.4f, 33f), (13f, 30f), (52f, 27f) }) Drop("Bottle", x, 0.18f, z, 0.4f);
            Drop("Doll", 37.6f, 0.15f, 27.4f, 0.4f);
        },
        Fuses = new[]
        {
            new Vector3(1.6f, 0f, 40.4f),  // the alley behind the western flats
            new Vector3(62.4f, 0f, 23.8f), // the alley of the eastern flats
            new Vector3(38.7f, 0f, 61.6f), // back of the supermarket
            new Vector3(40.6f, 0f, 1.6f),  // beside the cafe
        },
        Batteries = new[] { new Vector3(3.4f, 0f, 24f), new Vector3(23.2f, 0f, 40.6f), new Vector3(51.2f, 0f, 40.8f), new Vector3(25.4f, 0f, 61.8f), new Vector3(13.2f, 0f, 52f), new Vector3(23.4f, 0f, 2f) },
        HidingSpots = new[]
        {
            new Vector3(6f, 0f, 24f), new Vector3(58f, 0f, 40f), new Vector3(18f, 0f, 60f), new Vector3(46f, 0f, 60f), new Vector3(3f, 0f, 18f), new Vector3(61f, 0f, 18f), new Vector3(46f, 0f, 4f), new Vector3(18f, 0f, 4f),
            new Vector3(6f, 0f, 46f), new Vector3(28f, 0f, 58f), new Vector3(24f, 0f, 24f), new Vector3(40f, 0f, 40f),
        },
        Places = new[]
        {
            ("Cafe door", new Vector3(32f, 0f, 10f)), ("South street", new Vector3(32f, 0f, 18f)), ("Park", new Vector3(26f, 0f, 27f)), ("West street", new Vector3(18f, 0f, 30f)), ("East street", new Vector3(46f, 0f, 30f)),
            ("West alley", new Vector3(8f, 0f, 40.2f)), ("East alley", new Vector3(57f, 0f, 24f)), ("Supermarket", new Vector3(32f, 0f, 55f)), ("North street", new Vector3(32f, 0f, 46f)), ("Exit", new Vector3(60f, 0f, 46f)),
        },
    };

    static void BuildNormalCity()
    {
        var road = new MeshBuilder();
        road.Box(new Vector3(-10f, -0.2f, -10f), new Vector3(Suburb + 12f, 0f, Suburb + 10f));
        MakeSolid("Ground", road, "Asphalt", Vector3.zero, true);
        foreach (var (x0, x1) in new[] { (0f, 14f), (22f, 42f), (50f, Suburb) })
            foreach (var (z0, z1) in new[] { (0f, 14f), (22f, 42f), (50f, Suburb) })
            {
                Block("Pavement", "Concrete", level, new Vector3(x0, 0f, z0), new Vector3(x1, 0.05f, z1));
                if (x0 == 22f && z0 == 22f) Block("Lawn", "Leaves", level, new Vector3(24.4f, 0.05f, 24.4f), new Vector3(39.6f, 0.065f, 39.6f), false);
            }
        // Fresh white lines
        void Line(float x0, float z0, float x1, float z1) => Block("Line", "White", level, new Vector3(x0, 0f, z0), new Vector3(x1, 0.006f, z1), false);
        foreach (float street in new[] { 18f, 46f })
            for (float along = 1f; along < Suburb; along += 4f)
            {
                if (along > 12.5f && along < 23f || along > 40.5f && along < 51f) continue; // the crossings
                Line(street - 0.07f, along, street + 0.07f, along + 2f);
                Line(along, street - 0.07f, along + 2f, street + 0.07f);
            }
        for (int i = 0; i < 6; i++)
        {
            float at = 14.6f + i * 1.25f;
            foreach (float z in new[] { 23f, 39.4f }) Line(at, z, at + 0.65f, z + 1.7f);
            foreach (float x in new[] { 23f, 39.4f }) Line(x, at, x + 1.7f, at + 0.65f);
            foreach (float z in new[] { 23f, 39.4f }) Line(at + 28f, z, at + 28.65f, z + 1.7f);
            foreach (float x in new[] { 23f, 39.4f }) Line(x, at + 28f, x + 1.7f, at + 28.65f);
        }

        const float wall = 3f;
        WallAlongX(0f, 0f, Suburb, "Brick", wall);
        WallAlongX(Suburb, 0f, Suburb, "Brick", wall);
        WallAlongZ(0f, 0f, Suburb, "Brick", wall);
        WallAlongZ(Suburb, 0f, Suburb, "Brick", wall, Doorway(44.6f, 47.4f, 2.8f));
        Stripe(Suburb - 0.4f, 46f, 2.8f, true);
        foreach (float z in new[] { 44.3f, 47.7f }) Block("Gate Post", "Metal", level, new Vector3(Suburb - 0.35f, 0f, z - 0.15f), new Vector3(Suburb + 0.35f, 3.6f, z + 0.15f));

        // Where people would live
        foreach (var (model, x, z, yaw) in new[]
        {
            ("HouseTall", 6.3f, 6.4f, 90f), ("HousePale", 6.3f, 32f, 90f), ("HouseGrey", 6.3f, 57.6f, 90f), ("HouseGrey", 57.7f, 6.4f, 270f), ("HouseTall", 57.7f, 32f, 270f), ("HousePale", 57.7f, 57.6f, 270f),
            ("HousePale", 4f, -7.6f, 0f), ("HouseGrey", 18f, -7.8f, 0f), ("HouseTall", 32f, -8f, 0f), ("HousePale", 46f, -7.6f, 0f), ("HouseTall", 60f, -7.8f, 0f), ("HouseTall", 18f, 72f, 180f), ("HouseGrey", 32f, 72.4f, 180f),
            ("HouseTall", 46f, 72f, 180f), ("HouseGrey", -7.8f, 18f, 90f), ("HouseTall", -7.8f, 46f, 90f), ("HousePale", 72f, 18f, 270f), ("HouseGrey", 74f, 46f, 270f),
        }) Building(model, x, z, yaw);

        BuildCafe();
        BuildSupermarket();

        // The park
        Stand("Fountain", 32f, 32f, 0f);
        foreach (var (x, z) in new[] { (25.6f, 25.8f), (38.4f, 25.6f), (25.8f, 38.2f), (38.2f, 38.4f), (32f, 24.9f), (32f, 39f) }) Grow("TreeBare", new Vector3(x, 0f, z), Range(0.75f, 0.95f), 0.42f);
        foreach (var (x, z, yaw) in new[] { (28f, 32f, 90f), (36f, 32f, 270f), (32f, 28f, 0f), (32f, 36f, 180f) }) Stand("ParkBench", x, z, yaw);
        foreach (var (x, z) in new[] { (24.8f, 30f), (24.8f, 34f), (39.2f, 30f), (39.2f, 34f), (28.4f, 24.6f), (35.8f, 39.4f) }) Grow("Bush", new Vector3(x, 0f, z), Range(0.8f, 1f));

        // Not a scratch on any of them, all parked neatly
        Color[] paints = { new Color(0.75f, 0.77f, 0.8f), new Color(0.55f, 0.06f, 0.05f), new Color(0.08f, 0.16f, 0.36f), new Color(0.09f, 0.09f, 0.1f), new Color(0.12f, 0.3f, 0.2f), new Color(0.8f, 0.62f, 0.2f) };
        int count = 0;
        foreach (var (model, x, z, yaw) in new[]
        {
            ("CarClean", 15.2f, 5f, 0f), ("CarVan", 15.2f, 27f, 0f), ("CarClean", 15.2f, 33f, 0f), ("CarClean", 20.8f, 29.6f, 180f), ("CarVan", 20.8f, 36.4f, 180f), ("CarClean", 20.8f, 55f, 180f), ("CarVan", 15.2f, 58f, 0f),
            ("CarClean", 43.2f, 28f, 0f), ("CarVan", 48.8f, 31f, 180f), ("CarClean", 48.8f, 37f, 180f), ("CarClean", 43.2f, 55f, 0f), ("CarVan", 48.8f, 6f, 180f), ("CarClean", 43.2f, 9f, 0f), ("CarClean", 27f, 20.8f, 90f), ("CarVan", 37f, 20.8f, 90f),
            ("CarClean", 25.6f, 43.2f, 270f), ("CarClean", 4.6f, 15.2f, 90f), ("CarVan", 58f, 20.8f, 270f), ("CarClean", 5f, 48.8f, 270f),
            ("CarVan", 44.2f, 21.2f, 180f), ("CarVan", 24.2f, 47.8f, 270f), // stopped at the lights, with someone at the wheel
        }) Assign(Stand(model, x, z, yaw).AddComponent<Tinted>(), "CleanPaint", paints[count++ % paints.Length]);

        foreach (var (x, z, yaw) in new[] { (22.6f, 21.6f, 0f), (41.4f, 21.6f, 0f), (22.6f, 42.4f, 180f), (41.4f, 42.4f, 180f) }) Stand("TrafficLight", x, z, yaw);
        foreach (var (x, z) in new[] { (13.4f, 24.6f), (50.6f, 39.6f), (40.4f, 13.2f) }) Stand("Hydrant", x, z, 90f);
        foreach (var (x, z, yaw) in new[] { (3.4f, 38.9f, 0f), (60.4f, 38.9f, 0f), (25.6f, 0.95f, 0f) }) Stand("Dumpster", x, z, yaw);

        // Every lamp works. Who pays for that?
        foreach (var (x, z, yaw) in new[] { (22.4f, 12.6f, 180f), (41.6f, 12.6f, 0f), (13.6f, 23f, 0f), (50.4f, 23f, 180f), (13.6f, 41f, 0f), (50.4f, 41f, 180f), (24f, 50.4f, 90f), (40f, 50.4f, 90f), (29.6f, 29.6f, 45f), (13.6f, 59f, 0f), (50.4f, 59f, 180f) })
        {
            Stand("StreetLamp", x, z, yaw, false);
            Block("Lamp Post", "Metal", level, new Vector3(x - 0.09f, 0f, z - 0.09f), new Vector3(x + 0.09f, 3f, z + 0.09f));
            Vector3 under = new Vector3(x, 5.66f, z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(1.78f, 0f, 0.46f);
            Block("Bulb", "CeilingLamp", level, under - new Vector3(0.17f, 0.03f, 0.13f), under + new Vector3(0.17f, 0.02f, 0.13f), false);
            FurnishRoom("Lamp Light", under - new Vector3(6f, 5.6f, 6f), under + new Vector3(6f, 0f, 6f), () =>
            {
                Light light = MakeLight("Street Light", LightType.Spot, new Color(1f, 0.82f, 0.58f), 55f, 13f, level, under + Vector3.down * 0.15f);
                light.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
                light.spotAngle = 110f;
                light.innerSpotAngle = 45f;
            });
        }

        // The bus stop
        Block("Shelter", "Gunmetal", level, new Vector3(28f, 0f, 14.2f - 0.6f), new Vector3(28.08f, 2.4f, 14.2f - 0.5f));
        foreach (float x in new[] { 24f, 27.92f }) Block("Shelter", "Gunmetal", level, new Vector3(x, 0f, 12f), new Vector3(x + 0.08f, 2.4f, 12.08f));
        Block("Shelter", "Gunmetal", level, new Vector3(23.9f, 2.4f, 11.9f), new Vector3(28.2f, 2.48f, 13.8f));
        Stand("ParkBench", 26f, 12.3f, 0f);
        WallText("BUS\n<size=40>every 10 minutes</size>", level, new Vector3(26f, 2.05f, 12.02f), Vector3.back, 0.03f, new Color(0.95f, 0.9f, 0.75f));

        // The people. None of them is one.
        const int stand = MannequinBody.Standing, sit = MannequinBody.Sitting;
        foreach (var (x, y, z, yaw, pose) in new[]
        {
            (25.6f, 0.41f, 12.22f, 0f, sit), (27.2f, 0.05f, 13.2f, 20f, stand + 4), (24.6f, 0.05f, 13.3f, 340f, stand), // waiting for the bus
            (18.6f, 0f, 23.8f, 90f, stand + 6), (17.2f, 0f, 24.2f, 90f, stand + 6), (46.6f, 0f, 40.2f, 270f, stand + 6), // crossing the street
            (28.05f, 0.41f, 31.6f, 90f, sit), (32.3f, 0.41f, 35.95f, 180f, sit), (34.4f, 0.05f, 29.4f, 320f, stand + 3), (30.2f, 0.05f, 34.6f, 150f, stand + 2), // in the park
            (13.2f, 0.05f, 33.8f, 270f, stand + 3), (50.8f, 0.05f, 28.6f, 90f, stand + 4), (41f, 0.05f, 51.6f, 225f, stand + 2), (55f, 0f, 44f, 270f, stand + 6), // here and there
            (29f, 0.06f, 57.4f, 270f, stand + 5), (34.6f, 0.06f, 58.8f, 90f, stand), (36.8f, 0.06f, 54.9f, 180f, stand + 3), // in the supermarket
            (35.6f, 0.02f, 2f, 270f, stand + 3), // behind the counter
        }) MakeStatue(new Vector3(x, y, z), yaw, pose);
        // At the wheel. Driving on the right, they sit on the left.
        foreach (var (x, z, yaw) in new[] { (44.2f, 21.2f, 180f), (24.2f, 47.8f, 270f) })
            MakeStatue(new Vector3(x, 0.66f, z) + Quaternion.Euler(0f, yaw, 0f) * new Vector3(-0.36f, 0f, -0.12f), yaw, sit);

        CleanUp();
        Light dusk = MakeLight("Dusk", LightType.Directional, new Color(0.72f, 0.74f, 0.9f), 1.7f, 10f, level, Vector3.zero);
        dusk.transform.rotation = Quaternion.Euler(38f, 215f, 0f);
    }

    /// <summary>No rust, no cracks, no stains.</summary>
    static void CleanUp()
    {
        var clean = new Dictionary<string, string>
        {
            ["CarPaint"] = "CleanPaint", ["Asphalt"] = "Road", ["Concrete"] = "Paving", ["Plaster"] = "CleanWall", ["BigTile"] = "Paving", ["CeilingTile"] = "CleanCeiling",
            ["DirtyGlass"] = "ShopGlass", ["Rust"] = "Gunmetal", ["Metal"] = "Gunmetal",
        };
        foreach (Renderer renderer in level.GetComponentsInChildren<Renderer>(true))
            renderer.sharedMaterials = renderer.sharedMaterials.Select(m => m != null && clean.TryGetValue(m.name, out string other) ? materials[other] : m).ToArray();
    }

    static void BuildCafe()
    {
        const float x0 = 27f, x1 = 37f, z1 = 8f;
        WallAlongX(z1, x0, x1, "Plaster", Window(27.9f, 30.4f), Doorway(31.2f, 32.8f, 2.3f), Window(33.6f, 36.1f));
        WallAlongX(0.3f, x0, x1, "Plaster");
        WallAlongZ(x0, 0.3f, z1, "Plaster");
        WallAlongZ(x1, 0.3f, z1, "Plaster");
        Slab(x0 - 0.2f, x1 + 0.2f, 0f, z1 + 0.2f, "BigTile", true);
        Block("Floor", "Wood", level, new Vector3(x0 + 0.1f, 0.05f, 0.4f), new Vector3(x1 - 0.1f, 0.055f, z1 - 0.1f), false);
        Block("Cafe Sign", "BookGreen", level, new Vector3(x0, 3.2f, z1), new Vector3(x1, 3.95f, z1 + 0.3f), false);
        WallText("CAFE", level, new Vector3(32f, 3.58f, z1 + 0.32f), Vector3.back, 0.08f, new Color(0.95f, 0.9f, 0.75f));
        Pane(true, z1, 27.9f, 30.4f);
        Pane(true, z1, 33.6f, 36.1f);
        Stripe(32f, z1, 1.6f, false);
        MakeLight("Safe Light", LightType.Point, new Color(1f, 0.85f, 0.62f), 7f, 10f, level, new Vector3(32f, 2.5f, 4f));
        CeilingLamp(new Vector3(32f, 0f, 4f), true);
        Block("Counter", "Wood", level, new Vector3(34.3f, 0f, 0.6f), new Vector3(34.8f, 1.02f, 3.8f));
        Block("Counter Top", "Gunmetal", level, new Vector3(34.24f, 1.02f, 0.55f), new Vector3(34.88f, 1.07f, 3.85f));
        Solid("Fridge", new Vector3(36.4f, 0f, 3.6f), 270f);
        foreach (var (x, z) in new[] { (28.6f, 2.4f), (35.3f, 5.7f) })
        {
            Solid("DiningTable", new Vector3(x, 0f, z), 0f);
            Solid("DiningChair", new Vector3(x, 0f, z + 1f), 180f);
        }
    }

    static void BuildSupermarket()
    {
        const float x0 = 24f, x1 = 40f, z0 = 53f, z1 = 63f;
        WallAlongX(z0, x0, x1, "Plaster", Window(24.9f, 27.6f), Window(28f, 30.6f), Doorway(31f, 33f, 2.4f), Window(33.4f, 36f), Window(36.4f, 39.1f));
        WallAlongX(z1, x0, x1, "Plaster");
        WallAlongZ(x0, z0, z1, "Plaster");
        WallAlongZ(x1, z0, z1, "Plaster");
        Block("Ceiling", "CeilingTile", level, new Vector3(x0 - 0.2f, 3.2f, z0 - 0.2f), new Vector3(x1 + 0.2f, 3.42f, z1 + 0.2f));
        Block("Floor", "BigTile", level, new Vector3(x0 + 0.2f, 0.05f, z0 + 0.2f), new Vector3(x1 - 0.2f, 0.06f, z1 - 0.2f), false);
        Block("Shop Sign", "HatBand", level, new Vector3(x0, 3.2f, z0 - 0.3f), new Vector3(x1, 4.05f, z0), false);
        WallText("SUPERMARKET", level, new Vector3(32f, 3.63f, z0 - 0.32f), Vector3.forward, 0.085f, new Color(0.95f, 0.93f, 0.88f));
        foreach (var (a, b) in new[] { (24.9f, 27.6f), (28f, 30.6f), (33.4f, 36f), (36.4f, 39.1f) }) Pane(true, z0, a, b);
        FurnishRoom("Supermarket", new Vector3(x0, 0f, z0), new Vector3(x1, 3.2f, z1), () =>
        {
            foreach (float x in new[] { 28f, 36f })
            {
                CeilingLamp(new Vector3(x, 0f, 58f), true);
                MakeLight("Shop Light", LightType.Point, new Color(0.95f, 0.98f, 1f), 13f, 11f, level, new Vector3(x, 2.7f, 58f));
            }
            foreach (float x in new[] { 27.4f, 30.6f, 33.6f, 36.4f })
                foreach (float z in new[] { 57f, 59.2f }) Solid("Shelf", new Vector3(x, 0f, z), 90f);
            foreach (float x in new[] { 25f, 26.1f }) Solid("Fridge", new Vector3(x, 0f, 53.8f), 0f);
            Block("Till", "PlatformGray", level, new Vector3(36.2f, 0f, 55.3f), new Vector3(38.6f, 0.95f, 55.9f));
        });
    }

    // ---------- Mannequins ----------

    static Transform Part(string model, Transform parent, Vector3 at)
    {
        Transform part = MakeModel(model, parent).transform;
        part.localPosition = at;
        return part;
    }

    static MannequinBody MakeDoll(Transform parent)
    {
        Transform root = new GameObject("Mannequin").transform;
        root.SetParent(parent, false);
        Transform hip = Part("MqBody", root, new Vector3(0f, 0.95f, 0f)), head = Part("MqHead", hip, new Vector3(0f, 0.615f, 0.004f));
        var limbs = new Dictionary<string, List<Object>> { ["upper"] = new List<Object>(), ["fore"] = new List<Object>(), ["thigh"] = new List<Object>(), ["shin"] = new List<Object>() };
        foreach (float side in new[] { -1f, 1f })
        {
            Transform upper = Part("MqUpper", hip, new Vector3(side * 0.185f, 0.485f, 0f)), thigh = Part("MqThigh", hip, new Vector3(side * 0.088f, -0.07f, 0f));
            limbs["upper"].Add(upper);
            limbs["fore"].Add(Part("MqFore", upper, new Vector3(0f, -0.285f, 0f)));
            limbs["thigh"].Add(thigh);
            limbs["shin"].Add(Part("MqShin", thigh, new Vector3(0f, -0.43f, 0f)));
        }
        var body = root.gameObject.AddComponent<MannequinBody>();
        Assign(body, ("hip", hip), ("head", head));
        foreach (var (name, parts) in limbs) AssignList(body, name, parts);
        body.Set(MannequinBody.Standing);
        return body;
    }

    static Mannequin MakeMannequin(Stalker spider, List<Transform> spots)
    {
        Transform root = new GameObject("The Mannequin").transform;
        root.position = spots[0].position;
        var mannequin = root.gameObject.AddComponent<Mannequin>();
        Assign(mannequin, ("game", game), ("spider", spider), ("level", level), ("body", MakeDoll(root)));
        AssignList(mannequin, "hidingSpots", spots);
        var data = new SerializedObject(mannequin);
        data.FindProperty("staysAway").boolValue = !map.HasMannequin;
        if (!map.OnlyMannequin) // the spider and the Stalker want a turn as well
        {
            data.FindProperty("secondsBeforeFirstVisit").floatValue = 75f;
            data.FindProperty("secondsBetweenVisits").vector2Value = new Vector2(60f, 100f);
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        return mannequin;
    }

    static void MakeStatue(Vector3 at, float yaw, int pose)
    {
        MannequinBody body = MakeDoll(level);
        body.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
        body.Set(pose);
        var statue = body.gameObject.AddComponent<Statue>();
        Assign(statue, ("body", body));
        if (pose == MannequinBody.Sitting) return;
        var shape = body.gameObject.AddComponent<CapsuleCollider>();
        shape.center = Vector3.up * 0.92f;
        shape.height = 1.8f;
        shape.radius = 0.2f;
    }

    // ---------- Generators ----------

    const int GeneratorsPerMap = 4;
    static readonly Vector3 GeneratorSize = new Vector3(1f, 1.45f, 0.62f);

    /// <summary>Four, against walls far from each other, wherever there is room to stand in front and turn the crank.</summary>
    static void PlaceGenerators()
    {
        Physics.SyncTransforms();
        var found = new List<(Vector3 at, Vector3 front)>();
        Renderer[] small = level.GetComponentsInChildren<Renderer>().Where(r => r.bounds.size.magnitude < 5f && r.bounds.max.y > 0.12f && r.bounds.min.y < 1.6f).ToArray();
        Vector3[] seeds = map.Places.Select(p => p.at).Concat(map.HidingSpots).Concat(map.Lurks == null ? new Vector3[0] : map.Lurks.Select(l => l.at)).ToArray();
        foreach (Vector3 seed in seeds) FindRoom(seed, true, small, found);
        List<(Vector3 at, Vector3 front)> best = Spread(found);
        if (best.Count < GeneratorsPerMap || Closest(best) < 9f)
        {
            foreach (Vector3 seed in seeds) FindRoom(seed, false, small, found); // out in the open then
            best = Spread(found);
        }
        foreach (var (at, front) in best) MakeGenerator(at, front);
        Debug.Log($"[Horror] {map.Scene}: {best.Count} generators of {found.Count} places, closest pair {Closest(best):F1} m: {string.Join(" ", best.Select(b => b.at.ToString("F1")))}");
        if (best.Count < GeneratorsPerMap) Debug.LogError($"[Horror] {map.Scene}: no room for all the generators");
    }

    static float Closest(List<(Vector3 at, Vector3 front)> list) =>
        list.Count < 2 ? 0f : list.SelectMany((a, i) => list.Skip(i + 1).Select(b => Vector3.Distance(a.at, b.at))).Min();

    static List<(Vector3 at, Vector3 front)> Spread(List<(Vector3 at, Vector3 front)> all)
    {
        var chosen = new List<(Vector3 at, Vector3 front)>();
        while (chosen.Count < GeneratorsPerMap && all.Count > 0)
        {
            // Far from the others, and at first far from where everyone starts
            float Score((Vector3 at, Vector3 front) p) => Mathf.Min(chosen.Count == 0 ? 99f : chosen.Min(c => Vector3.Distance(c.at, p.at)), 1.3f * Vector3.Distance(p.at, PlayerStart), 2f * Vector3.Distance(p.at, map.Exit) + 4f);
            var next = all.OrderByDescending(Score).First();
            if (Score(next) < 3f) break;
            chosen.Add(next);
        }
        return chosen;
    }

    static void FindRoom(Vector3 seed, bool atWall, Renderer[] small, List<(Vector3 at, Vector3 front)> found)
    {
        const float half = 0.5f;
        Vector3 chest = new Vector3(seed.x, 1.1f, seed.z);
        if (Physics.CheckSphere(chest, 0.2f)) return;
        foreach (Vector3 way in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
        {
            Vector3 aside = Vector3.Cross(Vector3.up, way);
            for (float shift = -5f; shift <= 5f; shift += 0.5f)
            {
                if (shift != 0f && Physics.SphereCast(chest, 0.2f, aside * shift, out _, Mathf.Abs(shift))) continue;
                Vector3 eye = chest + aside * shift, at;
                if (atWall)
                {
                    if (!Physics.Raycast(eye, way, out RaycastHit hit, 7f) || Vector3.Dot(hit.normal, -way) < 0.999f || !(hit.collider is MeshCollider)) continue;
                    at = new Vector3(hit.point.x, 0f, hit.point.z) - way * (GeneratorSize.z / 2f + 0.05f);
                    bool flat = true;
                    foreach (float side in new[] { -half, half })
                        foreach (float up in new[] { 0.35f, 1.3f })
                            flat &= Physics.Raycast(new Vector3(eye.x, up, eye.z) + aside * side, way, out RaycastHit there, 7.5f) && Mathf.Abs(there.distance - hit.distance) < 0.06f;
                    if (!flat) continue;
                }
                else at = new Vector3(eye.x, 0f, eye.z) + way * 1.6f;
                if (Physics.Raycast(at + Vector3.up * 1f, Vector3.down, out RaycastHit floor, 1.6f)) at.y = floor.point.y;
                else continue;
                if (at.y > 0.2f || at.y < -0.05f) continue;
                Quaternion turn = Quaternion.LookRotation(-way);
                Vector3 middle = at + Vector3.up * (GeneratorSize.y / 2f + 0.06f);
                if (Physics.CheckBox(middle, new Vector3(half, GeneratorSize.y / 2f, GeneratorSize.z / 2f - 0.02f), turn)) continue;
                // Room to stand, and for a monster to get by
                if (Physics.CheckBox(at - way * 0.95f + Vector3.up * 1f, new Vector3(half, 0.85f, 0.62f), turn)) continue;
                if (Physics.CheckCapsule(eye, at - way * 0.9f + Vector3.up * 1.1f, 0.18f)) continue;
                Vector3 feet = at + Vector3.up;
                if (new[] { map.SafeRoom }.Concat(map.MoreSafe).Any(room => room.SqrDistance(feet) < 1f)) continue;
                if (map.Fuses.Concat(map.Batteries).Any(p => Flat(p - at) < 1.3f) || Flat(map.Exit - at) < 2.5f) continue;
                var space = new Bounds(middle, turn * GeneratorSize);
                space.size = new Vector3(Mathf.Abs(space.size.x) - 0.06f, space.size.y, Mathf.Abs(space.size.z) - 0.06f);
                if (small.Any(r => r.bounds.Intersects(space))) continue; // lamps and pictures have nothing to bump into
                found.Add((at, -way));
            }
        }
    }

    static float Flat(Vector3 gap) => new Vector2(gap.x, gap.z).magnitude;

    static void MakeGenerator(Vector3 at, Vector3 front)
    {
        GameObject body = MakeModel("Generator", level);
        body.transform.SetPositionAndRotation(at, Quaternion.LookRotation(front));
        AddBox(body);
        Transform crank = MakePoint("Crank", body.transform, new Vector3(-0.2f, 0.86f, 0.275f));
        MakeModel("GeneratorCrank", crank);
        // The charge fills up from the reader's left.
        Transform bar = MakePoint("Charge", body.transform, new Vector3(0.295f, 0.95f, 0.25f));
        Block("Bar", "Battery", bar, new Vector3(-0.23f, -0.035f, 0f), new Vector3(0f, 0.035f, 0.008f), false);
        TextMesh words = WallText("GRIP THE CRANK\nAND TURN IT", body.transform, new Vector3(0f, 1.13f, 0.222f), Vector3.back, 0.0062f, Color.white);
        Light lamp = MakeLight("Generator Lamp", LightType.Point, Color.red, 1.1f, 3.2f, body.transform, new Vector3(0.1f, 1.45f, 0.45f));
        var data = new SerializedObject(body.AddComponent<NearbyLights>());
        data.FindProperty("room").boundsValue = new Bounds(at, Vector3.one);
        data.FindProperty("distance").floatValue = 20f;
        data.ApplyModifiedPropertiesWithoutUndo();
        AssignList(body.GetComponent<NearbyLights>(), "lights", new Object[] { lamp });
        Assign(body.AddComponent<Generator>(), ("game", game), ("crank", crank), ("lamp", lamp), ("bar", bar), ("words", words));
    }
}
