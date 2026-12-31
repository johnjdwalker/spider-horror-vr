using UnityEngine;

/// <summary>Makes an old light bulb buzz, dip and cut out now and then.</summary>
[RequireComponent(typeof(Light))]
public class BulbFlicker : MonoBehaviour
{
    [SerializeField] Renderer glass;
    [Tooltip("0 is steady. 1 is nearly dead.")]
    [SerializeField, Range(0f, 1f)] float damage = 0.4f;

    static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

    Light bulb;
    MaterialPropertyBlock block;
    Color glow;
    float fullIntensity, seed;

    void Awake()
    {
        bulb = GetComponent<Light>();
        fullIntensity = bulb.intensity;
        seed = transform.position.x * 7.3f + transform.position.z * 3.1f;
        block = new MaterialPropertyBlock();
        glow = glass.sharedMaterial.GetColor(EmissionColor);
    }

    void Update()
    {
        float slow = Mathf.PerlinNoise(Time.time * 0.6f, seed);
        float fast = Mathf.PerlinNoise(Time.time * 17f, seed + 50f);
        float level = 1f - 0.25f * damage * fast;
        if (slow < damage * 0.6f) level *= fast > 0.45f ? 0.75f : 0.05f;

        bulb.intensity = fullIntensity * level;
        block.SetColor(EmissionColor, glow * level);
        glass.SetPropertyBlock(block);
    }
}
