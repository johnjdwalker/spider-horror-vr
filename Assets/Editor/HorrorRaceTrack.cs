using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Builds the race track: a road through dark woods, far away from the hospital, with a podium for whoever finishes.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly Vector3 TrackAt = new Vector3(0f, 0f, -420f);

    static Race MakeRace(Transform eyes, Transform leftHand, Transform rightHand, Flashlight flashlight, PlayerBody body)
    {
        var race = game.gameObject.AddComponent<Race>();
        Assign(race, ("game", game), ("eyes", eyes), ("leftHand", leftHand), ("rightHand", rightHand), ("flashlight", flashlight), ("body", body));
        var prizes = game.gameObject.AddComponent<Prizes>();
        Assign(prizes, ("game", game));
        Assign(race, ("prizes", prizes));
        if (map != Hospital) return race; // it goes to the hospital first

        Transform room = new GameObject("Race Track").transform;
        room.SetParent(level);
        room.position = TrackAt;

        GameObject Part(string name, MeshBuilder mesh, string material, Transform parent, bool collides = false)
        {
            GameObject part = MakeSolid(name, mesh, material, Vector3.zero, false, collides);
            part.transform.SetParent(parent, false);
            part.transform.localPosition = Vector3.zero;
            return part;
        }

        var ground = new MeshBuilder();
        ground.Quad(new Vector3(-190f, 0f, -140f), new Vector3(-190f, 0f, 150f), new Vector3(190f, 0f, 150f), new Vector3(190f, 0f, -140f));
        Part("Ground", ground, "Ground", room, true);

        // The road and what runs along it, piece by piece
        Vector2[] points = RaceTrack.Points;
        int n = points.Length;
        var ways = new Vector2[n];
        for (int i = 0; i < n; i++) ways[i] = RaceTrack.Right((points[(i + 1) % n] - points[(i + n - 1) % n]).normalized);
        Vector3 At(int i, float aside, float y) => new Vector3(points[i % n].x + ways[i % n].x * aside, y, points[i % n].y + ways[i % n].y * aside);
        var road = new MeshBuilder();
        var dashes = new MeshBuilder();
        var white = new MeshBuilder();
        var red = new MeshBuilder();
        const float half = RaceTrack.Half;
        for (int i = 0; i < n; i++)
        {
            float from = RaceTrack.Lengths[i] / TextureSize, to = RaceTrack.Lengths[i + 1] / TextureSize, wide = half / TextureSize;
            road.Quad(At(i, -half - 0.6f, 0.02f), At(i + 1, -half - 0.6f, 0.02f), At(i + 1, half + 0.6f, 0.02f), At(i, half + 0.6f, 0.02f), new Vector2(-wide, from), new Vector2(-wide, to), new Vector2(wide, to), new Vector2(wide, from));
            if (i % 3 == 0) dashes.Quad(At(i, -0.07f, 0.03f), At(i + 1, -0.07f, 0.03f), At(i + 1, 0.07f, 0.03f), At(i, 0.07f, 0.03f));
            foreach (float s in new[] { -1f, 1f })
            {
                float near = s * (half + 0.1f), far = s * (half + 0.42f);
                const float h = 0.62f;
                MeshBuilder paint = i / 2 % 2 == 0 ? red : white;
                // The side towards the road, the top, and the back
                void Face(float a, float ya, float b, float yb)
                {
                    if (s > 0f) paint.Quad(At(i, a, ya), At(i, b, yb), At(i + 1, b, yb), At(i + 1, a, ya));
                    else paint.Quad(At(i + 1, a, ya), At(i + 1, b, yb), At(i, b, yb), At(i, a, ya));
                }
                Face(near, 0f, near + s * 0.06f, h);
                Face(near + s * 0.06f, h, far, h);
                Face(far, h, far, 0f);
            }
        }
        Part("Road", road, "Asphalt", room);
        Part("Middle Line", dashes, "White", room);
        Part("Barrier", red, "HatBand", room);
        Part("Barrier", white, "White", room);

        // Lamps along the road
        var posts = new MeshBuilder();
        var heads = new MeshBuilder();
        for (int i = 6; i < n - 5; i += 15)
        {
            float s = i / 15 % 2 == 0 ? 1f : -1f;
            Vector3 foot = At(i, s * (half + 1.1f), 0f), over = At(i, s * (half - 0.6f), 5.6f), top = foot + Vector3.up * 5.4f;
            Tube(posts, foot, top, 0.08f, 0.055f, 8);
            Tube(posts, top, over, 0.05f, 0.04f, 6);
            Tube(heads, over + Vector3.down * 0.02f, over + Vector3.down * 0.12f, 0.1f, 0.3f, 12);
        }
        Part("Lamp Posts", posts, "Gunmetal", room);
        Part("Lamps", heads, "CeilingLamp", room);

        // The line where every lap starts, with an arch over it
        var squares = new MeshBuilder();
        for (int k = 0; k < 18; k++)
            for (int row = 0; row < 2; row++)
                if ((k + row) % 2 == 0)
                {
                    Vector3 corner = At(0, -half + k * 0.5f, 0.034f), along = At(1, -half + k * 0.5f, 0.034f) - corner;
                    along = along.normalized * 0.5f;
                    Vector3 right = (At(0, -half + k * 0.5f + 0.5f, 0.034f) - corner);
                    corner += along * row;
                    squares.Quad(corner, corner + along, corner + along + right, corner + right);
                }
        Part("Start Line", squares, "White", room);
        Transform arch = new GameObject("Start").transform;
        arch.SetParent(room, false);
        Vector2 ahead = RaceTrack.Along(0f);
        arch.localPosition = At(0, 0f, 0f);
        arch.localRotation = Quaternion.LookRotation(new Vector3(ahead.x, 0f, ahead.y));
        foreach (float s in new[] { -1f, 1f }) Block("Post", "Gunmetal", arch, new Vector3(s * 5.6f - 0.18f, 0f, 0.3f), new Vector3(s * 5.6f + 0.18f, 9.4f, 0.66f), false);
        Block("Beam", "HatBand", arch, new Vector3(-5.78f, 4.1f, 0.26f), new Vector3(5.78f, 4.9f, 0.7f), false);
        Block("Board", "Plastic", arch, new Vector3(-5.4f, 4.9f, 0.4f), new Vector3(5.4f, 9.4f, 0.56f), false);
        Color pale = new Color(0.95f, 0.9f, 0.8f);
        WallText("START     5 LAPS     UNDER 10 MINUTES", arch, new Vector3(0f, 4.5f, 0.25f), Vector3.forward, 0.07f, pale);
        WallText("FUSE OUT RACING", arch, new Vector3(0f, 4.5f, 0.71f), Vector3.back, 0.085f, pale);
        TextMesh big = WallText("", arch, new Vector3(0f, 7.15f, 0.39f), Vector3.forward, 0.066f, pale);
        // Boxes painted on the grid
        var boxes = new MeshBuilder();
        for (int slot = 0; slot < Race.MostKarts; slot++)
        {
            float back = -(4f + slot / 2 * 5f + slot % 2 * 2.2f) + 1.25f, x = slot % 2 == 0 ? -1.9f : 1.9f;
            Vector2 at = RaceTrack.At(back), way = RaceTrack.Along(back), aside = RaceTrack.Right(way);
            Vector3 On(float a, float b) { Vector2 p = at + aside * (x + a) + way * b; return new Vector3(p.x, 0.032f, p.y); }
            boxes.Quad(On(-0.95f, 0f), On(-0.95f, 0.12f), On(0.95f, 0.12f), On(0.95f, 0f));
            foreach (float s in new[] { -0.95f, 0.85f }) boxes.Quad(On(s, -0.9f), On(s, 0f), On(s + 0.1f, 0f), On(s + 0.1f, -0.9f));
        }
        Part("Grid", boxes, "White", room);

        // Woods all round, and in between
        var dice = new System.Random(23);
        float Roll(float from, float to) => from + (float)dice.NextDouble() * (to - from);
        var taken = new List<Vector2> { new Vector2(-5f, -34f) };
        for (int tries = 0; tries < 900 && taken.Count < 62; tries++)
        {
            var at = new Vector2(Roll(-122f, 116f), Roll(-76f, 84f));
            if (points.Any(p => (p - at).sqrMagnitude < 72f) || taken.Any(t => (t - at).sqrMagnitude < 60f)) continue;
            taken.Add(at);
            Transform tree = MakeModel(taken.Count % 3 == 0 ? "TreeBare" : "TreePine", room).transform;
            tree.localPosition = new Vector3(at.x, 0f, at.y);
            tree.localRotation = Quaternion.Euler(0f, Roll(0f, 360f), 0f);
            tree.localScale = Vector3.one * Roll(1f, 1.7f);
        }
        Light moon = MakeLight("Moonlight", LightType.Directional, new Color(0.66f, 0.75f, 1f), 1.9f, 10f, room, Vector3.zero);
        moon.transform.localRotation = Quaternion.Euler(48f, 35f, 0f);

        // The podium
        Transform podium = new GameObject("Podium").transform;
        podium.SetParent(room, false);
        podium.localPosition = new Vector3(-5f, 0.4f, -35f);
        const float w = 4f, d = 3f;
        Block("Stage", "Wood", podium, new Vector3(-w, -0.4f, -d), new Vector3(w, 0f, d));
        Block("Edge", "Gunmetal", podium, new Vector3(-w - 0.08f, -0.4f, -d - 0.08f), new Vector3(w + 0.08f, -0.06f, d + 0.08f), false);
        void Wall(Vector3 at, Vector3 size)
        {
            var wall = new GameObject("Edge");
            wall.transform.SetParent(podium, false);
            wall.transform.localPosition = at;
            wall.AddComponent<BoxCollider>().size = size;
        }
        var rails = new MeshBuilder();
        foreach (float s in new[] { -1f, 1f })
        {
            Wall(new Vector3(s * (w + 0.1f), 1.5f, 0f), new Vector3(0.3f, 4f, d * 2f + 1f));
            Wall(new Vector3(0f, 1.5f, s * (d + 0.1f)), new Vector3(w * 2f + 1f, 4f, 0.3f));
            foreach (float y in new[] { 0.55f, 1.05f })
            {
                Tube(rails, new Vector3(s * w, y, -d), new Vector3(s * w, y, d), 0.025f, 0.025f, 8);
                Tube(rails, new Vector3(-w, y, s * d), new Vector3(w, y, s * d), 0.025f, 0.025f, 8);
            }
            for (int k = -2; k <= 2; k++) Tube(rails, new Vector3(s * w, 0f, k * d / 2f), new Vector3(s * w, 1.07f, k * d / 2f), 0.03f, 0.03f, 8);
            for (int k = -2; k <= 2; k++) Tube(rails, new Vector3(k * w / 2f, 0f, s * d), new Vector3(k * w / 2f, 1.07f, s * d), 0.03f, 0.03f, 8);
        }
        Part("Rails", rails, "Gunmetal", podium);
        foreach (float s in new[] { -1f, 1f }) Block("Post", "Gunmetal", podium, new Vector3(s * 2.3f - 0.05f, 0f, 2.7f), new Vector3(s * 2.3f + 0.05f, 4.3f, 2.8f));
        Block("Board", "Plastic", podium, new Vector3(-2.35f, 2.15f, 2.7f), new Vector3(2.35f, 4.3f, 2.78f), false);
        WallText("YOU MADE IT: PICK ONE", podium, new Vector3(0f, 1.98f, 2.69f), Vector3.forward, 0.03f, pale);
        TextMesh small = WallText("", podium, new Vector3(0f, 3.22f, 2.69f), Vector3.forward, 0.031f, pale);
        MakeLight("Podium Light", LightType.Point, new Color(1f, 0.92f, 0.78f), 9f, 9f, podium, new Vector3(0f, 3.2f, -0.6f));

        var buttons = new List<Object>();
        var signs = new List<Object>();
        var places = new List<Object>();
        var stands = new List<Object>();
        for (int i = 0; i < 3; i++)
        {
            Transform stand = new GameObject($"Prize {i + 1}").transform;
            stand.SetParent(podium, false);
            stand.localPosition = new Vector3((i - 1) * 1.35f, 0f, 1.2f);
            stand.localRotation = Quaternion.Euler(0f, 180f, 0f); // its front looks at the player
            Block("Stand", "PlatformGray", stand, new Vector3(-0.3f, 0f, -0.3f), new Vector3(0.3f, 1f, 0.3f));
            GameObject face = Block("Take", "LiquidGreen", stand, new Vector3(-0.2f, 0.74f, 0.3f), new Vector3(0.2f, 0.92f, 0.34f), false);
            face.AddComponent<BoxCollider>();
            WallText("TAKE", stand, new Vector3(0f, 0.83f, 0.344f), Vector3.back, 0.0145f, Color.white);
            signs.Add(WallText("", stand, new Vector3(0f, 1.72f, 0f), Vector3.back, 0.0125f, Color.white));
            places.Add(MakePoint("Prize", stand, new Vector3(0f, 1.26f, 0f)));
            buttons.Add(MakeButton(face, true, 2.5f));
            stands.Add(stand.gameObject);
        }
        AssignList(prizes, "buttons", buttons);
        AssignList(prizes, "signs", signs);
        AssignList(prizes, "places", places);
        AssignList(prizes, "stands", stands);

        Assign(race, ("room", room.gameObject), ("kartModel", MakeKart(room)), ("podium", podium));
        AssignList(race, "boards", new Object[] { big, small });
        room.gameObject.SetActive(false);
        return race;
    }

    /// <summary>Its middle is on the ground, and its front is along z. Switched off: the race makes one for each racer.</summary>
    static KartParts MakeKart(Transform room)
    {
        Transform kart = new GameObject("Kart").transform;
        kart.SetParent(room, false);
        GameObject body = MakeModel("Kart", kart);
        var wheels = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            wheels[i] = MakePoint(i == 0 ? "Left Wheel" : "Right Wheel", kart, new Vector3(i == 0 ? -0.58f : 0.58f, 0.14f, 0.55f));
            MakeModel("KartWheel", wheels[i]);
        }
        Transform steer = MakePoint("Steering Wheel", kart, new Vector3(0f, 0.53f, 0.30f));
        steer.localRotation = Quaternion.Euler(KartParts.WheelTilt, 0f, 0f);
        MakeModel("KartSteer", steer);
        Light lamp = MakeLight("Headlight", LightType.Spot, new Color(1f, 0.95f, 0.85f), 260f, 60f, kart, new Vector3(0f, 0.75f, 1f));
        lamp.transform.localRotation = Quaternion.Euler(3.5f, 0f, 0f);
        lamp.spotAngle = 78f;
        lamp.innerSpotAngle = 25f;
        Transform screen = MakePoint("Dash", kart, new Vector3(0f, 0.70f, 0.66f));
        screen.localRotation = Quaternion.Euler(18f, 0f, 0f);
        Block("Screen", "Plastic", screen, new Vector3(-0.2f, -0.065f, 0.002f), new Vector3(0.2f, 0.065f, 0.02f), false);
        TextMesh dash = WallText("", screen, Vector3.zero, Vector3.forward, 0.0058f, new Color(1f, 0.85f, 0.45f));
        TextMesh number = WallText("1", kart, new Vector3(0f, 0.62f, -0.62f), Vector3.forward, 0.022f, Color.white);

        var parts = kart.gameObject.AddComponent<KartParts>();
        Assign(parts, ("leftWheel", wheels[0]), ("rightWheel", wheels[1]), ("steeringWheel", steer), ("lamp", lamp), ("dash", dash), ("number", number));
        AssignList(parts, "paint", body.GetComponentsInChildren<Renderer>());
        kart.gameObject.SetActive(false);
        return parts;
    }
}
