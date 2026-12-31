using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Android;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Rendering;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Builds the game as an APK that installs on a Meta Quest. The first build takes a long time.</summary>
public static class QuestBuild
{
    const string Output = "Builds/FuseOut.apk";

    [MenuItem("Horror Game/4 Build Quest APK")]
    public static void Build()
    {
        HorrorLevelBuilder.PrepareForQuest();
        PlayerSettings.runInBackground = true; // OpenXR asks for this
        PlayerSettings.productName = "Fuse Out";
        PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.horrorgame.spider");
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        // Without this the build writes three copies of a 1.2 GB debugging file, which the PC's disk has no room for.
        PlayerSettings.SetAdditionalIl2CppArgs("--linker-flags=-Wl,--strip-debug");
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        PlayerSettings.Android.minSdkVersion = (AndroidSdkVersions)32; // Quest 2 and newer
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
        PlayerSettings.Android.forceInternetPermission = true; // for playing with friends
        PlayerSettings.Android.bundleVersionCode++;
        AssetDatabase.SaveAssets();
        ShrinkTextures();
        ShrinkModels();

        Directory.CreateDirectory(Path.GetDirectoryName(Output));
        BuildReport report = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = new[] { "HorrorLevel1", "Backrooms", "Office", "Forest", "Laboratory", "City", "House", "NormalCity", "Dungeon" }.Select(s => $"Assets/Scenes/{s}.unity").ToArray() /* the order of GameMap.Names */,
            locationPathName = Output,
            target = BuildTarget.Android,
            targetGroup = BuildTargetGroup.Android,
        });
        Debug.Log($"[Horror] Quest build {report.summary.result}: {report.summary.totalErrors} errors, "
            + $"{report.summary.totalSize / 1048576} MB, {report.summary.totalTime.TotalMinutes:F0} minutes. {Output}");
    }

    // GitHub takes files up to 100 MB, and pictures are most of the game's size.
    static readonly string[] Clothes = { "Denim_Normal.png", "Silk_Normal.png", "Canvas_Normal.png", "Leather_Normal.png", "Fabric_Normal.png" };
    // Bumps on surfaces that are far away, mostly smooth or seen in the dark.
    static readonly string[] Plain = { "DirtyGlass_Normal.png", "CeilingTile_Normal.png", "Corrugated_Normal.png", "Hazard_Normal.png", "DeskMetal_Normal.png", "Carpet_Normal.png",
        "Ground_Normal.png", "DiamondPlate_Normal.png", "/Metal_Normal.png", "Wallpaper_Normal.png", "BigTile_Normal.png", "Plaster_Normal.png",
        "Asphalt_Normal.png", "Bark_Normal.png", "CarPaint_Normal.png", "Concrete_Normal.png", "HouseWall_Normal.png", "Rust_Normal.png", "WoodFloor_Normal.png", "/Wood_Normal.png", "DirtyGlass_Color.png", "Hazard_Color.png", "CeilingTile_Color.png",
        // Repeated many times over, on cloth, or on something small
        "Paving_Normal.png", "Grain_Normal.png", "Canvas_Color.png", "DiamondPlate_Color.png", "Silk_Color.png", "Rust_Color.png", "Denim_Color.png", "CarPaint_Color.png", "Corrugated_Color.png",
        "Pelt_Color.png", "Pelt_Normal.png", "MonkeySkin_Color.png", "MonkeySkin_Normal.png" };
    // "-sharp" on the command line builds the version that is too big for GitHub, with full size bumps and models.
    static bool Sharp => System.Environment.GetCommandLineArgs().Contains("-sharp");
    static void ShrinkTextures()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/HorrorArt/Textures", "Assets/Samples/XR Interaction Toolkit" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
            TextureImporterPlatformSettings android = importer.GetPlatformTextureSettings("Android");
            // The masks only say how shiny things are, and the toolkit's own pictures are hardly seen.
            int size = path.StartsWith("Assets/Samples") ? 256 : path.EndsWith("_Mask.png") ? 256 : Clothes.Any(path.EndsWith) || !Sharp && Plain.Any(path.EndsWith) ? 512 : 1024;
            if (android.overridden && android.format == TextureImporterFormat.ASTC_8x8 && android.maxTextureSize == size) continue;
            android.overridden = true;
            android.format = TextureImporterFormat.ASTC_8x8;
            android.maxTextureSize = size;
            importer.SetPlatformTextureSettings(android);
            importer.SaveAndReimport();
        }
    }

    // The gentlest of Unity's three settings: corners move by less than the eye can see.
    static readonly string[] Hands = { "PlayerHandOpen", "PlayerHandFist", "BoneHand", "FleshHand", "SkinHand" };
    static void ShrinkModels()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { "Assets/HorrorArt/Models" }))
        {
            if (!(AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) is ModelImporter importer)) continue;
            bool hand = Hands.Any(h => importer.assetPath.EndsWith($"/{h}.fbx")); // the level knows which corner belongs to which finger
            ModelImporterMeshCompression wanted = Sharp || hand ? ModelImporterMeshCompression.Off : ModelImporterMeshCompression.Low;
            if (importer.meshCompression == wanted) continue;
            importer.meshCompression = wanted;
            importer.SaveAndReimport();
        }
    }
}

/// <summary>
/// Unity leaves the app's Java code unsqueezed, which puts the game over GitHub's 100 MB. The check for mistakes in the
/// Java code is left out, because it needs more room than the PC's disk has.
/// </summary>
class SqueezeApk : IPostGenerateGradleAndroidProject
{
    public int callbackOrder => 100;

    public void OnPostGenerateGradleAndroidProject(string library)
    {
        string file = Path.Combine(library, "..", "launcher", "build.gradle");
        const string more = "\nandroid { packaging { dex { useLegacyPackaging = true } }\n lint { checkReleaseBuilds = false } }\n";
        string now = File.ReadAllText(file);
        if (!now.Contains(more)) File.WriteAllText(file, now + more);
    }
}

/// <summary>
/// Leaves the AI package's shaders out of the game. The Unity AI Assistant installs them in the project,
/// the game never uses them, and they are most of the build time.
/// </summary>
class SkipAiShaders : IPreprocessComputeShaders, IPreprocessShaders
{
    public int callbackOrder => 0;

    public void OnProcessComputeShader(ComputeShader shader, string kernelName, IList<ShaderCompilerData> data)
    {
        if (IsAi(shader)) data.Clear();
    }

    public void OnProcessShader(Shader shader, ShaderSnippetData snippet, IList<ShaderCompilerData> data)
    {
        if (IsAi(shader)) data.Clear();
    }

    static bool IsAi(Object shader) => AssetDatabase.GetAssetPath(shader).StartsWith("Packages/com.unity.ai.");
}
