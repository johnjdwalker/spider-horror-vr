using UnityEngine;

/// <summary>The place where the island for survival goes. The game makes the island itself when somebody plays there.</summary>
public static partial class HorrorLevelBuilder
{
    static readonly Vector3 IslandAt = new Vector3(220f, 0f, -240f);

    static Survival MakeSurvival(Transform eyes, Transform leftHand, Transform rightHand)
    {
        var survival = game.gameObject.AddComponent<Survival>();
        TextMesh words = MakeText("Survival Words", leftHand, 0.0042f);
        words.transform.localPosition = new Vector3(0f, 0.2f, 0.12f);
        words.anchor = TextAnchor.LowerCenter;
        words.alignment = TextAlignment.Center;
        Assign(survival, ("game", game), ("eyes", eyes), ("leftHand", leftHand), ("rightHand", rightHand), ("words", words), ("plain", materials["PlatformGray"]), ("glow", materials["DeerEye"]));
        if (map != Hospital) return survival; // it goes to the hospital first

        var room = new GameObject("Island");
        room.transform.SetParent(level);
        room.transform.position = IslandAt;
        room.SetActive(false);
        Assign(survival, ("room", room));
        return survival;
    }
}
