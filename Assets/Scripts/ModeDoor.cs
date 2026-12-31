using UnityEngine;

/// <summary>
/// The way into a game mode. Walking in takes the player to the lobby someone from their server made, else to any public one with room,
/// else to a new one of their own. The sign says which of these it will be.
/// </summary>
public class ModeDoor : MonoBehaviour
{
    const float LookFrom = 9f;

    [SerializeField] HorrorGame game;
    [SerializeField] Coop.Kind kind;
    [SerializeField] TextMesh sign;
    [SerializeField] float halfWidth = 0.7f, depth = 0.8f;

    Transform eyes;
    bool inside;
    float nextSign;

    void Start() => eyes = Camera.main.transform;

    void Update()
    {
        Vector3 at = transform.InverseTransformPoint(eyes.position);
        bool near = at.sqrMagnitude < LookFrom * LookFrom && !game.IsOver;
        if (near && Time.time > nextSign)
        {
            nextSign = Time.time + 0.5f;
            Coop.LookForDoors();
            sign.text = Coop.DoorSign(kind);
        }
        if (!near || Mathf.Abs(at.x) > depth || Mathf.Abs(at.z) > halfWidth)
        {
            inside = false;
            return;
        }
        // Busy or knocked over: it still counts as soon as that is over, without walking out and in again.
        if (inside || Coop.Busy || game.IsDown) return;
        inside = true;
        game.Tell($"{Coop.Title(kind).ToUpper()}\n{(Coop.DoorIsOpen(kind) ? "Joining the lobby" : "Making your lobby")}");
        Coop.GoThrough(kind);
    }
}
