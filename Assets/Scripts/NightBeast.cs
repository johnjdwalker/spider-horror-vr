using UnityEngine;

/// <summary>
/// What comes out at night in survival. The Hollow is tall and thin, with a skull and long arms, and digs through walls.
/// The Hound runs on all fours and climbs them. Both sink back into the ground when the sun comes up.
/// This is only how it looks: Survival decides where it goes.
/// </summary>
public class NightBeast : MonoBehaviour
{
    public const byte Hollow = 0, Hound = 1;
    static Mesh[] meshes;

    Transform body, head, jaw;
    readonly Transform[] limbs = new Transform[4]; // the arms and legs, or four legs
    byte kind;
    float stride, hurtUntil, hitSince = -9f, rise;
    Vector3 before;
    public bool Sinks { get; set; }
    public bool Digs { get; set; }
    /// <summary>All the way in the ground again.</summary>
    public bool IsGone => Sinks && rise <= 0f;

    static (Vector3, Vector3, BlockWorld.Tile) Box(float x0, float y0, float z0, float x1, float y1, float z1, BlockWorld.Tile tile) => (new Vector3(x0, y0, z0), new Vector3(x1, y1, z1), tile);

    static void MakeMeshes()
    {
        if (meshes != null && meshes[0] != null) return;
        const BlockWorld.Tile hide = BlockWorld.Tile.Hide, bone = BlockWorld.Tile.Bone, ember = BlockWorld.Tile.Ember;
        meshes = new[]
        {
            // The Hollow: ribs, skull, eyes, jaw, arm, leg
            BlockWorld.BoxMesh(new[] { Box(-0.17f, 0f, -0.09f, 0.17f, 0.14f, 0.09f, hide), Box(-0.06f, 0.14f, -0.06f, 0.06f, 0.75f, 0.05f, hide), Box(-0.2f, 0.26f, -0.1f, 0.2f, 0.31f, 0.13f, bone), Box(-0.23f, 0.38f, -0.11f, 0.23f, 0.43f, 0.15f, bone),
                Box(-0.25f, 0.5f, -0.12f, 0.25f, 0.55f, 0.15f, bone), Box(-0.31f, 0.62f, -0.1f, 0.31f, 0.75f, 0.1f, hide) }),
            BlockWorld.BoxMesh(new[] { Box(-0.14f, 0.05f, -0.14f, 0.14f, 0.34f, 0.15f, bone), Box(-0.11f, 0.14f, 0.151f, -0.03f, 0.22f, 0.156f, hide), Box(0.03f, 0.14f, 0.151f, 0.11f, 0.22f, 0.156f, hide), Box(-0.15f, 0.31f, -0.16f, 0.15f, 0.37f, 0.02f, hide) }),
            BlockWorld.BoxMesh(new[] { Box(-0.085f, 0.165f, 0.152f, -0.055f, 0.195f, 0.162f, ember), Box(0.055f, 0.165f, 0.152f, 0.085f, 0.195f, 0.162f, ember) }),
            BlockWorld.BoxMesh(new[] { Box(-0.1f, -0.09f, 0f, 0.1f, 0f, 0.13f, bone) }),
            BlockWorld.BoxMesh(new[] { Box(-0.05f, -0.52f, -0.05f, 0.05f, 0.03f, 0.05f, hide), Box(-0.04f, -1.0f, -0.04f, 0.04f, -0.5f, 0.04f, hide), Box(-0.05f, -1.22f, -0.02f, -0.02f, -0.98f, 0.01f, bone), Box(-0.012f, -1.26f, 0f, 0.018f, -0.98f, 0.03f, bone), Box(0.03f, -1.2f, -0.02f, 0.06f, -0.98f, 0.01f, bone) }),
            BlockWorld.BoxMesh(new[] { Box(-0.065f, -0.88f, -0.065f, 0.065f, 0.02f, 0.065f, hide), Box(-0.07f, -0.92f, -0.08f, 0.07f, -0.86f, 0.16f, hide) }),
            // The Hound: body, skull, eyes, jaw, leg
            BlockWorld.BoxMesh(new[] { Box(-0.17f, -0.14f, -0.5f, 0.17f, 0.15f, 0.1f, hide), Box(-0.22f, -0.2f, 0.05f, 0.22f, 0.2f, 0.45f, hide), Box(-0.035f, 0.15f, -0.45f, 0.035f, 0.24f, -0.36f, bone), Box(-0.035f, 0.15f, -0.24f, 0.035f, 0.26f, -0.15f, bone), Box(-0.035f, 0.18f, -0.02f, 0.035f, 0.3f, 0.08f, bone),
                Box(-0.035f, 0.2f, 0.2f, 0.035f, 0.33f, 0.31f, bone), Box(-0.03f, 0.02f, -0.92f, 0.03f, 0.08f, -0.48f, hide) }),
            BlockWorld.BoxMesh(new[] { Box(-0.14f, -0.1f, 0f, 0.14f, 0.14f, 0.22f, bone), Box(-0.09f, -0.09f, 0.2f, 0.09f, 0.05f, 0.5f, bone), Box(-0.14f, 0.13f, 0.02f, -0.08f, 0.3f, 0.07f, hide), Box(0.08f, 0.13f, 0.02f, 0.14f, 0.3f, 0.07f, hide),
                Box(-0.08f, -0.15f, 0.42f, -0.05f, -0.08f, 0.46f, bone), Box(0.05f, -0.15f, 0.42f, 0.08f, -0.08f, 0.46f, bone) }),
            BlockWorld.BoxMesh(new[] { Box(-0.125f, 0.03f, 0.215f, -0.075f, 0.08f, 0.226f, ember), Box(0.075f, 0.03f, 0.215f, 0.125f, 0.08f, 0.226f, ember) }),
            BlockWorld.BoxMesh(new[] { Box(-0.08f, -0.055f, 0f, 0.08f, 0f, 0.36f, bone) }),
            BlockWorld.BoxMesh(new[] { Box(-0.055f, -0.34f, -0.055f, 0.055f, 0.06f, 0.055f, hide), Box(-0.04f, -0.66f, -0.04f, 0.04f, -0.33f, 0.04f, hide), Box(-0.06f, -0.7f, -0.05f, 0.06f, -0.64f, 0.12f, bone) }),
        };
    }

