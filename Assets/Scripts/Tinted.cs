using UnityEngine;

/// <summary>Gives one copy of a model its own colour, without a material of its own.</summary>
public class Tinted : MonoBehaviour
{
    [SerializeField] string material = "CarPaint";
    [SerializeField] Color color = Color.white;

    void Start() => PlayerProgress.Tint(GetComponentsInChildren<Renderer>(), new MaterialPropertyBlock(), material, color);
}
