using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>Hangs the leaderboard near the start of every map and in the rooms of the game modes.</summary>
public static partial class HorrorLevelBuilder
{
    const float BoardWide = 1.75f, BoardTall = 1.3f;

    static void PlaceLeaderboards()
    {
        var (at, facing) = map.Board ?? FindWall();
        MakeLeaderboard(level, at, facing);
        Debug.Log($"[Horror] {map.Scene}: leaderboard at {at} looking {facing}");
        MakeLeaderboard(RoomNamed("Pillow Room"), new Vector3(0f, 1.75f, -3.34f), Vector3.back);
        MakeLeaderboard(RoomNamed("Roulette Room"), new Vector3(0f, 1.95f, 4.5f), Vector3.forward);
        MakeLeaderboard(RoomNamed("Sandbox Room"), new Vector3(0f, 1.8f, -5.93f), Vector3.back);
        if (map == Hospital) MakeLeaderboard(RoomNamed("Night Room"), new Vector3(-2.6f, 1.7f, -7.93f), Vector3.back);
        if (map == Hospital) MakeLeaderboard(RoomNamed("Simon Room"), new Vector3(-5.95f, 1.6f, -3.6f), Vector3.left);
    }

    static Transform RoomNamed(string name) => level.Cast<Transform>().First(t => t.name == name);

    /// <summary>Facing is the way someone looks who reads it.</summary>
    static void MakeLeaderboard(Transform parent, Vector3 at, Vector3 facing)
    {
        Transform board = new GameObject("Leaderboard").transform;
        board.SetParent(parent, false);
        board.localPosition = at;
        board.localRotation = Quaternion.LookRotation(facing);
        float w = BoardWide / 2f, h = BoardTall / 2f;
        Block("Frame", "Gunmetal", board, new Vector3(-w - 0.04f, -h - 0.04f, -0.02f), new Vector3(w + 0.04f, h + 0.04f, 0.04f), false);
        Block("Board", "Plastic", board, new Vector3(-w, -h, -0.026f), new Vector3(w, h, -0.01f), false);
        TextMesh list = WallText("", board, new Vector3(0f, h - 0.06f, -0.034f), Vector3.forward, 0.0128f, new Color(0.95f, 0.9f, 0.8f));
        list.anchor = TextAnchor.UpperCenter;
        Assign(board.gameObject.AddComponent<Leaderboard>(), ("list", list));
    }

    /// <summary>The closest flat bit of wall that nothing hangs on or stands in front of.</summary>
    static (Vector3 at, Vector3 facing) FindWall()
    {
        Physics.SyncTransforms();
        Vector3 from = PlayerStart + Vector3.up * 1.75f;
        Renderer[] all = level.GetComponentsInChildren<Renderer>();
        float best = float.PositiveInfinity;
        (Vector3, Vector3) found = (PlayerStart + new Vector3(-1.6f, 1.75f, 1.5f), Vector3.forward);
        foreach (Vector3 way in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
        {
            Vector3 aside = Vector3.Cross(Vector3.up, way);
            for (float shift = -5f; shift <= 5f; shift += 0.25f)
            {
                Vector3 eye = from + aside * shift;
                if (shift != 0f && Physics.Raycast(from, aside * shift, Mathf.Abs(shift) + 0.3f)) continue; // round a corner
                if (!Physics.Raycast(eye, way, out RaycastHit middle, 8f) || Vector3.Dot(middle.normal, -way) < 0.999f || !middle.transform.IsChildOf(level)) continue;
                bool flat = true;
                for (int i = -4; i <= 4 && flat; i++)
                    for (int j = -3; j <= 3 && flat; j++)
                    {
                        Vector3 point = eye + aside * (i / 4f * (BoardWide / 2f + 0.12f)) + Vector3.up * (j / 3f * (BoardTall / 2f + 0.08f));
                        flat = Physics.Raycast(point, way, out RaycastHit hit, 9f) && Mathf.Abs(hit.distance - middle.distance) < 0.012f;
                    }
                if (!flat) continue;
                float cost = middle.distance + Mathf.Abs(shift) * 0.8f + (way == Vector3.back ? 0f : 0.5f);
                if (cost >= best) continue;
                Vector3 at = middle.point - way * 0.045f;
                // Signs and lamps have nothing to bump into, so they are looked for one by one.
                var space = new Bounds(at - way * 0.1f, new Vector3(Mathf.Abs(aside.x) * BoardWide + Mathf.Abs(way.x) * 0.16f, BoardTall, Mathf.Abs(aside.z) * BoardWide + Mathf.Abs(way.z) * 0.16f));
                if (all.Any(r => r.bounds.size.magnitude < 5f && r.bounds.Intersects(space))) continue;
                best = cost;
                found = (at, way);
            }
        }
        if (float.IsInfinity(best)) Debug.LogWarning($"[Horror] {map.Scene}: no free wall for the leaderboard");
        return found;
    }
}