    public static NightBeast Make(byte kind, BlockWorld world)
    {
        MakeMeshes();
        var beast = new GameObject(kind == Hound ? "Hound" : "Hollow").AddComponent<NightBeast>();
        beast.transform.SetParent(world.transform, false);
        beast.kind = kind;
        int first = kind == Hound ? 6 : 0;
        Transform Part(string name, Transform on, Vector3 at, int mesh, bool glows = false)
        {
            var part = new GameObject(name);
            part.transform.SetParent(on, false);
            part.transform.localPosition = at;
            part.AddComponent<MeshFilter>().sharedMesh = meshes[mesh];
            var skin = part.AddComponent<MeshRenderer>();
            skin.sharedMaterial = glows ? world.Glow : world.Blocks;
            skin.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            skin.allowOcclusionWhenDynamic = false;
            return part.transform;
        }
        beast.body = Part("Body", beast.transform, new Vector3(0f, kind == Hound ? 0.7f : 0.9f, 0f), first);
        beast.head = Part("Head", beast.body, kind == Hound ? new Vector3(0f, 0.12f, 0.45f) : new Vector3(0f, 0.75f, 0.03f), first + 1);
        Part("Eyes", beast.head, Vector3.zero, first + 2, true);
        beast.jaw = Part("Jaw", beast.head, kind == Hound ? new Vector3(0f, -0.1f, 0.12f) : new Vector3(0f, 0.05f, 0.02f), first + 3);
        for (int i = 0; i < 4; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f;
            beast.limbs[i] = kind == Hound ? Part("Leg", beast.transform, new Vector3(0.17f * side, 0.7f, i < 2 ? 0.28f : -0.38f), 10)
                : i < 2 ? Part("Arm", beast.body, new Vector3(0.34f * side, 0.7f, 0f), 4) : Part("Leg", beast.transform, new Vector3(0.1f * side, 0.92f, 0f), 5);
        }
        return beast;
    }

    /// <summary>It was hit, and shakes for a moment.</summary>
    public void Hurt() => hurtUntil = Time.time + 0.25f;
    public void Strike() => hitSince = Time.time;

    /// <summary>Every frame: where its feet are, in the island's metres, which way it faces and whom it looks at.</summary>
    public void Show(Vector3 feet, float yaw, Vector3 lookAt, bool climbs)
    {
        rise = Mathf.MoveTowards(rise, Sinks ? 0f : 1f, Time.deltaTime / 1.4f);
        float speed = (feet - before).magnitude / Mathf.Max(Time.deltaTime, 0.001f);
        before = feet;
        stride += Mathf.Min(speed, 6f) * Time.deltaTime * (kind == Hound ? 4.2f : 3.4f);
        float swing = Mathf.Sin(stride) * Mathf.Clamp01(speed / 1.2f), shake = Time.time < hurtUntil ? 0.05f * Mathf.Sin(Time.time * 90f) : 0f;
        transform.localPosition = feet + new Vector3(shake, (rise - 1f) * 2f, 0f);
        transform.localRotation = Quaternion.Slerp(transform.localRotation, Quaternion.Euler(climbs ? -75f : 0f, yaw, 0f), 10f * Time.deltaTime);
        float hit = Mathf.Clamp01(1f - (Time.time - hitSince) / 0.45f), reach = Mathf.Sin(hit * Mathf.PI);
        Vector3 to = lookAt - head.position;
        if (to.sqrMagnitude > 0.01f)
        {
            Quaternion look = Quaternion.LookRotation(to);
            if (Quaternion.Angle(transform.rotation, look) > 75f) look = transform.rotation;
            head.rotation = Quaternion.Slerp(head.rotation, look * Quaternion.Euler(0f, 0f, 6f * Mathf.Sin(Time.time * 1.7f + stride)), 6f * Time.deltaTime);
        }
        jaw.localRotation = Quaternion.Euler(8f + 26f * reach + 5f * Mathf.Sin(Time.time * 3f), 0f, 0f);
        if (kind == Hound)
        {
            for (int i = 0; i < 4; i++) limbs[i].localRotation = Quaternion.Euler(38f * swing * (i == 0 || i == 3 ? 1f : -1f) - (i < 2 ? 50f * reach : 0f), 0f, 0f);
            body.localRotation = Quaternion.Euler(4f * Mathf.Abs(swing) - 14f * reach, 0f, 0f);
            return;
        }
        float dig = Digs ? Mathf.Abs(Mathf.Sin(Time.time * 5f)) : 0f;
        body.localRotation = Quaternion.Euler(10f + 5f * Mathf.Abs(swing) + 16f * reach, 0f, 0f);
        limbs[0].localRotation = Quaternion.Euler(-18f - 22f * swing - 80f * reach - 70f * dig, 0f, -5f);
        limbs[1].localRotation = Quaternion.Euler(-18f + 22f * swing - 80f * reach - 70f * (Digs ? 1f - dig : 0f), 0f, 5f);
        limbs[2].localRotation = Quaternion.Euler(30f * swing, 0f, 0f);
        limbs[3].localRotation = Quaternion.Euler(-30f * swing, 0f, 0f);
    }
}
