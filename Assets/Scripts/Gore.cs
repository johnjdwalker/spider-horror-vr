using UnityEngine;
using UnityEngine.Rendering;

/// <summary>What comes out when a limb comes off: blood, or melted cheese in cheese mode.</summary>
public class Gore : MonoBehaviour
{
    const string CheeseSaved = "cheese";

    [Tooltip("Covers the end of a torn limb and the place it came from.")]
    [SerializeField] GameObject bloodCap, cheeseCap, wristStump;
    [SerializeField] Material blood, cheese, vein, skin, flesh, bone;
    [SerializeField] Mesh drop;

    static Gore instance;

    public static bool Cheese
    {
        get => PlayerPrefs.GetInt(CheeseSaved, 0) == 1;
        set { PlayerPrefs.SetInt(CheeseSaved, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    static Material Stuff => Cheese ? instance.cheese : instance.blood;

    void Awake() => instance = this;

    /// <summary>A dripping end. The cap points along the parent's given direction.</summary>
    public static GameObject Cap(Transform parent, Vector3 localPosition, Vector3 localDirection, float size)
    {
        GameObject cap = Instantiate(Cheese ? instance.cheeseCap : instance.bloodCap, parent);
        if (!Cheese)
        {
            size *= 1.35f;
            localPosition += localDirection.normalized * 0.022f;
        }
        cap.transform.localPosition = localPosition;
        cap.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, localDirection);
        cap.transform.localScale = Vector3.one * size;
        if (Cheese) cap.AddComponent<HangDown>();
        cap.SetActive(true);
        if (!Cheese) Dangle.Hang(cap.transform, 0.045f, 1f, 5, 5, instance.vein, instance.skin, instance.flesh);
        Drip(cap.transform);
        return cap;
    }

    /// <summary>The end of a wrist: two bones that stick out a little, with flaps of skin and veins hanging round them.</summary>
    public static GameObject Wrist(Transform parent, Vector3 localPosition, Vector3 localDirection)
    {
        if (Cheese) return Cap(parent, localPosition, localDirection, 0.6f);
        GameObject end = Instantiate(instance.wristStump, parent);
        end.transform.localPosition = localPosition;
        end.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, localDirection);
        end.SetActive(true);
        Dangle.Hang(end.transform, 0.037f, 1.25f, 5, 6, instance.vein, instance.skin, instance.flesh);
        Drip(end.transform);
        return end;
    }

    /// <summary>Where a finger was, or the end of the finger: small, raw, with a bit of bone.</summary>
    public static GameObject Finger(Transform parent, Vector3 localPosition, Vector3 localDirection)
    {
        const float size = 0.2f;
        localDirection = localDirection.normalized;
        GameObject cap = Instantiate(Cheese ? instance.cheeseCap : instance.bloodCap, parent);
        cap.transform.localPosition = localPosition + localDirection * (Cheese ? 0f : 0.004f);
        cap.transform.localRotation = Quaternion.FromToRotation(Vector3.forward, localDirection);
        cap.transform.localScale = Vector3.one * size;
        if (Cheese) cap.AddComponent<HangDown>();
        cap.SetActive(true);
        Drip(cap.transform, 0.3f);
        return cap;
    }

    /// <summary>A head that is shot off: a spray of drops, with bits of flesh, skin and bone in it.</summary>
    public static void Burst(Vector3 at, Vector3 way)
    {
        Spray(at, way, Stuff, 150, new Vector2(0.014f, 0.05f), new Vector2(0.6f, 4.2f), 70f);
        Spray(at, way, Stuff, 26, new Vector2(0.05f, 0.1f), new Vector2(0.4f, 2.4f), 60f);
        Spray(at, way, Cheese ? instance.cheese : instance.flesh, 34, new Vector2(0.025f, 0.065f), new Vector2(0.8f, 3.4f), 65f);
        if (Cheese) return;
        Spray(at, way, instance.skin, 22, new Vector2(0.02f, 0.05f), new Vector2(0.8f, 3.6f), 65f);
        Spray(at, way, instance.bone, 20, new Vector2(0.014f, 0.036f), new Vector2(1f, 4.5f), 65f);
    }

    /// <summary>A few drops, for something that was hit.</summary>
    public static void Splash(Vector3 at, Vector3 way, int drops = 45) => Spray(at, way, Stuff, drops, new Vector2(0.008f, 0.03f), new Vector2(0.4f, 2.2f), 45f);

    static void Spray(Vector3 at, Vector3 way, Material stuff, int amount, Vector2 size, Vector2 speed, float angle)
    {
        var holder = new GameObject("Spray");
        holder.transform.SetPositionAndRotation(at, Quaternion.LookRotation(way));
        var spray = holder.AddComponent<ParticleSystem>();
        spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = spray.main;
        main.duration = 0.2f;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.7f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize3D = true; // lumps, not balls
        main.startSizeX = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startSizeY = new ParticleSystem.MinMaxCurve(size.x * 0.6f, size.y * 0.8f);
        main.startSizeZ = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startRotation3D = true;
        main.startRotationX = main.startRotationY = main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, 6.28f);
        main.gravityModifier = 0.9f;
        main.maxParticles = amount;
        main.stopAction = ParticleSystemStopAction.Destroy;
        ParticleSystem.EmissionModule emission = spray.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)amount) });
        ParticleSystem.ShapeModule shape = spray.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = angle;
        shape.radius = 0.09f;
        ParticleSystem.SizeOverLifetimeModule shrink = spray.sizeOverLifetime;
        shrink.enabled = true;
        shrink.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.7f, 1f), new Keyframe(1f, 0f)));
        var look = holder.GetComponent<ParticleSystemRenderer>();
        look.renderMode = ParticleSystemRenderMode.Mesh;
        look.mesh = instance.drop;
        look.sharedMaterial = stuff;
        look.shadowCastingMode = ShadowCastingMode.Off;
        spray.Play();
    }

    static void Drip(Transform from, float share = 1f)
    {
        bool isCheese = Cheese;
        var holder = new GameObject("Drips");
        holder.transform.SetParent(from, false);
        var drips = holder.AddComponent<ParticleSystem>();
        drips.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = drips.main;
        main.duration = 6f;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.startLifetime = 1.2f;
        main.startSpeed = isCheese ? new ParticleSystem.MinMaxCurve(0f, 0.3f) : new ParticleSystem.MinMaxCurve(0.4f, 2f);
        main.startSize = isCheese ? new ParticleSystem.MinMaxCurve(0.025f, 0.055f) : new ParticleSystem.MinMaxCurve(share < 1f ? 0.007f : 0.014f, share < 1f ? 0.018f : 0.038f);
        main.gravityModifier = isCheese ? 0.45f : 1f;
        main.maxParticles = 80;
        ParticleSystem.EmissionModule emission = drips.emission;
        // Most of it at the start, then less and less
        emission.rateOverTime = new ParticleSystem.MinMaxCurve((isCheese ? 14f : 30f) * share, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.05f));
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)((isCheese ? 10 : 30) * share)) });
        ParticleSystem.ShapeModule shape = drips.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.03f * share;
        var look = holder.GetComponent<ParticleSystemRenderer>();
        look.renderMode = ParticleSystemRenderMode.Mesh;
        look.mesh = instance.drop;
        look.sharedMaterial = Stuff;
        look.shadowCastingMode = ShadowCastingMode.Off;
        drips.Play();
    }

    /// <summary>Strings between the two ends, which stretch, sag and snap. Cheese goes a lot further.</summary>
    public static void Strings(Transform from, Transform to, float share = 1f)
    {
        var strands = new GameObject("Strings").AddComponent<GoreStrings>();
        strands.Begin(from, to, Stuff, Cheese, share);
    }
}
