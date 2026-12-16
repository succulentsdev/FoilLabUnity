// GraphicsSettingsBridge.cs - applies the pause/main-menu Settings form's Anti-aliasing and Upscaling choices to the HDRP main camera.
// SailingSim.UI stores them (SailingSettings.AntiAliasing / Upscaling, the same PlayerPrefs keys HdrpCameraSetup reads) and cannot see
// FoilLab.Runtime, so this bridge listens for SailingSettings.Changed and calls HdrpCameraSetup.
using FoilLab;
using UnityEngine;

namespace SailingSim.UI.Bridge
{
    public static class GraphicsSettingsBridge
    {
        static int _aa = -1, _up = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            SailingSettings.Changed -= OnChanged;
            SailingSettings.Changed += OnChanged;
            _aa = SailingSettings.AntiAliasing; _up = SailingSettings.Upscaling;
        }

        static void OnChanged()
        {
            int aa = SailingSettings.AntiAliasing, up = SailingSettings.Upscaling;
            if (aa == _aa && up == _up) return;   // Changed also fires for the volume / quality sliders
            _aa = aa; _up = up;
            HdrpCameraSetup.ApplySavedToMainCamera();
        }
    }
}
