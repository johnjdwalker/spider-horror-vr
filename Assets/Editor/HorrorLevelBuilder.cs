using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.PackageManager.UI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation;
using UnityEngine.XR.Interaction.Toolkit.Attachment;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.OpenXR;
using UnityEngine.XR.OpenXR.Features;

/// <summary>
/// Adds a "Horror Game" menu that imports the VR samples and builds the level from the floor plan below.
/// Building again replaces the HorrorLevel1 scene, so save hand-made changes under another name.
/// </summary>
public static partial class HorrorLevelBuilder
{
    // Floor plan in metres, seen from above (x to the right, z up the page):
    //
    // Four more rooms hang off these: the operating room (x 5 to 17, z 18 to 27) and the washroom (x 5 to 17, z 9 to 14)
    // on either side of the passage, the children's ward south of the canteen (x -18 to -3, z -32 to -20), and the
    // archive south of the engine room (x 9 to 23, z -28 to -16).
    //
    //   z 27  +--------- lab ---------+
    //   z 20  +--door-window-window-door-+-red light-+          +----------+
    //         |                          |           |          |          |
    //         |         office          door  hall  door-passage-door storage |
    //         |                         door         |          |          |
    //   z 9   |                          |           +----------+---door---+
    //   z 2   +--------------------------+          door    metal tunnel    EXIT
    //                                                    +-- link --+
    //   z -2  +--------------------------+           +------door------------+
    //         |                         door  long   |                      |
    //         |         canteen          |   hall  door    engine room      |
    //         |                         door         |                      |
    //   z -16 |                          |           +----------------------+
    //   z -20 +--------------------------+           |
    //   z -24                         +--+---door----+--+
    //                                 |   safe room     |
    //   z -34                         +------start------+
    //       x -18                    -2 0           5   7      17         23         29
    // That is the hospital. The other two maps are in HorrorMaps.cs.

    /// <summary>What one map needs besides its rooms.</summary>
    class Map
    {
        public string Scene;
        public float Height = 3.6f;
        public Vector3 Start, Exit;
        public Bounds SafeRoom;
        public Color Ambient = new Color(0.13f, 0.138f, 0.155f), Fog = new Color(0.006f, 0.007f, 0.009f);
        public float FogDensity = 0.035f;
        public string Ceiling = "CeilingTile";
        /// <summary>The dark beyond the level has the colour of the fog.</summary>
        public bool OpenSky;
        public Bounds[] MoreSafe = new Bounds[0];
        /// <summary>The map's own monster, where it stands and which way it looks there. The spider and the Stalker stay away then.</summary>
        public (Vector3 at, float yaw)[] Lurks;
        public string LurkerName, Warning;
        public bool IsBob, IsListener, IsImposter, IsSkeleton;
        /// <summary>The mannequin walks here. On the other maps only the mod menu brings it.</summary>
        public bool HasMannequin;
        /// <summary>No spider and no Stalker, only the mannequin.</summary>
        public bool OnlyMannequin;
        public System.Action Build, LooseThings;
        public Vector3[] Fuses, Batteries, HidingSpots;
        /// <summary>Only the dungeon has them.</summary>
        public Vector3[] Bones = new Vector3[0];
        public (string name, Vector3 at)[] Places;
        /// <summary>Where the leaderboard hangs, and which way someone looks who reads it. Left out, a wall near the start is found.</summary>
        public (Vector3 at, Vector3 facing)? Board;
    }

    static Map map;
    static Vector3 PlayerStart => map.Start;
    static float Height => map.Height;

    const float PlayerEyeHeight = 1.72f;
    const float WallThickness = 0.4f;
    const float TextureSize = 2.4f; // metres covered by one copy of a texture
    const string Art = "Assets/HorrorArt";
    const string Toolkit = "com.unity.xr.interaction.toolkit";

    static Dictionary<string, Material> materials;
    static Transform level;
    static HorrorGame game;
    static System.Random random;

    [MenuItem("Horror Game/1 Import VR Samples")]
    static void ImportSamples()
    {
        foreach (Sample sample in Sample.FindByPackage(Toolkit, null))
            if ((sample.displayName == "Starter Assets" || sample.displayName == "XR Interaction Simulator")
                && !sample.isImported)
                Debug.Log($"[Horror] Import {sample.displayName}: {sample.Import()}");
        AssetDatabase.Refresh();
    }

