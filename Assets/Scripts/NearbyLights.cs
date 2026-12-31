using UnityEngine;

/// <summary>Switches a room's lights off while the player is far from it, which saves a headset a lot of work.</summary>
public class NearbyLights : MonoBehaviour
{
    [SerializeField] Bounds room;
    [SerializeField] float distance = 13f;
    [SerializeField] Light[] lights;

    Transform eyes;
    bool on = true;

    void Start() => eyes = Camera.main.transform;

    void Update()
    {
        // A little extra before switching off again, so standing on the line does not make them flicker.
        bool near = room.SqrDistance(eyes.position) < Mathf.Pow(on ? distance + 1.5f : distance, 2f);
        if (near == on) return;
        on = near;
        foreach (Light light in lights) light.enabled = on;
    }
}
