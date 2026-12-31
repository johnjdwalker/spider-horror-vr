using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The five fingers of one hand model. Each can be left out, or shown small while it grows back.
/// Index, middle, ring, little finger, thumb.
/// </summary>
public class Fingers : MonoBehaviour
{
    public const int Count = 5;

    [Tooltip("For every corner of the mesh, the finger it is part of plus one, or 0 for the rest of the hand.")]
    [SerializeField] byte[] parts = new byte[0];
    [Tooltip("Where each finger starts, which way it goes from there, and where it ends.")]
    [SerializeField] Vector3[] bases = new Vector3[Count], ways = new Vector3[Count], tips = new Vector3[Count];

    /// <summary>The corners of a mesh, read once for all the copies of a hand.</summary>
    static readonly Dictionary<Mesh, Vector3[]> known = new Dictionary<Mesh, Vector3[]>();

    readonly float[] sizes = { 1f, 1f, 1f, 1f, 1f };
    bool palm = true;
    MeshFilter filter;
    Mesh whole, mine;
    Vector3[] corners;

    MeshFilter Filter => filter != null ? filter : filter = GetComponentInChildren<MeshFilter>(true);
    Mesh Whole => whole != null ? whole : whole = Filter.sharedMesh;

    static Vector3[] CornersOf(Mesh mesh)
    {
        if (!known.TryGetValue(mesh, out Vector3[] all)) known[mesh] = all = mesh.vertices;
        return all;
    }

    /// <summary>For the level builder: finds the fingers in a mesh whose fingers have their own shade of red.</summary>
    public void Measure(Vector3 wrist)
    {
        wrist = Filter.transform.InverseTransformPoint(transform.TransformPoint(wrist)); // the model inside may be turned
        Color[] colors = Whole.colors;
        Vector3[] at = Whole.vertices;
        parts = new byte[at.Length];
        var middle = Vector3.zero;
        int count = 0;
        for (int i = 0; i < at.Length; i++)
        {
            parts[i] = (byte)Mathf.Clamp(Mathf.RoundToInt(colors[i].r * 8f), 0, Count);
            if (parts[i] == 0 || parts[i] == Count) continue;
            middle += at[i];
            count++;
        }
        Vector3 outward = (middle / Mathf.Max(count, 1) - wrist).normalized;
        for (int k = 0; k < Count; k++)
        {
            float nearest = float.PositiveInfinity;
            for (int i = 0; i < at.Length; i++) if (parts[i] == k + 1) nearest = Mathf.Min(nearest, Vector3.Dot(at[i], outward));
            // The first bit of every finger is inside the hand, and more of the thumb is.
            float hidden = k == Count - 1 ? 0.038f : 0.017f;
            Vector3 Ring(float from)
            {
                Vector3 sum = Vector3.zero;
                int n = 0;
                for (int i = 0; i < at.Length; i++)
                    if (parts[i] == k + 1 && Mathf.Abs(Vector3.Dot(at[i], outward) - nearest - from) < 0.004f) { sum += at[i]; n++; }
                return n == 0 ? Vector3.zero : sum / n;
            }
            bases[k] = Ring(hidden);
            ways[k] = (Ring(hidden + 0.012f) - bases[k]).normalized;
            float far = 0f;
            for (int i = 0; i < at.Length; i++)
                if (parts[i] == k + 1 && Vector3.Distance(at[i], bases[k]) > far) { far = Vector3.Distance(at[i], bases[k]); tips[k] = at[i]; }
        }
    }

    public int Tagged(int finger) { int n = 0; foreach (byte part in parts) if (part == finger + 1) n++; return n; }

    /// <summary>0 for a finger that is not there, 1 for a normal one.</summary>
    public void Show(float[] wanted, bool withPalm)
    {
        bool same = palm == withPalm, all = withPalm;
        for (int k = 0; k < Count; k++)
        {
            same &= Mathf.Approximately(sizes[k], wanted[k]);
            all &= wanted[k] == 1f;
        }
        if (same) return;
        palm = withPalm;
        for (int k = 0; k < Count; k++) sizes[k] = wanted[k];
        Mesh original = Whole;
        if (all)
        {
            Filter.sharedMesh = original;
            return;
        }
        Vector3[] from = CornersOf(original);
        if (from.Length != parts.Length) return; // not the mesh that was measured
        if (mine == null)
        {
            mine = Instantiate(original);
            mine.MarkDynamic();
            corners = new Vector3[from.Length];
        }
        for (int i = 0; i < from.Length; i++)
        {
            int k = parts[i] - 1;
            // What is not there shrinks to nothing, inside the hand.
            if (k < 0) corners[i] = palm ? from[i] : bases[1];
            else if (sizes[k] <= 0f) corners[i] = bases[k] - ways[k] * 0.01f;
            else corners[i] = bases[k] + (from[i] - bases[k]) * sizes[k];
        }
        mine.vertices = corners;
        Filter.sharedMesh = mine;
    }