    /// <summary>Turns on the OpenXR features a Quest needs, for Android builds.</summary>
    [MenuItem("Horror Game/3 Prepare For Quest")]
    public static void PrepareForQuest()
    {
        var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
        if (settings == null)
        {
            Debug.LogError("[Horror] No OpenXR settings for Android. Turn OpenXR on in Project Settings > XR Plug-in Management.");
            return;
        }
        string[] wanted = { "MetaQuestFeature", "OculusTouchControllerProfile", "MetaQuestTouchPlusControllerProfile", "MetaQuestTouchProControllerProfile", "FoveatedRenderingFeature" };
        foreach (OpenXRFeature feature in settings.GetFeatures<OpenXRFeature>())
        {
            if (!wanted.Contains(feature.GetType().Name)) continue;
            feature.enabled = true;
            EditorUtility.SetDirty(feature);
            if (feature.GetType().Name == "FoveatedRenderingFeature") SetHidden(feature, ("useEyeTracking", 0)); // a Quest 3S can't, and it would ask for permission
            if (feature.GetType().Name == "MetaQuestFeature") // what Meta advises for Vulkan
            {
                SetHidden(feature, ("m_symmetricProjection", 1), ("m_optimizeBufferDiscards", 1), ("m_multiviewRenderRegionsOptimizationMode", 2));
                var data = new SerializedObject(feature);
                SerializedProperty devices = data.FindProperty("targetDevices");
                for (int i = 0; i < devices.arraySize; i++) // the first Quest can't do that, and can't install the game anyway
                    if (devices.GetArrayElementAtIndex(i).FindPropertyRelative("manifestName").stringValue == "quest")
                        devices.GetArrayElementAtIndex(i).FindPropertyRelative("enabled").boolValue = false;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            Debug.Log($"[Horror] Quest: {feature.GetType().Name} is on.");
        }
        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        PrepareDrawing();
    }

    static void SetHidden(Object target, params (string field, int value)[] values)
    {
        var data = new SerializedObject(target);
        foreach (var (field, value) in values)
        {
            SerializedProperty property = data.FindProperty(field);
            if (property == null) Debug.LogError($"[Horror] {target.name} has no {field}.");
            else if (property.propertyType == SerializedPropertyType.Boolean) property.boolValue = value != 0;
            else property.intValue = value;
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(target);
    }

    /// <summary>Things the game never uses. Leaving them on makes every surface slower to draw and the game bigger.</summary>
    static void PrepareDrawing()
    {
        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset");
        SetHidden(urp, ("m_ReflectionProbeBlending", 0), ("m_ReflectionProbeBoxProjection", 0), ("m_ReflectionProbeAtlas", 0), ("m_SupportsLightCookies", 0),
            ("m_SupportsLightLayers", 0), ("m_MixedLightingSupported", 0), ("m_SupportsTerrainHoles", 0), ("m_SupportScreenSpaceLensFlare", 0));
        urp.shadowDistance = 22f;
        EditorUtility.SetDirty(urp);
        AssetDatabase.SaveAssets();
    }

    [MenuItem("Horror Game/2 Build Level")]
    static void BuildLevel()
    {
        GameObject rigPrefab = FindPrefab("XR Origin (XR Rig)");
        GameObject simulatorPrefab = FindPrefab("XR Interaction Simulator");
        if (rigPrefab == null || simulatorPrefab == null)
        {
            Debug.LogError("[Horror] Run Horror Game > 1 Import VR Samples first.");
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        PrepareArt();
        Map[] all = { Hospital, Backrooms, Office, Forest, Laboratory, City, House, NormalCity, Dungeon };
        foreach (Map one in all)
        {
            map = one;
            BuildMap(rigPrefab, simulatorPrefab);
        }

        // Loading a level goes by its place in the build list, which has to match GameMap.Names.
        string[] paths = all.Select(m => ScenePath(m.Scene)).ToArray();
        EditorBuildSettings.scenes = paths.Select(p => new EditorBuildSettingsScene(p, true))
            .Concat(EditorBuildSettings.scenes.Where(s => !paths.Contains(s.path))).ToArray();
        AssetDatabase.SaveAssets(); // batch mode forgets the list otherwise
        EditorSceneManager.OpenScene(paths[0]);
        Debug.Log("[Horror] Levels built. Press Play.");
    }

    static string ScenePath(string name) => $"Assets/Scenes/{name}.unity";

    static void BuildMap(GameObject rigPrefab, GameObject simulatorPrefab)
    {
        random = new System.Random(11); // the same clutter every time
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SetMood();

        // Player, with the flashlight in the right hand.
        var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
        Camera camera = rig.GetComponentInChildren<Camera>();
        var origin = rig.GetComponent<XROrigin>();
        origin.CameraYOffset = PlayerEyeHeight; // a headset that knows where the floor is uses the real height
        PrefabUtility.RecordPrefabInstancePropertyModifications(origin);
        Transform offset = origin.CameraFloorOffsetObject.transform; // without a headset only this is used
        offset.localPosition = Vector3.up * PlayerEyeHeight;
        PrefabUtility.RecordPrefabInstancePropertyModifications(offset);
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = map.OpenSky ? map.Fog : Color.black;
        camera.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        foreach (string side in new[] { "Left", "Right" }) AddReach(FindPart(rig.transform, $"{side} Controller"), $"{side} Reach");
        Transform hand = FindPart(rig.transform, "Right Reach");
        Light beam = MakeLight("Flashlight", LightType.Spot, new Color(1f, 0.95f, 0.82f), 42f, 20f, hand, new Vector3(0f, 0f, 0.13f));
        beam.spotAngle = 52f;
        beam.innerSpotAngle = 14f;
        beam.shadows = LightShadows.Soft;
        var flashlight = beam.gameObject.AddComponent<Flashlight>();
        var flashlightData = new SerializedObject(flashlight);
        flashlightData.FindProperty("startsOn").boolValue = true;
        flashlightData.ApplyModifiedPropertiesWithoutUndo();

        PlayerBody playerBody = MakePlayerBody(rig.transform, camera.transform, flashlight);

        // The simulator lets the level run without a headset. EditorOnly leaves it out of builds.
        var simulator = (GameObject)PrefabUtility.InstantiatePrefab(simulatorPrefab);
        simulator.tag = "EditorOnly";
        var keys = simulator.GetComponentInChildren<XRInteractionSimulator>();
        keys.bodyTranslateMultiplier = 11f; // W A S D at walking pace, about 2.2 m/s
        PrefabUtility.RecordPrefabInstancePropertyModifications(keys);

        modeWall = null;
        game = new GameObject("Horror Game").AddComponent<HorrorGame>();
        level = new GameObject("Level").transform;
        var ways = new SerializedObject(level.gameObject.AddComponent<LevelNavMesh>());
        ways.FindProperty("radius").floatValue = map.IsImposter ? 0.3f : 0f; // the house has narrow doors
        ways.ApplyModifiedPropertiesWithoutUndo();

        rig.transform.position = PlayerStart;
        Assign(rig.AddComponent<PlayerWalls>(), ("eyes", camera.transform), ("level", level));
        map.Build();
        looseThings = new GameObject("Loose Things").transform;
        map.LooseThings();
        foreach (Vector3 at in map.Fuses) MakePickup("Fuse", at, Pickup.Kind.Fuse, true);
        foreach (Vector3 at in map.Batteries) MakePickup("Battery", at, Pickup.Kind.Battery, at.y == 0f);
        foreach (Vector3 at in map.Bones) MakePickup("Bone", at, Pickup.Kind.Bone, true);

        var spots = new List<Transform>();
        foreach (Vector3 at in map.HidingSpots)
        {
            var spot = new GameObject("Hiding Spot").transform;
            spot.SetParent(level);
            spot.position = at;
            spots.Add(spot);
        }

        // The exit is a steel shutter that slides up into the wall.
        var shutter = new MeshBuilder();
        shutter.Box(new Vector3(-0.07f, 0f, -1.4f), new Vector3(0.07f, 2.8f, 1.4f));
        Transform exitDoor = MakeSolid("Exit Door", shutter, "Corrugated", map.Exit, false).transform;
        Light exitLight = MakeLight("Exit Light", LightType.Point, Color.red, 3f, 6f, level, map.Exit + new Vector3(-0.9f, 3.2f, 0f));

        Stalker stalker = MakeSpider(flashlight, spots);
        Ghost ghost = MakeGhost(flashlight, stalker);
        Chaser chaser = MakeChaser(stalker);
        Mannequin mannequin = MakeMannequin(stalker, spots);
        if (chaser != null || map.OnlyMannequin)
            foreach (Object other in new Object[] { stalker, ghost })
            {
                var stays = new SerializedObject(other);
                stays.FindProperty("staysAway").boolValue = true;
                stays.ApplyModifiedPropertiesWithoutUndo();
            }
        if (map.Warning != null)
        {
            var words = new SerializedObject(game);
            words.FindProperty("warning").stringValue = map.Warning;
            words.ApplyModifiedPropertiesWithoutUndo();
        }
        Assign(game, ("chaser", chaser), ("flashlight", flashlight), ("stalker", stalker), ("exitDoor", exitDoor),
            ("exitLight", exitLight), ("message", MakeMessage(camera.transform)));
        PlayerMenu menu = MakeMenu(rig.transform, camera.transform, flashlight, stalker, ghost);
        Transform leftHand = FindPart(rig.transform, "Left Reach"), rightHand = FindPart(rig.transform, "Right Reach");
        Assign(rig.AddComponent<GorillaMove>(), ("eyes", camera.transform), ("leftHand", leftHand), ("rightHand", rightHand), ("level", level));
        foreach (OwnerHammer tool in Object.FindObjectsByType<OwnerHammer>(FindObjectsInactive.Include)) Assign(tool, ("chaser", chaser));
        MonsterMode monster = MakeMonsterMode(flashlight, stalker, ghost, playerBody, menu, camera.transform, leftHand, rightHand);
        Assign(menu, ("monsterMode", monster));
        var rip = game.gameObject.AddComponent<SelfRip>();
        Assign(rip, ("game", game), ("body", playerBody), ("monster", monster), ("eyes", camera.transform), ("leftHand", leftHand), ("rightHand", rightHand));
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh round = sphere.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(sphere);
        Assign(game.gameObject.AddComponent<CoopLevel>(), ("game", game), ("chaser", chaser), ("level", level), ("toxic", materials["LiquidGreen"]), ("ball", round), ("lever", modeWall), ("spider", stalker), ("ghost", ghost), ("mannequin", mannequin), ("monster", monster), ("rip", rip), ("petModel", MakePet()), ("vote", MakeVoteRoom(monster, camera.transform)), ("roulette", MakeRouletteRoom(camera.transform)), ("sandbox", MakeSandbox(monster, camera.transform, leftHand, rightHand)), ("race", MakeRace(camera.transform, leftHand, rightHand, flashlight, playerBody)), ("simon", MakeSimonRoom(camera.transform)), ("night", MakeNightRoom(camera.transform, flashlight)), ("survival", MakeSurvival(camera.transform, leftHand, rightHand)), ("ownerGun", MakeOwnerGun(monster, rightHand)), ("finds", MakeFinds(camera.transform, leftHand, rightHand)), ("flashlight", flashlight), ("body", playerBody), ("rig", rig.transform),
            ("eyes", camera.transform), ("leftHand", leftHand), ("rightHand", rightHand), ("friend", MakeFriend()));
        PlaceGenerators();
        PlaceLeaderboards();
        EditorSceneManager.SaveScene(scene, ScenePath(map.Scene));
        HideWhatWallsHide();
        EditorSceneManager.SaveScene(scene, ScenePath(map.Scene));
    }

    static readonly string[] Blocks = { "Wall", "Ceiling", "Floor", "Partition", "Cubicle", "Pillar", "Tunnel Lining", "Tunnel Roof", "Roof", "Shed Roof" };
    static readonly string[] Buildings = { "BuildingA", "BuildingB", "BuildingC", "HouseTall", "HousePale", "HouseGrey" };

    /// <summary>
    /// Works out ahead of time what can be seen from where, so the headset doesn't draw rooms that are behind a wall.
    /// Only walls hide things. Everything can be hidden, also what moves.
    /// </summary>
    static void HideWhatWallsHide()
    {
        // The two cities are mostly one open street: it saved hardly any drawing there, and took up the most room in the download.
        if (map.Scene == "City" || map.Scene == "NormalCity")
        {
            StaticOcclusionCulling.Clear();
            return;
        }
        foreach (MeshRenderer part in level.GetComponentsInChildren<MeshRenderer>())
        {
            bool blocks = Blocks.Contains(part.name) || Buildings.Contains(part.name);
            if (blocks) GameObjectUtility.SetStaticEditorFlags(part.gameObject, GameObjectUtility.GetStaticEditorFlags(part.gameObject) | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }
        StaticOcclusionCulling.smallestOccluder = 1.6f;
        StaticOcclusionCulling.smallestHole = 0.3f;
        StaticOcclusionCulling.backfaceThreshold = 100f;
        bool done = StaticOcclusionCulling.Compute();
        Debug.Log($"[Horror] {map.Scene}: hiding {(done ? "worked out" : "FAILED")}, {StaticOcclusionCulling.umbraDataSize / 1024} KB");
    }

    static readonly Map Hospital = new Map
    {
        Scene = "HorrorLevel1",
        HasMannequin = true,
        Start = new Vector3(2.5f, 0f, -32.5f),
        Exit = new Vector3(29f, 0f, 5.5f),
        SafeRoom = new Bounds(new Vector3(2.5f, 1.5f, -29f), new Vector3(9.2f, 6f, 10.2f)),
        MoreSafe = new[] { new Bounds(new Vector3(2.5f, 1.5f, -39.5f), new Vector3(9.2f, 6f, 11.4f)), new Bounds(new Vector3(13f, 1.5f, -31.2f), new Vector3(12.6f, 6f, 5.4f)) },
        Build = () =>
        {
            BuildRooms();
            BuildStartExtras();
            FurnishHall();
            FurnishOffice();
            FurnishLab();
            FurnishTunnel();
            FurnishStorage();
            FurnishSafeRoom();
            FurnishLongHall();
            FurnishCanteen();
            FurnishEngineRoom();
            FurnishRoom("Children's Ward", new Vector3(-18f, 0f, -32f), new Vector3(-3f, Height, -20f), FurnishWard);
            FurnishRoom("Archive", new Vector3(9f, 0f, -28f), new Vector3(23f, Height, -16f), FurnishArchive);
            FurnishRoom("Washroom", new Vector3(5f, 0f, 9f), new Vector3(17f, Height, 14f), FurnishWashroom);
            FurnishRoom("Operating Room", new Vector3(5f, 0f, 18f), new Vector3(17f, Height, 27f), FurnishOperatingRoom);
        },
        LooseThings = ScatterLooseThings,
        Fuses = new[]
        {
            new Vector3(-16.6f, 0f, -30.8f), // far corner of the children's ward
            new Vector3(10.4f, 0f, -26.8f),  // behind the archive's shelves
            new Vector3(-16.2f, 0f, 25.4f),  // far corner of the lab
            new Vector3(27.2f, 0f, 18.2f),   // back of the storage room
        },
        // On a crate, unless it already lies on something
        Batteries = new[]
        {
            new Vector3(-5.3f, 0.76f, 16f), new Vector3(-1.2f, 0f, 25.8f), new Vector3(10.3f, 0f, 3f), new Vector3(21.8f, 0f, -14.8f),
            new Vector3(-3.4f, 0f, -18.6f), new Vector3(-16.4f, 0f, -18.4f), new Vector3(15.8f, 0f, 25.8f), new Vector3(15.9f, 0f, 10f),
        },
        HidingSpots = new[]
        {
            new Vector3(-9f, 0f, 24.5f), new Vector3(20f, 0f, 12f), new Vector3(-16.3f, 0f, 5.6f), new Vector3(26f, 0f, 6.5f), new Vector3(-13f, 0f, -4f),
            new Vector3(20f, 0f, -4.5f), new Vector3(-6f, 0f, -29.5f), new Vector3(20.5f, 0f, -26f), new Vector3(11f, 0f, 25f),
        },
        Places = new[]
        {
            ("Long hall", new Vector3(2.5f, 0f, -12f)), ("Canteen", new Vector3(-6.5f, 0f, -8.5f)), ("Engine room", new Vector3(14f, 0f, -5f)),
            ("Office", new Vector3(-7.5f, 0f, 10f)), ("Lab", new Vector3(-9f, 0f, 23f)), ("Tunnel", new Vector3(14f, 0f, 5.5f)),
            ("Storage", new Vector3(21f, 0f, 14.5f)), ("Exit", new Vector3(26f, 0f, 5.5f)), ("Children's ward", new Vector3(-8.7f, 0f, -22.4f)),
            ("Archive", new Vector3(20.8f, 0f, -17.4f)), ("Washroom", new Vector3(12.6f, 0f, 12f)), ("Operating room", new Vector3(10.2f, 0f, 19.6f)),
        },
    };

    // ---------- Rooms ----------

    struct Opening
    {
        public float From, To, Bottom, Top;
    }

    static Opening Doorway(float from, float to, float top = 2.35f) => new Opening { From = from, To = to, Top = top };
    static Opening Window(float from, float to) => new Opening { From = from, To = to, Bottom = 1.15f, Top = 2.15f };

    static void BuildRooms()
    {
        // Walls along z (fixed x)
        WallAlongZ(0f, 0f, 27f, "Plaster", Doorway(9f, 10.6f), Doorway(14f, 15.6f));
        WallAlongZ(5f, 0f, 20f, "Plaster", Doorway(4.2f, 6.8f, 2.7f), Doorway(15.1f, 16.9f));
        WallAlongZ(-18f, 4f, 27f, "Plaster", Window(7f, 11f), Window(13f, 17f));
        WallAlongZ(17f, 9f, 20f, "Plaster", Doorway(15.1f, 16.9f));
        WallAlongZ(29f, 9f, 20f, "Plaster");
        WallAlongZ(29f, 2f, 9f, "Corrugated", 4.5f, Doorway(4.1f, 6.9f, 2.8f));

        // Walls along x (fixed z)
        WallAlongX(0f, 0f, 5f, "Plaster", Doorway(1.1f, 3.9f, 2.7f));
        WallAlongX(20f, 0f, 5f, "Plaster");
        WallAlongX(4f, -18f, 0f, "Plaster");
        WallAlongX(20f, -18f, 0f, "Plaster", Doorway(-16.8f, -15.2f), Window(-13.4f, -9.4f), Window(-8.4f, -4.4f), Doorway(-3.2f, -1.6f));
        WallAlongX(27f, -18f, 0f, "Plaster");
        WallAlongX(2f, 5f, 29f, "Corrugated", 2.7f, Doorway(12.9f, 15.1f));
        WallAlongX(9f, 5f, 29f, "Corrugated", Height, Doorway(13.1f, 14.7f), Doorway(21.8f, 24.2f, 2.5f));
        WallAlongX(14f, 5f, 17f, "Plaster", Doorway(6f, 7.6f));
        WallAlongX(18f, 5f, 17f, "Plaster", Doorway(9.2f, 11f));
        WallAlongX(20f, 17f, 29f, "Plaster");

        Slab(0f, 5f, 0f, 20f, "BigTile", true);
        Slab(-18f, 0f, 4f, 27f, "BigTile", true);
        Slab(5f, 17f, 14f, 18f, "BigTile", true);
        Slab(17f, 29f, 9f, 20f, "BigTile", true);
        Slab(5f, 31f, 2f, 9f, "DiamondPlate", true);

        // Steel sheets cover the hall's plaster on the tunnel side.
        var lining = new MeshBuilder();
        WallPieces(lining, false, 5.23f, 2f, 9f, 0.06f, 4.5f, new[] { Doorway(4.2f, 6.8f, 2.7f) });
        MakeSolid("Tunnel Lining", lining, "Corrugated", Vector3.zero, true);
        BuildTunnelRoof();

        // South half: the safe room, the long hall, the canteen and the engine room
        WallAlongX(-34f, -2f, 7f, "Plaster", Doorway(-0.95f, 0.25f, 2.1f));
        WallAlongX(-24f, -2f, 7f, "Plaster", Doorway(1.6f, 3.4f));
        WallAlongZ(-2f, -34f, -24f, "Plaster");
        WallAlongZ(7f, -34f, -24f, "Plaster", Doorway(-30.9f, -29.1f, 2.4f));
        WallAlongZ(0f, -24f, 0f, "Plaster", Doorway(-17f, -15.2f), Window(-13.4f, -9f), Doorway(-7f, -5.2f));
        WallAlongZ(5f, -24f, 0f, "Plaster", Doorway(-10.3f, -8.3f, 2.5f));
        WallAlongX(-20f, -18f, 0f, "Plaster", Doorway(-9.6f, -7.8f));
        WallAlongX(-2f, -18f, 0f, "Plaster");
        WallAlongZ(-18f, -20f, -2f, "Plaster", Window(-16f, -12f), Window(-9f, -5f));
        WallAlongX(-16f, 5f, 23f, "Plaster", Doorway(17f, 18.8f));
        WallAlongX(-2f, 5f, 23f, "Plaster", Doorway(12.9f, 15.1f));
        WallAlongZ(23f, -16f, -2f, "Plaster");
        WallAlongZ(12.5f, -2f, 2f, "Plaster");
        WallAlongZ(15.5f, -2f, 2f, "Plaster");
        Slab(-2f, 7f, -34f, -24f, "BigTile", true);
        Slab(0f, 5f, -24f, 0f, "BigTile", true);
        Slab(-18f, 0f, -20f, -2f, "BigTile", true);
        Slab(5f, 23f, -16f, -2f, "Concrete", true);
        Slab(12.5f, 15.5f, -2f, 2f, "Concrete", true);
        Stripe(2.5f, -24f, 1.8f, false);
        Stripe(5f, -9.3f, 2f, true);
        Stripe(0f, -16.1f, 1.8f, true);
        Stripe(0f, -6.1f, 1.8f, true);
        Stripe(14f, -2f, 2.2f, false);
        Stripe(14f, 2f, 2.2f, false);
        Pane(false, 0f, -13.4f, -11.4f);
        Pane(false, -18f, -16f, -12f);
        Pane(false, -18f, -9f, -5f);

        // Children's ward, archive, operating room. The washroom is walled in already.
        WallAlongX(-32f, -18f, -3f, "Plaster");
        WallAlongZ(-18f, -32f, -20f, "Plaster", Window(-29f, -25f));
        WallAlongZ(-3f, -32f, -20f, "Plaster");
        WallAlongX(-28f, 9f, 23f, "Plaster");
        WallAlongZ(9f, -28f, -16f, "Plaster");
        WallAlongZ(23f, -28f, -16f, "Plaster");
        WallAlongX(27f, 5f, 17f, "Plaster");
        WallAlongZ(5f, 20f, 27f, "Plaster");
        WallAlongZ(17f, 20f, 27f, "Plaster");
        Slab(-18f, -3f, -32f, -20f, "BigTile", true);
        Slab(9f, 23f, -28f, -16f, "Concrete", true);
        Slab(5f, 17f, 9f, 14f, "BigTile", true);
        Slab(5f, 17f, 18f, 27f, "BigTile", true);
        Stripe(-8.7f, -20f, 1.8f, false);
        Stripe(17.9f, -16f, 1.8f, false);
        Stripe(13.9f, 9f, 1.6f, false);
        Stripe(6.8f, 14f, 1.6f, false);
        Stripe(10.1f, 18f, 1.8f, false);
        Pane(false, -18f, -29f, -25f);

        // Striped warning strips in the doorways
        Stripe(0f, 9.8f, 1.6f, true);
        Stripe(0f, 14.8f, 1.6f, true);
        Stripe(5f, 5.5f, 2.6f, true);
        Stripe(5f, 16f, 1.8f, true);
        Stripe(17f, 16f, 1.8f, true);
        Stripe(28.7f, 5.5f, 2.8f, true);
        Stripe(23f, 9f, 2.4f, false);

        // Grimy panes fill part of each window, so you can see through the rest.
        Pane(true, 20f, -11.4f, -9.4f);
        Pane(true, 20f, -8.4f, -6.4f);
        Pane(false, -18f, 7f, 11f);
        Pane(false, -18f, 13f, 17f);
    }

    static void WallAlongX(float z, float from, float to, string material, params Opening[] openings) => WallAlongX(z, from, to, material, Height, openings);
    static void WallAlongZ(float x, float from, float to, string material, params Opening[] openings) => WallAlongZ(x, from, to, material, Height, openings);

    static void WallAlongX(float z, float from, float to, string material, float height, params Opening[] openings)
    {
        var mesh = new MeshBuilder();
        WallPieces(mesh, true, z, from - WallThickness / 2f, to + WallThickness / 2f, WallThickness, height, openings);
        MakeSolid("Wall", mesh, material, Vector3.zero, true);
    }

    static void WallAlongZ(float x, float from, float to, string material, float height, params Opening[] openings)
    {
        var mesh = new MeshBuilder();
        // Stops at the faces of the crossing walls, so no two faces overlap and flicker.
        WallPieces(mesh, false, x, from + WallThickness / 2f, to - WallThickness / 2f, WallThickness, height, openings);
        MakeSolid("Wall", mesh, material, Vector3.zero, true);
    }

    /// <summary>Splits a wall into solid boxes around its doorways and windows, listed in order.</summary>
    static void WallPieces(MeshBuilder mesh, bool alongX, float line, float from, float to, float thickness, float height, Opening[] openings)
    {
        void Piece(float a, float b, float bottom, float top)
        {
            if (b - a < 0.001f || top - bottom < 0.001f) return;
            float near = line - thickness / 2f, far = line + thickness / 2f;
            if (alongX) mesh.Box(new Vector3(a, bottom, near), new Vector3(b, top, far));
            else mesh.Box(new Vector3(near, bottom, a), new Vector3(far, top, b));
        }

        float at = from;
        foreach (Opening opening in openings)
        {
            Piece(at, opening.From, 0f, height);
            Piece(opening.From, opening.To, 0f, opening.Bottom);
            Piece(opening.From, opening.To, opening.Top, height);
            at = opening.To;
        }
        Piece(at, to, 0f, height);
    }

    static void Slab(float x0, float x1, float z0, float z1, string floor, bool hasCeiling)
    {
        var below = new MeshBuilder();
        below.Box(new Vector3(x0, -0.2f, z0), new Vector3(x1, 0f, z1));
        MakeSolid("Floor", below, floor, Vector3.zero, true);
        if (!hasCeiling || floor == "DiamondPlate") return;
        var above = new MeshBuilder();
        above.Box(new Vector3(x0, Height, z0), new Vector3(x1, Height + 0.2f, z1));
        MakeSolid("Ceiling", above, map.Ceiling, Vector3.zero, true);
    }

    static void BuildTunnelRoof()
    {
        // The arch in cross-section: z, then y
        var arch = new[] { new Vector2(2.15f, 2.6f), new Vector2(2.75f, 3.55f), new Vector2(3.9f, 4.2f), new Vector2(5.5f, 4.4f), new Vector2(7.1f, 4.2f), new Vector2(8.25f, 3.55f), new Vector2(8.85f, 2.6f) };
        var roof = new MeshBuilder();
        float along = 0f;
        for (int i = 0; i < arch.Length - 1; i++)
        {
            float next = along + Vector2.Distance(arch[i], arch[i + 1]);
            Vector3 a = new Vector3(5f, arch[i].y, arch[i].x), b = new Vector3(5f, arch[i + 1].y, arch[i + 1].x);
            Vector3 length = Vector3.right * 24f;
            // Facing down into the tunnel
            roof.Quad(b, a, a + length, b + length,
                new Vector2(0f, next / TextureSize), new Vector2(0f, along / TextureSize),
                new Vector2(24f / TextureSize, along / TextureSize), new Vector2(24f / TextureSize, next / TextureSize));
            along = next;
        }
        MakeSolid("Tunnel Roof", roof, "Corrugated", Vector3.zero, true);

        // Ribs every few metres hide the joints
        for (float x = 8f; x < 29f; x += 4f)
        {
            var rib = new MeshBuilder();
            for (int i = 0; i < arch.Length - 1; i++)
            {
                Vector2 middle = new Vector2(5.5f, 2.4f);
                Vector2 a = arch[i], b = arch[i + 1], c = Vector2.MoveTowards(b, middle, 0.12f), d = Vector2.MoveTowards(a, middle, 0.12f);
                Vector3 At(Vector2 p, float dx) => new Vector3(x + dx, p.y, p.x);
                rib.Quad(At(d, -0.07f), At(c, -0.07f), At(c, 0.07f), At(d, 0.07f));
                rib.Quad(At(a, -0.07f), At(b, -0.07f), At(c, -0.07f), At(d, -0.07f));
                rib.Quad(At(d, 0.07f), At(c, 0.07f), At(b, 0.07f), At(a, 0.07f));
            }
            rib.Box(new Vector3(x - 0.07f, 0f, 2.2f), new Vector3(x + 0.07f, 2.65f, 2.32f));
            if (x < 21f || x > 25f) rib.Box(new Vector3(x - 0.07f, 0f, 8.68f), new Vector3(x + 0.07f, 2.65f, 8.8f));
            MakeSolid("Rib", rib, "Metal", Vector3.zero, true);
        }
    }

    static void Stripe(float x, float z, float length, bool alongZ)
    {
        var mesh = new MeshBuilder();
        Vector3 half = alongZ ? new Vector3(0.18f, 0f, length / 2f) : new Vector3(length / 2f, 0f, 0.18f);
        var a = new Vector3(-half.x, 0f, -half.z);
        var c = new Vector3(half.x, 0f, half.z);
        float repeat = length / 1.6f;
        Vector2 u = new Vector2(repeat, 0f), v = new Vector2(0f, 0.22f);
        if (alongZ) mesh.Quad(a, new Vector3(a.x, 0f, c.z), c, new Vector3(c.x, 0f, a.z), Vector2.zero, u, u + v, v);
        else mesh.Quad(a, new Vector3(a.x, 0f, c.z), c, new Vector3(c.x, 0f, a.z), Vector2.zero, v, u + v, u);
        MakeSolid("Stripe", mesh, "Hazard", new Vector3(x, 0.006f, z), true, false);
    }

    static void Pane(bool alongX, float line, float from, float to)
    {
        var mesh = new MeshBuilder();
        if (alongX) mesh.Box(new Vector3(from, 1.15f, line - 0.02f), new Vector3(to, 2.15f, line + 0.02f));
        else mesh.Box(new Vector3(line - 0.02f, 1.15f, from), new Vector3(line + 0.02f, 2.15f, to));
        MakeSolid("Window Pane", mesh, "DirtyGlass", Vector3.zero, true);
    }

    // ---------- Furniture and lights ----------

    static float Range(float low, float high) => low + (float)random.NextDouble() * (high - low);

    static void FurnishHall()
    {
        MakeAlarm(new Vector3(2.6f, 1.95f, 19.78f), Vector3.back);
        Solid("Crate", new Vector3(0.95f, 0f, 19.05f), 4f, 1.75f);
        Solid("Crate", new Vector3(4.2f, 0f, 18.6f), -6f, 1.35f);
        Solid("LongCrate", new Vector3(2.75f, 0f, 19.3f), 3f);
        MakeLight("Dim Hall Light", LightType.Point, new Color(0.8f, 0.85f, 0.9f), 5f, 12f, level, new Vector3(2.5f, 2.7f, 6f));
        MakeLight("Far Hall Light", LightType.Point, new Color(0.8f, 0.85f, 0.9f), 4f, 11f, level, new Vector3(2.5f, 2.7f, 13.5f));
        Place("Papers", new Vector3(1.4f, 0f, 7.5f), 20f);
        MakeCobweb(new Vector3(0.2f, Height, 12.4f), Vector3.right, 1.2f);
        MakeCobweb(new Vector3(4.8f, Height, 1.2f), Vector3.left, 1.4f);

        // The passage to the storage room
        Solid("Barrel", new Vector3(8.2f, 0f, 14.6f), 40f);
        Place("Rubble", new Vector3(12.5f, 0f, 17.2f), 80f, 1.2f);
        MakeBulb(new Vector3(11f, Height, 16f), 0.85f);
        MakeCobweb(new Vector3(9.5f, Height, 14.2f), Vector3.forward, 1.3f);
        MakeCobweb(new Vector3(14f, Height, 17.8f), Vector3.back, 1.1f);
    }

    static void FurnishOffice()
    {
        // Pairs of desks in rows, with one chair knocked over
        int count = 0;
        foreach (float z in new[] { 8f, 12f, 16f })
        foreach (float x in new[] { -13.5f, -9.5f, -5.5f })
        {
            float turn = Range(-7f, 7f);
            Vector3 at = new Vector3(x + Range(-0.15f, 0.15f), 0f, z + Range(-0.15f, 0.15f));
            Solid("Desk", at, turn);
            // The chair goes on the open side of the desk.
            Vector3 seat = at + Quaternion.Euler(0f, turn, 0f) * new Vector3(Range(0.2f, 0.45f), 0f, -0.85f);
            if (count == 4) Topple("OfficeChair", seat + Vector3.back * 0.3f, 200f);
            else Place("OfficeChair", seat, Range(-60f, 60f));
            if (count % 3 != 0 && count != 8) Place("Monitor", at + new Vector3(0.25f, 0.76f, 0.1f), 180f + turn + Range(-20f, 20f));
            if (count % 2 == 0) Place("Papers", at + new Vector3(-0.3f, 0.765f, 0f), Range(0f, 360f), 0.6f);
            count++;
        }
        Place("Papers", new Vector3(-7.4f, 0f, 14f), 50f);
        Place("Papers", new Vector3(-11.6f, 0f, 9.7f), 130f);

        // Cold light falls across the room from high up.
        foreach (var from in new[] { new Vector3(-16.5f, 3.4f, 18.5f), new Vector3(-3f, 3.4f, 6f) })
        {
            Light cold = MakeLight("Cold Light", LightType.Spot, new Color(0.62f, 0.74f, 1f), 75f, 24f, level, from);
            cold.transform.LookAt(new Vector3(-9f, 0f, 12f));
            cold.spotAngle = 110f;
            cold.innerSpotAngle = 30f;
            cold.shadows = LightShadows.Soft;
        }
        MakeCobweb(new Vector3(-17.8f, Height, 12f), Vector3.right, 1.6f);
        MakeCobweb(new Vector3(-0.2f, Height, 18f), Vector3.left, 1.5f);
        MakeCobweb(new Vector3(-6f, Height, 4.2f), Vector3.forward, 1.3f);
    }

    static void FurnishLab()
    {
        Solid("Bed", new Vector3(-13f, 0f, 26f), 90f);
        Solid("Bed", new Vector3(-5.6f, 0f, 25.9f), 82f);
        Place("Cocoon", new Vector3(-10.8f, Height, 26f), 30f, 1.1f);
        Place("Cocoon", new Vector3(-8.2f, Height, 25.8f), 190f, 0.95f);
        Place("Cocoon", new Vector3(-3.2f, Height, 24.2f), 100f, 1.05f);
        Place("EggSacs", new Vector3(-10.2f, 0f, 26.1f), 10f, 1.5f);
        Place("EggSacs", new Vector3(-17f, 0f, 21.4f), 140f, 1.3f);
        Place("EggSacs", new Vector3(-7.7f, 0f, 26.3f), 250f, 1.1f);
        MakeBulb(new Vector3(-9f, Height, 23.4f), 0.6f);
        foreach (float x in new[] { -16f, -12f, -9.4f, -6.6f, -3f }) MakeCobweb(new Vector3(x, Height, 26.8f), Vector3.back, Range(1.3f, 2.1f));
        MakeCobweb(new Vector3(-17.8f, Height, 24f), Vector3.right, 1.9f);
    }

    static void FurnishTunnel()
    {
        foreach (float x in new[] { 10f, 18f, 26f })
        foreach (bool left in new[] { true, false })
        {
            Vector3 into = left ? Vector3.forward : Vector3.back;
            Vector3 at = new Vector3(x, 2.25f, left ? 2.24f : 8.76f);
            Place("Sconce", at, Quaternion.LookRotation(into).eulerAngles.y);
            Light up = MakeLight("Wall Lamp", LightType.Spot, new Color(1f, 0.93f, 0.8f), 24f, 9f, level, at + into * 0.22f);
            up.transform.rotation = Quaternion.LookRotation(Vector3.up + into * 0.55f);
            up.spotAngle = 120f;
            up.innerSpotAngle = 20f;
        }
        foreach (float x in new[] { 10f, 18f, 26f })
            MakeLight("Tunnel Light", LightType.Point, new Color(1f, 0.93f, 0.8f), 5f, 10f, level, new Vector3(x, 2.5f, 5.5f));
        MakeScreen(new Vector3(16f, 1.75f, 8.72f), Vector3.back);
        Solid("Barrel", new Vector3(7.2f, 0f, 2.7f), 10f);
        Solid("Barrel", new Vector3(7.9f, 0f, 2.75f), 100f);
        Solid("Crate", new Vector3(20.2f, 0f, 2.85f), 5f, 1.2f);
        Solid("LongCrate", new Vector3(21.8f, 0f, 2.75f), -4f);
        Place("Rubble", new Vector3(11.5f, 0f, 8.1f), 60f, 1.1f);
        Place("Planks", new Vector3(26.8f, 0f, 8f), 25f);
    }

    static void FurnishStorage()
    {
        MakeAlarm(new Vector3(28.78f, 2.4f, 12f), Vector3.left);
        MakeBulb(new Vector3(24f, Height, 15f), 0.4f);
        Solid("Crate", new Vector3(18.2f, 0f, 18.9f), 3f, 1.8f);
        Solid("Crate", new Vector3(19.7f, 0f, 19.1f), -5f, 1.4f);
        Solid("Crate", new Vector3(18.25f, 1.26f, 18.9f), 21f, 1.1f);
        Solid("Crate", new Vector3(28.2f, 0f, 14.6f), 2f, 1.5f);
        Solid("Crate", new Vector3(24.4f, 0f, 19f), 12f, 1.6f);
        Solid("Crate", new Vector3(23f, 0f, 13f), 33f, 1.3f);
        Solid("LongCrate", new Vector3(28.2f, 1.05f, 14.6f), 84f);
        Solid("Barrel", new Vector3(18f, 0f, 10f), 0f);
        Solid("Barrel", new Vector3(18.7f, 0f, 10.1f), 70f);
        Solid("Barrel", new Vector3(18.3f, 0f, 10.75f), 200f);
        Place("Planks", new Vector3(21.5f, 0f, 16.8f), 70f);
        Place("Cocoon", new Vector3(26.4f, Height, 11f), 0f, 1.1f);
        MakeCobweb(new Vector3(28.8f, Height, 17f), Vector3.left, 1.8f);
        MakeCobweb(new Vector3(21f, Height, 19.8f), Vector3.back, 1.5f);
    }

    static void FurnishSafeRoom()
    {
        // Lit steadily, so it feels safe
        MakeLight("Safe Light", LightType.Point, new Color(1f, 0.86f, 0.66f), 9f, 12f, level, new Vector3(2.5f, 2.8f, -29f));
        Place("Bulb", new Vector3(2.5f, Height, -29f), 0f);
        for (int i = 0; i < 5; i++) Solid("Locker", new Vector3(-1.5f, 0f, -32.9f + i * 0.72f), 90f);
        Solid("Bed", new Vector3(5.75f, 0f, -33.25f), 90f);
        Solid("Bed", new Vector3(5.75f, 0f, -31.6f), 90f);
        Solid("Desk", new Vector3(5.6f, 0f, -25.2f), 180f);
        Place("OfficeChair", new Vector3(5.3f, 0f, -26.1f), 150f);
        Place("Papers", new Vector3(5.7f, 0.765f, -25.2f), 30f, 0.6f);
        Solid("Crate", new Vector3(-1.2f, 0f, -25f), 8f, 1.3f);
        MakeScreen(new Vector3(-0.35f, 1.8f, -24.28f), Vector3.back);
    }

    static void FurnishLongHall()
    {
        foreach (float z in new[] { -4f, -12f, -20f })
            MakeLight("Long Hall Light", LightType.Point, new Color(0.8f, 0.85f, 0.9f), 4f, 10f, level, new Vector3(2.5f, 2.7f, z));
        MakeAlarm(new Vector3(4.78f, 2.4f, -18f), Vector3.left);
        Solid("Barrel", new Vector3(4.4f, 0f, -21.5f), 30f);
        Solid("Barrel", new Vector3(4.45f, 0f, -20.8f), 140f);
        Solid("LongCrate", new Vector3(0.6f, 0f, -20.6f), 88f);
        Solid("Locker", new Vector3(4.5f, 0f, -5f), -90f);
        Solid("Locker", new Vector3(4.5f, 0f, -4.28f), -90f);
        Place("Rubble", new Vector3(1f, 0f, -2f), 20f, 1.1f);
        Place("Papers", new Vector3(3.1f, 0f, -13f), 75f);
        Place("Papers", new Vector3(1.7f, 0f, -8.6f), 10f);
        MakeCobweb(new Vector3(0.2f, Height, -19f), Vector3.right, 1.4f);
        MakeCobweb(new Vector3(4.8f, Height, -13.5f), Vector3.left, 1.7f);
    }

    static void FurnishCanteen()
    {
        foreach (float z in new[] { -16f, -11f, -6f })
        foreach (float x in new[] { -13.4f, -8.8f, -4.2f })
            Solid("CanteenTable", new Vector3(x + Range(-0.2f, 0.2f), 0f, z + Range(-0.3f, 0.3f)), Range(-9f, 9f));
        MakeBulb(new Vector3(-6.5f, Height, -8.5f), 0.7f, 12f);
        MakeBulb(new Vector3(-12.5f, Height, -13.5f), 0.5f, 12f);
        Light moon = MakeLight("Cold Light", LightType.Spot, new Color(0.62f, 0.74f, 1f), 130f, 26f, level, new Vector3(-17f, 3.4f, -3.2f));
        moon.transform.LookAt(new Vector3(-8f, 0f, -12f));
        moon.spotAngle = 105f;
        moon.innerSpotAngle = 30f;
        moon.shadows = LightShadows.Soft;
        Place("Cocoon", new Vector3(-15.6f, Height, -17.6f), 40f, 1.1f);
        Place("Cocoon", new Vector3(-10.6f, Height, -18.8f), 120f, 0.95f);
        Place("EggSacs", new Vector3(-17.2f, 0f, -10.6f), 20f, 1.4f);
        Place("Papers", new Vector3(-6.6f, 0f, -13.4f), 60f);
        foreach (float x in new[] { -16.5f, -12f, -7f }) MakeCobweb(new Vector3(x, Height, -19.8f), Vector3.forward, Range(1.4f, 2.1f));
        MakeCobweb(new Vector3(-17.8f, Height, -11f), Vector3.right, 1.8f);
    }

    static void FurnishEngineRoom()
    {
        Solid("Generator", new Vector3(11f, 0f, -9.2f), 0f);
        Solid("Generator", new Vector3(17f, 0f, -9.2f), 0f);
        for (int i = 0; i < 4; i++) Solid("Shelf", new Vector3(7.2f + i * 2.1f, 0f, -15.45f), 0f);
        Solid("Shelf", new Vector3(22.45f, 0f, -7f), 90f);
        Solid("Barrel", new Vector3(6f, 0f, -3f), 0f);
        Solid("Barrel", new Vector3(6.7f, 0f, -2.8f), 50f);
        Solid("Barrel", new Vector3(6.2f, 0f, -3.8f), 120f);
        Solid("Crate", new Vector3(18.6f, 0f, -3f), 10f, 1.5f);
        MakeAlarm(new Vector3(22.78f, 2.4f, -12f), Vector3.left);
        MakeBulb(new Vector3(8.5f, Height, -5.5f), 0.6f, 11f);
        MakeBulb(new Vector3(17f, Height, -12.6f), 0.4f, 11f);
        MakeBulb(new Vector3(18.5f, Height, -5f), 0.7f, 9f);
        MakeBulb(new Vector3(14f, 3.55f, 0f), 0.8f);
        Place("Rubble", new Vector3(20.5f, 0f, -3f), 10f, 1.3f);
        MakeCobweb(new Vector3(22.8f, Height, -4f), Vector3.left, 1.8f);
        MakeCobweb(new Vector3(12f, Height, -2.2f), Vector3.back, 1.4f);
    }

    /// <summary>Furnishes a room whose lights go off while the player is far away.</summary>
    static void FurnishRoom(string name, Vector3 low, Vector3 high, System.Action furnish)
    {
        var before = new HashSet<Light>(level.GetComponentsInChildren<Light>());
        furnish();
        Light[] added = level.GetComponentsInChildren<Light>().Where(l => !before.Contains(l)).ToArray();
        var near = new GameObject($"{name} Lights").AddComponent<NearbyLights>();
        near.transform.SetParent(game.transform);
        AssignList(near, "lights", added);
        var data = new SerializedObject(near);
        data.FindProperty("room").boundsValue = new Bounds((low + high) / 2f, high - low);
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    static void FurnishWard()
    {
        foreach (var (x, z, turn) in new[] { (-14.6f, -21.6f, 0f), (-12f, -21.7f, 4f), (-5f, -23.4f, 86f), (-5.1f, -26.2f, 93f), (-13.4f, -30.6f, 180f), (-10.6f, -30.5f, 172f), (-7.8f, -30.6f, 184f) })
            Solid("Crib", new Vector3(x, 0f, z), turn);
        // A ring of dolls, all looking at the middle
        var middle = new Vector3(-10.4f, 0f, -26f);
        for (int i = 0; i < 7; i++)
        {
            Vector3 way = Quaternion.Euler(0f, i * 51.4f + 12f, 0f) * Vector3.forward;
            Place("Doll", middle + way * 1.15f, Quaternion.LookRotation(-way).eulerAngles.y, Range(1f, 1.25f));
        }
        Place("Blocks", middle, 25f, 1.2f);
        Place("Doll", new Vector3(-13.3f, 0.5f, -30.5f), 10f);
        Place("Blocks", new Vector3(-6.6f, 0f, -21.6f), 130f);
        Place("Papers", new Vector3(-15.8f, 0f, -26.5f), 80f);
        MakeBulb(new Vector3(-10.4f, Height, -26f), 0.6f, 14f);
        MakeLight("Ward Window Light", LightType.Point, new Color(0.62f, 0.74f, 1f), 9f, 13f, level, new Vector3(-16.6f, 2.2f, -27f));
        MakeCobweb(new Vector3(-17.8f, Height, -22.5f), Vector3.right, 1.6f);
        MakeCobweb(new Vector3(-6f, Height, -31.8f), Vector3.forward, 1.7f);
    }

    static void FurnishArchive()
    {
        // Rows with gaps at different ends, so the way through winds back and forth
        foreach (var (z, from) in new[] { (-18.9f, 10.2f), (-21.5f, 14.1f), (-24.1f, 10.2f) })
            for (int i = 0; i < 4; i++) Solid("Bookcase", new Vector3(from + 0.05f + i * 1.97f, 0f, z), 0f);
        Solid("Bookcase", new Vector3(22.5f, 0f, -26f), 90f);
        Solid("Desk", new Vector3(19.4f, 0f, -26.9f), 174f);
        Place("OfficeChair", new Vector3(19.2f, 0f, -25.9f), 200f);
        Place("Papers", new Vector3(19.5f, 0.765f, -26.9f), 10f, 0.6f);
        foreach (var at in new[] { new Vector3(18.6f, 0f, -20.2f), new Vector3(12.4f, 0f, -22.8f), new Vector3(15f, 0f, -26f) }) Place("Papers", at, Range(0f, 360f));
        MakeBulb(new Vector3(20.6f, Height, -18.6f), 0.6f, 8f);
        MakeBulb(new Vector3(12f, Height, -25.8f), 0.65f, 11f);
        MakeCobweb(new Vector3(9.2f, Height, -20.2f), Vector3.right, 1.8f);
        MakeCobweb(new Vector3(22.8f, Height, -22.8f), Vector3.left, 1.7f);
        Place("Cocoon", new Vector3(21.8f, Height, -21.4f), 60f, 1f);
    }

    static void FurnishWashroom()
    {
        for (int i = 0; i < 3; i++) Solid("Sink", new Vector3(9.4f + i * 1.15f, 0f, 13.78f), 180f);
        for (int i = 0; i < 4; i++) Solid("StallWall", new Vector3(5.9f + i * 1.35f, 0f, 9.98f), 0f);
        for (int i = 0; i < 3; i++) Solid("Toilet", new Vector3(6.57f + i * 1.35f, 0f, 9.22f), 0f);
        Place("Rubble", new Vector3(12.4f, 0f, 9.8f), 40f, 0.9f);
        MakeBulb(new Vector3(10.6f, Height, 12f), 0.7f, 10f);
        MakeLight("Mirror Light", LightType.Point, new Color(0.7f, 0.95f, 0.85f), 1.6f, 5f, level, new Vector3(10.6f, 2.5f, 12.9f));
        MakeCobweb(new Vector3(16.8f, Height, 12.6f), Vector3.left, 1.5f);
    }

    static void FurnishOperatingRoom()
    {
        Solid("OperatingTable", new Vector3(11f, 0f, 22.6f), 20f);
        Place("SurgeryLamp", new Vector3(10.7f, Height, 22.6f), 0f);
        Light lamp = MakeLight("Surgery Light", LightType.Spot, new Color(0.9f, 1f, 0.95f), 45f, 9f, level, new Vector3(11f, 2.4f, 22.6f));
        lamp.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        lamp.spotAngle = 95f;
        lamp.innerSpotAngle = 30f;
        Solid("Drawers", new Vector3(8f, 0f, 26.4f), 180f);
        Solid("Shelf", new Vector3(12.8f, 0f, 26.45f), 0f);
        Solid("Bed", new Vector3(16f, 0f, 21f), 0f);
        Solid("Barrel", new Vector3(5.7f, 0f, 18.8f), 20f);
        MakeAlarm(new Vector3(5.22f, 2.4f, 23.4f), Vector3.right);
        Place("Papers", new Vector3(13.2f, 0f, 20.4f), 70f);
        MakeCobweb(new Vector3(16.8f, Height, 24f), Vector3.left, 1.7f);
    }

    static Ghost MakeGhost(Flashlight flashlight, Stalker spider)
    {
        Transform root = new GameObject("The Stalker").transform;
        Transform figure = MakeModel("Ghost", root).transform;
        foreach (Renderer part in figure.GetComponentsInChildren<Renderer>()) part.shadowCastingMode = ShadowCastingMode.Off;
        var ghost = root.gameObject.AddComponent<Ghost>();
        Assign(ghost, ("game", game), ("flashlight", flashlight), ("spider", spider), ("level", level), ("figure", figure));
        return ghost;
    }

    static void MakeAlarm(Vector3 at, Vector3 facing)
    {
        Place("AlarmLight", at, Quaternion.LookRotation(facing).eulerAngles.y);
        MakeLight("Alarm", LightType.Point, new Color(1f, 0.07f, 0.05f), 5f, 10f, level, at + facing * 1.1f);
    }

    static void MakeScreen(Vector3 at, Vector3 facing)
    {
        Place("Screen", at, Quaternion.LookRotation(facing).eulerAngles.y);
        MakeLight("Screen Glow", LightType.Point, new Color(1f, 0.35f, 0.3f), 0.5f, 3f, level, at + facing * 0.5f);
    }

    static GameObject Place(string model, Vector3 position, float yaw, float scale = 1f)
    {
        GameObject prop = MakeModel(model, level);
        prop.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        prop.transform.localScale = Vector3.one * scale;
        foreach (Transform part in prop.GetComponentsInChildren<Transform>())
            GameObjectUtility.SetStaticEditorFlags(part.gameObject, StaticEditorFlags.BatchingStatic);
        return prop;
    }

    static void Solid(string model, Vector3 position, float yaw, float scale = 1f)
    {
        GameObject prop = Place(model, position, yaw, scale);
        AddBox(prop);
    }

    static void Topple(string model, Vector3 position, float yaw)
    {
        GameObject prop = Place(model, position + Vector3.up * 0.2f, yaw);
        prop.transform.rotation *= Quaternion.Euler(-90f, 0f, 0f);
    }

    static void AddBox(GameObject prop)
    {
        // Measured in the prop's own space, so a turned prop still gets a snug box.
        var box = prop.AddComponent<BoxCollider>();
        bool first = true;
        var bounds = new Bounds();
        foreach (MeshFilter filter in prop.GetComponentsInChildren<MeshFilter>())
        {
            Matrix4x4 toProp = prop.transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            Bounds mesh = filter.sharedMesh.bounds;
            for (int corner = 0; corner < 8; corner++)
            {
                var sign = new Vector3((corner & 1) * 2 - 1, (corner >> 1 & 1) * 2 - 1, (corner >> 2 & 1) * 2 - 1);
                Vector3 point = toProp.MultiplyPoint3x4(mesh.center + Vector3.Scale(mesh.extents, sign));
                if (first) bounds = new Bounds(point, Vector3.zero);
                else bounds.Encapsulate(point);
                first = false;
            }
        }
        box.center = bounds.center;
        box.size = bounds.size;
    }

    /// <summary>Hangs a web from the corner where a wall meets the ceiling. `outward` points into the room.</summary>
    static void MakeCobweb(Vector3 corner, Vector3 outward, float size)
    {
        Vector3 along = Vector3.Cross(Vector3.up, outward);
        var web = new GameObject("Cobweb");
        web.transform.SetParent(level);
        web.AddComponent<MeshFilter>().sharedMesh = SaveMesh("Cobweb", () => new Mesh
        {
            // x runs out from the wall and y runs down from the ceiling
            vertices = new[] { new Vector3(0, 0, 0), new Vector3(1, 0, 0), new Vector3(1, -1, 0), new Vector3(0, -1, 0) },
            uv = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) },
            triangles = new[] { 0, 1, 2, 0, 2, 3 },
        });
        var renderer = web.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = materials["Cobweb"];
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        web.transform.SetPositionAndRotation(corner, Quaternion.LookRotation(along) * Quaternion.Euler(0f, Range(-25f, 25f), 0f));
        // Flip it when the wall is on the other side of the sheet.
        float direction = Vector3.Dot(web.transform.right, outward) > 0f ? 1f : -1f;
        web.transform.localScale = new Vector3(size * direction, size * Range(0.7f, 1.1f), 1f);
    }

    static void MakeBulb(Vector3 at, float damage, float brightness = 6f)
    {
        GameObject lamp = MakeModel("Bulb", level);
        lamp.transform.position = at;
        Light light = MakeLight("Light", LightType.Point, new Color(1f, 0.68f, 0.38f), brightness, 5f + brightness, lamp.transform, new Vector3(0f, -0.62f, 0f));
        var flicker = light.gameObject.AddComponent<BulbFlicker>();
        var data = new SerializedObject(flicker);
        data.FindProperty("glass").objectReferenceValue = lamp.GetComponentInChildren<Renderer>();
        data.FindProperty("damage").floatValue = damage;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    // Kept apart from the level: the spider's paths and the walls that stop the player only count what is in the level.
    static Transform looseThings;

    static void Drop(string model, float x, float y, float z, float mass, float roll = 0f)
    {
        GameObject thing = MakeModel(model, looseThings);
        thing.transform.SetPositionAndRotation(new Vector3(x, y, z), Quaternion.Euler(0f, Range(0f, 360f), 0f) * Quaternion.Euler(roll, 0f, 0f));
        AddBox(thing);
        var body = thing.AddComponent<Rigidbody>();
        body.mass = mass;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var grab = thing.AddComponent<LooseThing>();
        grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
        grab.farAttachMode = InteractableFarAttachMode.Near; // comes to the hand instead of hanging in the air
        grab.throwOnDetach = true;
        if (model != "Mug" && model != "Bottle") return;
        var data = new SerializedObject(grab);
        data.FindProperty("fragile").boolValue = true;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    static void ScatterLooseThings()
    {
        // Safe room desk and floor, so grabbing can be tried before the spider is about
        Drop("Mug", 5.2f, 0.83f, -25.25f, 0.35f);
        Drop("TinCan", 5.95f, 0.83f, -25.3f, 0.3f);
        Drop("Wrench", 5.5f, 0.79f, -25.05f, 0.7f);
        Drop("Bottle", 0.2f, 0.16f, -25.2f, 0.4f);
        // Long hall and canteen tables
        Drop("LooseBrick", 1.3f, 0.06f, -2.6f, 1.6f);
        Drop("TinCan", 3.6f, 0.06f, -9.5f, 0.3f);
        Drop("Bottle", 1.2f, 0.16f, -15.5f, 0.4f);
        foreach (float z in new[] { -16f, -11f, -6f })
        foreach (float x in new[] { -13.4f, -8.8f, -4.2f })
            Drop(random.Next(2) == 0 ? "TinCan" : "Mug", x + 0.1f, 0.86f, z, 0.3f);
        // Engine room, hall, office, tunnel and storage
        Drop("Wrench", 9f, 0.04f, -6.5f, 0.7f);
        Drop("Wrench", 14f, 0.04f, -6.2f, 0.7f);
        Drop("LooseBrick", 19.6f, 0.06f, -4.4f, 1.6f);
        Drop("Bottle", 3.9f, 0.16f, 9f, 0.4f);
        Drop("Mug", -9.75f, 0.83f, 8f, 0.35f);
        Drop("Mug", -5.75f, 0.83f, 12f, 0.35f);
        Drop("Mug", -13.8f, 0.83f, 16f, 0.35f);
        Drop("LooseBrick", 12.4f, 0.06f, 7.4f, 1.6f);
        Drop("TinCan", 15f, 0.07f, 4f, 0.3f);
        Drop("Bottle", 22.4f, 0.16f, 16f, 0.4f);
        Drop("Wrench", 20.5f, 0.04f, 11.2f, 0.7f);
    }

    static void MakePickup(string name, Vector3 at, Pickup.Kind kind, bool onCrate)
    {
        if (onCrate) Solid("Crate", at, Range(-15f, 15f), 0.9f);
        var item = new GameObject(name);
        item.transform.position = at + Vector3.up * (onCrate ? 0.86f : 0.24f);
        GameObject model = MakeModel($"{name}Item", item.transform);
        model.transform.localScale = Vector3.one * 1.3f;
        item.AddComponent<BoxCollider>().size = new Vector3(0.18f, 0.4f, 0.18f);
        item.AddComponent<XRSimpleInteractable>();
        var pickup = item.AddComponent<Pickup>();
        Assign(pickup, ("game", game));
        var data = new SerializedObject(pickup);
        data.FindProperty("kind").enumValueIndex = (int)kind;
        data.ApplyModifiedPropertiesWithoutUndo();
        Color glow = kind == Pickup.Kind.Fuse ? new Color(1f, 0.55f, 0.15f) : kind == Pickup.Kind.Bone ? new Color(0.85f, 0.9f, 1f) : new Color(0.2f, 0.9f, 0.4f);
        MakeLight($"{name} Glow", LightType.Point, glow, 0.6f, 2.5f, item.transform, Vector3.up * 0.3f);
    }

    /// <summary>Puts everything a hand holds one step below the controller, so that gorilla movement can make the arm longer.</summary>
    static void AddReach(Transform controller, string name)
    {
        Transform reach = new GameObject(name).transform;
        reach.SetParent(controller, false);
        foreach (Transform part in controller.Cast<Transform>().Where(t => t != reach).ToArray()) part.SetParent(reach, false);
    }

    static PlayerBody MakePlayerBody(Transform rig, Transform eyes, Flashlight flashlight)
    {
        // Gloved hands take the place of the controller models.
        foreach (string side in new[] { "Left", "Right" })
            FindPart(rig, $"{side} Controller Visual").gameObject.SetActive(false);
        foreach (Transform part in rig.GetComponentsInChildren<Transform>(true))
            if (part.name.StartsWith("Pinch_Pointer")) part.gameObject.SetActive(false); // a little white drop that floats at the fingers
        PlayerBody body = MakeBody(rig, eyes, FindPart(rig, "Left Reach"), FindPart(rig, "Right Reach"), flashlight);
        AddOutfit(body.gameObject, null, FindPart(body.transform, "Left Forearm"), true, body.transform);
        return body;
    }

    /// <summary>The body a friend's headset moves. Switched off; the game copies it for each friend.</summary>
    static RemotePlayer MakeFriend()
    {
        Transform root = new GameObject("Friend").transform;
        root.position = PlayerStart;
        Transform eyes = MakePoint("Eyes", root, Vector3.up * PlayerEyeHeight);
        Transform left = MakePoint("Left Hand", root, new Vector3(-0.25f, 1.1f, 0.35f)), right = MakePoint("Right Hand", root, new Vector3(0.25f, 1.1f, 0.35f));
        Light beam = MakeLight("Flashlight", LightType.Spot, new Color(1f, 0.95f, 0.82f), 42f, 20f, right, new Vector3(0f, 0f, 0.13f));
        beam.spotAngle = 52f;
        beam.innerSpotAngle = 14f;
        beam.shadows = LightShadows.None; // four more shadows would be too much for a headset
        PlayerBody body = MakeBody(root, eyes, left, right, null);
        var data = new SerializedObject(body);
        data.FindProperty("isFriend").boolValue = true;
        data.ApplyModifiedPropertiesWithoutUndo();
        // Nails for the one who only looks like a friend. The nail models fit the open hand.
        var nails = new List<Object>();
        foreach (string model in new[] { "NailsShort", "NailsLong" })
            foreach (GameObject hand in new[] { FindPart(left, "PlayerHandOpen").gameObject, FindPart(right, "PlayerHandOpen").gameObject }) nails.Add(Template(model, hand.transform));
        AssignList(body, "nails", nails);
        TextMesh tag = MakeText("Name", root, 0.0055f);
        tag.anchor = TextAnchor.LowerCenter;
        tag.alignment = TextAlignment.Center;
        var friend = root.gameObject.AddComponent<RemotePlayer>();
        Assign(friend, ("nameTag", tag), ("body", body), ("head", eyes), ("left", left), ("right", right), ("beam", beam), ("outfit", AddOutfit(body.gameObject, FindPart(body.transform, "PlayerHead"), FindPart(body.transform, "Left Forearm"), false, body.transform)));
        AssignList(friend, "parts", root.GetComponentsInChildren<MeshRenderer>(true));
        root.gameObject.SetActive(false);
        return friend;
    }

    static PlayerBody MakeBody(Transform rig, Transform eyes, Transform left, Transform right, Flashlight flashlight)
    {
        GameObject torch = MakeModel("PlayerHandTorch", right);
        GameObject open = WithFingers(MakeModel("PlayerHandOpen", left));
        GameObject closed = WithFingers(MakeModel("PlayerHandFist", left));
        closed.SetActive(false);
        // The right hand is a left one in a mirror, for when it doesn't hold the flashlight.
        GameObject Mirrored(string model)
        {
            GameObject part = WithFingers(MakeModel(model, right));
            part.transform.localScale = new Vector3(-1f, 1f, 1f);
            part.SetActive(false);
            return part;
        }
        GameObject rightOpen = Mirrored("PlayerHandOpen"), rightClosed = Mirrored("PlayerHandFist");

        Transform root = new GameObject("Player Body").transform;
        root.SetParent(rig, false);
        var limbs = new List<Object>();
        foreach (string side in new[] { "Left", "Right" })
            foreach (string part in new[] { "UpperArm", "Forearm", "Thigh", "Shin", "Boot" })
            {
                GameObject limb = MakeModel($"Player{part}", root);
                limb.name = $"{side} {part}";
                limbs.Add(limb.transform);
            }

        var bare = new List<Object>();
        foreach (string side in new[] { "Left", "Right" })
            foreach (string layer in new[] { "Bone", "Flesh", "Skin" })
            {
                foreach (string part in new[] { "Upper", "Fore" }) bare.Add(Template(layer + part, root));
                bare.Add(side == "Left" ? WithFingers(Template(layer + "Hand", left)) : Mirrored(layer + "Hand"));
            }

        var torchRenderer = torch.GetComponentInChildren<Renderer>();
        var body = root.gameObject.AddComponent<PlayerBody>();
        Assign(body, ("eyes", eyes), ("leftWrist", MakePoint("Left Wrist", left, new Vector3(-0.0384f, 0.0004f, -0.1125f))),
            ("rightWrist", MakePoint("Right Wrist", right, new Vector3(0.0603f, 0.0495f, -0.0897f))),
            ("torso", MakeModel("PlayerTorso", root).transform), ("head", MakeModel("PlayerHead", root).transform),
            ("openHand", open), ("closedHand", closed), ("rightOpen", rightOpen), ("rightClosed", rightClosed), ("flashlight", flashlight), ("torch", torchRenderer));
        AssignList(body, "limbs", limbs);
        AssignList(body, "bare", bare);
        var data = new SerializedObject(body);
        data.FindProperty("lensMaterial").intValue = System.Array.IndexOf(torchRenderer.sharedMaterials, materials["Lamp"]);
        data.ApplyModifiedPropertiesWithoutUndo();
        return body;
    }

    // ---------- Be the Monster ----------

    static MonsterMode MakeMonsterMode(Flashlight flashlight, Stalker stalker, Ghost ghost, PlayerBody body, PlayerMenu menu, Transform eyes, Transform leftHand, Transform rightHand)
    {
        Transform parts = new GameObject("Monster Parts").transform;
        var gore = parts.gameObject.AddComponent<Gore>();
        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Assign(gore, ("bloodCap", Template("BloodCap", parts)), ("cheeseCap", Template("CheeseCap", parts)), ("wristStump", Template("WristStump", parts)), ("vein", materials["Vein"]), ("skin", materials["Skin"]), ("flesh", materials["Muscle"]), ("bone", materials["Bone"]), ("blood", materials["Blood"]), ("cheese", materials["Cheese"]),
            ("drop", ball.GetComponent<MeshFilter>().sharedMesh));
        Object.DestroyImmediate(ball);

        var places = new List<Object>();
        foreach (var (name, at) in map.Places.Where(p => p.name != "Exit"))
        {
            Transform place = new GameObject($"Go To {name}").transform;
            place.SetParent(game.transform);
            place.position = at;
            places.Add(place);
        }
        var mode = game.gameObject.AddComponent<MonsterMode>();
        Assign(mode, ("game", game), ("spider", stalker), ("ghost", ghost), ("flashlight", flashlight), ("body", body), ("menu", menu),
            ("eyes", eyes), ("leftHand", leftHand), ("rightHand", rightHand), ("look", MakeMonsterLook()),
            ("tornLeft", MakeTornArm("Left", parts)), ("tornRight", MakeTornArm("Right", parts)), ("tornHead", MakeTornHead(parts)),
            ("tornLeftHand", MakeTornHand("Left", parts)), ("tornRightHand", MakeTornHand("Right", parts)), ("tornLeg", MakeTornLeg(parts)));
        AssignList(mode, "places", places);
        return mode;
    }

    static GameObject Template(string model, Transform parent)
    {
        GameObject part = MakeModel(model, parent);
        part.SetActive(false);
        return part;
    }

    static MonsterLook MakeMonsterLook()
    {
        Transform root = new GameObject("Monster").transform;
        Transform spider = new GameObject("Monster Spider").transform;
        spider.SetParent(root, false);
        SpiderLegs legs = MakeSpiderBody(spider);
        spider.localScale = Vector3.one * 1.7f;
        var arms = new List<Object>();
        foreach (string side in new[] { "Left", "Right" })
        {
            foreach (string part in new[] { "SpiderFemur", "SpiderTibia" })
            {
                Transform bone = MakePoint($"{side} {part}", root, Vector3.zero);
                MakeModel(part, bone);
                MakeModel("BlobArm", bone).SetActive(false);
                arms.Add(bone);
            }
            Transform claw = new GameObject($"{side} Claw").transform;
            claw.SetParent(root, false);
            GameObject model = MakeModel("MonsterClaw", claw);
            model.transform.localScale = new Vector3(side == "Left" ? -1.5f : 1.5f, 1.5f, 1.5f); // the thumbs point inwards
            arms.Add(claw);
        }
        var metal = new List<Object>();
        foreach (string end in new[] { "RobotClaw", "RobotSaw" })
            foreach (string part in new[] { "RobotArm", "RobotArm", end }) metal.Add(MakeModel(part, root).transform);
        var look = root.gameObject.AddComponent<MonsterLook>();
        Assign(look, ("spider", spider), ("legs", legs), ("robot", MakeModel("RobotBody", root).transform), ("stalker", MakeModel("Ghost", root).transform), ("deer", MakeDeer(root)), ("bob", MakeBob(root)), ("listener", MakeListener(root, false)), ("walker", MakeListener(root, true)));
        AssignList(look, "arms", arms);
        AssignList(look, "robotArms", metal);
        root.gameObject.SetActive(false);
        return look;
    }

    /// <summary>Lies along z from the shoulder to the hand.</summary>
    static TornLimb MakeTornArm(string side, Transform parent)
    {
        Transform root = new GameObject($"Torn {side} Arm").transform;
        root.SetParent(parent, false);
        MakeModel("PlayerUpperArm", root);
        MakeModel("PlayerForearm", root).transform.localPosition = new Vector3(0f, 0f, 0.29f);
        // The hand models are made to sit around a controller, so line their wrist up with the end of the arm.
        GameObject hand = MakeHand(side, root, 0.535f);
        TornLimb limb = Finish(root, MakePoint("End", root, Vector3.zero), Vector3.back, new List<Object>());
        Assign(limb, ("handPart", hand));
        return limb;
    }

    static readonly string[] HandsWithFingers = { "PlayerHandOpen", "PlayerHandFist", "BoneHand", "FleshHand", "SkinHand" };

    /// <summary>Finds the fingers of a hand model, so that each can come off.</summary>
    static GameObject WithFingers(GameObject hand)
    {
        var fingers = hand.AddComponent<Fingers>();
        fingers.Measure(new Vector3(-0.0384f, 0.0004f, -0.1125f));
        EditorUtility.SetDirty(fingers);
        for (int k = 0; k < Fingers.Count; k++) if (fingers.Tagged(k) == 0) Debug.LogError($"[Horror] {hand.name} has no finger {k}");
        return hand;
    }

    static GameObject MakeHand(string side, Transform root, float wristAt)
    {
        GameObject hand = WithFingers(MakeModel("PlayerHandOpen", root));
        Vector3 wrist = new Vector3(-0.0384f, 0.0004f, -0.1125f);
        if (side == "Right")
        {
            hand.transform.localScale = new Vector3(-1f, 1f, 1f);
            wrist.x = -wrist.x;
        }
        hand.transform.localPosition = new Vector3(0f, 0f, wristAt) - wrist;
        return hand;
    }

    /// <summary>Lies along z from the wrist to the fingers.</summary>
    static TornLimb MakeTornHand(string side, Transform parent)
    {
        Transform root = new GameObject($"Torn {side} Hand").transform;
        root.SetParent(parent, false);
        MakeHand(side, root, 0f);
        TornLimb limb = Finish(root, MakePoint("End", root, Vector3.zero), Vector3.back, new List<Object>());
        Measure(limb, 0.12f, 0.2f, 0.085f, true);
        return limb;
    }

    /// <summary>Lies along z from the hip to the boot.</summary>
    static TornLimb MakeTornLeg(Transform parent)
    {
        Transform root = new GameObject("Torn Leg").transform;
        root.SetParent(parent, false);
        MakeModel("PlayerThigh", root);
        MakeModel("PlayerShin", root).transform.localPosition = new Vector3(0f, 0f, 0.44f);
        Transform boot = MakeModel("PlayerBoot", root).transform;
        boot.localPosition = new Vector3(0f, 0f, 0.84f);
        boot.localRotation = Quaternion.Euler(-90f, 0f, 0f);
        TornLimb limb = Finish(root, MakePoint("End", root, Vector3.zero), Vector3.back, new List<Object>());
        Measure(limb, 0.75f, 0.94f, 0.13f, false);
        return limb;
    }

    static void Measure(TornLimb limb, float gripAt, float length, float thickness, bool isHand)
    {
        var data = new SerializedObject(limb);
        data.FindProperty("gripAt").floatValue = gripAt;
        data.FindProperty("length").floatValue = length;
        data.FindProperty("thickness").floatValue = thickness;
        data.FindProperty("isHand").boolValue = isHand;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    static TornLimb MakeTornHead(Transform parent)
    {
        Transform root = new GameObject("Torn Head").transform;
        root.SetParent(parent, false);
        MakeModel("PlayerHead", root);
        var bones = new List<Object>();
        for (int i = 0; i < 10; i++)
        {
            Transform bone = MakeModel("Vertebra", root).transform;
            bone.localScale = Vector3.one * Mathf.Lerp(1.15f, 0.8f, i / 9f);
            bones.Add(bone);
        }
        return Finish(root, MakePoint("End", root, new Vector3(0f, -0.17f, -0.075f)), Vector3.down, bones);
    }

    static TornLimb Finish(Transform root, Transform end, Vector3 away, List<Object> bones)
    {
        end.localRotation = Quaternion.FromToRotation(Vector3.forward, away);
        var limb = root.gameObject.AddComponent<TornLimb>();
        Assign(limb, ("end", end));
        AssignList(limb, "spine", bones);
        root.gameObject.SetActive(false);
        return limb;
    }

    static Transform FindPart(Transform root, string name) => root.GetComponentsInChildren<Transform>(true).First(t => t.name == name);

    static Transform MakePoint(string name, Transform parent, Vector3 localPosition)
    {
        Transform point = new GameObject(name).transform;
        point.SetParent(parent, false);
        point.localPosition = localPosition;
        return point;
    }

    static Stalker MakeSpider(Flashlight flashlight, List<Transform> spots)
    {
        Transform root = new GameObject("Spider").transform;
        root.position = spots[0].position;
        SpiderLegs legs = MakeSpiderBody(root);
        var stalker = root.gameObject.AddComponent<Stalker>();
        Assign(stalker, ("game", game), ("flashlight", flashlight), ("legs", legs));
        AssignList(stalker, "hidingSpots", spots);
        var room = new SerializedObject(stalker);
        room.FindProperty("safeRoom").boundsValue = map.SafeRoom;
        SerializedProperty more = room.FindProperty("moreSafe");
        more.arraySize = map.MoreSafe.Length;
        for (int i = 0; i < map.MoreSafe.Length; i++) more.GetArrayElementAtIndex(i).boundsValue = map.MoreSafe[i];
        room.ApplyModifiedPropertiesWithoutUndo();
        return stalker;
    }

    static SpiderLegs MakeSpiderBody(Transform root)
    {
        var body = new GameObject("Body").transform;
        body.SetParent(root, false);
        MakeModel("SpiderBody", body);

        var segments = new List<Object>();
        float[] scales = { 1f, 0.92f, 0.92f, 1.08f };
        for (int leg = 0; leg < 8; leg++)
            foreach (string part in new[] { "Femur", "Tibia", "Tarsus" })
            {
                var joint = new GameObject($"Leg {leg + 1} {part}").transform;
                joint.SetParent(root, false);
                joint.localScale = Vector3.one * scales[leg % 4];
                MakeModel($"Spider{part}", joint);
                segments.Add(joint);
            }

        var legs = root.gameObject.AddComponent<SpiderLegs>();
        Transform blob = MakeModel("Blob", root).transform; // in arachnophobia mode
        blob.gameObject.SetActive(false);
        Assign(legs, ("body", body), ("blob", blob));
        AssignList(legs, "segments", segments);
        return legs;
    }

    static PlayerMenu MakeMenu(Transform rig, Transform eyes, Flashlight flashlight, Stalker stalker, Ghost ghost)
    {
        Transform panel = new GameObject("Menu").transform;
        panel.SetParent(FindPart(rig, "Left Reach"), false);
        panel.localPosition = new Vector3(0f, 0.24f, 0.1f);

        var back = GameObject.CreatePrimitive(PrimitiveType.Quad);
        back.name = "Back";
        Object.DestroyImmediate(back.GetComponent<Collider>());
        back.transform.SetParent(panel, false);
        back.transform.localPosition = new Vector3(0f, 0f, 0.004f);
        back.transform.localScale = new Vector3(0.38f, 0.33f, 1f);
        Material dark = GetMaterial("MenuBack");
        dark.shader = Shader.Find("Universal Render Pipeline/Unlit");
        dark.SetColor("_BaseColor", new Color(0.02f, 0.02f, 0.025f));
        back.GetComponent<Renderer>().sharedMaterial = dark;

        var holder = new GameObject("Text");
        holder.transform.SetParent(panel, false);
        holder.transform.localPosition = new Vector3(-0.175f, 0f, 0f);
        holder.transform.localScale = Vector3.one * 0.0021f;
        var text = holder.AddComponent<TextMesh>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 64;
        text.anchor = TextAnchor.MiddleLeft;
        text.color = new Color(0.92f, 0.88f, 0.8f);
        holder.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;

        var places = new List<Object>();
        foreach (var (name, at) in map.Places.Prepend(("Safe room", PlayerStart)))
        {
            Transform place = new GameObject(name).transform;
            place.SetParent(game.transform);
            place.position = at;
            places.Add(place);
        }

        var menu = rig.gameObject.AddComponent<PlayerMenu>();
        AssignList(menu, "places", places);
        Assign(menu, ("panel", panel.gameObject), ("text", text), ("eyes", eyes), ("game", game), ("flashlight", flashlight), ("stalker", stalker), ("ghost", ghost), ("hammer", MakeHammer<BanHammer>(eyes, stalker, ghost, -0.1f, 35f)), ("monsterHammer", MakeMonsterHammer(eyes, stalker, ghost)));
        AssignList(menu, "body", rig.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.sharedMaterials.Any(m => m == materials["Leather"] || m == materials["Canvas"] || m == materials["Denim"] || m == materials["Sneaker"])).ToArray());
        return menu;
    }

    static T MakeHammer<T>(Transform eyes, Stalker stalker, Ghost ghost, float side, float lean) where T : OwnerHammer
    {
        GameObject hammer = MakeModel(typeof(T).Name, null);
        AddBox(hammer);
        hammer.AddComponent<Rigidbody>().collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        var grab = hammer.AddComponent<LooseThing>();
        grab.movementType = XRBaseInteractable.MovementType.VelocityTracking;
        grab.farAttachMode = InteractableFarAttachMode.Near;
        grab.throwOnDetach = true;
        // Held low on the handle, leaning forward out of the fist
        Transform grip = new GameObject("Grip").transform;
        grip.SetParent(hammer.transform, false);
        grip.localPosition = new Vector3(0f, -0.1f, 0f);
        grip.localRotation = Quaternion.Euler(-lean, 0f, 0f);
        grab.attachTransform = grip;
        Transform head = new GameObject("Head").transform;
        head.SetParent(hammer.transform, false);
        head.localPosition = new Vector3(0f, 0.31f, 0f);
        T tool = hammer.AddComponent<T>();
        Assign(tool, ("game", game), ("stalker", stalker), ("ghost", ghost), ("eyes", eyes), ("head", head));
        var data = new SerializedObject(tool);
        data.FindProperty("side").floatValue = side;
        data.ApplyModifiedPropertiesWithoutUndo();
        hammer.SetActive(false);
        return tool;
    }

    /// <summary>The same revolver as in the sandbox, for the owner's mod menu.</summary>
    static OwnerGun MakeOwnerGun(MonsterMode monster, Transform rightHand)
    {
        Transform rack = new GameObject("Owner's Revolver").transform;
        rack.SetParent(level, false);
        Transform revolver = MakeRevolver(rack, out _, out _);
        revolver.localScale = Vector3.one * 0.62f;
        Light flash = MakeLight("Flash", LightType.Point, new Color(1f, 0.75f, 0.35f), 14f, 7f, rack, Vector3.zero);
        flash.enabled = false;
        var gun = game.gameObject.AddComponent<OwnerGun>();
        Assign(gun, ("game", game), ("monster", monster), ("rightHand", rightHand), ("gun", revolver.gameObject), ("flash", flash));
        revolver.gameObject.SetActive(false);
        return gun;
    }

    static MonsterHammer MakeMonsterHammer(Transform eyes, Stalker stalker, Ghost ghost)
    {
        // Points straight ahead, the way the hand does
        var hammer = MakeHammer<MonsterHammer>(eyes, stalker, ghost, 0.25f, 90f);
        var beam = new GameObject("Beam").AddComponent<LineRenderer>();
        beam.transform.SetParent(hammer.transform, false);
        beam.positionCount = 2;
        beam.startWidth = beam.endWidth = 0.005f;
        beam.sharedMaterial = materials["Battery"];
        beam.shadowCastingMode = ShadowCastingMode.Off;
        beam.enabled = false;
        Assign(hammer, ("level", level), ("beam", beam));
        return hammer;
    }

    static TextMesh MakeText(string name, Transform parent, float scale)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        holder.transform.localScale = Vector3.one * scale;
        var text = holder.AddComponent<TextMesh>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 64;
        text.color = new Color(0.85f, 0.8f, 0.75f);
        holder.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
        return text;
    }

    static TextMesh MakeMessage(Transform head)
    {
        var holder = new GameObject("Message") { layer = 5 };
        holder.transform.SetParent(head, false);
        holder.transform.localPosition = new Vector3(0f, -0.1f, 1.6f);
        holder.transform.localScale = Vector3.one * 0.012f;
        var text = holder.AddComponent<TextMesh>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = 64;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = new Color(0.85f, 0.8f, 0.75f);
        holder.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
        return text;
    }

    static void SetMood()
    {
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = map.Ambient;
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Exponential;
        RenderSettings.fogColor = map.Fog;
        RenderSettings.fogDensity = map.FogDensity;

        string path = $"{Art}/HorrorLook.asset";
        if (map != Hospital) // all the maps share it
        {
            var shared = new GameObject("Look").AddComponent<Volume>();
            shared.isGlobal = true;
            shared.sharedProfile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
            return;
        }
        AssetDatabase.DeleteAsset(path);
        var look = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(look, path);
        AddEffect<Tonemapping>(look).mode.Override(TonemappingMode.ACES);
        // No bloom: it redraws the whole view a dozen times, which costs a headset more than most of the level.
        AddEffect<Vignette>(look).intensity.Override(0.32f);
        AddEffect<FilmGrain>(look).intensity.Override(0.3f);
        var colour = AddEffect<ColorAdjustments>(look);
        colour.postExposure.Override(0.9f);
        colour.saturation.Override(-18f);
        colour.contrast.Override(8f);
        AssetDatabase.SaveAssets();
        var volume = new GameObject("Look").AddComponent<Volume>();
        volume.isGlobal = true;
        volume.sharedProfile = look;
    }

    static T AddEffect<T>(VolumeProfile look) where T : VolumeComponent
    {
        T effect = look.Add<T>();
        effect.name = typeof(T).Name;
        AssetDatabase.AddObjectToAsset(effect, look);
        return effect;
    }

    // ---------- Art ----------

    static void PrepareArt()
    {
        foreach (string folder in new[] { "Materials", "Meshes" })
            if (!AssetDatabase.IsValidFolder($"{Art}/{folder}")) AssetDatabase.CreateFolder(Art, folder);

        foreach (string path in Directory.GetFiles($"{Art}/Textures", "*.png").Select(p => p.Replace('\\', '/')))
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            var type = path.EndsWith("_Normal.png") ? TextureImporterType.NormalMap : TextureImporterType.Default;
            bool isColour = path.EndsWith("_Color.png");
            int aniso = isColour ? 4 : 2; // sharper from the side, but every step costs time
            if (importer.textureType == type && importer.sRGBTexture == isColour && importer.anisoLevel == aniso) continue;
            importer.textureType = type;
            importer.sRGBTexture = isColour;
            importer.anisoLevel = aniso;
            importer.maxTextureSize = 1024;
            importer.alphaIsTransparency = path.Contains("Cobweb");
            importer.SaveAndReimport();
        }

        foreach (string name in HandsWithFingers) // the fingers move while the game runs
        {
            var importer = (ModelImporter)AssetImporter.GetAtPath($"{Art}/Models/{name}.fbx");
            if (importer.isReadable && importer.meshCompression == ModelImporterMeshCompression.Off) continue;
            importer.isReadable = true;
            importer.meshCompression = ModelImporterMeshCompression.Off;
            importer.SaveAndReimport();
        }

        materials = new Dictionary<string, Material>();
        foreach (string name in new[] { "Plaster", "BigTile", "CeilingTile", "Corrugated", "DiamondPlate", "Hazard", "DirtyGlass", "DeskMetal", "Fabric", "Concrete", "Wood", "Metal", "Spider", "Silk", "Canvas", "Denim", "Leather", "Wallpaper", "Carpet", "Bark", "Ground", "CarPaint", "Rust", "Asphalt", "HouseWall", "WoodFloor", "Stone", "Paving", "Grain" })
            Textured(name);
        Textured("LabWall", "BigTile");
        Textured("DungeonFloor", "Paving");
        materials["DungeonFloor"].SetColor("_BaseColor", new Color(0.62f, 0.56f, 0.5f));
        // The normal city is spotless.
        Textured("Road", "Grain");
        materials["Road"].SetColor("_BaseColor", new Color(0.15f, 0.15f, 0.16f));
        Textured("CleanWall", "Grain");
        materials["CleanWall"].SetColor("_BaseColor", new Color(0.86f, 0.80f, 0.70f));
        Textured("CleanCeiling", "Grain");
        materials["CleanCeiling"].SetColor("_BaseColor", new Color(1.1f, 1.1f, 1.08f));
        Textured("HouseCeiling", "Plaster");
        Textured("OfficeWall", "Plaster");
        Textured("OfficeCarpet", "Carpet");
        Textured("YellowCeiling", "CeilingTile");
        // The metals and wood are dark, so lift them until the lamps show their detail.
        foreach (var (name, lift) in new[] { ("Corrugated", 1.75f), ("DiamondPlate", 1.75f), ("Metal", 1.6f), ("Wood", 1.7f), ("Hazard", 1.7f), ("DeskMetal", 1.3f), ("Spider", 1.25f), ("Canvas", 1.2f), ("Denim", 1.3f), ("Leather", 1.35f), ("Concrete", 1.45f), ("Wallpaper", 1.25f) })
            materials[name].SetColor("_BaseColor", new Color(lift, lift, lift));
        materials["Carpet"].SetColor("_BaseColor", new Color(1.5f, 1.2f, 0.6f));
        materials["OfficeCarpet"].SetColor("_BaseColor", new Color(0.75f, 0.9f, 1.15f));
        // Hardly any light reaches a ceiling full of lamps, so it is a lot paler. Making it glow instead would need its own
        // set of shaders, which is 10 MB more to download.
        materials["YellowCeiling"].SetColor("_BaseColor", new Color(2.2f, 1.95f, 1.2f));
        materials["OfficeWall"].SetColor("_BaseColor", new Color(1.55f, 1.5f, 1.35f));
        materials["HouseCeiling"].SetColor("_BaseColor", new Color(2.1f, 2.05f, 1.95f));
        materials["LabWall"].SetColor("_BaseColor", new Color(1.5f, 1.65f, 1.55f));
        materials["Ground"].SetColor("_BaseColor", new Color(1.9f, 1.8f, 1.7f));
        materials["Bark"].SetColor("_BaseColor", new Color(1.6f, 1.55f, 1.5f));
        materials["Spider"].SetFloat("_Cull", (float)CullMode.Off); // the hairs are flat blades
        materials["Spider"].doubleSidedGI = true;
        Plain("SpiderPale", new Color(0.25f, 0.17f, 0.10f), 0.2f, Color.black).SetFloat("_Cull", (float)CullMode.Off);
        Plain("Blob", new Color(0.075f, 0.022f, 0.115f), 0.88f, Color.black);
        Plain("VestTan", new Color(0.155f, 0.125f, 0.075f), 0.1f, Color.black);
        Plain("VestDark", new Color(0.055f, 0.05f, 0.035f), 0.1f, Color.black);
        Plain("HelmetGreen", new Color(0.075f, 0.085f, 0.045f), 0.2f, Color.black);
        Plain("GorillaGreen", new Color(0.05f, 0.42f, 0.06f), 0.2f, Color.black);
        Plain("GorillaDark", new Color(0.018f, 0.13f, 0.025f), 0.15f, Color.black);
        Plain("GorillaFace", new Color(0.16f, 0.55f, 0.14f), 0.25f, Color.black);
        Plain("Goggle", new Color(0.75f, 0.75f, 0.74f), 0.6f, Color.black);
        Plain("GoggleLens", new Color(0.02f, 0.02f, 0.03f), 0.9f, Color.black);
        Plain("Gloss", new Color(0.012f, 0.009f, 0.008f), 0.88f, Color.black);
        Plain("Eye", new Color(0.03f, 0.004f, 0.003f), 0.96f, new Color(0.35f, 0.02f, 0.01f));
        Plain("Brick", new Color(0.27f, 0.11f, 0.075f), 0.1f, Color.black);
        Plain("Glass", new Color(1f, 0.7f, 0.4f), 0.8f, new Color(4f, 2.2f, 0.9f));
        Plain("Fuse", new Color(1f, 0.5f, 0.1f), 0.8f, new Color(2.2f, 0.9f, 0.15f));
        Plain("Battery", new Color(0.1f, 0.6f, 0.25f), 0.6f, new Color(0.1f, 0.8f, 0.3f));

        Plain("Plastic", new Color(0.05f, 0.05f, 0.052f), 0.5f, Color.black);
        Plain("Paper", new Color(0.62f, 0.60f, 0.54f), 0.1f, Color.black);
        Plain("Lamp", new Color(1f, 0.95f, 0.85f), 0.5f, new Color(5f, 4.6f, 3.9f));
        Plain("RedLamp", new Color(1f, 0.1f, 0.08f), 0.5f, new Color(9f, 0.7f, 0.5f));
        // The Stalker glows a little, so it can still be made out while the flashlight is off.
        Plain("GhostSkin", new Color(0.17f, 0.19f, 0.20f), 0.3f, new Color(0.05f, 0.062f, 0.07f));
        Plain("Hair", new Color(0.008f, 0.007f, 0.007f), 0.3f, Color.black);
        Plain("GhostDress", new Color(0.20f, 0.205f, 0.205f), 0.1f, new Color(0.035f, 0.04f, 0.045f)).SetFloat("_Cull", (float)CullMode.Off);
        Plain("Hollow", new Color(0.004f, 0.003f, 0.003f), 0.05f, Color.black).SetFloat("_Cull", (float)CullMode.Off);
        foreach (string name in new[] { "Hair", "Hollow" }) // stays black right in the flashlight
        {
            materials[name].SetFloat("_SpecularHighlights", 0f);
            materials[name].EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        }
        Plain("Blood", new Color(0.32f, 0.008f, 0.008f), 0.75f, Color.black);
        Plain("Bone", new Color(0.55f, 0.48f, 0.35f), 0.45f, Color.black);
        Plain("Muscle", new Color(0.42f, 0.045f, 0.04f), 0.7f, Color.black);
        Plain("Skin", new Color(0.55f, 0.35f, 0.25f), 0.4f, Color.black);
        Plain("Vein", new Color(0.17f, 0.03f, 0.15f), 0.7f, Color.black);
        Plain("Sneaker", new Color(0.75f, 0.75f, 0.74f), 0.4f, Color.black);
        Plain("SoleWhite", new Color(0.72f, 0.72f, 0.69f), 0.35f, Color.black);
        Plain("Cheese", new Color(1f, 0.6f, 0.06f), 0.78f, new Color(0.2f, 0.11f, 0.005f));
        Plain("CeilingLamp", new Color(1f, 0.97f, 0.82f), 0.4f, new Color(2.6f, 2.45f, 1.9f));
        Plain("DeadLamp", new Color(0.16f, 0.155f, 0.13f), 0.5f, Color.black);
        Plain("Porcelain", new Color(0.50f, 0.51f, 0.48f), 0.75f, Color.black);
        Plain("Mirror", new Color(0.16f, 0.18f, 0.19f), 0.93f, Color.black);
        Plain("Cloth", new Color(0.34f, 0.34f, 0.31f), 0.05f, Color.black);
        Plain("Pillow", new Color(0.78f, 0.78f, 0.77f), 0.12f, Color.black);
        Plain("PadRed", new Color(0.5f, 0.035f, 0.03f), 0.35f, Color.black);
        Plain("PadBlue", new Color(0.03f, 0.11f, 0.5f), 0.35f, Color.black);
        Plain("PadGreen", new Color(0.03f, 0.33f, 0.07f), 0.35f, Color.black);
        Plain("PadYellow", new Color(0.62f, 0.4f, 0.03f), 0.35f, Color.black);
        Plain("Felt", new Color(0.025f, 0.24f, 0.08f), 0.05f, Color.black);
        Plain("GunSteel", new Color(0.2f, 0.21f, 0.23f), 0.72f, Color.black).SetFloat("_Metallic", 0.45f);
        Plain("Lung", new Color(0.46f, 0.15f, 0.15f), 0.6f, Color.black);
        Plain("Gut", new Color(0.55f, 0.24f, 0.2f), 0.7f, Color.black);
        Plain("GunDark", new Color(0.035f, 0.036f, 0.04f), 0.6f, Color.black).SetFloat("_Metallic", 0.4f);
        Plain("Brass", new Color(0.62f, 0.4f, 0.13f), 0.65f, Color.black).SetFloat("_Metallic", 0.5f);
        Textured("GunWood", "Wood");
        materials["GunWood"].SetColor("_BaseColor", new Color(2.6f, 1.5f, 1.05f));
        Plain("Gunmetal", new Color(0.2f, 0.21f, 0.23f), 0.6f, Color.black);
        Plain("PlatformGray", new Color(0.36f, 0.365f, 0.375f), 0.3f, Color.black);
        Plain("Book", new Color(0.16f, 0.045f, 0.035f), 0.25f, Color.black);
        Plain("BookGreen", new Color(0.035f, 0.08f, 0.055f), 0.25f, Color.black);
        // The deer, Dr. Bob, the robot, the woods, the tubes, and what there is to wear
        Plain("Fur", new Color(0.11f, 0.066f, 0.038f), 0.15f, Color.black);
        Plain("FurPale", new Color(0.24f, 0.18f, 0.12f), 0.1f, Color.black);
        Plain("DeerEye", new Color(1f, 0.03f, 0.01f), 0.8f, new Color(7f, 0.25f, 0.08f));
        Plain("BobSkin", new Color(0.50f, 0.36f, 0.29f), 0.4f, Color.black);
        Plain("Coat", new Color(0.55f, 0.56f, 0.54f), 0.1f, Color.black);
        Plain("WhiteHair", new Color(0.58f, 0.58f, 0.56f), 0.2f, Color.black);
        Plain("Gold", new Color(0.8f, 0.5f, 0.1f), 0.8f, Color.black);
        Plain("Leaves", new Color(0.035f, 0.065f, 0.032f), 0.08f, Color.black).SetFloat("_Cull", (float)CullMode.Off);
        Plain("Rock", new Color(0.17f, 0.17f, 0.165f), 0.1f, Color.black);
        Plain("RobotPaint", new Color(0.45f, 0.28f, 0.03f), 0.55f, Color.black);
        Plain("TankLight", new Color(0.4f, 1f, 0.55f), 0.5f, new Color(1f, 3f, 1.5f));
        Plain("LiquidGreen", new Color(0.05f, 0.6f, 0.08f), 0.93f, new Color(0.05f, 0.5f, 0.06f));
        Plain("LiquidPink", new Color(0.8f, 0.1f, 0.4f), 0.9f, new Color(0.35f, 0.04f, 0.16f));
        Plain("Hat", new Color(0.03f, 0.03f, 0.035f), 0.45f, Color.black);
        Plain("HatBand", new Color(0.5f, 0.03f, 0.03f), 0.5f, Color.black);
        Plain("WatchBand", new Color(0.05f, 0.03f, 0.02f), 0.4f, Color.black);
        Plain("WatchCase", new Color(0.6f, 0.6f, 0.62f), 0.85f, Color.black);
        Plain("WatchFace", new Color(0.02f, 0.02f, 0.03f), 0.85f, Color.black);
        // The ruined city and the house, what lives there, and the monkey
        Plain("Tyre", new Color(0.022f, 0.022f, 0.022f), 0.15f, Color.black);
        Plain("ListenerSkin", new Color(0.27f, 0.22f, 0.19f), 0.3f, Color.black);
        Plain("ListenerEar", new Color(0.42f, 0.20f, 0.17f), 0.5f, Color.black).SetFloat("_Cull", (float)CullMode.Off);
        Plain("CarGlass", new Color(0.05f, 0.06f, 0.065f), 0.9f, Color.black);
        Plain("HeadLamp", new Color(0.55f, 0.56f, 0.52f), 0.85f, Color.black);
        Plain("WalkerSkin", new Color(0.62f, 0.58f, 0.53f), 0.45f, Color.black);
        Plain("SofaCloth", new Color(0.16f, 0.20f, 0.24f), 0.08f, Color.black);
        Plain("Linen", new Color(0.70f, 0.69f, 0.65f), 0.08f, Color.black);
        Plain("White", new Color(0.72f, 0.72f, 0.70f), 0.5f, Color.black);
        Plain("LampShade", new Color(0.9f, 0.8f, 0.6f), 0.1f, new Color(1.3f, 0.95f, 0.5f));
        Textured("MonkeyFur", "Pelt");
        Textured("MonkeyFace", "MonkeySkin");
        Textured("Fleece", "Pelt");
        Textured("SantaCloth", "Pelt");
        materials["MonkeyFur"].SetColor("_BaseColor", new Color(0.485f, 0.43f, 0.53f));
        materials["MonkeyFace"].SetColor("_BaseColor", new Color(0.855f, 0.84f, 0.845f));
        materials["Fleece"].SetColor("_BaseColor", new Color(0.98f, 0.955f, 0.906f));
        materials["SantaCloth"].SetColor("_BaseColor", new Color(0.81f, 0.21f, 0.23f));
        Plain("FaceDark", new Color(0.20f, 0.185f, 0.19f), 0.35f, Color.black);
        // The animatronics and the things to find
        foreach (var (name, color) in new[] { ("BadgerFur", new Color(0.44f, 0.425f, 0.45f)), ("QuillFur", new Color(0.68f, 0.485f, 0.585f)), ("OwlFur", new Color(0.665f, 0.55f, 0.38f)) })
        {
            Textured(name, "Pelt");
            materials[name].SetColor("_BaseColor", color);
        }
        Plain("Heart", new Color(0.85f, 0.03f, 0.05f), 0.75f, new Color(1.2f, 0.03f, 0.05f));
        Plain("CleanPaint", Color.white, 0.86f, Color.black);
        Plain("Mannequin", new Color(0.60f, 0.545f, 0.49f), 0.62f, Color.black);
        Plain("Tongue", new Color(0.75f, 0.25f, 0.25f), 0.5f, Color.black);
        GetMaterial("SignText").shader = Shader.Find("Horror/Sign Text");
        // A lit screen shows its own picture, whatever light falls on it.
        Material screen = GetMaterial("Screen");
        screen.shader = Shader.Find("Universal Render Pipeline/Unlit");
        screen.SetTexture("_BaseMap", Texture("Screen_Color"));
        screen.SetColor("_BaseColor", Color.white * 1.3f);

        Material web = Clear("Cobweb", Color.white, 0.1f);
        web.SetTexture("_BaseMap", Texture("Cobweb_Color"));
        Clear("ShopGlass", new Color(0.55f, 0.7f, 0.8f, 0.16f), 0.9f);
        Clear("TankGlass", new Color(0.3f, 0.9f, 0.5f, 0.13f), 0.9f);
        foreach (Material material in materials.Values) EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
    }

    /// <summary>See-through. All of these use the same shader settings, because every new set makes the game bigger.</summary>
    static Material Clear(string name, Color color, float smoothness)
    {
        Material web = Plain(name, color, smoothness, Color.black);
        web.SetFloat("_Cull", (float)CullMode.Off);
        web.SetFloat("_Surface", 1f); // transparent
        web.SetFloat("_ZWrite", 0f);
        web.SetFloat("_BlendModePreserveSpecular", 0f);
        web.SetFloat("_SpecularHighlights", 0f);
        web.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        web.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        web.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        web.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
        web.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        web.SetOverrideTag("RenderType", "Transparent");
        web.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        web.renderQueue = (int)RenderQueue.Transparent;
        return web;
    }

    static Texture2D Texture(string name) => AssetDatabase.LoadAssetAtPath<Texture2D>($"{Art}/Textures/{name}.png");

    static Material GetMaterial(string name)
    {
        string path = $"{Art}/Materials/{name}.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, path);
        }
        materials[name] = material;
        return material;
    }

    /// <summary>The picture can come from another material, to have it in a second colour.</summary>
    static void Textured(string name, string picture = null)
    {
        picture ??= name;
        Material material = GetMaterial(name);
        material.SetTexture("_BaseMap", Texture($"{picture}_Color"));
        material.SetTexture("_BumpMap", Texture($"{picture}_Normal"));
        material.SetTexture("_MetallicGlossMap", Texture($"{picture}_Mask")); // red metallic, alpha smoothness
        material.SetTexture("_OcclusionMap", Texture($"{picture}_Mask"));     // green occlusion
        material.SetFloat("_Smoothness", 1f);
        material.EnableKeyword("_NORMALMAP");
        material.EnableKeyword("_METALLICSPECGLOSSMAP");
        material.EnableKeyword("_OCCLUSIONMAP");
    }

    static Material Plain(string name, Color color, float smoothness, Color glow)
    {
        Material material = GetMaterial(name);
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        if (glow != Color.black)
        {
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            material.SetColor("_EmissionColor", glow);
        }
        return material;
    }

    static GameObject MakeModel(string name, Transform parent)
    {
        var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{Art}/Models/{name}.fbx");
        var holder = new GameObject(name);
        holder.transform.SetParent(parent, false);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(asset, holder.transform);
        foreach (Renderer renderer in model.GetComponentsInChildren<Renderer>())
            renderer.sharedMaterials = renderer.sharedMaterials.Select(m => materials[m.name]).ToArray();
        return holder;
    }

    static Mesh SaveMesh(string name, System.Func<Mesh> make)
    {
        string path = $"{Art}/Meshes/{name}.asset";
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh != null) return mesh;
        mesh = make();
        mesh.RecalculateNormals();
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static GameObject MakeSolid(string name, MeshBuilder mesh, string material, Vector3 position, bool isStatic, bool collides = true)
    {
        var solid = new GameObject(name);
        solid.transform.SetParent(level);
        solid.transform.position = position;
        solid.AddComponent<MeshFilter>().sharedMesh = mesh.ToMesh(name);
        solid.AddComponent<MeshRenderer>().sharedMaterial = materials[material];
        if (collides) solid.AddComponent<MeshCollider>();
        if (isStatic) GameObjectUtility.SetStaticEditorFlags(solid, StaticEditorFlags.BatchingStatic);
        return solid;
    }

    /// <summary>Collects flat faces, with textures laid out in metres so they line up across a room.</summary>
    class MeshBuilder
    {
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> triangles = new List<int>();

        /// <summary>Corners go clockwise as seen from the visible side.</summary>
        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector2 ua, Vector2 ub, Vector2 uc, Vector2 ud)
        {
            int start = vertices.Count;
            vertices.AddRange(new[] { a, b, c, d });
            uvs.AddRange(new[] { ua, ub, uc, ud });
            triangles.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            Vector3 normal = Vector3.Cross(b - a, c - a).normalized;
            Vector3 up = Mathf.Abs(normal.y) > 0.9f ? Vector3.forward : Vector3.up;
            Vector3 right = Vector3.Cross(normal, up).normalized;
            Vector2 Uv(Vector3 p) => new Vector2(Vector3.Dot(p, right), Vector3.Dot(p, up)) / TextureSize;
            Quad(a, b, c, d, Uv(a), Uv(b), Uv(c), Uv(d));
        }

        public void Box(Vector3 low, Vector3 high)
        {
            Vector3 centre = (low + high) / 2f, half = (high - low) / 2f;
            foreach (Vector3 normal in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right, Vector3.up, Vector3.down })
            {
                Vector3 up = normal.y == 0f ? Vector3.up : Vector3.forward;
                Vector3 right = Vector3.Cross(normal, up);
                Vector3 n = Vector3.Scale(normal, half), u = Vector3.Scale(up, half), r = Vector3.Scale(right, half);
                Quad(centre + n - u - r, centre + n + u - r, centre + n + u + r, centre + n - u + r);
            }
        }

        public Mesh ToMesh(string name)
        {
            var mesh = new Mesh { name = name, vertices = vertices.ToArray(), uv = uvs.ToArray(), triangles = triangles.ToArray() };
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    // ---------- Helpers ----------

    static GameObject FindPrefab(string name) => AssetDatabase.FindAssets($"\"{name}\" t:Prefab", new[] { "Assets" })
        .Select(AssetDatabase.GUIDToAssetPath)
        .Where(path => Path.GetFileNameWithoutExtension(path) == name)
        .Select(AssetDatabase.LoadAssetAtPath<GameObject>)
        .FirstOrDefault();

    static Light MakeLight(string name, LightType type, Color color, float intensity, float range, Transform parent, Vector3 localPosition)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.transform.SetParent(parent, false);
        light.transform.localPosition = localPosition;
        light.type = type;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        return light;
    }

    static void Assign(Object target, params (string field, Object value)[] values)
    {
        var data = new SerializedObject(target);
        foreach (var (field, value) in values) data.FindProperty(field).objectReferenceValue = value;
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    static void AssignList(Object target, string field, IReadOnlyList<Object> values)
    {
        var data = new SerializedObject(target);
        SerializedProperty list = data.FindProperty(field);
        list.arraySize = values.Count;
        for (int i = 0; i < values.Count; i++) list.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        data.ApplyModifiedPropertiesWithoutUndo();
    }
}
