using UnityEngine;

/// <summary>Letters are normally drawn over everything, walls too. With this they are part of the room.</summary>
[RequireComponent(typeof(TextMesh))]
public class SolidText : MonoBehaviour
{
    [SerializeField] Material look;

    static Material shared;

    Font font;

    void Awake()
    {
        if (shared == null) shared = new Material(look);
        font = GetComponent<TextMesh>().font;
        GetComponent<MeshRenderer>().sharedMaterial = shared;
    }

    /// <summary>The font makes itself a new picture whenever it needs more letters.</summary>
    void LateUpdate()
    {
        Texture letters = font.material.mainTexture;
        if (shared.mainTexture != letters) shared.mainTexture = letters;
    }
}
