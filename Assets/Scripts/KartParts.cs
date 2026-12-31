using UnityEngine;

/// <summary>The parts of a kart that move or change colour. One is made for each racer.</summary>
public class KartParts : MonoBehaviour
{
    public const float WheelTilt = 28f;

    [SerializeField] Transform leftWheel, rightWheel, steeringWheel;
    [SerializeField] Light lamp;
    [SerializeField] TextMesh dash, number;
    [SerializeField] Renderer[] paint;

    static readonly Color[] Colors =
    {
        new Color(0.62f, 0.03f, 0.02f), new Color(0.02f, 0.12f, 0.6f), new Color(0.05f, 0.42f, 0.06f), new Color(0.75f, 0.45f, 0.02f), new Color(0.32f, 0.04f, 0.5f),
        new Color(0.8f, 0.2f, 0.01f), new Color(0.02f, 0.45f, 0.5f), new Color(0.75f, 0.12f, 0.4f), new Color(0.55f, 0.55f, 0.54f), new Color(0.03f, 0.03f, 0.035f),
    };

    float spin;

    public TextMesh Dash => dash;
    public Transform SteeringWheel => steeringWheel;

    public void Dress(int slot, bool mine)
    {
        PlayerProgress.Tint(paint, new MaterialPropertyBlock(), "RobotPaint", Colors[slot % Colors.Length]);
        lamp.gameObject.SetActive(mine);
        dash.transform.parent.gameObject.SetActive(mine);
        number.text = $"{slot + 1}";
    }

    /// <summary>Steering in degrees of the wheel in the driver's hands, to the right.</summary>
    public void Move(float wheelAngle, float metres)
    {
        spin = Mathf.Repeat(spin + metres / 0.14f * Mathf.Rad2Deg, 360f);
        Quaternion turned = Quaternion.Euler(0f, Mathf.Clamp(wheelAngle, -100f, 100f) * 0.27f, 0f) * Quaternion.Euler(spin, 0f, 0f);
        leftWheel.localRotation = rightWheel.localRotation = turned;
        steeringWheel.localRotation = Quaternion.Euler(WheelTilt, 0f, 0f) * Quaternion.Euler(0f, 0f, -wheelAngle);
    }
}