    public void Hide(int mask)
    {
        var left = new float[Count];
        for (int k = 0; k < Count; k++) left[k] = (mask & 1 << k) != 0 ? 0f : 1f;
        Show(left, true);
    }

    public Vector3 Base(int finger) => Filter.transform.TransformPoint(bases[finger]);
    public Vector3 Tip(int finger) => Filter.transform.TransformPoint(tips[finger]);
    public Vector3 LocalBase(int finger) => bases[finger];
    public Vector3 LocalWay(int finger) => ways[finger];
    public Transform Space => Filter.transform;

    public float Distance(int finger, Vector3 point)
    {
        // Along the finger, which may be curled: its base, its middle and its tip
        Vector3 from = Base(finger), to = Tip(finger), along = to - from;
        return Vector3.Distance(point, from + along * Mathf.Clamp01(Vector3.Dot(point - from, along) / Mathf.Max(along.sqrMagnitude, 1e-6f)));
    }

    /// <summary>One finger by itself. It starts at its own origin and lies along z.</summary>
    public GameObject CutOut(int finger, out Vector3 at, out Quaternion turn)
    {
        Transform space = Filter.transform;
        at = Base(finger);
        Vector3 way = Tip(finger) - at;
        turn = Quaternion.LookRotation(way.sqrMagnitude > 1e-8f ? way : space.forward, space.up);
        var piece = new GameObject("Finger");
        piece.transform.SetPositionAndRotation(at, turn);
        Matrix4x4 move = piece.transform.worldToLocalMatrix * space.localToWorldMatrix;
        bool mirrored = move.determinant < 0f;

        Mesh original = Whole;
        Vector3[] from = CornersOf(original), normals = original.normals;
        Vector2[] uv = original.uv;
        var places = new Dictionary<int, int>();
        var newAt = new List<Vector3>();
        var newNormals = new List<Vector3>();
        var newUv = new List<Vector2>();
        int Corner(int old)
        {
            if (places.TryGetValue(old, out int now)) return now;
            places[old] = now = newAt.Count;
            newAt.Add(move.MultiplyPoint3x4(from[old]));
            newNormals.Add(move.MultiplyVector(normals[old]).normalized);
            newUv.Add(uv.Length > old ? uv[old] : Vector2.zero);
            return now;
        }
        var sides = new List<(int[] corners, Material look)>();
        Material[] looks = Filter.GetComponent<MeshRenderer>().sharedMaterials;
        if (from.Length == parts.Length)
            for (int sub = 0; sub < original.subMeshCount; sub++)
            {
                var kept = new List<int>();
                int[] all = original.GetTriangles(sub);
                for (int i = 0; i < all.Length; i += 3)
                {
                    if (parts[all[i]] != finger + 1) continue;
                    kept.Add(Corner(all[i]));
                    kept.Add(Corner(all[mirrored ? i + 2 : i + 1]));
                    kept.Add(Corner(all[mirrored ? i + 1 : i + 2]));
                }
                if (kept.Count > 0) sides.Add((kept.ToArray(), looks[Mathf.Min(sub, looks.Length - 1)]));
            }
        var mesh = new Mesh { name = "Finger", subMeshCount = sides.Count };
        mesh.SetVertices(newAt);
        mesh.SetNormals(newNormals);
        mesh.SetUVs(0, newUv);
        for (int i = 0; i < sides.Count; i++) mesh.SetTriangles(sides[i].corners, i);
        mesh.RecalculateTangents();
        piece.AddComponent<MeshFilter>().sharedMesh = mesh;
        piece.AddComponent<MeshRenderer>().sharedMaterials = sides.ConvertAll(s => s.look).ToArray();
        return piece;
    }

    void OnDestroy()
    {
        if (mine != null) Destroy(mine);
    }
}
