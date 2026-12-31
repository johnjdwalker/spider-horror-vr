using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

/// <summary>Draws the edges of the view with less detail, where the lenses blur it anyway. Saves a headset a lot of work.</summary>
public class ViewSpeed : MonoBehaviour
{
    const float Strength = 1f; // the Quest has three steps, this is the strongest, and what it picks by itself for the last step to the screen

    static readonly List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Begin()
    {
        if (Application.platform != RuntimePlatform.Android) return;
        var keeper = new GameObject("View Speed").AddComponent<ViewSpeed>();
        DontDestroyOnLoad(keeper.gameObject);
    }

    /// <summary>The headset needs a moment before it listens, and can forget it after a pause.</summary>
    IEnumerator Start()
    {
        var wait = new WaitForSeconds(2f);
        for (int i = 0; i < 3; i++) yield return null;
        while (true)
        {
            SubsystemManager.GetSubsystems(displays);
            foreach (XRDisplaySubsystem display in displays)
                if (display.running && !Mathf.Approximately(display.foveatedRenderingLevel, Strength)) display.foveatedRenderingLevel = Strength;
            yield return wait;
        }
    }
}
