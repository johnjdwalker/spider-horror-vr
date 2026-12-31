using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>What a broken bottle or mug leaves: a green toxic puddle that bubbles. Monsters get stuck in it and go slower.</summary>
public class Puddle : MonoBehaviour
{
    const float Lasts = 30f, Radius = 0.75f, SlowTo = 0.4f;

    static readonly List<Puddle> all = new List<Puddle>();
    static Mesh shape;

    LooseThing broken;
    ParticleSystem bubbles;
    Transform pool;
    float born;

    void OnEnable() => all.Add(this);
    void OnDisable() => all.Remove(this);

    /// <summary>How much of its speed a monster keeps there.</summary>
    public static float SpeedAt(Vector3 point) =>
        all.Any(p => Mathf.Abs(point.y - p.transform.position.y) < 1.5f && new Vector2(point.x - p.transform.position.x, point.z - p.transform.position.z).magnitude < Radius + 0.3f) ? SlowTo : 1f;

    public static void Spill(LooseThing thing, Vector3 at, Transform level, Material liquid, Mesh ball)
    {
        Vector3 floor = new Vector3(at.x, 0f, at.z);
        float best = float.PositiveInfinity;
        foreach (RaycastHit hit in Physics.RaycastAll(at + Vector3.up * 0.4f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
            if (hit.distance < best && hit.normal.y > 0.7f && hit.transform.IsChildOf(level))
            {
                best = hit.distance;
                floor = hit.point;
            }

        var puddle = new GameObject("Toxic Puddle").AddComponent<Puddle>();
        puddle.transform.SetPositionAndRotation(floor + Vector3.up * 0.006f, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
        puddle.broken = thing;
        puddle.born = Time.time;
        puddle.Fill(liquid, ball);
        thing.gameObject.SetActive(false);
        puddle.Splash(at - floor, liquid, ball);
        AudioSource.PlayClipAtPoint(ProceduralSounds.Smash(), at);
    }

    void Fill(Material liquid, Mesh ball)
    {
        if (shape == null) shape = MakeShape();
        pool = new GameObject("Pool").transform;
        pool.SetParent(transform, false);
        pool.localScale = Vector3.zero;
        pool.gameObject.AddComponent<MeshFilter>().sharedMesh = shape;
        var look = pool.gameObject.AddComponent<MeshRenderer>();
        look.sharedMaterial = liquid;
        look.shadowCastingMode = ShadowCastingMode.Off;

        bubbles = Particles("Bubbles", liquid, ball);
        ParticleSystem.MainModule main = bubbles.main;
        main.duration = Lasts - 3f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.6f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.11f);
        main.gravityModifier = -0.004f;
        ParticleSystem.EmissionModule emission = bubbles.emission;
        emission.rateOverTime = 16f;
        ParticleSystem.ShapeModule from = bubbles.shape;
        from.shapeType = ParticleSystemShapeType.Circle;
        from.radius = Radius * 0.75f;
        from.rotation = new Vector3(90f, 0f, 0f);
        // Each swells up, and is gone at once when it pops.
        ParticleSystem.SizeOverLifetimeModule size = bubbles.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.05f), new Keyframe(0.9f, 1f), new Keyframe(0.96f, 1.15f), new Keyframe(1f, 0f)));
        bubbles.Play();
    }

    void Splash(Vector3 from, Material liquid, Mesh ball)
    {
        ParticleSystem drops = Particles("Drops", liquid, ball);
        drops.transform.localPosition = Quaternion.Inverse(transform.rotation) * from;
        ParticleSystem.MainModule main = drops.main;
        main.duration = 1f;
        main.startLifetime = 0.8f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.05f);
        main.gravityModifier = 1f;
        ParticleSystem.EmissionModule emission = drops.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 45) });
        ParticleSystem.ShapeModule shape = drops.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.06f;
        drops.Play();
    }

    ParticleSystem Particles(string name, Material liquid, Mesh ball)
    {
        var holder = new GameObject(name);
        holder.transform.SetParent(transform, false);
        var system = holder.AddComponent<ParticleSystem>();
        system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        ParticleSystem.MainModule main = system.main;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;
        var look = holder.GetComponent<ParticleSystemRenderer>();
        look.renderMode = ParticleSystemRenderMode.Mesh;
        look.mesh = ball;
        look.sharedMaterial = liquid;
        look.shadowCastingMode = ShadowCastingMode.Off;
        return system;
    }

    void Update()
    {
        float age = Time.time - born;
        float size = Mathf.SmoothStep(0f, 1f, age / 0.45f) * Mathf.SmoothStep(0f, 1f, (Lasts - age) / 2.5f);
        pool.localScale = new Vector3(size, size, size);
        if (age < Lasts) return;
        if (broken != null) broken.GoHome();
        Destroy(gameObject);
    }

    /// <summary>A low blob with a wavy edge.</summary>
    static Mesh MakeShape()
    {
        const int around = 40, rings = 4;
        var vertices = new List<Vector3> { new Vector3(0f, 0.016f, 0f) };
        var triangles = new List<int>();
        for (int ring = 1; ring <= rings; ring++)
            for (int i = 0; i < around; i++)
            {
                float a = i * 2f * Mathf.PI / around, share = ring / (float)rings;
                float edge = Radius * (0.82f + 0.1f * Mathf.Sin(3f * a + 1f) + 0.07f * Mathf.Sin(5f * a + 2.4f) + 0.04f * Mathf.Sin(9f * a));
                vertices.Add(new Vector3(Mathf.Cos(a) * edge * share, 0.016f * Mathf.Sqrt(Mathf.Max(0f, 1f - share * share)), Mathf.Sin(a) * edge * share));
            }
        for (int i = 0; i < around; i++)
        {
            int next = (i + 1) % around;
            triangles.AddRange(new[] { 0, 1 + next, 1 + i });
            for (int ring = 0; ring < rings - 1; ring++)
            {
                int a = 1 + ring * around + i, b = 1 + ring * around + next, c = b + around, d = a + around;
                triangles.AddRange(new[] { a, b, c, a, c, d });
            }
        }
        var mesh = new Mesh { name = "Puddle", vertices = vertices.ToArray(), triangles = triangles.ToArray() };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
