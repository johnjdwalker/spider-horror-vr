using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Little flaps of skin and veins that hang from a torn end and swing when it moves.</summary>
public class Dangle : MonoBehaviour
{
    const int Points = 6, Sides = 5;
    const float Step = 1f / 72f, SeenFrom = 12f;

    class Strand
    {
        public bool Flap;
        public Vector3 Root, Out; // where it starts and which way it leaves, in the space of the end
        public float Link, Width;
        public readonly Vector3[] At = new Vector3[Points], Before = new Vector3[Points];
        public int First; // of its corners in the mesh
    }

    Strand[] strands;
    Mesh mesh;
    Vector3[] corners;

    /// <summary>Hangs strands around the edge of an end that looks along z.</summary>
    public static void Hang(Transform end, float radius, float size, int veins, int flaps, Material vein, Material skin, Material inside)
    {
        var holder = new GameObject("Dangling");
        holder.transform.SetParent(end, false);
        holder.AddComponent<Dangle>().Make(radius, size, veins, flaps, new[] { vein, skin, inside });
    }

    void Make(float radius, float size, int veins, int flaps, Material[] materials)
    {
        strands = new Strand[veins + flaps];
        var triangles = new[] { new int[veins * (Points - 1) * Sides * 6], new int[flaps * (Points - 1) * 6], new int[flaps * (Points - 1) * 6] };
        int corner = 0, tube = 0, ribbon = 0;
        for (int i = 0; i < strands.Length; i++)
        {
            bool flap = i >= veins;
            float share = flap ? (i - veins + Random.Range(-0.2f, 0.2f)) / flaps : (i + Random.Range(-0.3f, 0.3f)) / veins;
            float angle = share * 2f * Mathf.PI, far = radius * (flap ? 1f : Random.Range(0.25f, 0.75f));
            var around = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            var strand = strands[i] = new Strand
            {
                Flap = flap, Root = around * far, Out = (Vector3.forward + around * (flap ? 0.5f : 0.25f)).normalized, First = corner,
                Link = size * (flap ? Random.Range(0.035f, 0.06f) : Random.Range(0.08f, 0.17f)) / (Points - 1),
                Width = size * (flap ? Random.Range(0.011f, 0.016f) : Random.Range(0.0022f, 0.0034f)),
            };
            for (int p = 0; p < Points; p++) strand.At[p] = strand.Before[p] = transform.TransformPoint(strand.Root + strand.Out * (strand.Link * p));
            for (int p = 0; p < Points - 1; p++)
            {
                if (!flap)
                {
                    for (int s = 0; s < Sides; s++)
                    {
                        int a = corner + p * Sides + s, b = corner + p * Sides + (s + 1) % Sides;
                        Quad(triangles[0], ref tube, a, b, b + Sides, a + Sides);
                    }
                    continue;
                }
                // The skin side looks outwards and the wet side in.
                int left = corner + p * 4;
                int start = ribbon;
                Quad(triangles[1], ref ribbon, left, left + 1, left + 5, left + 4);
                ribbon = start;
                Quad(triangles[2], ref ribbon, left + 3, left + 2, left + 6, left + 7);
            }
            corner += flap ? Points * 4 : Points * Sides;
        }
        corners = new Vector3[corner];
        mesh = new Mesh { name = "Dangling", vertices = corners, subMeshCount = 3 };
        mesh.MarkDynamic();
        for (int i = 0; i < 3; i++) mesh.SetTriangles(triangles[i], i, false);
        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        var look = gameObject.AddComponent<MeshRenderer>();
        look.sharedMaterials = materials;
        look.shadowCastingMode = ShadowCastingMode.Off;
        Draw();
    }

    static void Quad(int[] to, ref int at, int a, int b, int c, int d)
    {
        to[at++] = a; to[at++] = b; to[at++] = c;
        to[at++] = a; to[at++] = c; to[at++] = d;
    }

    void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    void LateUpdate()
    {
        if (Camera.main != null && (Camera.main.transform.position - transform.position).sqrMagnitude > SeenFrom * SeenFrom) return;
        // Always the same small steps, so it swings the same however long a frame takes.
        int steps = Mathf.Clamp(Mathf.RoundToInt(Time.deltaTime / Step), 1, 6);
        foreach (Strand strand in strands)
        {
            Vector3 root = transform.TransformPoint(strand.Root), way = transform.TransformDirection(strand.Out);
            // Someone teleported
            if ((root - strand.At[0]).sqrMagnitude > 1f)
                for (int p = 0; p < Points; p++) strand.At[p] = strand.Before[p] = root + way * (strand.Link * p);
            for (int step = 0; step < steps; step++) Swing(strand, root, way);
        }
        Draw();
    }

    static void Swing(Strand strand, Vector3 root, Vector3 way)
    {
        Vector3[] at = strand.At;
        for (int p = 2; p < Points; p++)
        {
            Vector3 speed = Vector3.ClampMagnitude((at[p] - strand.Before[p]) * 0.95f, 5f * Step);
            strand.Before[p] = at[p];
            at[p] += speed + Vector3.down * (9.8f * Step * Step);
        }
        for (int again = 0; again < 4; again++)
        {
            at[0] = root;
            at[1] = root + way * strand.Link; // it leaves the way it was torn, and bends from there
            for (int p = 2; p < Points; p++)
            {
                Vector3 link = at[p] - at[p - 1];
                Vector3 fix = link * (1f - strand.Link / Mathf.Max(link.magnitude, 1e-5f));
                if (p == 2) at[p] -= fix;
                else { at[p] -= fix * 0.5f; at[p - 1] += fix * 0.5f; }
            }
        }
    }

    void Draw()
    {
        Vector3 middle = transform.position;
        foreach (Strand strand in strands)
        {
            Vector3 outwards = transform.TransformDirection(new Vector3(strand.Out.x, strand.Out.y, 0f)).normalized;
            for (int p = 0; p < Points; p++)
            {
                Vector3 at = strand.At[p];
                Vector3 along = (strand.At[Mathf.Min(p + 1, Points - 1)] - strand.At[Mathf.Max(p - 1, 0)]).normalized;
                Vector3 side = Vector3.Cross(along, outwards);
                if (side.sqrMagnitude < 1e-4f) side = Vector3.Cross(along, transform.right + transform.up * 0.3f);
                side.Normalize();
                Vector3 up = Vector3.Cross(side, along);
                float share = p / (Points - 1f);
                if (strand.Flap)
                {
                    float width = strand.Width * (p == Points - 1 ? 0.25f : 1f - 0.35f * share * share);
                    int corner = strand.First + p * 4;
                    Vector3 thick = up * 0.0012f;
                    corners[corner] = transform.InverseTransformPoint(at - side * width + thick);
                    corners[corner + 1] = transform.InverseTransformPoint(at + side * width + thick);
                    corners[corner + 2] = transform.InverseTransformPoint(at + side * width - thick);
                    corners[corner + 3] = transform.InverseTransformPoint(at - side * width - thick);
                    continue;
                }
                float thickness = strand.Width * (p == Points - 1 ? 0.5f : p == Points - 2 ? 1.25f : 1f - 0.35f * share);
                for (int s = 0; s < Sides; s++)
                {
                    float angle = s * 2f * Mathf.PI / Sides;
                    corners[strand.First + p * Sides + s] = transform.InverseTransformPoint(at + (side * Mathf.Cos(angle) + up * Mathf.Sin(angle)) * thickness);
                }
            }
        }
        mesh.vertices = corners;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
    }
}
