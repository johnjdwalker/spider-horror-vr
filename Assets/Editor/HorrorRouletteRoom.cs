using System.Linq;
using UnityEngine;

/// <summary>Builds the room for Russian roulette: a round green table, ten chairs and a revolver.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly Vector3 RouletteAt = new Vector3(40f, 0f, -160f);

    static Roulette MakeRouletteRoom(Transform eyes)
    {
        Transform room = new GameObject("Roulette Room").transform;
        room.SetParent(level);
        room.position = RouletteAt;

        GameObject Part(string name, MeshBuilder mesh, string material, Transform parent, Vector3 at, bool collides = false)
        {
            GameObject part = MakeSolid(name, mesh, material, Vector3.zero, false, collides);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = at;
            return part;
        }
        GameObject Box(string name, string material, Vector3 low, Vector3 high, bool collides = true)
        {
            var mesh = new MeshBuilder();
            mesh.Box(low, high);
            return Part(name, mesh, material, room, Vector3.zero, collides);
        }

        const float w = 4.6f, h = 3.2f;
        Box("Floor", "Wood", new Vector3(-w, -0.2f, -w), new Vector3(w, 0f, w));
        Box("Ceiling", "Concrete", new Vector3(-w, h, -w), new Vector3(w, h + 0.2f, w));
        foreach (float s in new[] { -1f, 1f })
        {
            Box("Wall", "Plaster", new Vector3(s > 0 ? w : -w - 0.3f, 0f, -w), new Vector3(s > 0 ? w + 0.3f : -w, h, w));
            Box("Wall", "Plaster", new Vector3(-w - 0.3f, 0f, s > 0 ? w : -w - 0.3f), new Vector3(w + 0.3f, h, s > 0 ? w + 0.3f : -w));
            Box("Panelling", "Wood", new Vector3(s > 0 ? w - 0.05f : -w, 0f, -w), new Vector3(s > 0 ? w : -w + 0.05f, 1.05f, w), false);
            Box("Panelling", "Wood", new Vector3(-w, 0f, s > 0 ? w - 0.05f : -w), new Vector3(w, 1.05f, s > 0 ? w : -w + 0.05f), false);
        }
        var top = new MeshBuilder();
        Tube(top, new Vector3(0f, 0.76f, 0f), new Vector3(0f, 0.8f, 0f), 0.98f, 0.98f, 32);
        Part("Green Table", top, "Felt", room, Vector3.zero, true);
        var rim = new MeshBuilder();
        Tube(rim, new Vector3(0f, 0.7f, 0f), new Vector3(0f, 0.785f, 0f), 1.07f, 1.07f, 32);
        Tube(rim, new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0.7f, 0f), 0.2f, 0.13f, 12);
        Tube(rim, Vector3.zero, new Vector3(0f, 0.05f, 0f), 0.5f, 0.46f, 20);
        Part("Table", rim, "Wood", room, Vector3.zero, true);

        var chair = new MeshBuilder();
        chair.Box(new Vector3(-0.21f, 0.42f, -0.21f), new Vector3(0.21f, 0.47f, 0.21f));
        foreach (float x in new[] { -0.185f, 0.185f })
        {
            chair.Box(new Vector3(x - 0.022f, 0f, 0.15f), new Vector3(x + 0.022f, 0.42f, 0.195f));
            chair.Box(new Vector3(x - 0.022f, 0f, -0.21f), new Vector3(x + 0.022f, 1f, -0.165f));
        }
        chair.Box(new Vector3(-0.185f, 0.82f, -0.2f), new Vector3(0.185f, 0.98f, -0.175f));
        chair.Box(new Vector3(-0.185f, 0.62f, -0.2f), new Vector3(0.185f, 0.7f, -0.175f));
        for (int i = 0; i < Roulette.Chairs; i++)
        {
            Quaternion way = Quaternion.Euler(0f, i * 360f / Roulette.Chairs + 180f, 0f);
            GameObject seat = Part("Chair", chair, "Wood", room, way * Vector3.forward * (Roulette.SeatRadius + 0.16f));
            seat.transform.localRotation = way * Quaternion.Euler(0f, 180f, 0f);
        }

        // As big as a real one, about as long as a hand.
        Transform revolver = MakeRevolver(room, out Transform drum, out Renderer[] metal);
        revolver.localPosition = new Vector3(0f, 0.818f, 0f);
        revolver.localScale = Vector3.one * 0.62f;
        Transform muzzle = MakePoint("Muzzle", revolver, new Vector3(0f, 0.0385f, 0.26f));
        Light flash = MakeLight("Flash", LightType.Point, new Color(1f, 0.75f, 0.35f), 14f, 6f, muzzle, Vector3.zero);
        flash.enabled = false;

        var diamond = new MeshBuilder();
        Tube(diamond, Vector3.zero, new Vector3(0f, 0.1f, 0f), 0f, 0.055f, 4);
        Tube(diamond, new Vector3(0f, 0.1f, 0f), new Vector3(0f, 0.15f, 0f), 0.055f, 0f, 4);
        GameObject marker = Part("Marker", diamond, "Fuse", room, Vector3.zero);

        var shade = new MeshBuilder();
        Tube(shade, new Vector3(0f, 2.52f, 0f), new Vector3(0f, 2.74f, 0f), 0.42f, 0.1f, 20);
        Tube(shade, new Vector3(0f, 2.74f, 0f), new Vector3(0f, h, 0f), 0.012f, 0.012f, 6);
        Part("Lamp Shade", shade, "PlatformGray", room, Vector3.zero);
        var bulb = new MeshBuilder();
        Tube(bulb, new Vector3(0f, 2.49f, 0f), new Vector3(0f, 2.519f, 0f), 0.3f, 0.36f, 20);
        Part("Bulb", bulb, "CeilingLamp", room, Vector3.zero);
        MakeLight("Table Lamp", LightType.Point, new Color(1f, 0.86f, 0.62f), 8f, 9f, room, new Vector3(0f, 2.15f, 0f));

        TextMesh board = MakeSign("Board", room, new Vector3(0f, 1.98f, 0f), 0.017f);
        board.color = new Color(1f, 0.93f, 0.8f);

        GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        Mesh sphere = ball.GetComponent<MeshFilter>().sharedMesh;
        Object.DestroyImmediate(ball);
        var roulette = game.gameObject.AddComponent<Roulette>();
        Assign(roulette, ("game", game), ("room", room.gameObject), ("eyes", eyes), ("revolver", revolver), ("muzzle", muzzle), ("drum", drum),
            ("marker", marker.transform), ("flash", flash), ("board", board), ("puff", sphere), ("smoke", materials["Cloth"]));
        AssignList(roulette, "steel", metal);
        room.gameObject.SetActive(false);
        return roulette;
    }

    static Transform MakeRevolver(Transform parent, out Transform drum, out Renderer[] metal)
    {
        Transform revolver = new GameObject("Revolver").transform;
        revolver.SetParent(parent, false);
        GameObject frame = MakeModel("Revolver", revolver);
        drum = new GameObject("Drum").transform;
        drum.SetParent(revolver, false);
        drum.localPosition = new Vector3(0f, 0.02f, 0.002f);
        GameObject cylinder = MakeModel("RevolverDrum", drum);
        metal = frame.GetComponentsInChildren<Renderer>().Concat(cylinder.GetComponentsInChildren<Renderer>()).ToArray();
        return revolver;
    }

    /// <summary>A closed tube or cone between two points.</summary>
    static void Tube(MeshBuilder mesh, Vector3 from, Vector3 to, float fromRadius, float toRadius, int sides)
    {
        Vector3 way = (to - from).normalized;
        Vector3 across = Vector3.Cross(way, Mathf.Abs(way.y) > 0.9f ? Vector3.right : Vector3.up).normalized;
        Vector3 Around(int i, float radius) => Quaternion.AngleAxis(i * 360f / sides, way) * across * radius;
        for (int i = 0; i < sides; i++)
        {
            Vector3 a = from + Around(i, fromRadius), b = to + Around(i, toRadius), c = to + Around(i + 1, toRadius), d = from + Around(i + 1, fromRadius);
            mesh.Quad(d, c, b, a);
            if (toRadius > 0f) mesh.Quad(to, b, c, to);
            if (fromRadius > 0f) mesh.Quad(from, d, a, from);
        }
    }
}
