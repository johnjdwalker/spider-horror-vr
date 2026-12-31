using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>The forest with the deer, and Dr. Bob's laboratory.</summary>
public static partial class HorrorLevelBuilder
{
    // ---------- The deer and Dr. Bob ----------

    static DeerLook MakeDeer(Transform parent)
    {
        Transform figure = new GameObject("Deer").transform;
        figure.SetParent(parent, false);
        Transform body = MakeModel("DeerBody", figure).transform;
        body.localPosition = Vector3.up;
        Transform Part(string model, Transform on, Vector3 at)
        {
            Transform part = MakeModel(model, on).transform;
            part.localPosition = at;
            return part;
        }
        var hind = new List<Object>();
        var front = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            Transform thigh = Part("DeerThigh", body, new Vector3(0.1f * s, -0.06f, 0f)), shank = Part("DeerShank", thigh, Vector3.down * 0.4f);
            hind.AddRange(new Object[] { thigh, shank, Part("DeerFoot", shank, Vector3.down * 0.38f) });
            Transform arm = Part("DeerArm", body, new Vector3(0.12f * s, -0.1f, 0.72f));
            front.AddRange(new Object[] { arm, Part("DeerFore", arm, Vector3.down * 0.34f) });
        }
        var look = figure.gameObject.AddComponent<DeerLook>();
        Assign(look, ("body", body), ("head", Part("DeerHead", body, new Vector3(0f, 0.26f, 0.92f))));
        AssignList(look, "hind", hind);
        AssignList(look, "front", front);
        return look;
    }

    static BobLook MakeBob(Transform parent)
    {
        Transform figure = new GameObject("Dr. Bob").transform;
        figure.SetParent(parent, false);
        Transform Part(string model, Transform on, Vector3 at)
        {
            Transform part = MakeModel(model, on).transform;
            part.localPosition = at;
            return part;
        }
        Transform torso = Part("BobTorso", figure, Vector3.up * 0.94f);
        var arms = new List<Object>();
        var legs = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            Transform upper = Part("BobUpperArm", torso, new Vector3(0.2f * s, 0.43f, -0.01f));
            arms.AddRange(new Object[] { upper, Part("BobForearm", upper, Vector3.forward * 0.29f) });
            Transform thigh = Part("PlayerThigh", figure, new Vector3(0.09f * s, 0.94f, 0f)), shin = Part("PlayerShin", thigh, Vector3.forward * 0.44f);
            legs.AddRange(new Object[] { thigh, shin, Part("PlayerBoot", shin, Vector3.forward * 0.4f) });
        }
        var look = figure.gameObject.AddComponent<BobLook>();
        Assign(look, ("torso", torso), ("head", Part("BobHead", torso, new Vector3(0f, 0.7f, 0.085f))));
        AssignList(look, "arms", arms);
        AssignList(look, "legs", legs);
        return look;
    }

    /// <summary>The blind Listener, or with another head and paler skin the skinwalker.</summary>
    static ListenerLook MakeListener(Transform parent, bool walker)
    {
        Transform figure = new GameObject(walker ? "Skinwalker" : "Listener").transform;
        figure.SetParent(parent, false);
        Transform Part(string model, Transform on, Vector3 at)
        {
            Transform part = MakeModel(model, on).transform;
            part.localPosition = at;
            return part;
        }
        Transform torso = Part("ListenerBody", figure, Vector3.up);
        Transform head = Part(walker ? "WalkerHead" : "ListenerHead", torso, new Vector3(0f, 0.88f, 0.1f));
        var ears = new List<Object>();
        var arms = new List<Object>();
        var legs = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            if (!walker) ears.Add(Part(s < 0f ? "ListenerEarL" : "ListenerEarR", head, new Vector3(0.075f * s, 0.13f, -0.03f)));
            Transform upper = Part("ListenerArm", torso, new Vector3(0.215f * s, 0.64f, -0.015f));
            arms.AddRange(new Object[] { upper, Part("ListenerFore", upper, Vector3.forward * 0.46f) });
            Transform thigh = Part("ListenerThigh", figure, new Vector3(0.1f * s, 0.98f, 0f)), shin = Part("ListenerShin", thigh, Vector3.forward * 0.52f);
            legs.AddRange(new Object[] { thigh, shin, Part("ListenerFoot", shin, Vector3.forward * 0.5f) });
        }
        if (walker)
            foreach (Renderer part in figure.GetComponentsInChildren<Renderer>())
                part.sharedMaterials = part.sharedMaterials.Select(m => m == materials["ListenerSkin"] ? materials["WalkerSkin"] : m).ToArray();
        var look = figure.gameObject.AddComponent<ListenerLook>();
        Assign(look, ("torso", torso), ("head", head));
        AssignList(look, "ears", ears);
        AssignList(look, "arms", arms);
        AssignList(look, "legs", legs);
        return look;
    }

    /// <summary>The monkey, with the little spider it becomes. The game copies it for each player who has one.</summary>
    static Pet MakePet()
    {
        Transform root = new GameObject("Pet").transform;
        Transform monkey = MakePoint("Monkey", root, Vector3.zero);
        var parts = MakeMonkey(monkey);
        Transform spider = MakePoint("Little Spider", root, Vector3.zero);
        SpiderLegs small = MakeSpiderBody(spider);
        spider.localScale = Vector3.one * 0.16f;
        spider.gameObject.SetActive(false);
        var pet = root.gameObject.AddComponent<Pet>();
        Assign(pet, ("monkey", monkey), ("body", (Transform)parts["body"][0]), ("head", (Transform)parts["head"][0]), ("smile", (Transform)parts["smile"][0]), ("mouth", (Transform)parts["mouth"][0]), ("spider", small));
        foreach (string list in new[] { "arms", "paws", "lids", "brows", "tail" }) AssignList(pet, list, parts[list]);
        root.gameObject.SetActive(false);
        return pet;
    }

    static Dictionary<string, List<Object>> MakeMonkey(Transform monkey)
    {
        Transform Part(string model, Transform on, Vector3 at)
        {
            Transform part = MakeModel(model, on).transform;
            part.localPosition = at;
            return part;
        }
        Transform body = Part("MonkeyBody", monkey, new Vector3(0f, 0.084f, 0f)), head = Part("MonkeyHead", body, new Vector3(0f, 0.108f, 0f));
        Part("MonkeyHat", head, new Vector3(0f, 0.102f, -0.006f)).localRotation = Quaternion.Euler(-8f, 0f, 0f);
        var lists = new Dictionary<string, List<Object>>
        {
            ["body"] = new List<Object> { body }, ["head"] = new List<Object> { head },
            ["smile"] = new List<Object> { Part("MonkeySmile", head, new Vector3(0f, 0.0265f, 0.0612f)) }, ["mouth"] = new List<Object> { Part("MonkeyMouth", head, new Vector3(0f, 0.0245f, 0.059f)) },
        };
        foreach (string list in new[] { "arms", "paws", "lids", "brows", "tail" }) lists[list] = new List<Object>();
        foreach (float s in new[] { -1f, 1f })
        {
            Transform arm = Part("MonkeyUpper", body, new Vector3(0.046f * s, 0.086f, -0.002f));
            arm.localRotation = Quaternion.Euler(0f, 0f, 22f * s) * Quaternion.Euler(74f, 0f, 0f);
            Transform fore = Part("MonkeyFore", arm, Vector3.forward * 0.08f);
            lists["arms"].AddRange(new Object[] { arm, fore });
            lists["paws"].Add(Part(s < 0f ? "MonkeyHandL" : "MonkeyHandR", fore, Vector3.forward * 0.076f));
            Transform lid = Part("MonkeyLid", head, new Vector3(0.024f * s, 0.0665f, 0.045f));
            lid.localRotation = Quaternion.Euler(-74f, 0f, 0f);
            lists["lids"].Add(lid);
            lists["brows"].Add(Part("MonkeyBrow", head, new Vector3(0.024f * s, 0.0865f, 0.0515f)));
        }
        Transform end = MakePoint("Tail", body, new Vector3(0f, -0.01f, -0.038f));
        end.localRotation = Quaternion.Euler(0f, 180f, 0f);
        for (int i = 0; i < 8; i++)
        {
            end = Part("MonkeyTail", end, i == 0 ? Vector3.zero : Vector3.forward * 0.036f);
            if (i > 0) end.localRotation = Quaternion.Euler(-24f, 0f, 0f);
            lists["tail"].Add(end);
        }
        return lists;
    }

    static Chaser MakeChaser(Stalker spider)
    {
        if (map.Lurks == null) return null;
        Transform root = new GameObject(map.LurkerName).transform;
        var spots = new List<Object>();
        foreach (var (at, yaw) in map.Lurks)
        {
            Transform spot = MakePoint("Lurking Spot", game.transform, at);
            spot.rotation = Quaternion.Euler(0f, yaw, 0f);
            spots.Add(spot);
        }
        root.position = map.Lurks[0].at;
        ChaserLook look = map.IsSkeleton ? MakeSkeleton(root) : map.IsBob ? MakeBob(root) : map.IsListener || map.IsImposter ? MakeListener(root, map.IsImposter) : (ChaserLook)MakeDeer(root);
        if (look is DeerLook) MakeLight("Eye Light", LightType.Point, new Color(1f, 0.12f, 0.06f), 0.9f, 2.6f, look.GetComponentsInChildren<Transform>().First(t => t.name.StartsWith("DeerHead")), new Vector3(0f, 0.1f, 0.5f));
        Chaser chaser = map.IsSkeleton ? root.gameObject.AddComponent<Skeleton>() : map.IsImposter ? root.gameObject.AddComponent<Imposter>() : root.gameObject.AddComponent<Chaser>();
        Assign(chaser, ("game", game), ("spider", spider), ("level", level), ("figure", look.transform), ("look", look));
        AssignList(chaser, "spots", spots);
        var data = new SerializedObject(chaser);
        data.FindProperty("title").stringValue = map.LurkerName;
        data.FindProperty("laughs").boolValue = map.IsBob;
        data.FindProperty("cameNews").stringValue = map.IsBob ? "DR. BOB SEES YOU\nRun!" : "THE DEER SEES YOU\nRun!";
        data.FindProperty("loseText").stringValue = map.IsBob ? "DR. BOB CAUGHT YOU" : "THE DEER CAUGHT YOU";
        data.FindProperty("seesFrom").floatValue = map.IsBob ? 8f : 15f;
        data.FindProperty("chaseSpeed").floatValue = map.IsBob ? 3.2f : 3.45f;
        data.FindProperty("eyeHeight").floatValue = map.IsBob ? 1.65f : 2f;
        data.FindProperty("secondsAlone").vector2Value = map.IsBob ? new Vector2(14f, 26f) : new Vector2(9f, 18f);
        if (map.IsListener)
        {
            data.FindProperty("hears").boolValue = true;
            data.FindProperty("cameNews").stringValue = "IT HEARD YOU\nBe quiet and move away!";
            data.FindProperty("loseText").stringValue = "THE LISTENER HEARD YOU";
            data.FindProperty("seesFrom").floatValue = 22f; // from how far it hears a voice
            data.FindProperty("chaseSpeed").floatValue = 3.5f;
            data.FindProperty("eyeHeight").floatValue = 1.7f;
        }
        if (map.IsImposter)
        {
            data.FindProperty("cameNews").stringValue = "IT WAS NOT A PLAYER\nRun!";
            data.FindProperty("loseText").stringValue = "THE SKINWALKER GOT YOU";
            data.FindProperty("chaseSpeed").floatValue = 3.1f;
            data.FindProperty("eyeHeight").floatValue = 1.7f;
        }
        if (map.IsSkeleton)
        {
            data.FindProperty("cageDoor").objectReferenceValue = cageDoor;
            data.FindProperty("cameNews").stringValue = "THE SKELETON IS OUT\nRun!";
            data.FindProperty("loseText").stringValue = "THE SKELETON GOT YOU";
            data.FindProperty("seesFrom").floatValue = 0f; // it doesn't need to see anyone
            data.FindProperty("chaseSpeed").floatValue = 1.95f;
            data.FindProperty("catchDistance").floatValue = 0.95f;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        return chaser;
    }

    // ---------- The forest ----------

    const float Woods = 56f;

    static readonly Map Forest = new Map
    {
        Scene = "Forest",
        Height = 2.8f,
        Start = new Vector3(28f, 0f, 2f),
        Exit = new Vector3(Woods, 0f, 40f),
        SafeRoom = new Bounds(new Vector3(28f, 1.5f, 3.5f), new Vector3(8.2f, 6f, 7.4f)),
        Ambient = new Color(0.27f, 0.33f, 0.44f),
        Fog = new Color(0.022f, 0.033f, 0.05f),
        FogDensity = 0.04f,
        OpenSky = true,
        Ceiling = "Wood",
        LurkerName = "deer",
        Warning = "Something stands between the trees.\nIf it screeches, run. It never comes into this cabin.",
        Build = BuildForest,
        LooseThings = () =>
        {
            Drop("Mug", 30.4f, 0.83f, 1.35f, 0.35f);
            Drop("Bottle", 30.9f, 0.92f, 1.4f, 0.4f);
            Drop("TinCan", 30f, 0.83f, 1.3f, 0.3f);
            foreach (var (x, z) in new[] { (26.4f, 27.6f), (29.9f, 27.2f), (12f, 14.6f), (45f, 30f), (4.4f, 48.2f), (17f, 36f), (39f, 49f) }) Drop("Bottle", x, 0.16f, z, 0.4f);
            foreach (var (x, z) in new[] { (30.3f, 29.8f), (6.6f, 47.6f), (42f, 13f) }) Drop("Mug", x, 0.08f, z, 0.35f);
            Drop("LooseBrick", 24f, 0.07f, 21f, 1.6f);
        },
        Fuses = new[]
        {
            new Vector3(3.6f, 0f, 51.6f),  // in the old shed
            new Vector3(51f, 0f, 52f),     // behind the boulders
            new Vector3(5.2f, 0f, 12.4f),  // by the fallen tree
            new Vector3(50.6f, 0f, 10.6f), // under the crooked trees
        },
        Batteries = new[] { new Vector3(25.6f, 0f, 30.6f), new Vector3(7f, 0f, 30f), new Vector3(51.6f, 0f, 27f), new Vector3(28f, 0f, 52.6f), new Vector3(16f, 0f, 48f), new Vector3(38f, 0f, 9f) },
        HidingSpots = new[] { new Vector3(10f, 0f, 40f), new Vector3(46f, 0f, 46f), new Vector3(12f, 0f, 8f), new Vector3(44f, 0f, 16f), new Vector3(28f, 0f, 50f), new Vector3(8f, 0f, 24f) },
        Lurks = new[]
        {
            (new Vector3(28f, 0f, 36f), 180f), (new Vector3(14f, 0f, 41f), 140f), (new Vector3(44f, 0f, 45f), 210f), (new Vector3(12f, 0f, 21f), 100f),
            (new Vector3(44.5f, 0f, 22f), 250f), (new Vector3(29f, 0f, 48f), 170f), (new Vector3(50f, 0f, 34f), 260f),
        },
        Places = new[]
        {
            ("Cabin door", new Vector3(28f, 0f, 9f)), ("Campfire", new Vector3(28f, 0f, 26f)), ("Old shed", new Vector3(9.6f, 0f, 49.5f)), ("Boulders", new Vector3(46f, 0f, 49f)),
            ("Fallen tree", new Vector3(10f, 0f, 15f)), ("Crooked trees", new Vector3(46f, 0f, 13f)), ("West woods", new Vector3(8f, 0f, 33f)), ("North woods", new Vector3(28f, 0f, 45f)), ("Exit", new Vector3(52.5f, 0f, 40f)),
        },
    };

    /// <summary>Not joined into the level's one big mesh: a hundred copies of the same tree are only stored once this way.</summary>
    static GameObject Grow(string model, Vector3 at, float scale, float trunk = 0f)
    {
        GameObject plant = MakeModel(model, level);
        plant.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, Range(0f, 360f), 0f));
        plant.transform.localScale = Vector3.one * scale;
        if (trunk <= 0f) return plant;
        var stem = plant.AddComponent<BoxCollider>();
        stem.center = Vector3.up * 2.5f;
        stem.size = new Vector3(trunk, 5f, trunk);
        return plant;
    }

    static void BuildForest()
    {
        var ground = new MeshBuilder();
        ground.Box(new Vector3(-8f, -0.2f, -8f), new Vector3(Woods + 8f, 0f, Woods + 8f));
        MakeSolid("Ground", ground, "Ground", Vector3.zero, true);
        const float fence = 3.2f;
        WallAlongX(0f, 0f, Woods, "Wood", fence);
        WallAlongX(Woods, 0f, Woods, "Wood", fence);
        WallAlongZ(0f, 0f, Woods, "Wood", fence);
        WallAlongZ(Woods, 0f, Woods, "Wood", fence, Doorway(38.6f, 41.4f, 2.8f));
        Stripe(Woods - 0.4f, 40f, 2.8f, true);
        foreach (float z in new[] { 38.3f, 41.7f }) Block("Gate Post", "Metal", level, new Vector3(Woods - 0.35f, 0f, z - 0.15f), new Vector3(Woods + 0.35f, 3.6f, z + 0.15f));

        // The cabin
        WallAlongX(7f, 24f, 32f, "Wood", Window(24.9f, 26.3f), Doorway(27.2f, 28.8f, 2.2f), Window(29.7f, 31.1f));
        WallAlongX(0.3f, 24f, 32f, "Wood");
        WallAlongZ(24f, 0.3f, 7f, "Wood");
        WallAlongZ(32f, 0.3f, 7f, "Wood");
        Slab(23.8f, 32.2f, 0f, 7.2f, "Wood", true);
        var roof = new MeshBuilder();
        Vector3 At(float x, float y, float z) => new Vector3(x, y, z);
        roof.Quad(At(23.3f, 2.9f, 7.9f), At(23.3f, 5f, 3.6f), At(32.7f, 5f, 3.6f), At(32.7f, 2.9f, 7.9f));
        roof.Quad(At(32.7f, 2.9f, -0.7f), At(32.7f, 5f, 3.6f), At(23.3f, 5f, 3.6f), At(23.3f, 2.9f, -0.7f));
        roof.Quad(At(23.7f, 2.9f, -0.7f), At(23.7f, 5f, 3.6f), At(23.7f, 5f, 3.6f), At(23.7f, 2.9f, 7.9f));
        roof.Quad(At(32.3f, 2.9f, 7.9f), At(32.3f, 5f, 3.6f), At(32.3f, 5f, 3.6f), At(32.3f, 2.9f, -0.7f));
        MakeSolid("Roof", roof, "Corrugated", Vector3.zero, true, false);
        Block("Floor", "Wood", level, new Vector3(24.1f, 0f, 0.4f), new Vector3(31.9f, 0.03f, 6.9f), false);
        Stripe(28f, 7f, 1.6f, false);
        MakeLight("Safe Light", LightType.Point, new Color(1f, 0.82f, 0.58f), 7f, 9f, level, new Vector3(28f, 2.3f, 3.6f));
        Place("Bulb", new Vector3(28f, Height, 3.6f), 0f);
        Solid("Bed", new Vector3(25f, 0f, 2.6f), 0f);
        Solid("Desk", new Vector3(30.6f, 0f, 1.2f), 0f);
        Place("OfficeChair", new Vector3(30.4f, 0f, 2.3f), 190f);
        Solid("Shelf", new Vector3(31.4f, 0f, 4.6f), 270f);
        Solid("Crate", new Vector3(24.8f, 0f, 5.9f), 8f, 1.2f);
        Place("Papers", new Vector3(27f, 0f, 4.9f), 40f);

        // The shed, with half its roof gone
        WallAlongX(46f, 2f, 8f, "Wood", 2.5f);
        WallAlongX(53f, 2f, 8f, "Wood", 2.5f);
        WallAlongZ(2f, 46f, 53f, "Wood", 2.5f);
        WallAlongZ(8f, 46f, 53f, "Wood", 2.5f, Doorway(48.6f, 50.4f, 2.35f));
        var lid = new MeshBuilder();
        lid.Box(new Vector3(1.6f, 2.5f, 49.8f), new Vector3(8.4f, 2.62f, 53.4f));
        MakeSolid("Shed Roof", lid, "Corrugated", Vector3.zero, true);
        MakeBulb(new Vector3(5.4f, 2.5f, 51.4f), 0.75f, 7f);
        Solid("Barrel", new Vector3(7f, 0f, 52.2f), 20f);
        Solid("Shelf", new Vector3(2.6f, 0f, 48f), 90f);
        Place("Planks", new Vector3(4.6f, 0f, 47.6f), 70f);
        MakeCobweb(new Vector3(2.2f, 2.5f, 51f), Vector3.right, 1.3f);

        // The clearing in the middle
        var fire = new Vector3(28f, 0f, 28.6f);
        Grow("Campfire", fire, 1.2f);
        MakeLight("Fire Light", LightType.Point, new Color(1f, 0.5f, 0.18f), 16f, 12f, level, fire + Vector3.up * 0.9f);
        foreach (var (x, z, yaw) in new[] { (25.8f, 28.4f, 88f), (28.4f, 31.3f, 5f) })
        {
            GameObject log = Grow("FallenLog", new Vector3(x, 0f, z), 0.62f);
            log.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            AddBox(log);
        }
        AddBox(Grow("Stump", new Vector3(30.6f, 0f, 27.6f), 0.75f));

        // Around the fuses
        foreach (var (x, z, size) in new[] { (49.6f, 49.4f, 1.9f), (52.6f, 49.9f, 1.5f), (48.6f, 52f, 1.4f), (4f, 9.6f, 1.3f), (20f, 17f, 1.2f), (40.6f, 34f, 1.6f), (18f, 45f, 1.3f), (36f, 17f, 1f) })
            AddBox(Grow("Boulder", new Vector3(x, 0f, z), size));
        GameObject tree = Grow("FallenLog", new Vector3(7.6f, 0f, 14.6f), 1.4f);
        tree.transform.rotation = Quaternion.Euler(0f, 24f, 0f);
        AddBox(tree);
        foreach (var (x, z) in new[] { (48.8f, 12.6f), (52.4f, 12.8f), (52.8f, 8.4f), (48.4f, 8.2f) }) Grow("TreeCrooked", new Vector3(x, 0f, z), Range(1f, 1.25f), 0.5f);

        // Trees everywhere else, but never on the way to something
        var open = new List<(Vector3 at, float room)> { (fire, 6f), (new Vector3(28f, 0f, 9f), 4.5f), (new Vector3(5f, 0f, 49.5f), 7f), (new Vector3(52f, 0f, 40f), 5f), (new Vector3(6f, 0f, 13f), 4.4f), (new Vector3(50.6f, 0f, 10.6f), 4.6f), (new Vector3(50.6f, 0f, 51f), 4f) };
        foreach (Vector3 at in map.Batteries.Concat(map.HidingSpots).Concat(map.Lurks.Select(l => l.at)).Concat(map.Places.Select(p => p.at))) open.Add((at, 2f));
        foreach (var (x, z) in new[] { (20f, 17f), (40.6f, 34f), (18f, 45f), (36f, 17f) }) open.Add((new Vector3(x, 0f, z), 2.4f));
        var trees = new List<Vector3>();
        bool Free(Vector3 at, float gap) => open.All(o => (o.at - at).magnitude > o.room) && trees.All(t => (t - at).magnitude > gap)
            && !(at.x > 22f && at.x < 34f && at.z < 9f) && Mathf.Abs(at.x - 28f - 2.5f * Mathf.Sin(at.z * 0.3f)) > (at.z < 26f ? 1.7f : 0f); // a path from the cabin to the fire
        for (int tries = 0; tries < 900 && trees.Count < 95; tries++)
        {
            var at = new Vector3(Range(1.6f, Woods - 1.6f), 0f, Range(1.6f, Woods - 1.6f));
            if (!Free(at, 3.3f)) continue;
            trees.Add(at);
            double kind = random.NextDouble();
            Grow(kind < 0.4 ? "TreePine" : kind < 0.78 ? "TreeBare" : "TreeCrooked", at, Range(0.8f, 1.3f), 0.42f);
        }
        // Beyond the fence, so that the wood seems to go on
        for (int i = 0; i < 44; i++)
        {
            float along = (i % 11 + 0.5f) * Woods / 11f + Range(-1.5f, 1.5f), out_ = Range(2f, 6f);
            if (i < 11 && Mathf.Abs(along - 28f) < 10f) out_ = 7.5f; // no branches through the cabin wall
            Grow(i % 3 == 0 ? "TreeBare" : "TreePine", i < 11 ? new Vector3(along, 0f, -out_) : i < 22 ? new Vector3(along, 0f, Woods + out_) : i < 33 ? new Vector3(-out_, 0f, along) : new Vector3(Woods + out_, 0f, along), Range(1.1f, 1.5f));
        }
        for (int i = 0; i < 46; i++)
        {
            var at = new Vector3(Range(1f, Woods - 1f), 0f, Range(1f, Woods - 1f));
            if (Free(at, 0.9f)) Grow("Bush", at, Range(0.7f, 1.3f));
        }
        for (int i = 0; i < 230; i++)
        {
            var at = new Vector3(Range(0.6f, Woods - 0.6f), 0f, Range(8f, Woods - 0.6f));
            if ((at - fire).magnitude > 2f && !(at.x < 8.5f && at.z > 45.5f)) Grow("Grass", at, Range(0.7f, 1.5f));
        }

        Light moon = MakeLight("Moon", LightType.Directional, new Color(0.55f, 0.68f, 1f), 1.15f, 10f, level, Vector3.zero);
        moon.transform.rotation = Quaternion.Euler(38f, 215f, 0f);
    }

    // ---------- The laboratory ----------
    //
    //   z 27  +------ tubes ------+-- control --+
    //         |     Dr. Bob      door           |
    //   z 13  +--door-------door--+----door-----+
    //         |            corridor            EXIT
    //   z 9   +-door-+--door--+--door--+--door--+
    //         | safe | samples| stores | office |
    //   z 0   +------+--------+--------+--------+
    //       x 0      8       17       25       32

    static readonly Map Laboratory = new Map
    {
        Scene = "Laboratory",
        Height = 4.2f,
        Start = new Vector3(4f, 0f, 1.8f),
        Exit = new Vector3(32f, 0f, 11f),
        SafeRoom = new Bounds(new Vector3(4f, 1.5f, 4.3f), new Vector3(8.2f, 6f, 9f)),
        Ambient = new Color(0.16f, 0.185f, 0.18f),
        Fog = new Color(0.006f, 0.012f, 0.01f),
        FogDensity = 0.03f,
        LurkerName = "Dr. Bob",
        IsBob = true,
        Warning = "Dr. Bob keeps monsters in tubes.\nIf he sees you, run. He can't come into this room.",
        Build = BuildLaboratory,
        LooseThings = () =>
        {
            Drop("Mug", 6.6f, 0.83f, 3.2f, 0.35f);
            Drop("Bottle", 6.7f, 0.92f, 3.7f, 0.4f);
            foreach (var (x, z) in new[] { (4.2f, 18.8f), (15.6f, 18.8f), (11.9f, 2.2f), (13.4f, 2.1f) }) Drop("Bottle", x, 1.08f, z, 0.4f);
            foreach (var (x, z) in new[] { (28.4f, 3.3f), (28.9f, 3.4f) }) Drop("Mug", x, 0.83f, z, 0.35f);
            foreach (var (x, z) in new[] { (10f, 10.2f), (22f, 12f), (18.6f, 15f), (22.4f, 25.6f), (18f, 7.6f) }) Drop("Bottle", x, 0.16f, z, 0.4f);
            Drop("Wrench", 24f, 0.05f, 16f, 0.7f);
            Drop("TinCan", 30.6f, 0.08f, 8f, 0.3f);
        },
        Fuses = new[]
        {
            new Vector3(1.3f, 0f, 25.6f),  // behind the first tube
            new Vector3(30.7f, 0f, 25.7f), // far end of the control room
            new Vector3(23.7f, 0f, 1.3f),  // back of the stores
            new Vector3(9.3f, 0f, 1.3f),   // the sample room
        },
        Batteries = new[] { new Vector3(18.8f, 0f, 25.8f), new Vector3(30.8f, 0f, 1.2f), new Vector3(16f, 0f, 7.8f), new Vector3(21.3f, 0f, 14.3f), new Vector3(1.2f, 0f, 14.2f), new Vector3(30.8f, 0f, 14.4f) },
        HidingSpots = new[] { new Vector3(17.6f, 0f, 23f), new Vector3(29f, 0f, 20f), new Vector3(28f, 0f, 5f), new Vector3(12.5f, 0f, 5f), new Vector3(21f, 0f, 4f), new Vector3(2f, 0f, 21f) },
        Lurks = new[]
        {
            (new Vector3(5f, 0f, 18.05f), 0f), (new Vector3(14.6f, 0f, 18.05f), 0f), (new Vector3(10f, 0f, 22.9f), 0f), (new Vector3(26f, 0f, 24.75f), 0f), (new Vector3(12.6f, 0f, 2.95f), 180f),
        },
        Places = new[]
        {
            ("Corridor", new Vector3(9.8f, 0f, 11f)), ("Tubes", new Vector3(10f, 0f, 15.2f)), ("Control room", new Vector3(25.8f, 0f, 16f)), ("Sample room", new Vector3(12.5f, 0f, 7f)),
            ("Stores", new Vector3(21f, 0f, 7f)), ("Office", new Vector3(28.5f, 0f, 7f)), ("Exit", new Vector3(29f, 0f, 11f)),
        },
    };

    static void BuildLaboratory()
    {
        const string wall = "LabWall";
        WallAlongX(0f, 0f, 32f, wall);
        WallAlongX(9f, 0f, 32f, wall, Doorway(3.2f, 4.8f), Doorway(11.7f, 13.3f), Doorway(20.2f, 21.8f), Doorway(27.7f, 29.3f));
        WallAlongX(13f, 0f, 32f, wall, Doorway(4f, 5.8f), Window(7.5f, 12f), Doorway(14f, 15.8f), Doorway(25f, 26.6f));
        WallAlongX(27f, 0f, 32f, wall);
        WallAlongZ(0f, 0f, 27f, wall);
        WallAlongZ(8f, 0f, 9f, wall);
        WallAlongZ(17f, 0f, 9f, wall);
        WallAlongZ(25f, 0f, 9f, wall);
        WallAlongZ(20f, 13f, 27f, wall, Window(14.5f, 17.5f), Doorway(19f, 20.8f), Window(22f, 25f));
        WallAlongZ(32f, 0f, 27f, wall, Doorway(9.6f, 12.4f, 2.8f));
        foreach (var (x0, x1, z0, z1) in new[] { (0f, 8f, 0f, 9f), (8f, 17f, 0f, 9f), (17f, 25f, 0f, 9f), (25f, 32f, 0f, 9f), (0f, 16f, 9f, 13f), (16f, 32f, 9f, 13f), (0f, 10f, 13f, 27f), (10f, 20f, 13f, 27f), (20f, 32f, 13f, 27f), (32f, 34f, 8f, 14f) })
            Slab(x0, x1, z0, z1, "BigTile", true);
        Pane(true, 13f, 7.5f, 9.5f);
        Pane(false, 20f, 14.5f, 16f);
        Stripe(4f, 9f, 1.6f, false);
        Stripe(31.7f, 11f, 2.8f, true);
        Stripe(4.9f, 13f, 1.8f, false);
        Stripe(14.9f, 13f, 1.8f, false);

        Color green = new Color(0.45f, 1f, 0.6f), white = new Color(0.85f, 0.95f, 1f);
        FurnishRoom("Safe Room", new Vector3(0f, 0f, 0f), new Vector3(8f, Height, 9f), () =>
        {
            CeilingLamp(new Vector3(4f, 0f, 4.5f), true);
            MakeLight("Safe Light", LightType.Point, new Color(1f, 0.88f, 0.7f), 9f, 11f, level, new Vector3(4f, 3.1f, 4.5f));
            Solid("Desk", new Vector3(6.7f, 0f, 3.4f), 90f);
            Place("OfficeChair", new Vector3(5.7f, 0f, 3.5f), 250f);
            for (int i = 0; i < 4; i++) Solid("Locker", new Vector3(0.5f, 0f, 2f + i * 0.75f), 90f);
            Solid("Bed", new Vector3(1.1f, 0f, 7.2f), 0f);
            Place("Papers", new Vector3(4.6f, 0f, 6f), 20f);
        });
        FurnishRoom("Corridor", new Vector3(0f, 0f, 9f), new Vector3(32f, Height, 13f), () =>
        {
            foreach (float x in new[] { 4f, 12.5f, 21f, 28.5f }) CeilingLamp(new Vector3(x, 0f, 11f), x != 21f);
            foreach (float x in new[] { 4f, 12.5f, 28.5f }) MakeLight("Corridor Light", LightType.Point, white, 5f, 9f, level, new Vector3(x, 3.1f, 11f));
            MakeAlarm(new Vector3(0.22f, 2.6f, 11f), Vector3.right);
            Solid("Barrel", new Vector3(18.4f, 0f, 9.7f), 20f);
            Solid("Barrel", new Vector3(19.1f, 0f, 9.6f), 80f);
            Topple("OfficeChair", new Vector3(8.4f, 0f, 12f), 60f);
            Place("Papers", new Vector3(24f, 0f, 10.8f), 100f);
        });
        FurnishRoom("Tubes", new Vector3(0f, 0f, 13f), new Vector3(20f, Height, 27f), () =>
        {
            string[] names = { "SPIDER", "THE STALKER", "DEER", "ROBOT", "EMPTY" };
            for (int i = 0; i < 5; i++)
            {
                Vector3 at = new Vector3(3.4f + i * 3.3f, 0f, 25.1f);
                Solid("Tank", at, 180f);
                GameObject glass = MakeModel("TankGlass", level);
                glass.transform.position = at;
                foreach (Renderer part in glass.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                Fill(i, at);
                Block("Name", "Plastic", level, at + new Vector3(-0.62f, 0.13f, -1.16f), at + new Vector3(0.62f, 0.4f, -1.12f), false);
                WallText(names[i], level, at + new Vector3(0f, 0.265f, -1.166f), Vector3.forward, 0.022f, green);
                if (i % 2 == 0) MakeLight("Tube Light", LightType.Point, green, 5f, 7f, level, at + new Vector3(0f, 1.9f, -1.9f));
            }
            foreach (float x in new[] { 5f, 14.6f })
            {
                Solid("LabBench", new Vector3(x, 0f, 18.95f), 180f);
                CeilingLamp(new Vector3(x, 0f, 18f), true);
                MakeLight("Bench Light", LightType.Point, white, 5f, 8f, level, new Vector3(x, 3f, 17.6f));
            }
            Solid("OperatingTable", new Vector3(9.8f, 0f, 17.4f), 90f);
            Solid("Drawers", new Vector3(18.9f, 0f, 14f), 270f);
            Place("Papers", new Vector3(8f, 0f, 20.6f), 30f);
            Place("Papers", new Vector3(16.6f, 0f, 21.4f), 130f);
            Solid("Barrel", new Vector3(0.9f, 0f, 21.6f), 0f);
        });
        FurnishRoom("Control Room", new Vector3(20f, 0f, 13f), new Vector3(32f, Height, 27f), () =>
        {
            foreach (float x in new[] { 24.3f, 26f, 27.7f }) Solid("Console", new Vector3(x, 0f, 26f), 180f);
            Place("OfficeChair", new Vector3(27.8f, 0f, 24.6f), 20f);
            MakeScreen(new Vector3(31.76f, 1.8f, 20f), Vector3.left);
            for (int i = 0; i < 4; i++) Solid("Locker", new Vector3(23f + i * 0.95f, 0f, 19.6f), 0f);
            MakeLight("Console Light", LightType.Point, green, 5f, 8f, level, new Vector3(26f, 2.2f, 24f));
            CeilingLamp(new Vector3(26f, 0f, 16.4f), true);
            MakeLight("Control Light", LightType.Point, white, 5f, 9f, level, new Vector3(26f, 3.1f, 16.4f));
            Solid("Crate", new Vector3(31f, 0f, 17.4f), 6f, 1.3f);
        });
        FurnishRoom("Sample Room", new Vector3(8f, 0f, 0f), new Vector3(17f, Height, 9f), () =>
        {
            Solid("LabBench", new Vector3(12.6f, 0f, 2.05f), 0f);
            Solid("Shelf", new Vector3(16.4f, 0f, 3.4f), 270f);
            Solid("Bookcase", new Vector3(8.6f, 0f, 5.6f), 90f);
            Place("EggSacs", new Vector3(15.8f, 0f, 1.2f), 80f, 1.2f);
            Place("Cocoon", new Vector3(10f, Height, 7f), 40f, 1f);
            CeilingLamp(new Vector3(12.6f, 0f, 4.5f), true);
            MakeLight("Sample Light", LightType.Point, green, 5f, 9f, level, new Vector3(12.6f, 3f, 4.5f));
        });
        FurnishRoom("Stores", new Vector3(17f, 0f, 0f), new Vector3(25f, Height, 9f), () =>
        {
            Solid("Shelf", new Vector3(19f, 0f, 0.6f), 0f);
            Solid("Shelf", new Vector3(21f, 0f, 0.6f), 0f);
            Solid("Shelf", new Vector3(21.4f, 0f, 4.2f), 0f);
            Solid("Shelf", new Vector3(23.4f, 0f, 4.2f), 0f);
            Solid("Barrel", new Vector3(17.8f, 0f, 4f), 0f);
            Solid("Crate", new Vector3(24f, 0f, 7.6f), 12f, 1.5f);
            MakeBulb(new Vector3(20.6f, Height, 6.6f), 0.6f, 9f);
            MakeCobweb(new Vector3(24.8f, Height, 2f), Vector3.left, 1.6f);
        });
        FurnishRoom("Lab Office", new Vector3(25f, 0f, 0f), new Vector3(32f, Height, 9f), () =>
        {
            Solid("Desk", new Vector3(28.6f, 0f, 3.4f), 180f);
            Place("OfficeChair", new Vector3(28.6f, 0f, 2.3f), 10f);
            Place("Monitor", new Vector3(29.1f, 0.76f, 3.4f), 190f);
            Solid("Bookcase", new Vector3(27.2f, 0f, 0.6f), 0f);
            Solid("Bookcase", new Vector3(31.4f, 0f, 5.6f), 270f);
            MakeBulb(new Vector3(28.5f, Height, 5f), 0.5f, 9f);
        });
    }

    /// <summary>One of each monster, floating in its tube. The front of the tubes is to the south.</summary>
    static void Fill(int which, Vector3 tube)
    {
        if (which == 4) return;
        Transform holder = MakePoint("Specimen", level, tube);
        holder.rotation = Quaternion.Euler(0f, 180f, 0f);
        var specimen = holder.gameObject.AddComponent<Specimen>();
        switch (which)
        {
            case 0:
                Transform spider = MakePoint("Spider", holder, Vector3.up * 1.2f);
                MakeSpiderBody(spider);
                spider.localScale = Vector3.one * 0.55f;
                break;
            case 1:
                MakeModel("Ghost", holder).transform.localPosition = Vector3.up * 0.75f;
                break;
            case 2:
                DeerLook deer = MakeDeer(holder);
                deer.transform.localPosition = new Vector3(0f, 0.62f, -0.1f);
                deer.transform.localScale = Vector3.one * 0.82f;
                Assign(specimen, ("look", deer));
                break;
            case 3:
                Transform robot = MakeModel("RobotBody", holder).transform;
                robot.localPosition = Vector3.up * 0.68f;
                foreach (float s in new[] { -1f, 1f })
                {
                    Transform arm = MakeModel("RobotArm", robot).transform;
                    arm.localPosition = new Vector3(0.35f * s, 1.26f, 0f);
                    arm.localRotation = Quaternion.Euler(74f, 0f, 0f);
                    arm.localScale = new Vector3(1f, 1f, 0.6f);
                    Transform tool = MakeModel(s > 0 ? "RobotSaw" : "RobotClaw", arm).transform;
                    tool.localPosition = Vector3.forward * 0.62f;
                    tool.localScale = s > 0 ? new Vector3(0.7f, 0.7f, 0.8f) : new Vector3(1f, 1f, 1.6f);
                }
                break;
        }
    }
}
