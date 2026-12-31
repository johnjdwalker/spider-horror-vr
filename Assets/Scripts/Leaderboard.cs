using System.Linq;
using UnityEngine;

/// <summary>
/// Everyone in this server, best first. Points are the XP someone earned since they joined: fuses, escapes, heads, wins.
/// There is one near the start of every map and in the rooms of the game modes, and the menu shows the same list.
/// </summary>
public class Leaderboard : MonoBehaviour
{
    const float Near = 16f;

    [SerializeField] TextMesh list;

    float next;

    public static string Title => Coop.Online ? $"LEADERBOARD   {Coop.PlayerCount} of {Coop.Size} players" : "LEADERBOARD";

    public static string Lines()
    {
        var all = Coop.Others.Where(p => p.Pose != null && !p.IsBot).Select(p => (who: (long)p.Id, points: p.Pose.Score, level: (int)p.Pose.Level))
            .Append((who: (long)Coop.LocalId, points: PlayerProgress.Score, level: PlayerProgress.Level))
            .OrderByDescending(p => p.points).ThenBy(p => p.who).ToArray();
        string lines = "";
        for (int i = 0; i < all.Length; i++)
        {
            bool me = all[i].who == (long)Coop.LocalId;
            string line = $"{i + 1}.  {(me ? "You" : Coop.NameOf((ulong)all[i].who))}   {all[i].points} points   level {all[i].level}";
            lines += (i > 0 ? "\n" : "") + (me ? $"<color=#ffd75e>{line}</color>" : line);
        }
        return lines;
    }

    void Update()
    {
        if (Time.time < next) return;
        next = Time.time + 0.5f;
        if ((Camera.main.transform.position - transform.position).sqrMagnitude > Near * Near) return;
        list.text = $"<size=74>{Title}</size>\n<size=40>Points: the XP you earn while you are here</size>\n{Lines()}";
    }
}
