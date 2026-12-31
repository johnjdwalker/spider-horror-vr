using System.Collections.Generic;
using UnityEngine;

/// <summary>The shape of the race track: a flat loop, seen from above. Lengths are in metres from the start line, the way the karts go.</summary>
public static class RaceTrack
{
    /// <summary>From the middle of the road to its edge.</summary>
    public const float Half = 4.5f;
    const int StartAt = 27; // where the line is, in points from the first corner

    static readonly Vector2[] Corners =
    {
        new Vector2(-52f, -46f), new Vector2(-15f, -48f), new Vector2(25f, -48f), new Vector2(62f, -46f), new Vector2(86f, -32f), new Vector2(88f, -8f), new Vector2(70f, 6f), new Vector2(48f, 0f),
        new Vector2(26f, -14f), new Vector2(6f, -6f), new Vector2(4f, 14f), new Vector2(22f, 24f), new Vector2(48f, 26f), new Vector2(66f, 40f), new Vector2(48f, 55f), new Vector2(12f, 54f),
        new Vector2(-18f, 46f), new Vector2(-30f, 26f), new Vector2(-44f, 12f), new Vector2(-62f, 22f), new Vector2(-84f, 20f), new Vector2(-94f, -4f), new Vector2(-82f, -32f),
    };

    public static readonly Vector2[] Points = Make();
    public static readonly float[] Lengths = Measure();
    public static float Length => Lengths[Points.Length];

    static Vector2[] Make()
    {
        // A smooth line through the corners, then points on it two metres apart
        var fine = new List<Vector2>();
        int n = Corners.Length;
        for (int i = 0; i < n; i++)
            for (int k = 0; k < 40; k++)
            {
                Vector2 a = Corners[(i + n - 1) % n], b = Corners[i], c = Corners[(i + 1) % n], d = Corners[(i + 2) % n];
                float t = k / 40f;
                fine.Add(0.5f * (2f * b + (c - a) * t + (2f * a - 5f * b + 4f * c - d) * (t * t) + (3f * b - a - 3f * c + d) * (t * t * t)));
            }
        float whole = 0f;
        for (int i = 0; i < fine.Count; i++) whole += Vector2.Distance(fine[i], fine[(i + 1) % fine.Count]);
        int count = Mathf.RoundToInt(whole / 2f);
        var points = new Vector2[count];
        float walked = 0f;
        int next = 0;
        for (int i = 0; i < fine.Count && next < count; i++)
        {
            Vector2 from = fine[i], to = fine[(i + 1) % fine.Count];
            float piece = Vector2.Distance(from, to);
            while (next < count && next * whole / count <= walked + piece)
            {
                points[next] = Vector2.Lerp(from, to, (next * whole / count - walked) / piece);
                next++;
            }
            walked += piece;
        }
        for (int again = 0; again < 12; again++)
        {
            var before = (Vector2[])points.Clone();
            for (int i = 0; i < count; i++) points[i] = (before[(i + count - 1) % count] + 2f * before[i] + before[(i + 1) % count]) / 4f;
        }
        var shifted = new Vector2[count];
        for (int i = 0; i < count; i++) shifted[i] = points[(i + StartAt) % count];
        return shifted;
    }

    static float[] Measure()
    {
        var sums = new float[Points.Length + 1];
        for (int i = 0; i < Points.Length; i++) sums[i + 1] = sums[i] + Vector2.Distance(Points[i], Points[(i + 1) % Points.Length]);
        return sums;
    }

    static int Wrap(int i) => (i % Points.Length + Points.Length) % Points.Length;

    static int PieceAt(ref float s)
    {
        s = Mathf.Repeat(s, Length);
        int i = Mathf.Clamp((int)(s / Length * Points.Length), 0, Points.Length - 1);
        while (Lengths[i] > s) i--;
        while (Lengths[i + 1] < s) i++;
        return i;
    }

    public static Vector2 At(float s)
    {
        int i = PieceAt(ref s);
        return Vector2.Lerp(Points[i], Points[Wrap(i + 1)], (s - Lengths[i]) / (Lengths[i + 1] - Lengths[i]));
    }

    public static Vector2 Along(float s)
    {
        int i = PieceAt(ref s);
        return (Points[Wrap(i + 1)] - Points[i]).normalized;
    }

    /// <summary>To the right of someone who drives along.</summary>
    public static Vector2 Right(Vector2 along) => new Vector2(along.y, -along.x);

    /// <summary>One over the radius of the bend.</summary>
    public static float Bend(float s) => Vector2.Angle(Along(s - 3f), Along(s + 3f)) * Mathf.Deg2Rad / 6f;

    /// <summary>Where on the track a point is: how far along, and how far to the right of the middle. The hint makes it quick.</summary>
    public static void Locate(Vector2 at, ref int hint, out float s, out float aside, out Vector2 along)
    {
        int reach = hint < 0 ? Points.Length / 2 + 1 : 10, best = 0;
        float nearest = float.PositiveInfinity;
        for (int i = -reach; i <= reach; i++)
        {
            int k = Wrap(Mathf.Max(hint, 0) + i);
            float gap = (Points[k] - at).sqrMagnitude;
            if (gap >= nearest) continue;
            nearest = gap;
            best = k;
        }
        hint = best;
        // On one of the two pieces that meet there
        Vector2 ahead = Points[Wrap(best + 1)] - Points[best];
        int piece = Vector2.Dot(at - Points[best], ahead) >= 0f ? best : Wrap(best - 1);
        Vector2 from = Points[piece], way = Points[Wrap(piece + 1)] - from;
        float share = Mathf.Clamp01(Vector2.Dot(at - from, way) / way.sqrMagnitude);
        along = way.normalized;
        s = Lengths[piece] + share * way.magnitude;
        aside = Vector2.Dot(at - from - way * share, Right(along));
    }
}
