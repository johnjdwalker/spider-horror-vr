using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>The levels to choose from. Each is a scene, in this order in the build.</summary>
public static class GameMap
{
    public static readonly string[] Names = { "Hospital", "Backrooms", "Office", "Forest", "Laboratory", "City", "House", "Normal City", "Dungeon" };

    public static int Current => Mathf.Clamp(SceneManager.GetActiveScene().buildIndex, 0, Names.Length - 1);

    public static void Load(int map) => SceneManager.LoadScene(Mathf.Clamp(map, 0, Names.Length - 1));

    /// <summary>From the menu. In a lobby the host chooses for everyone.</summary>
    public static void Choose(int map)
    {
        if (map == Current || Coop.IsGuest || Coop.HasOwnMode) return;
        if (Coop.IsHost) Coop.ChangeMap(map);
        else Load(map);
    }
}
