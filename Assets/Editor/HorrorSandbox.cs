using System.Collections.Generic;
using UnityEngine;

/// <summary>Builds the sandbox: a bright test room of white panels, far away from every map, with the guns and the body that opens.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly Vector3 SandboxAt = new Vector3(0f, 0f, -240f);

    static Sandbox MakeSandbox(MonsterMode monster, Transform eyes, Transform leftHand, Transform rightHand)
    {
        Transform room = new GameObject("Sandbox Room").transform;
        room.SetParent(level);
        room.position = SandboxAt;
        const float w = Sandbox.HalfWidth, d = Sandbox.HalfDepth, h = 4.2f, gap = 0.015f;

        // Dark behind, with white panels on it, so that thin lines show between them
        Block("Floor", "PlatformGray", room, new Vector3(-w, -0.5f, -d), new Vector3(w, 0f, d));
        Block("Ceiling", "PlatformGray", room, new Vector3(-w, h, -d), new Vector3(w, h + 0.3f, d));
        foreach (float s in new[] { -1f, 1f })
        {
            Block("Wall", "Plastic", room, new Vector3(s > 0 ? w : -w - 0.4f, 0f, -d - 0.4f), new Vector3(s > 0 ? w + 0.4f : -w, h, d + 0.4f));
            Block("Wall", "Plastic", room, new Vector3(-w, 0f, s > 0 ? d : -d - 0.4f), new Vector3(w, h, s > 0 ? d + 0.4f : -d));
        }
        var panels = new MeshBuilder();
        for (float y = 0.12f; y < h - 0.1f; y += 1.36f)
        {
            float top = Mathf.Min(y + 1.36f, h) - gap;
            foreach (float s in new[] { -1f, 1f })
            {
                for (float z = -d; z < d - 0.1f; z += 2f) panels.Box(new Vector3(s > 0 ? w - 0.03f : -w, y + gap, z + gap), new Vector3(s > 0 ? w : -w + 0.03f, top, z + 2f - gap));
                for (float x = -w; x < w - 0.1f; x += 2f) panels.Box(new Vector3(x + gap, y + gap, s > 0 ? d - 0.03f : -d), new Vector3(x + 2f - gap, top, s > 0 ? d : -d + 0.03f));
            }
        }
        MakeSolid("Panels", panels, "Pillow", Vector3.zero, false, false).transform.SetParent(room, false);
        var lines = new MeshBuilder();
        for (float x = -w + 2f; x < w; x += 2f) lines.Box(new Vector3(x - 0.012f, 0f, -d), new Vector3(x + 0.012f, 0.004f, d));
        for (float z = -d + 2f; z < d; z += 2f) lines.Box(new Vector3(-w, 0f, z - 0.012f), new Vector3(w, 0.0035f, z + 0.012f));
        MakeSolid("Floor Lines", lines, "Plastic", Vector3.zero, false, false).transform.SetParent(room, false);
        var lamps = new MeshBuilder();
        foreach (float x in new[] { -4.4f, 0f, 4.4f })
            foreach (float z in new[] { -2.8f, 2.8f }) lamps.Box(new Vector3(x - 1f, h - 0.05f, z - 0.35f), new Vector3(x + 1f, h, z + 0.35f));
        MakeSolid("Lamps", lamps, "CeilingLamp", Vector3.zero, false, false).transform.SetParent(room, false);
        foreach (float x in new[] { -4.2f, 4.2f }) MakeLight("Lamp", LightType.Point, new Color(1f, 0.98f, 0.95f), 9f, 13f, room, new Vector3(x, 3.5f, 0f));

        var ink = new Color(0.05f, 0.05f, 0.055f);
        WallText("SANDBOX", room, new Vector3(0f, 3.15f, d - 0.04f), Vector3.forward, 0.085f, ink);
        WallText("X  opens the menu: spawn people, guns, monsters, leave\nPunch the chest or the back to open it up, and anywhere else to see the bone\nGrip the heart, an arm or the head, and pull\nGrip the body with both hands and pull apart", room, new Vector3(0f, 1.95f, d - 0.04f), Vector3.forward, 0.026f, ink);

        // The body that opens
        Transform kit = new GameObject("Sandbox Torso").transform;
        kit.SetParent(room, false);
        foreach (string part in new[] { "TorsoTop", "TorsoBottom", "ChestPatch", "BackPatch" }) MakeModel(part, kit);
        foreach (string part in new[] { "ChestInside", "BackInside", "InsidesTop", "InsidesBottom", "Heart" }) Template(part, kit);
        kit.gameObject.SetActive(false);

        Transform rack = new GameObject("Guns").transform;
        rack.SetParent(room, false);
        Transform revolver = MakeRevolver(rack, out _, out _);
        revolver.localScale = Vector3.one * 0.62f;
        var guns = new List<Object> { revolver.gameObject, MakeModel("Shotgun", rack), MakeModel("MachinePistol", rack) };
        foreach (Object gun in guns) ((GameObject)gun).SetActive(false);
        Light flash = MakeLight("Flash", LightType.Point, new Color(1f, 0.75f, 0.35f), 14f, 7f, rack, Vector3.zero);
        flash.enabled = false;

        var sandbox = game.gameObject.AddComponent<Sandbox>();
        Assign(sandbox, ("game", game), ("monster", monster), ("room", room.gameObject), ("eyes", eyes), ("leftHand", leftHand), ("rightHand", rightHand),
            ("torsoKit", kit), ("redMark", Template("RedMark", room)), ("boneWound", Template("BoneWound", room)), ("flash", flash));
        AssignList(sandbox, "guns", guns);
        var data = new UnityEditor.SerializedObject(sandbox);
        foreach (var (field, values) in new[]
        {
            ("handles", new[] { new Vector3(0f, -0.05f, -0.085f), new Vector3(0f, 0.012f, -0.045f), new Vector3(0f, -0.04f, -0.04f) }),
            ("muzzles", new[] { new Vector3(0f, 0.0385f, 0.26f), new Vector3(0f, 0.052f, 0.67f), new Vector3(0f, 0.054f, 0.365f) }),
        })
        {
            UnityEditor.SerializedProperty list = data.FindProperty(field);
            list.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) list.GetArrayElementAtIndex(i).vector3Value = values[i];
        }
        data.ApplyModifiedPropertiesWithoutUndo();
        room.gameObject.SetActive(false);
        return sandbox;
    }
}
