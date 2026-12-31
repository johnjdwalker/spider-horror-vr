using UnityEngine;

/// <summary>Something the owner's hammers work on, and the mod menu can bring back.</summary>
public interface IMonster
{
    bool IsGone { get; }
    bool IsBanned { get; }
    float Size { get; }
    Vector3 Middle { get; }
    /// <summary>Sent away for a while.</summary>
    void Ban(float seconds);
    /// <summary>Gone until it is brought back or the level starts again.</summary>
    void Vanish();
    void BringBack();
}
