using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Makes Unity use DirectX 11 on Windows. The Qualcomm DirectX 12 driver on this PC crashes the editor
/// (qcdx12arm64xum8280.dll). Takes effect the next time the project is opened.
/// To undo, delete this file and turn on Project Settings > Player > Auto Graphics API for Windows.
/// </summary>
[InitializeOnLoad]
static class HorrorGraphicsFix
{
    static HorrorGraphicsFix()
    {
        const BuildTarget Windows = BuildTarget.StandaloneWindows64;
        GraphicsDeviceType[] current = PlayerSettings.GetGraphicsAPIs(Windows);
        if (!PlayerSettings.GetUseDefaultGraphicsAPIs(Windows) && current.Length > 0 && current[0] == GraphicsDeviceType.Direct3D11) return;

        PlayerSettings.SetUseDefaultGraphicsAPIs(Windows, false);
        PlayerSettings.SetGraphicsAPIs(Windows, new[] { GraphicsDeviceType.Direct3D11 });
        AssetDatabase.SaveAssets();
        Debug.Log("[Horror] Switched Windows graphics to DirectX 11. Close and reopen the project to use it.");
    }
}
